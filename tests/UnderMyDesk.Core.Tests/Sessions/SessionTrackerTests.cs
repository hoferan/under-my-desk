using FluentAssertions;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Sessions;

namespace UnderMyDesk.Core.Tests.Sessions;

public class SessionTrackerTests
{
    private sealed class FakeClock : IClock
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
        public void Advance(TimeSpan by) => Now += by;
    }

    private sealed class Recorder
    {
        public List<Walk> Started { get; } = new();
        public List<(Walk Walk, PadFrame Frame)> Updated { get; } = new();
        public List<Sample> Samples { get; } = new();
        public List<Walk> Ended { get; } = new();

        public Recorder(SessionTracker t)
        {
            t.WalkStarted += Started.Add;
            t.WalkUpdated += (w, f) => Updated.Add((w, f));
            t.SampleDue += Samples.Add;
            t.WalkEnded += Ended.Add;
        }
    }

    private readonly FakeClock _clock = new();

    private SessionTracker NewTracker(Walk? open = null, Walk? lastEnded = null) => new(_clock, open, lastEnded);

    private static PadFrame Frame(PadStatus status, int elapsed, int steps = 0, double distance = 0, double kcal = 0, double speed = 3.0)
        => new(status, speed, elapsed, distance, kcal, steps);

    private static PadFrame Running(int elapsed, int steps = 0, double distance = 0, double kcal = 0)
        => Frame(PadStatus.Running, elapsed, steps, distance, kcal);

    private static PadFrame Paused(int elapsed, int steps = 0, double distance = 0, double kcal = 0)
        => Frame(PadStatus.Paused, elapsed, steps, distance, kcal);

    private static readonly PadFrame IdleFrame = new(PadStatus.Idle, null, null, null, null, null);

    [Fact]
    public void First_running_frame_starts_walk_backdated_by_elapsed()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);

        tracker.OnFrame(Running(600, steps: 900, distance: 800, kcal: 30));

        rec.Started.Should().ContainSingle();
        var walk = tracker.Current!;
        walk.StartedAt.Should().Be(new DateTimeOffset(2026, 12, 3, 9, 50, 0, TimeSpan.Zero));
        walk.ElapsedSec.Should().Be(600);
        walk.Steps.Should().Be(900);
        walk.DistanceM.Should().Be(800);
        walk.Kcal.Should().Be(30);
        walk.EndedAt.Should().BeNull();
        rec.Started[0].Should().Be(walk);
    }

    [Fact]
    public void Counter_reset_ends_walk_and_starts_new()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(100, steps: 150));
        _clock.Advance(TimeSpan.FromSeconds(5));
        tracker.OnFrame(Running(105, steps: 160));
        var lastFrameAt = _clock.Now;
        _clock.Advance(TimeSpan.FromSeconds(30));

        tracker.OnFrame(Running(2, steps: 3));

        rec.Ended.Should().ContainSingle();
        rec.Ended[0].EndedAt.Should().Be(lastFrameAt);
        rec.Ended[0].ElapsedSec.Should().Be(105);
        rec.Started.Should().HaveCount(2);
        tracker.Current!.ElapsedSec.Should().Be(2);
        tracker.Current.Steps.Should().Be(3);
        tracker.Current.StartedAt.Should().Be(_clock.Now - TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Stopped_status_ends_walk_with_final_values()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(100, steps: 150, distance: 120, kcal: 5));
        _clock.Advance(TimeSpan.FromSeconds(3));

        tracker.OnFrame(Frame(PadStatus.Stopped, 103, steps: 155, distance: 125, kcal: 5.5));

        tracker.Current.Should().BeNull();
        rec.Ended.Should().ContainSingle();
        var ended = rec.Ended[0];
        ended.EndedAt.Should().Be(_clock.Now);
        ended.ElapsedSec.Should().Be(103);
        ended.Steps.Should().Be(155);
        ended.DistanceM.Should().Be(125);
        ended.Kcal.Should().Be(5.5);
    }

    [Fact]
    public void Pause_under_10_min_keeps_one_walk()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(100));
        tracker.OnFrame(Paused(100));

        _clock.Advance(TimeSpan.FromMinutes(9) + TimeSpan.FromSeconds(59));
        tracker.OnTick();
        tracker.OnFrame(Running(102));

        rec.Ended.Should().BeEmpty();
        rec.Started.Should().ContainSingle();
        tracker.Current!.ElapsedSec.Should().Be(102);
    }

    [Fact]
    public void Pause_of_10_min_ends_walk_at_pause_start()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(100));
        var lastRunningAt = _clock.Now;

        for (var i = 0; i < 600; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            tracker.OnFrame(Paused(100));
            tracker.OnTick();
        }

        rec.Ended.Should().ContainSingle();
        rec.Ended[0].EndedAt.Should().Be(lastRunningAt);
        tracker.Current.Should().BeNull();
    }

    [Fact]
    public void Silence_for_10_min_ends_walk_at_last_frame()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(100));
        var lastFrameAt = _clock.Now;

        _clock.Advance(SessionTracker.PauseEndsWalkAfter - TimeSpan.FromSeconds(1));
        tracker.OnTick();
        rec.Ended.Should().BeEmpty();

        _clock.Advance(TimeSpan.FromSeconds(1));
        tracker.OnTick();

        rec.Ended.Should().ContainSingle();
        rec.Ended[0].EndedAt.Should().Be(lastFrameAt);
    }

    [Fact]
    public void Resume_open_walk_when_counters_continue()
    {
        var open = new Walk(7, _clock.Now - TimeSpan.FromSeconds(500), null, 500, 400, 700, 20);
        var tracker = NewTracker(open);
        var rec = new Recorder(tracker);

        tracker.OnFrame(Running(520, steps: 730, distance: 420, kcal: 21));

        rec.Started.Should().BeEmpty();
        rec.Updated.Should().ContainSingle();
        rec.Updated[0].Walk.Id.Should().Be(7);
        rec.Updated[0].Walk.StartedAt.Should().Be(open.StartedAt);
        rec.Updated[0].Walk.ElapsedSec.Should().Be(520);
        rec.Ended.Should().BeEmpty();
    }

    [Fact]
    public void Open_walk_with_lower_counters_is_ended_and_new_started()
    {
        var open = new Walk(7, _clock.Now - TimeSpan.FromSeconds(500), null, 500, 400, 700, 20);
        var tracker = NewTracker(open);
        var rec = new Recorder(tracker);

        tracker.OnFrame(Running(5, steps: 8));

        rec.Ended.Should().ContainSingle();
        rec.Ended[0].Id.Should().Be(7);
        rec.Ended[0].EndedAt.Should().Be(open.StartedAt + TimeSpan.FromSeconds(500));
        rec.Started.Should().ContainSingle();
        tracker.Current!.Id.Should().Be(0);
        tracker.Current.ElapsedSec.Should().Be(5);
    }

    [Fact]
    public void Sample_due_every_10_seconds_of_walk_time()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);

        for (var s = 1; s <= 35; s++)
        {
            tracker.OnFrame(Running(s, steps: s * 2));
            _clock.Advance(TimeSpan.FromSeconds(1));
        }

        rec.Samples.Select(x => x.ElapsedSec).Should().Equal(10, 20, 30);
        rec.Samples[0].Steps.Should().Be(20);
        rec.Samples[0].SpeedKmh.Should().Be(3.0);
        rec.Samples[0].At.Should().Be(new DateTimeOffset(2026, 12, 3, 10, 0, 9, TimeSpan.Zero));
    }

    [Fact]
    public void Idle_frames_without_counters_never_start_a_walk()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);

        tracker.OnFrame(IdleFrame);
        tracker.OnFrame(new PadFrame(PadStatus.Countdown, null, null, null, null, null));

        rec.Started.Should().BeEmpty();
        tracker.Current.Should().BeNull();
        tracker.LastFrame!.Status.Should().Be(PadStatus.Countdown);
    }

    [Fact]
    public void Idle_status_frame_with_counters_does_not_start_a_walk()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);

        tracker.OnFrame(Frame(PadStatus.Idle, 50));

        rec.Started.Should().BeEmpty();
    }

    [Fact]
    public void Walk_started_from_a_paused_frame_ends_10_min_after_that_frame()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Paused(300));
        var startFrameAt = _clock.Now;

        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();

        rec.Ended.Should().ContainSingle();
        rec.Ended[0].EndedAt.Should().Be(startFrameAt);
    }

    [Fact]
    public void Resumed_walk_is_not_ended_by_ticks_before_first_frame()
    {
        var open = new Walk(7, _clock.Now - TimeSpan.FromMinutes(30), null, 500, 400, 700, 20);
        var tracker = NewTracker(open);
        var rec = new Recorder(tracker);

        for (var i = 0; i < 9 * 60; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            tracker.OnTick();
        }
        rec.Ended.Should().BeEmpty();

        tracker.OnFrame(Paused(500, steps: 700, distance: 400, kcal: 20));

        rec.Started.Should().BeEmpty();
        rec.Updated.Should().ContainSingle();
        rec.Updated[0].Walk.Id.Should().Be(7);
        tracker.Current!.Id.Should().Be(7);
    }

    [Fact]
    public void Resumed_walk_without_frames_ends_10_min_after_start_at_reconstructed_time()
    {
        var startedAt = _clock.Now - TimeSpan.FromMinutes(30);
        var open = new Walk(7, startedAt, null, 500, 400, 700, 20);
        var tracker = NewTracker(open);
        var rec = new Recorder(tracker);

        _clock.Advance(SessionTracker.PauseEndsWalkAfter - TimeSpan.FromSeconds(1));
        tracker.OnTick();
        rec.Ended.Should().BeEmpty();

        _clock.Advance(TimeSpan.FromSeconds(1));
        tracker.OnTick();

        rec.Ended.Should().ContainSingle();
        rec.Ended[0].Id.Should().Be(7);
        rec.Ended[0].EndedAt.Should().Be(startedAt + TimeSpan.FromSeconds(500));
        tracker.Current.Should().BeNull();
    }

    [Fact]
    public void Resumed_walk_ended_without_frames_sets_baseline_to_stored_counters()
    {
        var open = new Walk(7, _clock.Now - TimeSpan.FromMinutes(30), null, 500, 400, 700, 20);
        var tracker = NewTracker(open);
        var rec = new Recorder(tracker);
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();

        tracker.OnFrame(Paused(500, steps: 700, distance: 400, kcal: 20));
        rec.Started.Should().BeEmpty();
        tracker.OnFrame(Running(510, steps: 715, distance: 410, kcal: 21));

        rec.Started.Should().ContainSingle();
        tracker.Current!.ElapsedSec.Should().Be(10);
        tracker.Current.Steps.Should().Be(15);
    }

    [Fact]
    public void Paused_frame_continuing_resumed_walk_counts_as_activity()
    {
        var open = new Walk(7, _clock.Now - TimeSpan.FromMinutes(30), null, 500, 400, 700, 20);
        var tracker = NewTracker(open);
        var rec = new Recorder(tracker);
        _clock.Advance(TimeSpan.FromMinutes(5));
        tracker.OnFrame(Paused(500, steps: 700, distance: 400, kcal: 20));
        var frameAt = _clock.Now;

        _clock.Advance(SessionTracker.PauseEndsWalkAfter - TimeSpan.FromSeconds(1));
        tracker.OnTick();
        rec.Ended.Should().BeEmpty();

        _clock.Advance(TimeSpan.FromSeconds(1));
        tracker.OnTick();

        rec.Ended.Should().ContainSingle();
        rec.Ended[0].EndedAt.Should().Be(frameAt);
    }

    [Fact]
    public void AssignId_inside_WalkStarted_is_carried_by_later_events()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.WalkStarted += _ => tracker.AssignId(42);

        tracker.OnFrame(Running(10));
        _clock.Advance(TimeSpan.FromSeconds(1));
        tracker.OnFrame(Running(11));
        _clock.Advance(TimeSpan.FromSeconds(1));
        tracker.OnFrame(Frame(PadStatus.Stopped, 12));

        tracker.Current.Should().BeNull();
        rec.Updated.Should().HaveCount(2);
        rec.Updated[0].Walk.Id.Should().Be(42);
        rec.Ended.Single().Id.Should().Be(42);
    }

    [Fact]
    public void AssignId_without_current_walk_is_a_no_op()
    {
        var tracker = NewTracker();

        var act = () => tracker.AssignId(5);

        act.Should().NotThrow();
        tracker.Current.Should().BeNull();
    }

    [Fact]
    public void Paused_frames_after_timeout_end_do_not_start_new_walk()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(100, steps: 150, distance: 120, kcal: 5));
        _clock.Advance(TimeSpan.FromSeconds(1));
        tracker.OnFrame(Paused(101, steps: 151, distance: 121, kcal: 5));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();
        rec.Ended.Should().ContainSingle();

        for (var i = 0; i < 5; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            tracker.OnFrame(Paused(101, steps: 151, distance: 121, kcal: 5));
            tracker.OnTick();
        }

        rec.Started.Should().ContainSingle();
        rec.Ended.Should().ContainSingle();
        tracker.Current.Should().BeNull();
    }

    [Fact]
    public void Resume_after_timeout_end_starts_new_walk_with_delta_values()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(100, steps: 150, distance: 120, kcal: 5));
        _clock.Advance(TimeSpan.FromSeconds(1));
        tracker.OnFrame(Paused(101, steps: 151, distance: 121, kcal: 5));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();

        _clock.Advance(TimeSpan.FromMinutes(1));
        tracker.OnFrame(Running(105, steps: 160, distance: 130, kcal: 6));

        rec.Started.Should().HaveCount(2);
        var walk = tracker.Current!;
        walk.ElapsedSec.Should().Be(4);
        walk.Steps.Should().Be(9);
        walk.DistanceM.Should().BeApproximately(9, 1e-9);
        walk.Kcal.Should().BeApproximately(1, 1e-9);
        walk.StartedAt.Should().Be(_clock.Now - TimeSpan.FromSeconds(4));

        _clock.Advance(TimeSpan.FromSeconds(10));
        tracker.OnFrame(Running(115, steps: 180, distance: 150, kcal: 7));
        tracker.Current!.ElapsedSec.Should().Be(14);
        tracker.Current.Steps.Should().Be(29);
        rec.Samples.Should().ContainSingle();
        rec.Samples[0].ElapsedSec.Should().Be(14);
    }

    [Fact]
    public void Counters_below_baseline_clear_it_and_are_handled_normally()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(100, steps: 150));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();

        _clock.Advance(TimeSpan.FromSeconds(1));
        tracker.OnFrame(Running(3, steps: 4));

        rec.Started.Should().HaveCount(2);
        tracker.Current!.ElapsedSec.Should().Be(3);
        tracker.Current.Steps.Should().Be(4);
    }

    [Fact]
    public void Stopped_frame_without_counters_ends_walk_now()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(100, steps: 150));
        _clock.Advance(TimeSpan.FromSeconds(4));

        tracker.OnFrame(new PadFrame(PadStatus.Stopped, null, null, null, null, null));

        tracker.Current.Should().BeNull();
        rec.Ended.Should().ContainSingle();
        rec.Ended[0].EndedAt.Should().Be(_clock.Now);
        rec.Ended[0].ElapsedSec.Should().Be(100);
        rec.Updated.Should().BeEmpty();
    }

    [Fact]
    public void Pad_reset_during_delta_walk_ends_it_and_starts_new_walk_with_raw_values()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(100, steps: 150));
        _clock.Advance(TimeSpan.FromSeconds(1));
        tracker.OnFrame(Paused(101, steps: 151));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();
        _clock.Advance(TimeSpan.FromSeconds(10));
        tracker.OnFrame(Running(105, steps: 160));
        var lastFrameAt = _clock.Now;
        tracker.Current!.ElapsedSec.Should().Be(4);
        _clock.Advance(TimeSpan.FromSeconds(20));

        tracker.OnFrame(Running(10, steps: 12));

        rec.Ended.Should().HaveCount(2);
        rec.Ended[1].ElapsedSec.Should().Be(4);
        rec.Ended[1].EndedAt.Should().Be(lastFrameAt);
        rec.Started.Should().HaveCount(3);
        tracker.Current!.ElapsedSec.Should().Be(10);
        tracker.Current.Steps.Should().Be(12);
        tracker.Current.StartedAt.Should().Be(_clock.Now - TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void Stopped_walk_leaves_no_baseline()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(100, steps: 150));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();
        _clock.Advance(TimeSpan.FromSeconds(1));
        tracker.OnFrame(Running(105, steps: 160));
        tracker.OnFrame(Frame(PadStatus.Stopped, 106, steps: 162));

        tracker.OnFrame(Running(107, steps: 165));

        rec.Started.Should().HaveCount(3);
        tracker.Current!.ElapsedSec.Should().Be(107);
        tracker.Current.Steps.Should().Be(165);
    }

    [Fact]
    public void Ended_walks_carry_their_end_reason()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(100, steps: 150));
        tracker.OnFrame(Frame(PadStatus.Stopped, 101, steps: 151));
        tracker.OnFrame(Running(10, steps: 12));
        tracker.OnFrame(Running(5, steps: 6));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();

        rec.Ended.Select(w => w.EndReason).Should().Equal(WalkEndReason.Stopped, WalkEndReason.Reset, WalkEndReason.Timeout);
    }

    [Fact]
    public void LastActiveAt_follows_running_frames_only()
    {
        var tracker = NewTracker();
        tracker.OnFrame(Running(100));
        var runningAt = _clock.Now;
        tracker.Current!.LastActiveAt.Should().Be(runningAt);

        _clock.Advance(TimeSpan.FromSeconds(5));
        tracker.OnFrame(Paused(101));
        tracker.Current!.LastActiveAt.Should().Be(runningAt);

        _clock.Advance(TimeSpan.FromSeconds(5));
        tracker.OnFrame(Running(102));
        tracker.Current!.LastActiveAt.Should().Be(_clock.Now);
    }

    [Fact]
    public void Walk_after_timeout_end_records_the_baseline_as_offset()
    {
        var tracker = NewTracker();
        tracker.OnFrame(Running(100, steps: 150, distance: 120, kcal: 5));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();

        tracker.OnFrame(Running(105, steps: 160, distance: 130, kcal: 6));

        tracker.Current!.Offset.Should().Be(new PadCounters(100, 120, 150, 5));
        tracker.Current.RawCounters.Should().Be(new PadCounters(105, 130, 160, 6));
    }

    // A pad read as miles, then switched to km: without scaling, the smaller km counters look like a reset.
    [Fact]
    public void ScaleDistances_keeps_the_open_walk_going_when_the_frames_change_unit()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(600, steps: 700, distance: 1609.344));

        tracker.ScaleDistances(1 / 1.609344);
        tracker.OnFrame(Running(601, steps: 702, distance: 1001));

        rec.Ended.Should().BeEmpty();
        rec.Started.Should().ContainSingle();
        tracker.Current!.DistanceM.Should().BeApproximately(1001, 0.001);
        tracker.Current.ElapsedSec.Should().Be(601);
        tracker.Current.Steps.Should().Be(702);
    }

    [Fact]
    public void ScaleDistances_scales_the_offset_of_a_walk_after_a_timeout()
    {
        var tracker = NewTracker();
        tracker.OnFrame(Running(100, steps: 150, distance: 160.9344, kcal: 5));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();
        tracker.OnFrame(Running(105, steps: 160, distance: 177.02784, kcal: 6));

        tracker.ScaleDistances(1 / 1.609344);

        tracker.Current!.Offset.DistanceM.Should().BeApproximately(100, 0.001);
        tracker.Current.DistanceM.Should().BeApproximately(10, 0.001);
        tracker.Current.Offset.Steps.Should().Be(150);
    }

    [Fact]
    public void ScaleDistances_scales_the_baseline_so_the_pad_can_continue_from_it()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(100, steps: 150, distance: 160.9344, kcal: 5));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();

        tracker.ScaleDistances(1 / 1.609344);
        tracker.OnFrame(Running(105, steps: 160, distance: 110, kcal: 6));

        var offset = tracker.Current!.Offset;
        (offset.ElapsedSec, offset.Steps, offset.Kcal).Should().Be((100, 150, 5));
        offset.DistanceM.Should().BeApproximately(100, 0.001);
        tracker.Current.DistanceM.Should().BeApproximately(10, 0.001, "the walk continues from the baseline");
        tracker.Current.ElapsedSec.Should().Be(5);
        rec.Ended.Should().ContainSingle("only the walk that timed out");
    }

    [Fact]
    public void ScaleDistances_without_a_walk_or_baseline_does_nothing()
    {
        var tracker = NewTracker();

        tracker.ScaleDistances(2);
        tracker.OnFrame(Running(10, steps: 10, distance: 8));

        tracker.Current!.DistanceM.Should().Be(8);
    }

    [Fact]
    public void Restart_after_timeout_end_with_pad_still_paused_starts_no_walk()
    {
        var endedAt = _clock.Now - TimeSpan.FromMinutes(15);
        var last = new Walk(5, endedAt - TimeSpan.FromMinutes(30), endedAt, 1800, 1800, 3000, 90,
            LastActiveAt: endedAt, EndReason: WalkEndReason.Timeout);
        var tracker = NewTracker(lastEnded: last);
        var rec = new Recorder(tracker);

        tracker.OnFrame(Paused(1800, steps: 3000, distance: 1800, kcal: 90));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();

        rec.Started.Should().BeEmpty();
        rec.Ended.Should().BeEmpty();

        tracker.OnFrame(Running(1810, steps: 3015, distance: 1810, kcal: 90.5));

        rec.Started.Should().ContainSingle();
        tracker.Current!.ElapsedSec.Should().Be(10);
        tracker.Current.Steps.Should().Be(15);
        tracker.Current.Offset.Should().Be(new PadCounters(1800, 1800, 3000, 90));
    }

    // The pad kept counting while the app was away, then stopped. Assumes it keeps its counters while stopped.
    [Fact]
    public void Gap_after_timeout_end_with_stopped_pad_is_saved_as_a_walk()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(600, steps: 900, distance: 500, kcal: 25));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();
        _clock.Advance(TimeSpan.FromMinutes(25));

        tracker.OnFrame(Frame(PadStatus.Stopped, 1800, steps: 2700, distance: 1500, kcal: 75));

        rec.Started.Should().HaveCount(2);
        rec.Ended.Should().HaveCount(2);
        var gap = rec.Ended[1];
        gap.EndReason.Should().Be(WalkEndReason.Stopped);
        gap.EndedAt.Should().Be(_clock.Now);
        gap.StartedAt.Should().Be(_clock.Now - TimeSpan.FromSeconds(1200));
        gap.ElapsedSec.Should().Be(1200);
        gap.Steps.Should().Be(1800);
        gap.DistanceM.Should().Be(1000);
        gap.Offset.Should().Be(new PadCounters(600, 500, 900, 25));
        tracker.Current.Should().BeNull();
    }

    [Fact]
    public void Gap_after_timeout_end_with_paused_pad_continues_when_it_runs_again()
    {
        var endedAt = _clock.Now - TimeSpan.FromMinutes(40);
        var last = new Walk(5, endedAt - TimeSpan.FromMinutes(10), endedAt, 600, 500, 900, 25,
            LastActiveAt: endedAt, EndReason: WalkEndReason.Timeout);
        var tracker = NewTracker(lastEnded: last);
        var rec = new Recorder(tracker);

        tracker.OnFrame(Paused(1500, steps: 2250, distance: 1250, kcal: 60));

        rec.Started.Should().ContainSingle();
        rec.Ended.Should().BeEmpty();
        tracker.Current!.ElapsedSec.Should().Be(900);
        tracker.Current.Steps.Should().Be(1350);
        tracker.Current.StartedAt.Should().Be(_clock.Now - TimeSpan.FromSeconds(900));
        tracker.Current.Offset.Should().Be(new PadCounters(600, 500, 900, 25));

        _clock.Advance(TimeSpan.FromSeconds(30));
        tracker.OnFrame(Running(1530, steps: 2300, distance: 1275, kcal: 61));

        rec.Started.Should().ContainSingle();
        rec.Ended.Should().BeEmpty();
        tracker.Current!.ElapsedSec.Should().Be(930);
        tracker.Current.Steps.Should().Be(1400);
    }

    [Fact]
    public void Stopped_pad_that_repeats_the_timed_out_counters_creates_no_walk()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(600, steps: 900, distance: 500, kcal: 25));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();

        for (var i = 0; i < 5; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            tracker.OnFrame(Frame(PadStatus.Stopped, 600, steps: 900, distance: 500, kcal: 25));
            tracker.OnFrame(Paused(600, steps: 900, distance: 500, kcal: 25));
        }

        rec.Started.Should().ContainSingle();
        rec.Ended.Should().ContainSingle();
        tracker.Current.Should().BeNull();
    }

    [Fact]
    public void Paused_pad_whose_clock_ran_on_without_steps_creates_no_walk()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(600, steps: 900, distance: 500, kcal: 25));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();
        _clock.Advance(TimeSpan.FromMinutes(1));

        tracker.OnFrame(Paused(660, steps: 900, distance: 500, kcal: 25));

        rec.Started.Should().ContainSingle();
        tracker.Current.Should().BeNull();
    }

    [Fact]
    public void Stopped_pad_with_counters_below_the_timed_out_ones_is_a_reset()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(600, steps: 900, distance: 500, kcal: 25));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();
        _clock.Advance(TimeSpan.FromMinutes(20));

        tracker.OnFrame(Frame(PadStatus.Stopped, 120, steps: 180, distance: 100, kcal: 5));

        rec.Started.Should().ContainSingle();
        rec.Ended.Should().ContainSingle();

        _clock.Advance(TimeSpan.FromSeconds(5));
        tracker.OnFrame(Running(5, steps: 8, distance: 4));

        rec.Started.Should().HaveCount(2);
        tracker.Current!.Offset.Should().Be(PadCounters.Zero);
        tracker.Current.Steps.Should().Be(8);
    }

    [Fact]
    public void Restart_after_stopped_end_has_no_baseline()
    {
        var endedAt = _clock.Now - TimeSpan.FromMinutes(15);
        var last = new Walk(5, endedAt - TimeSpan.FromMinutes(30), endedAt, 1800, 1800, 3000, 90,
            LastActiveAt: endedAt, EndReason: WalkEndReason.Stopped);
        var tracker = NewTracker(lastEnded: last);

        tracker.OnFrame(Running(20, steps: 30));

        tracker.Current!.ElapsedSec.Should().Be(20);
        tracker.Current.Offset.Should().Be(PadCounters.Zero);
    }

    [Fact]
    public void Restart_with_stale_open_walk_ends_it_at_last_activity()
    {
        var lastActive = _clock.Now - TimeSpan.FromMinutes(30);
        var open = new Walk(7, lastActive - TimeSpan.FromMinutes(20), null, 1200, 1000, 1600, 50, LastActiveAt: lastActive);
        var tracker = NewTracker(open);
        var rec = new Recorder(tracker);
        tracker.Current.Should().BeNull();

        tracker.OnTick();

        rec.Ended.Should().ContainSingle();
        rec.Ended[0].Should().Be(open with { EndedAt = lastActive, EndReason = WalkEndReason.Timeout });

        _clock.Advance(TimeSpan.FromSeconds(1));
        tracker.OnFrame(Running(1260, steps: 1700, distance: 1050, kcal: 52));

        rec.Started.Should().ContainSingle();
        rec.Ended.Should().ContainSingle();
        tracker.Current!.Id.Should().Be(0);
        tracker.Current.ElapsedSec.Should().Be(60);
        tracker.Current.Steps.Should().Be(100);
        tracker.Current.DistanceM.Should().BeApproximately(50, 1e-9);
        tracker.Current.Offset.Should().Be(new PadCounters(1200, 1000, 1600, 50));
    }

    [Fact]
    public void Open_walk_from_yesterday_is_ended_not_overwritten_by_a_new_pad_session()
    {
        var startedAt = _clock.Now.AddDays(-1);
        var open = new Walk(7, startedAt, null, 300, 250, 400, 12, LastActiveAt: startedAt.AddSeconds(300));
        var tracker = NewTracker(open);
        var events = new List<string>();
        var rec = new Recorder(tracker);
        tracker.WalkEnded += w => events.Add("ended " + w.Id);
        tracker.WalkStarted += w => events.Add("started " + w.Id);
        _clock.Advance(TimeSpan.FromMinutes(2));

        tracker.OnFrame(Running(600, steps: 900, distance: 600, kcal: 30));

        events.Should().Equal("ended 7", "started 0");
        rec.Updated.Should().BeEmpty();
        rec.Ended[0].Should().Be(open with { EndedAt = open.LastActiveAt, EndReason = WalkEndReason.Timeout });
        tracker.Current!.Id.Should().Be(0);
        tracker.Current.ElapsedSec.Should().Be(300);
        tracker.Current.Steps.Should().Be(500);
    }

    [Fact]
    public void Restart_during_delta_walk_continues_it_with_its_offset()
    {
        var open = new Walk(9, _clock.Now - TimeSpan.FromMinutes(5), null, 4, 9, 9, 1,
            LastActiveAt: _clock.Now - TimeSpan.FromMinutes(1), Offset: new PadCounters(100, 120, 150, 5));
        var tracker = NewTracker(open);
        var rec = new Recorder(tracker);
        tracker.Current.Should().Be(open);

        tracker.OnFrame(Running(110, steps: 170, distance: 135, kcal: 6.5));

        rec.Started.Should().BeEmpty();
        rec.Ended.Should().BeEmpty();
        rec.Updated.Should().ContainSingle();
        var walk = tracker.Current!;
        walk.Id.Should().Be(9);
        walk.ElapsedSec.Should().Be(10);
        walk.Steps.Should().Be(20);
        walk.DistanceM.Should().BeApproximately(15, 1e-9);
        walk.Kcal.Should().BeApproximately(1.5, 1e-9);
        walk.Offset.Should().Be(open.Offset);
    }

    [Fact]
    public void Resumed_walk_with_paused_pad_times_out_from_its_last_activity()
    {
        var lastActive = _clock.Now - TimeSpan.FromMinutes(8);
        var open = new Walk(9, lastActive - TimeSpan.FromMinutes(10), null, 600, 500, 800, 20, LastActiveAt: lastActive);
        var tracker = NewTracker(open);
        var rec = new Recorder(tracker);
        tracker.OnFrame(Paused(600, steps: 800, distance: 500, kcal: 20));

        _clock.Advance(TimeSpan.FromMinutes(2) - TimeSpan.FromSeconds(1));
        tracker.OnTick();
        rec.Ended.Should().BeEmpty();

        _clock.Advance(TimeSpan.FromSeconds(1));
        tracker.OnTick();

        rec.Ended.Should().ContainSingle();
        rec.Ended[0].EndedAt.Should().Be(lastActive);
        rec.Ended[0].EndReason.Should().Be(WalkEndReason.Timeout);
    }

    [Fact]
    public void Resumed_walk_whose_counters_moved_while_the_app_was_closed_counts_as_active()
    {
        var lastActive = _clock.Now - TimeSpan.FromMinutes(9);
        var open = new Walk(9, lastActive - TimeSpan.FromMinutes(10), null, 600, 500, 800, 20, LastActiveAt: lastActive);
        var tracker = NewTracker(open);
        var rec = new Recorder(tracker);
        tracker.OnFrame(Paused(660, steps: 900, distance: 560, kcal: 22));
        var frameAt = _clock.Now;

        _clock.Advance(TimeSpan.FromMinutes(5));
        tracker.OnTick();

        rec.Ended.Should().BeEmpty();
        tracker.Current!.LastActiveAt.Should().Be(frameAt);
        tracker.Current.ElapsedSec.Should().Be(660);
    }

    [Fact]
    public void Power_cycled_pad_with_fewer_steps_but_more_time_is_a_reset()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(40, steps: 300, distance: 40));
        tracker.OnFrame(Paused(40, steps: 300, distance: 40));
        _clock.Advance(SessionTracker.PauseEndsWalkAfter);
        tracker.OnTick();
        _clock.Advance(TimeSpan.FromMinutes(5));

        tracker.OnFrame(Running(50, steps: 60, distance: 50));

        rec.Started.Should().HaveCount(2);
        var walk = tracker.Current!;
        walk.ElapsedSec.Should().Be(50);
        walk.Steps.Should().Be(60);
        walk.DistanceM.Should().Be(50);
        walk.Offset.Should().Be(PadCounters.Zero);
    }

    [Fact]
    public void Fewer_steps_during_a_walk_end_it_as_reset_without_negative_values()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(100, steps: 150, distance: 100));
        _clock.Advance(TimeSpan.FromSeconds(30));

        tracker.OnFrame(Running(120, steps: 20, distance: 110));

        rec.Ended.Should().ContainSingle();
        rec.Ended[0].EndReason.Should().Be(WalkEndReason.Reset);
        rec.Ended[0].Steps.Should().Be(150);
        rec.Started.Should().HaveCount(2);
        tracker.Current!.Steps.Should().Be(20);
        tracker.Current.ElapsedSec.Should().Be(120);
    }

    [Fact]
    public void Unknown_status_frame_is_ignored()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);
        tracker.OnFrame(Running(600, steps: 900));

        tracker.OnFrame(Frame(PadStatus.Unknown, 0, steps: 0));
        tracker.OnFrame(Running(602, steps: 903));

        rec.Started.Should().ContainSingle();
        rec.Ended.Should().BeEmpty();
        rec.Updated.Should().ContainSingle();
        tracker.Current!.ElapsedSec.Should().Be(602);
        tracker.Current.Steps.Should().Be(903);
    }

    [Fact]
    public void Unknown_status_frame_never_starts_a_walk()
    {
        var tracker = NewTracker();
        var rec = new Recorder(tracker);

        tracker.OnFrame(Frame(PadStatus.Unknown, 50, steps: 70));

        rec.Started.Should().BeEmpty();
    }
}
