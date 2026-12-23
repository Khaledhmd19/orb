using System.Globalization;
using System.Text.Json;
using Orb.Core;

namespace Orb.Services;

internal sealed record WeatherNow(float Temperature, int Code, bool Day, string Place);

internal sealed class WeatherService : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Timer? _timer;
    private string _key = "";
    private string _city = "";
    private bool _fahrenheit;
    private (double Latitude, double Longitude, string Name)? _place;
    private DateTime _updated;

    public WeatherNow? Current { get; private set; }

    public event Action? Changed;

    public void Configure(WeatherSettings settings)
    {
        var city = settings.City.Trim();
        var key = settings.Enabled && city.Length > 1 ? $"{city}|{settings.Fahrenheit}" : "";
        if (key == _key) return;
        _key = key;
        if (city != _city) _place = null;
        _city = city;
        _fahrenheit = settings.Fahrenheit;
        _timer?.Dispose();
        _timer = null;
        Current = null;
        Changed?.Invoke();
        if (key.Length > 0) _timer = new Timer(_ => _ = RefreshAsync(key), null, 1500, 20 * 60 * 1000);
    }

    private async Task RefreshAsync(string key)
    {
        await _gate.WaitAsync();
        try
        {
            if (key != _key) return;
            var place = _place ?? await FindAsync(_city);
            if (place is not { } p || key != _key) return;
            _place = p;
            var unit = _fahrenheit ? "fahrenheit" : "celsius";
            var url = string.Create(CultureInfo.InvariantCulture, $"https://api.open-meteo.com/v1/forecast?latitude={p.Latitude:0.00}&longitude={p.Longitude:0.00}&current=temperature_2m,weather_code,is_day&temperature_unit={unit}");
            var (_, body) = await OnlineClient.GetAsync(url);
            using (body)
            {
                if (body is null || key != _key) return;
                var now = body.RootElement.GetProperty("current");
                Current = new WeatherNow(now.GetProperty("temperature_2m").GetSingle(), now.GetProperty("weather_code").GetInt32(), now.GetProperty("is_day").GetInt32() == 1, p.Name);
                _updated = DateTime.UtcNow;
            }
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Warn("weather", ex.GetType().Name);
            if (Current is not null && DateTime.UtcNow - _updated > TimeSpan.FromHours(2))
            {
                Current = null;
                Changed?.Invoke();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async Task<(double, double, string)?> FindAsync(string city)
    {
        var (_, body) = await OnlineClient.GetAsync($"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(city)}&count=1&language={(L.Rtl ? "ar" : "en")}&format=json");
        using (body)
        {
            if (body is null || !body.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
            {
                Log.Warn("weather", "city not found");
                return null;
            }
            var first = results[0];
            return (first.GetProperty("latitude").GetDouble(), first.GetProperty("longitude").GetDouble(), first.GetProperty("name").GetString() ?? city);
        }
    }

    public static string Describe(int code) => L.T(code switch
    {
        0 => "Clear sky",
        1 or 2 => "Partly cloudy",
        3 => "Cloudy",
        45 or 48 => "Fog",
        51 or 53 or 55 or 56 or 57 => "Drizzle",
        61 or 63 or 65 or 66 or 67 => "Rain",
        71 or 73 or 75 or 77 or 85 or 86 => "Snow",
        80 or 81 or 82 => "Showers",
        95 or 96 or 99 => "Storm",
        _ => "",
    });

    public void Dispose() => _timer?.Dispose();
}
