using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using UnderMyDesk.Core.Appearance;

namespace UnderMyDesk.App.Theme;

/// <summary>
/// Keeps the merged Light/Dark dictionary, and the dark mode of every window frame, in sync with <see cref="Mode"/>:
/// the Windows app mode for System, else the fixed choice.
/// </summary>
public sealed class ThemeWatcher : IDisposable
{
    const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    static readonly Uri LightUri = new("/UnderMyDesk;component/Theme/Light.xaml", UriKind.Relative);
    static readonly Uri DarkUri = new("/UnderMyDesk;component/Theme/Dark.xaml", UriKind.Relative);

    readonly Application _app;
    readonly Func<bool> _windowsIsLight;
    ResourceDictionary? _current;
    static bool? s_light;
    bool? _light;
    ThemeMode _mode;

    public ThemeWatcher(Application app, ThemeMode mode) : this(app, mode, WindowsIsLight)
    {
    }

    /// <summary>Tests pass <paramref name="windowsIsLight"/> instead of reading the registry.</summary>
    internal ThemeWatcher(Application app, ThemeMode mode, Func<bool> windowsIsLight)
    {
        _app = app;
        _mode = mode;
        _windowsIsLight = windowsIsLight;
        Apply();
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
    }

    /// <summary>Setting it applies the theme to every open window at once.</summary>
    public ThemeMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value)
                return;
            _mode = value;
            Apply();
        }
    }

    static bool WindowsIsLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
    }

    void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e) =>
        _app.Dispatcher.BeginInvoke(Apply);

    void Apply()
    {
        var light = _mode.IsLight(_windowsIsLight());
        if (light == _light)
            return;
        _light = light;
        s_light = light;
        var next = new ResourceDictionary { Source = light ? LightUri : DarkUri };
        var merged = _app.Resources.MergedDictionaries;
        if (_current is not null)
            merged.Remove(_current);
        merged.Add(next);
        _current = next;
        foreach (Window window in _app.Windows)
            ApplyTitleBar(window);
    }

    /// <summary>The Light or Dark dictionary merged into the application resources, if any.</summary>
    public static ResourceDictionary? CurrentTheme(Application app) =>
        app.Resources.MergedDictionaries.LastOrDefault(d => IsTheme(d.Source));

    static bool IsTheme(Uri? source) =>
        source?.OriginalString is { } text && (text == LightUri.OriginalString || text == DarkUri.OriginalString);

    /// <summary>
    /// Matches the window frame (title bar and Mica backdrop) to the current theme. Call from SourceInitialized for
    /// new windows.
    /// </summary>
    public static void ApplyTitleBar(Window window)
    {
        if (s_light is { } light)
            Dwm.Set(new WindowInteropHelper(window).Handle, Dwm.UseImmersiveDarkMode, light ? 0 : 1);
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
}
