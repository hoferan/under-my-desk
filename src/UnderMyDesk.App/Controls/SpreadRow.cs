using System.Windows;
using System.Windows.Controls;

namespace UnderMyDesk.App.Controls;

/// <summary>
/// Lays out two or three children in one row: the first at the left edge, the last at the right edge and a third one
/// centred. When they don't fit, the second child moves to a line of its own below, placed by its
/// HorizontalAlignment.
/// </summary>
public sealed class SpreadRow : Panel
{
    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
        nameof(Spacing), typeof(double), typeof(SpreadRow),
        new FrameworkPropertyMetadata(8.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>The smallest gap between children, across and down.</summary>
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    /// <summary>True after the last measure when the second child had to move to its own line.</summary>
    internal bool Wrapped { get; private set; }

    UIElement[] Shown() => InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToArray();

    static double WidthOf(UIElement element) => element.DesiredSize.Width;

    double OneLineWidth(UIElement[] children) => children.Length switch
    {
        0 => 0,
        1 => WidthOf(children[0]),
        2 => WidthOf(children[0]) + Spacing + WidthOf(children[1]),
        // The middle child is centred, so both sides need room for the wider of the outer two.
        _ => 2 * Math.Max(WidthOf(children[0]), WidthOf(children[^1])) + WidthOf(children[1]) + 2 * Spacing,
    };

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = Shown();
        var unbounded = new Size(double.PositiveInfinity, double.PositiveInfinity);
        foreach (var child in children)
            child.Measure(unbounded);

        var oneLine = OneLineWidth(children);
        Wrapped = children.Length > 1 && oneLine > availableSize.Width + 0.5;
        if (!Wrapped)
            return new Size(oneLine, children.Select(c => c.DesiredSize.Height).DefaultIfEmpty().Max());

        var moved = children[1];
        var rest = children.Where(c => c != moved).ToArray();
        // Lets the moved child trim its text if even a whole line is too narrow.
        moved.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        var firstLine = rest.Sum(WidthOf) + (rest.Length - 1) * Spacing;
        return new Size(
            Math.Max(firstLine, WidthOf(moved)),
            rest.Max(c => c.DesiredSize.Height) + Spacing + moved.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var children = Shown();
        if (children.Length == 0)
            return finalSize;
        var line = Wrapped ? children.Where(c => c != children[1]).ToArray() : children;
        var lineHeight = line.Max(c => c.DesiredSize.Height);

        Place(line[0], 0, 0, lineHeight);
        if (line.Length > 1)
            Place(line[^1], finalSize.Width - WidthOf(line[^1]), 0, lineHeight);
        if (line.Length == 3)
            Place(line[1], (finalSize.Width - WidthOf(line[1])) / 2, 0, lineHeight);

        if (Wrapped)
        {
            var moved = children[1];
            var width = Math.Min(WidthOf(moved), finalSize.Width);
            var x = moved is FrameworkElement { HorizontalAlignment: var alignment } ? alignment switch
            {
                HorizontalAlignment.Center => (finalSize.Width - width) / 2,
                HorizontalAlignment.Right => finalSize.Width - width,
                _ => 0,
            } : 0;
            moved.Arrange(new Rect(x, lineHeight + Spacing, width, moved.DesiredSize.Height));
        }
        return finalSize;
    }

    static void Place(UIElement child, double x, double y, double height) =>
        child.Arrange(new Rect(x, y, WidthOf(child), height));
}
