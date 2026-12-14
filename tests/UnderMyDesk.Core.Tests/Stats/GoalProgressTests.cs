using FluentAssertions;
using UnderMyDesk.Core.Stats;

namespace UnderMyDesk.Core.Tests.Stats;

public class GoalProgressTests
{
    [Theory]
    [InlineData(0, 10000, 0)]
    [InlineData(2500, 10000, 0.25)]
    [InlineData(10000, 10000, 1)]
    [InlineData(14000, 10000, 1)]
    [InlineData(-5, 10000, 0)]
    [InlineData(500, 0, 1)]
    public void Value_is_the_share_of_the_goal_up_to_one(int steps, int goal, double expected) =>
        GoalProgress.Value(steps, goal).Should().Be(expected);

    [Theory]
    [InlineData(0, false, true, GoalProgressState.None)]
    [InlineData(0, true, false, GoalProgressState.None)]
    [InlineData(1200, false, true, GoalProgressState.Normal)]
    [InlineData(1200, false, false, GoalProgressState.Normal)]
    [InlineData(1200, true, true, GoalProgressState.Normal)]
    [InlineData(1200, true, false, GoalProgressState.Paused)]
    public void State_is_paused_only_while_an_open_walk_has_no_pad(int steps, bool walkOpen, bool connected,
        GoalProgressState expected) =>
        GoalProgress.State(steps, walkOpen, connected).Should().Be(expected);

    [Theory]
    [InlineData(7500, "Walking on Office", "7,500 of 10,000 steps · Walking on Office")]
    [InlineData(7500, "Looking for Office", "7,500 of 10,000 steps · Looking for Office")]
    [InlineData(0, "", "0 of 10,000 steps")]
    [InlineData(12345, null, "12,345 of 10,000 steps")]
    public void Description_has_the_steps_and_the_pad_state(int steps, string? status, string expected) =>
        GoalProgress.Description(steps, 10000, status).Should().Be(expected);

    [Theory]
    [InlineData("en-US", "7,500 of 10,000 steps")]
    [InlineData("de-CH", "7’500 of 10’000 steps")]
    [InlineData("de-DE", "7.500 of 10.000 steps")]
    public void Description_groups_the_numbers_as_the_region_does(string culture, string expected) =>
        GoalProgress.Description(7500, 10000, null, System.Globalization.CultureInfo.GetCultureInfo(culture))
            .Should().Be(expected);

    [Theory]
    [InlineData(0, 10000, 0, 0)]
    [InlineData(6000, 10000, 0, 0.6)]
    [InlineData(10000, 10000, 1, 0)]
    [InlineData(15000, 10000, 1, 0.5)]
    [InlineData(20000, 10000, 2, 0)]
    [InlineData(35000, 10000, 3, 0.5)]
    [InlineData(1000000, 10000, 100, 0)]
    [InlineData(-5, 10000, 0, 0)]
    [InlineData(500, 0, 0, 0)]
    public void Laps_count_whole_goals_and_the_share_of_the_next(int steps, int goal, int completed, double current) =>
        GoalProgress.Laps(steps, goal).Should().Be(new GoalLaps(completed, current));

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void The_gold_underneath_swaps_every_lap(int completed, bool goalUnderneath) =>
        new GoalLaps(completed, 0.5).GoalUnderneath.Should().Be(goalUnderneath);
}
