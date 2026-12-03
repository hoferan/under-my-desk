using FluentAssertions;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;

namespace UnderMyDesk.Core.Tests.Stats;

public class GoalCrossingTests
{
    static readonly DateTimeOffset Nine = new(2026, 12, 4, 9, 0, 0, TimeSpan.FromHours(1));

    // A walk of `minutes` from `start` with a sample every minute at 100 steps a minute.
    static (Walk, IReadOnlyList<Sample>) Walk(DateTimeOffset start, int minutes, bool open = false)
    {
        var steps = minutes * 100;
        var end = start.AddMinutes(minutes);
        var walk = new Walk(1, start, open ? null : end, minutes * 60, steps * 0.7, steps, 0,
            LastActiveAt: end);
        var samples = Enumerable.Range(1, minutes)
            .Select(m => new Sample(start.AddMinutes(m), 3, m * 60, m * 70, m * 100, 0))
            .ToList();
        return (walk, samples);
    }

    [Fact]
    public void Nothing_below_the_goal()
    {
        GoalCrossing.Find([Walk(Nine, 30)], 5000).Should().BeNull();
    }

    [Fact]
    public void A_crossing_at_a_sample_is_that_sample()
    {
        GoalCrossing.Find([Walk(Nine, 60)], 5000).Should().Be(Nine.AddMinutes(50));
    }

    [Fact]
    public void A_crossing_between_samples_is_interpolated()
    {
        GoalCrossing.Find([Walk(Nine, 60)], 5050).Should().Be(Nine.AddMinutes(50.5));
    }

    [Fact]
    public void Earlier_walks_count_toward_the_goal()
    {
        var later = Nine.AddHours(3);

        GoalCrossing.Find([Walk(later, 60), Walk(Nine, 30)], 5000).Should().Be(later.AddMinutes(20));
    }

    [Fact]
    public void A_walk_without_samples_is_spread_over_its_time()
    {
        var (walk, _) = Walk(Nine, 60);

        GoalCrossing.Find([(walk, [])], 3000).Should().Be(Nine.AddMinutes(30));
    }

    [Fact]
    public void Steps_after_the_last_sample_of_an_open_walk_run_to_its_last_activity()
    {
        var (walk, samples) = Walk(Nine, 50, open: true);
        // 50 more steps in the 30 s since the last sample.
        walk = walk with { Steps = 5050, LastActiveAt = Nine.AddMinutes(50.5) };

        GoalCrossing.Find([(walk, samples)], 5050).Should().Be(Nine.AddMinutes(50.5));
    }

    [Fact]
    public void An_open_walk_without_activity_ends_at_its_elapsed_time()
    {
        var (walk, _) = Walk(Nine, 10, open: true);
        walk = walk with { LastActiveAt = null };

        GoalCrossing.Find([(walk, [])], 1000).Should().Be(Nine.AddMinutes(10));
    }
}
