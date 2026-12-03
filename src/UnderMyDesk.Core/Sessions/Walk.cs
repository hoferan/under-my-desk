namespace UnderMyDesk.Core.Sessions;

/// <summary>
/// One walk. <see cref="Id"/> is 0 until the walk has been saved. The pad counters at this point are the walk
/// values plus <see cref="Offset"/>, the pad's counters when the walk started (zero unless the walk continued a pad
/// session whose earlier part was already saved as a walk). <see cref="PadAddress"/> is null for walks saved before
/// the app recorded the pad.
/// </summary>
public sealed record Walk(
    long Id,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    int ElapsedSec,
    double DistanceM,
    int Steps,
    double Kcal,
    DateTimeOffset? LastActiveAt = null,
    PadCounters Offset = default,
    WalkEndReason? EndReason = null,
    ulong? PadAddress = null)
{
    /// <summary>The pad's own counters for the walk's latest values.</summary>
    public PadCounters RawCounters => new(
        ElapsedSec + Offset.ElapsedSec, DistanceM + Offset.DistanceM, Steps + Offset.Steps, Kcal + Offset.Kcal);
}
