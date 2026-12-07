using System.Globalization;
using System.IO;
using FluentAssertions;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Data;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>
/// One STA thread with a WPF Application for all smoke tests. WPF objects belong to the thread that made them, so
/// every test runs its UI work here.
/// </summary>
internal static class UiThread
{
    static readonly Lazy<Dispatcher> Dispatcher = new(Start);
    static TrackerService? s_tracker;

    public static string DataFolder { get; } = Path.Combine(Path.GetTempPath(), "undermydesk-smoke-" + Guid.NewGuid().ToString("N"));

    // Runs before any test touches the app, so nothing (log, database, settings) ever reaches %LOCALAPPDATA%. The
    // texts follow the regional format, so the tests pin one: en-GB, without the overrides of this machine.
    [ModuleInitializer]
    internal static void RedirectDataFolder()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("en-GB");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
        SettingsStore.DataFolder = DataFolder;
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                Directory.Delete(DataFolder, true);
            }
            catch
            {
            }
        };
    }

    public static void Run(Action action) => Dispatcher.Value.Invoke(action);

    static Dispatcher Start()
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            if (Application.Current is null)
                _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            ready.Set();
            System.Windows.Threading.Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "smoke-ui",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    }

    /// <summary>Merges the shared styles and the given theme into the application resources, like App.xaml and ThemeWatcher do.</summary>
    public static void UseTheme(string theme)
    {
        var merged = Application.Current.Resources.MergedDictionaries;
        merged.Clear();
        merged.Add(Load("Theme/Styles.xaml"));
        merged.Add(Load($"Theme/{theme}.xaml"));
    }

    /// <summary>Replaces only the Light/Dark dictionary, as ThemeWatcher does when Windows switches theme.</summary>
    public static void SwapTheme(string theme)
    {
        var merged = Application.Current.Resources.MergedDictionaries;
        var current = merged.Single(d => d.Source?.OriginalString.EndsWith("Light.xaml") == true
            || d.Source?.OriginalString.EndsWith("Dark.xaml") == true);
        merged.Remove(current);
        merged.Add(Load($"Theme/{theme}.xaml"));
    }

    static ResourceDictionary Load(string path) =>
        new() { Source = new Uri($"/UnderMyDesk;component/{path}", UriKind.Relative) };

    /// <summary>What the URTM028 reports once it has connected.</summary>
    public static PadEntry Urtm028 { get; } = new(0x545000274406)
    {
        LocalName = "URTM028",
        Manufacturer = "UREVO",
        Model = "URTM028",
        Firmware = "V90.04.11",
        ProtocolId = "fff0",
    };

    /// <summary>A tracker on a temporary database with a walk today and the URTM028 as its pad. Never started.</summary>
    public static TrackerService Tracker()
    {
        if (s_tracker is not null)
            return s_tracker;
        Path.GetFullPath(SettingsStore.DataFolder).Should().StartWith(Path.GetFullPath(Path.GetTempPath()));
        var tracker = NewTracker([Urtm028]);
        var start = new DateTimeOffset(DateTime.Today.AddHours(Math.Min(DateTime.Now.Hour, 8)));
        var id = tracker.Repository.Insert(new Walk(0, start, start.AddMinutes(30), 1800, 2400, 3200, 95));
        tracker.Repository.AddSample(id, new Sample(start.AddSeconds(10), 3.2, 10, 9, 14, 0.5));
        tracker.ReloadToday();
        s_tracker = tracker;
        return tracker;
    }

    /// <summary>
    /// A tracker with these pads on its own empty database in the temporary data folder. Never started; settings are
    /// not saved.
    /// </summary>
    public static TrackerService NewTracker(IReadOnlyList<PadEntry> pads, IClock? clock = null)
    {
        // Fixed units, so the tests do not depend on the region of the machine. The notes of this version count as
        // seen, so the main window shows no bar about an update.
        var settings = new AppSettings { Pads = pads, Units = new(), NotesSeenVersion = AppInfo.Version };
        var db = Path.Combine(DataFolder, $"tracker-{Guid.NewGuid():N}.db");
        return new TrackerService(settings, new WalkRepository(db), clock ?? new SystemClock(),
            new PadService(settings, () => true));
    }

    /// <summary>
    /// Keeps the dispatcher running for a while, so timers on the UI thread can fire. Only for checks that something
    /// has not happened yet; to wait for something to happen, use <see cref="WaitUntil"/>.
    /// </summary>
    public static void Wait(TimeSpan duration)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = duration };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    /// <summary>
    /// Keeps the dispatcher running until <paramref name="done"/> holds, or for at most five seconds. Animations and
    /// timers take longer on a busy machine, so tests wait for the end state, not for a fixed time. The assertions
    /// that follow report a timeout.
    /// </summary>
    public static void WaitUntil(Func<bool> done)
    {
        var end = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (!done() && DateTime.UtcNow < end)
            Wait(TimeSpan.FromMilliseconds(10));
    }

    /// <summary>Runs everything the dispatcher has queued, deferred bindings, layout and rendering included.</summary>
    public static void Idle() =>
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    /// <summary>Lays the element out at the given size, which applies templates and evaluates bindings.</summary>
    public static void Layout(UIElement element, double width = 1040, double height = 700)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
    }
}
