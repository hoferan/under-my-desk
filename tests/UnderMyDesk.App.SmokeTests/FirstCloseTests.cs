using System.Windows;
using System.Xml.Linq;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Views;

namespace UnderMyDesk.App.SmokeTests;

public class FirstCloseTests
{
    [Fact]
    public void The_tray_hint_is_claimed_only_once() => UiThread.Run(() =>
    {
        var tracker = UiThread.NewTracker([]);
        tracker.Settings.TrayHintShown.Should().BeFalse();

        tracker.ClaimTrayHint().Should().BeTrue();
        tracker.ClaimTrayHint().Should().BeFalse();
        tracker.Settings.TrayHintShown.Should().BeTrue();
    });

    [Fact]
    public void Closing_the_main_window_hides_it_and_says_so() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = new MainWindow(UiThread.NewTracker([]), Updater.NotInstalled)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = -10000,
            ShowActivated = false,
        };
        var closed = 0;
        window.ClosedToTray += () => closed++;
        window.Show();

        window.Close();

        window.IsVisible.Should().BeFalse();
        closed.Should().Be(1);
    });

    [Fact]
    public void The_tray_hint_names_the_tray_and_Quit()
    {
        var toast = XElement.Parse(Toasts.TrayHint().GetToastContent().GetContent());
        toast.Descendants("text").Select(t => t.Value).Should().Equal(
            "Under My Desk is still running",
            "It records your walks from the tray, which may be under ^ on the taskbar. Quit from the tray menu.");
        AppCommand.Parse((string?)toast.Attribute("launch")).Should().Be(AppCommand.Open());
    }
}
