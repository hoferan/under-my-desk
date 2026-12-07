using UnderMyDesk.Core.Notes;

namespace UnderMyDesk.App.ViewModels;

/// <summary>What the What's new view shows: the notes of a waiting update, or of the version that runs.</summary>
public sealed record WhatsNewNotes(string Version, IReadOnlyList<NoteBlock> Blocks, bool IsUpdate)
{
    public string Title => $"What's new in {Version}";

    /// <summary>Linked instead of the notes when there are none.</summary>
    public string ReleaseUrl => AppInfo.ReleaseUrl(Version);

    public static WhatsNewNotes ForUpdate(string version, string? markdown) =>
        new(version, Changelog.Parse(markdown ?? ""), IsUpdate: true);

    public static WhatsNewNotes ForCurrent(string version, string changelog) =>
        new(version, Changelog.Parse(Changelog.Section(changelog, version) ?? ""), IsUpdate: false);
}
