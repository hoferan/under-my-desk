using System.Windows;
using System.Windows.Media;

namespace UnderMyDesk.App.Controls;

/// <summary>Line chart with an area fill and two dashed grid lines; points are spread evenly across the width.</summary>
public sealed class Sparkline : FrameworkElement
{
    // Geometry copied from the mockup (viewBox height 64): line spans y 8..60, grid lines at 8 and 34.
    const double TopPad = 8.0 / 64;
    const double BottomPad = 4.0 / 64;
    static readonly double[] GridFractions = [8.0 / 64, 34.0 / 64];

    public static readonly DependencyProperty PointsProperty = Register<IReadOnlyList<double>?>(nameof(Points), null);
    public static readonly DependencyProperty MinProperty = Register(nameof(Min), 0.0);
    public static readonly DependencyProperty MaxProperty = Register(nameof(Max), 1.0);
    public static readonly DependencyProperty StrokeBrushProperty = Register<Brush?>(nameof(StrokeBrush), null);
    public static readonly DependencyProperty FillBrushProperty = Register<Brush?>(nameof(FillBrush), null);
    public static readonly DependencyProperty GridBrushProperty = Register<Brush?>(nameof(GridBrush), null);

    static DependencyProperty Register<T>(string name, T def) =>
        DependencyProperty.Register(name, typeof(T), typeof(Sparkline),
            new FrameworkPropertyMetadata(def, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Points { get => (IReadOnlyList<double>?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public double Min { get => (double)GetValue(MinProperty); set => SetValue(MinProperty, value); }
    public double Max { get => (double)GetValue(MaxProperty); set => SetValue(MaxProperty, value); }
    public Brush? StrokeBrush { get => (Brush?)GetValue(StrokeBrushProperty); set => SetValue(StrokeBrushProperty, value); }
    public Brush? FillBrush { get => (Brush?)GetValue(FillBrushProperty); set => SetValue(FillBrushProperty, value); }
    /// <summary>Colour of the dashed grid lines; drawn at 18% opacity.</summary>
    public Brush? GridBrush { get => (Brush?)GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0)
            return;

        if (WithOpacity(GridBrush, 0.18) is { } gridBrush)
        {
            var gridPen = new Pen(gridBrush, 1) { DashStyle = new DashStyle([3, 4], 0) };
            foreach (var fraction in GridFractions)
                dc.DrawLine(gridPen, new Point(0, fraction * h), new Point(w, fraction * h));
        }

        var values = Points?.Where(double.IsFinite).ToList();
        if (values is null || values.Count == 0 || !double.IsFinite(Min) || !double.IsFinite(Max))
            return;

        var range = Max - Min;
        if (range <= 0 || double.IsNaN(range))
            range = 1;
        var top = TopPad * h;
        var bottom = h - BottomPad * h;
        var count = Math.Max(values.Count, 2);
        var points = new List<Point>(count);
        for (var i = 0; i < count; i++)
        {
            // A single value is drawn as a flat line across the width.
            var v = values[Math.Min(i, values.Count - 1)];
            var t = Math.Clamp((v - Min) / range, 0, 1);
            points.Add(new Point(i * w / (count - 1), bottom - t * (bottom - top)));
        }

        var line = new StreamGeometry();
        using (var ctx = line.Open())
        {
            ctx.BeginFigure(points[0], false, false);
            ctx.PolyLineTo(points.Skip(1).ToList(), true, true);
        }
        line.Freeze();

        if (WithOpacity(FillBrush, 0.14) is { } fill)
        {
            var area = new StreamGeometry();
            using (var ctx = area.Open())
            {
                ctx.BeginFigure(new Point(points[0].X, h), true, true);
                ctx.PolyLineTo(points, false, false);
                ctx.LineTo(new Point(points[^1].X, h), false, false);
            }
            area.Freeze();
            dc.DrawGeometry(fill, null, area);
        }

        if (StrokeBrush is { } stroke)
        {
            var pen = new Pen(stroke, 2.5)
            {
                LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round
            };
            dc.DrawGeometry(null, pen, line);
        }
    }

    static Brush? WithOpacity(Brush? brush, double opacity)
    {
        if (brush is null)
            return null;
        var copy = brush.CloneCurrentValue();
        copy.Opacity = opacity;
        return copy;
    }
}
