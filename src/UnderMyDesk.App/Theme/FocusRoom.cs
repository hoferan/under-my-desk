using System.Windows;

namespace UnderMyDesk.App.Theme;

/// <summary>
/// Set on the content of a ScrollViewer. A control scrolled into view as it gets focus keeps a few pixels of room
/// around it, so the focus ring, drawn 3 px outside the control, isn't cut off at the edge of the view.
/// </summary>
public static class FocusRoom
{
    const double Room = 4;

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(FocusRoom), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    static bool s_widening;

    static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;
        element.RequestBringIntoView -= OnRequestBringIntoView;
        if ((bool)e.NewValue)
            element.RequestBringIntoView += OnRequestBringIntoView;
    }

    // Runs before the ScrollViewer sees the request, and asks again for the wider area.
    static void OnRequestBringIntoView(object sender, RequestBringIntoViewEventArgs e)
    {
        if (s_widening || e.TargetObject is not FrameworkElement target || !target.IsKeyboardFocused)
            return;
        e.Handled = true;
        var area = e.TargetRect.IsEmpty ? new Rect(target.RenderSize) : e.TargetRect;
        area.Inflate(Room, Room);
        s_widening = true;
        try
        {
            target.BringIntoView(area);
        }
        finally
        {
            s_widening = false;
        }
    }
}
