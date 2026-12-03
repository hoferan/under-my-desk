using FluentAssertions;
using UnderMyDesk.Core.Sessions;

namespace UnderMyDesk.Core.Tests.Sessions;

public class FrameWatchTests
{
    private sealed class FakeClock : IClock
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
        public void Advance(TimeSpan by) => Now += by;
    }

    private readonly FakeClock _clock = new();

    [Fact]
    public void Nothing_is_stale_while_disconnected()
    {
        var watch = new FrameWatch(_clock);
        _clock.Advance(TimeSpan.FromMinutes(1));

        watch.IsStale.Should().BeFalse();
    }

    [Fact]
    public void A_new_connection_gets_the_full_grace_period_before_its_first_frame()
    {
        var watch = new FrameWatch(_clock);
        watch.Connected();

        _clock.Advance(FrameWatch.StaleAfter - TimeSpan.FromMilliseconds(1));
        watch.IsStale.Should().BeFalse();

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        watch.IsStale.Should().BeTrue();
    }

    [Fact]
    public void Each_frame_restarts_the_grace_period()
    {
        var watch = new FrameWatch(_clock);
        watch.Connected();
        for (var i = 0; i < 10; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            watch.Frame();
        }

        _clock.Advance(TimeSpan.FromSeconds(4));
        watch.IsStale.Should().BeFalse();

        _clock.Advance(TimeSpan.FromSeconds(1));
        watch.IsStale.Should().BeTrue();

        watch.Frame();
        watch.IsStale.Should().BeFalse();
    }

    [Fact]
    public void Disconnect_clears_it()
    {
        var watch = new FrameWatch(_clock);
        watch.Connected();
        _clock.Advance(TimeSpan.FromSeconds(30));
        watch.IsStale.Should().BeTrue();

        watch.Disconnected();

        watch.IsStale.Should().BeFalse();
    }
}
