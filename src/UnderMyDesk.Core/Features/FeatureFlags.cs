namespace UnderMyDesk.Core.Features;

public static class FeatureFlags
{
    /// <summary>Every flag the app knows. Empty until the first unfinished feature lands.</summary>
    public static IReadOnlyList<FeatureFlag> All { get; } = [];

    /// <summary>
    /// Whether Settings lists the flag in this build. Experimental flags show everywhere; in-development ones only
    /// when <paramref name="version"/> has a pre-release part, as previews and source builds do.
    /// </summary>
    public static bool IsListed(FeatureFlag flag, string version) =>
        flag.Stage == FeatureStage.Experimental || IsPreRelease(version);

    /// <summary>The flags Settings lists in this build, in the order given.</summary>
    public static IReadOnlyList<FeatureFlag> Listed(IEnumerable<FeatureFlag> flags, string version) =>
        flags.Where(flag => IsListed(flag, version)).ToList();

    /// <summary>
    /// Whether the feature runs. A flag that is not listed stays off, so a stale setting cannot switch on something
    /// this build hides.
    /// </summary>
    public static bool IsOn(FeatureFlag flag, string version, bool all, IEnumerable<string> on) =>
        IsListed(flag, version) && (all || on.Contains(flag.Id, StringComparer.Ordinal));

    static bool IsPreRelease(string version)
    {
        // A dash after the plus belongs to the build metadata.
        var plus = version.IndexOf('+');
        var core = plus >= 0 ? version[..plus] : version;
        return core.Contains('-');
    }
}
