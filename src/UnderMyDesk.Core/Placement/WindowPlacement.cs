namespace UnderMyDesk.Core.Placement;

/// <summary>A rectangle in device pixels, in screen coordinates.</summary>
public readonly record struct PixelRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;
    public long Area => Width > 0 && Height > 0 ? (long)Width * Height : 0;

    /// <summary>The part of this rectangle inside <paramref name="other"/>; zero size when they don't overlap.</summary>
    public PixelRect Intersect(PixelRect other)
    {
        var left = Math.Max(Left, other.Left);
        var top = Math.Max(Top, other.Top);
        var right = Math.Min(Right, other.Right);
        var bottom = Math.Min(Bottom, other.Bottom);
        return right > left && bottom > top ? new PixelRect(left, top, right - left, bottom - top) : default;
    }
}

/// <summary>A size in device-independent units (1/96 inch).</summary>
public readonly record struct DipSize(double Width, double Height);

/// <summary>A monitor's work area in device pixels, and its scale (1.5 at 150 %).</summary>
public readonly record struct MonitorArea(PixelRect WorkArea, double Scale, bool IsPrimary);

/// <summary>Where a window was: its normal bounds in device pixels, and whether it was maximised.</summary>
public sealed record WindowPlacement(int Left, int Top, int Width, int Height, bool Maximized)
{
    public PixelRect Bounds => new(Left, Top, Width, Height);
}
