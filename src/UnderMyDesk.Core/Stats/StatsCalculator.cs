using UnderMyDesk.Core.Sessions;

namespace UnderMyDesk.Core.Stats;

public static class StatsCalculator
{
    /// <summary>Wall-clock time of <paramref name="t"/> in <paramref name="tz"/>.</summary>
    internal static DateTime ToLocal(DateTimeOffset t, TimeZoneInfo tz) =>
        TimeZoneInfo.ConvertTime(t, tz).DateTime;

    /// <summary>A walk belongs to the local day it started.</summary>
    internal static DateOnly DayOf(Walk walk, TimeZoneInfo tz) =>
        DateOnly.FromDateTime(ToLocal(walk.StartedAt, tz));

    public static DayTotals Today(IEnumerable<Walk> saved, Walk? current, DateOnly today, TimeZoneInfo tz)
    {
        var walks = saved.Where(w => DayOf(w, tz) == today && !(current is { Id: not 0 } && w.Id == current.Id)).ToList();
        if (current is not null && DayOf(current, tz) == today)
            walks.Add(current);
        return Sum(today, walks);
    }

    public static IReadOnlyList<DayTotals> Days(IEnumerable<Walk> walks, DateOnly from, DateOnly to, TimeZoneInfo tz)
    {
        var byDay = walks.ToLookup(w => DayOf(w, tz));
        var result = new List<DayTotals>();
        for (var day = from; day <= to; day = day.AddDays(1))
            result.Add(Sum(day, byDay[day]));
        return result;
    }

    /// <summary>The first day of the week that contains <paramref name="day"/>, in weeks that start on <paramref name="first"/>.</summary>
    public static DateOnly WeekStart(DateOnly day, DayOfWeek first = DayOfWeek.Monday) =>
        day.AddDays(-(((int)day.DayOfWeek - (int)first + 7) % 7));

    public static double GoalProgress(int steps, int goal) =>
        goal <= 0 ? 0 : Math.Clamp(steps / (double)goal, 0, 1);

    private static DayTotals Sum(DateOnly day, IEnumerable<Walk> walks)
    {
        int steps = 0, sec = 0, count = 0;
        double metres = 0, kcal = 0;
        foreach (var w in walks)
        {
            steps += w.Steps;
            sec += w.ElapsedSec;
            metres += w.DistanceM;
            kcal += w.Kcal;
            count++;
        }
        return new DayTotals(day, steps, metres, sec, kcal, count);
    }
}
