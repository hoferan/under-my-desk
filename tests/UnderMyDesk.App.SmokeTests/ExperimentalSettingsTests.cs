using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Features;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>The preview builds switch and the Experimental group of Settings.</summary>
public class ExperimentalSettingsTests
{
    static readonly FeatureFlag Summary = new("weekly-summary", "Weekly summary",
        "A card on the Today page with this week's walks.", FeatureStage.Experimental);

    static readonly FeatureFlag Chart = new("pace-chart", "Pace chart", "A chart of your pace.",
        FeatureStage.InDevelopment);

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

    static SettingsView Show(string theme, string version, out TrackerService tracker, out Features features,
        Updater? updater = null)
    {
        UiThread.UseTheme(theme);
        tracker = UiThread.NewTracker([UiThread.Urtm028]);
        features = new Features(tracker, [Summary, Chart], version);
        var view = new SettingsView(tracker, updater ?? Updater.NotInstalled, () => null, features: features);
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        UiThread.Layout(view);
        return view;
    }

    static void Click(CheckBox box, bool on)
    {
        box.SetCurrentValue(ToggleButton.IsCheckedProperty, on);
        box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void Without_listed_features_the_group_is_hidden(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var view = new SettingsView(tracker, Updater.NotInstalled, () => null,
            features: new Features(tracker, [], "1.2.0"));
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        UiThread.Layout(view);

        view.ExperimentalTitle.Visibility.Should().Be(Visibility.Collapsed);
        view.ExperimentalCard.Visibility.Should().Be(Visibility.Collapsed);
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
    });

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void A_release_lists_experimental_features_only(string theme) => UiThread.Run(() =>
    {
        var view = Show(theme, "1.2.0", out _, out _);

        view.ExperimentalTitle.Visibility.Should().Be(Visibility.Visible);
        view.ExperimentalCard.Visibility.Should().Be(Visibility.Visible);
        view.ExperimentalList.Items.Cast<object>().Should().ContainSingle()
            .Which.Should().BeOfType<FeatureRowViewModel>().Which.StageText.Should().Be("Experimental");
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
    });

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void A_preview_also_lists_features_in_development(string theme) => UiThread.Run(() =>
    {
        var view = Show(theme, "1.2.0-next.3", out _, out _);

        view.ExperimentalList.Items.Cast<FeatureRowViewModel>().Select(row => row.StageText)
            .Should().Equal("Experimental", "In development");
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
    });

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void The_all_switch_turns_every_row_on_and_locks_it(string theme) => UiThread.Run(() =>
    {
        var view = Show(theme, "1.2.0-next.3", out var tracker, out var features);
        view.ExperimentalAllBox.IsChecked.Should().BeFalse();

        Click(view.ExperimentalAllBox, true);
        UiThread.Layout(view);

        features.All.Should().BeTrue();
        tracker.Settings.ExperimentalAll.Should().BeTrue();
        var rows = view.ExperimentalList.Items.Cast<FeatureRowViewModel>().ToList();
        rows.Should().OnlyContain(row => row.IsOn && !row.IsEnabled);
        Descendants<CheckBox>(view.ExperimentalList).Should()
            .OnlyContain(box => box.IsChecked == true && !box.IsEnabled);

        Click(view.ExperimentalAllBox, false);
        UiThread.Layout(view);
        rows.Should().OnlyContain(row => !row.IsOn && row.IsEnabled);
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
    });

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void A_locked_switch_is_dimmed_and_has_no_hand_cursor(string theme) => UiThread.Run(() =>
    {
        var view = Show(theme, "1.2.0", out _, out var features);
        var box = Descendants<CheckBox>(view.ExperimentalList).Single();
        box.Opacity.Should().Be(1);
        box.Cursor.Should().Be(System.Windows.Input.Cursors.Hand);

        features.SetAll(true);
        UiThread.Layout(view);

        box.IsEnabled.Should().BeFalse();
        box.Opacity.Should().BeLessThan(1);
        box.Cursor.Should().Be(System.Windows.Input.Cursors.Arrow);
        view.ExperimentalAllBox.Opacity.Should().Be(1);

        features.SetAll(false);
        UiThread.Layout(view);
        box.Opacity.Should().Be(1);
        box.Cursor.Should().Be(System.Windows.Input.Cursors.Hand);
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
    });

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void A_row_switch_is_saved(string theme) => UiThread.Run(() =>
    {
        var view = Show(theme, "1.2.0", out var tracker, out var features);
        var box = Descendants<CheckBox>(view.ExperimentalList).Single();
        box.IsEnabled.Should().BeTrue();
        box.IsChecked.Should().BeFalse();

        Click(box, true);

        features.IsOn(Summary.Id).Should().BeTrue();
        tracker.Settings.ExperimentalOn.Should().Equal(Summary.Id);

        Click(box, false);
        features.IsOn(Summary.Id).Should().BeFalse();
        tracker.Settings.ExperimentalOn.Should().BeEmpty();
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
    });

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void A_switch_changed_elsewhere_shows_in_the_row(string theme) => UiThread.Run(() =>
    {
        var view = Show(theme, "1.2.0", out _, out var features);
        var box = Descendants<CheckBox>(view.ExperimentalList).Single();

        features.Set(Summary.Id, true);

        box.IsChecked.Should().BeTrue();
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
    });

    [Fact]
    public void Share_feedback_opens_the_form_for_the_feature() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var opened = new List<string>();
        var row = new FeatureRowViewModel(Summary, new Features(tracker, [Summary], "1.2.0"), opened.Add);

        row.ShareFeedbackCommand.Execute(null);

        opened.Should().Equal(
            "https://github.com/hoferan/under-my-desk/issues/new?template=experimental_feedback.yml&title=Feedback%3A%20Weekly%20summary");
    });

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void The_preview_switch_is_off_by_default_and_switches_the_feed(string theme) => UiThread.Run(() =>
    {
        var updater = Updater.NotInstalled;
        var before = updater.Previews;
        try
        {
            updater.Previews = false;
            var view = Show(theme, "1.2.0", out var tracker, out _, updater);
            view.PreviewBuildsBox.IsChecked.Should().BeFalse();
            view.PreviewBuildsBox.Style.Should().BeSameAs(Application.Current.FindResource("Switch"));
            Descendants<TextBlock>(view).Select(text => text.Text).Should()
                .Contain("Get preview builds")
                .And.Contain("Installs a new build after every change, before it is released. Previews may have bugs.");

            Click(view.PreviewBuildsBox, true);

            tracker.Settings.PreviewBuilds.Should().BeTrue();
            updater.Previews.Should().BeTrue();

            Click(view.PreviewBuildsBox, false);
            tracker.Settings.PreviewBuilds.Should().BeFalse();
            updater.Previews.Should().BeFalse();
            view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
        }
        finally
        {
            updater.Previews = before;
        }
    });

    [Fact]
    public void The_preview_switch_shows_the_saved_choice() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        tracker.SetPreviewBuilds(true);
        var view = new SettingsView(tracker, Updater.NotInstalled, () => null);
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

        view.PreviewBuildsBox.IsChecked.Should().BeTrue();
        view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
    });

    [Fact]
    public void The_main_window_gives_Settings_its_features() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        var window = new MainWindow(tracker, Updater.NotInstalled, new Features(tracker, [Summary], "1.2.0"));
        try
        {
            window.ShowSection("Settings");
            var settings = (SettingsView)window.SectionHost.Content;
            settings.ExperimentalList.Items.Cast<object>().Should().ContainSingle();
        }
        finally
        {
            window.Close();
        }
    });
}
