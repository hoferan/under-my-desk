using UnderMyDesk.Core.Appearance;
using UnderMyDesk.Core.Placement;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.Settings;

public sealed class AppSettings
{
    /// <summary>The known pads in the order they were added. Replace the list to change it; never mutate it.</summary>
    public IReadOnlyList<PadEntry> Pads { get; set; } = [];
    public int DailyStepGoal { get; set; } = 10000;

    /// <summary>Where the overlay's pill was dropped last: its top-left corner in device pixels.</summary>
    public PixelPoint? OverlayPill { get; set; }

    public DateOnly? GoalToastShownOn { get; set; }

    /// <summary>True once the toast saying that the app goes on in the tray was shown, after the first close.</summary>
    public bool TrayHintShown { get; set; }
    public bool StartWithWindows { get; set; } = true;
    public bool OpenWindowOnStart { get; set; }
    public bool ShowOverlay { get; set; } = true;
    public bool OverlayPinned { get; set; }
    public bool OverlayCompact { get; set; }
    public bool NavCollapsed { get; set; }

    /// <summary>Where the main window was when it was last hidden or closed. Null until it has been open once.</summary>
    public WindowPlacement? MainWindow { get; set; }

    public UnitPrefs Units { get; set; } = UnitPrefs.DefaultFor(HomeRegion.IsMetric);
    public ThemeMode Theme { get; set; } = ThemeMode.System;

    /// <summary>True once the welcome screen was finished or skipped.</summary>
    public bool SetupDone { get; set; }

    /// <summary>
    /// The version whose notes were opened, or whose "updated" bar was closed. Null in settings from 1.0.0, which
    /// had no notes.
    /// </summary>
    public string? NotesSeenVersion { get; set; }
}
