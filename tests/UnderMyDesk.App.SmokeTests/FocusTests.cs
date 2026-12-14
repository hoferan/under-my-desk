using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using FluentAssertions;
using UnderMyDesk.App.Theme;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;

namespace UnderMyDesk.App.SmokeTests;

public class FocusTests
{
    static Style Resource(string key) => (Style)Application.Current.FindResource(key);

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

    static object? FocusVisualOf(Style style) =>
        style.Setters.OfType<Setter>().Single(s => s.Property == FrameworkElement.FocusVisualStyleProperty).Value;

    [Theory]
    [InlineData("NavItem", "FocusRingNav")]
    [InlineData("NavToggle", "FocusRingNav")]
    [InlineData("IconButton", "FocusRing")]
    [InlineData("SegButton", "FocusRing")]
    [InlineData("OutlineButton", "FocusRingLarge")]
    [InlineData("AccentButton", "FocusRingLarge")]
    [InlineData("TextButton", "FocusRing")]
    [InlineData("Switch", "FocusRingRound")]
    public void Every_control_style_draws_the_focus_ring(string style, string ring) => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        FocusVisualOf(Resource(style)).Should().BeSameAs(Resource(ring));
    });

    static Color ColorOf(object brush) => ((SolidColorBrush)brush).Color;

    // The selected menu item's fill (NavSel) is close to the menu colour, and in the dark theme it is the Surface
    // colour itself. The menu's ring keeps a 2 px gap in the menu colour, so it doesn't look stuck to the item.
    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void The_menu_ring_leaves_a_gap_in_the_menu_colour(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var ring = new Control { Style = Resource("FocusRingNav") };
        UiThread.Layout(ring, 160, 40);

        Descendants<Grid>(ring).Single().Margin.Should().Be(new Thickness(-4));
        var lines = Descendants<Border>(ring).ToList();
        lines.Should().HaveCount(2);
        ColorOf(lines[0].BorderBrush).Should().Be(ColorOf(Application.Current.FindResource("Text")));
        lines[0].BorderThickness.Should().Be(new Thickness(2));
        ColorOf(lines[1].BorderBrush).Should().Be(ColorOf(Application.Current.FindResource("Bg")))
            .And.NotBe(ColorOf(Application.Current.FindResource("NavSel")));
        lines[1].BorderThickness.Should().Be(new Thickness(2));
        // The gap follows the item's 6 px corners.
        lines[1].CornerRadius.Should().Be(new CornerRadius(8));
    });

    [Fact]
    public void Text_boxes_show_focus_with_their_bottom_line_instead() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        FocusVisualOf(Resource("TextField")).Should().BeNull();
    });

    [Fact]
    public void The_ring_is_rounded_two_pixels_less_inside() => UiThread.Run(() =>
    {
        new InsetRadius().Convert(new CornerRadius(9), typeof(CornerRadius), null!, null!)
            .Should().Be(new CornerRadius(7));
        new InsetRadius().Convert(new CornerRadius(1), typeof(CornerRadius), null!, null!)
            .Should().Be(new CornerRadius(0));
    });

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void History_bars_have_the_focus_ring(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var view = new HistoryView(UiThread.Tracker());
        var model = (HistoryViewModel)view.DataContext;
        model.Attach();
        UiThread.Layout(view);

        var bars = Descendants<Button>(view.BarList).ToList();
        bars.Should().HaveCount(7);
        bars.Should().OnlyContain(b => b.FocusVisualStyle == Resource("FocusRingLarge"));
        model.Detach();
    });

    [Fact]
    public void A_hidden_link_is_not_a_tab_stop() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var view = new SettingsView(tracker, Services.Updater.NotInstalled);
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        UiThread.Layout(view);

        var hint = Descendants<TextBlock>(view.PadRows).Single(t => t.Name == "UnsupportedHint");
        hint.Visibility.Should().Be(Visibility.Collapsed);
        hint.Inlines.OfType<Hyperlink>().Single().Focusable.Should().BeFalse();
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
    });

    [Fact]
    public void A_control_scrolled_into_view_keeps_room_for_its_ring() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var button = new Button { Height = 30 };
        var content = new StackPanel { Children = { new Border { Height = 200 }, button, new Border { Height = 50 } } };
        FocusRoom.SetIsEnabled(content, true);
        var scroll = new ScrollViewer { Height = 100, Content = content };
        var window = new Window
        {
            Content = scroll, Width = 200, SizeToContent = SizeToContent.Height, Left = -10000, Top = -10000,
            ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.ToolWindow,
        };
        window.Show();

        button.Focus().Should().BeTrue();
        window.UpdateLayout();

        scroll.VerticalOffset.Should().Be(200 + 30 + 4 - 100);
        window.Close();
    });
}
