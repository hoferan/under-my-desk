using System.Windows;
using System.Windows.Media;

namespace UnderMyDesk.App.Controls;

/// <summary>Progress ring made of radial slats, starting at 12 o'clock and running clockwise.</summary>
public sealed class SlatRing : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = Register(nameof(Value), 0.0,
        coerce: (_, v) => Math.Clamp(double.IsNaN((double)v) ? 0 : (double)v, 0, 1));
    public static readonly DependencyProperty SlatCountProperty = Register(nameof(SlatCount), 100);
    public static readonly DependencyProperty TrackBrushProperty = Register<Brush?>(nameof(TrackBrush), null);
    public static readonly DependencyProperty FillBrushProperty = Register<Brush?>(nameof(FillBrush), null);
    // The share of the slats, from 12 o'clock, drawn with GoalBrush instead of the fill or the track.
    public static readonly DependencyProperty GoalSweepProperty = Register(nameof(GoalSweep), 0.0,
        coerce: (_, v) => Math.Clamp(double.IsNaN((double)v) ? 0 : (double)v, 0, 1));
    public static readonly DependencyProperty GoalBrushProperty = Register<Brush?>(nameof(GoalBrush), null);
    public static readonly DependencyProperty SlatThicknessProperty = Register(nameof(SlatThickness), 1.1);
    // Fractions of the half size. Defaults are the large ring (92 and 106 of 110); the 40 px ring uses 0.75 and 0.95.
    public static readonly DependencyProperty InnerRadiusRatioProperty = Register(nameof(InnerRadiusRatio), 92 / 110.0);
    public static readonly DependencyProperty OuterRadiusRatioProperty = Register(nameof(OuterRadiusRatio), 106 / 110.0);

    static DependencyProperty Register<T>(string name, T def, CoerceValueCallback? coerce = null) =>
        DependencyProperty.Register(name, typeof(T), typeof(SlatRing),
            new FrameworkPropertyMetadata(def, FrameworkPropertyMetadataOptions.AffectsRender, null, coerce));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public int SlatCount { get => (int)GetValue(SlatCountProperty); set => SetValue(SlatCountProperty, value); }
    public Brush? TrackBrush { get => (Brush?)GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }
    public Brush? FillBrush { get => (Brush?)GetValue(FillBrushProperty); set => SetValue(FillBrushProperty, value); }
    public double GoalSweep { get => (double)GetValue(GoalSweepProperty); set => SetValue(GoalSweepProperty, value); }
    public Brush? GoalBrush { get => (Brush?)GetValue(GoalBrushProperty); set => SetValue(GoalBrushProperty, value); }
    public double SlatThickness { get => (double)GetValue(SlatThicknessProperty); set => SetValue(SlatThicknessProperty, value); }
    public double InnerRadiusRatio { get => (double)GetValue(InnerRadiusRatioProperty); set => SetValue(InnerRadiusRatioProperty, value); }
    public double OuterRadiusRatio { get => (double)GetValue(OuterRadiusRatioProperty); set => SetValue(OuterRadiusRatioProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var count = SlatCount;
        var half = Math.Min(ActualWidth, ActualHeight) / 2;
        if (count <= 0 || half <= 0)
            return;

        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var inner = half * InnerRadiusRatio;
        var outer = half * OuterRadiusRatio;
        var filled = (int)Math.Floor(Value * count + 1e-9);
        var gold = (int)Math.Floor(GoalSweep * count + 1e-9);
        var track = MakePen(TrackBrush);
        var fill = MakePen(FillBrush);
        var goal = gold > 0 ? MakePen(GoalBrush) : fill;

        for (var i = 0; i < count; i++)
        {
            var angle = (i * 360.0 / count - 90) * Math.PI / 180;
            var (sin, cos) = Math.SinCos(angle);
            dc.DrawLine(i < gold ? goal : i < filled ? fill : track,
                new Point(center.X + inner * cos, center.Y + inner * sin),
                new Point(center.X + outer * cos, center.Y + outer * sin));
        }
    }

    Pen MakePen(Brush? brush)
    {
        var pen = new Pen(brush, SlatThickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (pen.CanFreeze)
            pen.Freeze();
        return pen;
    }
}
