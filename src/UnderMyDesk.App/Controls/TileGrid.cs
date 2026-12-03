using System.Windows;
using System.Windows.Controls;

namespace UnderMyDesk.App.Controls;

/// <summary>
/// Lays its children out in cells of equal size: all in one row while the widest child fits its cell, else two per
/// row, else one.
/// </summary>
public sealed class TileGrid : Panel
{
    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
        nameof(Spacing), typeof(double), typeof(TileGrid),
        new FrameworkPropertyMetadata(8.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>The gap between cells, across and down.</summary>
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    /// <summary>Cells per row after the last measure.</summary>
    internal int Columns { get; private set; } = 1;

    double _rowHeight;

    UIElement[] Shown() => InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToArray();

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = Shown();
        if (children.Length == 0)
            return new Size();

        var widest = 0.0;
        foreach (var child in children)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            widest = Math.Max(widest, child.DesiredSize.Width);
        }
        Columns = ColumnsFor(availableSize.Width, children.Length, widest, Spacing);

        var cell = double.IsInfinity(availableSize.Width) ? widest : CellWidth(availableSize.Width);
        _rowHeight = 0;
        foreach (var child in children)
        {
            child.Measure(new Size(cell, double.PositiveInfinity));
            _rowHeight = Math.Max(_rowHeight, child.DesiredSize.Height);
        }
        var rows = (children.Length + Columns - 1) / Columns;
        return new Size(Columns * widest + (Columns - 1) * Spacing, rows * _rowHeight + (rows - 1) * Spacing);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var cell = CellWidth(finalSize.Width);
        var children = Shown();
        for (var i = 0; i < children.Length; i++)
        {
            var (row, column) = Math.DivRem(i, Columns);
            children[i].Arrange(new Rect(column * (cell + Spacing), row * (_rowHeight + Spacing), cell, _rowHeight));
        }
        return finalSize;
    }

    double CellWidth(double width) => Math.Max(0, (width - (Columns - 1) * Spacing) / Columns);

    internal static int ColumnsFor(double width, int count, double widest, double spacing)
    {
        foreach (var columns in new[] { count, (count + 1) / 2 })
        {
            // Half a pixel of slack for layout rounding.
            if (columns * widest + (columns - 1) * spacing <= width + 0.5)
                return columns;
        }
        return 1;
    }
}
