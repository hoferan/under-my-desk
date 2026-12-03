using System.Diagnostics;
using System.IO;
using UnderMyDesk.App.Settings;

namespace UnderMyDesk.App.Services;

/// <summary>Opens web pages, files and folders with the Windows shell. Failures are only logged.</summary>
public static class Shell
{
    /// <summary>A URL or a file, in its default app.</summary>
    public static void Open(string target) =>
        Run($"opening {target}", () => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }));

    public static void OpenDataFolder() => Run("opening the data folder", () =>
    {
        Directory.CreateDirectory(SettingsStore.DataFolder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{SettingsStore.DataFolder}\"") { UseShellExecute = true });
    });

    /// <summary>File Explorer on the file's folder, with the file selected.</summary>
    public static void ShowFile(string path) => Run($"showing {path}", () =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }));

    static void Run(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Log.Write($"{what} failed: {ex.Message}");
        }
    }
}
