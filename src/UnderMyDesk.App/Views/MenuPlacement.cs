using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace UnderMyDesk.App.Views;

/// <summary>Opens a button's context menu on a left click, below the button and aligned to its right edge.</summary>
static class MenuPlacement
{
    public static void OpenBelow(Button button)
    {
        if (button.ContextMenu is not { } menu)
            return;
        menu.DataContext = button.DataContext;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Custom;
        menu.CustomPopupPlacementCallback = (popup, target, _) =>
        {
            // Sizes are in device pixels; the menu template keeps a 10,6,10,14 margin for its shadow.
            var scale = button.ActualWidth > 0 ? target.Width / button.ActualWidth : 1;
            var at = new Point(target.Width - popup.Width + 10 * scale, target.Height - 2 * scale);
            return [new CustomPopupPlacement(at, PopupPrimaryAxis.Horizontal)];
        };
        menu.IsOpen = true;
    }
}
