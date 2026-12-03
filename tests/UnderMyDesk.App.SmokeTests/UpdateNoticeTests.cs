using System.Windows;
using System.Windows.Controls.Primitives;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Views;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>A downloaded update shows in the tray menu, the tray tooltip and a bar in the main window.</summary>
public class UpdateNoticeTests
{
    static MainWindow NewWindow(Updater updater) =>
        new(UiThread.NewTracker([UiThread.Urtm028]), updater)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = -10000,
            ShowActivated = false,
        };

    static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Fact]
    public void The_tray_offers_a_restart_only_while_an_update_waits() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var updater = Updater.ReadyForTests("1.0.1");
        using var tray = new TrayIcon(tracker, updater);

        tray.RestartItem.Visibility.Should().Be(Visibility.Visible);
        tray.RestartItem.Header.Should().Be("Restart to update");
        TrayIcon.ToolTip(tracker, updateReady: true).Should().EndWith("\nUpdate ready");

        updater.State = UpdateState.UpToDate;
        tray.RestartItem.Visibility.Should().Be(Visibility.Collapsed);
        TrayIcon.ToolTip(tracker).Should().NotContain("Update");
    });

    [Fact]
    public void Without_an_update_the_tray_has_no_restart() => UiThread.Run(() =>
    {
        using var tray = new TrayIcon(UiThread.NewTracker([UiThread.Urtm028]));
        tray.RestartItem.Visibility.Should().Be(Visibility.Collapsed);
    });

    [Fact]
    public void The_window_says_an_update_is_ready_on_every_page() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = NewWindow(Updater.ReadyForTests("1.0.1"));
        window.Show();

        foreach (var section in new[] { "Today", "History", "Settings" })
        {
            window.ShowSection(section);
            window.UpdateBar.Visibility.Should().Be(Visibility.Visible, section);
        }
        window.UpdateText.Text.Should().Be("Under My Desk 1.0.1 is ready. Restart to install it. A walk in progress carries on.");
        window.UpdateRestartButton.Content.Should().Be("Restart now");
        // Nothing was downloaded in the test, so this restarts nothing.
        Click(window.UpdateRestartButton);
        window.Close();
    });

    [Fact]
    public void A_closed_bar_comes_back_for_a_newer_version() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var updater = Updater.ReadyForTests("1.0.1");
        var window = NewWindow(updater);
        window.Show();

        Click(window.UpdateCloseButton);
        window.UpdateBar.Visibility.Should().Be(Visibility.Collapsed);

        updater.NewVersion = "1.0.2";
        window.UpdateBar.Visibility.Should().Be(Visibility.Visible);
        window.UpdateText.Text.Should().Contain("1.0.2");

        updater.State = UpdateState.UpToDate;
        window.UpdateBar.Visibility.Should().Be(Visibility.Collapsed);
        window.Close();
    });

    [Fact]
    public void Without_an_update_the_window_shows_no_bar() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = NewWindow(Updater.NotInstalled);
        window.Show();
        window.UpdateBar.Visibility.Should().Be(Visibility.Collapsed);
        window.Close();
    });
}
