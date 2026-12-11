using System.Globalization;
using UnderMyDesk.Core.Sessions;

namespace UnderMyDesk.Core.Stats;

/// <summary>
/// Estimates how long the rest of the daily goal takes at the pace of the current walk: steps per minute of belt time
/// over the last five minutes. Feed it every update of the walk. A shown estimate holds for 30 s of walking, so it
/// does not change every second while the pace settles.
/// </summary>
public sealed class TimeToGoal
{
    /// <summary>The span of belt time the pace is taken from.</summary>
    public const int WindowSec = 300;

    /// <summary>The least belt time the pace needs, so the first steps of a walk show no estimate.</summary>
    public const int WarmUpSec = 120;

    /// <summary>How long a shown estimate holds, in seconds of belt time.</summary>
    public const int HoldSec = 30;

    readonly List<(int Sec, int Steps)> _points = [];
    DateTimeOffset? _walkStart;
    int? _shown;
    int _shownAt;

    /// <summary>
    /// Takes the walk's latest values and returns the minutes to the goal, rounded, or null when there is no estimate:
    /// no walk, the belt stands, the goal is reached or the pace is not known yet.
    /// </summary>
    public int? Update(Walk? walk, bool walking, int stepsLeft)
    {
        if (walk is null)
        {
            Reset(null);
            return null;
        }
        if (walk.StartedAt != _walkStart || (_points.Count > 0 && walk.ElapsedSec < _points[^1].Sec))
            Reset(walk.StartedAt);
        if (_points.Count == 0 || walk.ElapsedSec > _points[^1].Sec)
            _points.Add((walk.ElapsedSec, walk.Steps));
        var latest = _points[^1].Sec;
        while (_points.Count > 1 && _points[1].Sec <= latest - WindowSec)
            _points.RemoveAt(0);

        if (!walking || stepsLeft <= 0)
        {
            _shown = null;
            return null;
        }
        if (_shown is not null && latest - _shownAt < HoldSec)
            return _shown;

        var (first, last) = (_points[0], _points[^1]);
        var span = last.Sec - first.Sec;
        var steps = last.Steps - first.Steps;
        if (span < WarmUpSec || steps <= 0)
            return null;

        _shown = Round(stepsLeft * span / (double)steps / 60);
        _shownAt = latest;
        return _shown;
    }

    /// <summary>
    /// Minutes to the goal at the day's pace so far: <paramref name="steps"/> over <paramref name="walkedSec"/> of belt
    /// time, rounded like <see cref="Update"/>. Null once the goal is reached or before <see cref="WarmUpSec"/> of
    /// walking.
    /// </summary>
    public static int? AtPace(int steps, int walkedSec, int stepsLeft) =>
        stepsLeft <= 0 || walkedSec < WarmUpSec || steps <= 0
            ? null
            : Round(stepsLeft * walkedSec / (double)steps / 60);

    /// <summary>"about 37 min", "about 1 h", "about 1 h 05 min"</summary>
    public static string Format(int minutes) =>
        minutes < 60 ? string.Create(CultureInfo.InvariantCulture, $"about {minutes} min")
        : minutes % 60 == 0 ? string.Create(CultureInfo.InvariantCulture, $"about {minutes / 60} h")
        : string.Create(CultureInfo.InvariantCulture, $"about {minutes / 60} h {minutes % 60:00} min");

    // To the minute under an hour, to five minutes from there on.
    static int Round(double minutes) =>
        minutes < 59.5
            ? Math.Max(1, (int)Math.Round(minutes, MidpointRounding.AwayFromZero))
            : (int)Math.Round(minutes / 5, MidpointRounding.AwayFromZero) * 5;

    void Reset(DateTimeOffset? walkStart)
    {
        _walkStart = walkStart;
        _points.Clear();
        _shown = null;
    }
}
