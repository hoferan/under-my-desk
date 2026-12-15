using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Data;

namespace UnderMyDesk.App.Develop;

/// <summary>
/// Walks made up on the Develop page, for trying the app without a pad. They go into the real database and carry
/// <see cref="Marker"/> as their pad, so they can be found and removed again.
/// </summary>
internal static class TestWalks
{
    /// <summary>
    /// The pad address of every test walk. Bluetooth addresses have 48 bits, so no real pad has it, and a pad never
    /// continues its counters from a test walk.
    /// </summary>
    public const ulong Marker = 0x7E57_0000_0000_0000UL;

    // The ratios of the page's default walk: 3,000 steps in 30 minutes over 2.4 km, burning 120 kcal.
    public const int StepsPerMinute = 100;
    public const double MetresPerStep = 0.8;
    public const double KcalPerStep = 0.04;

    // Past days start their walks in office hours. Days with many steps are capped, so their walks still start in time.
    static readonly TimeOnly FirstStart = new(9, 0);
    const int StartWindowMinutes = 8 * 60;
    const int MaxStepsPerDay = 40_000;

    /// <summary>A walk that ended <paramref name="minutes"/> after <paramref name="start"/>, as a stopped pad leaves it.</summary>
    public static Walk Create(DateTimeOffset start, int steps, int minutes, double distanceM, double kcal)
    {
        var end = start.AddMinutes(minutes);
        return new Walk(0, start, end, minutes * 60, distanceM, steps, kcal, end, default, WalkEndReason.Stopped,
            Marker);
    }

    /// <summary>
    /// One to three walks on each of the <paramref name="days"/> days before <paramref name="today"/>, each day
    /// between 40 % and 140 % of the goal. The walks start between 9:00 and 17:00 and don't overlap.
    /// </summary>
    public static IReadOnlyList<Walk> ForPastDays(DateOnly today, int days, int dailyGoal, Random random, TimeZoneInfo zone)
    {
        var walks = new List<Walk>();
        for (var i = 1; i <= days; i++)
            walks.AddRange(ForDay(today.AddDays(-i), dailyGoal, random, zone));
        return walks;
    }

    static IEnumerable<Walk> ForDay(DateOnly day, int dailyGoal, Random random, TimeZoneInfo zone)
    {
        var total = Math.Min(MaxStepsPerDay, (int)Math.Round(dailyGoal * (0.4 + random.NextDouble())));
        var weights = Enumerable.Range(0, random.Next(1, 4)).Select(_ => 0.75 + random.NextDouble() / 2).ToList();
        var steps = new int[weights.Count];
        for (var k = 0; k < steps.Length - 1; k++)
            steps[k] = (int)(total * weights[k] / weights.Sum());
        steps[^1] = total - steps[..^1].Sum();
        var minutes = steps.Select(s => Math.Max(1, (int)Math.Round(s / (double)StepsPerMinute))).ToArray();

        // The time not spent walking before the last walk starts, shared out as gaps in front of each walk.
        var slack = Math.Max(0, StartWindowMinutes - 1 - minutes[..^1].Sum());
        var at = day.ToDateTime(FirstStart);
        for (var k = 0; k < steps.Length; k++)
        {
            at = at.AddMinutes(random.Next(0, slack / steps.Length + 1));
            var start = new DateTimeOffset(at, zone.GetUtcOffset(at));
            yield return Create(start, steps[k], minutes[k], steps[k] * MetresPerStep, steps[k] * KcalPerStep);
            at = at.AddMinutes(minutes[k]);
        }
    }

    /// <summary>Every test walk in the database.</summary>
    public static IReadOnlyList<Walk> All(WalkRepository repository) =>
        repository.GetWalks(DateTimeOffset.MinValue, DateTimeOffset.MaxValue).Where(w => w.PadAddress == Marker).ToList();

    /// <summary>Deletes every test walk and leaves the others alone. Returns how many it deleted.</summary>
    public static int Remove(WalkRepository repository)
    {
        var walks = All(repository);
        foreach (var walk in walks)
            repository.Delete(walk.Id);
        return walks.Count;
    }
}
