namespace UnderMyDesk.Core.Placement;

/// <summary>Decides where a window reopens on the monitors connected now.</summary>
public static class WindowFit
{
    /// <summary>The share of the saved bounds that must be on a work area for the window to go back there.</summary>
    public const double MinVisibleShare = 0.5;

    /// <summary>
    /// Returns the saved bounds while they are on screen. When only part of them is, but at least
    /// <see cref="MinVisibleShare"/>, they are moved and resized onto the monitor that holds most of them. Otherwise
    /// the window gets the default size, centred on the primary monitor. Never smaller than <paramref name="min"/>;
    /// null when there is no monitor.
    /// </summary>
    public static PixelRect? Place(PixelRect? saved, IReadOnlyList<MonitorArea> monitors, DipSize min, DipSize size)
    {
        if (monitors.Count == 0)
            return null;
        if (saved is { Area: > 0 } bounds)
        {
            var visible = monitors.Sum(m => bounds.Intersect(m.WorkArea).Area);
            if (visible >= MinVisibleShare * bounds.Area)
            {
                var nearest = monitors.MaxBy(m => bounds.Intersect(m.WorkArea).Area);
                var fitted = bounds with
                {
                    Width = Math.Max(bounds.Width, Pixels(min.Width, nearest.Scale)),
                    Height = Math.Max(bounds.Height, Pixels(min.Height, nearest.Scale)),
                };
                return IsOnScreen(fitted, monitors) ? fitted : Clamp(fitted, nearest.WorkArea, min, nearest.Scale);
            }
        }
        var primary = monitors.FirstOrDefault(m => m.IsPrimary, monitors[0]);
        var work = primary.WorkArea;
        var width = Math.Min(Pixels(size.Width, primary.Scale), work.Width);
        var height = Math.Min(Pixels(size.Height, primary.Scale), work.Height);
        return new PixelRect(work.Left + (work.Width - width) / 2, work.Top + (work.Height - height) / 2, width, height);
    }

    // Work areas never overlap, so the parts add up to the whole when nothing is off screen.
    static bool IsOnScreen(PixelRect bounds, IReadOnlyList<MonitorArea> monitors) =>
        monitors.Sum(m => bounds.Intersect(m.WorkArea).Area) == bounds.Area;

    static PixelRect Clamp(PixelRect bounds, PixelRect work, DipSize min, double scale)
    {
        var width = Math.Max(Math.Min(bounds.Width, work.Width), Pixels(min.Width, scale));
        var height = Math.Max(Math.Min(bounds.Height, work.Height), Pixels(min.Height, scale));
        var left = Math.Max(work.Left, Math.Min(bounds.Left, work.Right - width));
        var top = Math.Max(work.Top, Math.Min(bounds.Top, work.Bottom - height));
        return new PixelRect(left, top, width, height);
    }

    static int Pixels(double dips, double scale) => (int)Math.Ceiling(dips * scale - 0.001);
}
