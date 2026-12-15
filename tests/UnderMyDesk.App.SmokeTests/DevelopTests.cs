#if DEBUG
using FluentAssertions;
using UnderMyDesk.App.Develop;
using UnderMyDesk.Core.Sessions;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>The Develop page, which only Debug builds have. ReleaseBuildTests checks that Release builds don't.</summary>
public class DevelopTests
{
    static readonly ulong Pad = UiThread.Urtm028.Address;

    static DateTimeOffset At(DateOnly day, int hour, int minute = 0) =>
        new(day.ToDateTime(new TimeOnly(hour, minute)), TimeZoneInfo.Local.GetUtcOffset(day.ToDateTime(new TimeOnly(hour, minute))));

    static Walk Real(DateTimeOffset start, int minutes, ulong? pad) =>
        new(0, start, start.AddMinutes(minutes), minutes * 60, minutes * 80, minutes * 100, minutes * 4,
            start.AddMinutes(minutes), default, WalkEndReason.Stopped, pad);

    [Fact]
    public void A_test_walk_is_an_ended_walk_with_the_marker()
    {
        var start = new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.FromHours(1));

        var walk = TestWalks.Create(start, 3000, 30, 2400, 120);

        walk.Id.Should().Be(0);
        walk.StartedAt.Should().Be(start);
        walk.EndedAt.Should().Be(start.AddMinutes(30));
        walk.LastActiveAt.Should().Be(start.AddMinutes(30));
        walk.ElapsedSec.Should().Be(1800);
        walk.Steps.Should().Be(3000);
        walk.DistanceM.Should().Be(2400);
        walk.Kcal.Should().Be(120);
        walk.EndReason.Should().Be(WalkEndReason.Stopped);
        walk.PadAddress.Should().Be(TestWalks.Marker);
        TestWalks.Marker.Should().BeGreaterThan(0xFFFF_FFFF_FFFFUL, "a Bluetooth address has 48 bits");
    }

    [Fact]
    public void Remove_deletes_only_test_walks() => UiThread.Run(() =>
    {
        var repo = UiThread.NewTracker([UiThread.Urtm028]).Repository;
        var day = new DateOnly(2026, 12, 14);
        repo.Insert(Real(At(day, 8), 30, Pad));
        repo.Insert(Real(At(day, 9), 30, null));
        repo.Insert(TestWalks.Create(At(day, 10), 3000, 30, 2400, 120));
        repo.Insert(TestWalks.Create(At(day.AddDays(-3), 10), 1000, 10, 800, 40));

        TestWalks.All(repo).Should().HaveCount(2);
        TestWalks.Remove(repo).Should().Be(2);

        repo.GetWalks(DateTimeOffset.MinValue, DateTimeOffset.MaxValue).Select(w => w.PadAddress)
            .Should().BeEquivalentTo(new ulong?[] { Pad, null });
        TestWalks.All(repo).Should().BeEmpty();
    });

    [Fact]
    public void A_pad_never_continues_from_a_test_walk() => UiThread.Run(() =>
    {
        var repo = UiThread.NewTracker([UiThread.Urtm028]).Repository;
        var day = new DateOnly(2026, 12, 14);
        repo.Insert(Real(At(day, 8), 30, Pad));
        repo.Insert(TestWalks.Create(At(day, 9, 30), 3000, 30, 2400, 120));

        repo.GetLastEndedWalk(Pad)!.PadAddress.Should().Be(Pad);
    });

    [Fact]
    public void Past_days_get_one_to_three_walks_around_the_goal()
    {
        var today = new DateOnly(2026, 12, 15);

        var walks = TestWalks.ForPastDays(today, 14, 6000, new Random(1), TimeZoneInfo.Local);

        var days = walks.GroupBy(w => DateOnly.FromDateTime(w.StartedAt.ToLocalTime().DateTime)).ToList();
        days.Select(d => d.Key).Should().BeEquivalentTo(Enumerable.Range(1, 14).Select(i => today.AddDays(-i)));
        foreach (var day in days)
        {
            day.Should().HaveCountGreaterThanOrEqualTo(1).And.HaveCountLessThanOrEqualTo(3);
            day.Sum(w => w.Steps).Should().BeInRange(2400, 8400);
            var ordered = day.OrderBy(w => w.StartedAt).ToList();
            for (var i = 1; i < ordered.Count; i++)
                ordered[i].StartedAt.Should().BeOnOrAfter(ordered[i - 1].EndedAt!.Value);
        }
        foreach (var walk in walks)
        {
            var start = TimeOnly.FromDateTime(walk.StartedAt.ToLocalTime().DateTime);
            start.Should().BeOnOrAfter(new TimeOnly(9, 0)).And.BeBefore(new TimeOnly(17, 0));
            walk.PadAddress.Should().Be(TestWalks.Marker);
            walk.EndedAt.Should().NotBeNull();
            (walk.ElapsedSec / 60.0).Should().BeApproximately(walk.Steps / 100.0, 1);
            walk.DistanceM.Should().BeApproximately(walk.Steps * 0.8, 1);
            walk.Kcal.Should().BeApproximately(walk.Steps * 0.04, 1);
        }
    }
}
#endif
