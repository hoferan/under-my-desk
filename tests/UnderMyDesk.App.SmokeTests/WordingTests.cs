using FluentAssertions;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.Core.Sessions;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>Counts and today's bar, as History, Today, the tray and the toasts word them.</summary>
public class WordingTests
{
    [Fact]
    public void One_step_reads_as_one_step() => UiThread.Run(() =>
    {
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var start = new DateTimeOffset(DateTime.Today.AddHours(Math.Min(DateTime.Now.Hour, 8)));
        tracker.Repository.Insert(new Walk(0, start, start.AddMinutes(2), 120, 1, 1, 0));
        tracker.ReloadToday();

        TrayIcon.ToolTip(tracker).Should().StartWith("1 step today\n");
        Services.Toasts.WalkSavedText(tracker.TodayWalks[0], new()).Should().Be("2 min, 0.00 km, 1 step");
    });

    [Fact]
    public void History_today_is_drawn_reached_only_at_the_goal_and_counts_its_walking_days() => UiThread.Run(() =>
    {
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var model = new HistoryViewModel(tracker);
        model.Refresh();
        model.Subtitle.Should().Be("No walks");
        model.Tiles[3].Label.Should().Be("Per walking day");
        model.Tiles[2].Label.Should().Be("Time");

        var start = new DateTimeOffset(DateTime.Today.AddHours(Math.Min(DateTime.Now.Hour, 8)));
        tracker.Repository.Insert(new Walk(0, start, start.AddMinutes(40), 2400, 3000, 4500, 120));
        tracker.ReloadToday();
        model.Refresh();

        var today = model.Bars.Single(b => b.IsToday);
        today.Reached.Should().BeFalse("4,500 of 10,000 is not the goal, even today");
        model.Subtitle.Should().Be("Goal reached on 0 of 1 walking day");
        model.Tiles[2].Value.Should().Be("40 min");

        tracker.SetDailyGoal(4000);
        model.Refresh();
        model.Bars.Single(b => b.IsToday).Reached.Should().BeTrue();
        model.Subtitle.Should().Be("Goal reached on 1 of 1 walking day");
    });
}
