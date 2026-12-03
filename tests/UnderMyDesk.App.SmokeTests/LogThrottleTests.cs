using FluentAssertions;
using UnderMyDesk.App.Ble;

namespace UnderMyDesk.App.SmokeTests;

public class LogThrottleTests
{
    DateTime _now = new(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
    readonly List<string> _written = [];

    LogThrottle NewThrottle() => new(TimeSpan.FromMinutes(1), () => _now, _written.Add);

    [Fact]
    public void Repeats_within_the_interval_are_counted_and_reported_with_the_next_write()
    {
        var throttle = NewThrottle();

        throttle.Write("connection error: A");
        _now += TimeSpan.FromSeconds(5);
        throttle.Write("connection error: A");
        _now += TimeSpan.FromSeconds(5);
        throttle.Write("connection error: A");
        _written.Should().Equal("connection error: A");

        _now += TimeSpan.FromSeconds(50);
        throttle.Write("connection error: A");

        _written.Should().Equal("connection error: A", "connection error: A (2 more since last logged)");
    }

    [Fact]
    public void Each_message_is_throttled_on_its_own()
    {
        var throttle = NewThrottle();

        for (var i = 0; i < 3; i++)
        {
            throttle.Write("watching for X");
            throttle.Write("connection error: B");
            _now += TimeSpan.FromSeconds(5);
        }

        _written.Should().Equal("watching for X", "connection error: B");
    }

    [Fact]
    public void Reset_lets_the_next_message_through()
    {
        var throttle = NewThrottle();
        throttle.Write("watching for X");

        throttle.Reset();
        throttle.Write("watching for X");

        _written.Should().Equal("watching for X", "watching for X");
    }
}
