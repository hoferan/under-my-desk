using UnderMyDesk.Core.Pads;

namespace UnderMyDesk.Core.Sessions;

/// <summary>Turns decoded pad frames into walks. Call <see cref="OnTick"/> every second.</summary>
public sealed class SessionTracker
{
    public static readonly TimeSpan PauseEndsWalkAfter = TimeSpan.FromMinutes(10);

    private const int SampleIntervalSec = 10;
    // Distances are rebuilt as walk value + offset, which can be off by rounding; real steps are 16 m (0.01 mi).
    private const double DistanceTolerance = 0.001;

    private readonly IClock _clock;

    private PadCounters? _lastCounters;
    // Counters of a walk that ended by timeout. The pad keeps them and may continue from there.
    private PadCounters? _baseline;
    private DateTimeOffset _lastRunningAt;
    private DateTimeOffset _lastFrameAt;
    // Legacy rows without LastActiveAt only: set while a walk loaded from the database has seen no counters frame
    // yet. Its reconstructed last-running time can be long past, so the pause timeout counts from here.
    private DateTimeOffset? _resumedAt;
    // Set while a walk loaded from the database has seen no counters frame yet.
    private bool _awaitingFirstFrame;
    // An open walk from the database that timed out while the app was closed; ended on the first frame or tick.
    private Walk? _staleWalk;

    /// <param name="openWalkFromDb">The newest walk without an end. Resumed, or ended if it has been idle too long.</param>
    /// <param name="lastEndedWalk">The newest ended walk. If it ended by timeout, its counters become the baseline.</param>
    public SessionTracker(IClock clock, Walk? openWalkFromDb, Walk? lastEndedWalk = null)
    {
        _clock = clock;
        if (openWalkFromDb is null)
        {
            if (lastEndedWalk is { EndReason: WalkEndReason.Timeout })
                _baseline = _lastCounters = lastEndedWalk.RawCounters;
            return;
        }

        var open = openWalkFromDb;
        _lastCounters = open.RawCounters;
        if (open.LastActiveAt is { } lastActive)
        {
            if (clock.Now - lastActive >= PauseEndsWalkAfter)
            {
                _staleWalk = open with { EndedAt = lastActive, EndReason = WalkEndReason.Timeout };
                _baseline = open.RawCounters;
                return;
            }
            Current = open;
            _baseline = open.Offset == PadCounters.Zero ? null : open.Offset;
            _lastRunningAt = lastActive;
            _lastFrameAt = lastActive;
            _awaitingFirstFrame = true;
            return;
        }

        // Legacy row: no activity time stored, so the pause timeout runs from now until the first frame.
        Current = open;
        _baseline = open.Offset == PadCounters.Zero ? null : open.Offset;
        _lastRunningAt = open.StartedAt + TimeSpan.FromSeconds(open.ElapsedSec);
        _lastFrameAt = _lastRunningAt;
        _resumedAt = clock.Now;
        _awaitingFirstFrame = true;
    }

    public event Action<Walk>? WalkStarted;
    public event Action<Walk, PadFrame>? WalkUpdated;
    public event Action<Sample>? SampleDue;
    public event Action<Walk>? WalkEnded;

    public Walk? Current { get; private set; }
    public PadFrame? LastFrame { get; private set; }

    /// <summary>Hands the database id back after the walk was saved, typically from inside WalkStarted.</summary>
    public void AssignId(long id)
    {
        if (Current is not null) Current = Current with { Id = id };
    }

    /// <summary>
    /// Multiplies every distance the tracker keeps by <paramref name="factor"/>: the open walk, its offset and the
    /// baseline. Call it when the pad's frames change unit, or the smaller counters of the next frame would look like
    /// a reset of the pad.
    /// </summary>
    public void ScaleDistances(double factor)
    {
        Current = Current is null ? null : Scale(Current, factor);
        _staleWalk = _staleWalk is null ? null : Scale(_staleWalk, factor);
        _baseline = _baseline is { } baseline ? baseline with { DistanceM = baseline.DistanceM * factor } : null;
        _lastCounters = _lastCounters is { } last ? last with { DistanceM = last.DistanceM * factor } : null;
    }

    private static Walk Scale(Walk walk, double factor) => walk with
    {
        DistanceM = walk.DistanceM * factor,
        Offset = walk.Offset with { DistanceM = walk.Offset.DistanceM * factor },
    };

    public void OnFrame(PadFrame frame)
    {
        EndStaleWalk();
        LastFrame = frame;
        var now = _clock.Now;

        // Unknown status bytes are not trusted for counters.
        if (!frame.HasCounters || frame.Status == PadStatus.Unknown)
        {
            if (frame.Status == PadStatus.Stopped) EndByStop(now);
            return;
        }

        var pad = new PadCounters(frame.ElapsedSec!.Value, frame.DistanceM ?? 0, frame.Steps ?? 0, frame.Kcal ?? 0);
        _lastCounters = pad;
        var firstFrameOfResumedWalk = _awaitingFirstFrame;
        var legacyResume = _resumedAt is not null;
        _awaitingFirstFrame = false;
        _resumedAt = null;

        // Counters below the baseline or below the current walk mean the pad reset them.
        var belowBaseline = _baseline is { } baseline && IsBelow(pad, baseline);
        if (Current is not null && (belowBaseline || IsBelow(pad, Current.RawCounters)))
        {
            End(_lastFrameAt, WalkEndReason.Reset);
            _baseline = null;
        }
        if (belowBaseline) _baseline = null;

        if (Current is null)
        {
            if (!ShouldStart(frame, pad)) return;
            Start(pad, now);
        }
        else
        {
            // Counters that continue a resumed walk show the pad was in use just now, whatever its status: always for
            // a legacy row, otherwise when the pad's time moved on since the last save.
            if (firstFrameOfResumedWalk && (legacyResume || pad.ElapsedSec > Current.RawCounters.ElapsedSec))
                MarkActive(now);
            Update(frame, pad, now);
        }

        _lastFrameAt = now;
        if (frame.Status == PadStatus.Stopped) EndByStop(now);
    }

    public void OnTick()
    {
        EndStaleWalk();
        if (Current is null) return;
        if (_clock.Now - (_resumedAt ?? _lastRunningAt) < PauseEndsWalkAfter) return;

        _baseline = _lastCounters;
        End(_lastRunningAt, WalkEndReason.Timeout);
    }

    private void EndStaleWalk()
    {
        if (_staleWalk is not { } stale) return;
        _staleWalk = null;
        WalkEnded?.Invoke(stale);
    }

    private static bool IsBelow(PadCounters pad, PadCounters reference) =>
        pad.ElapsedSec < reference.ElapsedSec
        || pad.Steps < reference.Steps
        || pad.DistanceM < reference.DistanceM - DistanceTolerance;

    // After a timeout end, steps or distance above the baseline were walked while no frames came in, for example
    // while the PC slept. They become a walk even if the pad has stopped since, which then ends right away.
    private bool ShouldStart(PadFrame frame, PadCounters pad)
    {
        if (_baseline is { } baseline)
        {
            return frame.Status == PadStatus.Running
                ? pad.ElapsedSec > baseline.ElapsedSec
                : frame.Status is PadStatus.Pausing or PadStatus.Paused or PadStatus.Stopped && HasWalked(pad, baseline);
        }

        return frame.Status is PadStatus.Running or PadStatus.Pausing or PadStatus.Paused;
    }

    // The pad's clock may run on while it is paused, so only steps and distance count.
    private static bool HasWalked(PadCounters pad, PadCounters reference) =>
        pad.Steps > reference.Steps || pad.DistanceM > reference.DistanceM + DistanceTolerance;

    private void Start(PadCounters pad, DateTimeOffset now)
    {
        var rel = Relative(pad);
        Current = new Walk(0, now - TimeSpan.FromSeconds(rel.ElapsedSec), null, rel.ElapsedSec, rel.DistanceM, rel.Steps,
            rel.Kcal, Offset: _baseline ?? PadCounters.Zero);
        MarkActive(now);
        WalkStarted?.Invoke(Current);
    }

    private void Update(PadFrame frame, PadCounters pad, DateTimeOffset now)
    {
        var rel = Relative(pad);
        var previousSec = Current!.ElapsedSec;
        Current = Current with { ElapsedSec = rel.ElapsedSec, DistanceM = rel.DistanceM, Steps = rel.Steps, Kcal = rel.Kcal };
        if (frame.Status is PadStatus.Running or PadStatus.Countdown) MarkActive(now);

        WalkUpdated?.Invoke(Current, frame);
        if (previousSec / SampleIntervalSec < rel.ElapsedSec / SampleIntervalSec)
            SampleDue?.Invoke(new Sample(now, frame.SpeedKmh ?? 0, rel.ElapsedSec, rel.DistanceM, rel.Steps, rel.Kcal));
    }

    private void MarkActive(DateTimeOffset at)
    {
        _lastRunningAt = at;
        if (Current is not null) Current = Current with { LastActiveAt = at };
    }

    private void EndByStop(DateTimeOffset now)
    {
        _baseline = null;
        if (Current is not null) End(now, WalkEndReason.Stopped);
    }

    private void End(DateTimeOffset endedAt, WalkEndReason reason)
    {
        var ended = Current! with { EndedAt = endedAt, EndReason = reason };
        Current = null;
        _resumedAt = null;
        _awaitingFirstFrame = false;
        WalkEnded?.Invoke(ended);
    }

    // Walk values for the given pad counters; never negative.
    private PadCounters Relative(PadCounters pad)
    {
        var offset = Current?.Offset ?? _baseline ?? PadCounters.Zero;
        return new PadCounters(
            Math.Max(0, pad.ElapsedSec - offset.ElapsedSec),
            Math.Max(0, pad.DistanceM - offset.DistanceM),
            Math.Max(0, pad.Steps - offset.Steps),
            Math.Max(0, pad.Kcal - offset.Kcal));
    }
}
