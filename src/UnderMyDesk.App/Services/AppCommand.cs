using CommunityToolkit.WinUI.Notifications;

namespace UnderMyDesk.App.Services;

public enum AppAction
{
    /// <summary>Show the main window, on <see cref="AppCommand.Section"/> when one is given.</summary>
    Open,

    /// <summary>Restart into a downloaded update, or show Settings > About when none is ready.</summary>
    Restart,
}

/// <summary>
/// What a toast click or a second start asks the running app to do. Written in the toast argument format
/// ("action=open;section=Today"), which the toasts carry and the single-instance signal passes on.
/// </summary>
public sealed record AppCommand(AppAction Action, string? Section)
{
    const string ActionKey = "action";
    const string SectionKey = "section";

    /// <summary>The places a command can open. "Pads", "Data" and "About" are parts of Settings.</summary>
    public static readonly IReadOnlyList<string> Sections = ["Today", "History", "Settings", "Pads", "Data", "About"];

    public static AppCommand Open(string? section = null) => new(AppAction.Open, section);

    public static AppCommand Restart { get; } = new(AppAction.Restart, null);

    /// <summary>Empty, unknown or broken text opens the main window where it was.</summary>
    public static AppCommand Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Open();
        try
        {
            var args = ToastArguments.Parse(text);
            if (args.TryGetValue(ActionKey, out string action) && action == "restart")
                return Restart;
            return args.TryGetValue(SectionKey, out string section) && Sections.Contains(section)
                ? Open(section)
                : Open();
        }
        catch (Exception)
        {
            return Open();
        }
    }

    public string Format()
    {
        var args = new ToastArguments().Add(ActionKey, Action == AppAction.Restart ? "restart" : "open");
        if (Section is not null)
            args.Add(SectionKey, Section);
        return args.ToString();
    }

    /// <summary>Puts the command on a toast, so clicking the toast sends it.</summary>
    public ToastContentBuilder AddTo(ToastContentBuilder toast)
    {
        toast.AddArgument(ActionKey, Action == AppAction.Restart ? "restart" : "open");
        if (Section is not null)
            toast.AddArgument(SectionKey, Section);
        return toast;
    }

    /// <summary>Puts the command on a toast button; it replaces the toast's own arguments for that button.</summary>
    public ToastButton AddTo(ToastButton button)
    {
        button.AddArgument(ActionKey, Action == AppAction.Restart ? "restart" : "open");
        if (Section is not null)
            button.AddArgument(SectionKey, Section);
        return button;
    }

    /// <summary>True when the app should restart into the downloaded update now.</summary>
    public bool RestartsNow(bool updateReady) => Action == AppAction.Restart && updateReady;

    /// <summary>
    /// The section to show; null keeps the one shown last. A restart without a ready update, for example because
    /// it was installed in the meantime, shows Settings > About.
    /// </summary>
    public string? WindowSection => Action == AppAction.Restart ? "About" : Section;
}
