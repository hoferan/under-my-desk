using FluentAssertions;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;

namespace UnderMyDesk.Core.Tests.Stats;

public class TimeToGoalTests
{
    static readonly DateTimeOffset Start = new(2026, 12, 4, 9, 0, 0, TimeSpan.FromHours(1));

    static Walk At(int sec, int steps, DateTimeOffset? start = null) =>
        new(1, start ?? Start, null, sec, steps * 0.7, steps, steps * 0.04);

    /// <summary>A walk at a steady pace, fed to the estimate once a second like the tracker does.</summary>
    sealed class Pad(TimeToGoal estimate, DateTimeOffset? start = null)
    {
        double _steps;

        public int Sec { get; private set; } = -1;
        public int Steps => (int)_steps;

        public int? WalkTo(int sec, double perMinute, int stepsLeft = 100000)
        {
            int? result = null;
            while (Sec < sec)
            {
                Sec++;
                _steps += perMinute / 60;
                result = estimate.Update(At(Sec, Steps, start), walking: true, stepsLeft);
            }
            return result;
        }

        public int? Now(int stepsLeft, bool walking = true) => estimate.Update(At(Sec, Steps, start), walking, stepsLeft);
    }

    [Fact]
    public void No_estimate_in_the_first_two_minutes_of_a_walk()
    {
        var pad = new Pad(new TimeToGoal());

        pad.WalkTo(119, 100).Should().BeNull();
        pad.WalkTo(120, 100).Should().NotBeNull();
    }

    [Fact]
    public void The_pace_comes_from_the_last_five_minutes()
    {
        var pad = new Pad(new TimeToGoal());
        pad.WalkTo(600, 60);

        // Five minutes at 120 steps a minute push the slow start out of the window.
        pad.WalkTo(900, 120);
        pad.WalkTo(930, 120, stepsLeft: 1200).Should().Be(10);
    }

    [Fact]
    public void Starting_the_app_in_the_middle_of_a_walk_waits_for_two_minutes_of_pace()
    {
        var late = new TimeToGoal();
        late.Update(At(600, 1000), walking: true, 5000).Should().BeNull();
        late.Update(At(719, 1198), walking: true, 5000).Should().BeNull();
        late.Update(At(720, 1200), walking: true, 5000).Should().Be(50);
    }

    [Fact]
    public void No_estimate_while_the_belt_stands()
    {
        var pad = new Pad(new TimeToGoal());
        pad.WalkTo(300, 100).Should().NotBeNull();

        pad.Now(5000, walking: false).Should().BeNull();
        pad.WalkTo(301, 100, stepsLeft: 5000).Should().Be(50, "the pace before the pause still counts");
    }

    [Fact]
    public void No_estimate_once_the_goal_is_reached()
    {
        var pad = new Pad(new TimeToGoal());
        pad.WalkTo(300, 100);

        pad.WalkTo(301, 100, stepsLeft: 0).Should().BeNull();
        pad.WalkTo(302, 100, stepsLeft: -40).Should().BeNull();
    }

    [Theory]
    [InlineData(3700, 37)] // 100 steps a minute
    [InlineData(3740, 37)]
    [InlineData(3760, 38)]
    [InlineData(20, 1)] // never "0 min"
    [InlineData(5960, 60)] // from an hour on, to five minutes
    [InlineData(6200, 60)]
    [InlineData(6300, 65)]
    [InlineData(6800, 70)]
    public void Minutes_are_rounded(int stepsLeft, int expected)
    {
        var pad = new Pad(new TimeToGoal());
        pad.WalkTo(300, 100);

        pad.WalkTo(330, 100, stepsLeft).Should().Be(expected);
    }

    [Fact]
    public void A_shown_estimate_holds_for_thirty_seconds()
    {
        var pad = new Pad(new TimeToGoal());
        pad.WalkTo(300, 100);
        pad.WalkTo(330, 100, stepsLeft: 3700).Should().Be(37);

        pad.WalkTo(359, 100, stepsLeft: 3000).Should().Be(37);
        pad.WalkTo(360, 100, stepsLeft: 3000).Should().Be(30);
    }

    [Fact]
    public void A_new_walk_starts_over()
    {
        var estimate = new TimeToGoal();
        new Pad(estimate).WalkTo(300, 100).Should().NotBeNull();

        new Pad(estimate, Start.AddHours(1)).WalkTo(60, 100).Should().BeNull();
    }

    [Fact]
    public void No_walk_no_estimate()
    {
        var estimate = new TimeToGoal();
        new Pad(estimate).WalkTo(300, 100);

        estimate.Update(null, walking: false, 5000).Should().BeNull();
    }

    [Theory]
    [InlineData(3000, 1800, 7000, 70)] // 100 steps a minute
    [InlineData(3000, 1800, 3740, 37)]
    [InlineData(3000, 1800, 20, 1)]
    public void Today_pace_is_steps_per_minute_of_belt_time(int steps, int sec, int stepsLeft, int expected) =>
        TimeToGoal.AtPace(steps, sec, stepsLeft).Should().Be(expected);

    [Theory]
    [InlineData(3000, 1800, 0)] // goal reached
    [InlineData(3000, 1800, -50)]
    [InlineData(200, 119, 5000)] // too little walking to know the pace
    [InlineData(0, 600, 5000)]
    public void No_estimate_from_today_pace(int steps, int sec, int stepsLeft) =>
        TimeToGoal.AtPace(steps, sec, stepsLeft).Should().BeNull();

    [Theory]
    [InlineData(1, "about 1 min")]
    [InlineData(37, "about 37 min")]
    [InlineData(60, "about 1 h")]
    [InlineData(70, "about 1 h 10 min")]
    [InlineData(125, "about 2 h 05 min")]
    public void Format_reads_as_a_rough_time(int minutes, string expected) =>
        TimeToGoal.Format(minutes).Should().Be(expected);
}
