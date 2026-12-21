using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using UnderMyDesk.App.Theme;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Text;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>
/// Creates every XAML root in both themes and lays it out. Catches XAML that compiles but throws at load time,
/// such as invalid enum values or missing resources.
/// </summary>
public class XamlSmokeTests
{
    public static TheoryData<string> Themes => new() { "Light", "Dark" };

    sealed class TestClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now { get; set; } = now;
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void TodayView_flags_the_goal_on_the_strip(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        DateTimeOffset At(int hour, int minute) => new(DateTime.Today.AddHours(hour).AddMinutes(minute));
        var tracker = UiThread.NewTracker([UiThread.Urtm028], new TestClock(At(10, 0)));
        tracker.SetDailyGoal(10000);
        // 3000 steps in 30 minutes: the 7000 left take 70 minutes at that pace.
        var first = tracker.Repository.Insert(new Walk(0, At(9, 0), At(9, 30), 1800, 2400, 3000, 100));
        tracker.ReloadToday();
        var view = new TodayView(tracker);
        var model = (TodayViewModel)view.DataContext;
        model.Attach();
        UiThread.Layout(view);

        view.Strip.GoalBrush.Should().BeSameAs(Application.Current.FindResource("Goal"));
        model.Timeline!.Goal.Should().Be(new TimelineGoal(11 + 10 / 60.0, false));
        model.TimelineName.Should().EndWith($". Goal at about {Fmt.Time(At(11, 10).DateTime)}");

        tracker.Repository.Insert(new Walk(0, At(9, 40), At(9, 55), 900, 6400, 8000, 260));
        tracker.ReloadToday();
        UiThread.Layout(view);
        var reached = tracker.GoalReachedAt()!.Value;
        model.Timeline!.Goal!.Reached.Should().BeTrue();
        model.Timeline.Goal.At.Should().BeApproximately((reached.LocalDateTime - DateTime.Today).TotalHours, 1e-6);
        model.TimelineName.Should().EndWith($". Goal reached at {Fmt.Time(reached.LocalDateTime)}");

        // Without the first walk the goal is still reached, but later: in a third walk.
        tracker.Repository.Insert(new Walk(0, At(9, 56), At(9, 58), 120, 4000, 5000, 160));
        tracker.ReloadToday();
        model.Walks.DeleteCommand.Execute(model.Walks.Rows.Single(r => r.Id == first));
        UiThread.Layout(view);
        var later = tracker.GoalReachedAt()!.Value;
        later.Should().BeAfter(reached);
        model.Timeline!.Goal!.At.Should().BeApproximately((later.LocalDateTime - DateTime.Today).TotalHours, 1e-6);

        // A higher goal that today's walks still reach is reached later.
        tracker.SetDailyGoal(12000);
        UiThread.Layout(view);
        var higher = tracker.GoalReachedAt()!.Value;
        higher.Should().BeAfter(later);
        model.Timeline!.Goal!.At.Should().BeApproximately((higher.LocalDateTime - DateTime.Today).TotalHours, 1e-6);
        model.TimelineName.Should().EndWith($". Goal reached at {Fmt.Time(higher.LocalDateTime)}");
        model.Detach();
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_shows_each_section(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.Tracker();

        var window = new MainWindow(tracker, Updater.NotInstalled);
        foreach (var section in new[] { "Today", "History", "Settings", "Today" })
        {
            window.ShowSection(section);
            UiThread.Layout(window);
            window.CurrentSection.Should().Be(section);
        }
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void TodayView_lays_out(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var view = new TodayView(UiThread.Tracker());
        var viewModel = (TodayViewModel)view.DataContext;
        viewModel.Attach();
        UiThread.Layout(view);
        viewModel.PadName.Should().Be("UREVO SpaceWalk E3S");
        viewModel.HasPadName.Should().BeTrue();
        viewModel.Detach();
    });

    [Theory]
    [InlineData("Light", 6000, 0, 0.6, "")]
    [InlineData("Dark", 6000, 0, 0.6, "")]
    [InlineData("Light", 10000, 1, 0, "")]
    [InlineData("Light", 15000, 1, 0.5, ", 5000 over the goal")]
    [InlineData("Dark", 35000, 3, 0.5, ", 25000 over the goal")]
    public void TodayView_counts_laps_past_the_goal(string theme, int steps, int laps, double progress, string over) =>
        UiThread.Run(() =>
        {
            UiThread.UseTheme(theme);
            var tracker = UiThread.NewTracker([UiThread.Urtm028]);
            tracker.SetDailyGoal(10000);
            var start = new DateTimeOffset(DateTime.Today.AddMinutes(4));
            tracker.Repository.Insert(new Walk(0, start, start.AddMinutes(90), 5400, 9000, steps, 400));
            tracker.ReloadToday();
            var view = new TodayView(tracker);
            var viewModel = (TodayViewModel)view.DataContext;
            viewModel.Attach();
            UiThread.Layout(view);

            viewModel.Laps.Should().Be(laps);
            viewModel.Progress.Should().BeApproximately(progress, 1e-9);
            view.Ring.Laps.Should().Be(laps);
            view.Ring.GoalAltBrush.Should().BeSameAs(Application.Current.FindResource("GoalAlt"));
            var tail = over.Length == 0 ? "" : $", {Fmt.Steps(steps - 10000)} over the goal";
            viewModel.RingName.Should().Be($"{Fmt.Steps(steps)} of {Fmt.Steps(10000)} steps{tail}");
            viewModel.Detach();
        });

    [Theory]
    [MemberData(nameof(Themes))]
    public void TodayView_idle_card_is_compact(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var view = new TodayView(UiThread.Tracker());
        var viewModel = (TodayViewModel)view.DataContext;
        viewModel.Attach();
        UiThread.Layout(view);

        viewModel.NotWalking.Should().BeTrue("the test tracker never starts a walk");
        viewModel.ShowTiles.Should().BeTrue("the tiles show the day so far");
        view.RingBox.ActualHeight.Should().Be(140);
        // The status line, the strip of the day with the time to the goal, and the tiles.
        view.LiveCard.ActualHeight.Should().BeLessThan(260);
        viewModel.Detach();
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void TodayView_delete_shows_undo_and_undo_restores_the_walk(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.Tracker();
        var start = new DateTimeOffset(DateTime.Today.AddMinutes(1));
        var id = tracker.Repository.Insert(new Walk(0, start, start.AddMinutes(2), 120, 150, 200, 8));
        tracker.Repository.AddSample(id, new Sample(start.AddSeconds(10), 3.0, 10, 8, 13, 0.4));
        tracker.Repository.AddSample(id, new Sample(start.AddSeconds(20), 3.1, 20, 17, 27, 0.8));
        tracker.ReloadToday();
        var steps = tracker.Today.Steps;

        var view = new TodayView(tracker);
        var viewModel = (TodayViewModel)view.DataContext;
        viewModel.Attach();
        var row = viewModel.Walks.Rows.Single(r => r.Id == id);

        viewModel.Walks.DeleteCommand.Execute(row);
        UiThread.Layout(view);
        viewModel.Walks.Rows.Should().NotContain(r => r.Id == id);
        tracker.Today.Steps.Should().Be(steps - 200);
        viewModel.Walks.CanUndo.Should().BeTrue();
        view.WalkTable.UndoBar.IsVisible.Should().BeFalse("the view is not in a window");
        view.WalkTable.UndoBar.Visibility.Should().Be(Visibility.Visible);
        view.WalkTable.UndoBar.ActualHeight.Should().BePositive();

        viewModel.Walks.UndoCommand.Execute(null);
        UiThread.Layout(view);
        viewModel.Walks.CanUndo.Should().BeFalse();
        view.WalkTable.UndoBar.Visibility.Should().Be(Visibility.Collapsed);
        viewModel.Walks.Rows.Should().Contain(r => r.Id == id);
        tracker.Today.Steps.Should().Be(steps);
        tracker.Repository.GetSamples(id, DateTimeOffset.MinValue).Should().HaveCount(2);

        viewModel.Walks.DeleteCommand.Execute(viewModel.Walks.Rows.Single(r => r.Id == id));
        viewModel.Detach();
        viewModel.Walks.CanUndo.Should().BeFalse("hiding the view ends the chance to undo");
        tracker.Repository.GetWalks(start.AddMinutes(-1), start.AddMinutes(1)).Should().BeEmpty();
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void TodayView_keeps_undo_when_restoring_fails(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.Tracker();
        var start = new DateTimeOffset(DateTime.Today.AddMinutes(4));
        var id = tracker.Repository.Insert(new Walk(0, start, start.AddMinutes(2), 120, 150, 200, 8));
        tracker.Repository.AddSample(id, new Sample(start.AddSeconds(10), 3.0, 10, 8, 13, 0.4));
        tracker.ReloadToday();
        var fail = true;
        var viewModel = new TodayViewModel(tracker, (walk, samples) =>
            fail ? throw new IOException("disk full") : tracker.Repository.Restore(walk, samples));
        var view = new TodayView(viewModel);
        viewModel.Attach();
        viewModel.Walks.DeleteCommand.Execute(viewModel.Walks.Rows.Single(r => r.Id == id));

        viewModel.Walks.UndoCommand.Execute(null);
        UiThread.Layout(view);
        viewModel.Walks.Rows.Should().NotContain(r => r.Id == id);
        viewModel.Walks.CanUndo.Should().BeTrue("the walk is still deleted, so Undo stays available");
        viewModel.Walks.HasUndoError.Should().BeTrue();
        view.WalkTable.UndoBar.Visibility.Should().Be(Visibility.Visible);
        view.WalkTable.UndoText.Text.Should().Be("Couldn't restore the walk. Try Undo again.");
        view.WalkTable.UndoErrorIcon.Visibility.Should().Be(Visibility.Visible);

        fail = false;
        viewModel.Walks.UndoCommand.Execute(null);
        UiThread.Layout(view);
        viewModel.Walks.Rows.Should().Contain(r => r.Id == id);
        viewModel.Walks.CanUndo.Should().BeFalse();
        viewModel.Walks.HasUndoError.Should().BeFalse();
        view.WalkTable.UndoBar.Visibility.Should().Be(Visibility.Collapsed);
        view.WalkTable.UndoErrorIcon.Visibility.Should().Be(Visibility.Collapsed);
        tracker.Repository.GetSamples(id, DateTimeOffset.MinValue).Should().HaveCount(1);

        viewModel.Detach();
        tracker.Repository.Delete(id);
        tracker.ReloadToday();
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void HistoryView_says_how_the_export_went(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var start = new DateTimeOffset(DateTime.Today.AddDays(-3).AddHours(9));
        tracker.Repository.Insert(new Walk(0, start, start.AddMinutes(30), 1800, 2400, 3200, 95));
        var view = new HistoryView(tracker);
        var viewModel = (HistoryViewModel)view.DataContext;
        UiThread.Layout(view);
        view.ExportBar.Visibility.Should().Be(Visibility.Collapsed);

        viewModel.ExportTo(Path.Combine(UiThread.DataFolder, "missing-folder", "walks.csv"));
        UiThread.Layout(view);
        viewModel.ExportFailed.Should().BeTrue();
        view.ExportBar.Visibility.Should().Be(Visibility.Visible);
        view.ExportBar.ActualWidth.Should().BePositive();
        view.ExportText.Text.Should().StartWith("The export failed.");
        view.ExportIcon.Foreground.Should().BeSameAs(Application.Current.FindResource("Error"));
        view.OpenExportFolderButton.Visibility.Should().Be(Visibility.Collapsed);
        viewModel.DismissExportCommand.Execute(null);
        view.ExportBar.Visibility.Should().Be(Visibility.Collapsed);

        var file = Path.Combine(UiThread.DataFolder, $"walks-{theme}.csv");
        viewModel.ExportTo(file);
        UiThread.Layout(view);
        File.Exists(file).Should().BeTrue();
        viewModel.ExportFailed.Should().BeFalse();
        view.ExportText.Text.Should().Be($"Exported 1 walk to walks-{theme}.csv.");
        view.ExportIcon.Foreground.Should().BeSameAs(Application.Current.FindResource("Accent"));
        view.OpenExportFolderButton.Visibility.Should().Be(Visibility.Visible);

        tracker.Repository.Insert(new Walk(0, start.AddHours(3), start.AddHours(4), 3600, 4000, 5000, 150));
        viewModel.ExportTo(file);
        viewModel.ExportMessage.Should().Be($"Exported 2 walks to walks-{theme}.csv.");
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void HistoryView_shows_a_load_error_instead_of_an_empty_chart(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var fail = true;
        var viewModel = new HistoryViewModel(tracker, (from, to) =>
            fail ? throw new IOException("database is locked") : tracker.Repository.GetWalks(from, to));
        var view = new HistoryView(viewModel);
        viewModel.Attach();
        UiThread.Layout(view);

        viewModel.HasLoadError.Should().BeTrue();
        view.LoadErrorBar.Visibility.Should().Be(Visibility.Visible);
        view.LoadErrorText.Text.Should().Be("Couldn't read your walks.");
        view.ChartCard.Visibility.Should().Be(Visibility.Collapsed);
        view.PeriodTiles.Visibility.Should().Be(Visibility.Collapsed);

        fail = false;
        viewModel.TryAgainCommand.Execute(null);
        UiThread.Layout(view);
        viewModel.HasLoadError.Should().BeFalse();
        view.LoadErrorBar.Visibility.Should().Be(Visibility.Collapsed);
        view.ChartCard.Visibility.Should().Be(Visibility.Visible);
        viewModel.Bars.Should().HaveCount(7);
        viewModel.Detach();
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void HistoryView_lays_out_week_and_month(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var view = new HistoryView(UiThread.Tracker());
        var viewModel = (HistoryViewModel)view.DataContext;
        viewModel.Attach();
        UiThread.Layout(view);
        viewModel.IsMonth = true;
        UiThread.Layout(view);
        viewModel.Detach();
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void HistoryView_steps_back_and_forward(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var today = DateOnly.FromDateTime(DateTime.Now);

        var view = new HistoryView(UiThread.Tracker());
        var viewModel = (HistoryViewModel)view.DataContext;
        viewModel.Attach();
        viewModel.NextCommand.CanExecute(null).Should().BeFalse("the current week has no next");

        viewModel.PreviousCommand.Execute(null);
        UiThread.Layout(view);
        viewModel.Period.Last.Should().BeBefore(today);
        viewModel.Heading.Should().StartWith("Last week, ");
        viewModel.Tiles[0].Label.Should().Be("Steps that week");
        viewModel.Bars.Should().HaveCount(7).And.OnlyContain(b => !b.IsToday);
        viewModel.NextCommand.CanExecute(null).Should().BeTrue();

        viewModel.IsMonth = true;
        viewModel.Period.Contains(today).Should().BeTrue("switching jumps to the current period");
        viewModel.Heading.Should().Be(today.ToString("MMMM yyyy", CultureInfo.InvariantCulture));
        viewModel.Bars.Should().HaveCount(DateTime.DaysInMonth(today.Year, today.Month));
        viewModel.PreviousCommand.Execute(null);
        UiThread.Layout(view);
        viewModel.Period.First.Should().Be(new DateOnly(today.Year, today.Month, 1).AddMonths(-1));
        viewModel.Tiles[0].Label.Should().Be("Steps that month");
        viewModel.NextCommand.Execute(null);
        viewModel.Period.Contains(today).Should().BeTrue();
        viewModel.NextCommand.CanExecute(null).Should().BeFalse();
        viewModel.Detach();
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void SettingsView_lays_out(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var view = new SettingsView(UiThread.Tracker(), Updater.NotInstalled, () => null);
        UiThread.Layout(view);
        // Loaded only fires in a shown window; the view fills its rows on it.
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        UiThread.Layout(view);
        var row = view.ViewModel.Rows.Should().ContainSingle().Subject;
        row.Name.Should().Be("UREVO SpaceWalk E3S");
        row.Details.Should().Be("URTM028 · 54:50:00:27:44:06 · firmware V90.04.11");
        row.IsConnected.Should().BeFalse();
        row.IsUnsupported.Should().BeFalse();
        view.PadsCard.ActualHeight.Should().BePositive();
        view.PadsHint.Text.Should().Be("Under My Desk connects to whichever of these pads is awake.");
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void SettingsView_open_window_at_start_toggle_saves(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var view = new SettingsView(tracker, Updater.NotInstalled, () => null);
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        UiThread.Layout(view);

        view.OpenOnStartBox.IsChecked.Should().BeFalse("the app starts in the tray by default");
        view.OpenOnStartBox.IsChecked = true;
        view.OpenOnStartBox.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, view.OpenOnStartBox));
        tracker.Settings.OpenWindowOnStart.Should().BeTrue();
        SettingsStore.Load().OpenWindowOnStart.Should().BeTrue("the choice is saved");

        view.OpenOnStartBox.IsChecked = false;
        view.OpenOnStartBox.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, view.OpenOnStartBox));
        SettingsStore.Load().OpenWindowOnStart.Should().BeFalse();
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void SettingsView_pad_menu_renames_and_removes(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker([UiThread.Urtm028 with { ConsoleUnit = DistanceUnit.Kilometre }]);
        var view = new SettingsView(tracker, Updater.NotInstalled, () => null);
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        UiThread.Layout(view);

        var rowBorder = Descendants(view.PadRows).OfType<Border>().First(b => b.Name == "Row");
        var rowHeight = rowBorder.ActualHeight;
        var more = Descendants(view.PadRows).OfType<Button>().Single();
        more.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, more));
        more.ContextMenu.IsOpen.Should().BeTrue();
        UiThread.Idle();
        var items = more.ContextMenu.Items.OfType<MenuItem>().ToList();
        items.Select(i => (string)i.Header).Should().Equal("Rename", "Console shows km", "Console shows miles", "Remove");
        items.Should().OnlyContain(i => i.Visibility == Visibility.Visible);
        (items[1].IsChecked, items[2].IsChecked).Should().Be((true, false));
        items[2].IsChecked = true;
        tracker.Pads.Pads.Single().ConsoleUnit.Should().Be(DistanceUnit.Mile);
        (items[1].IsChecked, items[2].IsChecked).Should().Be((false, true));
        items[2].IsChecked = false;
        items[2].IsChecked.Should().BeTrue("unchecking the checked unit puts the check back");
        tracker.Pads.Pads.Single().ConsoleUnit.Should().Be(DistanceUnit.Mile);
        items[1].IsChecked = true;
        items[0].Command.Execute(null);
        more.ContextMenu.IsOpen = false;
        UiThread.Layout(view);

        var row = view.ViewModel.Rows.Single();
        row.IsRenaming.Should().BeTrue();
        var box = Descendants(view.PadRows).OfType<TextBox>().Single();
        box.IsVisible.Should().BeFalse("the view is not in a window");
        box.Visibility.Should().Be(Visibility.Visible);
        rowBorder.ActualHeight.Should().Be(rowHeight, "the rename box takes the name's place without growing the row");
        box.Text = "Home office";
        box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, new FakeSource(), 0, Key.Enter)
            { RoutedEvent = Keyboard.KeyDownEvent });
        row.IsRenaming.Should().BeFalse();
        tracker.Pads.Pads.Single().CustomName.Should().Be("Home office");

        items[3].Command.Execute(null);
        tracker.Pads.Pads.Should().BeEmpty();
        UiThread.Layout(view);
        view.PadsHint.Text.Should().Be("Add your walking pad to track your walks.");
        view.PadUndoBar.Visibility.Should().Be(Visibility.Visible);
        view.PadUndoBar.ActualHeight.Should().BePositive();
        view.AddPadError.Visibility.Should().Be(Visibility.Collapsed);

        view.ViewModel.UndoRemoveCommand.Execute(null);
        UiThread.Layout(view);
        view.PadUndoBar.Visibility.Should().Be(Visibility.Collapsed);
        tracker.Pads.Pads.Single().CustomName.Should().Be("Home office");
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
    });

    static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var grandchild in Descendants(child))
                yield return grandchild;
        }
    }

    // KeyEventArgs needs a presentation source; the view is not in a window.
    sealed class FakeSource : PresentationSource
    {
        public override Visual? RootVisual { get; set; }
        public override bool IsDisposed => false;
        protected override CompositionTarget? GetCompositionTargetCore() => null;
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void SettingsView_about_section_shows_the_dev_run_state(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var view = new SettingsView(UiThread.Tracker(), Updater.NotInstalled, () => null);
        UiThread.Layout(view);
        view.AboutCard.ActualHeight.Should().BePositive();
        view.VersionText.Text.Should().Be($"Under My Desk {AppInfo.Version}");
        view.UpdateStatusText.Text.Should().Be("Updates work in the installed app.");
        view.UpdateButton.Content.Should().Be("Check for updates");
        view.UpdateButton.IsEnabled.Should().BeFalse("a dev run cannot update itself");
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void OverlayWindow_lays_out_closed_and_open_full_and_compact(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);

        var overlay = new OverlayWindow(tracker);
        var viewModel = (OverlayViewModel)overlay.DataContext;
        UiThread.Layout((UIElement)overlay.Content, 400, 400);
        overlay.Card.RenderSize.Should().Be(new Size(236, 56));
        viewModel.IsExpanded = true;
        UiThread.Layout((UIElement)overlay.Content, 400, 400);
        overlay.Card.RenderSize.Should().Be(new Size(236, 56 + 125), "the details grow the pill itself");
        overlay.Details.Visibility.Should().Be(Visibility.Visible);

        viewModel.IsExpanded = false;
        viewModel.ToggleCompactCommand.Execute(null);
        UiThread.Layout((UIElement)overlay.Content, 400, 400);
        overlay.Card.ActualHeight.Should().Be(48);
        overlay.Card.ActualWidth.Should().BeLessThan(150, "compact shows the ring and the step count only");
        overlay.Side.Visibility.Should().Be(Visibility.Collapsed);
        viewModel.IsExpanded = true;
        UiThread.Layout((UIElement)overlay.Content, 400, 400);
        overlay.Card.RenderSize.Should().Be(new Size(236, 48 + 125), "hovered, compact grows to the full width");
        overlay.Side.Visibility.Should().Be(Visibility.Visible);
        overlay.IsVisible.Should().BeFalse();
        overlay.Close();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void Overlay_today_and_history_follow_the_units(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var start = new DateTimeOffset(DateTime.Today.AddHours(Math.Min(DateTime.Now.Hour, 8)));
        tracker.Repository.Insert(new Walk(0, start, start.AddMinutes(30), 1800, 3218.688, 3200, 280));
        tracker.ReloadToday();
        var overlay = new OverlayWindow(tracker);
        var overlayModel = (OverlayViewModel)overlay.DataContext;
        var today = new TodayView(tracker);
        var todayModel = (TodayViewModel)today.DataContext;
        todayModel.Attach();
        var history = new HistoryView(tracker);
        var historyModel = (HistoryViewModel)history.DataContext;
        historyModel.Attach();
        UiThread.Layout(today);
        UiThread.Layout(history);

        (overlayModel.SpeedUnit, overlayModel.DistanceUnit, overlayModel.EnergyUnit).Should().Be(("km/h", "km", "kcal"));
        (todayModel.Distance, todayModel.Energy).Should().Be(("3.22", "280"));
        (todayModel.DistanceUnit, todayModel.EnergyUnit).Should().Be(("km", "kcal"));
        historyModel.Tiles[1].Should().Be(new TotalTile("Distance", "3.2", "km"));

        tracker.SetUnits(new UnitPrefs(DistanceUnit.Mile, EnergyUnit.Beer));
        UiThread.Layout(today);
        UiThread.Layout(history);

        (overlayModel.Speed, overlayModel.SpeedUnit).Should().Be(("0.0", "mph"));
        (overlayModel.DistanceUnit, overlayModel.EnergyUnit).Should().Be(("mi", "beers"));
        todayModel.SpeedUnit.Should().Be("mph");
        (todayModel.DistanceUnit, todayModel.EnergyUnit).Should().Be(("mi", "beers"));
        (todayModel.Walks.DistanceLabel, todayModel.Walks.EnergyLabel).Should().Be(("Distance (mi)", "Energy (beers)"));
        (todayModel.Distance, todayModel.Energy).Should().Be(("2.00", "2.0"));
        todayModel.Walks.Rows.Should().ContainSingle().Which.Distance.Should().Be("2.00");
        todayModel.Walks.Rows[0].Energy.Should().Be("2.0");
        historyModel.Tiles[1].Should().Be(new TotalTile("Distance", "2.0", "mi"));
        var texts = Descendants(today).OfType<TextBlock>().Select(t => t.Text).ToList();
        texts.Should().Contain(["Distance (mi)", "Energy (beers)", "2.00 mi", "2.0 beers"])
            .And.NotContain(t => t.Contains("km") || t.Contains('['));

        tracker.SetUnits(new UnitPrefs(Energy: EnergyUnit.Kilojoule));
        (overlayModel.EnergyUnit, todayModel.Energy).Should().Be(("kJ", "1,172"));

        todayModel.Detach();
        historyModel.Detach();
        overlay.Close();
    });

    [Fact]
    public void Walk_saved_toast_uses_the_distance_unit()
    {
        var walk = new Walk(0, DateTimeOffset.Now, DateTimeOffset.Now, 1860, 3218.688, 3200, 95);
        Toasts.WalkSavedText(walk, new UnitPrefs()).Should().Be("31 min, 3.22 km, 3,200 steps");
        Toasts.WalkSavedText(walk, new UnitPrefs(DistanceUnit.Mile)).Should().Be("31 min, 2.00 mi, 3,200 steps");
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void SettingsView_units_card_switches_units(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var view = new SettingsView(tracker, Updater.NotInstalled, () => null);
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        UiThread.Layout(view);

        view.UnitsCard.ActualHeight.Should().BePositive();
        view.KilometresButton.IsChecked.Should().BeTrue();
        view.KcalButton.IsChecked.Should().BeTrue();

        view.MilesButton.IsChecked = true;
        view.BeersButton.IsChecked = true;

        tracker.Units.Should().Be(new UnitPrefs(DistanceUnit.Mile, EnergyUnit.Beer));
        view.KilometresButton.IsChecked.Should().BeFalse();
        view.KcalButton.IsChecked.Should().BeFalse();

        tracker.SetUnits(new UnitPrefs());
        view.KilometresButton.IsChecked.Should().BeTrue("the buttons follow a change made elsewhere");
        view.BeersButton.IsChecked.Should().BeFalse();
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
        File.Delete(SettingsStore.SettingsPath);
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void PadPickerWindow_lays_out(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);

        // Not shown, so Loaded never fires and no Bluetooth scan starts.
        var picker = new PadPickerWindow();
        var pads = picker.Scan.Pads;
        pads.Add(new FoundPad(new PadAdvertisement(0x545000274406, "URTM028", [], -60)));
        pads.Add(new FoundPad(new PadAdvertisement(0x112233445566, "URTM059", [], -70)));
        pads.Add(new FoundPad(new PadAdvertisement(0xAABBCCDDEEFF, "", [BluetoothUuid.Ftms], -80)));
        // Lets the deferred bindings attach.
        UiThread.Idle();
        picker.UseButton.IsEnabled.Should().BeFalse("no pad is chosen yet");
        picker.PadListView.PadList.SelectedIndex = 0;
        UiThread.Layout(picker, 420, 380);

        pads.Select(p => (p.DisplayName, p.Details)).Should().Equal(
            ("UREVO SpaceWalk E3S", "URTM028 · 54:50:00:27:44:06"),
            ("URTM059", "URTM059 · 11:22:33:44:55:66"),
            ("Walking pad", "AA:BB:CC:DD:EE:FF"));

        // On Windows 11 22H2+ the window is transparent so the Mica backdrop shows through.
        if (WindowFrame.IsSupported)
            picker.Background.Should().BeSameAs(Brushes.Transparent);
        else
            picker.Background.Should().BeSameAs(Application.Current.FindResource("Bg"));
        picker.Foreground.Should().BeSameAs(Application.Current.FindResource("Text"));
        picker.PadListView.PadList.Background.Should().BeSameAs(Application.Current.FindResource("Surface"));
        picker.Scan.Selected.Should().Be(pads[0]);
        picker.UseButton.IsEnabled.Should().BeTrue();
        picker.UseButton.Content.Should().Be("Use this pad");
        picker.PadListView.HintText.Text.Should().Be(
            "Turn your pad on so it shows up here. If it doesn't, close its phone app: some pads accept only one connection at a time.");
        picker.PadListView.HintBox.Background.Should().BeSameAs(Application.Current.FindResource("Chip"));
        picker.PadListView.HintIcon.Children.Count.Should().Be(2, "the info badge is a filled disc with the i on top");
        picker.Close();

        var adding = new PadPickerWindow(adding: true);
        adding.UseButton.Content.Should().Be("Add this pad");
        adding.Close();
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void TrayIcon_dictionary_loads(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.Tracker();

        using var tray = new TrayIcon(tracker);
        tray.Contains("TrayIcon").Should().BeTrue();
        ((H.NotifyIcon.TaskbarIcon)tray["TrayIcon"]).Icon.Should().NotBeNull();
        TrayIcon.ToolTip(tracker).Should().EndWith("steps today\nLooking for UREVO SpaceWalk E3S");
    });

    [Fact]
    public void Tray_and_overlay_menus_follow_the_theme() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.Tracker();
        using var tray = new TrayIcon(tracker);
        var overlay = new OverlayWindow(tracker);
        var menus = new[] { ((H.NotifyIcon.TaskbarIcon)tray["TrayIcon"]).ContextMenu, overlay.Card.ContextMenu };

        // Switch while closed, the way ThemeWatcher swaps the merged dictionary, then reopen.
        foreach (var theme in new[] { "Dark", "Light", "Dark" })
        {
            UiThread.SwapTheme(theme);
            foreach (var menu in menus)
            {
                menu.Style.Should().BeSameAs(Application.Current.FindResource("ThemedMenu"));
                menu.Placement = PlacementMode.AbsolutePoint;
                menu.IsOpen = true;
                menu.UpdateLayout();
                ShouldUseTheme(menu);
                menu.IsOpen = false;
            }
        }

        var trayMenu = menus[0];
        trayMenu.IsOpen = true;
        trayMenu.UpdateLayout();
        var overlayItem = trayMenu.Items.OfType<MenuItem>().Single(i => (string)i.Header == "Overlay");
        // Ends with the overlay on, as other tests of the shared tracker expect.
        foreach (var show in new[] { false, true })
        {
            tracker.ShowOverlay = show;
            overlayItem.UpdateLayout();
            ((FrameworkElement)overlayItem.Template.FindName("Check", overlayItem)).Visibility
                .Should().Be(show ? Visibility.Visible : Visibility.Collapsed);
        }
        trayMenu.Items.OfType<Separator>().Single().ActualHeight.Should().Be(9);
        trayMenu.IsOpen = false;
        overlay.Close();
    });

    static void ShouldUseTheme(ContextMenu menu)
    {
        var frame = (Border)menu.Template.FindName("Frame", menu);
        BrushColor(frame.Background).Should().Be(BrushColor(Application.Current.FindResource("Surface")));
        BrushColor(frame.BorderBrush).Should().Be(BrushColor(Application.Current.FindResource("Border")));
        // "Restart to update" stays hidden until an update waits.
        foreach (var item in menu.Items.OfType<MenuItem>().Where(item => item.Visibility == Visibility.Visible))
        {
            BrushColor(item.Foreground).Should().Be(BrushColor(Application.Current.FindResource("Text")));
            item.ActualHeight.Should().Be(32);
        }
    }

    static Color BrushColor(object brush) => ((SolidColorBrush)brush).Color;

    [Theory]
    [MemberData(nameof(Themes))]
    public void MainWindow_frame_initializes_without_showing(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var window = new MainWindow(UiThread.Tracker(), Updater.NotInstalled);
        // Creating the handle raises SourceInitialized, which sets the backdrop and title bar theme.
        new WindowInteropHelper(window).EnsureHandle();
        window.TitleBar.Visibility.Should().Be(WindowFrame.IsSupported ? Visibility.Visible : Visibility.Collapsed);
        // StateChanged only fires for a shown window, so the handler is called directly.
        window.WindowState = WindowState.Maximized;
        WindowFrame.FitMaximized(window);
        window.BorderThickness.Top.Should().BeInRange(4, 16);
        window.WindowState = WindowState.Normal;
        WindowFrame.FitMaximized(window);
        window.BorderThickness.Should().Be(new Thickness(0));
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void Scroll_bars_are_thin_and_follow_the_theme(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new Border { Height = 2000 },
        };
        UiThread.Layout(scroll, 400, 300);

        var bar = (ScrollBar)scroll.Template.FindName("PART_VerticalScrollBar", scroll);
        bar.Visibility.Should().Be(Visibility.Visible);
        bar.ActualWidth.Should().Be(12);
        var thumb = bar.Track.Thumb;
        var thumbBar = (Border)thumb.Template.FindName("Bar", thumb);
        BrushColor(thumbBar.Background).Should().Be(BrushColor(Application.Current.FindResource("ScrollThumb")));
        thumbBar.ActualWidth.Should().Be(3);
    });

    [Fact]
    public void App_icon_has_the_small_and_large_frames() => UiThread.Run(() =>
    {
        foreach (var size in new[] { 16, 20, 24, 32, 48, 256 })
            AppIcon.Frame(size).PixelWidth.Should().Be(size);
    });
}
