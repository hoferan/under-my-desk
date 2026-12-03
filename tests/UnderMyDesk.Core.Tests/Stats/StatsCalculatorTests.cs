using FluentAssertions;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;
using Xunit;

namespace UnderMyDesk.Core.Tests.Stats;

public class StatsCalculatorTests
{
    private static readonly TimeZoneInfo Tz =
        TimeZoneInfo.CreateCustomTimeZone("test+1", TimeSpan.FromHours(1), "test+1", "test+1");

    private static readonly DateOnly D1 = new(2026, 12, 3);

    private static DateTimeOffset Local(DateOnly day, int h, int m) =>
        new(day.Year, day.Month, day.Day, h, m, 0, TimeSpan.FromHours(1));

    private static Walk W(long id, DateTimeOffset start, int steps, int sec = 600, double m = 500, double kcal = 20, DateTimeOffset? end = null) =>
        new(id, start, end ?? start.AddSeconds(sec), sec, m, steps, kcal);

    [Fact]
    public void Today_sums_saved_and_current_without_double_count()
    {
        var saved = W(5, Local(D1, 8, 0), 1000, 600, 500, 20);
        var other = W(6, Local(D1, 12, 0), 500, 300, 200, 10);
        var current = saved with { ElapsedSec = 900, Steps = 1500, DistanceM = 750, Kcal = 30, StartedAt = saved.StartedAt.AddTicks(1) };

        var t = StatsCalculator.Today(new[] { saved, other }, current, D1, Tz);

        t.Steps.Should().Be(2000);
        t.ElapsedSec.Should().Be(1200);
        t.DistanceM.Should().Be(950);
        t.Kcal.Should().Be(40);
        t.WalkCount.Should().Be(2);
        t.Day.Should().Be(D1);
    }

    [Fact]
    public void Today_adds_unsaved_current_with_id_zero()
    {
        var saved = W(5, Local(D1, 8, 0), 1000);
        var current = W(0, Local(D1, 9, 0), 300);

        var t = StatsCalculator.Today(new[] { saved }, current, D1, Tz);

        t.Steps.Should().Be(1300);
        t.WalkCount.Should().Be(2);
    }

    [Fact]
    public void Today_ignores_other_days_and_null_current()
    {
        var yesterday = W(1, Local(D1.AddDays(-1), 20, 0), 900);
        var today = W(2, Local(D1, 7, 0), 100);

        var t = StatsCalculator.Today(new[] { yesterday, today }, null, D1, Tz);

        t.Steps.Should().Be(100);
        t.WalkCount.Should().Be(1);
    }

    [Fact]
    public void Walk_across_midnight_counts_on_start_day()
    {
        var walk = W(1, Local(D1, 23, 50), 4000, 2400, 3000, 100, Local(D1.AddDays(1), 0, 30));

        StatsCalculator.Today(new[] { walk }, null, D1, Tz).Steps.Should().Be(4000);
        StatsCalculator.Today(new[] { walk }, null, D1.AddDays(1), Tz).WalkCount.Should().Be(0);
        StatsCalculator.Today(Array.Empty<Walk>(), walk with { Id = 0 }, D1.AddDays(1), Tz).WalkCount.Should().Be(0);

        var days = StatsCalculator.Days(new[] { walk }, D1, D1.AddDays(1), Tz);
        days[0].Steps.Should().Be(4000);
        days[0].ElapsedSec.Should().Be(2400);
        days[1].Steps.Should().Be(0);
        days[1].WalkCount.Should().Be(0);
    }

    [Fact]
    public void Days_fills_empty_days_with_zero()
    {
        var a = W(1, Local(D1, 8, 0), 100);
        var b = W(2, Local(D1, 9, 0), 200);
        var c = W(3, Local(D1.AddDays(2), 8, 0), 50);

        var days = StatsCalculator.Days(new[] { c, a, b }, D1, D1.AddDays(2), Tz);

        days.Select(d => d.Day).Should().Equal(D1, D1.AddDays(1), D1.AddDays(2));
        days.Select(d => d.Steps).Should().Equal(300, 0, 50);
        days.Select(d => d.WalkCount).Should().Equal(2, 0, 1);
        days[1].DistanceM.Should().Be(0);
        days[1].Kcal.Should().Be(0);
    }

    [Fact]
    public void Days_ignores_walks_outside_range()
    {
        var before = W(1, Local(D1.AddDays(-1), 8, 0), 100);
        var inside = W(2, Local(D1, 8, 0), 200);
        var after = W(3, Local(D1.AddDays(3), 8, 0), 300);

        var days = StatsCalculator.Days(new[] { before, inside, after }, D1, D1.AddDays(1), Tz);

        days.Should().HaveCount(2);
        days.Sum(d => d.Steps).Should().Be(200);
    }

    [Fact]
    public void Days_with_from_after_to_is_empty()
    {
        StatsCalculator.Days(Array.Empty<Walk>(), D1.AddDays(1), D1, Tz).Should().BeEmpty();
    }

    [Fact]
    public void Day_is_computed_in_the_given_zone()
    {
        // 23:30 UTC is 00:30 next day at +01:00
        var utc = new DateTimeOffset(2026, 12, 3, 23, 30, 0, TimeSpan.Zero);
        var walk = W(1, utc, 100);

        StatsCalculator.Today(new[] { walk }, null, D1.AddDays(1), Tz).WalkCount.Should().Be(1);
        StatsCalculator.Today(new[] { walk }, null, D1, Tz).WalkCount.Should().Be(0);
    }

    [Theory]
    [InlineData(5000, 10000, 0.5)]
    [InlineData(10000, 10000, 1.0)]
    [InlineData(25000, 10000, 1.0)]
    [InlineData(-5, 10000, 0.0)]
    [InlineData(5000, 0, 0.0)]
    [InlineData(5000, -1, 0.0)]
    public void GoalProgress_clamps_to_0_1(int steps, int goal, double expected)
    {
        StatsCalculator.GoalProgress(steps, goal).Should().Be(expected);
    }

    [Fact]
    public void GoalProgress_clamps_at_1()
    {
        StatsCalculator.GoalProgress(12000, 10000).Should().Be(1.0);
    }

    [Fact]
    public void WeekStart_is_the_monday_of_the_week()
    {
        var monday = new DateOnly(2026, 11, 30);
        StatsCalculator.WeekStart(monday).Should().Be(monday);
        StatsCalculator.WeekStart(new DateOnly(2026, 12, 6)).Should().Be(monday);
        StatsCalculator.WeekStart(new DateOnly(2026, 12, 3)).Should().Be(monday);
        StatsCalculator.WeekStart(new DateOnly(2026, 12, 7)).Should().Be(new DateOnly(2026, 12, 7));
    }

    [Theory]
    [InlineData(DayOfWeek.Sunday, 2026, 11, 29)]
    [InlineData(DayOfWeek.Saturday, 2026, 11, 28)]
    [InlineData(DayOfWeek.Thursday, 2026, 12, 3)]
    public void WeekStart_follows_the_first_day_of_the_week(DayOfWeek first, int year, int month, int day) =>
        StatsCalculator.WeekStart(new DateOnly(2026, 12, 3), first).Should().Be(new DateOnly(year, month, day));
}
