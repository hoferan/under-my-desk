namespace UnderMyDesk.Core.Sessions;

/// <summary>
/// Notices when a connected pad stops sending frames although the link still counts as up. Pads send about one
/// frame a second while the belt runs. Idle, they may send nothing at all, so callers check it only during a walk.
/// </summary>
public sealed class FrameWatch(IClock clock)
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(5);

    // The last frame, or the connect while none came yet. Null while disconnected.
    private DateTimeOffset? _lastSign;

    public void Connected() => _lastSign = clock.Now;

    public void Frame() => _lastSign = clock.Now;

    public void Disconnected() => _lastSign = null;

    /// <summary>True while connected when no frame came in for <see cref="StaleAfter"/>.</summary>
    public bool IsStale => _lastSign is { } at && clock.Now - at >= StaleAfter;
}
