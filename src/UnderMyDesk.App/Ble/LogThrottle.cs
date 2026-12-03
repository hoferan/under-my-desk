namespace UnderMyDesk.App.Ble;

/// <summary>
/// Writes each distinct message at most once per interval. Repeats in between are counted and the count is added
/// to the next write of that message.
/// </summary>
internal sealed class LogThrottle(TimeSpan interval, Func<DateTime> now, Action<string> write)
{
    readonly object _gate = new();
    readonly Dictionary<string, (DateTime WrittenAt, int Held)> _seen = [];

    public void Write(string message)
    {
        string line;
        lock (_gate)
        {
            var at = now();
            var held = 0;
            if (_seen.TryGetValue(message, out var entry))
            {
                if (at - entry.WrittenAt < interval)
                {
                    _seen[message] = entry with { Held = entry.Held + 1 };
                    return;
                }
                held = entry.Held;
            }
            _seen[message] = (at, 0);
            line = held > 0 ? $"{message} ({held} more since last logged)" : message;
        }
        write(line);
    }

    /// <summary>Forgets all messages, so the next of each is written right away.</summary>
    public void Reset()
    {
        lock (_gate)
            _seen.Clear();
    }
}
