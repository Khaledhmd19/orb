using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Orb.Media;

namespace Orb.Services;

internal sealed record LyricLine(TimeSpan At, string Text);

internal sealed partial class LyricsService
{
    private static readonly TimeSpan Retry = TimeSpan.FromMinutes(2);
    private readonly Dictionary<string, IReadOnlyList<LyricLine>> _cache = [];
    private readonly Dictionary<string, DateTime> _failed = [];
    private readonly HashSet<string> _pending = [];
    private readonly UiDispatcher _ui;

    public LyricsService(UiDispatcher ui) => _ui = ui;

    public bool Enabled { get; set; }

    public event Action? Changed;

    public IReadOnlyList<LyricLine> For(MediaInfo media) => Enabled && _cache.TryGetValue(media.TrackKey, out var lines) ? lines : [];

    public void Store(string trackKey, IReadOnlyList<LyricLine> lines)
    {
        if (_cache.Count > 40) _cache.Clear();
        _cache[trackKey] = lines;
    }

    public void Request(MediaInfo media)
    {
        if (!Enabled || !media.HasContent || string.IsNullOrWhiteSpace(media.Artist) || media.Duration.TotalSeconds is < 30 or > 3600) return;
        var key = media.TrackKey;
        if (_cache.ContainsKey(key) || _failed.TryGetValue(key, out var at) && DateTime.UtcNow - at < Retry || !_pending.Add(key)) return;
        _ = FetchAsync(key, media.Artist, media.Title, media.Duration);
    }

    private async Task FetchAsync(string key, string artist, string title, TimeSpan duration)
    {
        IReadOnlyList<LyricLine>? lines = null;
        try
        {
            var seconds = ((int)Math.Round(duration.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
            var (status, body) = await OnlineClient.GetAsync($"https://lrclib.net/api/get?artist_name={Uri.EscapeDataString(artist)}&track_name={Uri.EscapeDataString(title)}&duration={seconds}");
            using (body)
            {
                if (body is not null) lines = Parse(body.RootElement.TryGetProperty("syncedLyrics", out var synced) ? synced.GetString() : null);
                else if (status == 404) lines = [];
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            Log.Warn("lyrics", ex.GetType().Name);
        }
        _ui.Post(() =>
        {
            _pending.Remove(key);
            if (lines is null) _failed[key] = DateTime.UtcNow;
            else Store(key, lines);
            Changed?.Invoke();
        });
    }

    public static IReadOnlyList<LyricLine> Parse(string? text)
    {
        var lines = new List<LyricLine>();
        foreach (var raw in (text ?? "").Split('\n'))
        {
            var stamps = Stamp().Matches(raw);
            if (stamps.Count == 0) continue;
            var words = raw[(stamps[^1].Index + stamps[^1].Length)..].Trim();
            foreach (Match stamp in stamps)
            {
                var minutes = int.Parse(stamp.Groups[1].Value, CultureInfo.InvariantCulture);
                var seconds = double.Parse(stamp.Groups[2].Value, CultureInfo.InvariantCulture);
                lines.Add(new LyricLine(TimeSpan.FromSeconds(minutes * 60 + seconds), words));
            }
        }
        return lines.OrderBy(l => l.At).ToList();
    }

    [GeneratedRegex(@"\[(\d{1,3}):(\d{1,2}(?:\.\d{1,3})?)\]")]
    private static partial Regex Stamp();
}
