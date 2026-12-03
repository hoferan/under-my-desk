using System.Windows;
using System.Xml.Linq;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.SmokeTests;

public class ToastActivationTests
{
    static XElement Xml(CommunityToolkit.WinUI.Notifications.ToastContentBuilder toast) =>
        XElement.Parse(toast.GetToastContent().GetContent());

    [Theory]
    [InlineData("Today")]
    [InlineData("History")]
    [InlineData("Settings")]
    [InlineData("Pads")]
    [InlineData("Data")]
    [InlineData("About")]
    public void An_open_command_survives_the_round_trip(string section) =>
        AppCommand.Parse(AppCommand.Open(section).Format()).Should().Be(AppCommand.Open(section));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("action=open;section=Elsewhere")]
    [InlineData("action=fly")]
    [InlineData(";;=;")]
    public void Anything_else_opens_the_window_where_it_was(string? text) =>
        AppCommand.Parse(text).Should().Be(AppCommand.Open());

    [Fact]
    public void Restart_restarts_when_an_update_is_ready_and_shows_About_otherwise()
    {
        var restart = AppCommand.Parse(AppCommand.Restart.Format());
        restart.Should().Be(AppCommand.Restart);
        restart.RestartsNow(updateReady: true).Should().BeTrue();
        restart.RestartsNow(updateReady: false).Should().BeFalse();
        restart.WindowSection.Should().Be("About");
        AppCommand.Open("Today").RestartsNow(updateReady: true).Should().BeFalse();
        AppCommand.Open("Today").WindowSection.Should().Be("Today");
    }

    [Fact]
    public void Walk_and_goal_toasts_open_Today()
    {
        var walk = new Walk(1, DateTimeOffset.Now, DateTimeOffset.Now, 1800, 2400, 3200, 95);
        var toast = Xml(Toasts.Text(AppCommand.Open("Today"), "Walk saved", Toasts.WalkSavedText(walk, new UnitPrefs())));
        AppCommand.Parse((string?)toast.Attribute("launch")).Should().Be(AppCommand.Open("Today"));
    }

    [Fact]
    public void Update_toast_opens_About_and_its_button_restarts()
    {
        var toast = Xml(Toasts.UpdateReady("1.1.0"));

        AppCommand.Parse((string?)toast.Attribute("launch")).Should().Be(AppCommand.Open("About"));
        var texts = toast.Descendants("text").Select(t => t.Value).ToList();
        texts.Should().Equal("Update ready", "Under My Desk 1.1.0 is ready. Restart now, or it installs when you quit.");
        var button = toast.Descendants("action").Single();
        ((string?)button.Attribute("content")).Should().Be("Restart now");
        AppCommand.Parse((string?)button.Attribute("arguments")).Should().Be(AppCommand.Restart);
    }

    [Fact]
    public void A_second_start_passes_its_command_to_the_first()
    {
        var name = "UnderMyDesk.Test." + Guid.NewGuid().ToString("N");
        using var first = SingleInstance.TryClaim("", name);
        first.Should().NotBeNull();

        SingleInstance.TryClaim(AppCommand.Open("About").Format(), name).Should().BeNull();
        string? text = null;
        using var received = new ManualResetEventSlim();
        first!.Listen(message =>
        {
            text = message;
            received.Set();
        });

        // Waits without async: the mutex must be released on the thread that claimed it.
        received.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        AppCommand.Parse(text).Should().Be(AppCommand.Open("About"));
    }

    [Fact]
    public void A_plain_second_start_sends_an_empty_message()
    {
        var name = "UnderMyDesk.Test." + Guid.NewGuid().ToString("N");
        using var first = SingleInstance.TryClaim("", name);

        SingleInstance.TryClaim("", name).Should().BeNull();
        string? text = null;
        using var received = new ManualResetEventSlim();
        first!.Listen(message =>
        {
            text = message;
            received.Set();
        });

        // Waits without async: the mutex must be released on the thread that claimed it.
        received.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        text.Should().BeEmpty();
        AppCommand.Parse(text).Should().Be(AppCommand.Open());
    }

    [Fact]
    public void Clicks_before_the_app_is_ready_wait_for_the_handler()
    {
        ToastClicks.Deliver("action=open;section=History");
        var seen = new List<string>();
        ToastClicks.Handle(seen.Add);
        ToastClicks.Deliver("action=restart");

        seen.Should().Equal("action=open;section=History", "action=restart");
    }

    [Theory]
    [InlineData("Pads", "Settings")]
    [InlineData("About", "Settings")]
    [InlineData("Data", "Settings")]
    [InlineData("History", "History")]
    [InlineData("Today", "Today")]
    public void The_main_window_opens_the_section_a_command_names(string section, string shown) => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = new MainWindow(UiThread.NewTracker([]), Updater.NotInstalled)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = -10000,
            ShowActivated = false,
        };
        window.Show();
        window.ShowSection(section);
        window.CurrentSection.Should().Be(shown);
        window.Hide();
    });
}
