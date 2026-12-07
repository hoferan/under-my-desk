using System.IO;
using System.Windows;
using System.Windows.Media;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Placement;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>The main window opens where it was last time.</summary>
public class WindowPlacementTests
{
    // Fits on a 1024 x 768 screen, as on the CI machines, so the app has no reason to move it.
    static Rect Moved
    {
        get
        {
            var work = SystemParameters.WorkArea;
            return new Rect(work.Left + 60, work.Top + 40, 800, 640);
        }
    }

    static MainWindow Open(TrackerService tracker)
    {
        var window = new MainWindow(tracker, Updater.NotInstalled);
        window.ShowAndActivate();
        return window;
    }

    static double Scale(Visual visual) => VisualTreeHelper.GetDpi(visual).DpiScaleX;

    static WindowPlacement InPixels(Rect bounds, double scale, bool maximized) => new(
        (int)Math.Round(bounds.Left * scale), (int)Math.Round(bounds.Top * scale),
        (int)Math.Round(bounds.Width * scale), (int)Math.Round(bounds.Height * scale), maximized);

    static void MoveTo(Window window, Rect bounds) =>
        (window.Left, window.Top, window.Width, window.Height) = (bounds.Left, bounds.Top, bounds.Width, bounds.Height);

    static Rect Bounds(Window window) => new(window.Left, window.Top, window.ActualWidth, window.ActualHeight);

    static void BeClose(Rect actual, Rect expected)
    {
        actual.Left.Should().BeApproximately(expected.Left, 1);
        actual.Top.Should().BeApproximately(expected.Top, 1);
        actual.Width.Should().BeApproximately(expected.Width, 1);
        actual.Height.Should().BeApproximately(expected.Height, 1);
    }

    static Rect Centred()
    {
        // On a screen smaller than the default size, the window is as large as the work area.
        var work = SystemParameters.WorkArea;
        var (width, height) = (Math.Min(MainWindow.DefaultWidth, work.Width), Math.Min(MainWindow.DefaultHeight, work.Height));
        return new Rect(work.Left + (work.Width - width) / 2, work.Top + (work.Height - height) / 2, width, height);
    }

    [Theory]
    [InlineData(WindowState.Minimized, WindowState.Maximized, WindowState.Maximized)]
    [InlineData(WindowState.Minimized, WindowState.Normal, WindowState.Normal)]
    [InlineData(WindowState.Maximized, WindowState.Normal, WindowState.Maximized)]
    [InlineData(WindowState.Normal, WindowState.Maximized, WindowState.Normal)]
    public void State_on_show(WindowState current, WindowState beforeMinimized, WindowState expected) =>
        MainWindow.StateOnShow(current, beforeMinimized).Should().Be(expected);

    [Fact]
    public void The_first_time_it_opens_centred_on_the_primary_monitor() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = Open(UiThread.NewTracker([UiThread.Urtm028]));

        window.WindowState.Should().Be(WindowState.Normal);
        BeClose(Bounds(window), Centred());
        window.Hide();
    });

    [Fact]
    public void Closing_saves_the_place_and_a_new_window_opens_there() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var first = Open(tracker);
        MoveTo(first, Moved);
        first.UpdateLayout();

        first.Close();
        first.IsVisible.Should().BeFalse("closing hides it to the tray");
        var expected = InPixels(Moved, Scale(first), maximized: false);
        tracker.MainWindowPlacement.Should().Be(expected);
        SettingsStore.Load().MainWindow.Should().Be(expected, "it is written to the settings file");

        var second = Open(tracker);
        second.WindowState.Should().Be(WindowState.Normal);
        BeClose(Bounds(second), Moved);
        second.Hide();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void A_maximised_window_opens_maximised_and_keeps_its_normal_bounds() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Dark");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var first = Open(tracker);
        MoveTo(first, Moved);
        first.WindowState = WindowState.Maximized;

        first.Close();
        tracker.MainWindowPlacement.Should().Be(InPixels(Moved, Scale(first), maximized: true));

        var second = Open(tracker);
        second.WindowState.Should().Be(WindowState.Maximized);
        BeClose(second.RestoreBounds, Moved);
        second.WindowState = WindowState.Normal;
        BeClose(Bounds(second), Moved);
        second.Hide();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void A_hidden_window_comes_back_where_it_was() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var window = Open(tracker);
        MoveTo(window, Moved);
        window.WindowState = WindowState.Maximized;
        window.Close();

        window.ShowAndActivate();
        window.WindowState.Should().Be(WindowState.Maximized);
        BeClose(window.RestoreBounds, Moved);

        window.WindowState = WindowState.Normal;
        window.Close();
        window.ShowAndActivate();
        window.WindowState.Should().Be(WindowState.Normal);
        BeClose(Bounds(window), Moved);
        window.Hide();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void A_minimised_window_is_restored_to_the_state_it_had() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var window = Open(tracker);
        window.WindowState = WindowState.Maximized;
        window.WindowState = WindowState.Minimized;

        window.SavePlacement();
        tracker.MainWindowPlacement!.Maximized.Should().BeTrue("it goes back to maximised, never to minimised");
        window.ShowAndActivate();
        window.WindowState.Should().Be(WindowState.Maximized);
        window.Hide();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void A_place_on_a_monitor_that_is_gone_falls_back_to_the_centre() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        tracker.SetMainWindowPlacement(new WindowPlacement(-40000, -40000, 1200, 800, Maximized: false));

        var window = Open(tracker);
        BeClose(Bounds(window), Centred());
        window.Hide();
        File.Delete(SettingsStore.SettingsPath);
    });
}
