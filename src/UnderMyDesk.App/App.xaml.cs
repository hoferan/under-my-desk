using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.App.Theme;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Features;
using UnderMyDesk.Core.Notes;
using UnderMyDesk.Core.Setup;
using UnderMyDesk.Data;

namespace UnderMyDesk.App;

public partial class App : Application
{
    SingleInstance? _instance;
    TrayIcon? _tray;
    MainWindow? _mainWindow;
    OverlayWindow? _overlay;
    ThemeWatcher? _theme;
    Toasts? _toasts;
    TrackerService? _tracker;
    bool _sessionEnding;
    // Arguments for a new instance started once this one has exited; null when the app just quits.
    string[]? _restartArgs;
    // Set when this start follows a restore that failed; Settings > Data shows it.
    string? _restoreError;

    const string RestoreFailedArg = "--restore-failed";

    /// <summary>Replaced at startup when the app runs from a Velopack install.</summary>
    public static Updater Updater { get; internal set; } = Updater.NotInstalled;

    /// <summary>The experimental feature switches. Set at startup, before any window opens.</summary>
    public static Features Features { get; internal set; } = null!;

    /// <summary>True once <see cref="Quit"/> was called, so the main window closes instead of hiding.</summary>
    public static bool IsShuttingDown { get; private set; }

    public static void Quit()
    {
        (Current as App)?._mainWindow?.SavePlacement();
        IsShuttingDown = true;
        Current.Shutdown();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Windows starts the app for a click on one of its toasts when it isn't running. The click's arguments come
        // in shortly after, and go to the first instance if one runs after all.
        var launchedByClick = ToastClicks.LaunchedByClick;
        var message = "";
        if (launchedByClick)
        {
            ToastClicks.Listen();
            message = ToastClicks.TakeLaunchArgument(TimeSpan.FromSeconds(2)) ?? "";
        }
        _instance = SingleInstance.TryClaim(message);
        if (_instance is null)
        {
            Log.Write("second instance signalled the first, exiting");
            IsShuttingDown = true;
            Shutdown();
            return;
        }

        Log.TruncateIfLarge();
        Log.LogFrames = e.Args.Contains("--log-frames");
        Log.Write($"startup (frame logging {(Log.LogFrames ? "on" : "off")}{(launchedByClick ? ", from a toast" : "")})");
        ToastClicks.Listen();
        // One failing view must not end tracking, so UI thread exceptions are logged and swallowed.
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Write($"unhandled: {args.Exception}");
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log.Write($"unhandled: {args.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, args) => Log.Write($"unobserved task exception: {args.Exception}");

        Updater = Updater.ForThisApp();
        if (Updater.ApplyPendingAtStart(e.Args.Contains(Updater.RestartedForUpdateArg), ReleaseInstance))
            return;
        if (_instance is null)
        {
            // Installing failed after the instance was released.
            _instance = SingleInstance.TryClaim();
            if (_instance is null)
            {
                Log.Write("another instance started while the update failed, exiting");
                IsShuttingDown = true;
                Shutdown();
                return;
            }
        }

        var settings = SettingsStore.Load();
        var theme = new ThemeWatcher(this, settings.Theme);
        _theme = theme;
        var pads = new PadService(settings);
        var welcomeShown = FirstRun.ShowWelcome(settings.SetupDone, settings.Pads.Count);
        // Decided before the welcome screen marks the setup as done.
        var notesAtStart = WhatsNewNotice.AtStart(settings.NotesSeenVersion, firstRun: welcomeShown, AppInfo.Version);
        var welcomeFinished = false;
        if (welcomeShown)
        {
            var welcome = new WelcomeViewModel(settings, pads, () => SettingsStore.TrySave(settings), mode => theme.Mode = mode);
            new WelcomeWindow(welcome).ShowDialog();
            welcomeFinished = welcome.Finished;
        }
        else
        {
            // Settings with a pad from before the welcome screen count as set up. Saved with the next change.
            settings.SetupDone = true;
        }

#if !DEBUG
        // Debug builds leave the Run key alone, so a dev build never replaces the installed exe there.
        Autostart.Set(settings.StartWithWindows);
#endif
        var tracker = new TrackerService(settings, pads);
        _tracker = tracker;
        if (notesAtStart == NotesAtStart.MarkSeen)
            tracker.SetNotesSeenVersion(AppInfo.Version);
        tracker.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(TrackerService.Theme))
                theme.Mode = tracker.Theme;
        };
        _tracker.Start();
        Features = new Features(tracker, FeatureFlags.All, AppInfo.Version);
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        // Set here, not at creation: the pending update is installed before the settings are read.
        Updater.Previews = settings.PreviewBuilds;
        Updater.Start();
        _toasts = new Toasts(_tracker, Updater);
        _tray = new TrayIcon(_tracker, Updater);
        _overlay = new OverlayWindow(_tracker);
        if (e.Args.Contains(RestoreFailedArg))
        {
            _restoreError = BackupViewModel.RestoreFailed;
            ShowMainWindow("Data");
        }
        else if (FirstRun.WindowAtStart(welcomeShown, welcomeFinished, settings.OpenWindowOnStart) is var window
            && window != StartWindow.None)
            ShowMainWindow(window switch
            {
                StartWindow.Today => "Today",
                StartWindow.Pads => "Pads",
                _ => null,
            });
        _instance.Listen(text => Dispatcher.BeginInvoke(() => Run(AppCommand.Parse(text), "another instance")));
        ToastClicks.Handle(text => Dispatcher.BeginInvoke(() => Run(AppCommand.Parse(text), "a toast")));
        if (message != "")
            Run(AppCommand.Parse(message), "the toast that started the app");
    }

    void Run(AppCommand command, string from)
    {
        if (IsShuttingDown)
            return;
        Log.Write($"{command.Format()} requested by {from}");
        if (command.RestartsNow(Updater.IsReady))
            Updater.RestartToUpdate();
        else
            ShowMainWindow(command.WindowSection);
    }

    void ReleaseInstance()
    {
        _instance?.Dispose();
        _instance = null;
    }

    /// <summary>
    /// Shows the main window, creating it on first use. <paramref name="section"/> (one of
    /// <see cref="AppCommand.Sections"/>) switches the view; null keeps the one shown last (Today on first use).
    /// </summary>
    public void ShowMainWindow(string? section = null)
    {
        if (IsShuttingDown || _tracker is null)
            return;
        if (_mainWindow is null)
        {
            _mainWindow = new MainWindow(_tracker, Updater, Features);
            _mainWindow.ClosedToTray += () => _toasts?.ShowTrayHint();
        }
        if (section is not null)
            _mainWindow.ShowSection(section);
        _mainWindow.ShowAndActivate();
    }

    /// <summary>
    /// Stops tracking, which saves the open walk, puts the backup's files in place and restarts the app. When the
    /// files can't be replaced the old ones stay, and the restarted app says so under Settings > Data.
    /// </summary>
    internal async Task RestoreAndRestart(string zipPath)
    {
        if (_tracker is null || IsShuttingDown)
            return;
        Log.Write("restoring a backup, tracking stops");
        // From here on this run must not write its settings over the restored ones.
        SettingsStore.Frozen = true;
        await _tracker.DisposeAsync();
        try
        {
            var info = DataBackup.Restore(zipPath, SettingsStore.DbPath, SettingsStore.SettingsPath);
            Log.Write($"restored the backup from {info.CreatedAt:yyyy-MM-dd HH:mm}, restarting");
            _restartArgs = [];
        }
        catch (Exception ex)
        {
            Log.Write($"restoring failed, restarting with the old data: {ex}");
            _restartArgs = [RestoreFailedArg];
        }
        Quit();
    }

    /// <summary>The error of a failed restore before this start, once.</summary>
    internal string? TakeRestoreError()
    {
        var error = _restoreError;
        _restoreError = null;
        return error;
    }

    void StartAgain(string[] args)
    {
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            foreach (var arg in args)
                start.ArgumentList.Add(arg);
            Process.Start(start);
        }
        catch (Exception ex)
        {
            Log.Write($"restarting failed: {ex.Message}");
        }
    }

    // Raised on the UI thread when subscribed there; Invoke covers the other case and finishes before Windows sleeps.
    void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e) => Dispatcher.Invoke(() =>
    {
        if (IsShuttingDown || _tracker is null)
            return;
        if (e.Mode == PowerModes.Suspend)
            _tracker.OnSuspend();
        else if (e.Mode == PowerModes.Resume)
            _tracker.OnResume();
    });

    // Windows Settings > Time & language > Region: numbers, times, dates and weeks follow the new format.
    void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.Locale)
            return;
        Dispatcher.BeginInvoke(() =>
        {
            if (!IsShuttingDown)
                _tracker?.OnRegionalFormatChanged();
        });
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _sessionEnding = true;
        // Windows raises no Closing when the session ends, so the main window stores its place here.
        _mainWindow?.SavePlacement();
        Log.Write($"Windows session ending ({e.ReasonSessionEnding})");
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        IsShuttingDown = true;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        // Blocks the UI thread. The tracker writes the open walk before its first await; the rest is the BLE
        // disconnect, whose events are marshalled with BeginInvoke and so cannot deadlock here. The timeout caps a
        // hung WinRT call.
        _tracker?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        _toasts?.Dispose();
        _overlay?.Close();
        _tray?.Dispose();
        _theme?.Dispose();
        _instance?.Dispose();
        Updater.Dispose();
        Log.Write("exit");
        // A restart after a restore leaves a waiting update to the next start. Only the instance that tracked applies
        // an update; a second one exits while the first keeps running.
        if (_restartArgs is not null)
            StartAgain(_restartArgs);
        else if (_tracker is not null)
            Updater.ApplyOnExit(_sessionEnding);
        base.OnExit(e);
    }
}
