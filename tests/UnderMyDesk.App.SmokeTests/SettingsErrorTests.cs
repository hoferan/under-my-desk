using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Views;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>Errors in Settings: the goal box and a pad the app can't read.</summary>
public class SettingsErrorTests
{
    const ulong Home = 0x545000274406;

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

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void A_wrong_goal_is_shown_in_the_error_colour_and_announced(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var view = new SettingsView(tracker, Updater.NotInstalled, () => null);
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        UiThread.Layout(view);
        AutomationProperties.GetLiveSetting(view.GoalHint).Should().Be(AutomationLiveSetting.Assertive);
        AutomationProperties.GetHelpText(view.GoalBox).Should().Be("From 1,000 to 50,000 steps.");

        view.GoalBox.Text = "12";
        view.GoalBox.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));

        view.GoalHint.Text.Should().Be("Enter a number from 1,000 to 50,000.");
        view.GoalHint.Foreground.Should().BeSameAs(Application.Current.FindResource("Error"));
        view.GoalHint.Foreground.Should().NotBeSameAs(Application.Current.FindResource("Goal"));
        AutomationProperties.GetHelpText(view.GoalBox).Should().Be("Enter a number from 1,000 to 50,000.");
        tracker.DailyGoal.Should().Be(10000);

        view.GoalBox.Text = "8000";
        view.GoalBox.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
        tracker.DailyGoal.Should().Be(8000);
        view.GoalHint.Text.Should().Be("From 1,000 to 50,000 steps.");
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
    });

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void An_unsupported_pad_links_to_how_to_add_one(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        tracker.Pads.OnUnsupported(Home);
        var view = new SettingsView(tracker, Updater.NotInstalled, () => null);
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        UiThread.Layout(view);

        view.ViewModel.Rows.Single().IsUnsupported.Should().BeTrue();
        var hint = Descendants<TextBlock>(view.PadRows).Single(t => t.Name == "UnsupportedHint");
        hint.Visibility.Should().Be(Visibility.Visible);
        hint.Foreground.Should().BeSameAs(Application.Current.FindResource("Error"));
        var link = hint.Inlines.OfType<Hyperlink>().Single();
        link.Inlines.OfType<Run>().Single().Text.Should().Be("How to add a pad");
        link.Focusable.Should().BeTrue();
        AppInfo.AddingAPadUrl.Should().Be("https://github.com/hoferan/under-my-desk/blob/main/docs/adding-a-pad.md");
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
    });
}
