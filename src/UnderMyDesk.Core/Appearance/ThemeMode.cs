namespace UnderMyDesk.Core.Appearance;

/// <summary>Which theme the app shows: the Windows app mode, or always light or always dark.</summary>
public enum ThemeMode
{
    System,
    Light,
    Dark,
}

public static class ThemeModeExtensions
{
    /// <summary>True when the app shows its light theme. <paramref name="windowsIsLight"/> only counts for System.</summary>
    public static bool IsLight(this ThemeMode mode, bool windowsIsLight) => mode switch
    {
        ThemeMode.Light => true,
        ThemeMode.Dark => false,
        _ => windowsIsLight,
    };
}
