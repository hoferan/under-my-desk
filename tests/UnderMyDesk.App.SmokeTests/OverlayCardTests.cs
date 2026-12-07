using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>
/// For tests that wait for the overlay's hover and leave delays. They run alone, after the other classes. Those
/// share the UI thread and could otherwise run inside one of these waits and make it longer.
/// </summary>
[CollectionDefinition(nameof(OverlayTiming), DisableParallelization = true)]
public class OverlayTiming;

/// <summary>The overlay's details, buttons, menu, states and compact mode. The overlay is shown, as hovering needs it.</summary>
[Collection(nameof(OverlayTiming))]
public class OverlayCardTests
{
    const ulong Home = 0x545000274406;
    static readonly TimeSpan PastHoverDelay = TimeSpan.FromMilliseconds(600);
    static readonly TimeSpan PastLeaveDelay = TimeSpan.FromMilliseconds(650);

    public static TheoryData<string> Themes => new() { "Light", "Dark" };

    sealed class TestClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now { get; set; } = now;
    }

    // Today at a fixed time, so minute boundaries never decide a test.
    static TestClock TenAm() => new(new DateTimeOffset(DateTime.Today.AddHours(10).AddSeconds(30)));

    static (OverlayWindow Overlay, OverlayViewModel Model) Show(TrackerService tracker)
    {
        var overlay = new OverlayWindow(tracker)
        {
            // Far from wherever the test machine's pointer is.
            PointerPosition = () => new Point(-100000, -100000),
        };
        var work = SystemParameters.WorkArea;
        (overlay.Left, overlay.Top) = (work.Left + 40, work.Top + 40);
        overlay.Show();
        // The tests raise the mouse events themselves. A real pointer crossing the pill must not add its own.
        overlay.Card.IsHitTestVisible = false;
        return (overlay, (OverlayViewModel)overlay.DataContext);
    }

    static void Raise(UIElement element, RoutedEvent routedEvent) =>
        element.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = routedEvent });

    // A TextBlock built from runs reports no Text of its own.
    static string Text(TextBlock block) => string.Concat(block.Inlines.OfType<Run>().Select(r => r.Text));

    static PadFrame Running(int elapsedSec, int steps) =>
        new(PadStatus.Running, 2.4, elapsedSec, steps * 0.2, steps * 0.015, steps);

    [Fact]
    public void Details_open_after_a_hover_delay_and_close_after_leaving() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var (overlay, model) = Show(UiThread.NewTracker([UiThread.Urtm028]));

        Raise(overlay.Card, Mouse.MouseEnterEvent);
        model.IsExpanded.Should().BeFalse("a pointer passing over the pill opens nothing");
        UiThread.WaitUntil(() => model.IsExpanded);
        model.IsExpanded.Should().BeTrue();

        Raise(overlay.Card, Mouse.MouseLeaveEvent);
        UiThread.Wait(TimeSpan.FromMilliseconds(200));
        model.IsExpanded.Should().BeTrue("the details close a moment after the pointer leaves");
        Raise(overlay.Card, Mouse.MouseEnterEvent);
        UiThread.Wait(PastLeaveDelay);
        model.IsExpanded.Should().BeTrue("the pointer came back");

        Raise(overlay.Card, Mouse.MouseLeaveEvent);
        UiThread.WaitUntil(() => !model.IsExpanded);
        model.IsExpanded.Should().BeFalse();
        overlay.Close();
    });

    [Fact]
    public void Details_grow_the_pill_in_place() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var (overlay, model) = Show(UiThread.NewTracker([UiThread.Urtm028]));
        UiThread.Idle();
        var pillTop = overlay.Card.PointToScreen(new Point()).Y;

        model.IsExpanded = true;
        UiThread.WaitUntil(() => overlay.Card.ActualHeight == 56 + 125);
        overlay.GrowsUp.Should().BeFalse("there is room below");
        overlay.Card.ActualHeight.Should().Be(56 + 125);
        overlay.Card.PointToScreen(new Point()).Y.Should().Be(pillTop, "the pill row stays where it was");
        overlay.Details.Visibility.Should().Be(Visibility.Visible);

        model.IsExpanded = false;
        // The height settles in the layout pass after the details collapse.
        UiThread.WaitUntil(() => overlay.Details.Visibility == Visibility.Collapsed && overlay.Card.ActualHeight == 56);
        overlay.Card.ActualHeight.Should().Be(56);
        overlay.Details.Visibility.Should().Be(Visibility.Collapsed, "closed details leave the automation tree");
        overlay.Close();
    });

    [Fact]
    public void The_menu_blocks_the_details_until_the_pointer_leaves() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var (overlay, model) = Show(UiThread.NewTracker([UiThread.Urtm028]));

        Raise(overlay.Card, Mouse.MouseEnterEvent);
        overlay.Card.ContextMenu!.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
        UiThread.Wait(PastHoverDelay);
        model.IsExpanded.Should().BeFalse();

        Raise(overlay.Card, Mouse.MouseLeaveEvent);
        Raise(overlay.Card, Mouse.MouseEnterEvent);
        UiThread.WaitUntil(() => model.IsExpanded);
        model.IsExpanded.Should().BeTrue();
        overlay.Close();
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void Footer_has_pin_hide_and_open_buttons(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var (overlay, _) = Show(UiThread.NewTracker([UiThread.Urtm028]));

        foreach (var (button, name) in new[]
                 {
                     (overlay.PinButton, "Keep details open"), (overlay.HideButton, "Hide overlay"),
                     (overlay.OpenButton, "Open Under My Desk"),
                 })
        {
            button.ToolTip.Should().Be(name);
            AutomationProperties.GetName(button).Should().Be(name);
            button.Focusable.Should().BeFalse("focus would activate the overlay");
            (button.Width, button.Height).Should().Be((28, 28));
        }
        overlay.Close();
    });

    [Fact]
    public void Menu_has_open_compact_pin_and_hide() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var (overlay, _) = Show(tracker);

        overlay.Menu.Items.OfType<MenuItem>().Select(i => (string)i.Header)
            .Should().Equal("Open Under My Desk", "Compact", "Keep details open", "Hide overlay");
        overlay.OpenItem.FontWeight.Should().Be(FontWeights.SemiBold);
        (overlay.CompactItem.IsChecked, overlay.PinItem.IsChecked).Should().Be((false, false));

        overlay.CompactItem.Command.Execute(null);
        overlay.PinItem.Command.Execute(null);
        (tracker.OverlayCompact, tracker.OverlayPinned).Should().Be((true, true));
        (overlay.CompactItem.IsChecked, overlay.PinItem.IsChecked).Should().Be((true, true));

        overlay.HideItem.Command.Execute(null);
        tracker.ShowOverlay.Should().BeFalse();
        overlay.Close();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void Pin_keeps_the_details_open_and_is_saved() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var (overlay, model) = Show(tracker);
        model.IsExpanded.Should().BeFalse();

        overlay.PinButton.Command.Execute(null);
        tracker.OverlayPinned.Should().BeTrue();
        SettingsStore.Load().OverlayPinned.Should().BeTrue("the pin goes through the settings writer");
        model.IsExpanded.Should().BeTrue();
        (overlay.PinButton.ToolTip, AutomationProperties.GetName(overlay.PinButton)).Should().Be(("Unpin", "Unpin"));

        Raise(overlay.Card, Mouse.MouseEnterEvent);
        Raise(overlay.Card, Mouse.MouseLeaveEvent);
        UiThread.Wait(PastLeaveDelay);
        model.IsExpanded.Should().BeTrue("pinned details ignore the pointer");

        overlay.Hide();
        model.IsExpanded.Should().BeFalse("the details go with the pill");
        overlay.Show();
        model.IsExpanded.Should().BeTrue();

        overlay.PinButton.Command.Execute(null);
        tracker.OverlayPinned.Should().BeFalse();
        SettingsStore.Load().OverlayPinned.Should().BeFalse();
        model.IsExpanded.Should().BeFalse();
        overlay.Close();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void Pinned_details_open_with_the_overlay_after_a_restart() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        tracker.Settings.OverlayPinned = true;

        var (overlay, model) = Show(tracker);
        model.IsExpanded.Should().BeTrue();
        overlay.Close();
    });

    [Fact]
    public void Compact_is_saved_and_restored() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var (overlay, model) = Show(tracker);

        model.ToggleCompactCommand.Execute(null);
        SettingsStore.Load().OverlayCompact.Should().BeTrue("compact goes through the settings writer");
        model.IsCompact.Should().BeTrue();
        overlay.Close();

        var restarted = UiThread.NewTracker([UiThread.Urtm028]);
        restarted.Settings.OverlayCompact = SettingsStore.Load().OverlayCompact;
        var (again, againModel) = Show(restarted);
        againModel.IsCompact.Should().BeTrue();
        UiThread.Idle();
        again.Card.ActualHeight.Should().Be(48);
        again.StepsLabel.Visibility.Should().Be(Visibility.Collapsed);
        again.Close();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void Hide_turns_the_overlay_off() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var (overlay, model) = Show(tracker);
        overlay.PinButton.Command.Execute(null);

        overlay.HideButton.Command.Execute(null);
        tracker.ShowOverlay.Should().BeFalse();
        SettingsStore.Load().ShowOverlay.Should().BeFalse("the button goes through the settings writer");
        overlay.IsVisible.Should().BeFalse();
        model.IsExpanded.Should().BeFalse();
        overlay.Close();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void The_ring_centre_and_the_side_follow_the_belt() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028], TenAm());
        var overlay = new OverlayWindow(tracker) { PointerPosition = () => new Point(-100000, -100000) };
        var model = (OverlayViewModel)overlay.DataContext;
        tracker.Pads.OnConnectionChanged(Home);

        tracker.Pads.OnFrame(Home, new PadFrame(PadStatus.Countdown, null, null, null, null, null));
        overlay.IsVisible.Should().BeTrue();
        (model.Center, model.BeltState).Should().Be((RingCenter.Dot, "Starting"));

        tracker.Pads.OnFrame(Home, Running(60, 100));
        (model.Center, model.ShowsSpeed, model.Speed, model.SpeedUnit).Should().Be((RingCenter.Dot, true, "2.4", "km/h"));
        overlay.LiveDot.Visibility.Should().Be(Visibility.Visible);

        tracker.Pads.OnFrame(Home, Running(61, 102) with { Status = PadStatus.Paused });
        (model.Center, model.BeltState, model.ShowsSpeed).Should().Be((RingCenter.Paused, "Paused", false));
        overlay.PauseBars.Visibility.Should().Be(Visibility.Visible);
        overlay.LiveDot.Visibility.Should().Be(Visibility.Collapsed);
        overlay.Close();
    });

    [Theory]
    [MemberData(nameof(Themes))]
    public void Open_details_show_units_beside_the_values_and_the_pad(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var clock = TenAm();
        var tracker = UiThread.NewTracker([UiThread.Urtm028 with { CustomName = "Home office" }], clock);
        var (overlay, model) = Show(tracker);
        tracker.Pads.OnConnectionChanged(Home);

        // Two and a half minutes at 100 steps a minute: enough for an estimate.
        for (var sec = 1; sec <= 150; sec++)
        {
            clock.Now += TimeSpan.FromSeconds(1);
            tracker.Pads.OnFrame(Home, Running(1784 + sec, 6232 + sec * 100 / 60) with { DistanceM = 1280, Kcal = 96 });
        }
        model.IsExpanded = true;
        UiThread.Idle();

        model.Steps.Should().Be("6,482");
        overlay.StepsLabel.Text.Should().Be("steps today");
        overlay.GoalLineText.Text.Should().Be("3,518 to go");
        // From the pace at the first estimate, 30 s ago: 3,567 steps at 100 a minute.
        overlay.GoalNoteText.Text.Should().Be("about 36 min");
        overlay.WalkTimeText.Text.Should().Be("32:14");
        Text(overlay.DistanceText).Should().Be("1.28 km");
        Text(overlay.EnergyText).Should().Be("96 kcal");
        overlay.PadNameText.Text.Should().Be("Home office");

        tracker.SetUnits(new UnitPrefs(DistanceUnit.Mile, EnergyUnit.Beer));
        Text(overlay.DistanceText).Should().Be("0.80 mi");
        Text(overlay.EnergyText).Should().Be("0.7 beers");
        overlay.Close();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void Crossing_the_goal_starts_the_goal_moment() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var clock = TenAm();
        var tracker = UiThread.NewTracker([UiThread.Urtm028], clock);
        tracker.SetDailyGoal(1000);
        var (overlay, model) = Show(tracker);
        tracker.Pads.OnConnectionChanged(Home);
        tracker.Pads.OnFrame(Home, Running(500, 990));
        model.IsGoalReached.Should().BeFalse();

        clock.Now += TimeSpan.FromSeconds(10);
        tracker.Pads.OnFrame(Home, Running(510, 1010));

        (model.IsGoalReached, model.IsGoalMoment, model.Center).Should().Be((true, true, RingCenter.Check));
        overlay.StepsLabel.Text.Should().Be("Goal reached");
        overlay.Check.Visibility.Should().Be(Visibility.Visible);
        if (SystemParameters.ClientAreaAnimation)
            overlay.Ring.HasAnimatedProperties.Should().BeTrue("the slats turn gold in one sweep");
        model.GoalLine.Should().Be("Goal reached at 10:00");
        model.GoalNote.Should().Be("10 steps over");
        UiThread.WaitUntil(() => overlay.Ring.GoalSweep == 1);
        overlay.Ring.GoalSweep.Should().Be(1);
        overlay.Close();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void Starting_past_the_goal_shows_the_gold_ring_without_the_moment() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var start = new DateTimeOffset(DateTime.Today.AddHours(Math.Min(DateTime.Now.Hour, 8)));
        var id = tracker.Repository.Insert(new Walk(0, start, start.AddMinutes(100), 6000, 7000, 10500, 300));
        tracker.Repository.AddSample(id, new Sample(start.AddMinutes(50), 3, 3000, 3500, 5000, 150));
        tracker.Repository.AddSample(id, new Sample(start.AddMinutes(90), 3, 5400, 6300, 9800, 270));
        tracker.Repository.AddSample(id, new Sample(start.AddMinutes(95), 3, 5700, 6650, 10200, 285));
        tracker.ReloadToday();

        var (overlay, model) = Show(tracker);
        (model.IsGoalReached, model.IsGoalMoment, model.Center).Should().Be((true, false, RingCenter.Paused));
        overlay.Ring.GoalSweep.Should().Be(1);
        model.StepsLabel.Should().Be("steps today");
        // 200 of the 400 steps between the samples at 90 and 95 minutes.
        model.GoalLine.Should().Be(
            $"Goal reached at {start.AddMinutes(92.5).ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture)}");
        model.GoalNote.Should().Be("500 steps over");
        overlay.Close();
    });
}
