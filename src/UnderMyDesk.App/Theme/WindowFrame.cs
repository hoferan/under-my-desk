using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace UnderMyDesk.App.Theme;

/// <summary>
/// Windows 11 frame: the window draws into the title bar over a Mica backdrop, caption buttons included (see
/// <see cref="CaptionButtons"/>). Older Windows keeps the standard frame.
/// </summary>
public static class WindowFrame
{
    public const double TitleBarHeight = 40;

    // DWMSBT_MAINWINDOW. The backdrop attribute exists from Windows 11 22H2 (build 22621).
    const int MicaBackdrop = 2;

    public static bool IsSupported { get; } = Environment.OSVersion.Version.Build >= 22621;

    /// <summary>Call from the window's constructor. Returns false, and changes nothing, where the standard frame stays.</summary>
    public static bool Apply(Window window, CaptionButtons buttons)
    {
        if (!IsSupported)
            return false;
        WindowChrome.SetWindowChrome(window, new WindowChrome
        {
            CaptionHeight = TitleBarHeight - SystemParameters.WindowResizeBorderThickness.Top,
            GlassFrameThickness = new Thickness(-1),
            ResizeBorderThickness = SystemParameters.WindowResizeBorderThickness,
            UseAeroCaptionButtons = false,
        });
        buttons.Attach(window);
        window.Background = Brushes.Transparent;
        window.SourceInitialized += (_, _) => UseMica(window);
        window.StateChanged += (_, _) => FitMaximized(window);
        return true;
    }

    static void UseMica(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (HwndSource.FromHwnd(handle) is { CompositionTarget: { } target })
            target.BackgroundColor = Colors.Transparent;
        Dwm.Set(handle, Dwm.SystemBackdropType, MicaBackdrop);
        // With "Show accent colour on title bars" on, DWM would paint the accent over the Mica in the caption strip.
        Dwm.Set(handle, Dwm.CaptionColor, Dwm.ColorNone);
    }

    // Without the system frame a maximized window overhangs the screen by its sizing frame plus the padded border
    // on every side, so the content is pushed in by that much.
    internal static void FitMaximized(Window window) =>
        window.BorderThickness = window.WindowState == WindowState.Maximized
            ? new Thickness(MaximizedOverhang(window))
            : new Thickness(0);

    const int SmCxFrame = 32;
    const int SmCxPaddedBorder = 92;

    [DllImport("user32.dll")]
    static extern int GetSystemMetricsForDpi(int index, uint dpi);

    static double MaximizedOverhang(Window window)
    {
        var scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
        var dpi = (uint)Math.Round(96 * scale);
        var pixels = GetSystemMetricsForDpi(SmCxFrame, dpi) + GetSystemMetricsForDpi(SmCxPaddedBorder, dpi);
        return pixels / scale;
    }
}
