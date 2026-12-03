namespace UnderMyDesk.Core.Sessions;

public enum WalkEndReason
{
    /// <summary>The pad reported Stopped.</summary>
    Stopped,
    /// <summary>The pad's counters went back, so it was reset or power-cycled.</summary>
    Reset,
    /// <summary>No activity for <see cref="SessionTracker.PauseEndsWalkAfter"/>.</summary>
    Timeout,
}
