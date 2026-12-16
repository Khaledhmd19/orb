using Windows.Devices.Radios;

namespace Orb.Services;

internal static class RadioControl
{
    private static string Key(RadioKind kind) => kind switch
    {
        RadioKind.Bluetooth => "bluetooth",
        RadioKind.WiFi => "wifi",
        _ => "",
    };

    public static async Task<Dictionary<string, bool>> ReadAsync()
    {
        var result = new Dictionary<string, bool>();
        try
        {
            if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed) return result;
            foreach (var radio in await Radio.GetRadiosAsync())
            {
                var key = Key(radio.Kind);
                if (key.Length > 0) result[key] = radio.State == RadioState.On;
            }
        }
        catch (Exception ex)
        {
            Log.Error("radios", ex);
        }
        return result;
    }

    public static async Task<bool?> ToggleAsync(string key)
    {
        try
        {
            if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed) return null;
            var target = (await Radio.GetRadiosAsync()).FirstOrDefault(r => Key(r.Kind) == key);
            if (target is null) return null;
            var turnOn = target.State != RadioState.On;
            await target.SetStateAsync(turnOn ? RadioState.On : RadioState.Off);
            return turnOn;
        }
        catch (Exception ex)
        {
            Log.Error("radios.toggle", ex);
            return null;
        }
    }

    public static async Task DelayThen(int milliseconds, Action action)
    {
        await Task.Delay(milliseconds);
        action();
    }
}
