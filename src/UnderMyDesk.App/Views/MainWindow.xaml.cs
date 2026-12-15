using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.Core.Notes;
using UnderMyDesk.Core.Placement;

namespace UnderMyDesk.App.Views;

public partial class MainWindow : Window
{
    internal const double ExpandedPaneWidth = 180;
    internal const double CompactPaneWidth = 48;

    /// <summary>
    /// Below this window width the menu shows icons only, whatever the setting says: the expanded menu would leave the
    /// views too little room.
    /// </summary>
    internal const double CompactBelow = 900;

    public const double DefaultWidth = 1040;
    public const double DefaultHeight = 700;

    static readonly TimeSpan PaneAnimation = TimeSpan.FromMilliseconds(150);

    readonly TrackerService _tracker;
    readonly Updater _updater;
    readonly Features? _features;
    TodayView? _today;
    HistoryView? _history;
    SettingsView? _settings;
#if DEBUG
    Develop.DevelopView? _develop;
#endif
    bool _narrow;
    bool _paneOpen;
    WindowState _stateBeforeMinimized = WindowState.Normal;

    public MainWindow(TrackerService tracker, Updater updater, Features? features = null)
    {
        _tracker = tracker;
        _updater = updater;
        _features = features;
        InitializeComponent();
        Title = AppInfo.WindowTitle(AppInfo.Version);
        if (Theme.WindowFrame.Apply(this, CaptionButtons))
            TitleBar.Visibility = Visibility.Visible;
        SourceInitialized += (_, _) => Theme.ThemeWatcher.ApplyTitleBar(this);
#if DEBUG
        DevelopNav = Develop.DevelopMenu.Add(NavItems, SettingsNav, Nav_Checked);
#endif
        ShowSection("Today");
        UpdatePane();
        SizeChanged += (_, _) => UpdateNarrow();
        StateChanged += (_, _) =>
        {
            if (WindowState != WindowState.Minimized)
                _stateBeforeMinimized = WindowState;
        };
        Taskbar = new TaskbarButton(this, tracker);
        updater.PropertyChanged += OnUpdaterChanged;
        tracker.PropertyChanged += OnTrackerChanged;
        Closed += (_, _) =>
        {
            updater.PropertyChanged -= OnUpdaterChanged;
            tracker.PropertyChanged -= OnTrackerChanged;
        };
        WhatsNew.CloseRequested += CloseWhatsNew;
        WhatsNew.RestartRequested += () =>
        {
            CloseWhatsNew();
            _updater.RestartToUpdate();
        };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
                CloseWhatsNew();
        };
        UpdateUpdateBar();
    }

    void OnTrackerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TrackerService.NotesSeenVersion))
            UpdateUpdateBar();
    }

    // The version whose bar was closed. A newer download shows the bar again.
    string? _updateBarClosedFor;

    void OnUpdaterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(Updater.IsReady) or nameof(Updater.NewVersion)))
            return;
        UpdateUpdateBar();
        // Open notes of a waiting update follow it: a newer download replaces them.
        if (WhatsNew.Notes is { IsUpdate: true } open && IsWhatsNewOpen)
        {
            if (!_updater.IsReady || _updater.NewVersion is null)
                CloseWhatsNew();
            else if (_updater.NewVersion != open.Version)
                WhatsNew.Show(WhatsNewNotes.ForUpdate(_updater.NewVersion, _updater.PendingNotes));
        }
    }

    void UpdateUpdateBar()
    {
        var show = _updater.IsReady && _updater.NewVersion != _updateBarClosedFor;
        UpdateText.Text = UpdateMessage(_updater.NewVersion);
        UpdateBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

        UpdatedText.Text = UpdatedMessage(AppInfo.Version);
        UpdatedBar.Visibility = WhatsNewNotice.ShowsUpdatedBar(_tracker.NotesSeenVersion, AppInfo.Version)
            ? Visibility.Visible
            : Visibility.Collapsed;
        UpdatedBar.Margin = new Thickness(0, 0, 0, show ? 8 : 20);
    }

    internal static string UpdateMessage(string? version) =>
        $"Under My Desk {version} is ready. Restart to install it. A walk in progress carries on.";

    internal static string UpdatedMessage(string version) => $"Under My Desk was updated to {version}.";

    void UpdateRestart_Click(object sender, RoutedEventArgs e) => _updater.RestartToUpdate();

    void UpdateNotes_Click(object sender, RoutedEventArgs e)
    {
        if (_updater.NewVersion is { } version)
            ShowWhatsNew(WhatsNewNotes.ForUpdate(version, _updater.PendingNotes));
    }

    void UpdatedNotes_Click(object sender, RoutedEventArgs e) => ShowCurrentNotes();

    void UpdatedClose_Click(object sender, RoutedEventArgs e) => _tracker.SetNotesSeenVersion(AppInfo.Version);

    /// <summary>What's new for the version that runs, from the notes built into the app.</summary>
    public void ShowCurrentNotes() => ShowWhatsNew(WhatsNewNotes.ForCurrent(AppInfo.Version, AppInfo.ReleaseNotes));

    // Where the focus was before What's new opened, to put it back when it closes.
    IInputElement? _focusBeforeWhatsNew;

    internal bool IsWhatsNewOpen => WhatsNew.Visibility == Visibility.Visible;

    /// <summary>
    /// Shows the notes over the window and moves the focus into them. Opening the notes of the version that runs
    /// counts as seeing them, so the bar that says the app was updated goes away.
    /// </summary>
    public void ShowWhatsNew(WhatsNewNotes notes)
    {
        ClosePane();
        if (!IsWhatsNewOpen)
            _focusBeforeWhatsNew = FocusManager.GetFocusedElement(this);
        WhatsNew.Show(notes);
        WhatsNew.Visibility = Visibility.Visible;
        if (!notes.IsUpdate && notes.Version == AppInfo.Version)
            _tracker.SetNotesSeenVersion(notes.Version);
        // A control takes focus only once it is laid out as visible.
        UpdateLayout();
        WhatsNew.StartButton.Focus();
    }

    public void CloseWhatsNew()
    {
        if (!IsWhatsNewOpen)
            return;
        WhatsNew.Visibility = Visibility.Collapsed;
        var before = _focusBeforeWhatsNew;
        _focusBeforeWhatsNew = null;
        // The button that opened the notes may be gone with its bar; the menu item of the page is still there.
        if (before is UIElement { IsVisible: true, Focusable: true } element)
            element.Focus();
        else if (before is ContentElement { Focusable: true } content && IsShown(content))
            content.Focus();
        else
            CheckedNav()?.Focus();
    }

    static bool IsShown(ContentElement element) =>
        LogicalTreeHelper.GetParent(element) switch
        {
            UIElement ui => ui.IsVisible,
            ContentElement inner => IsShown(inner),
            _ => false,
        };

    RadioButton? CheckedNav() => new[] { TodayNav, HistoryNav, SettingsNav }.FirstOrDefault(n => n.IsChecked == true);

    void UpdateClose_Click(object sender, RoutedEventArgs e)
    {
        _updateBarClosedFor = _updater.NewVersion;
        UpdateUpdateBar();
    }

    internal TaskbarButton Taskbar { get; }

#if DEBUG
    /// <summary>The menu item of the Develop page, which only Debug builds have.</summary>
    internal RadioButton DevelopNav { get; }
#endif

    /// <summary>Section the window currently shows: "Today", "History" or "Settings".</summary>
    public string CurrentSection { get; private set; } = "Today";

    /// <summary>
    /// Switches to a section: "Today", "History" or "Settings", or "Pads", "Data" or "About" to scroll Settings there.
    /// Unknown names fall back to Today.
    /// </summary>
    public void ShowSection(string? section)
    {
        var nav = section switch
        {
            "History" => HistoryNav,
#if DEBUG
            "Develop" => DevelopNav,
#endif
            "Settings" or "Pads" or "Data" or "About" => SettingsNav,
            _ => TodayNav
        };
        // Checking the radio button raises Checked, which swaps the content.
        if (nav.IsChecked == true)
            ApplyNav(nav);
        else
            nav.IsChecked = true;
        if (section is "Pads" or "Data" or "About")
            _settings?.ScrollTo(section);
    }

    /// <summary>Switches to Settings and scrolls to the pads.</summary>
    public void ShowPads() => ShowSection("Pads");

    void Nav_Checked(object sender, RoutedEventArgs e)
    {
        ApplyNav((RadioButton)sender);
        ClosePane();
    }

    /// <summary>True while the menu shows icons only.</summary>
    internal bool IsPaneCompact => Theme.NavPane.GetIsCompact(NavItems);

    /// <summary>True while the expanded menu lies over the content of a narrow window.</summary>
    internal bool IsPaneOpen => _paneOpen;

    void PaneToggle_Click(object sender, RoutedEventArgs e)
    {
        // A narrow window has no room to dock the expanded menu, so it opens over the content instead, and the
        // setting is left alone.
        if (_narrow)
            _paneOpen = !_paneOpen;
        else
            _tracker.SetNavCollapsed(!_tracker.NavCollapsed);
        UpdatePane();
    }

    void UpdateNarrow()
    {
        var narrow = ActualWidth < CompactBelow;
        if (narrow == _narrow)
            return;
        _narrow = narrow;
        _paneOpen = false;
        UpdatePane();
    }

    void Content_PreviewMouseDown(object sender, MouseButtonEventArgs e) => ClosePane();

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape && IsWhatsNewOpen)
        {
            CloseWhatsNew();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _paneOpen)
        {
            ClosePane();
            e.Handled = true;
        }
    }

    void ClosePane()
    {
        if (!_paneOpen)
            return;
        _paneOpen = false;
        UpdatePane();
    }

    void UpdatePane()
    {
        var docked = _narrow || _tracker.NavCollapsed ? CompactPaneWidth : ExpandedPaneWidth;
        var shown = _paneOpen ? ExpandedPaneWidth : docked;
        var compact = shown == CompactPaneWidth;
        Theme.NavPane.SetIsCompact(NavItems, compact);
        PaneBackdrop.Visibility = _paneOpen ? Visibility.Visible : Visibility.Collapsed;
        var name = compact ? "Expand menu" : "Collapse menu";
        PaneToggle.ToolTip = name;
        AutomationProperties.SetName(PaneToggle, name);
        var animate = IsLoaded && SystemParameters.ClientAreaAnimation;
        Resize(PaneSpace, docked, animate);
        Resize(Pane, shown, animate);
    }

    static void Resize(FrameworkElement element, double width, bool animate)
    {
        var from = element.Width;
        element.Width = width;
        if (!animate || from == width)
        {
            element.BeginAnimation(WidthProperty, null);
            return;
        }
        element.BeginAnimation(WidthProperty, new DoubleAnimation(from, width, PaneAnimation)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        });
    }

    void ApplyNav(RadioButton nav)
    {
        CurrentSection = (string)nav.Tag;
        SectionHost.Content = CurrentSection switch
        {
            "Today" => _today ??= new TodayView(_tracker),
            "History" => _history ??= new HistoryView(_tracker),
#if DEBUG
            "Develop" => _develop ??= new Develop.DevelopView(_tracker),
#endif
            _ => _settings ??= NewSettingsView(),
        };
    }

    SettingsView NewSettingsView()
    {
        var view = new SettingsView(_tracker, _updater, _features);
        view.WhatsNewRequested += ShowCurrentNotes;
        return view;
    }

    /// <summary>
    /// Shows the window in front. A hidden window comes back where it was last time, maximised if it was; a
    /// minimised one is restored.
    /// </summary>
    public void ShowAndActivate()
    {
        var state = IsVisible ? StateOnShow(WindowState, _stateBeforeMinimized) : RestorePlacement();
        // Set before Show as well, so a hidden window doesn't appear at its normal size first.
        WindowState = state;
        Show();
        WindowState = state;
        Activate();
    }

    internal static WindowState StateOnShow(WindowState current, WindowState beforeMinimized) =>
        current == WindowState.Minimized ? beforeMinimized : current;

    /// <summary>
    /// Moves the hidden window to its saved bounds, or a safe place when they are off screen now, and returns the
    /// state to show it in.
    /// </summary>
    WindowState RestorePlacement()
    {
        var saved = _tracker.MainWindowPlacement;
        var handle = new WindowInteropHelper(this).EnsureHandle();
        // The bounds below are the normal ones, so the window must not be maximised while they are set.
        WindowState = WindowState.Normal;
        if (WindowFit.Place(saved?.Bounds, Monitors.All(), new DipSize(MinWidth, MinHeight),
                new DipSize(DefaultWidth, DefaultHeight)) is { } bounds)
        {
            // Moving onto a monitor with another scale makes Windows rescale the window, so the second call puts
            // the exact size back.
            for (var i = 0; i < 2; i++)
                SetWindowPos(handle, IntPtr.Zero, bounds.Left, bounds.Top, bounds.Width, bounds.Height,
                    NoZOrder | NoActivate | NoOwnerZOrder);
        }
        return saved?.Maximized == true ? WindowState.Maximized : WindowState.Normal;
    }

    /// <summary>Stores where the window is: its normal bounds in device pixels, and whether it is maximised.</summary>
    internal void SavePlacement()
    {
        var bounds = RestoreBounds;
        if (bounds.IsEmpty || PresentationSource.FromVisual(this)?.CompositionTarget is not { } target)
            return;
        var device = target.TransformToDevice;
        var maximized = StateOnShow(WindowState, _stateBeforeMinimized) == WindowState.Maximized;
        _tracker.SetMainWindowPlacement(new WindowPlacement(
            (int)Math.Round(bounds.Left * device.M11), (int)Math.Round(bounds.Top * device.M22),
            (int)Math.Round(bounds.Width * device.M11), (int)Math.Round(bounds.Height * device.M22), maximized));
    }

    const uint NoZOrder = 0x0004;
    const uint NoActivate = 0x0010;
    const uint NoOwnerZOrder = 0x0200;

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        SavePlacement();
        // The app lives in the tray, so closing only hides the window.
        if (App.IsShuttingDown)
            return;
        e.Cancel = true;
        Hide();
        ClosedToTray?.Invoke();
    }

    /// <summary>Raised when the user closes the window, which only hides it while the app goes on in the tray.</summary>
    public event Action? ClosedToTray;
}
