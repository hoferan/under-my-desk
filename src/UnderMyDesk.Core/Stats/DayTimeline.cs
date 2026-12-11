using UnderMyDesk.Core.Sessions;

namespace UnderMyDesk.Core.Stats;

/// <summary>One walk on the day's strip, in hours since midnight. <see cref="Open"/> marks the walk going on now.</summary>
public sealed record TimelineBar(double From, double To, bool Open);

/// <summary>
/// The day's walks on a strip from <see cref="Start"/> to <see cref="End"/>, in hours since local midnight. The strip
/// covers 08:00 to 18:00 and widens to whole hours for a walk outside that span or for a later time of day.
/// </summary>
public sealed record DayTimeline(double Start, double End, IReadOnlyList<TimelineBar> Bars, double Now)
{
    public const double DayStart = 8;
    public const double DayEnd = 18;

    /// <summary>
    /// Lays out <paramref name="walks"/> of <paramref name="day"/>. An open walk ends at its last step, else after its
    /// belt time. A walk that began the day before starts at midnight.
    /// </summary>
    public static DayTimeline Build(DateOnly day, IEnumerable<Walk> walks, DateTimeOffset now, TimeZoneInfo zone)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        double Hours(DateTimeOffset at) =>
            Math.Clamp((TimeZoneInfo.ConvertTime(at, zone).DateTime - midnight).TotalHours, 0, 24);

        var bars = walks
            .Select(w => new TimelineBar(Hours(w.StartedAt), Hours(EndOf(w)), w.EndedAt is null))
            .ToList();
        var nowHours = Hours(now);
        var start = Math.Floor(bars.Select(b => b.From).Append(DayStart).Min());
        var end = Math.Ceiling(bars.Select(b => b.To).Append(nowHours).Append(DayEnd).Max());
        return new DayTimeline(start, end, bars, nowHours);
    }

    static DateTimeOffset EndOf(Walk walk) =>
        walk.EndedAt ?? walk.LastActiveAt ?? walk.StartedAt + TimeSpan.FromSeconds(walk.ElapsedSec);

    /// <summary>Where <paramref name="hour"/> falls on the strip, from 0 at the start to 1 at the end.</summary>
    public double Position(double hour) => End > Start ? Math.Clamp((hour - Start) / (End - Start), 0, 1) : 0;
}
