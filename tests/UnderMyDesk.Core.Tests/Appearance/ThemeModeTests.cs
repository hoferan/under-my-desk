using FluentAssertions;
using UnderMyDesk.Core.Appearance;

namespace UnderMyDesk.Core.Tests.Appearance;

public class ThemeModeTests
{
    [Theory]
    [InlineData(ThemeMode.System, true, true)]
    [InlineData(ThemeMode.System, false, false)]
    [InlineData(ThemeMode.Light, true, true)]
    [InlineData(ThemeMode.Light, false, true)]
    [InlineData(ThemeMode.Dark, true, false)]
    [InlineData(ThemeMode.Dark, false, false)]
    public void IsLight_follows_Windows_only_for_System(ThemeMode mode, bool windowsIsLight, bool expected) =>
        mode.IsLight(windowsIsLight).Should().Be(expected);

    [Fact]
    public void System_is_the_default() => default(ThemeMode).Should().Be(ThemeMode.System);
}
