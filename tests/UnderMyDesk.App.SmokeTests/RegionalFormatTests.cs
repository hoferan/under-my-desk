using System.Globalization;
using System.Windows;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>English words, with numbers, times, dates and weeks in the regional format of Windows.</summary>
public class RegionalFormatTests
{
    // Switches the UI thread to another regional format, as Windows Settings does, and tells the tracker.
    static void UseRegion(TrackerService tracker, string culture)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        tracker.OnRegionalFormatChanged();
    }

    static void Restore() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");

    static TrackerService TrackerWithAWalk()
    {
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var start = new DateTimeOffset(DateTime.Today.AddHours(6).AddMinutes(13));
        tracker.Repository.Insert(new Walk(0, start, start.AddMinutes(90), 5400, 7300, 12345, 400));
        tracker.ReloadToday();
        return tracker;
    }

    [Fact]
    public void Today_the_tray_and_the_taskbar_follow_a_change_of_the_region() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = TrackerWithAWalk();
        var today = new TodayViewModel(tracker);
        today.Attach();
        var window = new MainWindow(tracker, Updater.NotInstalled);
        try
        {
            today.Steps.Should().Be("12,345");
            today.Walks.Rows.Single().Range.Should().Be("06:13 to 07:43");

            UseRegion(tracker, "de-CH");
            today.Steps.Should().Be("12’345");
            today.Distance.Should().Be("7.30");
            TrayIcon.ToolTip(tracker).Should().StartWith("12’345 steps today");
            window.TaskbarItemInfo.Description.Should().StartWith("12’345 of 10’000 steps");

            UseRegion(tracker, "en-US");
            today.Walks.Rows.Single().Range.Should().Be("6:13 AM to 7:43 AM");
            today.DateText.Should().Be(DateTime.Today.ToString("dddd, MMMM d", CultureInfo.InvariantCulture));

            UseRegion(tracker, "de-DE");
            today.Distance.Should().Be("7,30");
            today.Energy.Should().Be("400");
        }
        finally
        {
            Restore();
            today.Detach();
        }
    });

    [Fact]
    public void History_weeks_start_on_the_first_day_of_the_region() => UiThread.Run(() =>
    {
        var tracker = TrackerWithAWalk();
        var model = new HistoryViewModel(tracker);
        model.Attach();
        try
        {
            model.Period.First.DayOfWeek.Should().Be(DayOfWeek.Monday);
            model.Bars[0].Label.Should().Be("Mon");

            UseRegion(tracker, "en-US");
            model.Period.First.DayOfWeek.Should().Be(DayOfWeek.Sunday);
            model.Period.Contains(DateOnly.FromDateTime(DateTime.Today)).Should().BeTrue("the shown week keeps today");
            model.Bars[0].Label.Should().Be("Sun");
            model.Heading.Should().StartWith("This week, ");
            model.Tiles[0].Value.Should().Be("12,345");

            model.PreviousCommand.Execute(null);
            model.Period.First.DayOfWeek.Should().Be(DayOfWeek.Sunday);
            model.Heading.Should().StartWith("Last week, ");
        }
        finally
        {
            Restore();
            model.Detach();
        }
    });

    [Fact]
    public void A_US_week_title_puts_the_month_first() => UiThread.Run(() =>
    {
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var today = new DateOnly(2026, 12, 3);
            HistoryViewModel.Title(Period.Containing(PeriodKind.Week, today, DayOfWeek.Sunday), today)
                .Should().Be("This week, Nov 29 to Dec 5");
            HistoryViewModel.Title(Period.Containing(PeriodKind.Week, new DateOnly(2025, 11, 19), DayOfWeek.Sunday), today)
                .Should().Be("Nov 16 to Nov 22, 2025");
        }
        finally
        {
            Restore();
        }
    });

    [Fact]
    public void Settings_shows_and_reads_the_goal_in_the_region() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var view = new SettingsView(tracker, Updater.NotInstalled, () => null);
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        try
        {
            UseRegion(tracker, "de-DE");
            view.GoalBox.Text.Should().Be("10.000");
            view.GoalHint.Text.Should().Be("From 1.000 to 50.000 steps.");

            view.GoalBox.Text = "12.500";
            view.GoalBox.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
            tracker.DailyGoal.Should().Be(12500);
            view.GoalBox.Text.Should().Be("12.500");
        }
        finally
        {
            Restore();
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
        }
    });

    [Fact]
    public void The_status_says_when_the_walk_ends_in_the_time_of_the_region()
    {
        var facts = new Core.Pads.PadFacts(1, "Office", Core.Pads.BluetoothState.On, Connected: false,
            WalkOpen: true, WalkEndsAt: new TimeOnly(18, 40));
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            Core.Pads.PadStateText.Describe(facts).Text.Should().Be("The walk ends at 6:40 PM unless Office comes back.");
        }
        finally
        {
            Restore();
        }
    }
}
