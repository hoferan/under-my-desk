using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using FluentAssertions;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Sessions;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>Opening a day from a History bar, and deleting one of its walks with Undo.</summary>
public class HistoryDayTests
{
    static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
                yield return match;
            foreach (var deeper in Descendants<T>(child))
                yield return deeper;
        }
    }

    static DateTimeOffset At(DateOnly day, int hour) => new(day.ToDateTime(new TimeOnly(hour, 0)));

    sealed class TestClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now => now;
    }

    [Fact]
    public void History_takes_today_from_the_trackers_clock() => UiThread.Run(() =>
    {
        // Not the real date, so History must ask the tracker, as Today does.
        var today = new DateOnly(2026, 6, 10);
        var tracker = UiThread.NewTracker([UiThread.Urtm028], new TestClock(At(today, 12)));
        var model = new HistoryViewModel(tracker);

        model.Attach();

        model.Period.Contains(today).Should().BeTrue();
        model.Bars.Should().ContainSingle(b => b.IsToday).Which.Day.Should().Be(today);
        model.NextCommand.CanExecute(null).Should().BeFalse("nothing comes after the week of today");
        model.Detach();
    });

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void A_day_opens_below_the_chart_and_deletes_with_undo(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var view = new HistoryView(tracker);
        var model = (HistoryViewModel)view.DataContext;
        model.Attach();
        model.PreviousCommand.Execute(null);
        var day = model.Period.First.AddDays(2);
        var morning = tracker.Repository.Insert(new Walk(0, At(day, 9), At(day, 9).AddMinutes(30), 1800, 2400, 3200, 95));
        tracker.Repository.Insert(new Walk(0, At(day, 14), At(day, 14).AddMinutes(10), 600, 700, 1000, 30));
        model.Refresh();
        UiThread.Layout(view, 1040, 1400);

        var name = day.ToString("ddd d MMM", CultureInfo.InvariantCulture);
        var bar = model.Bars.Single(b => b.Day == day);
        bar.Tip.Should().Be($"{name}: 4,200 steps, goal not reached");
        var buttons = Descendants<Button>(view.BarList).ToList();
        buttons.Should().HaveCount(7).And.OnlyContain(b => b.IsEnabled, "a past week has no future days");
        AutomationProperties.GetName(buttons[2]).Should().Be(bar.Tip);
        view.DayPanel.Visibility.Should().Be(Visibility.Collapsed);

        buttons[2].Command.Execute(buttons[2].CommandParameter);
        UiThread.Layout(view, 1040, 1400);
        model.HasDay.Should().BeTrue();
        model.Bars.Single(b => b.Day == day).IsSelected.Should().BeTrue();
        view.DayPanel.Visibility.Should().Be(Visibility.Visible);
        view.DayHeading.Text.Should().Be(day.ToString(
            day.Year == DateTime.Today.Year ? "dddd, d MMMM" : "dddd, d MMMM yyyy", CultureInfo.InvariantCulture));
        model.DayTiles.Select(t => t.Label).Should().Equal("Steps", "Time", "Distance", "Energy");
        model.DayTiles[0].Value.Should().Be("4,200");
        model.DayTiles[2].Should().Be(new TotalTile("Distance", "3.10", "km"));
        model.DayWalks.Rows.Should().HaveCount(2);

        model.DayWalks.DeleteCommand.Execute(model.DayWalks.Rows.Single(r => r.Id == morning));
        UiThread.Layout(view, 1040, 1400);
        model.DayWalks.Rows.Should().ContainSingle();
        model.DayTiles[0].Value.Should().Be("1,000");
        model.Bars.Single(b => b.Day == day).Value.Should().Be("1,000", "the bar follows the delete");
        model.Tiles[0].Value.Should().Be("1,000");
        model.DayWalks.CanUndo.Should().BeTrue();
        view.DayTable.UndoBar.Visibility.Should().Be(Visibility.Visible);

        model.DayWalks.UndoCommand.Execute(null);
        UiThread.Layout(view, 1040, 1400);
        model.DayWalks.Rows.Should().HaveCount(2);
        model.DayTiles[0].Value.Should().Be("4,200");
        model.Tiles[0].Value.Should().Be("4,200");
        view.DayTable.UndoBar.Visibility.Should().Be(Visibility.Collapsed);

        model.CloseDayCommand.Execute(null);
        UiThread.Layout(view, 1040, 1400);
        model.HasDay.Should().BeFalse();
        model.Bars.Should().OnlyContain(b => !b.IsSelected);
        view.DayPanel.Visibility.Should().Be(Visibility.Collapsed);
        model.Detach();
    });

    [Fact]
    public void An_empty_day_says_so_and_another_period_closes_the_day() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var view = new HistoryView(tracker);
        var model = (HistoryViewModel)view.DataContext;
        model.Attach();
        model.PreviousCommand.Execute(null);
        var bar = model.Bars[0];
        bar.Tip.Should().Be($"{bar.Day.ToString("ddd d MMM", CultureInfo.InvariantCulture)}: no walks");

        model.OpenDayCommand.Execute(bar);
        UiThread.Layout(view, 1040, 1400);
        model.DayWalks.ShowEmptyText.Should().BeTrue();
        view.DayTable.EmptyLine.Text.Should().Be("No walks on this day.");
        view.DayTable.EmptyLine.Visibility.Should().Be(Visibility.Visible);

        model.NextCommand.Execute(null);
        model.HasDay.Should().BeFalse("the day isn't in this week");
        model.Detach();
    });

    [Fact]
    public void Future_days_cannot_be_opened() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var model = new HistoryViewModel(UiThread.NewTracker([UiThread.Urtm028])) { IsMonth = true };
        var today = DateOnly.FromDateTime(DateTime.Now);
        model.Bars.Where(b => b.Day > today).Should().OnlyContain(b => !b.CanOpen);
        model.Bars.Where(b => b.Day <= today).Should().OnlyContain(b => b.CanOpen);
        var future = model.Bars.FirstOrDefault(b => b.Day > today);
        if (future is null)
            return;
        future.Tip.Should().Be(future.Day.ToString("ddd d MMM", CultureInfo.InvariantCulture));
        model.OpenDayCommand.Execute(future);
        model.HasDay.Should().BeFalse();
    });
}
