using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Text;

namespace UnderMyDesk.App.Controls;

/// <summary>
/// The day's walks as bars on a rounded track, a tick at the time now, a flag at the goal time, and hour labels
/// below. Labels skip hours when they would not fit side by side.
/// </summary>
public sealed class DayStrip : FrameworkElement
{
    const double TrackHeight = 10;
    const double LabelGap = 5;
    const double LabelFontSize = 11;
    const double LabelSpacing = 10;
    const double NowOverhang = 3;
    /// <summary>The room above the track for the goal flag, kept even without a flag so the strip doesn't jump.</summary>
    internal const double FlagRoom = 12;
    internal const double FlagWidth = 10;
    const double FlagHeight = 8;
    const double FlagLine = 1.5;
    // An estimated goal time this close to the now tick moves right, so the two don't merge.
    const double FlagClearance = 3;
    static readonly int[] HourSteps = [1, 2, 3, 4, 6, 12];

    public static readonly DependencyProperty TimelineProperty = Register<DayTimeline?>(nameof(Timeline), null);
    public static readonly DependencyProperty TrackBrushProperty = Register<Brush?>(nameof(TrackBrush), null);
    public static readonly DependencyProperty BarBrushProperty = Register<Brush?>(nameof(BarBrush), null);
    public static readonly DependencyProperty NowBrushProperty = Register<Brush?>(nameof(NowBrush), null);
    public static readonly DependencyProperty LabelBrushProperty = Register<Brush?>(nameof(LabelBrush), null);
    public static readonly DependencyProperty GoalBrushProperty = Register<Brush?>(nameof(GoalBrush), null);

    static DependencyProperty Register<T>(string name, T def) =>
        DependencyProperty.Register(name, typeof(T), typeof(DayStrip),
            new FrameworkPropertyMetadata(def, FrameworkPropertyMetadataOptions.AffectsRender));

    public DayTimeline? Timeline { get => (DayTimeline?)GetValue(TimelineProperty); set => SetValue(TimelineProperty, value); }
    public Brush? TrackBrush { get => (Brush?)GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }
    public Brush? BarBrush { get => (Brush?)GetValue(BarBrushProperty); set => SetValue(BarBrushProperty, value); }
    /// <summary>The tick at the time now.</summary>
    public Brush? NowBrush { get => (Brush?)GetValue(NowBrushProperty); set => SetValue(NowBrushProperty, value); }
    public Brush? LabelBrush { get => (Brush?)GetValue(LabelBrushProperty); set => SetValue(LabelBrushProperty, value); }
    /// <summary>The goal flag: outlined while the time is an estimate, filled once the goal is reached.</summary>
    public Brush? GoalBrush { get => (Brush?)GetValue(GoalBrushProperty); set => SetValue(GoalBrushProperty, value); }

    // The flag stands above the track and the tick sticks out above it, so the track starts further down.
    static double TrackTop => FlagRoom + NowOverhang;

    protected override Size MeasureOverride(Size availableSize)
    {
        var label = Label("0");
        return new Size(0, TrackTop + TrackHeight + NowOverhang + LabelGap + label.Height);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        if (Timeline is not { } timeline || w <= 0)
            return;

        var radius = TrackHeight / 2;
        dc.DrawRoundedRectangle(TrackBrush, null, new Rect(0, TrackTop, w, TrackHeight), radius, radius);

        foreach (var bar in timeline.Bars)
        {
            var x0 = timeline.Position(bar.From) * w;
            var x1 = timeline.Position(bar.To) * w;
            // A short walk still shows, as a dot.
            if (x1 - x0 < TrackHeight)
            {
                var mid = (x0 + x1) / 2;
                x0 = Math.Clamp(mid - radius, 0, w - TrackHeight);
                x1 = x0 + TrackHeight;
            }
            dc.DrawRoundedRectangle(BarBrush, null, new Rect(x0, TrackTop, x1 - x0, TrackHeight), radius, radius);
        }

        // Under the now tick, so the tick stays visible next to a goal reached a moment ago.
        if (FlagX(w) is { } flagX && GoalBrush is { } goalBrush)
            DrawFlag(dc, flagX, timeline.Goal!.Reached, goalBrush);

        if (NowShows(timeline) && NowBrush is { } nowBrush)
        {
            var x = NowX(timeline, w);
            var pen = new Pen(nowBrush, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(pen, new Point(x, TrackTop - NowOverhang + 1), new Point(x, TrackTop + TrackHeight + NowOverhang - 1));
        }

        DrawLabels(dc, timeline, w);
    }

    static bool NowShows(DayTimeline timeline) => timeline.Now >= timeline.Start && timeline.Now <= timeline.End;

    static double NowX(DayTimeline timeline, double w) => Math.Clamp(timeline.Position(timeline.Now) * w, 1, w - 1);

    /// <summary>
    /// Where the flag's pole stands on a strip <paramref name="w"/> wide; null without a goal time. The pole stays on
    /// the strip at its time, so near the right end the pennant reaches into the card's padding.
    /// </summary>
    internal double? FlagX(double w)
    {
        if (Timeline is not { Goal: { } goal } timeline || w <= 0)
            return null;
        var x = timeline.Position(goal.At) * w;
        if (!goal.Reached && NowShows(timeline))
            x = Math.Max(x, NowX(timeline, w) + FlagClearance);
        return Math.Clamp(x, FlagLine, Math.Max(FlagLine, w - FlagLine));
    }

    // A pole from the top of the flag's room down through the track, and a pennant at its top pointing right.
    static void DrawFlag(DrawingContext dc, double x, bool reached, Brush brush)
    {
        var pen = new Pen(brush, FlagLine) { LineJoin = PenLineJoin.Round };
        var top = FlagLine / 2;
        dc.DrawLine(pen, new Point(x, top), new Point(x, TrackTop + TrackHeight));
        var pennant = new StreamGeometry();
        using (var g = pennant.Open())
        {
            g.BeginFigure(new Point(x, top), isFilled: true, isClosed: true);
            g.LineTo(new Point(x + FlagWidth, top + FlagHeight / 2), isStroked: true, isSmoothJoin: false);
            g.LineTo(new Point(x, top + FlagHeight), isStroked: true, isSmoothJoin: false);
        }
        pennant.Freeze();
        dc.DrawGeometry(reached ? brush : null, pen, pennant);
    }

    void DrawLabels(DrawingContext dc, DayTimeline timeline, double w)
    {
        var first = (int)Math.Ceiling(timeline.Start);
        var last = (int)Math.Floor(timeline.End);
        if (last < first)
            return;
        var labels = Enumerable.Range(first, last - first + 1).ToDictionary(h => h, h => Label(Fmt.Hour(h)));
        var widest = labels.Values.Max(l => l.Width);
        var perHour = w / (timeline.End - timeline.Start);
        var step = HourSteps.FirstOrDefault(s => s * perHour >= widest + LabelSpacing, HourSteps[^1]);
        var top = TrackTop + TrackHeight + NowOverhang + LabelGap;

        foreach (var (hour, label) in labels)
        {
            if (hour % step != 0)
                continue;
            var x = Math.Clamp(timeline.Position(hour) * w - label.Width / 2, 0, Math.Max(0, w - label.Width));
            dc.DrawText(label, new Point(x, top));
        }
    }

    FormattedText Label(string text) => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
        LabelFontSize, LabelBrush ?? Brushes.Gray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
