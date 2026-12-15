#if DEBUG
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FluentAssertions;
using UnderMyDesk.App.Develop;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.App.Theme;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Sessions;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>The Develop page, which only Debug builds have. ReleaseBuildTests checks that Release builds don't.</summary>
public class DevelopTests
{
    static readonly ulong Pad = UiThread.Urtm028.Address;
    static readonly DateOnly Today = new(2026, 12, 15);

    sealed class TestClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now { get; set; } = now;
    }

    // A tracker whose clock stands at 14:07 on 15 December 2026, and the page on it.
    static (TrackerService Tracker, DevelopViewModel Page) Page()
    {
        var tracker = UiThread.NewTracker([UiThread.Urtm028], new TestClock(At(Today, 14, 7)));
        tracker.ReloadToday();
        return (tracker, new DevelopViewModel(tracker, new Random(1)));
    }

    static DateTimeOffset At(DateOnly day, int hour, int minute = 0) =>
        new(day.ToDateTime(new TimeOnly(hour, minute)), TimeZoneInfo.Local.GetUtcOffset(day.ToDateTime(new TimeOnly(hour, minute))));

    static Walk Real(DateTimeOffset start, int minutes, ulong? pad) =>
        new(0, start, start.AddMinutes(minutes), minutes * 60, minutes * 80, minutes * 100, minutes * 4,
            start.AddMinutes(minutes), default, WalkEndReason.Stopped, pad);

    [Fact]
    public void A_test_walk_is_an_ended_walk_with_the_marker()
    {
        var start = new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.FromHours(1));

        var walk = TestWalks.Create(start, 3000, 30, 2400, 120);

        walk.Id.Should().Be(0);
        walk.StartedAt.Should().Be(start);
        walk.EndedAt.Should().Be(start.AddMinutes(30));
        walk.LastActiveAt.Should().Be(start.AddMinutes(30));
        walk.ElapsedSec.Should().Be(1800);
        walk.Steps.Should().Be(3000);
        walk.DistanceM.Should().Be(2400);
        walk.Kcal.Should().Be(120);
        walk.EndReason.Should().Be(WalkEndReason.Stopped);
        walk.PadAddress.Should().Be(TestWalks.Marker);
        TestWalks.Marker.Should().BeGreaterThan(0xFFFF_FFFF_FFFFUL, "a Bluetooth address has 48 bits");
    }

    [Fact]
    public void Remove_deletes_only_test_walks() => UiThread.Run(() =>
    {
        var repo = UiThread.NewTracker([UiThread.Urtm028]).Repository;
        var day = new DateOnly(2026, 12, 14);
        repo.Insert(Real(At(day, 8), 30, Pad));
        repo.Insert(Real(At(day, 9), 30, null));
        repo.Insert(TestWalks.Create(At(day, 10), 3000, 30, 2400, 120));
        repo.Insert(TestWalks.Create(At(day.AddDays(-3), 10), 1000, 10, 800, 40));

        TestWalks.All(repo).Should().HaveCount(2);
        TestWalks.Remove(repo).Should().Be(2);

        repo.GetWalks(DateTimeOffset.MinValue, DateTimeOffset.MaxValue).Select(w => w.PadAddress)
            .Should().BeEquivalentTo(new ulong?[] { Pad, null });
        TestWalks.All(repo).Should().BeEmpty();
    });

    [Fact]
    public void A_pad_never_continues_from_a_test_walk() => UiThread.Run(() =>
    {
        var repo = UiThread.NewTracker([UiThread.Urtm028]).Repository;
        var day = new DateOnly(2026, 12, 14);
        repo.Insert(Real(At(day, 8), 30, Pad));
        repo.Insert(TestWalks.Create(At(day, 9, 30), 3000, 30, 2400, 120));

        repo.GetLastEndedWalk(Pad)!.PadAddress.Should().Be(Pad);
    });

    [Fact]
    public void Past_days_get_one_to_three_walks_around_the_goal()
    {
        var today = new DateOnly(2026, 12, 15);

        var walks = TestWalks.ForPastDays(today, 14, 6000, new Random(1), TimeZoneInfo.Local);

        var days = walks.GroupBy(w => DateOnly.FromDateTime(w.StartedAt.ToLocalTime().DateTime)).ToList();
        days.Select(d => d.Key).Should().BeEquivalentTo(Enumerable.Range(1, 14).Select(i => today.AddDays(-i)));
        foreach (var day in days)
        {
            day.Should().HaveCountGreaterThanOrEqualTo(1).And.HaveCountLessThanOrEqualTo(3);
            day.Sum(w => w.Steps).Should().BeInRange(2400, 8400);
            var ordered = day.OrderBy(w => w.StartedAt).ToList();
            for (var i = 1; i < ordered.Count; i++)
                ordered[i].StartedAt.Should().BeOnOrAfter(ordered[i - 1].EndedAt!.Value);
        }
        foreach (var walk in walks)
        {
            var start = TimeOnly.FromDateTime(walk.StartedAt.ToLocalTime().DateTime);
            start.Should().BeOnOrAfter(new TimeOnly(9, 0)).And.BeBefore(new TimeOnly(17, 0));
            walk.PadAddress.Should().Be(TestWalks.Marker);
            walk.EndedAt.Should().NotBeNull();
            (walk.ElapsedSec / 60.0).Should().BeApproximately(walk.Steps / 100.0, 1);
            walk.DistanceM.Should().BeApproximately(walk.Steps * 0.8, 1);
            walk.Kcal.Should().BeApproximately(walk.Steps * 0.04, 1);
        }
    }

    [Fact]
    public void The_form_starts_with_a_walk_that_just_ended() => UiThread.Run(() =>
    {
        var (_, page) = Page();

        page.Day.Should().Be("2026-12-15");
        page.StartTime.Should().Be("13:37");
        page.Steps.Should().Be("3000");
        page.Minutes.Should().Be("30");
        page.DistanceKm.Should().Be("2.4");
        page.Kcal.Should().Be("120");
        page.PastDays.Should().Be("14");
        page.CountText.Should().Be("No test walks.");
        page.DataFolder.Should().Be(SettingsStore.DataFolder);
    });

    [Fact]
    public void Adding_a_walk_today_updates_today() => UiThread.Run(() =>
    {
        var (tracker, page) = Page();
        var before = tracker.Today.Steps;

        page.AddWalkCommand.Execute(null);

        page.MessageIsError.Should().BeFalse();
        page.Message.Should().NotBeEmpty();
        tracker.Today.Steps.Should().Be(before + 3000);
        tracker.TodayWalks.Should().ContainSingle(w => w.PadAddress == TestWalks.Marker);
        page.CountText.Should().Be("1 test walk.");
    });

    [Fact]
    public void Adding_a_walk_on_a_past_day_leaves_today_alone() => UiThread.Run(() =>
    {
        var (tracker, page) = Page();
        var before = tracker.Today.Steps;
        page.Day = "2026-12-10";

        page.AddWalkCommand.Execute(null);

        page.MessageIsError.Should().BeFalse();
        tracker.Today.Steps.Should().Be(before);
        var day = new DateOnly(2026, 12, 10);
        tracker.Repository.GetWalks(At(day, 0), At(day.AddDays(1), 0)).Should()
            .ContainSingle(w => w.PadAddress == TestWalks.Marker && w.Steps == 3000);
    });

    [Theory]
    [InlineData(nameof(DevelopViewModel.Steps), "abc")]
    [InlineData(nameof(DevelopViewModel.Steps), "-5")]
    [InlineData(nameof(DevelopViewModel.Steps), "100001")]
    [InlineData(nameof(DevelopViewModel.Minutes), "0")]
    [InlineData(nameof(DevelopViewModel.Minutes), "601")]
    [InlineData(nameof(DevelopViewModel.DistanceKm), "")]
    [InlineData(nameof(DevelopViewModel.DistanceKm), "-0.1")]
    [InlineData(nameof(DevelopViewModel.Kcal), "x")]
    [InlineData(nameof(DevelopViewModel.Kcal), "NaN")]
    [InlineData(nameof(DevelopViewModel.Day), "2026-13-01")]
    [InlineData(nameof(DevelopViewModel.StartTime), "25:00")]
    public void Bad_input_writes_nothing(string field, string value) => UiThread.Run(() =>
    {
        var (tracker, page) = Page();
        typeof(DevelopViewModel).GetProperty(field)!.SetValue(page, value);

        page.AddWalkCommand.Execute(null);

        page.MessageIsError.Should().BeTrue();
        page.Message.Should().NotBeEmpty();
        TestWalks.All(tracker.Repository).Should().BeEmpty();
    });

    [Theory]
    [InlineData(nameof(DevelopViewModel.Steps), "0")]
    [InlineData(nameof(DevelopViewModel.Steps), "100000")]
    [InlineData(nameof(DevelopViewModel.Minutes), "1")]
    [InlineData(nameof(DevelopViewModel.Minutes), "600")]
    [InlineData(nameof(DevelopViewModel.DistanceKm), "0")]
    [InlineData(nameof(DevelopViewModel.Kcal), "0")]
    public void The_limits_themselves_are_fine(string field, string value) => UiThread.Run(() =>
    {
        var (tracker, page) = Page();
        page.Day = "2026-12-14";
        typeof(DevelopViewModel).GetProperty(field)!.SetValue(page, value);

        page.AddWalkCommand.Execute(null);

        page.MessageIsError.Should().BeFalse(page.Message);
        TestWalks.All(tracker.Repository).Should().ContainSingle();
    });

    [Theory]
    [InlineData("de-DE", "2.4")]
    [InlineData("de-DE", "2,4")]
    [InlineData("en-GB", "2,4")]
    [InlineData("en-GB", "2.4")]
    [InlineData("fr-CH", "2.4")]
    public void A_decimal_point_or_comma_both_mean_the_same(string culture, string km) => UiThread.Run(() =>
    {
        var (tracker, page) = Page();
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            page.DistanceKm = km;
            page.Kcal = km;

            page.AddWalkCommand.Execute(null);
        }
        finally
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
        }

        page.MessageIsError.Should().BeFalse(page.Message);
        var walk = TestWalks.All(tracker.Repository).Should().ContainSingle().Subject;
        walk.DistanceM.Should().BeApproximately(2400, 0.001);
        walk.Kcal.Should().BeApproximately(2.4, 0.001);
    });

    [Fact]
    public void A_walk_cannot_end_in_the_future() => UiThread.Run(() =>
    {
        var (tracker, page) = Page();
        page.StartTime = "13:50";

        page.AddWalkCommand.Execute(null);

        page.MessageIsError.Should().BeTrue();
        TestWalks.All(tracker.Repository).Should().BeEmpty();
    });

    [Fact]
    public void Fill_past_days_adds_walks_and_counts_them() => UiThread.Run(() =>
    {
        var (tracker, page) = Page();

        page.FillPastDaysCommand.Execute(null);

        page.MessageIsError.Should().BeFalse();
        var walks = TestWalks.All(tracker.Repository);
        walks.Select(w => DateOnly.FromDateTime(w.StartedAt.ToLocalTime().DateTime)).Distinct()
            .Should().BeEquivalentTo(Enumerable.Range(1, 14).Select(i => Today.AddDays(-i)));
        page.CountText.Should().Be($"{walks.Count} test walks.");
    });

    [Theory]
    [InlineData("1")]
    [InlineData("366")]
    public void Fill_takes_one_day_up_to_a_year(string days) => UiThread.Run(() =>
    {
        var (tracker, page) = Page();
        page.PastDays = days;

        page.FillPastDaysCommand.Execute(null);

        page.MessageIsError.Should().BeFalse(page.Message);
        TestWalks.All(tracker.Repository).Select(w => DateOnly.FromDateTime(w.StartedAt.ToLocalTime().DateTime))
            .Distinct().Should().HaveCount(int.Parse(days));
    });

    [Theory]
    [InlineData("0")]
    [InlineData("367")]
    [InlineData("x")]
    public void Fill_refuses_odd_day_counts(string days) => UiThread.Run(() =>
    {
        var (tracker, page) = Page();
        page.PastDays = days;

        page.FillPastDaysCommand.Execute(null);

        page.MessageIsError.Should().BeTrue();
        TestWalks.All(tracker.Repository).Should().BeEmpty();
    });

    [Fact]
    public void Remove_takes_out_test_walks_and_updates_today() => UiThread.Run(() =>
    {
        var (tracker, page) = Page();
        tracker.Repository.Insert(Real(At(Today, 8), 30, Pad));
        tracker.ReloadToday();
        var before = tracker.Today.Steps;
        page.AddWalkCommand.Execute(null);

        page.RemoveTestWalksCommand.Execute(null);

        page.MessageIsError.Should().BeFalse();
        tracker.Today.Steps.Should().Be(before);
        tracker.TodayWalks.Should().ContainSingle(w => w.PadAddress == Pad);
        page.CountText.Should().Be("No test walks.");
    });

    static MainWindow Show(TrackerService tracker)
    {
        var window = new MainWindow(tracker, Updater.NotInstalled)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = -10000,
            ShowActivated = false,
        };
        window.Show();
        window.UpdateLayout();
        return window;
    }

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

    [Fact]
    public void The_menu_has_develop_just_above_settings() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = Show(UiThread.NewTracker([]));

        window.DevelopNav.Tag.Should().Be("Develop");
        window.DevelopNav.Content.Should().Be("Develop");
        var row = Grid.GetRow(window.DevelopNav);
        row.Should().Be(Grid.GetRow(window.SettingsNav) - 1);
        window.NavItems.RowDefinitions[row - 1].Height.IsStar.Should().BeTrue("the gap stays above Develop");
        NavPane.GetGlyph(window.DevelopNav).Should().Be("");
        window.Hide();
    });

    [Fact]
    public void Tab_reaches_develop_before_settings() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = Show(UiThread.NewTracker([]));

        window.HistoryNav.Focus().Should().BeTrue();
        window.HistoryNav.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        Keyboard.FocusedElement.Should().BeSameAs(window.DevelopNav);
        window.DevelopNav.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        Keyboard.FocusedElement.Should().BeSameAs(window.SettingsNav);
        window.Hide();
    });

    [Fact]
    public void Closing_whats_new_on_the_page_puts_the_focus_on_its_menu_item() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = Show(UiThread.NewTracker([]));
        window.ShowSection("Develop");
        FocusManager.SetFocusedElement(window, null);

        window.ShowWhatsNew(WhatsNewNotes.ForCurrent(AppInfo.Version, ""));
        window.CloseWhatsNew();

        FocusManager.GetFocusedElement(window).Should().BeSameAs(window.DevelopNav);
        window.Hide();
    });

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void The_page_shows_where_the_walks_go(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var window = Show(UiThread.NewTracker([]));

        window.ShowSection("Develop");
        window.UpdateLayout();

        window.CurrentSection.Should().Be("Develop");
        window.DevelopNav.IsChecked.Should().BeTrue();
        var view = window.SectionHost.Content.Should().BeOfType<DevelopView>().Subject;
        Descendants<TextBlock>(view).Should().Contain(t => t.Text == SettingsStore.DataFolder);
        window.Hide();
    });

    [Fact]
    public void A_walk_added_on_the_page_shows_on_today_and_in_history() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        // Not the real date, so History must take its today from the tracker's clock as Today does.
        var tracker = UiThread.NewTracker([], new TestClock(At(new DateOnly(2026, 6, 10), 12)));
        tracker.ReloadToday();
        var window = Show(tracker);
        window.ShowSection("Develop");
        var page = (DevelopViewModel)((DevelopView)window.SectionHost.Content).DataContext;
        page.StartTime = "09:00";

        page.AddWalkCommand.Execute(null);

        page.MessageIsError.Should().BeFalse(page.Message);
        var todayPage = new TodayViewModel(tracker);
        todayPage.Attach();
        todayPage.ShowTiles.Should().BeTrue();
        todayPage.Steps.Should().Be("3,000");
        todayPage.Detach();
        var history = new HistoryViewModel(tracker);
        history.Attach();
        history.Bars.Single(b => b.IsToday).Tip.Should().Contain("3,000 steps");
        history.Detach();
        window.Hide();
    });

    [Fact]
    public void Coming_back_to_the_page_brings_it_up_to_date() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var clock = new TestClock(At(Today, 14, 7));
        var tracker = UiThread.NewTracker([], clock);
        tracker.ReloadToday();
        var window = Show(tracker);
        window.ShowSection("Develop");
        UiThread.Idle();
        var page = (DevelopViewModel)((DevelopView)window.SectionHost.Content).DataContext;
        page.AddWalkCommand.Execute(null);
        page.CountText.Should().Be("1 test walk.");

        // Deleted on Today, and the next morning has come.
        window.ShowSection("Today");
        TestWalks.Remove(tracker.Repository);
        clock.Now = At(Today.AddDays(1), 8, 40);
        window.ShowSection("Develop");
        UiThread.WaitUntil(() => page.CountText == "No test walks.");

        page.CountText.Should().Be("No test walks.");
        page.Day.Should().Be("2026-12-16");
        page.StartTime.Should().Be("08:10");
        window.Hide();
    });
}
#endif
