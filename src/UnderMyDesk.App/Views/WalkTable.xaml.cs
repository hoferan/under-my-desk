using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace UnderMyDesk.App.Views;

/// <summary>The walk table with delete and Undo. Its DataContext is a <c>WalkListViewModel</c>.</summary>
public partial class WalkTable : UserControl
{
    public WalkTable() => InitializeComponent();

    // A ScrollViewer takes every wheel turn, even when it has nothing to scroll. In History the page scrolls instead.
    void WalkScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || WalkScroll.ScrollableHeight > 0)
            return;
        e.Handled = true;
        RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = MouseWheelEvent,
            Source = this,
        });
    }
}
