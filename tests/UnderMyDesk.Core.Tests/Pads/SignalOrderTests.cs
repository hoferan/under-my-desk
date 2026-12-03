using FluentAssertions;
using UnderMyDesk.Core.Pads;

namespace UnderMyDesk.Core.Tests.Pads;

public class SignalOrderTests
{
    private const ulong A = 1, B = 2, C = 3;
    private static readonly DateTimeOffset T0 = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset At(double seconds) => T0.AddSeconds(seconds);

    [Fact]
    public void New_pads_go_in_at_their_place_by_signal()
    {
        var order = new SignalOrder();

        order.Update(A, -80, At(0)).Should().BeTrue();
        order.Update(B, -60, At(0.1)).Should().BeTrue();
        order.Update(C, -70, At(0.2)).Should().BeTrue();

        order.Order.Should().Equal(B, C, A);
        order.Nearest.Should().Be(B);
    }

    [Fact]
    public void One_pad_is_not_called_nearest()
    {
        var order = new SignalOrder();
        order.Update(A, -60, At(0));

        order.Nearest.Should().BeNull();
    }

    [Fact]
    public void Small_changes_leave_the_order_alone()
    {
        var order = new SignalOrder();
        order.Update(A, -60, At(0));
        order.Update(B, -64, At(0));

        order.Update(B, -55, At(5)).Should().BeFalse("5 dB stronger is within the margin");

        order.Order.Should().Equal(A, B);
    }

    [Fact]
    public void A_pad_clearly_stronger_moves_up()
    {
        var order = new SignalOrder();
        order.Update(A, -60, At(0));
        order.Update(B, -64, At(0));

        order.Update(B, -53, At(5)).Should().BeTrue();

        order.Order.Should().Equal(B, A);
        order.Nearest.Should().Be(B);
    }

    [Fact]
    public void The_list_is_sorted_again_at_most_every_two_seconds()
    {
        var order = new SignalOrder();
        order.Update(A, -60, At(0));
        order.Update(B, -64, At(0));
        order.Update(B, -50, At(3)).Should().BeTrue();

        order.Update(A, -40, At(4)).Should().BeFalse("the last sort was a second ago");
        order.Order.Should().Equal(B, A);

        order.Update(A, -40, At(5)).Should().BeTrue();
        order.Order.Should().Equal(A, B);
    }

    [Fact]
    public void A_reading_that_needs_no_move_doesnt_start_the_wait()
    {
        var order = new SignalOrder();
        order.Update(A, -60, At(0));
        order.Update(B, -64, At(0));
        order.Update(B, -62, At(3)).Should().BeFalse();

        order.Update(B, -50, At(3.5)).Should().BeTrue();
        order.Order.Should().Equal(B, A);
    }
}
