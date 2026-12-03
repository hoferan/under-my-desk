using System.IO;
using System.Windows.Media;
using System.Windows.Shell;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.App.Views;

namespace UnderMyDesk.App.SmokeTests;

public class TaskbarButtonTests
{
    [Fact]
    public void Shows_todays_steps_toward_the_goal() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = new MainWindow(UiThread.Tracker(), Updater.NotInstalled);
        var info = window.TaskbarItemInfo;

        info.Should().BeSameAs(window.Taskbar.Info);
        info.ProgressState.Should().Be(TaskbarItemProgressState.Normal);
        info.ProgressValue.Should().BeApproximately(0.32, 1e-9);
        info.Description.Should().Be("3,200 of 10,000 steps · Looking for UREVO SpaceWalk E3S");
        info.ThumbButtonInfos.Should().ContainSingle().Which.Should().BeSameAs(window.Taskbar.Overlay);
        window.Taskbar.Overlay.Description.Should().Be("Hide overlay");
        var image = window.Taskbar.Overlay.ImageSource.Should().BeOfType<DrawingImage>().Subject;
        (image.Width, image.Height).Should().Be((16, 16));
        var glyph = ((DrawingGroup)image.Drawing).Children.OfType<GeometryDrawing>().Last();
        glyph.Brush.Should().Be(Brushes.White);
    });

    [Fact]
    public void Hides_the_progress_without_steps_and_toggles_the_overlay() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var window = new MainWindow(tracker, Updater.NotInstalled);
        var info = window.TaskbarItemInfo;
        var image = window.Taskbar.Overlay.ImageSource;
        info.ProgressState.Should().Be(TaskbarItemProgressState.None);
        info.Description.Should().Be("0 of 10,000 steps · Looking for UREVO SpaceWalk E3S");

        window.Taskbar.Overlay.Command.Execute(null);
        tracker.ShowOverlay.Should().BeFalse();
        SettingsStore.Load().ShowOverlay.Should().BeFalse("the button goes through the settings writer");
        window.Taskbar.Overlay.Description.Should().Be("Show overlay");
        window.Taskbar.Overlay.ImageSource.Should().NotBeSameAs(image);

        tracker.SetDailyGoal(20000);
        info.Description.Should().Be("0 of 20,000 steps · Looking for UREVO SpaceWalk E3S");
        File.Delete(SettingsStore.SettingsPath);
    });
}
