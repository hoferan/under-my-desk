using System.Text;
using System.Text.RegularExpressions;

namespace UnderMyDesk.Core.Notes;

public enum BlockKind
{
    Heading,
    Paragraph,
    Bullet,
}

public enum InlineKind
{
    Text,
    Bold,
    Code,
    Link,
}

/// <summary>A piece of text in a block. <see cref="Url"/> is set for links only, and is always http or https.</summary>
public sealed record NoteInline(InlineKind Kind, string Text, Uri? Url = null);

public sealed record NoteBlock(BlockKind Kind, IReadOnlyList<NoteInline> Inlines);

/// <summary>
/// Reads CHANGELOG.md: one <c>## Unreleased</c> or <c>## X.Y.Z (date)</c> section per release, written in a small
/// Markdown subset. <c>build/release-notes.ps1</c> finds sections by the same rules.
/// </summary>
public static partial class Changelog
{
    [GeneratedRegex(@"^##\s+(\S+)")]
    private static partial Regex SectionHeading();

    [GeneratedRegex(@"^#{1,2}\s")]
    private static partial Regex SectionEnd();

    /// <summary>
    /// The body of the section for <paramref name="version"/>, or "Unreleased", without its heading and the blank
    /// lines around it. Null when there is no such section or it holds only blank lines.
    /// </summary>
    public static string? Section(string markdown, string version)
    {
        var lines = Lines(markdown);
        var start = Array.FindIndex(lines, line =>
            SectionHeading().Match(line) is { Success: true } m
            && string.Equals(m.Groups[1].Value, version, StringComparison.OrdinalIgnoreCase));
        if (start < 0)
            return null;
        var end = start + 1;
        while (end < lines.Length && !SectionEnd().IsMatch(lines[end]))
            end++;
        var body = string.Join("\n", lines[(start + 1)..end]).Trim('\n', '\r', ' ', '\t');
        return body.Length == 0 ? null : body;
    }

    static string[] Lines(string text) => text.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd()).ToArray();

    /// <summary>
    /// Parses a section body into headings (<c>### </c>), paragraphs and one level of <c>- </c> bullets, with
    /// <c>**bold**</c>, <c>`code`</c> and http(s) links inside. Anything else shows as plain text.
    /// </summary>
    public static IReadOnlyList<NoteBlock> Parse(string markdown)
    {
        var blocks = new List<NoteBlock>();
        BlockKind? kind = null;
        var text = new StringBuilder();

        void Flush()
        {
            if (kind is { } k && text.Length > 0)
                blocks.Add(new NoteBlock(k, Inlines(text.ToString())));
            kind = null;
            text.Clear();
        }

        foreach (var raw in Lines(markdown))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                Flush();
                continue;
            }
            if (line.StartsWith("### "))
            {
                Flush();
                blocks.Add(new NoteBlock(BlockKind.Heading, Inlines(line[4..].Trim())));
                continue;
            }
            if (line.StartsWith("- "))
            {
                Flush();
                kind = BlockKind.Bullet;
                text.Append(line[2..].Trim());
                continue;
            }
            // A line that starts no block of its own goes on with the paragraph or bullet before it.
            if (kind is null)
                kind = BlockKind.Paragraph;
            else
                text.Append(' ');
            text.Append(line);
        }
        Flush();
        return blocks;
    }

    static IReadOnlyList<NoteInline> Inlines(string text)
    {
        var inlines = new List<NoteInline>();
        var plain = new StringBuilder();

        void Add(InlineKind kind, string value, Uri? url = null)
        {
            if (plain.Length > 0)
                inlines.Add(new NoteInline(InlineKind.Text, plain.ToString()));
            plain.Clear();
            inlines.Add(new NoteInline(kind, value, url));
        }

        var i = 0;
        while (i < text.Length)
        {
            if (text[i] == '*' && At(text, i, "**") && Closing(text, i + 2, "**") is var boldEnd and > 0)
            {
                Add(InlineKind.Bold, text[(i + 2)..boldEnd]);
                i = boldEnd + 2;
            }
            else if (text[i] == '`' && Closing(text, i + 1, "`") is var codeEnd and > 0)
            {
                Add(InlineKind.Code, text[(i + 1)..codeEnd]);
                i = codeEnd + 1;
            }
            else if (text[i] == '[' && Link(text, i) is var (label, target, linkEnd))
            {
                if (Uri.TryCreate(target, UriKind.Absolute, out var url)
                    && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp))
                    Add(InlineKind.Link, label, url);
                else
                    plain.Append(label);
                i = linkEnd;
            }
            else
            {
                plain.Append(text[i]);
                i++;
            }
        }
        if (plain.Length > 0)
            inlines.Add(new NoteInline(InlineKind.Text, plain.ToString()));
        return inlines;
    }

    static bool At(string text, int index, string token) => string.CompareOrdinal(text, index, token, 0, token.Length) == 0;

    // Where the closing marker starts, when some text lies between the markers; otherwise -1.
    static int Closing(string text, int from, string marker)
    {
        var end = text.IndexOf(marker, from, StringComparison.Ordinal);
        return end > from ? end : -1;
    }

    // [label](target): the label, the target and the index after the closing parenthesis.
    static (string Label, string Target, int End)? Link(string text, int start)
    {
        var close = text.IndexOf(']', start + 1);
        if (close <= start + 1 || close + 1 >= text.Length || text[close + 1] != '(')
            return null;
        var end = text.IndexOf(')', close + 2);
        if (end <= close + 2)
            return null;
        return (text[(start + 1)..close], text[(close + 2)..end].Trim(), end + 1);
    }
}
