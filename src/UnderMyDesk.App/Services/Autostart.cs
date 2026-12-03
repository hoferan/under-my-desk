using Microsoft.Win32;

namespace UnderMyDesk.App.Services;

public static class Autostart
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "UnderMyDesk";

    public static void Set(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            // Installed, this is %LocalAppData%\UnderMyDesk.App\current\UnderMyDesk.exe. Updates replace the files in
            // that folder and keep its path, so the value stays valid.
            if (enabled)
                key.SetValue(ValueName, $"\"{Environment.ProcessPath}\"");
            else
                key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            Log.Write($"autostart {(enabled ? "on" : "off")} failed: {ex.Message}");
        }
    }
}
