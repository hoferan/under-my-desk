using System.Windows;
using System.Windows.Controls;
using UnderMyDesk.App.Theme;

namespace UnderMyDesk.App.Develop;

/// <summary>Puts the Develop page into the main window's menu. Release builds have no such item.</summary>
internal static class DevelopMenu
{
    /// <summary>Adds the Develop item in a row of its own just above Settings, and returns it.</summary>
    public static RadioButton Add(Grid navItems, RadioButton settingsNav, RoutedEventHandler onChecked)
    {
        var row = Grid.GetRow(settingsNav);
        navItems.RowDefinitions.Insert(row, new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(settingsNav, row + 1);

        var item = new RadioButton
        {
            GroupName = settingsNav.GroupName,
            Content = "Develop",
            Tag = "Develop",
            Style = settingsNav.Style,
        };
        // Repair, the wrench.
        NavPane.SetGlyph(item, "\uE90F");
        item.Checked += onChecked;
        Grid.SetRow(item, row);
        // Tab follows the order of the children, so the item goes in front of Settings there too.
        navItems.Children.Insert(navItems.Children.IndexOf(settingsNav), item);
        return item;
    }
}
