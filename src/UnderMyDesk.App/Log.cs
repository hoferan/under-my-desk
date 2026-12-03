using System.Globalization;
using System.IO;
using UnderMyDesk.App.Settings;
using UnderMyDesk.Core.Pads;

namespace UnderMyDesk.App;

/// <summary>Appends timestamped lines to undermydesk.log in the data folder. Thread-safe, never throws.</summary>
public static class Log
{
    const long MaxBytes = 1024 * 1024;
    static readonly object Gate = new();
    static string LogPath => Path.Combine(SettingsStore.DataFolder, "undermydesk.log");

    /// <summary>Set by the --log-frames switch.</summary>
    public static bool LogFrames { get; set; }

    public static void TruncateIfLarge()
    {
        try
        {
            lock (Gate)
            {
                var file = new FileInfo(LogPath);
                if (file.Exists && file.Length > MaxBytes)
                    File.WriteAllText(LogPath, "");
            }
        }
        catch
        {
            // Logging must never take the app down.
        }
    }

    public static void Write(string message)
    {
        try
        {
            var line = string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
            lock (Gate)
            {
                Directory.CreateDirectory(SettingsStore.DataFolder);
                File.AppendAllText(LogPath, line);
            }
        }
        catch
        {
            // Logging must never take the app down.
        }
    }

    public static void Frame(PadFrame frame)
    {
        if (!LogFrames)
            return;
        Write(frame.HasCounters
            ? string.Create(CultureInfo.InvariantCulture,
                $"frame {frame.Status} speed={frame.SpeedKmh:0.00} km/h time={TimeSpan.FromSeconds(frame.ElapsedSec!.Value)} dist={frame.DistanceM:0} m kcal={frame.Kcal:0.0} steps={frame.Steps}")
            : $"frame {frame.Status}");
    }
}
