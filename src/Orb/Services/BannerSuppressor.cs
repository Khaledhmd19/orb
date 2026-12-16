using System.Text.Json;
using Microsoft.Win32;
using Orb.Core;

namespace Orb.Services;

internal static class BannerSuppressor
{
    private const string SettingsKey = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings";
    private const string ValueName = "ShowBanner";
    private static readonly string StatePath = Path.Combine(SettingsStore.Directory, "banners.json");
    private static Dictionary<string, int?>? s_state;

    public static void Apply(bool enabled)
    {
        try
        {
            if (enabled) SuppressAll();
            else Restore();
        }
        catch (Exception ex)
        {
            Log.Error("banners", ex);
        }
    }

    public static void Suppress(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return;
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(SettingsKey, writable: true);
            if (root is null) return;
            using var key = root.OpenSubKey(appId, writable: true);
            if (key is null) return;
            SuppressKey(appId, key);
            Save();
        }
        catch (Exception ex)
        {
            Log.Error("banners.suppress", ex);
        }
    }

    private static void SuppressAll()
    {
        Load();
        using var root = Registry.CurrentUser.OpenSubKey(SettingsKey, writable: true);
        if (root is null) return;
        foreach (var name in root.GetSubKeyNames())
        {
            using var key = root.OpenSubKey(name, writable: true);
            if (key is not null) SuppressKey(name, key);
        }
        Save();
    }

    private static void SuppressKey(string name, RegistryKey key)
    {
        Load();
        var current = key.GetValue(ValueName) as int?;
        if (current == 0) return;
        if (!s_state!.ContainsKey(name)) s_state[name] = current;
        key.SetValue(ValueName, 0, RegistryValueKind.DWord);
    }

    public static void Restore()
    {
        Load();
        if (s_state is null || s_state.Count == 0) return;
        using var root = Registry.CurrentUser.OpenSubKey(SettingsKey, writable: true);
        if (root is not null)
        {
            foreach (var (name, original) in s_state)
            {
                using var key = root.OpenSubKey(name, writable: true);
                if (key is null) continue;
                if (original is { } value) key.SetValue(ValueName, value, RegistryValueKind.DWord);
                else key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        s_state.Clear();
        try
        {
            if (File.Exists(StatePath)) File.Delete(StatePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void Load()
    {
        if (s_state is not null) return;
        s_state = [];
        try
        {
            if (File.Exists(StatePath))
            {
                s_state = JsonSerializer.Deserialize<Dictionary<string, int?>>(File.ReadAllText(StatePath)) ?? [];
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
        }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.Directory);
            File.WriteAllText(StatePath, JsonSerializer.Serialize(s_state));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("banners.save", ex);
        }
    }
}
