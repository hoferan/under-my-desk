using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.Core.Pads;

namespace UnderMyDesk.App.Views;

public partial class TodayView : UserControl
{
    readonly TodayViewModel _viewModel;

    public TodayView(TrackerService tracker) : this(new TodayViewModel(tracker))
    {
    }

    /// <summary>Tests pass a view model with a failing restore.</summary>
    internal TodayView(TodayViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
        // The main window is hidden, not closed, so Unloaded does not fire when it goes to the tray.
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
                Attach();
            else
                Detach();
        };
    }

    void Attach()
    {
        _viewModel.Attach();
        _viewModel.PropertyChanged -= OnViewModelChanged;
        _viewModel.PropertyChanged += OnViewModelChanged;
        UpdatePulse();
    }

    void Detach()
    {
        _viewModel.PropertyChanged -= OnViewModelChanged;
        _viewModel.Detach();
        PulseDot.BeginAnimation(OpacityProperty, null);
        _pulsing = false;
    }

    void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TodayViewModel.IsRunning) or nameof(TodayViewModel.HasWalk))
            UpdatePulse();
    }

    void StatusAction_Click(object sender, RoutedEventArgs e)
    {
        switch (_viewModel.StatusAction)
        {
            case PadAction.AddPad:
                (Window.GetWindow(this) as MainWindow)?.ShowPads();
                break;
            case PadAction.OpenBluetoothSettings:
                WindowsSettings.OpenBluetooth();
                break;
            case PadAction.HowToAddPad:
                Shell.Open(AppInfo.AddingAPadUrl);
                break;
        }
    }

    bool _pulsing;

    void UpdatePulse()
    {
        var pulse = _viewModel.IsRunning && SystemParameters.ClientAreaAnimation;
        if (pulse == _pulsing)
            return;
        _pulsing = pulse;
        if (!pulse)
        {
            PulseDot.BeginAnimation(OpacityProperty, null);
            return;
        }
        var animation = new DoubleAnimation(1, 0.35, TimeSpan.FromSeconds(0.8))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        PulseDot.BeginAnimation(OpacityProperty, animation);
    }
}
