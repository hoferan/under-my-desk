using UnderMyDesk.Core.Sessions;

namespace UnderMyDesk.Core.Stats;

public static class WalkMerge
{
    /// <summary>
    /// The saved walks plus the open walk when it started on a local day in first..last. The open walk replaces
    /// its saved copy (same non-zero Id), otherwise it is added. Result is ordered by start.
    /// </summary>
    public static IReadOnlyList<Walk> WithOpenWalk(
        IEnumerable<Walk> saved, Walk? open, DateOnly first, DateOnly last, TimeZoneInfo tz)
    {
        var walks = saved.ToList();
        if (open is not null)
        {
            var day = StatsCalculator.DayOf(open, tz);
            if (day >= first && day <= last)
            {
                var index = open.Id == 0 ? -1 : walks.FindIndex(w => w.Id == open.Id);
                if (index >= 0)
                    walks[index] = open;
                else
                    walks.Add(open);
            }
        }
        return walks.OrderBy(w => w.StartedAt).ToList();
    }
}
