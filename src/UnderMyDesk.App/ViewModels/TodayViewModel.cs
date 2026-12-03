using System.ComponentModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using UnderMyDesk.App.Services;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Text;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.ViewModels;

/// <summary>Display strings and state for the Today view. Call <see cref="Attach"/>/<see cref="Detach"/> as the view shows and hides.</summary>
public sealed partial class TodayViewModel : ObservableObject
{
    static readonly TimeSpan SparkWindow = TimeSpan.FromMinutes(20);

    readonly TrackerService _tracker;
    readonly DispatcherTimer _sparkTimer;
    bool _attached;
    long _sparkWalkId = -1;

    [ObservableProperty] string _dateText = "";
    [ObservableProperty] string _steps = "0";
    [ObservableProperty] string _goalLabel = "";
    [ObservableProperty] string _toGoText = "";
    [ObservableProperty] string _ringName = "";
    [ObservableProperty] double _progress;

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
    [ObservableProperty] string _sparkLabel = "";
    [ObservableProperty] string _sparkStart = "20 min ago";
    [ObservableProperty] string _sparkEnd = "now";

    [ObservableProperty] bool _showTiles;
    [ObservableProperty] bool _noWalksYet;
    [ObservableProperty] string _time = "0:00:00";
    [ObservableProperty] string _distance = "0.00";
    [ObservableProperty] string _walkSteps = "0";
    [ObservableProperty] string _energy = "0";
    [ObservableProperty] string _distanceUnit = "";
    [ObservableProperty] string _energyUnit = "";

    [ObservableProperty] IReadOnlyList<double> _sparkPoints = [];
    [ObservableProperty] double _sparkMin;
    [ObservableProperty] double _sparkMax = 1;

    public TodayViewModel(TrackerService tracker) : this(tracker, tracker.Repository.Restore)
    {
    }

    /// <summary>Tests pass a <paramref name="restore"/> that fails.</summary>
    internal TodayViewModel(TrackerService tracker, Func<Walk, IReadOnlyList<Sample>, long> restore)
    {
        _tracker = tracker;
        Walks = new WalkListViewModel(tracker, restore, tracker.ReloadToday);
        _sparkTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(10) };
        _sparkTimer.Tick += (_, _) => LoadSpark();
        Refresh();
    }

    /// <summary>Today's walks, with delete and Undo.</summary>
    public WalkListViewModel Walks { get; }

    public bool NotWalking => !HasWalk;

    partial void OnHasWalkChanged(bool value) => OnPropertyChanged(nameof(NotWalking));

    // The sparkline ends where the pad was last heard from while the connection is lost, so it loads again.
    partial void OnIsConnectionLostChanged(bool value) => _sparkWalkId = -1;

    public void Attach()
    {
        if (_attached)
            return;
        _attached = true;
        _tracker.PropertyChanged += OnTrackerChanged;
        _sparkWalkId = -1;
        Refresh();
        _sparkTimer.Start();
    }

    public void Detach()
    {
        if (!_attached)
            return;
        _attached = false;
        _tracker.PropertyChanged -= OnTrackerChanged;
        _sparkTimer.Stop();
        Walks.ForgetUndo();
    }

    void OnTrackerChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The sparkline holds converted speeds, so new units reload it.
        if (e.PropertyName == nameof(TrackerService.Units))
            _sparkWalkId = -1;
        Refresh();
    }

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
        ToGoText = remaining > 0 ? $"{Fmt.Steps(remaining)} to go. {mark}" : $"Goal reached. {mark}";
        RingName = $"{Steps} {GoalLabel}";
        Progress = StatsCalculator.GoalProgress(today.Steps, goal);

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
        SparkLabel = $"Speed ({units.SpeedLabel})";
        var lostAt = IsConnectionLost ? _tracker.ConnectionLostAt : null;
        SparkStart = lostAt is { } end ? Fmt.Time((end - SparkWindow).ToLocalTime().DateTime) : "20 min ago";
        SparkEnd = lostAt is { } last ? Fmt.Time(last.ToLocalTime().DateTime) : "now";
        DistanceUnit = units.DistanceLabel;
        EnergyUnit = units.EnergyLabel;

        var shown = walk ?? walks.LastOrDefault();
        ShowTiles = shown is not null;
        NoWalksYet = shown is null;
        LastWalkText = walk is null && shown is not null ? $"last walk {WalkRowViewModel.RangeText(shown)}" : "";
        Time = Fmt.Duration(shown?.ElapsedSec ?? 0);
        Distance = units.FormatDistance(shown?.DistanceM ?? 0);
        WalkSteps = Fmt.Steps(shown?.Steps ?? 0);
        Energy = units.FormatEnergy(shown?.Kcal ?? 0);

        Walks.Sync(walks, units, IsConnectionLost);
        if (_attached && (walk?.Id ?? 0) != _sparkWalkId)
            LoadSpark();
    }

    void LoadSpark()
    {
        var walk = _tracker.CurrentWalk;
        _sparkWalkId = walk?.Id ?? 0;
        if (walk is not { Id: not 0 })
        {
            SparkPoints = [];
            return;
        }

        List<double> speeds = [];
        try
        {
            var end = _tracker.ConnectionLostAt ?? DateTimeOffset.UtcNow;
            speeds = _tracker.Repository.GetSamples(walk.Id, end - SparkWindow)
                .Select(s => _tracker.Units.SpeedValue(s.SpeedKmh)).ToList();
        }
        catch (Exception ex)
        {
            Log.Write($"loading speed samples failed: {ex}");
        }

        if (speeds.Count == 0)
        {
            SparkPoints = [];
            return;
        }
        var min = Math.Max(0, Math.Floor(speeds.Min() - 0.2));
        var max = Math.Ceiling(speeds.Max() + 0.2);
        SparkMin = min;
        SparkMax = Math.Max(max, min + 1);
        SparkPoints = speeds;
    }
}
