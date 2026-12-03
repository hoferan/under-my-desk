using FluentAssertions;
using UnderMyDesk.Core.Placement;

namespace UnderMyDesk.Core.Tests.Placement;

public class WindowFitTests
{
    static readonly DipSize Min = new(760, 620);
    static readonly DipSize Default = new(1040, 700);

    // A 1920 x 1080 primary monitor with the taskbar at the bottom, and a second one to its right.
    static readonly MonitorArea Primary = new(new PixelRect(0, 0, 1920, 1032), 1.0, IsPrimary: true);
    static readonly MonitorArea Right = new(new PixelRect(1920, 0, 2560, 1392), 1.0, IsPrimary: false);
    static readonly MonitorArea RightAt150 = Right with { Scale = 1.5 };

    static PixelRect? Place(PixelRect? saved, params MonitorArea[] monitors) =>
        WindowFit.Place(saved, monitors, Min, Default);

    [Fact]
    public void Without_a_saved_place_the_window_is_centred_on_the_primary_monitor() =>
        Place(null, Right, Primary).Should().Be(new PixelRect(440, 166, 1040, 700));

    [Fact]
    public void The_default_size_follows_the_scale_of_the_primary_monitor() =>
        Place(null, Primary with { WorkArea = new PixelRect(0, 0, 3840, 2112), Scale = 1.5 })
            .Should().Be(new PixelRect(1140, 531, 1560, 1050));

    [Fact]
    public void The_default_size_never_exceeds_a_small_work_area() =>
        Place(null, Primary with { WorkArea = new PixelRect(0, 0, 1024, 560) })
            .Should().Be(new PixelRect(0, 0, 1024, 560));

    [Fact]
    public void A_window_fully_on_a_monitor_stays_where_it_was()
    {
        var saved = new PixelRect(2100, 120, 1300, 900);
        Place(saved, Primary, Right).Should().Be(saved);
    }

    [Fact]
    public void A_window_across_two_monitors_stays_where_it_was()
    {
        var saved = new PixelRect(1500, 100, 1000, 700);
        Place(saved, Primary, Right).Should().Be(saved);
    }

    [Fact]
    public void A_window_on_a_monitor_that_is_gone_falls_back_to_the_default() =>
        Place(new PixelRect(2100, 120, 1300, 900), Primary).Should().Be(new PixelRect(440, 166, 1040, 700));

    [Fact]
    public void A_window_mostly_on_screen_is_moved_onto_its_monitor() =>
        Place(new PixelRect(1200, 500, 1040, 700), Primary).Should().Be(new PixelRect(880, 332, 1040, 700));

    [Fact]
    public void A_window_mostly_off_screen_falls_back_to_the_default() =>
        Place(new PixelRect(1700, 600, 1040, 700), Primary).Should().Be(new PixelRect(440, 166, 1040, 700));

    [Fact]
    public void A_window_larger_than_the_work_area_now_is_shrunk_to_it() =>
        Place(new PixelRect(0, 0, 2000, 1200), Primary).Should().Be(new PixelRect(0, 0, 1920, 1032));

    [Fact]
    public void A_window_smaller_than_the_minimum_is_enlarged() =>
        Place(new PixelRect(100, 100, 300, 200), Primary).Should().Be(new PixelRect(100, 100, 760, 620));

    [Fact]
    public void The_minimum_follows_the_scale_of_the_monitor() =>
        Place(new PixelRect(2000, 100, 1000, 800), Primary, RightAt150)
            .Should().Be(new PixelRect(2000, 100, 1140, 930));

    [Fact]
    public void A_window_saved_on_a_scaled_monitor_keeps_its_pixel_size()
    {
        var saved = new PixelRect(2000, 100, 1560, 1050);
        Place(saved, Primary, RightAt150).Should().Be(saved);
    }

    [Fact]
    public void An_empty_saved_size_falls_back_to_the_default() =>
        Place(new PixelRect(100, 100, 0, 0), Primary).Should().Be(new PixelRect(440, 166, 1040, 700));

    [Fact]
    public void Without_monitors_there_is_no_place() =>
        Place(new PixelRect(100, 100, 1040, 700)).Should().BeNull();

    [Fact]
    public void Without_a_primary_monitor_the_first_one_counts_as_primary() =>
        Place(null, Primary with { IsPrimary = false }).Should().Be(new PixelRect(440, 166, 1040, 700));
}
