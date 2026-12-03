using FluentAssertions;
using UnderMyDesk.Core.Sessions;

namespace UnderMyDesk.Core.Tests.Sessions;

public class BeltBlipTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    private static Walk Ended(int elapsedSec, int steps, double distance = 0) =>
        new(1, Start, Start.AddSeconds(elapsedSec), elapsedSec, distance, steps, 0);

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(5, 0, true)]
    [InlineData(59, 0, true)]
    [InlineData(60, 0, false)]
    [InlineData(600, 0, false)]
    [InlineData(5, 1, false)]
    [InlineData(30, 40, false)]
    public void No_steps_under_a_minute_is_a_blip(int elapsedSec, int steps, bool blip) =>
        BeltBlip.Is(Ended(elapsedSec, steps)).Should().Be(blip);

    [Fact]
    public void Distance_without_steps_is_still_a_blip() =>
        BeltBlip.Is(Ended(20, 0, distance: 10)).Should().BeTrue();
}
