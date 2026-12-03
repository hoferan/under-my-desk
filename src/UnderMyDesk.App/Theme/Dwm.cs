using System.Runtime.InteropServices;

namespace UnderMyDesk.App.Theme;

static class Dwm
{
    public const int UseImmersiveDarkMode = 20;
    public const int SystemBackdropType = 38;
    public const int CaptionColor = 35;
    public const int ColorNone = unchecked((int)0xFFFFFFFE);

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Sets a DWM window attribute. Older Windows builds reject attributes they don't know; the call just does nothing there.</summary>
    public static void Set(IntPtr hwnd, int attribute, int value)
    {
        if (hwnd == IntPtr.Zero)
            return;
        try
        {
            DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
        }
    }
}
