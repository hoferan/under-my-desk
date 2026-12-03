using UnderMyDesk.Core.Sessions;

namespace UnderMyDesk.Core.Stats;

/// <summary>When the day's steps reached the goal, worked out from the day's walks and their samples.</summary>
public static class GoalCrossing
{
    /// <summary>
    /// The moment the steps of <paramref name="walks"/>, counted in order of start, first reached
    /// <paramref name="goal"/>, or null if they never did. Samples come every 10 s of belt time, so the result is
    /// interpolated between the two points around the crossing. The walk's start counts as 0 steps and its end
    /// (for an open walk its last activity) as all its steps.
    /// </summary>
    public static DateTimeOffset? Find(IEnumerable<(Walk Walk, IReadOnlyList<Sample> Samples)> walks, int goal)
    {
        var before = 0;
        foreach (var (walk, samples) in walks.OrderBy(w => w.Walk.StartedAt))
        {
            var need = goal - before;
            if (walk.Steps < need)
            {
                before += walk.Steps;
                continue;
            }

            var previous = (At: walk.StartedAt, Steps: 0);
            foreach (var point in Points(walk, samples))
            {
                if (point.Steps >= need)
                {
                    if (point.Steps == previous.Steps || point.At <= previous.At)
                        return point.At;
                    var share = (need - previous.Steps) / (double)(point.Steps - previous.Steps);
                    return previous.At + (point.At - previous.At) * share;
                }
                previous = point;
            }
        }
        return null;
    }

    static IEnumerable<(DateTimeOffset At, int Steps)> Points(Walk walk, IReadOnlyList<Sample> samples)
    {
        foreach (var sample in samples.OrderBy(s => s.At))
            yield return (sample.At, sample.Steps);
        var end = walk.EndedAt ?? walk.LastActiveAt ?? walk.StartedAt.AddSeconds(walk.ElapsedSec);
        yield return (end, walk.Steps);
    }
}
