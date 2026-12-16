using System.Net.Http;
using System.Text;
using System.Text.Json;
using Orb.Core;

namespace Orb.Settings.Services;

internal sealed class OrbClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMilliseconds(1500) };
    private readonly Func<int> _port;

    public OrbClient(Func<int> port)
    {
        _port = port;
    }

    public Task<bool> PreviewAsync(string kind) =>
        PostAsync(OrbApi.PreviewRoute, JsonSerializer.Serialize(new { kind }));

    public Task<bool> QuitAsync() => PostAsync(OrbApi.QuitRoute, "{}");

    public async Task<string[]?> FailedHotkeysAsync()
    {
        try
        {
            var json = await Http.GetStringAsync(OrbApi.BaseUrl(_port()) + OrbApi.StatusRoute);
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("hotkeysFailed", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Select(e => e.GetString() ?? "").Where(s => s.Length > 0).ToArray()
                : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    private async Task<bool> PostAsync(string route, string json)
    {
        try
        {
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await Http.PostAsync(OrbApi.BaseUrl(_port()) + route, content);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (TaskCanceledException)
        {
            return false;
        }
    }
}
