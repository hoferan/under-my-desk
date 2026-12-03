using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace UnderMyDesk.App.Theme;

/// <summary>A corner radius two pixels smaller, for a line drawn two pixels inside another (the focus ring).</summary>
public sealed class InsetRadius : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is CornerRadius r
            ? new CornerRadius(Inset(r.TopLeft), Inset(r.TopRight), Inset(r.BottomRight), Inset(r.BottomLeft))
            : new CornerRadius();

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    static double Inset(double radius) => Math.Max(0, radius - 2);
}
