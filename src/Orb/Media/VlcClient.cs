using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Orb.Media;

internal sealed class VlcClient : IDisposable
{
    public const string AppId = "vlc";

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(2) };
    private readonly Timer _timer;
    private int _busy;
    private bool _enabled;
    private int _port;
    private string _password = "";
    private bool _running;
    private string _trackKey = "";
    private byte[]? _art;
    private bool _authWarned;

    public VlcClient()
    {
        _timer = new Timer(_ => _ = TickAsync(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public MediaInfo? Current { get; private set; }

    public event Action? Changed;

    public void Configure(bool enabled, int port, string password)
    {
        if (enabled == _enabled && port == _port && password == _password) return;
        _enabled = enabled;
        _port = port;
        _password = password ?? "";
        _authWarned = false;
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(":" + _password)));
        if (_enabled)
        {
            _timer.Change(0, Timeout.Infinite);
        }
        else
        {
            _timer.Change(Timeout.Infinite, Timeout.Infinite);
            SetCurrent(null);
        }
    }

    private async Task TickAsync()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        var next = 3000;
        try
        {
            if (!_enabled) return;
            var info = await FetchAsync();
            _running = true;
            SetCurrent(info);
            next = info is { IsPlaying: true } ? 1000 : 2000;
        }
        catch (HttpRequestException)
        {
            _running = false;
            SetCurrent(null);
        }
        catch (TaskCanceledException)
        {
            _running = false;
            SetCurrent(null);
        }
        catch (Exception ex)
        {
            Log.Error("vlc.poll", ex);
            SetCurrent(null);
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
            if (_enabled) _timer.Change(next, Timeout.Infinite);
        }
    }

    private string Url(string query = "") => $"http://127.0.0.1:{_port}/requests/status.json{query}";

    private async Task<MediaInfo?> FetchAsync()
    {
        using var response = await _http.GetAsync(Url());
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            if (!_authWarned) Log.Warn("vlc", "web interface rejected the password");
            _authWarned = true;
            return null;
        }
        if (!response.IsSuccessStatusCode) return null;
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var doc = await JsonDocument.ParseAsync(stream);
        var root = doc.RootElement;

        var state = Str(root, "state");
        if (state is null or "stopped") return null;

        var meta = root.TryGetProperty("information", out var information) &&
                   information.TryGetProperty("category", out var category) &&
                   category.TryGetProperty("meta", out var m) ? m : default;
        var title = Str(meta, "title") ?? Path.GetFileNameWithoutExtension(Str(meta, "filename") ?? "");
        if (string.IsNullOrWhiteSpace(title)) return null;
        var artist = Str(meta, "artist") ?? "";
        var album = Str(meta, "album") ?? "";

        var length = Num(root, "length");
        var position = Num(root, "position");
        var seconds = length > 0 && position > 0 ? position * length : Num(root, "time");

        var key = $"{title}|{artist}|{album}";
        if (key != _trackKey)
        {
            _trackKey = key;
            _art = Str(meta, "artwork_url") is not null ? await FetchArtAsync() : null;
        }

        return new MediaInfo
        {
            SessionId = AppId,
            AppId = AppId,
            AppName = "VLC",
            Title = title,
            Artist = artist,
            Album = album,
            IsPlaying = state == "playing",
            Duration = TimeSpan.FromSeconds(Math.Max(0, length)),
            Position = TimeSpan.FromSeconds(Math.Max(0, seconds)),
            PositionSampledUtc = DateTime.UtcNow,
            CanPrevious = true,
            CanNext = true,
            CanSeek = length > 0,
            CanShuffle = true,
            CanRepeat = true,
            Shuffle = Bool(root, "random"),
            Repeat = Bool(root, "repeat") ? 2 : Bool(root, "loop") ? 1 : 0,
            Art = _art,
        };
    }

    private async Task<byte[]?> FetchArtAsync()
    {
        try
        {
            using var response = await _http.GetAsync($"http://127.0.0.1:{_port}/art");
            if (!response.IsSuccessStatusCode) return null;
            var bytes = await response.Content.ReadAsByteArrayAsync();
            return bytes.Length > 0 ? bytes : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void SetCurrent(MediaInfo? info)
    {
        var previous = Current;
        Current = info;
        if (info is null) _trackKey = "";
        if (Significant(previous, info)) Changed?.Invoke();
    }

    private static bool Significant(MediaInfo? a, MediaInfo? b)
    {
        if (a is null || b is null) return a is not null || b is not null;
        if (a.TrackKey != b.TrackKey || a.IsPlaying != b.IsPlaying || a.Duration != b.Duration) return true;
        if (a.Shuffle != b.Shuffle || a.Repeat != b.Repeat || !ReferenceEquals(a.Art, b.Art)) return true;
        return Math.Abs((a.LivePosition - b.Position).TotalSeconds) > 1.5;
    }

    public void PlayPause() => Command("pl_pause");

    public void Next() => Command("pl_next");

    public void Previous() => Command("pl_previous");

    public void Seek(TimeSpan position) => Command("seek", ((int)position.TotalSeconds).ToString(CultureInfo.InvariantCulture));

    public void ToggleShuffle() => Command("pl_random");

    public void CycleRepeat()
    {
        switch (Current?.Repeat ?? 0)
        {
            case 0:
                Command("pl_loop");
                break;
            case 1:
                Command("pl_loop", then: "pl_repeat");
                break;
            default:
                Command("pl_repeat");
                break;
        }
    }

    private void Command(string command, string? value = null, string? then = null)
    {
        if (!_enabled || !_running) return;
        _ = Task.Run(async () =>
        {
            try
            {
                var query = $"?command={command}" + (value is null ? "" : $"&val={Uri.EscapeDataString(value)}");
                using (await _http.GetAsync(Url(query)))
                {
                }
                if (then is not null)
                {
                    using (await _http.GetAsync(Url($"?command={then}")))
                    {
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("vlc.command", ex);
            }
            _timer.Change(120, Timeout.Infinite);
        });
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString() : null;

    private static double Num(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    private static bool Bool(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    public void Dispose()
    {
        _enabled = false;
        _timer.Dispose();
        _http.Dispose();
    }
}
