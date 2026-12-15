using System.IO;
using System.Reflection;
using UnderMyDesk.Core.Features;

namespace UnderMyDesk.App;

public static class AppInfo
{
    public const string RepoUrl = "https://github.com/hoferan/under-my-desk";
    public const string NoticesFile = "THIRD-PARTY-NOTICES.txt";

    public static string NoticesUrl => $"{RepoUrl}/blob/main/{NoticesFile}";

    /// <summary>How to support another pad model.</summary>
    public const string AddingAPadUrl = RepoUrl + "/blob/main/docs/adding-a-pad.md";

    /// <summary>The release notes of every version.</summary>
    public const string ReleasesUrl = RepoUrl + "/releases";

    /// <summary>
    /// The GitHub release of one version, such as "1.2.0". A build from source, 0.0.0-dev, has no release of its
    /// own and gets the releases page.
    /// </summary>
    public static string ReleaseUrl(string version) =>
        IsSourceBuild(version) ? ReleasesUrl : $"{ReleasesUrl}/tag/v{version}";

    /// <summary>True for a build from source, 0.0.0-dev, as opposed to a preview or a release.</summary>
    public static bool IsSourceBuild(string version) =>
        version == "0.0.0" || version.StartsWith("0.0.0-", StringComparison.Ordinal);

    /// <summary>
    /// "Under My Desk", with "[DEV]" after it for a build from source, so a local run doesn't pass for the installed
    /// app.
    /// </summary>
    public static string WindowTitle(string version) =>
        IsSourceBuild(version) ? "Under My Desk [DEV]" : "Under My Desk";

    /// <summary>Opens the feedback form of GitHub with the title filled in for this feature.</summary>
    public static string FeedbackUrl(FeatureFlag flag) =>
        $"{RepoUrl}/issues/new?template=experimental_feedback.yml&title={Uri.EscapeDataString($"Feedback: {flag.Title}")}";

    /// <summary>The notes of this version, as the build embedded them. Empty for builds without notes.</summary>
    public static string ReleaseNotes => s_releaseNotes.Value;

    static readonly Lazy<string> s_releaseNotes = new(() =>
    {
        using var stream = typeof(AppInfo).Assembly.GetManifestResourceStream("UnderMyDesk.ReleaseNotes.md");
        if (stream is null)
            return "";
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    /// <summary>The notices file shipped next to the exe.</summary>
    public static string NoticesPath => Path.Combine(AppContext.BaseDirectory, NoticesFile);

    /// <summary>The version from the build, such as "1.2.0".</summary>
    public static string Version { get; } = DisplayVersion(
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>Drops the "+commit" build metadata the SDK appends to the informational version.</summary>
    public static string DisplayVersion(string? informationalVersion)
    {
        if (string.IsNullOrWhiteSpace(informationalVersion))
            return "0.0.0";
        var plus = informationalVersion.IndexOf('+');
        return plus < 0 ? informationalVersion : informationalVersion[..plus];
    }
}
