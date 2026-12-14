using FluentAssertions;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;

namespace UnderMyDesk.Core.Tests.Stats;

public class DayTimelineTests
{
    static readonly TimeSpan Offset = TimeSpan.FromHours(1);
    static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("UTC+1", Offset, "UTC+1", "UTC+1");
    static readonly DateOnly Day = new(2026, 12, 11);

    static DateTimeOffset At(int hour, int minute = 0) => new(2026, 12, 11, hour, minute, 0, Offset);

    static Walk Closed(DateTimeOffset start, DateTimeOffset end) =>
        new(1, start, end, (int)(end - start).TotalSeconds, 100, 150, 5);

    static DayTimeline Build(DateTimeOffset now, params Walk[] walks) => DayTimeline.Build(Day, walks, now, Zone);

    [Fact]
    public void Without_walks_the_strip_covers_the_working_day()
    {
        var timeline = Build(At(10));

        (timeline.Start, timeline.End, timeline.Now).Should().Be((8, 18, 10));
        timeline.Bars.Should().BeEmpty();
    }

    [Fact]
    public void Each_walk_is_a_bar_in_hours_of_the_day()
    {
        var timeline = Build(At(15), Closed(At(9), At(9, 30)), Closed(At(13, 15), At(14)));

        timeline.Bars.Should().Equal(new TimelineBar(9, 9.5, false), new TimelineBar(13.25, 14, false));
    }

    [Fact]
    public void The_strip_widens_to_whole_hours_for_early_walks_and_late_evenings()
    {
        var timeline = Build(At(19, 20), Closed(At(6, 40), At(7, 10)));

        (timeline.Start, timeline.End).Should().Be((6, 20));
    }

    [Fact]
    public void The_open_walk_ends_at_its_last_step()
    {
        var open = new Walk(1, At(10), null, 900, 700, 1000, 40, LastActiveAt: At(10, 15));

        var timeline = Build(At(10, 20), open);

        timeline.Bars.Should().Equal(new TimelineBar(10, 10.25, true));
        timeline.Now.Should().BeApproximately(10 + 20 / 60.0, 1e-9);
    }

    [Fact]
    public void An_open_walk_without_a_last_step_ends_after_its_belt_time()
    {
        var open = new Walk(1, At(10), null, 1800, 700, 1000, 40);

        Build(At(11), open).Bars.Should().Equal(new TimelineBar(10, 10.5, true));
    }

    [Fact]
    public void A_walk_from_before_midnight_starts_at_midnight()
    {
        var timeline = Build(At(9), Closed(At(0).AddMinutes(-20), At(0, 10)));

        timeline.Start.Should().Be(0);
        timeline.Bars.Should().ContainSingle().Which.From.Should().Be(0);
    }

    [Theory]
    [InlineData(8, 0)]
    [InlineData(13, 0.5)]
    [InlineData(18, 1)]
    [InlineData(5, 0)]
    [InlineData(21, 1)]
    public void Position_is_the_share_of_the_strip(double hour, double expected) =>
        Build(At(10)).Position(hour).Should().Be(expected);

    static DayTimeline WithGoal(DateTimeOffset now, DateTimeOffset goalAt, bool reached = false) =>
        DayTimeline.Build(Day, [Closed(At(9), At(9, 30))], now, Zone, goalAt, reached);

    [Fact]
    public void Without_a_goal_time_there_is_no_mark() =>
        Build(At(10)).Goal.Should().BeNull();

    [Fact]
    public void A_goal_later_today_is_marked_and_widens_the_strip()
    {
        var timeline = WithGoal(At(17, 30), At(18, 40));

        timeline.Goal!.At.Should().BeApproximately(18 + 40 / 60.0, 1e-9);
        timeline.Goal.Reached.Should().BeFalse();
        timeline.End.Should().Be(19);
    }

    [Fact]
    public void A_goal_past_midnight_is_not_marked()
    {
        var timeline = WithGoal(At(23, 30), At(23, 30).AddHours(1));

        timeline.Goal.Should().BeNull();
        timeline.End.Should().Be(24);
    }

    [Fact]
    public void A_reached_goal_keeps_its_time()
    {
        var timeline = WithGoal(At(15), At(11, 40), reached: true);

        timeline.Goal!.At.Should().BeApproximately(11 + 40 / 60.0, 1e-9);
        timeline.Goal.Reached.Should().BeTrue();
        timeline.End.Should().Be(18);
    }

    [Fact]
    public void A_goal_reached_before_midnight_starts_at_midnight() =>
        WithGoal(At(9), At(0).AddMinutes(-10), reached: true).Goal!.At.Should().Be(0);
}
