using FluentAssertions;
using UnderMyDesk.Core.Notes;

namespace UnderMyDesk.Core.Tests.Notes;

public class ChangelogTests
{
    static NoteInline Text(string text) => new(InlineKind.Text, text);

    static NoteBlock Paragraph(params NoteInline[] inlines) => new(BlockKind.Paragraph, inlines);

    [Fact]
    public void Parses_headings_paragraphs_and_bullets()
    {
        var blocks = Changelog.Parse("### Fixed\n\nThe overlay\nstays put.\n\n- One.\n- Two\n  goes on.\n");

        blocks.Should().BeEquivalentTo(new[]
        {
            new NoteBlock(BlockKind.Heading, [Text("Fixed")]),
            Paragraph(Text("The overlay stays put.")),
            new NoteBlock(BlockKind.Bullet, [Text("One.")]),
            new NoteBlock(BlockKind.Bullet, [Text("Two goes on.")]),
        }, o => o.WithStrictOrdering());
    }

    [Fact]
    public void A_blank_line_separates_paragraphs() =>
        Changelog.Parse("One.\n\nTwo.").Should().HaveCount(2);

    [Fact]
    public void A_nested_bullet_becomes_a_bullet_of_its_own() =>
        Changelog.Parse("- One.\n  - Two.").Select(b => b.Kind).Should().Equal(BlockKind.Bullet, BlockKind.Bullet);

    [Fact]
    public void Parses_bold_code_and_links() =>
        Changelog.Parse("Use **Restart now** or `--updated`, see [the docs](https://example.com/a?b=1).")
            .Single().Inlines.Should().BeEquivalentTo(new[]
            {
                Text("Use "),
                new NoteInline(InlineKind.Bold, "Restart now"),
                Text(" or "),
                new NoteInline(InlineKind.Code, "--updated"),
                Text(", see "),
                new NoteInline(InlineKind.Link, "the docs", new Uri("https://example.com/a?b=1")),
                Text("."),
            }, o => o.WithStrictOrdering());

    [Fact]
    public void Http_links_count_too() =>
        Changelog.Parse("[site](http://example.com)").Single().Inlines.Single()
            .Should().Be(new NoteInline(InlineKind.Link, "site", new Uri("http://example.com")));

    [Theory]
    [InlineData("[docs](docs/adding-a-pad.md)")]
    [InlineData("[run](file:///C:/Windows/notepad.exe)")]
    [InlineData("[x](javascript:alert(1))")]
    public void A_link_that_is_not_http_keeps_only_its_text(string markdown)
    {
        var inlines = Changelog.Parse(markdown).Single().Inlines;
        inlines.Should().OnlyContain(i => i.Kind == InlineKind.Text && i.Url == null);
        string.Concat(inlines.Select(i => i.Text)).Should().StartWith(markdown[1..markdown.IndexOf(']')]);
    }

    [Theory]
    [InlineData("A [broken link](https://example.com")]
    [InlineData("A [broken] (https://example.com)")]
    [InlineData("An [unclosed link")]
    [InlineData("Some **bold that never ends")]
    [InlineData("A `tick that never ends")]
    [InlineData("Empty **** markers")]
    public void Malformed_syntax_stays_plain_text(string markdown) =>
        Changelog.Parse(markdown).Should().BeEquivalentTo(new[] { Paragraph(Text(markdown)) });

    [Theory]
    [InlineData("#### Deeper heading")]
    [InlineData("* Star bullet")]
    [InlineData("1. Numbered")]
    [InlineData("> Quote")]
    [InlineData("<b>html</b>")]
    public void Syntax_outside_the_subset_stays_plain_text(string markdown) =>
        Changelog.Parse(markdown).Should().BeEquivalentTo(new[] { Paragraph(Text(markdown)) });

    [Fact]
    public void Nothing_parses_to_nothing()
    {
        Changelog.Parse("").Should().BeEmpty();
        Changelog.Parse(" \n\n ").Should().BeEmpty();
    }
}
