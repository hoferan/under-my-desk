using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.Core.Features;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Text;

namespace UnderMyDesk.App.Views;

public partial class SettingsView : UserControl
{
    readonly TrackerService _tracker;
    readonly Updater _updater;
    readonly SettingsViewModel _viewModel;
    readonly Features _features;
    readonly List<FeatureRowViewModel> _featureRows;
    bool _attached;

    public SettingsView(TrackerService tracker, Updater updater, Features? features = null)
        : this(tracker, updater, pickPad: null, features: features)
    {
    }

    /// <summary>
    /// Tests pass <paramref name="pickPad"/>, so no picker opens and no scan starts, and <paramref name="backup"/>, so
    /// no file dialog opens.
    /// </summary>
    internal SettingsView(TrackerService tracker, Updater updater, Func<PadAdvertisement?>? pickPad,
        BackupViewModel? backup = null, Features? features = null)
    {
        _tracker = tracker;
        _updater = updater;
        _features = features ?? new Features(tracker, FeatureFlags.All, AppInfo.Version);
        _viewModel = new SettingsViewModel(tracker, pickPad ?? PickPad);
        var app = Application.Current as App;
        Backup = backup ?? new BackupViewModel(SettingsStore.DbPath, SettingsStore.SettingsPath, PickBackupTarget,
            PickBackup, path => app?.RestoreAndRestart(path) ?? Task.CompletedTask,
            restoreError: app?.TakeRestoreError());
        InitializeComponent();
        DataContext = _viewModel;
        DataCard.DataContext = Backup;
        VersionText.Text = $"Under My Desk {AppInfo.Version}";
        _featureRows = _features.Listed.Select(flag => new FeatureRowViewModel(flag, _features)).ToList();
        ExperimentalList.ItemsSource = _featureRows;
        var listed = _featureRows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ExperimentalTitle.Visibility = listed;
        ExperimentalCard.Visibility = listed;
        ShowUpdateState();
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
        // The main window is hidden, not closed, so Unloaded does not fire when it goes to the tray.
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
                Attach();
            else
                Detach();
        };
    }

    internal SettingsViewModel ViewModel => _viewModel;

    internal BackupViewModel Backup { get; }

    string? PickBackupTarget(string fileName)
    {
        var dialog = new SaveFileDialog
        {
            FileName = fileName,
            Filter = "Under My Desk backups (*.zip)|*.zip",
            DefaultExt = ".zip",
        };
        return Show(dialog) ? dialog.FileName : null;
    }

    string? PickBackup()
    {
        var dialog = new OpenFileDialog { Filter = "Under My Desk backups (*.zip)|*.zip|All files (*.*)|*.*" };
        return Show(dialog) ? dialog.FileName : null;
    }

    bool Show(CommonDialog dialog) =>
        (Window.GetWindow(this) is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog()) == true;

    /// <summary>
    /// Scrolls a group, "Pads", "Data" or "About", from its title to its last row into view once the layout is done.
    /// </summary>
    public void ScrollTo(string group) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    {
        var (title, card) = group switch
        {
            "Pads" => (PadsTitle, PadsCard),
            "Data" => (DataTitle, DataCard),
            _ => (AboutTitle, AboutCard),
        };
        if (!title.IsVisible)
            return;
        var bottom = card.TranslatePoint(new Point(0, card.ActualHeight), title).Y;
        title.BringIntoView(new Rect(0, 0, title.ActualWidth, bottom));
    });

    void Attach()
    {
        if (_attached)
            return;
        _attached = true;
        _viewModel.Attach();
        _tracker.PropertyChanged += OnTrackerChanged;
        _updater.PropertyChanged += OnUpdaterChanged;
        _features.Changed += OnFeaturesChanged;
        LoadValues();
        ShowUpdateState();
    }

    void Detach()
    {
        if (!_attached)
            return;
        _attached = false;
        _viewModel.Detach();
        _tracker.PropertyChanged -= OnTrackerChanged;
        _updater.PropertyChanged -= OnUpdaterChanged;
        _features.Changed -= OnFeaturesChanged;
    }

    void OnFeaturesChanged(object? sender, EventArgs e) => ShowFeatures();

    void ShowFeatures()
    {
        ExperimentalAllBox.IsChecked = _features.All;
        foreach (var row in _featureRows)
            row.Refresh();
    }

    void OnUpdaterChanged(object? sender, PropertyChangedEventArgs e) => ShowUpdateState();

    void ShowUpdateState()
    {
        UpdateStatusText.Text = _updater.StatusText;
        UpdateButton.Content = UpdateText.Button(_updater.State);
        UpdateButton.IsEnabled = _updater.CanCheck || _updater.IsReady;
    }

    void OnTrackerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TrackerService.ShowOverlay) or nameof(TrackerService.DailyGoal)
            or nameof(TrackerService.RegionalFormat))
            LoadValues();
    }

    void LoadValues()
    {
        var settings = _tracker.Settings;
        if (!GoalBox.IsKeyboardFocused)
        {
            GoalBox.Text = Fmt.Steps(settings.DailyStepGoal);
            ShowGoalHint(valid: true);
        }
        AutostartBox.IsChecked = settings.StartWithWindows;
        OpenOnStartBox.IsChecked = settings.OpenWindowOnStart;
        OverlayBox.IsChecked = settings.ShowOverlay;
        PreviewBuildsBox.IsChecked = settings.PreviewBuilds;
        ShowFeatures();
    }

    void ShowGoalHint(bool valid)
    {
        GoalHint.Text = GoalInput.Hint(valid);
        GoalHint.SetResourceReference(TextBlock.ForegroundProperty, valid ? "Text2" : "Error");
        AutomationProperties.SetHelpText(GoalBox, GoalHint.Text);
        if (!valid)
            Announce.Changed(GoalHint);
    }

    void GoalBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;
        CommitGoal();
        e.Handled = true;
    }

    void GoalBox_LostFocus(object sender, RoutedEventArgs e) => CommitGoal();

    void CommitGoal()
    {
        if (!StepGoal.TryParse(GoalBox.Text, out var goal))
        {
            ShowGoalHint(valid: false);
            return;
        }
        _tracker.SetDailyGoal(goal);
        GoalBox.Text = Fmt.Steps(goal);
        ShowGoalHint(valid: true);
    }

    void AutostartBox_Click(object sender, RoutedEventArgs e)
    {
        var on = AutostartBox.IsChecked == true;
        _tracker.SetStartWithWindows(on);
        Autostart.Set(on);
    }

    void OpenOnStartBox_Click(object sender, RoutedEventArgs e) =>
        _tracker.SetOpenWindowOnStart(OpenOnStartBox.IsChecked == true);

    void PreviewBuildsBox_Click(object sender, RoutedEventArgs e)
    {
        var on = PreviewBuildsBox.IsChecked == true;
        _tracker.SetPreviewBuilds(on);
        _updater.Previews = on;
    }

    void ExperimentalAllBox_Click(object sender, RoutedEventArgs e) =>
        _features.SetAll(ExperimentalAllBox.IsChecked == true);

    void FeatureBox_Click(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: FeatureRowViewModel row } box)
            row.IsOn = box.IsChecked == true;
    }

    void OverlayBox_Click(object sender, RoutedEventArgs e) => _tracker.ShowOverlay = OverlayBox.IsChecked == true;

    PadAdvertisement? PickPad()
    {
        var picker = new PadPickerWindow(adding: true) { Owner = Window.GetWindow(this) };
        return picker.ShowDialog() == true ? picker.ChosenPad : null;
    }

    // The row menu opens on a left click, below the button and aligned to its right edge.
    void More_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } button)
            return;
        menu.DataContext = button.DataContext;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Custom;
        menu.CustomPopupPlacementCallback = (popup, target, _) =>
        {
            // Sizes are in device pixels; the menu template keeps a 10,6,10,14 margin for its shadow.
            var scale = button.ActualWidth > 0 ? target.Width / button.ActualWidth : 1;
            var at = new Point(target.Width - popup.Width + 10 * scale, target.Height - 2 * scale);
            return [new CustomPopupPlacement(at, PopupPrimaryAxis.Horizontal)];
        };
        menu.IsOpen = true;
    }

    void NameBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is TextBox { IsVisible: true } box)
        {
            // Focus only works once the box is laid out.
            Dispatcher.BeginInvoke(() =>
            {
                box.Focus();
                box.SelectAll();
            }, System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    void NameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: PadRowViewModel row })
            return;
        if (e.Key == Key.Enter)
            row.CommitRenameCommand.Execute(null);
        else if (e.Key == Key.Escape)
            row.CancelRenameCommand.Execute(null);
        else
            return;
        e.Handled = true;
    }

    void NameBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PadRowViewModel row })
            row.CommitRenameCommand.Execute(null);
    }

    void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_updater.IsReady)
            _updater.RestartToUpdate();
        else
            _ = _updater.CheckAsync();
    }

    /// <summary>The What's new link: the window shows the notes of the version that runs.</summary>
    internal event Action? WhatsNewRequested;

    void WhatsNewLink_Click(object sender, RoutedEventArgs e) => WhatsNewRequested?.Invoke();

    void ReleaseNotesLink_Click(object sender, RoutedEventArgs e) => Shell.Open(AppInfo.ReleasesUrl);

    void SourceLink_Click(object sender, RoutedEventArgs e) => Shell.Open(AppInfo.RepoUrl);

    void LicensesLink_Click(object sender, RoutedEventArgs e) =>
        Shell.Open(File.Exists(AppInfo.NoticesPath) ? AppInfo.NoticesPath : AppInfo.NoticesUrl);

    void AddingAPadLink_Click(object sender, RoutedEventArgs e) => Shell.Open(AppInfo.AddingAPadUrl);

    void OpenFolder_Click(object sender, RoutedEventArgs e) => Shell.OpenDataFolder();
}
