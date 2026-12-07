using FluentAssertions;
using UnderMyDesk.Core.Notes;

namespace UnderMyDesk.Core.Tests.Notes;

public class WhatsNewNoticeTests
{
    [Fact]
    public void A_first_run_marks_the_notes_as_seen_without_a_bar() =>
        WhatsNewNotice.AtStart(seenVersion: null, firstRun: true, "1.1.0").Should().Be(NotesAtStart.MarkSeen);

    [Fact]
    public void Settings_from_1_0_0_get_the_bar() =>
        WhatsNewNotice.AtStart(seenVersion: null, firstRun: false, "1.1.0").Should().Be(NotesAtStart.ShowUpdated);

    [Theory]
    [InlineData("1.0.0", "1.1.0")]
    [InlineData("1.0.9", "1.0.10")]
    [InlineData("1.2.0-beta.1", "1.2.0")]
    [InlineData("1.2.0-beta.2", "1.2.0-beta.10")]
    [InlineData("not a version", "1.1.0")]
    public void An_older_seen_version_gets_the_bar(string seen, string current) =>
        WhatsNewNotice.AtStart(seen, firstRun: false, current).Should().Be(NotesAtStart.ShowUpdated);

    [Theory]
    [InlineData("1.1.0", "1.1.0")]
    [InlineData("1.1.0+abc", "1.1.0")]
    [InlineData("1.2.0", "1.1.0")]
    [InlineData("1.2.0", "1.2.0-beta.1")]
    public void The_same_or_a_newer_seen_version_gets_nothing(string seen, string current) =>
        WhatsNewNotice.AtStart(seen, firstRun: false, current).Should().Be(NotesAtStart.Nothing);

    [Fact]
    public void A_seen_version_wins_over_the_first_run_flag() =>
        WhatsNewNotice.AtStart("1.1.0", firstRun: true, "1.1.0").Should().Be(NotesAtStart.Nothing);

    [Theory]
    [InlineData(null, true)]
    [InlineData("1.0.0", true)]
    [InlineData("1.1.0", false)]
    [InlineData("1.2.0", false)]
    public void The_window_shows_the_updated_bar_until_the_notes_of_this_version_were_seen(string? seen, bool expected) =>
        WhatsNewNotice.ShowsUpdatedBar(seen, "1.1.0").Should().Be(expected);

    [Theory]
    [InlineData("1.0.0", "1.0.0", 0)]
    [InlineData("1.0.0", "1.0.1", -1)]
    [InlineData("1.10.0", "1.9.0", 1)]
    [InlineData("2.0.0", "10.0.0", -1)]
    [InlineData("1.0.0-alpha", "1.0.0", -1)]
    [InlineData("1.0.0-alpha", "1.0.0-alpha.1", -1)]
    [InlineData("1.0.0-alpha.1", "1.0.0-alpha.beta", -1)]
    [InlineData("1.0.0-beta.2", "1.0.0-beta.11", -1)]
    [InlineData("1.0.0-rc.1", "1.0.0-beta.11", 1)]
    [InlineData("1.0.0+build.5", "1.0.0", 0)]
    public void Versions_compare_by_semantic_versioning(string a, string b, int expected) =>
        Math.Sign(WhatsNewNotice.Compare(a, b)!.Value).Should().Be(expected);

    [Theory]
    [InlineData("1.0")]
    [InlineData("v1.0.0")]
    [InlineData("1.0.0.0")]
    [InlineData("")]
    public void Other_strings_do_not_compare(string version) =>
        WhatsNewNotice.Compare(version, "1.0.0").Should().BeNull();
}
