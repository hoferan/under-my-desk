using System.ComponentModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UnderMyDesk.App.Services;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Share;
using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Text;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.ViewModels;

/// <summary>Display strings and state for the Today view. Call <see cref="Attach"/>/<see cref="Detach"/> as the view shows and hides.</summary>
public sealed partial class TodayViewModel : ObservableObject
{
    readonly TrackerService _tracker;
    // Moves the tick for the time now while nothing else changes.
    readonly DispatcherTimer _clockTimer;
    readonly TimeToGoal _timeToGoal = new();
    // Minutes of walking to the goal, for the flag on the strip; null without an estimate.
    int? _goalMinutes;
    // When the goal was reached, from the database. Asked again only when the day, the goal or today's walks change.
    DateTimeOffset? _goalReachedAt;
    string? _goalReachedWalks;
    bool _attached;

    [ObservableProperty] string _dateText = "";
    [ObservableProperty] string _steps = "0";
    [ObservableProperty] string _goalLabel = "";
    [ObservableProperty] string _toGoText = "";
    [ObservableProperty] string _ringName = "";
    /// <summary>The share of the ring's current lap: of the goal below it, of the lap past it after that.</summary>
    [ObservableProperty] double _progress;
    /// <summary>Whole goals walked today. The ring swaps two golds every lap from the first on.</summary>
    [ObservableProperty] int _laps;
    [ObservableProperty] bool _isGoalReached;

    [ObservableProperty] bool _hasWalk;
    [ObservableProperty] bool _isRunning;
    [ObservableProperty] string _pillText = "";
    [ObservableProperty] bool _isConnectionLost;
    [ObservableProperty] string _statusText = "";
    [ObservableProperty] PadAction _statusAction;
    [ObservableProperty] string _statusActionText = "";
    [ObservableProperty] bool _hasStatusAction;
    [ObservableProperty] string _sinceText = "";
    [ObservableProperty] string _lastWalkText = "";
    [ObservableProperty] string _padName = "";
    [ObservableProperty] bool _hasPadName;
    [ObservableProperty] string _speed = "0.0";
    [ObservableProperty] string _speedUnit = "";

    [ObservableProperty] bool _showTiles;
    [ObservableProperty] bool _noWalksYet;
    [ObservableProperty] string _time = "0:00:00";
    [ObservableProperty] string _distance = "0.00";
    [ObservableProperty] string _walkSteps = "0";
    [ObservableProperty] string _energy = "0";
    [ObservableProperty] string _distanceUnit = "";
    [ObservableProperty] string _energyUnit = "";

    [ObservableProperty] DayTimeline? _timeline;
    [ObservableProperty] bool _hasTimeline;
    [ObservableProperty] string _timelineName = "";
    [ObservableProperty] string _goalEta = "";
    [ObservableProperty] bool _hasGoalEta;

    /// <summary>How the last Copy image, Save as PNG or failed Share went. Stays until closed.</summary>
    [ObservableProperty] string _shareMessage = "";
    [ObservableProperty] bool _shareFailed;

    public TodayViewModel(TrackerService tracker) : this(tracker, tracker.Repository.Restore)
    {
    }

    /// <summary>Tests pass a <paramref name="restore"/> that fails.</summary>
    internal TodayViewModel(TrackerService tracker, Func<Walk, IReadOnlyList<Sample>, long> restore)
    {
        _tracker = tracker;
        Walks = new WalkListViewModel(tracker, restore, tracker.ReloadToday);
        _clockTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };
        _clockTimer.Tick += (_, _) => UpdateTimeline();
        Refresh();
    }

    /// <summary>Today's walks, with delete and Undo.</summary>
    public WalkListViewModel Walks { get; }

    public bool NotWalking => !HasWalk;

    /// <summary>The row with the speed, while walking, and the day's strip, once there is a walk today.</summary>
    public bool ShowLiveRow => HasWalk || HasTimeline;

    partial void OnHasWalkChanged(bool value)
    {
        OnPropertyChanged(nameof(NotWalking));
        OnPropertyChanged(nameof(ShowLiveRow));
    }

    partial void OnHasTimelineChanged(bool value) => OnPropertyChanged(nameof(ShowLiveRow));

    /// <summary>Share, Copy image and Save as PNG wait for the first walk of the day: a card with no steps says nothing.</summary>
    public bool CanShare => ShowTiles;

    partial void OnShowTilesChanged(bool value) => OnPropertyChanged(nameof(CanShare));

    public bool HasShareMessage => ShareMessage.Length > 0;

    partial void OnShareMessageChanged(string value) => OnPropertyChanged(nameof(HasShareMessage));

    /// <summary>The picture of the day so far, for Share.</summary>
    public DayCard Card() => DayCard.From(_tracker.Today, _tracker.Settings.DailyStepGoal, _tracker.Units);

    internal void ShowShareResult(string message, bool failed)
    {
        ShareFailed = failed;
        ShareMessage = message;
    }

    [RelayCommand]
    void DismissShare() => ShowShareResult("", false);

    /// <summary>The share of gold slats: all of them once today's steps reach the goal.</summary>
    public double GoalSweep => IsGoalReached ? 1 : 0;

    partial void OnIsGoalReachedChanged(bool value) => OnPropertyChanged(nameof(GoalSweep));

    public void Attach()
    {
        if (_attached)
            return;
        _attached = true;
        _tracker.PropertyChanged += OnTrackerChanged;
        Refresh();
        _clockTimer.Start();
    }

    public void Detach()
    {
        if (!_attached)
            return;
        _attached = false;
        _tracker.PropertyChanged -= OnTrackerChanged;
        _clockTimer.Stop();
        Walks.ForgetUndo();
    }

    void OnTrackerChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    void Refresh()
    {
        var goal = Math.Max(1, _tracker.Settings.DailyStepGoal);
        var today = _tracker.Today;
        var walk = _tracker.CurrentWalk;
        var walks = _tracker.TodayWalks;
        var units = _tracker.Units;

        DateText = Fmt.LongDay(_tracker.Day);
        Steps = Fmt.Steps(today.Steps);
        GoalLabel = $"of {Fmt.Steps(goal)} steps";
        var mark = $"Each mark is {Fmt.Count(goal / 100, "step")}.";
        var remaining = goal - today.Steps;
        IsGoalReached = remaining <= 0;
        ToGoText = !IsGoalReached ? $"{Fmt.Steps(remaining)} to go. {mark}"
            : remaining < 0 ? $"Goal reached, {Fmt.Steps(-remaining)} steps over."
            : "Goal reached.";
        RingName = remaining < 0 ? $"{Steps} {GoalLabel}, {Fmt.Steps(-remaining)} over the goal" : $"{Steps} {GoalLabel}";
        var laps = GoalProgress.Laps(today.Steps, goal);
        Laps = laps.Completed;
        Progress = laps.Completed == 0 ? StatsCalculator.GoalProgress(today.Steps, goal) : laps.Current;

        HasWalk = walk is not null;
        IsRunning = walk is not null && _tracker.IsRunning;
        var status = _tracker.ConnectionStatus;
        IsConnectionLost = walk is not null && status.State == PadState.ConnectionLost;
        PillText = IsConnectionLost ? "Connection lost" : IsRunning ? "Walking now" : "Paused";
        // With a walk open, only a lost connection needs a word; the pill and the speed say the rest.
        StatusText = walk is null || IsConnectionLost ? status.Text : "";
        StatusAction = StatusText.Length > 0 ? status.Action : PadAction.None;
        StatusActionText = PadStateText.ActionText(StatusAction);
        HasStatusAction = StatusAction != PadAction.None;
        // While the connection is lost, "since" says since when, and the speed isn't known.
        var since = IsConnectionLost ? _tracker.ConnectionLostAt : walk?.StartedAt;
        SinceText = since is { } at ? $"since {Fmt.Time(at.ToLocalTime().DateTime)}" : "";
        PadName = _tracker.CurrentWalkPad?.DisplayName ?? _tracker.Pads.DisplayName;
        HasPadName = PadName.Length > 0;
        Speed = IsConnectionLost ? "–" : units.FormatSpeed(_tracker.Live?.SpeedKmh ?? 0);
        SpeedUnit = units.SpeedLabel;
        DistanceUnit = units.DistanceLabel;
        EnergyUnit = units.EnergyLabel;

        // The tiles add up the day, open walk included; the table below has each walk.
        var last = walks.LastOrDefault();
        ShowTiles = walk is not null || last is not null;
        NoWalksYet = !ShowTiles;
        LastWalkText = walk is null && last is not null ? $"last walk {WalkRowViewModel.RangeText(last)}" : "";
        Time = Fmt.Duration(today.ElapsedSec);
        Distance = units.FormatDistance(today.DistanceM);
        WalkSteps = Fmt.Steps(today.Steps);
        Energy = units.FormatEnergy(today.Kcal);

        Walks.Sync(walks, units, IsConnectionLost);
        UpdateGoalEta(goal - today.Steps);
        UpdateGoalReached(walks, goal);
        UpdateTimeline();
    }

    // GoalReachedAt reads the samples, so it runs when the goal becomes reached or a walk comes or goes, not on
    // every update of the walk going on.
    void UpdateGoalReached(IReadOnlyList<Walk> walks, int goal)
    {
        if (!IsGoalReached)
        {
            (_goalReachedAt, _goalReachedWalks) = (null, null);
            return;
        }
        var key = $"{_tracker.Day}|{goal}|{string.Join(",", walks.Select(w => w.Id))}";
        if (_goalReachedAt is not null && key == _goalReachedWalks)
            return;
        (_goalReachedAt, _goalReachedWalks) = (_tracker.GoalReachedAt(), key);
    }

    void UpdateTimeline()
    {
        var walks = _tracker.TodayWalks;
        HasTimeline = walks.Count > 0;
        // Between walks the estimate counts from now, so the flag moves on with the clock.
        var goalAt = _goalReachedAt ?? (_goalMinutes is { } m ? _tracker.Now.AddMinutes(m) : null);
        Timeline = HasTimeline
            ? DayTimeline.Build(_tracker.Day, walks, _tracker.Now, TimeZoneInfo.Local, goalAt, _goalReachedAt is not null)
            : null;
        var goalText = Timeline?.Goal is { } flag && goalAt is { } at
            ? flag.Reached ? $". Goal reached at {Fmt.Time(at.LocalDateTime)}" : $". Goal at about {Fmt.Time(at.LocalDateTime)}"
            : "";
        TimelineName = HasTimeline
            ? $"Walks today: {string.Join("; ", walks.Select(w => WalkRowViewModel.RangeText(w, IsConnectionLost)))}{goalText}"
            : "";
    }

    // The walk's own pace while the belt runs, as the overlay shows it; else the pace of the day so far.
    void UpdateGoalEta(int stepsLeft)
    {
        var today = _tracker.Today;
        var running = _tracker.Connected && _tracker.Live?.Status == PadStatus.Running;
        var minutes = _timeToGoal.Update(_tracker.CurrentWalk, running, stepsLeft)
            ?? TimeToGoal.AtPace(today.Steps, today.ElapsedSec, stepsLeft);
        _goalMinutes = minutes;
        GoalEta = minutes is { } m ? $"{Capitalized(TimeToGoal.Format(m))} of walking to your goal" : "";
        HasGoalEta = GoalEta.Length > 0;
    }

    static string Capitalized(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
