using FluentAssertions;
using UnderMyDesk.Core.Stats;
using Xunit;

namespace UnderMyDesk.Core.Tests.Stats;

public class PeriodTests
{
    [Fact]
    public void Week_runs_Monday_to_Sunday()
    {
        var week = Period.Containing(PeriodKind.Week, new DateOnly(2026, 12, 3));

        week.First.Should().Be(new DateOnly(2026, 11, 30));
        week.Last.Should().Be(new DateOnly(2026, 12, 6));
    }

    [Theory]
    [InlineData(2026, 11, 30)]
    [InlineData(2026, 2, 28)]
    [InlineData(2028, 2, 29)]
    [InlineData(2026, 12, 31)]
    public void Month_is_the_calendar_month(int year, int month, int lastDay)
    {
        var period = Period.Containing(PeriodKind.Month, new DateOnly(year, month, 15));

        period.First.Should().Be(new DateOnly(year, month, 1));
        period.Last.Should().Be(new DateOnly(year, month, lastDay));
    }

    [Fact]
    public void Previous_and_next_step_by_whole_weeks_across_the_year()
    {
        var week = Period.Containing(PeriodKind.Week, new DateOnly(2027, 1, 6));

        var previous = week.Previous();

        previous.Should().Be(new Period(PeriodKind.Week, new DateOnly(2026, 12, 28), new DateOnly(2027, 1, 3)));
        previous.Next().Should().Be(week);
    }

    [Fact]
    public void Previous_and_next_step_by_calendar_months()
    {
        var march = Period.Containing(PeriodKind.Month, new DateOnly(2026, 3, 31));

        march.Previous().Should().Be(Period.Containing(PeriodKind.Month, new DateOnly(2026, 2, 1)));
        march.Previous().Previous().Previous().Should().Be(Period.Containing(PeriodKind.Month, new DateOnly(2025, 12, 1)));
        march.Next().First.Should().Be(new DateOnly(2026, 4, 1));
    }

    [Fact]
    public void Contains_includes_both_ends()
    {
        var week = Period.Containing(PeriodKind.Week, new DateOnly(2026, 12, 3));

        week.Contains(new DateOnly(2026, 11, 30)).Should().BeTrue();
        week.Contains(new DateOnly(2026, 12, 6)).Should().BeTrue();
        week.Contains(new DateOnly(2026, 12, 7)).Should().BeFalse();
        week.Contains(new DateOnly(2026, 11, 29)).Should().BeFalse();
    }

    [Theory]
    [InlineData(PeriodKind.Week)]
    [InlineData(PeriodKind.Month)]
    public void Only_periods_before_today_have_a_next(PeriodKind kind)
    {
        var today = new DateOnly(2026, 12, 3);
        var current = Period.Containing(kind, today);

        current.HasNext(today).Should().BeFalse();
        current.Next().HasNext(today).Should().BeFalse();
        current.Previous().HasNext(today).Should().BeTrue();
    }

    [Fact]
    public void A_period_ending_yesterday_has_a_next()
    {
        var sunday = new DateOnly(2026, 12, 6);

        Period.Containing(PeriodKind.Week, sunday).HasNext(sunday.AddDays(1)).Should().BeTrue();
    }

    [Fact]
    public void A_week_can_start_on_Sunday()
    {
        var week = Period.Containing(PeriodKind.Week, new DateOnly(2026, 12, 3), DayOfWeek.Sunday);

        (week.First, week.Last).Should().Be((new DateOnly(2026, 11, 29), new DateOnly(2026, 12, 5)));
        week.Previous().Should().Be(new Period(PeriodKind.Week, new DateOnly(2026, 11, 22), new DateOnly(2026, 11, 28)));
        week.Next().First.DayOfWeek.Should().Be(DayOfWeek.Sunday);
        Period.Containing(PeriodKind.Week, new DateOnly(2026, 11, 29), DayOfWeek.Sunday).Should().Be(week);
    }
}
