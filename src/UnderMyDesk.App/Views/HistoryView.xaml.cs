using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Threading;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.ViewModels;

namespace UnderMyDesk.App.Views;

public partial class HistoryView : UserControl
{
    readonly HistoryViewModel _viewModel;

    public HistoryView(TrackerService tracker) : this(new HistoryViewModel(tracker))
    {
    }

    /// <summary>Tests pass a view model that can't read the database.</summary>
    internal HistoryView(HistoryViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
        _viewModel.PropertyChanged += OnViewModelChanged;
        Loaded += (_, _) => _viewModel.Attach();
        Unloaded += (_, _) => _viewModel.Detach();
        // The main window is hidden, not closed, so Unloaded does not fire when it goes to the tray.
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
                _viewModel.Attach();
            else
                _viewModel.Detach();
        };
    }

    // The day opens below the chart, which can be out of sight in a low window.
    void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HistoryViewModel.SelectedDay) && _viewModel.HasDay)
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => DayPanel.BringIntoView());
    }
}
