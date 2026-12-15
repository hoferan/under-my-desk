using System.Windows.Controls;
using UnderMyDesk.App.Services;

namespace UnderMyDesk.App.Develop;

/// <summary>The Develop page of Debug builds: test walks for trying the app without a pad.</summary>
public partial class DevelopView : UserControl
{
    internal DevelopView(TrackerService tracker)
    {
        InitializeComponent();
        DataContext = new DevelopViewModel(tracker);
    }
}
