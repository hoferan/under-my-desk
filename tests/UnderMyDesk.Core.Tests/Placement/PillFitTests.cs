using FluentAssertions;
using UnderMyDesk.Core.Placement;

namespace UnderMyDesk.Core.Tests.Placement;

public class PillFitTests
{
    static readonly DipSize Pill = new(236, 56);

    // A 1920 x 1080 primary monitor at 100 % with the taskbar at the bottom, and a 4K one at 150 % to its left.
    static readonly MonitorArea Primary = new(new PixelRect(0, 0, 1920, 1032), 1.0, IsPrimary: true);
    static readonly MonitorArea LeftAt150 = new(new PixelRect(-3840, 0, 3840, 2088), 1.5, IsPrimary: false);

    static PillPlace? Place(PixelPoint? saved, params MonitorArea[] monitors) => PillFit.Place(saved, monitors, Pill, 24);

    [Fact]
    public void Without_a_saved_place_the_pill_sits_in_the_bottom_right_corner_of_the_primary_monitor() =>
        Place(null, LeftAt150, Primary).Should().Be(new PillPlace(new PixelPoint(1920 - 260, 1032 - 80), 1.0));

    [Fact]
    public void The_corner_margin_follows_the_scale_of_the_primary_monitor() =>
        Place(null, LeftAt150 with { IsPrimary = true }, Primary with { IsPrimary = false })
            .Should().Be(new PillPlace(new PixelPoint(-390, 2088 - 120), 1.5));

    [Fact]
    public void A_pill_saved_on_the_other_monitor_goes_back_there_with_its_scale() =>
        Place(new PixelPoint(-2000, 900), Primary, LeftAt150)
            .Should().Be(new PillPlace(new PixelPoint(-2000, 900), 1.5));

    [Fact]
    public void A_pill_saved_on_a_monitor_that_is_gone_goes_to_the_corner() =>
        Place(new PixelPoint(-2000, 900), Primary).Should().Be(new PillPlace(new PixelPoint(1660, 952), 1.0));

    [Fact]
    public void A_pill_saved_on_the_taskbar_goes_to_the_corner() =>
        Place(new PixelPoint(500, 1040), Primary)!.Value.TopLeft.Should().Be(new PixelPoint(1660, 952));

    [Fact]
    public void Without_a_monitor_there_is_no_place() => Place(new PixelPoint(0, 0)).Should().BeNull();
}
