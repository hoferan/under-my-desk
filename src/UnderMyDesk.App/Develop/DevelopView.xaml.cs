using System.Windows.Controls;
using UnderMyDesk.App.Services;

namespace UnderMyDesk.App.Develop;

/// <summary>The Develop page of Debug builds: test walks for trying the app without a pad.</summary>
public partial class DevelopView : UserControl
{
    internal DevelopView(TrackerService tracker)
    {
        InitializeComponent();
        var viewModel = new DevelopViewModel(tracker);
        DataContext = viewModel;
        // Loaded when the menu switches back here. The main window is hidden, not closed, when it goes to the tray.
        Loaded += (_, _) => viewModel.Refresh();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
                viewModel.Refresh();
        };
    }
}
