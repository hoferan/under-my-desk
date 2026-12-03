namespace UnderMyDesk.Core.Pads;

/// <summary>What the pad is doing. Each protocol maps its own status values onto these.</summary>
public enum PadStatus
{
    Unknown,
    Idle,
    Stopped,
    Countdown,
    Running,
    Pausing,
    Paused,
}
