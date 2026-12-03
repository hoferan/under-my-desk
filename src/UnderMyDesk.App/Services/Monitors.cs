using System.Runtime.InteropServices;
using UnderMyDesk.Core.Placement;

namespace UnderMyDesk.App.Services;

/// <summary>The monitors connected now, in device pixels.</summary>
static class Monitors
{
    const uint PrimaryMonitor = 1;
    const int EffectiveDpi = 0;

    public static IReadOnlyList<MonitorArea> All()
    {
        var monitors = new List<MonitorArea>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                var scale = GetDpiForMonitor(monitor, EffectiveDpi, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1.0;
                var work = info.Work;
                monitors.Add(new MonitorArea(new PixelRect(work.Left, work.Top, work.Right - work.Left, work.Bottom - work.Top),
                    scale, (info.Flags & PrimaryMonitor) != 0));
            }
            return true;
        }, IntPtr.Zero);
        return monitors;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);

    [DllImport("user32.dll")]
    static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll")]
    static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("shcore.dll")]
    static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
}
