namespace UnderMyDesk.Core.Notes;

/// <summary>What the app does at start about the notes of the version it runs.</summary>
public enum NotesAtStart
{
    Nothing,

    /// <summary>Remember this version as seen without showing anything, since a new install has nothing to announce.</summary>
    MarkSeen,

    /// <summary>Show the bar that says the app was updated, with a way to the notes.</summary>
    ShowUpdated,
}

public static class WhatsNewNotice
{
    /// <summary>
    /// <paramref name="seenVersion"/> is the version whose notes were last seen or dismissed. Settings written by
    /// 1.0.0 have none, and neither has a first run; only the first run, before the welcome screen, stays silent.
    /// </summary>
    public static NotesAtStart AtStart(string? seenVersion, bool firstRun, string currentVersion)
    {
        if (seenVersion is null)
            return firstRun ? NotesAtStart.MarkSeen : NotesAtStart.ShowUpdated;
        if (Compare(currentVersion, "0.0.0") is null)
            return NotesAtStart.Nothing;
        // An unreadable value says nothing about what was seen; showing the bar once fixes it.
        return Compare(seenVersion, currentVersion) is null or < 0 ? NotesAtStart.ShowUpdated : NotesAtStart.Nothing;
    }

    /// <summary>
    /// Whether the main window shows the bar that says the app was updated. The first run already marked its version
    /// as seen, so a missing value here means settings from 1.0.0.
    /// </summary>
    public static bool ShowsUpdatedBar(string? seenVersion, string currentVersion) =>
        AtStart(seenVersion, firstRun: false, currentVersion) == NotesAtStart.ShowUpdated;

    /// <summary>
    /// Orders two semantic versions such as "1.2.0" or "1.3.0-beta.2"; build metadata after "+" is ignored. Null
    /// when either is not of that form.
    /// </summary>
    public static int? Compare(string a, string b)
    {
        if (Parse(a) is not var (coreA, preA) || Parse(b) is not var (coreB, preB))
            return null;
        var core = coreA.CompareTo(coreB);
        if (core != 0)
            return core;
        // A pre-release comes before its release.
        if (preA.Length == 0 || preB.Length == 0)
            return (preA.Length == 0 ? 1 : 0) - (preB.Length == 0 ? 1 : 0);
        for (var i = 0; i < Math.Min(preA.Length, preB.Length); i++)
        {
            var order = ComparePart(preA[i], preB[i]);
            if (order != 0)
                return order;
        }
        return preA.Length.CompareTo(preB.Length);
    }

    static int ComparePart(string a, string b)
    {
        var numA = int.TryParse(a, out var x);
        var numB = int.TryParse(b, out var y);
        if (numA && numB)
            return x.CompareTo(y);
        // Numeric identifiers come before alphanumeric ones.
        if (numA != numB)
            return numA ? -1 : 1;
        return string.CompareOrdinal(a, b);
    }

    static (Version Core, string[] Pre)? Parse(string version)
    {
        var plus = version.IndexOf('+');
        if (plus >= 0)
            version = version[..plus];
        var dash = version.IndexOf('-');
        var core = dash >= 0 ? version[..dash] : version;
        var pre = dash >= 0 ? version[(dash + 1)..].Split('.') : [];
        if (core.Split('.').Length != 3 || !Version.TryParse(core, out var parsed) || pre.Any(p => p.Length == 0))
            return null;
        return (parsed, pre);
    }
}
