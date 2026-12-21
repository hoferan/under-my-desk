using UnderMyDesk.Core.Units;

namespace UnderMyDesk.Core.Pads;

/// <summary>
/// The arithmetic of a pad's console unit, for protocols whose speed and distance follow it
/// (<see cref="IPadProtocol.UsesConsoleUnit"/>).
/// </summary>
public static class ConsoleUnits
{
    /// <summary>1 for km, 1.609344 for miles.</summary>
    public static double KmPer(DistanceUnit unit) => unit == DistanceUnit.Mile ? UnitPrefs.MetresPerMile / 1000 : 1;

    /// <summary>
    /// What to multiply a speed or distance by that was read with the console in <paramref name="from"/>, to get the
    /// value read in <paramref name="to"/>.
    /// </summary>
    public static double Factor(DistanceUnit from, DistanceUnit to) => KmPer(to) / KmPer(from);
}
