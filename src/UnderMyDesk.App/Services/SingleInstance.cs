using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;

namespace UnderMyDesk.App.Services;

/// <summary>
/// Owns the app-wide mutex. A second instance passes its message (an <see cref="AppCommand"/>, empty for a plain
/// start) to the first and then exits.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    const string AppName = "UnderMyDesk";
    const int AsfwAny = -1;
    const int MessageBytes = 1024;

    readonly Mutex _mutex;
    readonly EventWaitHandle _show;
    readonly MemoryMappedFile _message;
    RegisteredWaitHandle? _wait;

    SingleInstance(Mutex mutex, EventWaitHandle show, MemoryMappedFile message)
    {
        _mutex = mutex;
        _show = show;
        _message = message;
    }

    /// <summary>Returns null when another instance already runs; that instance has been sent <paramref name="message"/>.</summary>
    public static SingleInstance? TryClaim(string message = "") => TryClaim(message, AppName);

    /// <summary>Tests pass their own <paramref name="name"/>, so they never take the app's mutex.</summary>
    internal static SingleInstance? TryClaim(string message, string name)
    {
        // Both instances create-or-open the event and the message, so a signal sent before the first one listens
        // is kept.
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.Show");
        var box = MemoryMappedFile.CreateOrOpen($@"Local\{name}.Message", MessageBytes);
        var mutex = new Mutex(true, $@"Local\{name}", out var createdNew);
        if (createdNew)
            return new SingleInstance(mutex, show, box);

        Write(box, message);
        // Lets the first instance take the foreground; Windows would otherwise only flash its taskbar button.
        AllowSetForegroundWindow(AsfwAny);
        show.Set();
        mutex.Dispose();
        box.Dispose();
        show.Dispose();
        return null;
    }

    /// <summary>
    /// Calls <paramref name="onMessage"/> on a thread-pool thread each time another instance starts, with the message
    /// it sent.
    /// </summary>
    public void Listen(Action<string> onMessage) =>
        _wait = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => onMessage(Take(_message)), null,
            Timeout.Infinite, executeOnlyOnce: false);

    // A length, then UTF-8 bytes. When two instances start at the same moment, the first one may see only one of
    // their messages.
    static void Write(MemoryMappedFile box, string message)
    {
        var bytes = Encoding.UTF8.GetBytes(message);
        if (bytes.Length > MessageBytes - sizeof(int))
            bytes = [];
        using var view = box.CreateViewAccessor();
        view.WriteArray(sizeof(int), bytes, 0, bytes.Length);
        view.Write(0, bytes.Length);
    }

    static string Take(MemoryMappedFile box)
    {
        using var view = box.CreateViewAccessor();
        var length = Math.Clamp(view.ReadInt32(0), 0, MessageBytes - sizeof(int));
        var bytes = new byte[length];
        view.ReadArray(sizeof(int), bytes, 0, length);
        view.Write(0, 0);
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>Call on the thread that claimed the mutex.</summary>
    public void Dispose()
    {
        _wait?.Unregister(null);
        _mutex.ReleaseMutex();
        _mutex.Dispose();
        _message.Dispose();
        _show.Dispose();
    }

    [DllImport("user32.dll")]
    static extern bool AllowSetForegroundWindow(int processId);
}
