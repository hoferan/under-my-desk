namespace UnderMyDesk.Core.Features;

/// <summary>How far along an unfinished feature is, which decides who sees its switch in Settings.</summary>
public enum FeatureStage
{
    /// <summary>Listed only in preview builds and source builds.</summary>
    InDevelopment,

    /// <summary>Listed in every build, off until the user opts in.</summary>
    Experimental,
}

/// <summary>
/// A feature that is on <c>main</c> but not released yet. <paramref name="Id"/> is stored in the settings, so it never
/// changes once a build has shipped with it. A released feature loses its flag.
/// </summary>
public sealed record FeatureFlag(string Id, string Title, string Description, FeatureStage Stage);
