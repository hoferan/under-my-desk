using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using UnderMyDesk.Core.Notes;

namespace UnderMyDesk.Core.Tests.Notes;

public class ChangelogTests
{
    const string Sample = """
        # Changelog

        What changed in each release.

        ## Unreleased

        - Something new.

        ## 1.0.10 (2027-03-01)

        Tenth patch.

        ## 1.0.1 (2027-01-10)

        ### Fixed

        - First patch.
        - Another fix.

        ## 1.0.0 (2026-12-07)

        The first release.
        """;

    static NoteInline Text(string text) => new(InlineKind.Text, text);

    static NoteBlock Paragraph(params NoteInline[] inlines) => new(BlockKind.Paragraph, inlines);

    [Fact]
    public void Finds_the_first_section() =>
        Changelog.Section(Sample, "Unreleased").Should().Be("- Something new.");

    [Fact]
    public void Finds_a_section_in_the_middle() =>
        Changelog.Section(Sample, "1.0.1").Should().Be("### Fixed\n\n- First patch.\n- Another fix.");

    [Fact]
    public void Finds_the_last_section() =>
        Changelog.Section(Sample, "1.0.0").Should().Be("The first release.");

    [Fact]
    public void A_version_does_not_match_a_longer_one_that_starts_with_it()
    {
        Changelog.Section(Sample, "1.0.10").Should().Be("Tenth patch.");
        Changelog.Section(Sample, "1.0").Should().BeNull();
        Changelog.Section(Sample, "1.0.1").Should().NotContain("Tenth");
    }

    [Fact]
    public void A_missing_version_has_no_section() =>
        Changelog.Section(Sample, "2.0.0").Should().BeNull();

    [Fact]
    public void Unreleased_matches_in_any_case() =>
        Changelog.Section(Sample, "unreleased").Should().Be("- Something new.");

    [Theory]
    [InlineData("## Unreleased\n\n## 1.0.0 (2026-12-07)\n\nFirst.")]
    [InlineData("## Unreleased\n   \n\t\n## 1.0.0 (2026-12-07)\n\nFirst.")]
    [InlineData("# Changelog\n\n## Unreleased")]
    public void An_empty_section_counts_as_missing(string markdown) =>
        Changelog.Section(markdown, "Unreleased").Should().BeNull();

    [Fact]
    public void Windows_line_ends_are_read_too() =>
        Changelog.Section("## 1.0.0 (2026-12-07)\r\n\r\n- One.\r\n- Two.\r\n", "1.0.0").Should().Be("- One.\n- Two.");

    [Fact]
    public void A_subheading_does_not_end_the_section() =>
        Changelog.Section("## 1.0.0\n\n### Fixed\n\n- One.\n\n### Added\n\n- Two.", "1.0.0")
            .Should().Be("### Fixed\n\n- One.\n\n### Added\n\n- Two.");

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

    static string RepoFile(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, name);
            if (File.Exists(path) && File.Exists(Path.Combine(dir.FullName, "UnderMyDesk.sln")))
                return path;
        }
        throw new FileNotFoundException(name);
    }

    [Fact]
    public void The_changelog_keeps_its_format()
    {
        var lines = File.ReadAllLines(RepoFile("CHANGELOG.md"));
        lines[0].Should().Be("# Changelog");
        var headings = lines.Where(l => l.StartsWith("## ")).ToArray();
        headings[0].Should().Be("## Unreleased");
        var versions = headings.Skip(1).Select(h =>
        {
            h.Should().MatchRegex(@"^## \d+\.\d+\.\d+(-[0-9A-Za-z.-]+)? \(\d{4}-\d{2}-\d{2}\)$");
            return Version.Parse(Regex.Match(h, @"\d+\.\d+\.\d+").Value);
        }).ToArray();
        versions.Should().NotBeEmpty().And.BeInDescendingOrder().And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void Every_release_in_the_changelog_parses_into_plain_blocks()
    {
        var markdown = File.ReadAllText(RepoFile("CHANGELOG.md"));
        var names = Regex.Matches(markdown, @"^## (\S+)", RegexOptions.Multiline).Select(m => m.Groups[1].Value);
        foreach (var name in names.Where(n => n != "Unreleased"))
        {
            var body = Changelog.Section(markdown, name);
            body.Should().NotBeNull(name);
            var blocks = Changelog.Parse(body!);
            blocks.Should().NotBeEmpty(name);
            // Leftover markers mean the parser did not understand something.
            blocks.SelectMany(b => b.Inlines).Where(i => i.Kind == InlineKind.Text)
                .Should().NotContain(i => i.Text.Contains("**") || i.Text.Contains("](") || i.Text.Contains('`'), name);
        }
    }

    [Fact]
    public void The_version_being_built_has_notes()
    {
        var version = XDocument.Load(RepoFile("Directory.Build.props")).Descendants("Version").Single().Value;
        Changelog.Section(File.ReadAllText(RepoFile("CHANGELOG.md")), version).Should().NotBeNull();
    }
}
