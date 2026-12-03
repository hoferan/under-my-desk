using FluentAssertions;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;
using Xunit;

namespace UnderMyDesk.Core.Tests.Stats;

public class WalkMergeTests
{
    static readonly TimeZoneInfo Tz =
        TimeZoneInfo.CreateCustomTimeZone("test+1", TimeSpan.FromHours(1), "test+1", "test+1");

    static readonly DateOnly Day = new(2026, 12, 3);

    static Walk W(long id, int day, int hour, int steps = 100)
    {
        var start = new DateTimeOffset(2026, 12, day, hour, 0, 0, TimeSpan.FromHours(1));
        return new Walk(id, start, null, 600, 500, steps, 20);
    }

    [Fact]
    public void Open_walk_replaces_saved_copy_with_same_id()
    {
        var saved = W(5, 3, 8, 100);
        var open = saved with { Steps = 900 };

        var result = WalkMerge.WithOpenWalk([saved], open, Day, Day, Tz);

        result.Should().ContainSingle().Which.Steps.Should().Be(900);
    }

    [Fact]
    public void Open_walk_keeps_its_activity_time_and_offset()
    {
        var saved = W(5, 3, 8, 100);
        var open = saved with
        {
            Steps = 900, LastActiveAt = saved.StartedAt.AddMinutes(9), Offset = new PadCounters(60, 50, 80, 2),
        };

        var result = WalkMerge.WithOpenWalk([saved], open, Day, Day, Tz);

        result.Should().ContainSingle().Which.Should().Be(open);
    }

    [Fact]
    public void Open_walk_without_id_is_added()
    {
        var result = WalkMerge.WithOpenWalk([W(5, 3, 8)], W(0, 3, 9), Day, Day, Tz);

        result.Select(w => w.Id).Should().Equal(5, 0);
    }

    [Fact]
    public void Open_walk_missing_from_saved_is_added()
    {
        var result = WalkMerge.WithOpenWalk([W(5, 3, 8)], W(7, 3, 9), Day, Day, Tz);

        result.Select(w => w.Id).Should().Equal(5, 7);
    }

    [Fact]
    public void Open_walk_outside_the_range_is_ignored()
    {
        var result = WalkMerge.WithOpenWalk([W(5, 3, 8)], W(7, 2, 9), Day, Day, Tz);

        result.Select(w => w.Id).Should().Equal(5);
    }

    [Fact]
    public void Result_is_ordered_by_start()
    {
        var result = WalkMerge.WithOpenWalk([W(6, 3, 12), W(5, 3, 8)], W(7, 3, 10), Day, Day, Tz);

        result.Select(w => w.Id).Should().Equal(5, 7, 6);
    }

    [Fact]
    public void No_open_walk_returns_saved_walks()
    {
        WalkMerge.WithOpenWalk([W(5, 3, 8)], null, Day, Day, Tz).Should().HaveCount(1);
    }
}
