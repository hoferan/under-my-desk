using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Placement;

namespace UnderMyDesk.App.SmokeTests;

public class OverlayPlacementTests
{
    [Theory]
    [InlineData(800, true)]
    [InlineData(851, true)] // details end exactly at the margin: 851 + 125 + 24 = 1000
    [InlineData(852, false)]
    [InlineData(990, false)]
    public void Details_grow_down_only_when_they_fit_above_the_taskbar(double pillBottom, bool below)
    {
        OverlayWindow.FitsBelow(pillBottom, workBottom: 1000, detailsHeight: 125, scale: 1).Should().Be(below);
    }

    [Fact]
    public void The_room_below_scales_with_the_display()
    {
        OverlayWindow.FitsBelow(720, workBottom: 1000, detailsHeight: 125, scale: 2).Should().BeFalse();
        OverlayWindow.FitsBelow(720, workBottom: 1000, detailsHeight: 125, scale: 1.5).Should().BeTrue();
    }

    // A 236 px pill on a 0..1920 work area with a 24 px margin may start between 24 and 1660.
    [Theory]
    [InlineData(500, 0)] // well inside: stays
    [InlineData(24, 0)] // exactly at the margin
    [InlineData(1660, 0)]
    [InlineData(10, 14)] // too close to the left edge
    [InlineData(-100, 124)] // partly off screen
    [InlineData(1700, -40)] // too close to the right edge
    [InlineData(2500, -840)] // on a screen that is gone
    public void Nudge_keeps_the_margin_to_both_edges(double start, double expected)
    {
        OverlayWindow.Nudge(start, 236, 0, 1920, 24).Should().Be(expected);
    }

    [Fact]
    public void Nudge_works_on_a_monitor_left_of_the_main_one()
    {
        OverlayWindow.Nudge(-1915, 236, -1920, 0, 24).Should().Be(-1896 - -1915);
    }

    [Fact]
    public void Nudge_puts_a_span_longer_than_the_room_at_the_start()
    {
        OverlayWindow.Nudge(50, 300, 0, 320, 24).Should().Be(-26);
    }

    static OverlayWindow NewOverlay(bool compact = false)
    {
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        tracker.Settings.OverlayCompact = compact;
        return new OverlayWindow(tracker) { PointerPosition = () => new Point(-100000, -100000) };
    }

    static double Scale(Visual visual) => PresentationSource.FromVisual(visual)!.CompositionTarget!.TransformToDevice.M11;

    static Rect OnScreen(FrameworkElement element) =>
        new(element.PointToScreen(new Point()), element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight)));

    [Fact]
    public void A_pill_dropped_past_the_corner_moves_back_inside_the_margin() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var overlay = NewOverlay();
        var work = SystemParameters.WorkArea;
        (overlay.Left, overlay.Top) = (work.Right - 100, work.Bottom - 50 - OverlayWindow.DetailsHeight);
        overlay.Show();
        UiThread.Layout(overlay);

        overlay.KeepInsideWorkArea();
        UiThread.Idle();

        // Device pixels, so the check holds at any display scale.
        var scale = Scale(overlay.Card);
        var pill = OnScreen(overlay.Card);
        pill.Right.Should().BeApproximately(work.Right * scale - 24 * scale, 1);
        pill.Bottom.Should().BeApproximately(work.Bottom * scale - 24 * scale, 1);
        overlay.Close();
    });

    [Fact]
    public void A_pill_dragged_past_the_top_corner_stops_at_the_margin() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var pointer = new Point();
        var overlay = new OverlayWindow(tracker) { PointerPosition = () => pointer };
        var work = SystemParameters.WorkArea;
        (overlay.Left, overlay.Top) = (work.Left + 200, work.Top + 300);
        overlay.Show();
        UiThread.Layout(overlay);
        var scale = Scale(overlay.Card);
        var start = OnScreen(overlay.Card);

        // Held near its right end, so the window stays on this monitor even with another one beside it.
        pointer = new Point(start.Right - 20, start.Top + 20);
        overlay.BeginDrag().Should().BeTrue();
        pointer = new Point(work.Right * scale - 10, work.Top * scale + 5);
        overlay.DragTo();
        OnScreen(overlay.Card).Top.Should().BeApproximately(work.Top * scale - 15, 1,
            "the pill follows the pointer above the top edge, where Windows would stop a DragMove");
        overlay.EndDrag();
        UiThread.Idle();

        var pill = OnScreen(overlay.Card);
        pill.Top.Should().BeApproximately((work.Top + 24) * scale, 1);
        pill.Right.Should().BeApproximately((work.Right - 24) * scale, 1);
        tracker.Settings.OverlayPill.Should().Be(new PixelPoint((int)Math.Round(pill.Left), (int)Math.Round(pill.Top)));
        overlay.Close();
    });

    [Fact]
    public void A_click_on_the_pill_moves_nothing() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var pointer = new Point();
        var overlay = new OverlayWindow(tracker) { PointerPosition = () => pointer };
        var work = SystemParameters.WorkArea;
        (overlay.Left, overlay.Top) = (work.Left + 200, work.Top + 300);
        overlay.Show();
        UiThread.Layout(overlay);
        var start = OnScreen(overlay.Card);
        var saved = tracker.Settings.OverlayPill;

        pointer = new Point(start.Left + 40, start.Top + 20);
        overlay.BeginDrag().Should().BeTrue();
        pointer += new Vector(1, 1);
        overlay.DragTo();
        overlay.EndDrag();
        UiThread.Idle();

        OnScreen(overlay.Card).Should().Be(start, "a pointer that shakes a little while clicking is no drag");
        tracker.Settings.OverlayPill.Should().Be(saved);
        overlay.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Near_the_bottom_edge_the_details_grow_up_and_stay_inside(bool compact) => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var overlay = NewOverlay(compact);
        var model = (OverlayViewModel)overlay.DataContext;
        var work = SystemParameters.WorkArea;
        (overlay.Left, overlay.Top) = (work.Right - 100, work.Bottom);
        overlay.Show();
        overlay.KeepInsideWorkArea();
        UiThread.Idle();
        var pillTop = OnScreen(overlay.Card).Top;

        model.IsExpanded = true;
        UiThread.WaitUntil(() => overlay.Card.ActualHeight == (compact ? 48 : 56) + OverlayWindow.DetailsHeight);

        overlay.GrowsUp.Should().BeTrue();
        var scale = Scale(overlay.Card);
        var surface = OnScreen(overlay.Card);
        surface.Height.Should().BeApproximately(((compact ? 48 : 56) + OverlayWindow.DetailsHeight) * scale, 1);
        surface.Bottom.Should().BeApproximately(pillTop + (compact ? 48 : 56) * scale, 1, "the pill row stays put");
        surface.Right.Should().BeLessThanOrEqualTo(work.Right * scale - 24 * scale + 1,
            "a compact pill keeps room to grow to the full width");
        surface.Top.Should().BeGreaterThanOrEqualTo(work.Top * scale);
        overlay.Close();
    });

    [Fact]
    public void Away_from_the_bottom_edge_the_details_grow_down() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var overlay = NewOverlay();
        var model = (OverlayViewModel)overlay.DataContext;
        var work = SystemParameters.WorkArea;
        (overlay.Left, overlay.Top) = (work.Left + 40, work.Top + 40 - OverlayWindow.DetailsHeight);
        overlay.Show();
        overlay.KeepInsideWorkArea();

        model.IsExpanded = true;
        UiThread.WaitUntil(() => overlay.Card.ActualHeight == 56 + OverlayWindow.DetailsHeight);

        overlay.GrowsUp.Should().BeFalse();
        OnScreen(overlay.Card).Bottom.Should().BeLessThanOrEqualTo(work.Bottom * Scale(overlay.Card));
        overlay.Close();
    });

    // Shows the overlay as a running pad does, which puts it at its saved place.
    static OverlayWindow ShowRunning(Services.TrackerService tracker)
    {
        var overlay = new OverlayWindow(tracker) { PointerPosition = () => new Point(-100000, -100000) };
        tracker.Pads.OnConnectionChanged(0x545000274406);
        tracker.Pads.OnFrame(0x545000274406, new(Core.Pads.PadStatus.Running, 3, 60, 50, 3, 100));
        UiThread.Idle();
        overlay.IsVisible.Should().BeTrue();
        return overlay;
    }

    static PixelRect PrimaryWork() => Monitors.All().Single(m => m.IsPrimary).WorkArea;

    [Fact]
    public void The_pill_goes_back_to_its_saved_corner_in_device_pixels() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var work = PrimaryWork();
        var saved = new PixelPoint(work.Left + 150, work.Top + 300);
        tracker.Settings.OverlayPill = saved;

        var overlay = ShowRunning(tracker);

        // The window keeps room for the details above the pill; the pill is where it was saved.
        var pill = OnScreen(overlay.Card);
        pill.Left.Should().BeApproximately(saved.X, 1);
        pill.Top.Should().BeApproximately(saved.Y, 1);
        overlay.SavePosition();
        tracker.Settings.OverlayPill.Should().Be(saved);
        overlay.Close();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void A_pill_saved_on_a_monitor_that_is_gone_shows_in_the_corner() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        tracker.Settings.OverlayPill = new PixelPoint(-100000, -100000);

        var overlay = ShowRunning(tracker);

        var work = PrimaryWork();
        var scale = Scale(overlay.Card);
        var pill = OnScreen(overlay.Card);
        pill.Right.Should().BeApproximately(work.Right - 24 * scale, 1);
        pill.Bottom.Should().BeApproximately(work.Bottom - 24 * scale, 1);
        overlay.Close();
    });

    [Fact]
    public void Clicks_on_the_room_kept_for_the_details_reach_the_window_below() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var overlay = NewOverlay();
        var work = SystemParameters.WorkArea;
        (overlay.Left, overlay.Top) = (work.Left + 40, work.Top + 40);
        overlay.Show();
        UiThread.Idle();
        var hwnd = new WindowInteropHelper(overlay).Handle;

        var pill = OnScreen(overlay.Card);
        var onPill = new NativePoint((int)pill.Left + 100, (int)(pill.Top + pill.Height / 2));
        var belowPill = new NativePoint(onPill.X, (int)pill.Bottom + 60);
        // Clicks reach a layered window once its pixels are on screen.
        UiThread.WaitUntil(() => WindowFromPoint(onPill) == hwnd);
        WindowFromPoint(onPill).Should().Be(hwnd);
        WindowFromPoint(belowPill).Should().NotBe(hwnd, "the empty room is fully transparent");
        overlay.Close();
    });

    [StructLayout(LayoutKind.Sequential)]
    record struct NativePoint(int X, int Y);

    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(NativePoint point);
}
