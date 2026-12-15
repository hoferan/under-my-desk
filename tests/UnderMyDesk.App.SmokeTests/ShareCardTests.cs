using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FluentAssertions;
using UnderMyDesk.App.Controls;
using UnderMyDesk.App.Services;
using UnderMyDesk.Core.Share;
using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>The picture that Share on the Today page sends.</summary>
public class ShareCardTests
{
    static DayCard Card(int steps = 8214, double metres = 5210, int seconds = 4360, double kcal = 312, UnitPrefs? units = null) =>
        DayCard.From(new DayTotals(new DateOnly(2026, 12, 15), steps, metres, seconds, kcal, 2), 10000, units ?? new UnitPrefs());

    static byte[] Pixels(BitmapSource bitmap)
    {
        var stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
                yield return match;
            foreach (var deeper in Descendants<T>(child))
                yield return deeper;
        }
    }

    // True when a layout clip of the element or one of its ancestors cuts it off. A TextBlock that doesn't wrap
    // keeps its full width and gets clipped to its slot instead, so its own size can't tell.
    static bool IsCut(FrameworkElement element, FrameworkElement root)
    {
        for (var current = element; current != root && current is not null;
             current = VisualTreeHelper.GetParent(current) as FrameworkElement)
        {
            var box = element.TransformToAncestor(current).TransformBounds(new Rect(element.RenderSize));
            if (LayoutInformation.GetLayoutClip(current) is { } clip
                && (box.Left < clip.Bounds.Left - 0.5 || box.Right > clip.Bounds.Right + 0.5
                    || box.Top < clip.Bounds.Top - 0.5 || box.Bottom > clip.Bounds.Bottom + 0.5))
                return true;
        }
        return false;
    }

    static ShareCard LaidOut(DayCard card)
    {
        var view = new ShareCard(card);
        UiThread.Layout(view, ShareCard.Size, ShareCard.Size);
        return view;
    }

    [Fact]
    public void The_card_is_1080_pixels_square() => UiThread.Run(() =>
    {
        var bitmap = ShareCard.Render(Card());
        (bitmap.PixelWidth, bitmap.PixelHeight).Should().Be((1080, 1080));
        PngRender.Encode(bitmap).Take(4).Should().Equal(0x89, (byte)'P', (byte)'N', (byte)'G');
    });

    [Fact]
    public void The_card_looks_the_same_in_both_themes() => UiThread.Run(() =>
    {
        // Both renders run in one dispatcher call, so no other test sees the app in dark mode.
        var merged = Application.Current.Resources.MergedDictionaries;
        var before = merged.ToList();
        try
        {
            UiThread.UseTheme("Light");
            var light = Pixels(ShareCard.Render(Card(13140)));
            UiThread.UseTheme("Dark");
            var dark = Pixels(ShareCard.Render(Card(13140)));
            dark.Should().Equal(light);
        }
        finally
        {
            merged.Clear();
            foreach (var dictionary in before)
                merged.Add(dictionary);
        }
    });

    [Fact]
    public void The_card_shows_the_figures_and_nothing_else() => UiThread.Run(() =>
    {
        var texts = Descendants<TextBlock>(LaidOut(Card())).Select(t => t.Text).ToList();
        texts.Should().Contain(["Tuesday, 15 December", "8,214", "of 10,000 steps", "1,786 to go", "1:12:40", "5.21 km",
            "312 kcal", "Under My Desk"]);
        texts.Should().NotContain(t => t.Contains("URTM028"));
        texts.Where(t => System.Text.RegularExpressions.Regex.IsMatch(t, @"\d:\d\d")).Should().Equal("1:12:40");
    });

    [Fact]
    public void Miles_and_beers_past_the_goal_fit_on_the_card() => UiThread.Run(() =>
    {
        var view = LaidOut(Card(34567, 28000, 9999, 1400, new UnitPrefs(DistanceUnit.Mile, EnergyUnit.Beer)));
        foreach (var text in Descendants<TextBlock>(view).Where(t => t.IsVisible || t.ActualWidth > 0))
        {
            var bounds = text.TransformToAncestor(view).TransformBounds(new Rect(text.RenderSize));
            bounds.Left.Should().BeGreaterThanOrEqualTo(0, text.Text);
            bounds.Top.Should().BeGreaterThanOrEqualTo(0, text.Text);
            bounds.Right.Should().BeLessThanOrEqualTo(ShareCard.Size, text.Text);
            bounds.Bottom.Should().BeLessThanOrEqualTo(ShareCard.Size, text.Text);
            IsCut(text, view).Should().BeFalse(text.Text);
        }
    });

    [Fact]
    public void The_fit_check_catches_a_cut_text() => UiThread.Run(() =>
    {
        var text = new TextBlock { Text = "12,345.67 beers", FontSize = 26 };
        var tile = new Border { Width = 100, Child = text };
        var root = new Grid { Children = { tile } };
        UiThread.Layout(root, 300, 100);
        IsCut(text, root).Should().BeTrue();
    });
}
