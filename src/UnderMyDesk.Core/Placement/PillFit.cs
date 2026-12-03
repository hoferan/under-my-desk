namespace UnderMyDesk.Core.Placement;

/// <summary>A point in device pixels, in screen coordinates.</summary>
public readonly record struct PixelPoint(int X, int Y);

/// <summary>Where the overlay's pill goes: its top-left corner, and the scale of the monitor it is on.</summary>
public readonly record struct PillPlace(PixelPoint TopLeft, double Scale);

/// <summary>Decides where the overlay's pill shows on the monitors connected now.</summary>
public static class PillFit
{
    /// <summary>
    /// The saved corner while it is on a work area. Otherwise the bottom-right corner of the primary monitor's work
    /// area, <paramref name="margin"/> from its edges. Null when there is no monitor.
    /// </summary>
    public static PillPlace? Place(PixelPoint? saved, IReadOnlyList<MonitorArea> monitors, DipSize pill, double margin)
    {
        if (monitors.Count == 0)
            return null;
        if (saved is { } corner)
        {
            foreach (var monitor in monitors)
            {
                if (Contains(monitor.WorkArea, corner))
                    return new PillPlace(corner, monitor.Scale);
            }
        }
        var primary = monitors.FirstOrDefault(m => m.IsPrimary, monitors[0]);
        var (work, scale) = (primary.WorkArea, primary.Scale);
        return new PillPlace(
            new PixelPoint(work.Right - Pixels(margin + pill.Width, scale), work.Bottom - Pixels(margin + pill.Height, scale)),
            scale);
    }

    static bool Contains(PixelRect area, PixelPoint point) =>
        point.X >= area.Left && point.X < area.Right && point.Y >= area.Top && point.Y < area.Bottom;

    static int Pixels(double dips, double scale) => (int)Math.Round(dips * scale);
}
