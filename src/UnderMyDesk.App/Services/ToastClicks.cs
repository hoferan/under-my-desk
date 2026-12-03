using System.Collections.Concurrent;
using CommunityToolkit.WinUI.Notifications;

namespace UnderMyDesk.App.Services;

/// <summary>
/// Receives toast clicks. Windows reports them on a background thread: in this process when it runs, otherwise in a
/// new process that it starts for the click. Clicks that arrive before <see cref="Handle"/> wait in a queue.
/// </summary>
public static class ToastClicks
{
    static readonly BlockingCollection<string> Early = new();
    static readonly object Gate = new();
    static Action<string>? s_handler;
    static bool s_listening;

    /// <summary>True when Windows started this process for a toast click.</summary>
    public static bool LaunchedByClick => ToastNotificationManagerCompat.WasCurrentProcessToastActivated();

    public static void Listen()
    {
        lock (Gate)
        {
            if (s_listening)
                return;
            s_listening = true;
        }
        ToastNotificationManagerCompat.OnActivated += e => Deliver(e.Argument);
    }

    /// <summary>The arguments of the click that started this process, or null when none came in time.</summary>
    public static string? TakeLaunchArgument(TimeSpan timeout) => Early.TryTake(out var argument, timeout) ? argument : null;

    /// <summary>Calls <paramref name="handler"/> for the clicks waiting so far and every later one, on a background thread.</summary>
    public static void Handle(Action<string> handler)
    {
        lock (Gate)
            s_handler = handler;
        while (Early.TryTake(out var argument))
            handler(argument);
    }

    internal static void Deliver(string argument)
    {
        Action<string>? handler;
        lock (Gate)
        {
            handler = s_handler;
            if (handler is null)
                Early.Add(argument);
        }
        handler?.Invoke(argument);
    }
}
