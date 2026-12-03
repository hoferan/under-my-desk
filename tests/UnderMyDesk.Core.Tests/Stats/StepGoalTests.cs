using System.Globalization;
using FluentAssertions;
using UnderMyDesk.Core.Stats;

namespace UnderMyDesk.Core.Tests.Stats;

public class StepGoalTests
{
    [Theory]
    [InlineData("8000", 8000)]
    [InlineData("10,000", 10000)]
    [InlineData("12’500", 12500)]
    [InlineData("12'500", 12500)]
    [InlineData(" 9 000 ", 9000)]
    [InlineData("9 000", 9000)]
    [InlineData("1000", 1000)]
    [InlineData("50000", 50000)]
    public void Reads_a_goal_with_group_separators(string text, int expected)
    {
        StepGoal.TryParse(text, out var goal).Should().BeTrue();
        goal.Should().Be(expected);
    }

    [Theory]
    [InlineData("de-DE", "10.000")]
    [InlineData("de-DE", "10,000")]
    [InlineData("de-CH", "10’000")]
    [InlineData("de-CH", "10'000")]
    [InlineData("en-US", "10,000")]
    public void Reads_the_group_separator_of_the_region_and_the_usual_ones(string culture, string text)
    {
        StepGoal.TryParse(text, CultureInfo.GetCultureInfo(culture), out var goal).Should().BeTrue();
        goal.Should().Be(10000);
    }

    [Fact]
    public void Reads_a_goal_grouped_as_in_fr_CH()
    {
        var french = CultureInfo.GetCultureInfo("fr-CH");
        StepGoal.TryParse($"10{french.NumberFormat.NumberGroupSeparator}000", french, out var goal).Should().BeTrue();
        goal.Should().Be(10000);
    }

    [Fact]
    public void A_dot_is_a_group_separator_only_where_the_region_says_so() =>
        StepGoal.TryParse("10.000", CultureInfo.GetCultureInfo("en-US"), out _).Should().BeFalse();

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("999")]
    [InlineData("50001")]
    [InlineData("-5000")]
    [InlineData("8000.5")]
    [InlineData("99999999999")]
    public void Rejects_text_that_is_not_a_goal_in_range(string text) =>
        StepGoal.TryParse(text, out _).Should().BeFalse();

    [Theory]
    [InlineData(999, false)]
    [InlineData(1000, true)]
    [InlineData(50000, true)]
    [InlineData(50001, false)]
    public void IsValid_checks_the_range(int goal, bool expected) => StepGoal.IsValid(goal).Should().Be(expected);
}
