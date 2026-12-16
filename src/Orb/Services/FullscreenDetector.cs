using Orb.Native;

namespace Orb.Services;

internal static unsafe class FullscreenDetector
{
    public static bool IsFullscreenOn(nint monitor, nint ownWindow)
    {
        if (Shell32.SHQueryUserNotificationState(out var state) == 0 &&
            state is Shell32.QUNS_RUNNING_D3D_FULL_SCREEN or Shell32.QUNS_PRESENTATION_MODE)
        {
            return true;
        }

        var fg = User32.GetForegroundWindow();
        if (fg == 0 || fg == ownWindow || fg == User32.GetShellWindow() || fg == User32.GetDesktopWindow()) return false;
        if (User32.MonitorFromWindow(fg, User32.MONITOR_DEFAULTTONEAREST) != monitor) return false;
        var cls = ClassName(fg);
        if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow") return false;
        const int GWL_STYLE = -16;
        const nint WS_CAPTION_OR_THICKFRAME = 0x00C00000 | 0x00040000;
        if ((User32.GetWindowLongPtr(fg, GWL_STYLE) & WS_CAPTION_OR_THICKFRAME) != 0) return false;
        if (!User32.GetWindowRect(fg, out var r)) return false;
        MONITORINFOEXW info = default;
        info.cbSize = (uint)sizeof(MONITORINFOEXW);
        if (!User32.GetMonitorInfo(monitor, &info)) return false;
        var m = info.rcMonitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    public static bool IsMaximizedOn(nint monitor)
    {
        var fg = User32.GetForegroundWindow();
        return fg != 0 && User32.IsZoomed(fg) && User32.MonitorFromWindow(fg, User32.MONITOR_DEFAULTTONEAREST) == monitor;
    }

    private static string ClassName(nint hwnd)
    {
        var buffer = stackalloc char[128];
        var len = User32.GetClassName(hwnd, buffer, 128);
        return new string(buffer, 0, len);
    }
}
