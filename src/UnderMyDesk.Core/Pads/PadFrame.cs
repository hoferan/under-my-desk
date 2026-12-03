namespace UnderMyDesk.Core.Pads;

/// <summary>
/// One status reading in canonical metric units, whatever protocol it came from. Counters are null when the pad
/// sent only a status, as FFF0 pads do while idle or counting down.
/// </summary>
public sealed record PadFrame(
    PadStatus Status,
    double? SpeedKmh,
    int? ElapsedSec,
    double? DistanceM,
    double? Kcal,
    int? Steps)
{
    public bool HasCounters => ElapsedSec is not null;
}
