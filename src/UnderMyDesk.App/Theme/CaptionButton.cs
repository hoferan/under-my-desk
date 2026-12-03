using System.Windows;
using System.Windows.Controls;

namespace UnderMyDesk.App.Theme;

/// <summary>A minimise, maximise or close button drawn by the app in the title bar.</summary>
public sealed class CaptionButton : Button
{
    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(CaptionButton), new PropertyMetadata(""));

    public static readonly DependencyProperty IsHotProperty =
        DependencyProperty.Register(nameof(IsHot), typeof(bool), typeof(CaptionButton), new PropertyMetadata(false));

    public static readonly DependencyProperty IsDownProperty =
        DependencyProperty.Register(nameof(IsDown), typeof(bool), typeof(CaptionButton), new PropertyMetadata(false));

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    /// <summary>
    /// Hover state set from outside WPF. The maximise button answers hit tests as HTMAXBUTTON for snap layouts, so
    /// WPF never sees the mouse over it.
    /// </summary>
    public bool IsHot
    {
        get => (bool)GetValue(IsHotProperty);
        set => SetValue(IsHotProperty, value);
    }

    /// <summary>Pressed state set from outside WPF, like <see cref="IsHot"/>.</summary>
    public bool IsDown
    {
        get => (bool)GetValue(IsDownProperty);
        set => SetValue(IsDownProperty, value);
    }
}
