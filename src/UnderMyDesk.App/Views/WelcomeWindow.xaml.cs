using System.ComponentModel;
using System.Windows;
using UnderMyDesk.App.ViewModels;

namespace UnderMyDesk.App.Views;

/// <summary>The welcome screen on the first start. Closing it with the X skips the setup.</summary>
public partial class WelcomeWindow : Window
{
    bool _done;
    bool _goalValid = true;

    public WelcomeWindow(WelcomeViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        if (Theme.WindowFrame.Apply(this, CaptionButtons))
            TitleBar.Visibility = Visibility.Visible;
        SourceInitialized += (_, _) => Theme.ThemeWatcher.ApplyTitleBar(this);
        viewModel.Done += OnDone;
        viewModel.PropertyChanged += OnViewModelChanged;
        Loaded += (_, _) =>
        {
            if (ScanOnLoad)
                viewModel.Scan.ScanCommand.Execute(null);
        };
        Closed += (_, _) =>
        {
            viewModel.Done -= OnDone;
            viewModel.PropertyChanged -= OnViewModelChanged;
            viewModel.Dispose();
        };
    }

    internal WelcomeViewModel ViewModel { get; }

    /// <summary>Tests turn it off to show the window without a Bluetooth scan.</summary>
    internal bool ScanOnLoad { get; init; } = true;

    // Once when the goal turns invalid, not on every key typed after that.
    void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WelcomeViewModel.IsGoalValid) || ViewModel.IsGoalValid == _goalValid)
            return;
        _goalValid = ViewModel.IsGoalValid;
        if (!_goalValid)
            Announce.Changed(GoalHint);
    }

    void OnDone()
    {
        if (_done)
            return;
        _done = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_done)
            return;
        // Set first: the skip raises Done, and a window must not be closed again while it closes.
        _done = true;
        ViewModel.SkipCommand.Execute(null);
    }

    void PadListView_PadActivated()
    {
        if (ViewModel.NextCommand.CanExecute(null))
            ViewModel.NextCommand.Execute(null);
    }
}
