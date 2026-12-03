namespace UnderMyDesk.Core.Setup;

/// <summary>What the app shows when it starts.</summary>
public enum StartWindow
{
    /// <summary>Only the tray icon.</summary>
    None,

    /// <summary>The main window, on the section shown last.</summary>
    LastShown,
    Today,

    /// <summary>The main window, scrolled to Settings > Pads.</summary>
    Pads,
}

public static class FirstRun
{
    /// <summary>
    /// True until the welcome screen was finished or skipped. Settings that already hold a pad come from before the
    /// welcome screen existed and count as set up.
    /// </summary>
    public static bool ShowWelcome(bool setupDone, int padCount) => !setupDone && padCount == 0;

    /// <summary>
    /// A finished welcome goes on to Today. A skipped one goes to the pads, so the app doesn't vanish into the tray
    /// without a pad. Later starts open the window only when the setting asks for it.
    /// </summary>
    public static StartWindow WindowAtStart(bool welcomeShown, bool welcomeFinished, bool openWindowOnStart) =>
        welcomeShown ? welcomeFinished ? StartWindow.Today : StartWindow.Pads
        : openWindowOnStart ? StartWindow.LastShown
        : StartWindow.None;
}
