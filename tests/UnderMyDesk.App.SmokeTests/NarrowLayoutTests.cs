using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using FluentAssertions;
using UnderMyDesk.App.Controls;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>The views at the narrowest window widths: 760 with the menu compact, 900 with it expanded.</summary>
public class NarrowLayoutTests
{
    sealed class TestClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now { get; set; } = now;
    }

    public static TheoryData<string, double> Widths => new()
    {
        { "Light", 760 }, { "Dark", 760 }, { "Light", MainWindow.CompactBelow }, { "Light", 1040 },
    };

    static MainWindow Show(TrackerService tracker, double width)
    {
        var window = new MainWindow(tracker, Updater.NotInstalled)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = -10000,
            Width = width,
            ShowActivated = false,
        };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    /// <summary>A tracker with a long walk in progress, in miles and beers, which have the longest labels.</summary>
    static TrackerService WalkingTracker()
    {
        var clock = new TestClock(DateTimeOffset.Now.AddMinutes(-30));
        var tracker = UiThread.NewTracker([UiThread.Urtm028], clock);
        tracker.Settings.Units = new UnitPrefs(DistanceUnit.Mile, EnergyUnit.Beer);
        var address = UiThread.Urtm028.Address;
        tracker.Pads.OnConnectionChanged(address);
        for (var i = 0; i <= 30; i++)
        {
            clock.Now += TimeSpan.FromMinutes(1);
            tracker.Pads.OnFrame(address, new PadFrame(PadStatus.Running, 6.4, 35000 + i * 60, 18000 + i * 100,
                900 + i, 28000 + i * 100));
        }
        return tracker;
    }

    static double NaturalWidth(TextBlock text) => new FormattedText(text.Text, CultureInfo.CurrentUICulture,
        text.FlowDirection, new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch),
        text.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(text).PixelsPerDip).WidthIncludingTrailingWhitespace;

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

    // True when the element is narrower than it wants to be, or a layout clip of the element or one of its ancestors
    // cuts it off at the left or right.
    static bool IsCut(FrameworkElement element, FrameworkElement root)
    {
        if (element is TextBlock text && NaturalWidth(text) > text.ActualWidth + 0.5)
            return true;
        for (var current = element; current != root && current is not null;
             current = VisualTreeHelper.GetParent(current) as FrameworkElement)
        {
            var box = element.TransformToAncestor(current).TransformBounds(new Rect(element.RenderSize));
            if (LayoutInformation.GetLayoutClip(current) is { } clip
                && (box.Left < clip.Bounds.Left - 0.5 || box.Right > clip.Bounds.Right + 0.5))
                return true;
        }
        var inRoot = element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
        return inRoot.Left < -0.5 || inRoot.Right > root.ActualWidth + 0.5;
    }

    /// <summary>Texts on one line, untrimmed, that don't show in full.</summary>
    static string[] CutTexts(FrameworkElement root) => Descendants<TextBlock>(root)
        .Where(t => t.IsVisible && t.Text.Length > 0 && t.Inlines.Count <= 1
            && t.TextWrapping == TextWrapping.NoWrap && t.TextTrimming == TextTrimming.None)
        .Where(t => IsCut(t, root))
        .Select(t => t.Text)
        .ToArray();

    [Theory]
    [MemberData(nameof(Widths))]
    public void Today_tiles_show_in_full(string theme, double width) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var window = Show(UiThread.Tracker(), width);
        var view = (TodayView)window.SectionHost.Content;

        var values = Descendants<TileGrid>(view).Single().Children.Cast<Border>()
            .Select(tile => Descendants<TextBlock>(tile).Last())
            .ToArray();
        values.Should().HaveCount(4);
        foreach (var value in values)
        {
            NaturalWidth(value).Should().BeLessOrEqualTo(value.ActualWidth, $"{value.Text} shows in full");
            IsCut(value, view).Should().BeFalse(value.Text);
        }
        CutTexts(view).Should().BeEmpty();
        window.Hide();
    });

    [Theory]
    [MemberData(nameof(Widths))]
    public void Today_during_a_long_walk_shows_every_text(string theme, double width) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = WalkingTracker();
        var window = Show(tracker, width);
        var view = (TodayView)window.SectionHost.Content;
        ((TodayViewModel)view.DataContext).HasWalk.Should().BeTrue();

        CutTexts(view).Should().BeEmpty();
        IsCut(view.ShareButton, view).Should().BeFalse("Share fits next to the title");
        IsCut(view.MoreButton, view).Should().BeFalse("the share menu button fits next to the title");
        window.Hide();
        File.Delete(SettingsStore.SettingsPath);
    });

    [Fact]
    public void A_usual_week_shows_its_four_totals_in_one_row_at_the_narrowest_width() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        // An hour and a half on each of the last five days.
        for (var i = 0; i < 5; i++)
        {
            var start = DateTime.Today.AddDays(-i).AddHours(9);
            tracker.Repository.Insert(new Walk(0, start, start.AddMinutes(90), 5400, 7200, 9000, 300));
        }
        tracker.ReloadToday();
        var window = Show(tracker, 760);

        window.ShowSection("History");
        window.UpdateLayout();
        var history = (HistoryView)window.SectionHost.Content;
        Descendants<TileGrid>(history).First().Columns.Should().Be(4);
        window.Hide();
    });

    [Theory]
    [MemberData(nameof(Widths))]
    public void History_and_Settings_show_every_text(string theme, double width) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        tracker.Settings.Units = new UnitPrefs(DistanceUnit.Mile, EnergyUnit.Beer);
        // A long walk every day of the month, so the month totals are as long as they get.
        var first = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1, 7, 0, 0);
        for (var day = first; day.Date <= DateTime.Today; day = day.AddDays(1))
            tracker.Repository.Insert(new Walk(0, day, day.AddHours(9.9), 35640, 39000, 48000, 2400));
        tracker.ReloadToday();
        var window = Show(tracker, width);

        window.ShowSection("History");
        window.UpdateLayout();
        var history = (HistoryView)window.SectionHost.Content;
        CutTexts(history).Should().BeEmpty();
        ((HistoryViewModel)history.DataContext).IsMonth = true;
        window.UpdateLayout();
        CutTexts(history).Should().BeEmpty();

        window.ShowSection("Settings");
        window.UpdateLayout();
        CutTexts((FrameworkElement)window.SectionHost.Content).Should().BeEmpty();
        window.Hide();
    });

    [Theory]
    [InlineData("Settings", 760)]
    [InlineData("Settings", 1040)]
    [InlineData("Settings", 1600)]
    [InlineData("Settings", 1800)]
    [InlineData("Today", 1800)]
    [InlineData("History", 1800)]
    public void The_page_column_grows_up_to_its_maximum_and_then_stays_centred(string section, double width) =>
        UiThread.Run(() =>
        {
            UiThread.UseTheme("Light");
            // Windows keeps a window narrower than the screen. CI sets its screen to 1920 x 1080 for this test.
            SystemParameters.PrimaryScreenWidth.Should().BeGreaterThanOrEqualTo(width, "the window must fit on the screen");
            var window = Show(UiThread.Tracker(), width);
            window.ShowSection(section);
            window.UpdateLayout();
            var view = (FrameworkElement)window.SectionHost.Content;
            var column = (FrameworkElement)view.FindName("Column");
            var room = ((FrameworkElement)VisualTreeHelper.GetParent(column)).ActualWidth;
            var max = (double)Application.Current.Resources["PageMaxWidth"];

            column.ActualWidth.Should().BeApproximately(Math.Min(room, max), 0.5);
            if (width >= 1600)
                column.ActualWidth.Should().Be(max, "a wide window leaves room on both sides");
            else
                room.Should().BeLessThan(max, "a narrow window gives the column all of its room");
            var left = column.TransformToAncestor((Visual)VisualTreeHelper.GetParent(column)).Transform(new Point()).X;
            left.Should().BeApproximately((room - column.ActualWidth) / 2, 0.5, "the column is centred");
            var title = Descendants<TextBlock>(column).First(t => t.Text == section);
            title.TransformToAncestor(column).Transform(new Point()).X.Should().Be(0, "the title lines up with the column");
            CutTexts(view).Should().BeEmpty();
            window.Hide();
        });
}
