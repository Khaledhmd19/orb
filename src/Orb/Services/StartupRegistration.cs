using Microsoft.Win32;

namespace Orb.Services;

internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Orb";

    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key is null) return;
            var exe = Environment.ProcessPath;
            if (enabled && exe is not null)
            {
                var value = $"\"{exe}\" --startup";
                if (!string.Equals(key.GetValue(ValueName) as string, value, StringComparison.OrdinalIgnoreCase))
                {
                    key.SetValue(ValueName, value);
                }
            }
            else if (key.GetValue(ValueName) is not null)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            Log.Error("startup", ex);
        }
    }
}
