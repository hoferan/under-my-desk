using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using H.NotifyIcon;
using UnderMyDesk.App.Services;
using UnderMyDesk.Core.Text;

namespace UnderMyDesk.App;

/// <summary>
/// The tray icon and its menu. Its data context is the tracker service. While an update waits, the menu offers to
/// restart into it and the tooltip says so.
/// </summary>
public sealed partial class TrayIcon : ResourceDictionary, IDisposable
{
    readonly TaskbarIcon _icon;
    readonly TrackerService _tracker;
    readonly Updater _updater;

    public TrayIcon(TrackerService tracker, Updater? updater = null)
    {
        InitializeComponent();
        _tracker = tracker;
        _updater = updater ?? Updater.NotInstalled;
        _icon = (TaskbarIcon)this["TrayIcon"];
        _icon.DataContext = tracker;
        using (var stream = Theme.AppIcon.Open())
            _icon.Icon = new System.Drawing.Icon(stream, SmallIconSize, SmallIconSize);
        tracker.PropertyChanged += OnTrackerChanged;
        _updater.PropertyChanged += OnUpdaterChanged;
        UpdateToolTip();
        UpdateRestartItem();
        // Efficiency mode would throttle the process, which also runs the BLE connection.
        _icon.ForceCreate(enablesEfficiencyMode: false);
    }

    void OnTrackerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TrackerService.Today) or nameof(TrackerService.ConnectionStatus)
            or nameof(TrackerService.RegionalFormat))
            UpdateToolTip();
    }

    void OnUpdaterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Updater.IsReady))
        {
            UpdateToolTip();
            UpdateRestartItem();
        }
    }

    void UpdateToolTip() =>
        _icon.ToolTipText = ToolTip(_tracker, _updater.IsReady, AppInfo.IsSourceBuild(AppInfo.Version));

    /// <summary>
    /// Today's steps and the pad state. A build from source starts with "Under My Desk [DEV]", as its window title
    /// does, so it can't be taken for the installed app.
    /// </summary>
    internal static string ToolTip(TrackerService tracker, bool updateReady = false, bool sourceBuild = false) =>
        (sourceBuild ? "Under My Desk [DEV]\n" : "")
        + $"{Fmt.Count(tracker.Today.Steps, "step")} today\n{tracker.ConnectionStatus.Short}"
        + (updateReady ? "\nUpdate ready" : "");

    /// <summary>The "Restart to update" item, shown only while an update waits.</summary>
    internal MenuItem RestartItem =>
        _icon.ContextMenu.Items.OfType<MenuItem>().Single(item => "Restart".Equals(item.Tag));

    void UpdateRestartItem() =>
        RestartItem.Visibility = _updater.IsReady ? Visibility.Visible : Visibility.Collapsed;

    const int SmCxSmIcon = 49;

    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int index);

    // The tray shows small icons; asking for that size picks the frame drawn for it instead of a scaled one.
    static int SmallIconSize => GetSystemMetrics(SmCxSmIcon) is > 0 and var size ? size : 16;

    static App CurrentApp => (App)Application.Current;

    void Tray_LeftMouseUp(object sender, RoutedEventArgs e) => CurrentApp.ShowMainWindow();

    void Open_Click(object sender, RoutedEventArgs e) => CurrentApp.ShowMainWindow();

    void Settings_Click(object sender, RoutedEventArgs e) => CurrentApp.ShowMainWindow("Settings");

    void Restart_Click(object sender, RoutedEventArgs e) => _updater.RestartToUpdate();

    void Quit_Click(object sender, RoutedEventArgs e) => App.Quit();

    public void Dispose()
    {
        _tracker.PropertyChanged -= OnTrackerChanged;
        _updater.PropertyChanged -= OnUpdaterChanged;
        _icon.Dispose();
    }
}
