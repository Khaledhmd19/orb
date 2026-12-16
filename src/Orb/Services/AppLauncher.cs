using System.Diagnostics;
using Orb.Native;

namespace Orb.Services;

internal static unsafe class AppLauncher
{
    private static string s_needle = "";
    private static nint s_found;

    public static bool Activate(string appId, string displayName)
    {
        if (FocusExisting(displayName, appId)) return true;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{appId}") { UseShellExecute = false });
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("launcher", ex);
            return false;
        }
    }

    private static bool FocusExisting(string displayName, string appId)
    {
        var needle = !string.IsNullOrWhiteSpace(displayName) ? displayName : appId.Split('!', '.', '_')[^1];
        if (string.IsNullOrWhiteSpace(needle)) return false;
        s_needle = needle;
        s_found = 0;
        User32.EnumWindows(&Visit, 0);
        if (s_found == 0) return false;
        if (User32.IsIconic(s_found)) User32.ShowWindowAsync(s_found, 9);
        User32.SetForegroundWindow(s_found);
        return true;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static int Visit(nint hwnd, nint data)
    {
        if (!User32.IsWindowVisible(hwnd)) return 1;
        var title = stackalloc char[256];
        var length = User32.GetWindowText(hwnd, title, 256);
        if (length <= 0) return 1;
        var text = new string(title, 0, length);
        User32.GetWindowThreadProcessId(hwnd, out var pid);
        var process = Kernel32X.ProcessName(pid) ?? "";
        if (string.Equals(process, "Orb", StringComparison.OrdinalIgnoreCase)) return 1;
        if (process.Equals(s_needle, StringComparison.OrdinalIgnoreCase) || text.EndsWith(s_needle, StringComparison.OrdinalIgnoreCase))
        {
            s_found = hwnd;
            return 0;
        }
        return 1;
    }
}
