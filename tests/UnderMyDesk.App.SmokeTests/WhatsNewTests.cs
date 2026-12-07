using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Notes;

namespace UnderMyDesk.App.SmokeTests;

/// <summary>The notes of a waiting update and of the running version, and the bar after an update.</summary>
public class WhatsNewTests
{
    const string Notes = """
        Walks now remember the weather.

        ### Fixed

        - The overlay stays **on top** after sleep.
        - `--log-frames` logs again.
        - Details are in [the guide](https://example.com/guide).
        """;

    static MainWindow NewWindow(Updater updater, TrackerService? tracker = null, double width = 1040)
    {
        var window = new MainWindow(tracker ?? UiThread.NewTracker([UiThread.Urtm028]), updater)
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

    static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    static void Click(Hyperlink link) => link.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent));

    static void PressEscape(MainWindow window) =>
        window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, Key.Escape)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent,
        });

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

    static string Plain(TextBlock text) => new TextRange(text.ContentStart, text.ContentEnd).Text;

    static Hyperlink[] Links(WhatsNewView view) =>
        Descendants<TextBlock>(view.Body).SelectMany(t => t.Inlines.OfType<Hyperlink>()).ToArray();

    static bool IsInside(object? element, UIElement container) => element switch
    {
        UIElement ui => container.IsAncestorOf(ui),
        ContentElement content => IsInside(LogicalTreeHelper.GetParent(content), container),
        _ => false,
    };

    static TrackerService TrackerThatSaw(string? version)
    {
        var tracker = UiThread.NewTracker([UiThread.Urtm028]);
        tracker.Settings.NotesSeenVersion = version;
        return tracker;
    }

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void After_an_update_from_1_0_0_the_window_says_so_until_the_bar_is_closed(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var tracker = TrackerThatSaw(null);
        var window = NewWindow(Updater.NotInstalled, tracker);

        foreach (var section in new[] { "Today", "History", "Settings" })
        {
            window.ShowSection(section);
            window.UpdatedBar.Visibility.Should().Be(Visibility.Visible, section);
        }
        window.UpdatedText.Text.Should().Be($"Under My Desk was updated to {AppInfo.Version}.");
        window.UpdatedNotesButton.Content.Should().Be("What's new");

        Click(window.UpdatedCloseButton);
        window.UpdatedBar.Visibility.Should().Be(Visibility.Collapsed);
        tracker.NotesSeenVersion.Should().Be(AppInfo.Version);
        window.Close();
    });

    // A source build is 0.0.0-dev, older than any version a user could have seen, so only "never seen" shows the bar
    // here. WhatsNewNoticeTests covers the ordering of real versions.
    [Theory]
    [InlineData(null, true)]
    [InlineData("current", false)]
    [InlineData("99.0.0", false)]
    public void The_updated_bar_shows_only_while_this_version_is_newer_than_the_notes_seen(string? seen, bool shown) =>
        UiThread.Run(() =>
        {
            UiThread.UseTheme("Light");
            var window = NewWindow(Updater.NotInstalled, TrackerThatSaw(seen == "current" ? AppInfo.Version : seen));
            window.UpdatedBar.IsVisible.Should().Be(shown);
            window.Close();
        });

    [Fact]
    public void Both_bars_can_show_at_once() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = NewWindow(Updater.ReadyForTests("99.0.0"), TrackerThatSaw(null));
        window.UpdatedBar.IsVisible.Should().BeTrue();
        window.UpdateBar.IsVisible.Should().BeTrue();
        window.UpdatedBar.Margin.Bottom.Should().BeLessThan(window.UpdateBar.Margin.Bottom);
        window.Close();
    });

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void The_update_bar_opens_the_notes_of_the_update(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var window = NewWindow(Updater.ReadyForTests("1.1.0", Notes));
        var opened = new List<string>();
        window.WhatsNew.OpenLink = opened.Add;
        window.UpdateNotesButton.Content.Should().Be("What's new");
        Grid.GetColumn(window.UpdateNotesButton).Should().BeLessThan(Grid.GetColumn(window.UpdateRestartButton));

        window.UpdateNotesButton.Focus();
        Click(window.UpdateNotesButton);
        window.UpdateLayout();

        window.IsWhatsNewOpen.Should().BeTrue();
        window.WhatsNew.TitleText.Text.Should().Be("What's new in 1.1.0");
        AutomationProperties.GetName(window.WhatsNew).Should().Be("What's new in 1.1.0");
        UIElementAutomationPeer.CreatePeerForElement(window.WhatsNew).GetLocalizedControlType().Should().Be("dialog");
        window.WhatsNew.RestartButton.IsVisible.Should().BeTrue();
        window.WhatsNew.RestartButton.Content.Should().Be("Restart now");
        window.WhatsNew.LaterButton.IsVisible.Should().BeTrue();
        window.WhatsNew.DoneButton.IsVisible.Should().BeFalse();
        FocusManager.GetFocusedElement(window).Should().BeSameAs(window.WhatsNew.LaterButton, "focus moves in, not onto the restart");

        // A paragraph, a heading and three bullets, one with a link.
        var body = window.WhatsNew.Body.Children.Cast<FrameworkElement>().ToArray();
        body.Should().HaveCount(5);
        body.OfType<Grid>().Should().HaveCount(3);
        Plain((TextBlock)body[1]).Should().Be("Fixed");
        Descendants<TextBlock>(window.WhatsNew.Body).Select(Plain).Should()
            .Contain(["The overlay stays on top after sleep.", "--log-frames logs again."]);
        var link = Links(window.WhatsNew).Single();
        new TextRange(link.ContentStart, link.ContentEnd).Text.Should().Be("the guide");
        Click(link);
        opened.Should().Equal("https://example.com/guide");

        PressEscape(window);
        window.IsWhatsNewOpen.Should().BeFalse("Escape closes it");
        FocusManager.GetFocusedElement(window).Should().BeSameAs(window.UpdateNotesButton, "focus goes back");
        window.Close();
    });

    [Fact]
    public void Tab_stays_inside_the_notes() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = NewWindow(Updater.ReadyForTests("1.1.0", Notes));
        window.ShowWhatsNew(ViewModels.WhatsNewNotes.ForUpdate("1.1.0", Notes));
        window.UpdateLayout();

        var visited = new HashSet<object>();
        for (var i = 0; i < 8; i++)
        {
            var focused = FocusManager.GetFocusedElement(window);
            IsInside(focused, window.WhatsNew).Should().BeTrue($"step {i}: {focused}");
            visited.Add(focused!);
            var request = new TraversalRequest(FocusNavigationDirection.Next);
            (focused as UIElement)?.MoveFocus(request);
            (focused as ContentElement)?.MoveFocus(request);
        }
        // The close button, the link, Restart now and Later.
        visited.Should().HaveCount(4);
        window.CloseWhatsNew();
        window.Close();
    });

    [Fact]
    public void An_update_without_notes_links_its_release_page() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = NewWindow(Updater.ReadyForTests("1.1.0"));
        var opened = new List<string>();
        window.WhatsNew.OpenLink = opened.Add;

        Click(window.UpdateNotesButton);

        var text = (TextBlock)window.WhatsNew.Body.Children.Cast<UIElement>().Single();
        Plain(text).Should().Be("The notes for this version are on GitHub.");
        Click(Links(window.WhatsNew).Single());
        opened.Should().Equal("https://github.com/hoferan/under-my-desk/releases/tag/v1.1.0");
        window.CloseWhatsNew();
        window.Close();
    });

    [Fact]
    public void Open_notes_follow_the_waiting_update() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var updater = Updater.ReadyForTests("1.1.0", Notes);
        var window = NewWindow(updater);
        Click(window.UpdateNotesButton);

        updater.NewVersion = "1.1.1";
        window.WhatsNew.TitleText.Text.Should().Be("What's new in 1.1.1");

        Click(window.WhatsNew.RestartButton);
        window.IsWhatsNewOpen.Should().BeFalse("Restart now closes it; nothing was downloaded, so nothing restarts");

        Click(window.UpdateNotesButton);
        updater.State = UpdateState.UpToDate;
        window.IsWhatsNewOpen.Should().BeFalse("the update is gone");
        window.Close();
    });

    [Fact]
    public void The_updated_bar_opens_the_notes_of_this_version_and_goes_away() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var tracker = TrackerThatSaw(null);
        var window = NewWindow(Updater.NotInstalled, tracker);
        window.UpdatedNotesButton.Focus();

        Click(window.UpdatedNotesButton);

        window.IsWhatsNewOpen.Should().BeTrue();
        window.WhatsNew.TitleText.Text.Should().Be($"What's new in {AppInfo.Version}");
        window.WhatsNew.DoneButton.IsVisible.Should().BeTrue();
        window.WhatsNew.RestartButton.IsVisible.Should().BeFalse();
        window.UpdatedBar.Visibility.Should().Be(Visibility.Collapsed);
        tracker.NotesSeenVersion.Should().Be(AppInfo.Version);

        // A test build embeds no notes, so the view links to the release instead.
        AppInfo.ReleaseNotes.Should().BeEmpty();
        var body = window.WhatsNew.Body.Children.Cast<UIElement>().Should().ContainSingle().Subject;
        var link = ((TextBlock)body).Inlines.OfType<Hyperlink>().Should().ContainSingle().Subject;
        link.ToolTip.Should().Be(AppInfo.ReleaseUrl(AppInfo.Version));

        Click(window.WhatsNew.DoneButton);
        window.IsWhatsNewOpen.Should().BeFalse();
        FocusManager.GetFocusedElement(window).Should().BeSameAs(window.TodayNav, "the bar's button is gone");
        window.Close();
    });

    [Theory]
    [InlineData("1.2.0", "https://github.com/hoferan/under-my-desk/releases/tag/v1.2.0")]
    [InlineData("1.2.0-next.3", "https://github.com/hoferan/under-my-desk/releases/tag/v1.2.0-next.3")]
    [InlineData("0.0.0-dev", "https://github.com/hoferan/under-my-desk/releases")]
    public void A_build_from_source_links_the_releases_page(string version, string url) =>
        WhatsNewNotes.ForCurrent(version, "").ReleaseUrl.Should().Be(url);

    [Fact]
    public void ForCurrent_parses_the_notes_it_is_given()
    {
        var notes = WhatsNewNotes.ForCurrent("1.2.0-next.3", "A.\n\n### All changes since v1.1.0\n\n- fix: a (#7)");

        notes.Blocks.Select(b => b.Kind).Should().Equal(BlockKind.Paragraph, BlockKind.Heading, BlockKind.Bullet);
        notes.Title.Should().Be("What's new in 1.2.0-next.3");
    }

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void About_links_to_the_notes(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var window = NewWindow(Updater.NotInstalled);
        window.ShowSection("About");
        var settings = (SettingsView)window.SectionHost.Content;
        new TextRange(settings.ReleaseNotesLink.ContentStart, settings.ReleaseNotesLink.ContentEnd).Text
            .Should().Be("Release notes");

        Click(settings.WhatsNewLink);

        window.IsWhatsNewOpen.Should().BeTrue();
        window.WhatsNew.TitleText.Text.Should().Be($"What's new in {AppInfo.Version}");
        PressEscape(window);
        window.IsWhatsNewOpen.Should().BeFalse();
        window.Close();
    });

    [Theory]
    [InlineData("Light", 760)]
    [InlineData("Dark", 760)]
    [InlineData("Light", 1040)]
    [InlineData("Dark", 1040)]
    public void The_notes_cover_the_window_and_the_open_menu(string theme, double width) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var window = NewWindow(Updater.ReadyForTests("1.1.0", Notes), width: width);
        if (width < MainWindow.CompactBelow)
        {
            window.PaneToggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            window.IsPaneOpen.Should().BeTrue();
        }

        Click(window.UpdateNotesButton);
        window.UpdateLayout();

        window.IsPaneOpen.Should().BeFalse("opening the notes closes the menu");
        Panel.GetZIndex(window.WhatsNew).Should().BeGreaterThan(Panel.GetZIndex(window.Pane));
        var root = (FrameworkElement)window.Content;
        window.WhatsNew.ActualWidth.Should().Be(root.ActualWidth);
        window.WhatsNew.TranslatePoint(new Point(), root).Y.Should().Be(window.TitleBar.ActualHeight);
        var card = window.WhatsNew.Card;
        card.ActualWidth.Should().BeLessOrEqualTo(560).And.BeGreaterThan(400);
        var box = card.TransformToAncestor(window.WhatsNew).TransformBounds(new Rect(card.RenderSize));
        box.Left.Should().BeGreaterThan(0);
        box.Right.Should().BeLessThan(window.WhatsNew.ActualWidth);
        box.Top.Should().BeGreaterThan(0);
        box.Bottom.Should().BeLessThan(window.WhatsNew.ActualHeight);
        window.CloseWhatsNew();
        window.Close();
    });

    [Fact]
    public void Long_notes_scroll_inside_the_card() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var notes = string.Join("\n", Enumerable.Range(1, 60).Select(i => $"- Change number {i}."));
        var window = NewWindow(Updater.ReadyForTests("1.1.0", notes));
        window.Height = 620;
        Click(window.UpdateNotesButton);
        window.UpdateLayout();

        var card = window.WhatsNew.Card;
        card.ActualHeight.Should().BeLessThan(window.WhatsNew.ActualHeight);
        window.WhatsNew.Scroller.ScrollableHeight.Should().BeGreaterThan(0);
        window.WhatsNew.RestartButton.IsVisible.Should().BeTrue();
        window.CloseWhatsNew();
        window.Close();
    });

    [Fact]
    public void Hiding_the_window_closes_the_notes() => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var window = NewWindow(Updater.NotInstalled);
        window.ShowCurrentNotes();
        window.Hide();
        window.IsWhatsNewOpen.Should().BeFalse();
        window.Close();
    });
}
