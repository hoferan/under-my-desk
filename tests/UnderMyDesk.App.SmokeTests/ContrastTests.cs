using System.Windows;
using System.Windows.Media;
using FluentAssertions;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>WCAG 1.4.11: the shapes that tell a control's state need 3:1 against the colour next to them.</summary>
public class ContrastTests
{
    static Color Of(string key) => ((SolidColorBrush)Application.Current.FindResource(key)).Color;

    // A translucent colour as it looks on the background below it.
    static Color On(Color top, Color below)
    {
        var a = top.A / 255.0;
        byte Mix(byte t, byte b) => (byte)Math.Round(t * a + b * (1 - a));
        return Color.FromRgb(Mix(top.R, below.R), Mix(top.G, below.G), Mix(top.B, below.B));
    }

    static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    internal static double Ratio(Color a, Color b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    [Theory]
    [InlineData("Light", "Outline", "Surface")] // switch outline and text box line
    [InlineData("Light", "Outline", "SurfaceBase")]
    [InlineData("Light", "Text2", "Surface")] // switch knob
    [InlineData("Light", "Under", "Surface")] // bars below the goal
    [InlineData("Dark", "Outline", "Surface")]
    [InlineData("Dark", "Outline", "SurfaceBase")]
    [InlineData("Dark", "Text2", "Surface")]
    [InlineData("Dark", "Under", "Surface")]
    public void Control_shapes_reach_three_to_one(string theme, string shape, string background) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        Ratio(Of(shape), Of(background)).Should().BeGreaterThanOrEqualTo(3);
    });

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void The_selected_pad_is_marked_by_more_than_its_tint(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tint = On(Of("Chip"), Of("Surface"));
        Ratio(Of("Accent"), tint).Should().BeGreaterThanOrEqualTo(3, "the accent bar marks the selection");
    });

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Bars_below_the_goal_differ_from_reached_ones(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        Ratio(Of("Under"), Of("Accent")).Should().BeGreaterThanOrEqualTo(1.5);
    });
}
