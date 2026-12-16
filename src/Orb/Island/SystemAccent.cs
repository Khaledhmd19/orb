using Microsoft.Win32;
using Orb.Core;

namespace Orb.Island;

internal static class SystemAccent
{
    public static OrbColor Get()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            if (key?.GetValue("AccentColor") is int abgr)
            {
                var v = unchecked((uint)abgr);
                return OrbColor.FromBytes(0xFF, (byte)v, (byte)(v >> 8), (byte)(v >> 16));
            }
        }
        catch (Exception)
        {
        }
        return new OrbColor(0.04f, 0.52f, 1f);
    }
}
