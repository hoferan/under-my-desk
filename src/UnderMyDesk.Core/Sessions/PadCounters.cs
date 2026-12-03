namespace UnderMyDesk.Core.Sessions;

/// <summary>Counters as the pad reports them.</summary>
public readonly record struct PadCounters(int ElapsedSec, double DistanceM, int Steps, double Kcal)
{
    public static readonly PadCounters Zero = default;
}
