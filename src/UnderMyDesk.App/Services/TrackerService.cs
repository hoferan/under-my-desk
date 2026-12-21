using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using UnderMyDesk.App.Settings;
using UnderMyDesk.Core.Appearance;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Placement;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Units;
using UnderMyDesk.Data;

namespace UnderMyDesk.App.Services;

/// <summary>
/// Feeds pad frames into the session tracker, saves walks and keeps today's totals. Owns the settings other than
/// the pad list, which <see cref="Pads"/> owns.
/// Create it on the UI thread: all tracker, database and property work runs there.
/// </summary>
public sealed class TrackerService : ObservableObject, IAsyncDisposable
{
    static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(10);

    readonly IClock _clock;
    readonly DispatcherTimer _timer;
    readonly FrameWatch _frames;
    // The pad service's view; during a walk Connected also needs recent frames.
    bool _padConnected;
    SessionTracker _tracker;
    // The pad whose counters _tracker follows. Null until a pad connects, unless an open walk named its pad.
    ulong? _trackerPad;
    bool _stopped;

    IReadOnlyList<Walk> _savedToday = [];
    DateOnly _savedDay;
    int _previousSteps;
    DateTimeOffset? _lastUpdateWrite;
    // Walks ended during a tracker call; WalkSaved is raised once CurrentWalk and Today are up to date.
    readonly List<Walk> _endedWalks = [];

    PadFrame? _live;
    DateTimeOffset? _lastFrameAt;
    Walk? _currentWalk;
    PadEntry? _currentWalkPad;
    DayTotals _today;
    bool _connected;
    IReadOnlyList<Walk> _todayWalks = [];
    PadStateMessage _connectionStatus;

    public TrackerService(AppSettings settings, PadService pads)
        : this(settings, new WalkRepository(SettingsStore.DbPath),
            new SystemClock(), pads)
    {
    }

    internal TrackerService(AppSettings settings, WalkRepository repository, IClock clock, PadService pads)
    {
        Settings = settings;
        Repository = repository;
        Pads = pads;
        _clock = clock;
        _frames = new FrameWatch(clock);
        Walk? open = null;
        TryRepo("open database", () =>
        {
            Repository.EnsureCreated(Settings.ConsoleUnitOf);
            var closed = Repository.CloseOpenWalksExceptNewest();
            if (closed > 0)
                Log.Write($"ended {closed} older open walk(s) by timeout");
            open = Repository.GetOpenWalk();
        });

        // Without an open walk the baseline depends on which pad connects, so it is loaded then.
        _tracker = Hook(new SessionTracker(_clock, open));
        _trackerPad = open?.PadAddress;
        if (open is not null)
            Log.Write(_tracker.Current is null
                ? $"open walk {open.Id} was idle too long, ending it"
                : $"resuming open walk {open.Id}");
        _currentWalk = _tracker.Current;
        _currentWalkPad = FindCurrentWalkPad();

        _savedDay = LocalToday();
        LoadSaved();
        _today = ComputeToday();
        _todayWalks = BuildTodayWalks();
        _previousSteps = _today.Steps;

        Pads.FrameReceived += OnFrame;
        Pads.ConsoleUnitChanged += OnConsoleUnitChanged;
        Pads.PropertyChanged += OnPadsChanged;
        _padConnected = _connected = Pads.Connected;
        if (_padConnected)
            _frames.Connected();
        _connectionStatus = ComputeConnectionStatus();
        _timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => OnTick();
    }

    public event Action<Walk>? WalkSaved;
    public event Action<DayTotals>? GoalReached;

    /// <summary>Read only: change settings through the methods here or on <see cref="Pads"/>.</summary>
    public AppSettings Settings { get; }
    public WalkRepository Repository { get; }
    public PadService Pads { get; }

    public PadFrame? Live
    {
        get => _live;
        private set
        {
            if (SetProperty(ref _live, value))
                OnPropertyChanged(nameof(IsRunning));
        }
    }

    public Walk? CurrentWalk
    {
        get => _currentWalk;
        private set => SetProperty(ref _currentWalk, value);
    }

    /// <summary>The pad of the open walk: the connected pad, else the one the walk was on. Null without a walk.</summary>
    public PadEntry? CurrentWalkPad
    {
        get => _currentWalkPad;
        private set => SetProperty(ref _currentWalkPad, value);
    }

    public DayTotals Today
    {
        get => _today;
        private set => SetProperty(ref _today, value);
    }

    /// <summary>The local day that <see cref="Today"/> and <see cref="TodayWalks"/> describe.</summary>
    public DateOnly Day => _savedDay;

    /// <summary>The time now, from the clock the tracker runs on.</summary>
    public DateTimeOffset Now => _clock.Now;

    /// <summary>
    /// Today's walks ordered by start, with the open walk's live values in place of its saved copy. Raises a change
    /// only when the list content differs.
    /// </summary>
    public IReadOnlyList<Walk> TodayWalks
    {
        get => _todayWalks;
        private set => SetProperty(ref _todayWalks, value);
    }

    /// <summary>
    /// A pad is connected and, while a walk is open, has sent a frame within <see cref="FrameWatch.StaleAfter"/>.
    /// Without a walk the link alone counts: an idle pad may send nothing at all.
    /// </summary>
    public bool Connected
    {
        get => _connected;
        private set
        {
            if (SetProperty(ref _connected, value))
                OnPropertyChanged(nameof(IsRunning));
        }
    }

    public bool IsRunning => Connected && Live?.Status is PadStatus.Running or PadStatus.Countdown;

    /// <summary>Bluetooth, the pads and the open walk in words, for Today and the tooltips.</summary>
    public PadStateMessage ConnectionStatus
    {
        get => _connectionStatus;
        private set => SetProperty(ref _connectionStatus, value);
    }

    /// <summary>
    /// When the pad was last heard from while <see cref="ConnectionStatus"/> says the connection is lost: its last
    /// frame, or the walk's last activity when no frame came since the app started. Null otherwise.
    /// </summary>
    public DateTimeOffset? ConnectionLostAt
    {
        get
        {
            if (ConnectionStatus.State != PadState.ConnectionLost || CurrentWalk is not { } walk)
                return null;
            if (_lastFrameAt is { } frame && frame >= walk.StartedAt)
                return frame;
            return walk.LastActiveAt ?? walk.StartedAt + TimeSpan.FromSeconds(walk.ElapsedSec);
        }
    }

    public bool ShowOverlay
    {
        get => Settings.ShowOverlay;
        set
        {
            if (Settings.ShowOverlay == value)
                return;
            Settings.ShowOverlay = value;
            SaveSettings();
            OnPropertyChanged();
        }
    }

    /// <summary>Whether the overlay keeps its details card open instead of showing it on hover.</summary>
    public bool OverlayPinned
    {
        get => Settings.OverlayPinned;
        set
        {
            if (Settings.OverlayPinned == value)
                return;
            Settings.OverlayPinned = value;
            SaveSettings();
            OnPropertyChanged();
        }
    }

    /// <summary>Whether the overlay shows only the ring and the step count until it is hovered.</summary>
    public bool OverlayCompact
    {
        get => Settings.OverlayCompact;
        set
        {
            if (Settings.OverlayCompact == value)
                return;
            Settings.OverlayCompact = value;
            SaveSettings();
            OnPropertyChanged();
        }
    }

    public int DailyGoal => Settings.DailyStepGoal;

    /// <summary>The units the views show. Stored values stay metric.</summary>
    public UnitPrefs Units => Settings.Units;

    /// <summary>Starts the timer and the connection to the known pads.</summary>
    public void Start()
    {
        _timer.Start();
        Pads.Start();
    }

    /// <summary>
    /// Applies a new daily goal. The goal-crossing baseline is reset, so changing the goal never raises
    /// <see cref="GoalReached"/> by itself; only steps walked afterwards can.
    /// </summary>
    public void SetDailyGoal(int goal)
    {
        if (!StepGoal.IsValid(goal))
        {
            Log.Write($"ignored daily goal {goal}: outside {StepGoal.Min}..{StepGoal.Max}");
            return;
        }
        if (Settings.DailyStepGoal == goal)
            return;
        Settings.DailyStepGoal = goal;
        SaveSettings();
        _previousSteps = Today.Steps;
        OnPropertyChanged(nameof(DailyGoal));
    }

    public void SetUnits(UnitPrefs units)
    {
        if (Settings.Units == units)
            return;
        Settings.Units = units;
        SaveSettings();
        OnPropertyChanged(nameof(Units));
    }

    /// <summary>
    /// The regional format of Windows, which numbers, times, dates and the first day of the week follow. Views
    /// refresh when it changes.
    /// </summary>
    public CultureInfo RegionalFormat => CultureInfo.CurrentCulture;

    /// <summary>Call when Windows changes the regional format; reads it again and refreshes every view.</summary>
    public void OnRegionalFormatChanged()
    {
        CultureInfo.CurrentCulture.ClearCachedData();
        UpdateConnectionStatus();
        OnPropertyChanged(nameof(RegionalFormat));
    }

    /// <summary>System, Light or Dark. The app applies a change to every window.</summary>
    public ThemeMode Theme => Settings.Theme;

    public void SetTheme(ThemeMode theme)
    {
        if (Settings.Theme == theme)
            return;
        Settings.Theme = theme;
        SaveSettings();
        OnPropertyChanged(nameof(Theme));
    }

    /// <summary>Where the main window was when it was last hidden or closed. Null until it has been open once.</summary>
    public WindowPlacement? MainWindowPlacement => Settings.MainWindow;

    public void SetMainWindowPlacement(WindowPlacement placement)
    {
        if (Settings.MainWindow == placement)
            return;
        Settings.MainWindow = placement;
        SaveSettings();
    }

    /// <summary>Whether the main window's menu shows icons only.</summary>
    public bool NavCollapsed => Settings.NavCollapsed;

    public void SetNavCollapsed(bool on)
    {
        if (Settings.NavCollapsed == on)
            return;
        Settings.NavCollapsed = on;
        SaveSettings();
        OnPropertyChanged(nameof(NavCollapsed));
    }

    /// <summary>Stores the choice; the caller applies it to Windows.</summary>
    public void SetStartWithWindows(bool on)
    {
        if (Settings.StartWithWindows == on)
            return;
        Settings.StartWithWindows = on;
        SaveSettings();
    }

    public void SetPreviewBuilds(bool on)
    {
        if (Settings.PreviewBuilds == on)
            return;
        Settings.PreviewBuilds = on;
        SaveSettings();
    }

    public void SetExperimentalAll(bool on)
    {
        if (Settings.ExperimentalAll == on)
            return;
        Settings.ExperimentalAll = on;
        SaveSettings();
    }

    public void SetExperimentalOn(IReadOnlyList<string> ids)
    {
        Settings.ExperimentalOn = ids;
        SaveSettings();
    }

    public void SetOpenWindowOnStart(bool on)
    {
        if (Settings.OpenWindowOnStart == on)
            return;
        Settings.OpenWindowOnStart = on;
        SaveSettings();
    }

    /// <summary>The version whose notes were opened, or whose "updated" bar was closed.</summary>
    public string? NotesSeenVersion => Settings.NotesSeenVersion;

    public void SetNotesSeenVersion(string version)
    {
        if (Settings.NotesSeenVersion == version)
            return;
        Settings.NotesSeenVersion = version;
        SaveSettings();
        OnPropertyChanged(nameof(NotesSeenVersion));
    }

    public void SetOverlayPosition(PixelPoint pill)
    {
        if (Settings.OverlayPill == pill)
            return;
        Settings.OverlayPill = pill;
        SaveSettings();
    }

    /// <summary>Returns true, and remembers the day, when the goal toast has not been shown today.</summary>
    public bool ClaimGoalToast()
    {
        var today = LocalToday();
        if (Settings.GoalToastShownOn == today)
            return false;
        Settings.GoalToastShownOn = today;
        SaveSettings();
        return true;
    }

    /// <summary>Returns true, and remembers it, the first time ever; the tray toast shows only once.</summary>
    public bool ClaimTrayHint()
    {
        if (Settings.TrayHintShown)
            return false;
        Settings.TrayHintShown = true;
        SaveSettings();
        return true;
    }

    void SaveSettings() => SettingsStore.TrySave(Settings);

    /// <summary>
    /// When today's steps reached the daily goal, from today's walks and their samples; null below the goal. A walk
    /// whose samples can't be read counts as walked at an even pace. Reads the database, so call it when the answer
    /// may have changed, not every second.
    /// </summary>
    public DateTimeOffset? GoalReachedAt()
    {
        if (Today.Steps < DailyGoal)
            return null;
        var walks = new List<(Walk, IReadOnlyList<Sample>)>();
        foreach (var walk in TodayWalks)
        {
            IReadOnlyList<Sample> samples = [];
            if (walk.Id != 0)
                TryRepo("load samples", () => samples = Repository.GetSamples(walk.Id, walk.StartedAt));
            walks.Add((walk, samples));
        }
        return GoalCrossing.Find(walks, DailyGoal);
    }

    /// <summary>
    /// Reloads today's saved walks after one was deleted or restored. Never raises <see cref="GoalReached"/>, so
    /// undoing a delete does not announce the goal a second time.
    /// </summary>
    public void ReloadToday()
    {
        SetDay(LocalToday());
        LoadSaved();
        _previousSteps = ComputeToday().Steps;
        RefreshToday();
    }

    void SetDay(DateOnly day)
    {
        if (day == _savedDay)
            return;
        _savedDay = day;
        OnPropertyChanged(nameof(Day));
    }

    void OnPadsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_stopped)
            return;
        if (e.PropertyName is nameof(PadService.ConnectedPad) or nameof(PadService.Pads))
            OnConnectionChanged();
        UpdateConnectionStatus();
    }

    void OnConnectionChanged()
    {
        CurrentWalkPad = FindCurrentWalkPad();
        if (Pads.ConnectedPad is { } pad)
        {
            if (!_padConnected)
                _frames.Connected();
            _padConnected = true;
            Connected = !FramesStopped;
            if (FollowPad(pad.Address))
                Refresh();
            return;
        }
        // On disconnect the walk keeps its last values; OnTick ends it once the pause limit has passed.
        _padConnected = false;
        _frames.Disconnected();
        Connected = false;
        // A frame from before the drop must not count as live once the next connection is up.
        Live = null;
    }

    // No frame for a while during a walk. Without a walk an idle pad may send nothing, so silence is normal then.
    bool FramesStopped => _tracker.Current is not null && _frames.IsStale;

    void UpdateConnectionStatus() => ConnectionStatus = ComputeConnectionStatus();

    PadStateMessage ComputeConnectionStatus()
    {
        var walk = _tracker.Current;
        var pad = Pads.ConnectedPad ?? FindCurrentWalkPad() ?? Pads.UnsupportedPad;
        TimeOnly? endsAt = null;
        if (walk is not null)
        {
            var lastActive = walk.LastActiveAt ?? walk.StartedAt + TimeSpan.FromSeconds(walk.ElapsedSec);
            endsAt = TimeOnly.FromDateTime(
                TimeZoneInfo.ConvertTime(lastActive + SessionTracker.PauseEndsWalkAfter, TimeZoneInfo.Local).DateTime);
        }
        return PadStateText.Describe(new PadFacts(Pads.Pads.Count, pad?.DisplayName ?? Pads.DisplayName,
            Pads.Bluetooth, Connected, Pads.UnsupportedPad is not null, walk is not null, IsRunning, endsAt));
    }

    void OnFrame(ulong pad, PadFrame frame)
    {
        if (_stopped)
            return;
        FollowPad(pad);
        _tracker.OnFrame(frame);
        _frames.Frame();
        _lastFrameAt = _clock.Now;
        Live = frame;
        if (_padConnected)
            Connected = true;
        Refresh();
    }

    /// <summary>
    /// Corrects the pad's saved walks, and the open walk and baseline when the tracker follows that pad, so they match
    /// the frames read in the new unit. Switching back undoes it.
    /// </summary>
    void OnConsoleUnitChanged(ulong pad, DistanceUnit from, DistanceUnit to)
    {
        if (_stopped)
            return;
        var factor = ConsoleUnits.Factor(from, to);
        var follows = _trackerPad == pad;
        // Saved first, so the database and the tracker are corrected from the same values.
        if (follows && _tracker.Current is { Id: not 0 } open)
            Save(open);
        TryRepo("correct the pad's distances", () =>
            Log.Write($"console unit {from} to {to}: corrected {Repository.ScaleDistancesOf(pad, factor)} walk(s)"));
        if (follows)
            _tracker.ScaleDistances(factor);
        // The speed shown was read in the old unit.
        Live = null;
        LoadSaved();
        Refresh();
    }

    /// <summary>Runs every second on the timer. Tests call it directly.</summary>
    internal void OnTick()
    {
        if (_stopped)
            return;
        // Windows can be slow to report a dropped link, for example after sleep. Live data that stopped coming is
        // shown as gone, while the walk still ends by the pause rule.
        if (Connected && FramesStopped)
        {
            Log.Write($"no frame from the pad for {FrameWatch.StaleAfter.TotalSeconds:0} s");
            Connected = false;
            Live = null;
        }
        _tracker.OnTick();
        Refresh();
    }

    /// <summary>Saves the open walk's latest values before Windows sleeps. The walk stays open.</summary>
    public void OnSuspend()
    {
        if (_stopped)
            return;
        Log.Write("going to sleep");
        if (_tracker.Current is { } open)
            Save(open);
    }

    /// <summary>After sleep the old link and advertisement watcher may be dead, so the connection starts over.</summary>
    public void OnResume()
    {
        if (_stopped)
            return;
        Log.Write("woke from sleep");
        Pads.Restart();
        OnTick();
    }

    void Refresh()
    {
        CurrentWalk = _tracker.Current;
        CurrentWalkPad = FindCurrentWalkPad();
        RefreshToday();
        UpdateConnectionStatus();
        RaiseWalksSaved();
    }

    PadEntry? FindCurrentWalkPad() =>
        _tracker.Current is null ? null : Pads.ConnectedPad ?? (_trackerPad is { } pad ? Pads.Find(pad) : null);

    /// <summary>
    /// Makes the session tracker follow <paramref name="pad"/>. Each pad has its own counters, so an open walk of
    /// another pad ends by timeout at its last activity, and a new tracker starts from this pad's last walk. An open
    /// walk saved without a pad is taken over. Returns true when the tracker changed.
    /// </summary>
    bool FollowPad(ulong pad)
    {
        if (_trackerPad == pad)
            return false;
        if (_trackerPad is null && _tracker.Current is not null)
        {
            _trackerPad = pad;
            return false;
        }

        // Ends a walk that timed out while the app was closed, or one that has paused too long.
        _tracker.OnTick();
        if (_tracker.Current is { } open)
        {
            var endedAt = open.LastActiveAt ?? open.StartedAt + TimeSpan.FromSeconds(open.ElapsedSec);
            Log.Write($"another pad connected, ending walk {open.Id}");
            OnWalkEnded(open with { EndedAt = endedAt, EndReason = WalkEndReason.Timeout });
        }
        Unhook(_tracker);
        Walk? lastEnded = null;
        TryRepo("load the pad's last walk", () => lastEnded = Repository.GetLastEndedWalk(pad));
        _tracker = Hook(new SessionTracker(_clock, null, lastEnded));
        _trackerPad = pad;
        return true;
    }

    SessionTracker Hook(SessionTracker tracker)
    {
        tracker.WalkStarted += OnWalkStarted;
        tracker.WalkUpdated += OnWalkUpdated;
        tracker.SampleDue += OnSampleDue;
        tracker.WalkEnded += OnWalkEnded;
        return tracker;
    }

    void Unhook(SessionTracker tracker)
    {
        tracker.WalkStarted -= OnWalkStarted;
        tracker.WalkUpdated -= OnWalkUpdated;
        tracker.SampleDue -= OnSampleDue;
        tracker.WalkEnded -= OnWalkEnded;
    }

    void OnWalkStarted(Walk walk)
    {
        Log.Write("walk started");
        _lastUpdateWrite = null;
        Save(walk);
    }

    void OnWalkUpdated(Walk walk, PadFrame frame)
    {
        var now = _clock.Now;
        if (_lastUpdateWrite is { } last && now - last < UpdateInterval)
            return;
        _lastUpdateWrite = now;
        Save(walk);
    }

    void OnSampleDue(Sample sample)
    {
        if (_tracker.Current is { Id: not 0 } walk)
            TryRepo("add sample", () => Repository.AddSample(walk.Id, sample));
    }

    void OnWalkEnded(Walk walk)
    {
        _lastUpdateWrite = null;
        if (BeltBlip.Is(walk))
        {
            Discard(walk);
            return;
        }
        var saved = Save(walk);
        Log.Write($"walk ended: {saved.Id}, {saved.Steps} steps, {saved.ElapsedSec} s");
        LoadSaved();
        _endedWalks.Add(saved);
    }

    void Discard(Walk walk)
    {
        Log.Write($"belt ran {walk.ElapsedSec} s without steps, not keeping walk {walk.Id}");
        // The periodic save may already have written it.
        if (walk.Id != 0)
            TryRepo("delete walk", () => Repository.Delete(walk.Id));
        LoadSaved();
    }

    void RaiseWalksSaved()
    {
        if (_endedWalks.Count == 0)
            return;
        var ended = _endedWalks.ToList();
        _endedWalks.Clear();
        foreach (var walk in ended)
            Raise(nameof(WalkSaved), () => WalkSaved?.Invoke(walk));
    }

    /// <summary>
    /// Inserts a walk that has no id yet (also retries a failed insert), otherwise updates it. The session tracker
    /// knows nothing of pads, so the pad is added here.
    /// </summary>
    Walk Save(Walk walk)
    {
        walk = walk with { PadAddress = walk.PadAddress ?? _trackerPad };
        if (walk.Id != 0)
        {
            TryRepo("update walk", () => Repository.Update(walk));
            return walk;
        }
        long id = 0;
        TryRepo("insert walk", () => id = Repository.Insert(walk));
        if (id == 0)
            return walk;
        // An ended walk is no longer the tracker's current one.
        if (walk.EndedAt is null)
            _tracker.AssignId(id);
        return walk with { Id = id };
    }

    void RefreshToday()
    {
        var day = LocalToday();
        if (day != _savedDay)
        {
            SetDay(day);
            LoadSaved();
        }
        Today = ComputeToday();
        var walks = BuildTodayWalks();
        if (!walks.SequenceEqual(_todayWalks))
            TodayWalks = walks;

        var previous = _previousSteps;
        var today = Today;
        _previousSteps = today.Steps;
        if (previous < Settings.DailyStepGoal && today.Steps >= Settings.DailyStepGoal)
            Raise(nameof(GoalReached), () => GoalReached?.Invoke(today));
    }

    DayTotals ComputeToday() => StatsCalculator.Today(_savedToday, _tracker.Current, _savedDay, TimeZoneInfo.Local);

    IReadOnlyList<Walk> BuildTodayWalks() =>
        WalkMerge.WithOpenWalk(_savedToday, _tracker.Current, _savedDay, _savedDay, TimeZoneInfo.Local);

    void LoadSaved()
    {
        var from = LocalMidnightUtc(_savedDay);
        var to = LocalMidnightUtc(_savedDay.AddDays(1));
        if (!TryRepo("load today's walks", () => _savedToday = Repository.GetWalks(from, to)))
            _savedToday = [];
    }

    DateOnly LocalToday() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_clock.Now, TimeZoneInfo.Local).DateTime);

    internal static DateTimeOffset LocalMidnightUtc(DateOnly day)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(midnight, TimeZoneInfo.Local.GetUtcOffset(midnight)).ToUniversalTime();
    }

    static void Raise(string name, Action raise)
    {
        try
        {
            raise();
        }
        catch (Exception ex)
        {
            Log.Write($"{name} handler failed: {ex}");
        }
    }

    static bool TryRepo(string what, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex)
        {
            Log.Write($"{what} failed: {ex}");
            return false;
        }
    }

    /// <summary>
    /// Stops tracking, writes the open walk's latest values (it stays open, so the next start resumes it) and
    /// disconnects. Call on the UI thread; the database work is done before the first await.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_stopped)
            return;
        _stopped = true;
        _timer.Stop();
        Pads.FrameReceived -= OnFrame;
        Pads.ConsoleUnitChanged -= OnConsoleUnitChanged;
        Pads.PropertyChanged -= OnPadsChanged;
        if (_tracker.Current is { } open)
            Save(open);
        await Pads.DisposeAsync().ConfigureAwait(false);
    }
}
