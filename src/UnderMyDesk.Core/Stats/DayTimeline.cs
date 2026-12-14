using UnderMyDesk.Core.Sessions;

namespace UnderMyDesk.Core.Stats;

/// <summary>One walk on the day's strip, in hours since midnight. <see cref="Open"/> marks the walk going on now.</summary>
public sealed record TimelineBar(double From, double To, bool Open);

/// <summary>
/// When the daily goal is reached, in hours since midnight: an estimate, or the time it was reached when
/// <see cref="Reached"/> is set.
/// </summary>
public sealed record TimelineGoal(double At, bool Reached);

/// <summary>
/// The day's walks on a strip from <see cref="Start"/> to <see cref="End"/>, in hours since local midnight. The strip
/// covers 08:00 to 18:00 and widens to whole hours for a walk outside that span, for a later time of day, or for the
/// goal time.
/// </summary>
public sealed record DayTimeline(double Start, double End, IReadOnlyList<TimelineBar> Bars, double Now,
    TimelineGoal? Goal = null)
{
    public const double DayStart = 8;
    public const double DayEnd = 18;

    /// <summary>
    /// Lays out <paramref name="walks"/> of <paramref name="day"/>. An open walk ends at its last step, else after its
    /// belt time. A walk that began the day before starts at midnight. <paramref name="goalAt"/> marks the goal time,
    /// reached or estimated; a goal time on a later day isn't marked.
    /// </summary>
    public static DayTimeline Build(DateOnly day, IEnumerable<Walk> walks, DateTimeOffset now, TimeZoneInfo zone,
        DateTimeOffset? goalAt = null, bool goalReached = false)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        double RawHours(DateTimeOffset at) => (TimeZoneInfo.ConvertTime(at, zone).DateTime - midnight).TotalHours;
        double Hours(DateTimeOffset at) => Math.Clamp(RawHours(at), 0, 24);

        var bars = walks
            .Select(w => new TimelineBar(Hours(w.StartedAt), Hours(EndOf(w)), w.EndedAt is null))
            .ToList();
        var nowHours = Hours(now);
        var goal = goalAt is { } at && RawHours(at) < 24 ? new TimelineGoal(Hours(at), goalReached) : null;
        var start = Math.Floor(bars.Select(b => b.From).Append(DayStart).Min());
        var end = Math.Ceiling(bars.Select(b => b.To).Append(nowHours).Append(goal?.At ?? DayEnd).Append(DayEnd).Max());
        return new DayTimeline(start, end, bars, nowHours, goal);
    }

    static DateTimeOffset EndOf(Walk walk) =>
        walk.EndedAt ?? walk.LastActiveAt ?? walk.StartedAt + TimeSpan.FromSeconds(walk.ElapsedSec);

    /// <summary>Where <paramref name="hour"/> falls on the strip, from 0 at the start to 1 at the end.</summary>
    public double Position(double hour) => End > Start ? Math.Clamp((hour - Start) / (End - Start), 0, 1) : 0;
}
