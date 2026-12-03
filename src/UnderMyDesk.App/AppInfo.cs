using System.IO;
using System.Reflection;

namespace UnderMyDesk.App;

public static class AppInfo
{
    public const string RepoUrl = "https://github.com/hoferan/under-my-desk";
    public const string NoticesFile = "THIRD-PARTY-NOTICES.txt";

    public static string NoticesUrl => $"{RepoUrl}/blob/main/{NoticesFile}";

    /// <summary>How to support another pad model.</summary>
    public const string AddingAPadUrl = RepoUrl + "/blob/main/docs/adding-a-pad.md";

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
