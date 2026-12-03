using System.Windows;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.Core.Pads;

namespace UnderMyDesk.App.Views;

/// <summary>
/// Scans for pads and lets the user pick one. It saves nothing itself: on "Use this pad" (or "Add this pad") it
/// closes with DialogResult true and the choice in <see cref="ChosenPad"/>.
/// </summary>
public partial class PadPickerWindow : Window
{
    public PadPickerWindow() : this(adding: false)
    {
    }

    /// <param name="adding">True when the user already has a pad, so the button reads "Add this pad".</param>
    public PadPickerWindow(bool adding)
    {
        InitializeComponent();
        DataContext = Scan;
        if (adding)
            UseButton.Content = "Add this pad";
        if (Theme.WindowFrame.Apply(this, CaptionButtons))
            TitleBar.Visibility = Visibility.Visible;
        SourceInitialized += (_, _) => Theme.ThemeWatcher.ApplyTitleBar(this);
        Loaded += (_, _) =>
        {
            if (ScanOnLoad)
                Scan.ScanCommand.Execute(null);
        };
        Closed += (_, _) => Scan.Dispose();
    }

    internal PadScanViewModel Scan { get; } = new();

    /// <summary>Tests turn it off to show the window without a Bluetooth scan.</summary>
    internal bool ScanOnLoad { get; init; } = true;

    /// <summary>The pad the user chose, once the window closed with DialogResult true.</summary>
    public PadAdvertisement? ChosenPad { get; private set; }

    void UseButton_Click(object sender, RoutedEventArgs e) => UsePad();

    void UsePad()
    {
        if (Scan.Selected is not { } pad)
            return;
        Log.Write($"pad chosen: {KnownPads.FormatAddress(pad.Address)} '{pad.Name}'");
        ChosenPad = pad.Ad;
        DialogResult = true;
    }
}
