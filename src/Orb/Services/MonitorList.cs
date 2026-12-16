using System.Runtime.InteropServices;
using Orb.Native;

namespace Orb.Services;

internal static unsafe class MonitorList
{
    [ThreadStatic]
    private static List<nint>? t_found;

    public static nint Find(string device)
    {
        t_found = [];
        User32.EnumDisplayMonitors(0, 0, &Collect, 0);
        foreach (var monitor in t_found)
        {
            MONITORINFOEXW info = default;
            info.cbSize = (uint)sizeof(MONITORINFOEXW);
            if (!User32.GetMonitorInfo(monitor, &info)) continue;
            var name = new string(info.szDevice);
            if (string.Equals(name, device, StringComparison.OrdinalIgnoreCase)) return monitor;
        }
        return 0;
    }

    [UnmanagedCallersOnly]
    private static int Collect(nint monitor, nint hdc, RECT* rect, nint data)
    {
        t_found?.Add(monitor);
        return 1;
    }
}
