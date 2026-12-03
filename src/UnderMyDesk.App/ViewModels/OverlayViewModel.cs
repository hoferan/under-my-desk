using System.ComponentModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UnderMyDesk.App.Services;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Text;

namespace UnderMyDesk.App.ViewModels;

/// <summary>What the centre of the overlay's ring shows.</summary>
public enum RingCenter
{
    /// <summary>The belt runs or counts down.</summary>
    Dot,
    Paused,
    /// <summary>The goal was just reached.</summary>
    Check,
}

/// <summary>Display strings and buttons for the mini overlay, refreshed whenever the tracker changes.</summary>
public sealed partial class OverlayViewModel : ObservableObject, IDisposable
{
    /// <summary>How long the ring shows a check and the label says "Goal reached".</summary>
    public static readonly TimeSpan GoalMomentLength = TimeSpan.FromSeconds(60);

    readonly TrackerService _tracker;
    readonly TimeToGoal _timeToGoal = new();
    readonly DispatcherTimer _goalMoment;
    (DateOnly Day, int Goal, int Walks) _goalTimeKey;
    IReadOnlyList<Walk>? _goalTimeWalks;
    DateTimeOffset? _goalTime;

    [ObservableProperty] bool _isExpanded;
    [ObservableProperty] bool _isPinned;
    [ObservableProperty] bool _isCompact;
    [ObservableProperty] string _pinLabel = "";
    [ObservableProperty] double _progress;
    [ObservableProperty] bool _isGoalReached;
    [ObservableProperty] bool _isGoalMoment;
    [ObservableProperty] RingCenter _center;
    [ObservableProperty] string _steps = "0";
    [ObservableProperty] string _stepsLabel = "";
    [ObservableProperty] string _speed = "0.0";
    [ObservableProperty] string _speedUnit = "";
    [ObservableProperty] string _beltState = "";
    [ObservableProperty] string _goalLine = "";
    [ObservableProperty] string _goalNote = "";
    [ObservableProperty] string _walkTime = "0:00";
    [ObservableProperty] string _distance = "0.00";
    [ObservableProperty] string _distanceUnit = "";
    [ObservableProperty] string _energy = "0";
    [ObservableProperty] string _energyUnit = "";
    [ObservableProperty] string _padName = "";

    public OverlayViewModel(TrackerService tracker)
    {
        _tracker = tracker;
        _goalMoment = new DispatcherTimer { Interval = GoalMomentLength };
        _goalMoment.Tick += (_, _) =>
        {
            _goalMoment.Stop();
            IsGoalMoment = false;
            Refresh();
        };
        tracker.PropertyChanged += OnTrackerChanged;
        Refresh();
    }

    /// <summary>True while the belt runs: the pill shows the speed instead of <see cref="BeltState"/>.</summary>
    public bool ShowsSpeed => BeltState.Length == 0;

    /// <summary>The share of gold slats: all of them once today's steps reach the goal.</summary>
    public double GoalSweep => IsGoalReached ? 1 : 0;

    partial void OnBeltStateChanged(string value) => OnPropertyChanged(nameof(ShowsSpeed));

    partial void OnIsGoalReachedChanged(bool value) => OnPropertyChanged(nameof(GoalSweep));

    void OnTrackerChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    void Refresh()
    {
        var goal = _tracker.DailyGoal;
        var today = _tracker.Today;
        var walk = _tracker.CurrentWalk;
        var units = _tracker.Units;
        var status = _tracker.Connected ? _tracker.Live?.Status : null;

        Progress = StatsCalculator.GoalProgress(today.Steps, goal);
        Steps = Fmt.Steps(today.Steps);
        IsGoalReached = today.Steps >= goal;
        if (!IsGoalReached)
        {
            // A deleted walk can take the day back below the goal.
            _goalMoment.Stop();
            IsGoalMoment = false;
        }
        BeltState = status switch
        {
            PadStatus.Running => "",
            PadStatus.Countdown => "Starting",
            _ => "Paused",
        };
        // FFF0 pads send no countdown digit, so counting down shows the dot.
        Center = IsGoalMoment ? RingCenter.Check
            : status is PadStatus.Running or PadStatus.Countdown ? RingCenter.Dot
            : RingCenter.Paused;
        StepsLabel = IsGoalMoment ? "Goal reached" : today.Steps == 1 ? "step today" : "steps today";
        Speed = units.FormatSpeed(_tracker.Live?.SpeedKmh ?? 0);
        SpeedUnit = units.SpeedLabel;

        var minutes = _timeToGoal.Update(walk, status == PadStatus.Running, goal - today.Steps);
        if (IsGoalReached)
        {
            var reachedAt = GoalTime(goal);
            GoalLine = reachedAt is { } at ? $"Goal reached at {Fmt.Time(at.ToLocalTime().DateTime)}" : "Goal reached";
            GoalNote = today.Steps > goal ? $"{Fmt.Count(today.Steps - goal, "step")} over" : "";
        }
        else
        {
            GoalLine = $"{Fmt.Steps(goal - today.Steps)} to go";
            GoalNote = minutes is { } m ? TimeToGoal.Format(m) : "";
        }

        WalkTime = Fmt.Clock(walk?.ElapsedSec ?? 0);
        Distance = units.FormatDistance(walk?.DistanceM ?? 0);
        DistanceUnit = units.DistanceLabel;
        Energy = units.FormatEnergy(walk?.Kcal ?? 0);
        EnergyUnit = units.EnergyLabel;
        PadName = (_tracker.CurrentWalkPad ?? _tracker.Pads.ConnectedPad)?.DisplayName ?? "";
        IsPinned = _tracker.OverlayPinned;
        PinLabel = IsPinned ? "Unpin" : "Keep details open";
        IsCompact = _tracker.OverlayCompact;
    }

    // Reads the database only when the day, the goal or the number of walks changed. Right at the crossing Today can
    // be ahead of TodayWalks, so a missing time is looked up again once the walks change.
    DateTimeOffset? GoalTime(int goal)
    {
        var key = (_tracker.Day, goal, _tracker.TodayWalks.Count);
        var walks = _tracker.TodayWalks;
        if (key != _goalTimeKey || (_goalTime is null && !ReferenceEquals(walks, _goalTimeWalks)))
        {
            _goalTime = _tracker.GoalReachedAt();
            _goalTimeKey = key;
            _goalTimeWalks = walks;
        }
        return _goalTime;
    }

    /// <summary>
    /// Starts the goal moment: for <see cref="GoalMomentLength"/> the ring shows a check and the label says "Goal
    /// reached". The overlay calls it when the goal is crossed while it shows.
    /// </summary>
    public void CelebrateGoal()
    {
        if (!IsGoalReached)
            return;
        _goalMoment.Stop();
        IsGoalMoment = true;
        _goalMoment.Start();
        Refresh();
    }

    [RelayCommand]
    void TogglePin() => _tracker.OverlayPinned = !_tracker.OverlayPinned;

    [RelayCommand]
    void ToggleCompact() => _tracker.OverlayCompact = !_tracker.OverlayCompact;

    // Same switch as the tray menu and Settings, so the overlay stays off after a restart.
    [RelayCommand]
    void HideOverlay() => _tracker.ShowOverlay = false;

    public void Dispose()
    {
        _goalMoment.Stop();
        _tracker.PropertyChanged -= OnTrackerChanged;
    }
}
