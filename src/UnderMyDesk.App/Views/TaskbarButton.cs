using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shell;
using CommunityToolkit.Mvvm.Input;
using UnderMyDesk.App.Services;
using UnderMyDesk.Core.Stats;

namespace UnderMyDesk.App.Views;

/// <summary>
/// The main window's taskbar button, there while the window is open: today's steps toward the goal as progress, a
/// short status on the preview and a button under it that shows or hides the overlay.
/// </summary>
sealed class TaskbarButton
{
    internal const double IconSize = 16;

    static readonly ImageSource ShowIcon = Icon(Eye());
    static readonly ImageSource HideIcon = Icon(SlashedEye());

    readonly TrackerService _tracker;

    public TaskbarButton(Window window, TrackerService tracker)
    {
        _tracker = tracker;
        Overlay = new ThumbButtonInfo { Command = new RelayCommand(() => tracker.ShowOverlay = !tracker.ShowOverlay) };
        Info = new TaskbarItemInfo { ThumbButtonInfos = [Overlay] };
        window.TaskbarItemInfo = Info;
        // The window lives as long as the app (closing only hides it), so the handler is never removed.
        tracker.PropertyChanged += OnTrackerChanged;
        Update();
    }

    public TaskbarItemInfo Info { get; }
    public ThumbButtonInfo Overlay { get; }

    void OnTrackerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TrackerService.Today) or nameof(TrackerService.DailyGoal)
            or nameof(TrackerService.IsRunning) or nameof(TrackerService.Connected)
            or nameof(TrackerService.CurrentWalk) or nameof(TrackerService.ShowOverlay)
            or nameof(TrackerService.ConnectionStatus) or nameof(TrackerService.RegionalFormat))
            Update();
    }

    void Update()
    {
        var steps = _tracker.Today.Steps;
        Info.ProgressState = GoalProgress.State(steps, _tracker.CurrentWalk is not null, _tracker.Connected) switch
        {
            GoalProgressState.Normal => TaskbarItemProgressState.Normal,
            GoalProgressState.Paused => TaskbarItemProgressState.Paused,
            _ => TaskbarItemProgressState.None,
        };
        Info.ProgressValue = GoalProgress.Value(steps, _tracker.DailyGoal);
        Info.Description = GoalProgress.Description(steps, _tracker.DailyGoal, _tracker.ConnectionStatus.Short);

        var shown = _tracker.ShowOverlay;
        Overlay.Description = shown ? "Hide overlay" : "Show overlay";
        Overlay.ImageSource = shown ? HideIcon : ShowIcon;
    }

    /// <summary>
    /// A solid eye on a 16 x 16 grid: the almond filled, the iris cut out as a ring around a filled pupil. Solid shapes
    /// stay readable on the dark preview, where a thin outline glyph fades away.
    /// </summary>
    internal static Geometry Eye()
    {
        var almond = Geometry.Parse("M 0.5,8 C 3,2.2 13,2.2 15.5,8 C 13,13.8 3,13.8 0.5,8 Z");
        var iris = new EllipseGeometry(new Point(8, 8), 3.4, 3.4);
        var pupil = new EllipseGeometry(new Point(8, 8), 1.9, 1.9);
        return Geometry.Combine(Geometry.Combine(almond, iris, GeometryCombineMode.Exclude, null),
            pupil, GeometryCombineMode.Union, null);
    }

    /// <summary>The eye crossed out, with a gap on each side of the slash so it reads at 16 px.</summary>
    internal static Geometry SlashedEye()
    {
        static Geometry Slash(double width) => new LineGeometry(new Point(2, 1.5), new Point(14, 14.5))
            .GetWidenedPathGeometry(new Pen(Brushes.White, width)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
            });
        var cut = Geometry.Combine(Eye(), Slash(4.0), GeometryCombineMode.Exclude, null);
        return Geometry.Combine(cut, Slash(1.8), GeometryCombineMode.Union, null);
    }

    /// <summary>
    /// The glyph as a vector image in pure white, because the taskbar preview is dark in both themes. WPF renders the
    /// image at the small icon size of the display, so it stays sharp at 150 % and 200 %.
    /// </summary>
    internal static ImageSource Icon(Geometry glyph)
    {
        var drawing = new DrawingGroup();
        // The transparent square keeps the image at 16 x 16 whatever the glyph's own bounds.
        drawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null,
            new RectangleGeometry(new Rect(0, 0, IconSize, IconSize))));
        drawing.Children.Add(new GeometryDrawing(Brushes.White, null, glyph));
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }
}
