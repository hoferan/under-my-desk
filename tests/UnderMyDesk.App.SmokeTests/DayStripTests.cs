using System.Windows;
using FluentAssertions;
using UnderMyDesk.App.Controls;
using UnderMyDesk.Core.Stats;

namespace UnderMyDesk.App.SmokeTests;

public class DayStripTests
{
    static DayStrip Strip(double now, TimelineGoal? goal) =>
        new() { Timeline = new DayTimeline(8, 18, [], now, goal) };

    [Fact]
    public void No_goal_no_flag() => UiThread.Run(() =>
        Strip(13, null).FlagX(500).Should().BeNull());

    [Fact]
    public void The_flag_stands_at_the_goal_time() => UiThread.Run(() =>
        Strip(10, new TimelineGoal(13, false)).FlagX(500).Should().BeApproximately(250, 1e-6));

    [Fact]
    public void An_estimate_keeps_clear_of_the_now_tick() => UiThread.Run(() =>
        Strip(13, new TimelineGoal(13.02, false)).FlagX(500).Should().BeGreaterThanOrEqualTo(253));

    [Fact]
    public void A_reached_goal_is_not_moved() => UiThread.Run(() =>
        Strip(13, new TimelineGoal(13.02, true)).FlagX(500).Should().BeApproximately(251, 1e-6));

    // The pole stays on the strip at its time; the pennant may reach into the card's padding on the right.
    [Fact]
    public void A_goal_at_the_end_of_the_strip_stands_at_its_time() => UiThread.Run(() =>
        Strip(10, new TimelineGoal(18, false)).FlagX(500).Should().BeGreaterThan(500 - DayStrip.FlagWidth).And.BeLessThan(500));

    [Fact]
    public void Near_the_end_an_estimate_still_keeps_clear_of_the_now_tick() => UiThread.Run(() =>
        Strip(17.9, new TimelineGoal(17.95, false)).FlagX(500).Should().BeGreaterThanOrEqualTo(495 + 3 - 1e-9));

    [Fact]
    public void The_strip_has_room_for_the_flag() => UiThread.Run(() =>
    {
        var strip = Strip(10, null);
        strip.Measure(new Size(500, double.PositiveInfinity));
        // Room for the flag, the track (10) with the now tick sticking out by 3 above and below, a 5 px gap and the
        // hour labels.
        strip.DesiredSize.Height.Should().BeGreaterThan(DayStrip.FlagRoom + 3 + 10 + 3 + 5);
        var labels = strip.DesiredSize.Height - (DayStrip.FlagRoom + 3 + 10 + 3 + 5);
        labels.Should().BeInRange(10, 20);
    });
}
