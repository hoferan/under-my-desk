using FluentAssertions;
using UnderMyDesk.Core.Setup;

namespace UnderMyDesk.Core.Tests.Setup;

public class FirstRunTests
{
    // A missing settings file loads as defaults, so a new install is this case too.
    [Fact]
    public void Without_pads_or_finished_setup_it_shows_the_welcome() =>
        FirstRun.ShowWelcome(setupDone: false, padCount: 0).Should().BeTrue();

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_file_with_pads_counts_as_set_up(int pads) =>
        FirstRun.ShowWelcome(setupDone: false, padCount: pads).Should().BeFalse();

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_finished_or_skipped_setup_never_shows_it_again(int pads) =>
        FirstRun.ShowWelcome(setupDone: true, padCount: pads).Should().BeFalse();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_finished_welcome_opens_Today(bool openWindowOnStart) =>
        FirstRun.WindowAtStart(welcomeShown: true, welcomeFinished: true, openWindowOnStart).Should().Be(StartWindow.Today);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_skipped_or_closed_welcome_opens_the_pads(bool openWindowOnStart) =>
        FirstRun.WindowAtStart(welcomeShown: true, welcomeFinished: false, openWindowOnStart).Should().Be(StartWindow.Pads);

    [Theory]
    [InlineData(false, StartWindow.None)]
    [InlineData(true, StartWindow.LastShown)]
    public void Later_starts_follow_the_setting(bool openWindowOnStart, StartWindow expected) =>
        FirstRun.WindowAtStart(welcomeShown: false, welcomeFinished: false, openWindowOnStart).Should().Be(expected);
}
