using System.Text.Json;

namespace Orb.Services;

internal static class OnlineClient
{
    private const int MaxBytes = 512 * 1024;
    private static readonly HttpClient Http = Create();

    private static HttpClient Create()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = MaxBytes };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Orb/{typeof(OnlineClient).Assembly.GetName().Version?.ToString(3)}");
        return http;
    }

    public static async Task<(int Status, JsonDocument? Body)> GetAsync(string url)
    {
        using var response = await Http.GetAsync(url);
        if (!response.IsSuccessStatusCode) return ((int)response.StatusCode, null);
        return (200, JsonDocument.Parse(await response.Content.ReadAsStringAsync()));
    }
}
