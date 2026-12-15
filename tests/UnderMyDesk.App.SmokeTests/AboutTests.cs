using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Views;

namespace UnderMyDesk.App.SmokeTests;

public class AboutTests
{
    [Theory]
    [InlineData("1.2.0", "1.2.0")]
    [InlineData("1.2.0+5f26aea0c1d2", "1.2.0")]
    [InlineData("1.3.0-beta.2+5f26aea", "1.3.0-beta.2")]
    [InlineData(null, "0.0.0")]
    [InlineData("", "0.0.0")]
    public void Display_version_drops_the_build_metadata(string? informational, string expected) =>
        AppInfo.DisplayVersion(informational).Should().Be(expected);

    [Theory]
    [InlineData("0.0.0-dev", "Under My Desk [DEV]")]
    [InlineData("0.0.0", "Under My Desk [DEV]")]
    [InlineData("1.2.0-next.3", "Under My Desk")]
    [InlineData("1.2.0", "Under My Desk")]
    public void A_build_from_source_says_so_in_the_window_title(string version, string expected) =>
        AppInfo.WindowTitle(version).Should().Be(expected);

    [Fact]
    public void The_main_window_shows_the_title_of_this_build() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = new MainWindow(UiThread.Tracker(), Updater.NotInstalled);
        window.Title.Should().Be("Under My Desk [DEV]", "the tests run a build from source");
        window.Close();
    });

    [Fact]
    public void A_build_from_source_says_so_first_in_the_tray_tooltip() => UiThread.Run(() =>
    {
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        TrayIcon.ToolTip(tracker, sourceBuild: true).Should().StartWith("Under My Desk [DEV]\n0 steps today\n");
        TrayIcon.ToolTip(tracker).Should().StartWith("0 steps today\n").And.NotContain("[DEV]");
    });

    [Fact]
    public void The_tray_icon_shows_the_tooltip_of_this_build() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        using var tray = new TrayIcon(UiThread.NewTracker([UiThread.Urtm028]));
        ((H.NotifyIcon.TaskbarIcon)tray["TrayIcon"]).ToolTipText.Should().StartWith("Under My Desk [DEV]\n",
            "the tests run a build from source");
    });

    [Fact]
    public void This_build_has_a_plain_version() =>
        AppInfo.Version.Should().MatchRegex(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$");

    [Theory]
    [InlineData(UpdateState.NotInstalled, null, "Updates work in the installed app.")]
    [InlineData(UpdateState.UpToDate, null, "Up to date.")]
    [InlineData(UpdateState.Checking, null, "Checking for updates…")]
    [InlineData(UpdateState.Downloading, "1.1.0", "Downloading version 1.1.0…")]
    [InlineData(UpdateState.Ready, "1.1.0", "Version 1.1.0 is ready. Restart to update.")]
    [InlineData(UpdateState.Failed, null, "Couldn't check for updates. Under My Desk tries again later.")]
    public void Status_text_names_the_state(UpdateState state, string? version, string expected) =>
        UpdateText.Status(state, version).Should().Be(expected);

    [Theory]
    [InlineData(UpdateState.Ready, "Restart now")]
    [InlineData(UpdateState.UpToDate, "Check for updates")]
    [InlineData(UpdateState.Failed, "Check for updates")]
    [InlineData(UpdateState.NotInstalled, "Check for updates")]
    public void Button_offers_a_restart_only_when_an_update_is_ready(UpdateState state, string expected) =>
        UpdateText.Button(state).Should().Be(expected);

    [Theory]
    [InlineData(false, false, false, ExitUpdate.None)]
    [InlineData(true, false, false, ExitUpdate.Install)]
    [InlineData(true, true, false, ExitUpdate.Restart)]
    [InlineData(true, false, true, ExitUpdate.None)]
    [InlineData(true, true, true, ExitUpdate.None)]
    public void A_pending_update_is_applied_on_exit_but_not_when_Windows_logs_off(
        bool pending, bool restart, bool sessionEnding, ExitUpdate expected) =>
        Updater.ExitUpdateFor(pending, restart, sessionEnding).Should().Be(expected);

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, true, false)]
    public void A_downloaded_update_is_installed_at_the_next_start_but_not_right_after_restarting_for_it(
        bool pending, bool restartedForUpdate, bool expected) =>
        UpdatePlan.ApplyAtStart(pending, restartedForUpdate).Should().Be(expected);

    [Theory]
    [InlineData(UpdateState.UpToDate, true)]
    [InlineData(UpdateState.Failed, true)]
    [InlineData(UpdateState.Ready, true)]
    [InlineData(UpdateState.Checking, false)]
    [InlineData(UpdateState.Downloading, false)]
    [InlineData(UpdateState.NotInstalled, false)]
    public void Checks_go_on_while_an_update_waits(UpdateState state, bool expected) =>
        UpdatePlan.ShouldCheck(state).Should().Be(expected);

    [Theory]
    [InlineData(false, false, false, CheckOutcome.UpToDate)]
    [InlineData(true, false, false, CheckOutcome.Download)]
    [InlineData(false, true, false, CheckOutcome.KeepPending)]
    [InlineData(true, true, false, CheckOutcome.KeepPending)]
    [InlineData(true, true, true, CheckOutcome.Download)]
    public void Only_a_newer_release_replaces_the_waiting_update(
        bool found, bool pending, bool newerThanPending, CheckOutcome expected) =>
        UpdatePlan.AfterCheck(found, pending, newerThanPending).Should().Be(expected);

    [Fact]
    public void Dev_run_installs_nothing_at_start()
    {
        var released = false;
        Updater.NotInstalled.ApplyPendingAtStart(false, () => released = true).Should().BeFalse();
        released.Should().BeFalse();
    }

    [Fact]
    public void Dev_run_does_not_check_for_updates()
    {
        var updater = Updater.NotInstalled;
        updater.State.Should().Be(UpdateState.NotInstalled);
        updater.CanCheck.Should().BeFalse();
        updater.IsReady.Should().BeFalse();
        updater.Start();
        updater.CheckAsync().IsCompletedSuccessfully.Should().BeTrue();
        updater.State.Should().Be(UpdateState.NotInstalled);
    }
}
