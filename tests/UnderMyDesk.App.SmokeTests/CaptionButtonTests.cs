using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using FluentAssertions;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Theme;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Appearance;

namespace UnderMyDesk.App.SmokeTests;

public class CaptionButtonTests
{
    const int WmNcHitTest = 0x84;
    const int WmSysCommand = 0x112;
    const int ScClose = 0xF060;
    const int HtClient = 1;
    const int HtCaption = 2;
    const int HtMaxButton = 9;
    const int WsSysMenu = 0x00080000;
    const int WsMaximizeBox = 0x00010000;

    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    static IntPtr Handle(Window window) => new WindowInteropHelper(window).Handle;

    static int Style(Window window) => GetWindowLong(Handle(window), -16);

    // Asks the window what is at a point of an element, the way Windows does before every mouse message.
    static int HitTest(Window window, UIElement element, Point point)
    {
        var screen = element.PointToScreen(point);
        var packed = ((int)screen.Y << 16) | ((int)screen.X & 0xFFFF);
        return SendMessage(Handle(window), WmNcHitTest, IntPtr.Zero, new IntPtr(packed)).ToInt32();
    }

    static Color ColorOf(Brush brush) => ((SolidColorBrush)brush).Color;

    static void Show(Window window)
    {
        // Far off screen, so nothing shows; negative coordinates also test the signed hit test.
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -10000;
        window.Top = -10000;
        window.ShowActivated = false;
        window.Show();
        window.UpdateLayout();
    }

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void Main_window_draws_its_own_caption_buttons(string theme) => UiThread.Run(() =>
    {
        if (!WindowFrame.IsSupported)
            return;
        UiThread.UseTheme(theme);
        var window = new MainWindow(UiThread.Tracker(), Updater.NotInstalled);
        Show(window);
        var buttons = window.CaptionButtons;

        new[] { buttons.Minimise, buttons.Maximise, buttons.Close }.Select(AutomationProperties.GetName)
            .Should().Equal("Minimise", "Maximise", "Close");
        buttons.Maximise.Glyph.Should().Be(CaptionButtons.MaximiseGlyph);
        buttons.Close.ActualHeight.Should().Be(WindowFrame.TitleBarHeight);
        buttons.Close.ActualWidth.Should().Be(46);
        (Style(window) & WsSysMenu).Should().Be(0, "DWM would draw its own buttons");
        (Style(window) & WsMaximizeBox).Should().NotBe(0);

        HitTest(window, buttons.Maximise, new Point(23, 20)).Should().Be(HtMaxButton, "snap layouts need it");
        HitTest(window, buttons.Minimise, new Point(23, 20)).Should().Be(HtClient);
        HitTest(window, buttons.Close, new Point(45, 39)).Should().Be(HtClient);
        HitTest(window, window.TitleBar, new Point(300, 20)).Should().Be(HtCaption);

        var text = ColorOf((Brush)Application.Current.FindResource("Text"));
        ColorOf(buttons.Close.Foreground).Should().Be(text);
        buttons.Close.IsHot = true;
        ColorOf(buttons.Close.Background).Should().Be(Color.FromRgb(0xC4, 0x2B, 0x1C));
        ColorOf(buttons.Close.Foreground).Should().Be(Colors.White);
        buttons.Close.IsHot = false;
        buttons.Maximise.IsHot = true;
        ColorOf(buttons.Maximise.Background).Should().Be(ColorOf((Brush)Application.Current.FindResource("CaptionHover")));
        buttons.Maximise.IsHot = false;

        window.WindowState = WindowState.Maximized;
        buttons.Maximise.Glyph.Should().Be(CaptionButtons.RestoreGlyph);
        AutomationProperties.GetName(buttons.Maximise).Should().Be("Restore");
        (Style(window) & WsSysMenu).Should().Be(0, "WPF must not bring the system buttons back");
        window.WindowState = WindowState.Normal;
        buttons.Maximise.Glyph.Should().Be(CaptionButtons.MaximiseGlyph);

        var closed = false;
        window.Closed += (_, _) => closed = true;
        buttons.Close.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        window.IsVisible.Should().BeFalse();
        closed.Should().BeFalse("the main window only hides to the tray");

        Show(window);
        // SC_CLOSE is what Alt+F4 and the system menu send; it must still work without WS_SYSMENU.
        SendMessage(Handle(window), WmSysCommand, new IntPtr(ScClose), IntPtr.Zero);
        UiThread.WaitUntil(() => !window.IsVisible);
        window.IsVisible.Should().BeFalse();
        closed.Should().BeFalse();
    });

    [Fact]
    public void Caption_buttons_follow_a_forced_theme() => UiThread.Run(() =>
    {
        if (!WindowFrame.IsSupported)
            return;
        UiThread.UseTheme("Light");
        Application.Current.Resources.MergedDictionaries.RemoveAt(1);
        using var watcher = new ThemeWatcher(Application.Current, ThemeMode.Dark, () => true);
        var window = new MainWindow(UiThread.Tracker(), Updater.NotInstalled);
        Show(window);

        ColorOf(window.CaptionButtons.Minimise.Foreground).Should().Be(Color.FromRgb(0xF2, 0xF2, 0xF2));
        DwmGetWindowAttribute(Handle(window), 20, out var dark, sizeof(int));
        dark.Should().Be(1);

        watcher.Mode = ThemeMode.Light;
        ColorOf(window.CaptionButtons.Minimise.Foreground).Should().Be(Color.FromRgb(0x1B, 0x1B, 0x1B));
        window.Hide();
        UiThread.UseTheme("Light");
    });

    [Fact]
    public void Picker_has_no_maximise_button() => UiThread.Run(() =>
    {
        if (!WindowFrame.IsSupported)
            return;
        UiThread.UseTheme("Light");
        var picker = new PadPickerWindow { ScanOnLoad = false };
        Show(picker);
        var buttons = picker.CaptionButtons;

        buttons.Maximise.Visibility.Should().Be(Visibility.Collapsed);
        buttons.Minimise.IsVisible.Should().BeTrue();
        (Style(picker) & (WsSysMenu | WsMaximizeBox)).Should().Be(0, "a double-click on the title must not maximise it");
        HitTest(picker, buttons.Minimise, new Point(23, 20)).Should().Be(HtClient);

        var closed = false;
        picker.Closed += (_, _) => closed = true;
        buttons.Close.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        closed.Should().BeTrue();
    });

    [Fact]
    public void Hit_test_reads_signed_coordinates()
    {
        CaptionHitTest.PointFromLParam(new IntPtr(unchecked((int)0xFFF6FFEC))).Should().Be(new Point(-20, -10));
        CaptionHitTest.PointFromLParam(new IntPtr((300 << 16) | 1200)).Should().Be(new Point(1200, 300));
    }

    [Theory]
    [InlineData(100, 0, true)]
    [InlineData(145, 39, true)]
    [InlineData(146, 20, false)]
    [InlineData(120, 40, false)]
    [InlineData(99, 20, false)]
    public void Hit_test_includes_the_top_left_edge_only(double x, double y, bool inside) =>
        CaptionHitTest.Contains(new Rect(100, 0, 46, 40), new Point(x, y)).Should().Be(inside);
}
