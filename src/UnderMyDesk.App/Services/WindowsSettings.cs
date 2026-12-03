using System.Diagnostics;

namespace UnderMyDesk.App.Services;

/// <summary>Opens pages of the Windows Settings app.</summary>
public static class WindowsSettings
{
    public static void OpenBluetooth()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Write($"opening Bluetooth settings failed: {ex.Message}");
        }
    }
}
