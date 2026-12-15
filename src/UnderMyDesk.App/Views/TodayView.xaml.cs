using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using UnderMyDesk.App.Controls;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.Core.Pads;

namespace UnderMyDesk.App.Views;

public partial class TodayView : UserControl
{
    readonly TodayViewModel _viewModel;
    // Ctrl+Shift+S, on the window while the page shows, so it works wherever the focus is.
    readonly KeyBinding _shareKey;
    Window? _keyWindow;
    ShareSheet? _shareSheet;
    // A double click or a held Ctrl+Shift+S starts Share again while the sheet is still opening.
    bool _sharing;

    public TodayView(TrackerService tracker) : this(new TodayViewModel(tracker))
    {
    }

    /// <summary>Tests pass a view model with a failing restore.</summary>
    internal TodayView(TodayViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
        _shareKey = new KeyBinding(new RelayCommand(Share), Key.S, ModifierKeys.Control | ModifierKeys.Shift);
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
        AddShareKey();
    }

    void AddShareKey()
    {
        var window = Window.GetWindow(this);
        if (window == _keyWindow)
            return;
        RemoveShareKey();
        _keyWindow = window;
        _keyWindow?.InputBindings.Add(_shareKey);
    }

    void RemoveShareKey()
    {
        _keyWindow?.InputBindings.Remove(_shareKey);
        _keyWindow = null;
    }

    void Detach()
    {
        _viewModel.PropertyChanged -= OnViewModelChanged;
        _viewModel.Detach();
        RemoveShareKey();
        PulseDot.BeginAnimation(OpacityProperty, null);
        _pulsing = false;
    }

    void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TodayViewModel.IsRunning) or nameof(TodayViewModel.HasWalk))
            UpdatePulse();
        else if (e.PropertyName == nameof(TodayViewModel.ShareMessage) && _viewModel.HasShareMessage)
            Announce.Changed(ShareText);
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

    void Share_Click(object sender, RoutedEventArgs e) => Share();

    void More_Click(object sender, RoutedEventArgs e) => MenuPlacement.OpenBelow(MoreButton);

    void CopyImage_Click(object sender, RoutedEventArgs e) => CopyImage();

    void SaveAs_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            FileName = _viewModel.Card().FileName,
            Filter = "PNG images (*.png)|*.png",
            DefaultExt = ".png",
        };
        var shown = Window.GetWindow(this) is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        if (shown == true)
            SaveTo(dialog.FileName);
    }

    /// <summary>Opens the share sheet with a picture file and its title. Tests replace it; null uses Windows'.</summary>
    internal Func<string, string, Task<bool>>? OpenSheet { get; set; }

    async void Share() => await ShareAsync();

    /// <summary>Opens the Windows share sheet with the picture of the day, or puts it on the clipboard if Windows refuses.</summary>
    internal async Task ShareAsync()
    {
        if (!_viewModel.CanShare || _sharing)
            return;
        _sharing = true;
        try
        {
            await ShareOnceAsync();
        }
        finally
        {
            _sharing = false;
        }
    }

    async Task ShareOnceAsync()
    {
        _viewModel.ShowShareResult("", failed: false);
        var card = _viewModel.Card();
        var bitmap = ShareCard.Render(card);
        var shared = false;
        try
        {
            var path = ShareFiles.Write(PngRender.Encode(bitmap), card.FileName);
            if (OpenSheet is { } open)
                shared = await open(path, card.Title);
            else if (Window.GetWindow(this) is { } window)
            {
                _shareSheet ??= new ShareSheet(window);
                shared = await _shareSheet.ShowAsync(path, card.Title);
            }
        }
        catch (Exception ex)
        {
            Log.Write($"share failed: {ex}");
        }
        if (shared)
            return;
        _viewModel.ShowShareResult(TryCopy(bitmap)
            ? "Couldn't open the share sheet. The picture is on the clipboard instead."
            : "Couldn't open the share sheet or copy the picture. Try Save as PNG.", failed: true);
    }

    internal void CopyImage()
    {
        _viewModel.ShowShareResult("", failed: false);
        if (TryCopy(ShareCard.Render(_viewModel.Card())))
            _viewModel.ShowShareResult("Copied the picture.", failed: false);
        else
            _viewModel.ShowShareResult("Couldn't copy the picture. Try again.", failed: true);
    }

    static bool TryCopy(BitmapSource bitmap)
    {
        try
        {
            Clipboard.SetImage(bitmap);
            return true;
        }
        catch (Exception ex)
        {
            // Another app can hold the clipboard for a moment.
            Log.Write($"copy picture failed: {ex}");
            return false;
        }
    }

    internal void SaveTo(string path)
    {
        _viewModel.ShowShareResult("", failed: false);
        try
        {
            File.WriteAllBytes(path, PngRender.Encode(ShareCard.Render(_viewModel.Card())));
            _viewModel.ShowShareResult($"Saved {Path.GetFileName(path)}.", failed: false);
        }
        catch (Exception ex)
        {
            Log.Write($"save picture failed: {ex}");
            _viewModel.ShowShareResult("Couldn't save the picture. Check that you can write to the folder.", failed: true);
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
