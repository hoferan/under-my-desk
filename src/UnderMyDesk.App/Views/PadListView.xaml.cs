using System.Windows.Controls;
using System.Windows.Input;
using UnderMyDesk.App.ViewModels;

namespace UnderMyDesk.App.Views;

/// <summary>The scan hint and the pads found, for a <see cref="PadScanViewModel"/> as the DataContext.</summary>
public partial class PadListView : UserControl
{
    public PadListView()
    {
        InitializeComponent();
    }

    /// <summary>A double-click on a pad, which takes it at once.</summary>
    public event Action? PadActivated;

    void PadList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (PadList.SelectedItem is not null)
            PadActivated?.Invoke();
    }
}
