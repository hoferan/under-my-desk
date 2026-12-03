using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;

namespace UnderMyDesk.App.Theme;

/// <summary>
/// Minimise, maximise and close, drawn by the app at the full title bar height in the theme colours. The window
/// loses WS_SYSMENU so DWM stops drawing its own set; the system menu still opens from Alt+Space and a right-click on
/// the title bar. The maximise button reports itself as HTMAXBUTTON, which keeps the Windows 11 snap layouts.
/// </summary>
public sealed class CaptionButtons : StackPanel
{
    public const string MinimiseGlyph = "\uE921";
    public const string MaximiseGlyph = "\uE922";
    public const string RestoreGlyph = "\uE923";
    public const string CloseGlyph = "\uE8BB";

    const int GwlStyle = -16;
    const int WsSysMenu = 0x00080000;
    const int WsMaximizeBox = 0x00010000;

    const int WmStyleChanging = 0x007C;
    const int WmNcHitTest = 0x0084;
    const int WmNcMouseMove = 0x00A0;
    const int WmNcLButtonDown = 0x00A1;
    const int WmNcLButtonUp = 0x00A2;
    const int WmNcLButtonDblClk = 0x00A3;
    const int WmSysCommand = 0x0112;
    const int WmInitMenuPopup = 0x0117;
    const int WmNcMouseLeave = 0x02A2;

    const int HtMaxButton = 9;
    const int ScKeyMenu = 0xF100;

    Window? _window;
    IntPtr _hwnd;

    public CaptionButtons()
    {
        Orientation = Orientation.Horizontal;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Top;
        Minimise = Add(MinimiseGlyph, "Minimise", "CaptionButton");
        Maximise = Add(MaximiseGlyph, "Maximise", "CaptionButton");
        Close = Add(CloseGlyph, "Close", "CaptionCloseButton");
        Minimise.Click += (_, _) =>
        {
            if (_window is not null)
                _window.WindowState = WindowState.Minimized;
        };
        Maximise.Click += (_, _) => ToggleMaximised();
        Close.Click += (_, _) => _window?.Close();
    }

    public CaptionButton Minimise { get; }
    public CaptionButton Maximise { get; }
    public CaptionButton Close { get; }

    /// <summary>False for a window that can't be maximised: hides the button and drops WS_MAXIMIZEBOX.</summary>
    public bool CanMaximise
    {
        get => Maximise.Visibility == Visibility.Visible;
        set => Maximise.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    CaptionButton Add(string glyph, string name, string style)
    {
        var button = new CaptionButton { Glyph = glyph, ToolTip = name };
        AutomationProperties.SetName(button, name);
        button.SetResourceReference(StyleProperty, style);
        Children.Add(button);
        return button;
    }

    /// <summary>Takes over the caption buttons of <paramref name="window"/>. Call from its constructor.</summary>
    public void Attach(Window window)
    {
        _window = window;
        window.StateChanged += (_, _) => ShowState();
        window.SourceInitialized += (_, _) => Hook();
        ShowState();
    }

    void ShowState()
    {
        var maximised = _window?.WindowState == WindowState.Maximized;
        var name = maximised ? "Restore" : "Maximise";
        Maximise.Glyph = maximised ? RestoreGlyph : MaximiseGlyph;
        Maximise.ToolTip = name;
        AutomationProperties.SetName(Maximise, name);
    }

    void ToggleMaximised()
    {
        if (_window is not null)
            _window.WindowState = _window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    int RemovedStyles => CanMaximise ? WsSysMenu : WsSysMenu | WsMaximizeBox;

    void Hook()
    {
        _hwnd = new WindowInteropHelper(_window!).Handle;
        HwndSource.FromHwnd(_hwnd).AddHook(WndProc);
        SetWindowLong(_hwnd, GwlStyle, GetWindowLong(_hwnd, GwlStyle) & ~RemovedStyles);
        SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, 0, 0, SwpFrameChanged | SwpNoSize | SwpNoMove | SwpNoZOrder | SwpNoActivate);
    }

    IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WmStyleChanging when Int(wParam) == GwlStyle:
                // WPF rewrites the style when its own properties change. Strip the bits again so DWM draws no buttons.
                var styleNew = Marshal.ReadInt32(lParam, 4);
                Marshal.WriteInt32(lParam, 4, styleNew & ~RemovedStyles);
                break;
            case WmNcHitTest when CanMaximise && IsOverMaximise(lParam):
                handled = true;
                return HtMaxButton;
            case WmNcMouseMove:
                SetMaximiseHot(Int(wParam) == HtMaxButton);
                break;
            case WmNcMouseLeave:
                SetMaximiseHot(false);
                break;
            case WmNcLButtonDown or WmNcLButtonDblClk when Int(wParam) == HtMaxButton:
                Maximise.IsDown = true;
                handled = true;
                return IntPtr.Zero;
            case WmNcLButtonUp when Int(wParam) == HtMaxButton:
                handled = true;
                if (Maximise.IsDown)
                {
                    Maximise.IsDown = false;
                    ToggleMaximised();
                }
                return IntPtr.Zero;
            case WmNcLButtonUp:
                Maximise.IsDown = false;
                break;
            case WmSysCommand when (Int(wParam) & 0xFFF0) == ScKeyMenu && Int(lParam) == ' ':
                // Alt+Space. Without WS_SYSMENU Windows would ignore it.
                handled = true;
                ShowSystemMenu();
                return IntPtr.Zero;
            case WmInitMenuPopup when wParam == GetSystemMenu(hwnd, false):
                UpdateSystemMenu(wParam);
                break;
        }
        return IntPtr.Zero;
    }

    static int Int(IntPtr value) => unchecked((int)value.ToInt64());

    bool IsOverMaximise(IntPtr lParam)
    {
        if (!Maximise.IsVisible || PresentationSource.FromVisual(Maximise) is null)
            return false;
        // PointToScreen gives device pixels, the unit of the message.
        var bounds = new Rect(Maximise.PointToScreen(new Point(0, 0)),
            Maximise.PointToScreen(new Point(Maximise.ActualWidth, Maximise.ActualHeight)));
        return CaptionHitTest.Contains(bounds, CaptionHitTest.PointFromLParam(lParam));
    }

    void SetMaximiseHot(bool hot)
    {
        if (hot && !Maximise.IsHot)
        {
            // Asks for WM_NCMOUSELEAVE, which clears the hover once the mouse leaves the button.
            var track = new TrackMouseEventInfo
            {
                Size = Marshal.SizeOf<TrackMouseEventInfo>(),
                Flags = TmeLeave | TmeNonClient,
                Hwnd = _hwnd,
            };
            TrackMouseEvent(ref track);
        }
        Maximise.IsHot = hot;
        if (!hot)
            Maximise.IsDown = false;
    }

    void ShowSystemMenu()
    {
        if (!TitleBarOrigin(out var x, out var y))
            return;
        var menu = GetSystemMenu(_hwnd, false);
        var command = TrackPopupMenuEx(menu, TpmLeftButton | TpmReturnCmd, x, y, _hwnd, IntPtr.Zero);
        if (command != 0)
            PostMessage(_hwnd, WmSysCommand, new IntPtr(command), IntPtr.Zero);
    }

    // Below the left end of the title bar, where Windows opens the menu for Alt+Space.
    bool TitleBarOrigin(out int x, out int y)
    {
        x = y = 0;
        if (Parent is not FrameworkElement titleBar || PresentationSource.FromVisual(titleBar) is null)
            return false;
        var point = titleBar.PointToScreen(new Point(0, titleBar.ActualHeight));
        x = (int)point.X;
        y = (int)point.Y;
        return true;
    }

    const int ScSize = 0xF000;
    const int ScMove = 0xF010;
    const int ScMinimize = 0xF020;
    const int ScMaximize = 0xF030;
    const int ScRestore = 0xF120;
    const uint MfByCommand = 0x0;
    const uint MfGrayed = 0x1;

    void UpdateSystemMenu(IntPtr menu)
    {
        var state = _window?.WindowState ?? WindowState.Normal;
        var resizable = _window?.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
        Enable(menu, ScRestore, state != WindowState.Normal);
        Enable(menu, ScMove, state == WindowState.Normal);
        Enable(menu, ScSize, state == WindowState.Normal && resizable);
        Enable(menu, ScMinimize, state != WindowState.Minimized);
        Enable(menu, ScMaximize, state != WindowState.Maximized && CanMaximise);
    }

    static void Enable(IntPtr menu, int command, bool on) =>
        EnableMenuItem(menu, (uint)command, MfByCommand | (on ? 0 : MfGrayed));

    const uint SwpNoSize = 0x0001;
    const uint SwpNoMove = 0x0002;
    const uint SwpNoZOrder = 0x0004;
    const uint SwpNoActivate = 0x0010;
    const uint SwpFrameChanged = 0x0020;
    const uint TpmLeftButton = 0x0000;
    const uint TpmReturnCmd = 0x0100;
    const int TmeLeave = 0x2;
    const int TmeNonClient = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    struct TrackMouseEventInfo
    {
        public int Size;
        public int Flags;
        public IntPtr Hwnd;
        public int HoverTime;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    static extern bool TrackMouseEvent(ref TrackMouseEventInfo info);

    [DllImport("user32.dll")]
    static extern IntPtr GetSystemMenu(IntPtr hwnd, bool revert);

    [DllImport("user32.dll")]
    static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr parameters);

    [DllImport("user32.dll")]
    static extern bool EnableMenuItem(IntPtr menu, uint item, uint flags);

    [DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
}

/// <summary>Geometry for the caption button hit test, in device pixels.</summary>
public static class CaptionHitTest
{
    /// <summary>The screen point packed into a mouse message. Each half is signed: monitors left of or above the
    /// primary one have negative coordinates.</summary>
    public static Point PointFromLParam(IntPtr lParam)
    {
        var value = unchecked((int)lParam.ToInt64());
        return new Point((short)(value & 0xFFFF), (short)((value >> 16) & 0xFFFF));
    }

    /// <summary>Right and bottom edges are outside, so two buttons side by side never both claim a pixel.</summary>
    public static bool Contains(Rect bounds, Point point) =>
        point.X >= bounds.Left && point.X < bounds.Right && point.Y >= bounds.Top && point.Y < bounds.Bottom;
}
