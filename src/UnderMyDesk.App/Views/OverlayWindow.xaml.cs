using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using UnderMyDesk.App.Controls;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.Core.Placement;
using UnderMyDesk.Core.Stats;

namespace UnderMyDesk.App.Views;

/// <summary>
/// Always-on-top mini overlay shown while the pad is running. Never takes focus. Hovering or pinning it grows the
/// same surface to show the details, downward or upward, so the pill row never moves on screen.
/// </summary>
public sealed partial class OverlayWindow : Window
{
    const int GwlExStyle = -20;
    const int WsExToolWindow = 0x80;
    const int WsExNoActivate = 0x08000000;
    const double ScreenMargin = 24;
    const double ShadowMargin = 32;
    const double PillWidth = 236;
    const double PillHeight = 56;
    const double CompactHeight = 48;

    /// <summary>How far the details grow the pill. The window keeps this much room above and below it.</summary>
    internal const double DetailsHeight = 125;

    static readonly TimeSpan FadeDelay = TimeSpan.FromSeconds(5);
    static readonly Duration FadeDuration = new(TimeSpan.FromMilliseconds(300));
    static readonly Duration GrowDuration = new(TimeSpan.FromMilliseconds(200));
    static readonly Duration SweepDuration = new(TimeSpan.FromMilliseconds(600));
    static readonly TimeSpan HoverDelay = TimeSpan.FromMilliseconds(350);
    static readonly TimeSpan LeaveDelay = TimeSpan.FromMilliseconds(400);

    readonly TrackerService _tracker;
    readonly OverlayViewModel _viewModel;
    readonly DispatcherTimer _fadeTimer;
    readonly DispatcherTimer _hoverTimer;
    readonly DispatcherTimer _leaveTimer;
    bool _detailsBlocked;
    // While the pill is dragged: where the pointer holds it, from the pill's top left in device-independent units.
    Vector? _grab;
    Point _dragStart;
    bool _dragged;
    bool _hovered;
    bool _growsUp;
    // Counts layout changes, so a finished animation can tell whether a newer change replaced it.
    int _resizes;

    public OverlayWindow(TrackerService tracker)
    {
        InitializeComponent();
        _tracker = tracker;
        _viewModel = new OverlayViewModel(tracker);
        DataContext = _viewModel;
        Menu.DataContext = _viewModel;
        _fadeTimer = new DispatcherTimer { Interval = FadeDelay };
        _fadeTimer.Tick += (_, _) =>
        {
            _fadeTimer.Stop();
            FadeOut();
        };
        _hoverTimer = new DispatcherTimer { Interval = HoverDelay };
        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer.Stop();
            _hovered = true;
            UpdateDetails();
        };
        _leaveTimer = new DispatcherTimer { Interval = LeaveDelay };
        _leaveTimer.Tick += (_, _) =>
        {
            // MouseLeave also fires when the surface changes under a pointer that is still on it.
            if (IsPointerOnCard())
                return;
            CloseDetails();
        };
        IsVisibleChanged += (_, _) => UpdateDetails();
        // Pinned details stay open while the pill is dragged, so they may have to flip.
        LocationChanged += (_, _) => UpdateDirection();
        _viewModel.PropertyChanged += OnModelChanged;
        tracker.PropertyChanged += OnTrackerChanged;
        tracker.GoalReached += OnGoalReached;
        SystemEvents.DisplaySettingsChanged += OnScreenChanged;
        SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
        Closed += (_, _) =>
        {
            SystemEvents.DisplaySettingsChanged -= OnScreenChanged;
            SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
            tracker.PropertyChanged -= OnTrackerChanged;
            tracker.GoalReached -= OnGoalReached;
            _viewModel.PropertyChanged -= OnModelChanged;
            _viewModel.Dispose();
        };
        ApplyLayout(animate: false);
        UpdateVisibility();
    }

    /// <summary>True while the details grow above the pill.</summary>
    internal bool GrowsUp => _growsUp;

    /// <summary>The cursor in screen pixels. Tests replace it, so the real pointer never decides their outcome.</summary>
    internal Func<Point> PointerPosition { get; set; } = () =>
        GetCursorPos(out var p) ? new Point(p.X, p.Y) : new Point(double.NaN, double.NaN);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLong(hwnd, GwlExStyle, GetWindowLong(hwnd, GwlExStyle) | WsExToolWindow | WsExNoActivate);
    }

    void OnTrackerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TrackerService.IsRunning) or nameof(TrackerService.ShowOverlay))
            UpdateVisibility();
        else if (e.PropertyName is nameof(TrackerService.OverlayPinned))
            UpdateDetails();
    }

    void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(OverlayViewModel.IsExpanded))
        {
            if (_viewModel.IsExpanded)
                _growsUp = ShouldGrowUp();
            ApplyLayout(animate: IsVisible);
        }
        else if (e.PropertyName is nameof(OverlayViewModel.IsCompact))
        {
            ApplyLayout(animate: false);
        }
    }

    // Crossing the goal while the overlay is off has no moment; the ring is simply gold the next time it shows.
    void OnGoalReached(DayTotals today)
    {
        if (!IsVisible)
            return;
        _viewModel.CelebrateGoal();
        if (SystemParameters.ClientAreaAnimation)
            Ring.BeginAnimation(SlatRing.GoalSweepProperty,
                new DoubleAnimation(0, 1, SweepDuration) { FillBehavior = FillBehavior.Stop });
    }

    /// <summary>
    /// Sizes the surface for compact or full, closed or open, and puts the details above or below the pill row.
    /// Animates the size when <paramref name="animate"/> is set and Windows animates controls.
    /// </summary>
    void ApplyLayout(bool animate)
    {
        var compact = _viewModel.IsCompact;
        var open = _viewModel.IsExpanded;
        var up = _growsUp;
        var row = (compact ? CompactHeight : PillHeight) - 2;

        Card.CornerRadius = new CornerRadius(compact ? 24 : 28);
        RingHost.Width = RingHost.Height = compact ? 36 : 40;
        Row.Height = row;
        Row.Margin = compact ? new Thickness(5, 0, 17, 0) : new Thickness(7, 0, 18, 0);
        Main.Margin = new Thickness(compact ? 9 : 12, 0, 0, 0);
        StepsText.FontSize = compact ? 19 : 22;
        StepsText.LineHeight = compact ? 24 : 26;
        StepsLabel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        Side.Visibility = compact && !open ? Visibility.Collapsed : Visibility.Visible;

        // A compact pill sits in the middle of the full pill's place.
        var inset = DetailsHeight + (PillHeight - (row + 2)) / 2;
        var anchor = up ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        Card.VerticalAlignment = Row.VerticalAlignment = Details.VerticalAlignment = anchor;
        Card.Margin = up ? new Thickness(0, 0, 0, inset) : new Thickness(0, inset, 0, 0);
        Details.Margin = up ? new Thickness(18, 0, 18, row) : new Thickness(18, row, 18, 0);
        Grid.SetRow(Foot, up ? 0 : 3);
        Foot.Margin = up ? new Thickness(0, 12, 0, 8) : new Thickness(0, 10, 0, 10);
        Grid.SetRow(Rule, up ? 3 : 0);
        Rule.Margin = up ? new Thickness(0, 11, 0, 0) : new Thickness(0, 0, 0, 11);

        if (open)
            Details.Visibility = Visibility.Visible;
        var resize = ++_resizes;
        animate &= SystemParameters.ClientAreaAnimation;
        Resize(HeightProperty, Card.ActualHeight, row + 2 + (open ? DetailsHeight : 0), animate, () =>
        {
            if (resize == _resizes && !_viewModel.IsExpanded)
                Details.Visibility = Visibility.Collapsed;
        });
        // Compact and closed, the pill is as wide as the step count needs.
        var full = !compact || open;
        Row.Measure(new Size(double.PositiveInfinity, row));
        Resize(WidthProperty, Card.ActualWidth, full ? PillWidth : Row.DesiredSize.Width + 2, animate, null,
            full ? PillWidth : double.NaN);
    }

    // Sets the final size and, when animating, runs a short animation to it from the current size.
    void Resize(DependencyProperty property, double from, double to, bool animate, Action? done, double? final = null)
    {
        Card.BeginAnimation(property, null);
        Card.SetValue(property, final ?? to);
        if (!animate || from <= 0 || Math.Abs(from - to) < 0.5)
        {
            done?.Invoke();
            return;
        }
        var grow = new DoubleAnimation(from, to, GrowDuration)
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        if (done is not null)
            grow.Completed += (_, _) => done();
        Card.BeginAnimation(property, grow);
    }

    void UpdateVisibility()
    {
        if (!_tracker.ShowOverlay)
        {
            CancelFade();
            if (IsVisible)
                HideOverlay();
            return;
        }

        if (_tracker.IsRunning)
        {
            CancelFade();
            if (!IsVisible)
            {
                RestorePosition();
                Show();
                KeepInsideWorkArea();
            }
        }
        else if (IsVisible && !_fadeTimer.IsEnabled && Opacity >= 1)
        {
            _fadeTimer.Start();
        }
    }

    void CancelFade()
    {
        _fadeTimer.Stop();
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
    }

    void FadeOut()
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            HideOverlay();
            Opacity = 1;
            return;
        }

        var fade = new DoubleAnimation(0, FadeDuration);
        fade.Completed += (_, _) =>
        {
            if (Opacity > 0)
                return;
            HideOverlay();
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
        };
        BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>
    /// Puts the pill where it was saved, or in the corner of the primary monitor. Works in device pixels, as
    /// device-independent positions mean different places on monitors with different scales.
    /// </summary>
    void RestorePosition()
    {
        var handle = new WindowInteropHelper(this).EnsureHandle();
        if (PillFit.Place(_tracker.Settings.OverlayPill, Monitors.All(), new DipSize(PillWidth, PillHeight),
                ScreenMargin) is not { } place)
            return;
        // The window keeps the shadow margin around the pill and the room for the details above it.
        var x = place.TopLeft.X - (int)Math.Round(ShadowMargin * place.Scale);
        var y = place.TopLeft.Y - (int)Math.Round((ShadowMargin + DetailsHeight) * place.Scale);
        // Moving onto a monitor with another scale makes Windows rescale the window and may shift it, so the second
        // call puts it back.
        for (var i = 0; i < 2; i++)
            SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, NoSize | NoZOrder | NoActivate | NoOwnerZOrder);
    }

    void Card_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed)
            return;
        // A press starts a drag: unpinned details stay closed until the pointer leaves the pill.
        _detailsBlocked = true;
        CloseDetails();
        if (e.ClickCount == 2)
        {
            OpenApp();
            return;
        }
        if (BeginDrag())
            Card.CaptureMouse();
    }

    void Card_MouseMove(object sender, MouseEventArgs e)
    {
        if (_grab is not null)
            DragTo();
    }

    void Card_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_grab is null)
            return;
        // Releasing the capture already ends the drag through LostMouseCapture. The call below covers a drag that
        // never got the capture; a second EndDrag does nothing.
        Card.ReleaseMouseCapture();
        EndDrag();
    }

    void Card_LostMouseCapture(object sender, MouseEventArgs e) => EndDrag();

    /// <summary>
    /// Starts dragging the pill from where the pointer is. The window moves itself instead of using DragMove:
    /// Windows keeps a dragged window's top edge on the screen, and the room kept for the details above the pill
    /// would then hold the pill 157 px below the top.
    /// </summary>
    internal bool BeginDrag()
    {
        var cursor = PointerPosition();
        if (double.IsNaN(cursor.X) || DeviceScale() is not { } scale)
            return false;
        _grab = (cursor - PillOnScreen().TopLeft) / scale;
        _dragStart = cursor;
        _dragged = false;
        return true;
    }

    /// <summary>Moves the pill with the pointer, once the pointer has moved more than the system drag distance.</summary>
    internal void DragTo()
    {
        if (_grab is not { } grab || DeviceScale() is not { } scale)
            return;
        var cursor = PointerPosition();
        if (double.IsNaN(cursor.X))
            return;
        if (!_dragged)
        {
            if (Math.Abs(cursor.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance * scale
                && Math.Abs(cursor.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance * scale)
                return;
            _dragged = true;
        }
        // The scale is read again on every move, so the pill stays under the pointer on a monitor with another scale.
        var shift = cursor - grab * scale - PillOnScreen().TopLeft;
        var (dx, dy) = ((int)Math.Round(shift.X), (int)Math.Round(shift.Y));
        var handle = new WindowInteropHelper(this).Handle;
        if ((dx == 0 && dy == 0) || !GetWindowRect(handle, out var window))
            return;
        SetWindowPos(handle, IntPtr.Zero, window.Left + dx, window.Top + dy, 0, 0,
            NoSize | NoZOrder | NoActivate | NoOwnerZOrder);
    }

    /// <summary>Ends a drag: the pill moves back inside the margin and its place is saved.</summary>
    internal void EndDrag()
    {
        if (_grab is null)
            return;
        _grab = null;
        if (!_dragged)
            return;
        KeepInsideWorkArea();
        SavePosition();
    }

    double? DeviceScale() => PresentationSource.FromVisual(Reserve)?.CompositionTarget?.TransformToDevice.M11;

    // A changed screen layout or a moved taskbar can leave the pill at the edge or off screen. The saved position
    // stays as it is, so the pill goes back there when that screen returns.
    void OnScreenChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(() =>
        {
            if (IsVisible)
                KeepInsideWorkArea();
        });

    void OnSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.WorkArea))
            OnScreenChanged(sender, e);
    }

    /// <summary>
    /// Moves the pill back inside the work area of its monitor, <see cref="ScreenMargin"/> from each edge. A compact
    /// pill counts at full width, so it has room to grow when hovered. Open details flip up near the bottom edge.
    /// </summary>
    internal void KeepInsideWorkArea()
    {
        if (WorkArea() is not { } work || PresentationSource.FromVisual(Reserve)?.CompositionTarget is not { } target)
            return;

        // Device pixels from here on; the result goes back to Left and Top in device-independent units.
        var scale = target.TransformToDevice.M11;
        var pill = PillOnScreen();
        var margin = ScreenMargin * scale;
        var dx = Nudge(pill.Left, pill.Width, work.Left, work.Right, margin);
        var dy = Nudge(pill.Top, pill.Height, work.Top, work.Bottom, margin);
        if (dx != 0 || dy != 0)
        {
            Left += dx / scale;
            Top += dy / scale;
        }
        UpdateDirection();
    }

    /// <summary>
    /// How far to move a span starting at <paramref name="start"/> so that it keeps <paramref name="margin"/> to both
    /// ends of the range from <paramref name="min"/> to <paramref name="max"/>. Too long a span goes to the start.
    /// </summary>
    internal static double Nudge(double start, double length, double min, double max, double margin)
    {
        var low = min + margin;
        var high = max - margin - length;
        if (high < low || start < low)
            return low - start;
        return start > high ? high - start : 0;
    }

    /// <summary>True when the details fit between the pill and the bottom of the work area, margin included.</summary>
    internal static bool FitsBelow(double pillBottom, double workBottom, double detailsHeight, double scale) =>
        pillBottom + (detailsHeight + ScreenMargin) * scale <= workBottom;

    internal void SavePosition()
    {
        var pill = PillOnScreen();
        _tracker.SetOverlayPosition(new PixelPoint((int)Math.Round(pill.Left), (int)Math.Round(pill.Top)));
    }

    // The full pill's place in screen pixels, whatever size the surface has right now.
    Rect PillOnScreen() =>
        new(Reserve.PointToScreen(new Point(0, DetailsHeight)),
            Reserve.PointToScreen(new Point(PillWidth, DetailsHeight + PillHeight)));

    bool ShouldGrowUp()
    {
        if (!IsVisible || WorkArea() is not { } work
            || PresentationSource.FromVisual(Reserve)?.CompositionTarget is not { } target)
            return _growsUp;
        return !FitsBelow(PillOnScreen().Bottom, work.Bottom, DetailsHeight, target.TransformToDevice.M11);
    }

    void UpdateDirection()
    {
        if (!_viewModel.IsExpanded)
            return;
        var up = ShouldGrowUp();
        if (up == _growsUp)
            return;
        _growsUp = up;
        ApplyLayout(animate: false);
    }

    void Card_MouseEnter(object sender, MouseEventArgs e)
    {
        _leaveTimer.Stop();
        if (!_detailsBlocked && !_hovered)
            _hoverTimer.Start();
    }

    void Card_MouseLeave(object sender, MouseEventArgs e)
    {
        _detailsBlocked = false;
        _hoverTimer.Stop();
        _leaveTimer.Start();
    }

    void Menu_Opened(object sender, RoutedEventArgs e)
    {
        _detailsBlocked = true;
        CloseDetails();
    }

    void Open_Click(object sender, RoutedEventArgs e) => OpenApp();

    static void OpenApp()
    {
        if (Application.Current is App app)
            app.ShowMainWindow();
    }

    /// <summary>Closes the details opened by hovering. Pinned details stay open.</summary>
    void CloseDetails()
    {
        _hoverTimer.Stop();
        _leaveTimer.Stop();
        _hovered = false;
        UpdateDetails();
    }

    void UpdateDetails() => _viewModel.IsExpanded = IsVisible && (_hovered || _tracker.OverlayPinned);

    bool IsPointerOnCard() =>
        IsVisible
        && new Rect(Card.PointToScreen(new Point()), Card.PointToScreen(new Point(Card.ActualWidth, Card.ActualHeight)))
            .Contains(PointerPosition());

    void HideOverlay()
    {
        CloseDetails();
        Hide();
    }

    // The work area of the overlay's monitor, in device pixels.
    Rect? WorkArea()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (hwnd == IntPtr.Zero || !GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info))
            return null;
        return new Rect(new Point(info.Work.Left, info.Work.Top), new Point(info.Work.Right, info.Work.Bottom));
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativePoint
    {
        public int X, Y;
    }

    [DllImport("user32.dll")]
    static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    const uint NoSize = 0x0001;
    const uint NoZOrder = 0x0004;
    const uint NoActivate = 0x0010;
    const uint NoOwnerZOrder = 0x0200;

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    static extern int SetWindowLong(IntPtr hwnd, int index, int value);
}
