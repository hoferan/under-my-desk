using System.Globalization;
using FluentAssertions;
using UnderMyDesk.Core.Share;
using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.Core.Tests.Share;

public class DayCardTests
{
    static readonly DateOnly Tuesday = new(2026, 12, 15);

    static DayTotals Day(int steps) => new(Tuesday, steps, 5210, 4360, 312, 2);

    static DayCard Card(int steps, int goal = 10000, UnitPrefs? units = null, IFormatProvider? culture = null) =>
        DayCard.From(Day(steps), goal, units ?? new UnitPrefs(), culture);

    [Fact]
    public void Below_the_goal_counts_what_is_left()
    {
        var card = Card(8214);
        card.Steps.Should().Be("8,214");
        card.GoalLabel.Should().Be("of 10,000 steps");
        card.GoalLine.Should().Be("1,786 to go");
        card.IsGoalReached.Should().BeFalse();
        card.Laps.Should().Be(0);
        card.Progress.Should().BeApproximately(0.8214, 1e-9);
    }

    [Fact]
    public void At_the_goal_the_ring_is_one_full_lap()
    {
        var card = Card(10000);
        card.GoalLine.Should().Be("Goal reached");
        card.IsGoalReached.Should().BeTrue();
        card.Laps.Should().Be(1);
        card.Progress.Should().Be(0);
    }

    [Fact]
    public void Past_the_goal_says_how_far_over()
    {
        var card = Card(13140);
        card.GoalLine.Should().Be("Goal reached, 3,140 over");
        card.IsGoalReached.Should().BeTrue();
        card.Laps.Should().Be(1);
        card.Progress.Should().BeApproximately(0.314, 1e-9);
    }

    [Fact]
    public void A_goal_of_zero_counts_as_one_step()
    {
        var card = Card(50, goal: 0);
        card.GoalLabel.Should().Be("of 1 step");
        card.IsGoalReached.Should().BeTrue();
        card.Laps.Should().Be(50);
    }

    [Fact]
    public void Figures_follow_the_units()
    {
        var metric = Card(8214);
        (metric.Time, metric.Distance, metric.DistanceUnit, metric.Energy, metric.EnergyUnit)
            .Should().Be(("1:12:40", "5.21", "km", "312", "kcal"));

        var imperial = Card(8214, units: new UnitPrefs(DistanceUnit.Mile, EnergyUnit.Kilojoule));
        (imperial.Distance, imperial.DistanceUnit, imperial.Energy, imperial.EnergyUnit)
            .Should().Be(("3.24", "mi", "1,305", "kJ"));

        var beers = Card(8214, units: new UnitPrefs(Energy: EnergyUnit.Beer));
        (beers.Energy, beers.EnergyUnit).Should().Be(("2.2", "beers"));
    }

    [Fact]
    public void Numbers_follow_the_culture()
    {
        var swiss = Card(8214, culture: CultureInfo.GetCultureInfo("de-CH"));
        swiss.Steps.Should().Be("8’214");
        swiss.Distance.Should().Be("5.21");

        Card(8214, culture: CultureInfo.GetCultureInfo("en-US")).Date.Should().Be("Tuesday, December 15");
    }

    [Fact]
    public void Date_title_and_file_name()
    {
        var card = Card(8214);
        card.Date.Should().Be("Tuesday, 15 December");
        card.Title.Should().Be("My walk on Tuesday, 15 December");
        card.FileName.Should().Be("under-my-desk-2026-12-15.png");
    }
}
