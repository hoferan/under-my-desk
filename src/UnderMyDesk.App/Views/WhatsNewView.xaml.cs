using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.Core.Notes;

namespace UnderMyDesk.App.Views;

/// <summary>
/// The notes of a version on a card over the main window. The window opens and closes it, see
/// <see cref="MainWindow.ShowWhatsNew"/>.
/// </summary>
public partial class WhatsNewView : UserControl
{
    public WhatsNewView() => InitializeComponent();

    internal WhatsNewNotes? Notes { get; private set; }

    /// <summary>Opens a link of the notes. Tests replace it, so no browser opens.</summary>
    internal Action<string> OpenLink { get; set; } = Shell.Open;

    /// <summary>The close button, Later, Close.</summary>
    public event Action? CloseRequested;

    public event Action? RestartRequested;

    /// <summary>The button that gets focus when the view opens: Later or Close, never the restart.</summary>
    internal Button StartButton => Notes?.IsUpdate == true ? LaterButton : DoneButton;

    public void Show(WhatsNewNotes notes)
    {
        Notes = notes;
        TitleText.Text = notes.Title;
        AutomationProperties.SetName(this, notes.Title);
        RestartButton.Visibility = LaterButton.Visibility = notes.IsUpdate ? Visibility.Visible : Visibility.Collapsed;
        DoneButton.Visibility = notes.IsUpdate ? Visibility.Collapsed : Visibility.Visible;
        Body.Children.Clear();
        if (notes.Blocks.Count == 0)
            Body.Children.Add(NoNotes(notes.ReleaseUrl));
        else
            foreach (var block in notes.Blocks)
                Body.Children.Add(Render(block, Body.Children.Count == 0));
        Scroller.ScrollToHome();
    }

    FrameworkElement NoNotes(string url)
    {
        var text = Paragraph();
        text.Inlines.Add(new Run("The notes for this version are "));
        text.Inlines.Add(Link("on GitHub", new Uri(url)));
        text.Inlines.Add(new Run("."));
        return text;
    }

    FrameworkElement Render(NoteBlock block, bool first)
    {
        switch (block.Kind)
        {
            case BlockKind.Heading:
                var heading = new TextBlock
                {
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, first ? 0 : 10, 0, 8),
                };
                AddInlines(heading, block.Inlines);
                AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
                return heading;
            case BlockKind.Bullet:
                var text = Paragraph();
                text.Margin = new Thickness(0);
                AddInlines(text, block.Inlines);
                var dot = new TextBlock { Text = "•", Width = 16, FontSize = 14 };
                dot.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
                Grid.SetColumn(text, 1);
                return new Grid
                {
                    Margin = new Thickness(0, 0, 0, 6),
                    ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition() },
                    Children = { dot, text },
                };
            default:
                var paragraph = Paragraph();
                AddInlines(paragraph, block.Inlines);
                return paragraph;
        }
    }

    static TextBlock Paragraph() =>
        new() { FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };

    void AddInlines(TextBlock text, IEnumerable<NoteInline> inlines)
    {
        foreach (var inline in inlines)
        {
            text.Inlines.Add(inline.Kind switch
            {
                InlineKind.Bold => new Run(inline.Text) { FontWeight = FontWeights.SemiBold },
                InlineKind.Code => Code(inline.Text),
                InlineKind.Link when inline.Url is { } url => Link(inline.Text, url),
                _ => new Run(inline.Text),
            });
        }
    }

    static Run Code(string text)
    {
        var run = new Run(text) { FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 13 };
        run.SetResourceReference(TextElement.BackgroundProperty, "SurfaceHover");
        return run;
    }

    Hyperlink Link(string text, Uri url)
    {
        var link = new Hyperlink(new Run(text)) { ToolTip = url.AbsoluteUri };
        link.SetResourceReference(StyleProperty, "Link");
        link.Click += (_, _) => OpenLink(url.AbsoluteUri);
        return link;
    }

    void Close_Click(object sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    void Restart_Click(object sender, RoutedEventArgs e) => RestartRequested?.Invoke();

    // The notes take no focus of their own, so the keys that scroll work from the buttons and links too.
    void Card_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None)
            return;
        Action? scroll = e.Key switch
        {
            Key.Up => Scroller.LineUp,
            Key.Down => Scroller.LineDown,
            Key.PageUp => Scroller.PageUp,
            Key.PageDown => Scroller.PageDown,
            Key.Home => Scroller.ScrollToHome,
            Key.End => Scroller.ScrollToEnd,
            _ => null,
        };
        if (scroll is null)
            return;
        scroll();
        e.Handled = true;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new DialogPeer(this);

    sealed class DialogPeer(WhatsNewView owner) : UserControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetLocalizedControlTypeCore() => "dialog";
    }
}
