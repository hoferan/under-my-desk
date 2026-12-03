namespace UnderMyDesk.Core.Sessions;

/// <summary>
/// A belt that ran for a moment without anyone walking, for example to check that the pad works. Such a walk is not
/// kept: it would show as a row and count as a walking day.
/// </summary>
public static class BeltBlip
{
    public const int MaxSeconds = 60;

    /// <summary>True for an ended walk with no steps and under <see cref="MaxSeconds"/> of belt time.</summary>
    public static bool Is(Walk walk) => walk.Steps == 0 && walk.ElapsedSec < MaxSeconds;
}
