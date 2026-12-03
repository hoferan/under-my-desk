using System.Windows;
using System.Windows.Controls;

namespace UnderMyDesk.App.Theme;

/// <summary>
/// Keeps a context menu on the current Light/Dark theme. WPF updates DynamicResource references in windows when
/// the application resources change, but not in a menu's popup, so the menu merges the theme into its own
/// resources each time it opens.
/// </summary>
public static class MenuTheme
{
    public static readonly DependencyProperty FollowsThemeProperty = DependencyProperty.RegisterAttached(
        "FollowsTheme", typeof(bool), typeof(MenuTheme), new PropertyMetadata(false, OnFollowsThemeChanged));

    public static bool GetFollowsTheme(DependencyObject element) => (bool)element.GetValue(FollowsThemeProperty);

    public static void SetFollowsTheme(DependencyObject element, bool value) =>
        element.SetValue(FollowsThemeProperty, value);

    static void OnFollowsThemeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ContextMenu menu)
            return;
        menu.Opened -= OnOpened;
        if ((bool)e.NewValue)
            menu.Opened += OnOpened;
    }

    static void OnOpened(object sender, RoutedEventArgs e) => Apply((ContextMenu)sender);

    static void Apply(ContextMenu menu)
    {
        if (ThemeWatcher.CurrentTheme(Application.Current) is not { Source: { } source })
            return;
        var merged = menu.Resources.MergedDictionaries;
        if (merged.Count == 1 && merged[0].Source == source)
            return;
        merged.Clear();
        // A copy: one dictionary instance should not be merged into two parents.
        merged.Add(new ResourceDictionary { Source = source });
    }
}
