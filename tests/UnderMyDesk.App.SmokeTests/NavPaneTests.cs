using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.App.Views;

namespace UnderMyDesk.App.SmokeTests;

public class NavPaneTests
{
    static MainWindow Show(TrackerService tracker, double width = 1040)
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

    // Waits for the width animation to end with the pane at the given width.
    static void Settle(MainWindow window, double paneWidth) =>
        UiThread.WaitUntil(() =>
        {
            window.UpdateLayout();
            return window.Pane.ActualWidth == paneWidth;
        });

    // Other test classes may write settings.json while this one waits for the layout, so only the menu setting counts.
    static bool SavedNavCollapsed()
    {
        try
        {
            return File.ReadAllText(SettingsStore.SettingsPath).Contains("\"NavCollapsed\": true");
        }
        catch (IOException)
        {
            return false;
        }
    }

    static void Toggle(MainWindow window) =>
        window.PaneToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    static RadioButton[] Items(MainWindow window) => [window.TodayNav, window.HistoryNav, window.SettingsNav];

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

    static void Close(MainWindow window, TrackerService tracker)
    {
        tracker.SetNavCollapsed(false);
        // Closing only hides the main window.
        window.Hide();
        File.Delete(SettingsStore.SettingsPath);
    }

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void Each_item_shows_its_icon(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker([]);
        var window = Show(tracker);

        var expected = new[] { "", "", "" };
        foreach (var (item, glyph) in Items(window).Zip(expected))
        {
            var icon = Descendants<TextBlock>(item).First();
            icon.Text.Should().Be(glyph);
            icon.FontFamily.Source.Should().StartWith("Segoe Fluent Icons");
            icon.FontSize.Should().Be(16);
            icon.IsVisible.Should().BeTrue();
        }
        window.PaneToggle.Focusable.Should().BeTrue();
        Close(window, tracker);
    });

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void Toggle_collapses_to_icons_and_back(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker([]);
        var window = Show(tracker);
        window.Pane.ActualWidth.Should().Be(MainWindow.ExpandedPaneWidth);
        window.PaneToggle.ToolTip.Should().Be("Collapse menu");
        AutomationProperties.GetName(window.PaneToggle).Should().Be("Collapse menu");
        Items(window).Should().OnlyContain(item => item.ToolTip == null);

        Toggle(window);
        Settle(window, MainWindow.CompactPaneWidth);
        window.IsPaneCompact.Should().BeTrue();
        window.Pane.ActualWidth.Should().Be(MainWindow.CompactPaneWidth);
        window.PaneSpace.ActualWidth.Should().Be(MainWindow.CompactPaneWidth);
        window.PaneToggle.ToolTip.Should().Be("Expand menu");
        AutomationProperties.GetName(window.PaneToggle).Should().Be("Expand menu");
        Items(window).Select(item => item.ToolTip).Should().Equal("Today", "History", "Settings");
        window.TodayNav.IsChecked.Should().BeTrue();
        Descendants<Border>(window.TodayNav).Should().Contain(b => b.Width == 3 && b.IsVisible, "the accent bar stays");
        window.SettingsNav.TranslatePoint(new Point(), window.Pane).Y
            .Should().BeGreaterThan(window.Pane.ActualHeight - 60, "Settings stays at the bottom");

        Toggle(window);
        Settle(window, MainWindow.ExpandedPaneWidth);
        window.IsPaneCompact.Should().BeFalse();
        window.Pane.ActualWidth.Should().Be(MainWindow.ExpandedPaneWidth);
        Items(window).Should().OnlyContain(item => item.ToolTip == null);
        Close(window, tracker);
    });

    [Fact]
    public void Toggle_comes_before_the_items_in_tab_order() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([]);
        var window = Show(tracker);
        window.PaneToggle.Focus().Should().BeTrue();
        window.PaneToggle.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        Keyboard.FocusedElement.Should().BeSameAs(window.TodayNav);
        Close(window, tracker);
    });

    [Fact]
    public void Collapsed_menu_is_saved_and_restored() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([]);
        var window = Show(tracker);
        Toggle(window);
        tracker.NavCollapsed.Should().BeTrue();
        SettingsStore.Load().NavCollapsed.Should().BeTrue();
        window.Hide();

        var reopened = Show(tracker);
        reopened.IsPaneCompact.Should().BeTrue();
        reopened.Pane.ActualWidth.Should().Be(MainWindow.CompactPaneWidth, "a new window starts collapsed, unanimated");
        Close(reopened, tracker);
    });

    [Fact]
    public void Narrow_window_compacts_without_changing_the_setting() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([]);
        var window = Show(tracker);

        window.Width = MainWindow.CompactBelow - 100;
        Settle(window, MainWindow.CompactPaneWidth);
        window.IsPaneCompact.Should().BeTrue();
        window.Pane.ActualWidth.Should().Be(MainWindow.CompactPaneWidth);
        tracker.NavCollapsed.Should().BeFalse();
        window.PaneToggle.ToolTip.Should().Be("Expand menu");

        // The toggle opens the menu over the content and leaves the setting alone.
        Toggle(window);
        Settle(window, MainWindow.ExpandedPaneWidth);
        window.IsPaneOpen.Should().BeTrue();
        window.Pane.ActualWidth.Should().Be(MainWindow.ExpandedPaneWidth);
        window.PaneSpace.ActualWidth.Should().Be(MainWindow.CompactPaneWidth);
        window.PaneBackdrop.IsVisible.Should().BeTrue();
        tracker.NavCollapsed.Should().BeFalse();
        SavedNavCollapsed().Should().BeFalse();

        window.ShowSection("History");
        window.IsPaneOpen.Should().BeFalse("picking a section closes the menu");
        window.IsPaneCompact.Should().BeTrue();

        Toggle(window);
        window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, Key.Escape)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        });
        window.IsPaneOpen.Should().BeFalse("Escape closes the menu");

        window.Width = 1040;
        Settle(window, MainWindow.ExpandedPaneWidth);
        window.IsPaneCompact.Should().BeFalse("a wide window goes back to the setting");
        window.Pane.ActualWidth.Should().Be(MainWindow.ExpandedPaneWidth);

        tracker.SetNavCollapsed(true);
        window.Width = MainWindow.CompactBelow - 100;
        window.UpdateLayout();
        window.Width = 1040;
        Settle(window, MainWindow.CompactPaneWidth);
        window.IsPaneCompact.Should().BeTrue("the collapsed setting holds in a wide window");
        Close(window, tracker);
    });
}
