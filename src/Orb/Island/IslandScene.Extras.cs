using System.Drawing;
using System.Globalization;
using System.Numerics;
using Orb.Core;
using Orb.Media;
using Orb.Rendering;
using Orb.Services;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace Orb.Island;

internal sealed partial class IslandScene
{
    private const int NoticeRows = 4;
    private const float NoticeRowH = 46f;
    private const int MixerRows = 5;
    private const float MixerRowH = 40f;
    private const float GlanceRowH = 24f;
    private const float LyricH = 26f;

    private static readonly Color4 MicOrange = new(1f, 0.62f, 0.04f, 1f);
    private static readonly Color4 CameraGreen = new(0.2f, 0.84f, 0.35f, 1f);

    private readonly record struct NoticeRow(NoticeEntry Entry, int Count, bool Group, bool Child);

    private readonly Dictionary<string, ID2D1Bitmap1?> _noticeIcons = [];
    private string? _openGroup;
    private int _noticeScroll;
    private int _mixerScroll;
    private DateTime _nextMixer;
    private int _focusMissed;
    private bool _timerExtended;
    private string _lastLyric = "";

    public NoticeHistory History { get; } = new();
    public WeatherService? Weather { get; set; }
    public LyricsService? Lyrics { get; set; }
    public PrivacyUse Privacy { get; set; } = PrivacyUse.None;
    public Action<string>? MuteApp { get; set; }
    public Action<string>? OpenLink { get; set; }

    public bool FocusQuiet => _settings.Timers.QuietDuringFocus && _timer is { Active: true, Kind: TimerKind.Focus };

    public bool SystemShown => _settings.Behavior.IdleContent == IdleContent.System || _settings.Behavior.IdleContentExtra == IdleContent.System;

    public bool WantsGpu => SystemShown || _view is ViewKind.Stats or ViewKind.Quick;

    private bool DotsVisible => _settings.Behavior.ShowPrivacyDots && Privacy.Any;

    public void CountFocusMiss() => _focusMissed++;

    private void DrawPrivacyDots(RectangleF shape)
    {
        var both = Privacy is { Microphone.Count: > 0, Camera.Count: > 0 };
        var center = Side ? new Vector2(shape.X + shape.Width / 2f, shape.Bottom - U(13f)) : new Vector2(shape.Right - U(13f), shape.Y + shape.Height / 2f);
        var step = both ? U(4.5f) : 0f;
        var offset = Side ? new Vector2(step, 0f) : new Vector2(0f, step);
        if (Privacy.Camera.Count > 0) _kit.Circle(center - offset, U(3f), CameraGreen);
        if (Privacy.Microphone.Count > 0) _kit.Circle(center + offset, U(3f), MicOrange);
    }

    private string PrivacyText()
    {
        var parts = new List<string>();
        if (Privacy.Camera.Count > 0) parts.Add($"{L.T("Camera")}: {string.Join(", ", Privacy.Camera)}");
        if (Privacy.Microphone.Count > 0) parts.Add($"{L.T("Microphone")}: {string.Join(", ", Privacy.Microphone)}");
        return string.Join("  ·  ", parts);
    }

    private readonly record struct GlanceRow(string Glyph, string Text, Color4 Color, Panel Opens, string? Join = null);

    private List<GlanceRow> GlanceRows()
    {
        var rows = new List<GlanceRow>();
        if (DotsVisible) rows.Add(new GlanceRow(Privacy.Camera.Count > 0 ? "\uE722" : "\uE720", PrivacyText(), Privacy.Camera.Count > 0 ? CameraGreen : MicOrange, Panel.None));
        if (NextEventText() is { Length: > 0 } next)
        {
            var e = Calendar?.Next();
            var soon = e is not null && e.Start - DateTime.Now < TimeSpan.FromMinutes(10);
            rows.Add(new GlanceRow("\uE787", next, Accent, Panel.Calendar, soon ? e?.JoinUrl : null));
        }
        if (History.Unseen is > 0 and var unseen) rows.Add(new GlanceRow("\uEA8F", L.N(unseen, "{0} new notification", "{0} new notifications"), Accent, Panel.Notices));
        return rows;
    }

    private void DrawGlanceRows(RectangleF r, float pad)
    {
        var y = r.Y + U(84f);
        foreach (var row in GlanceRows())
        {
            var box = new RectangleF(r.X + pad, y, r.Width - pad * 2f, U(22f));
            var hover = row.Opens != Panel.None && IsHover(box);
            _kit.Glyph(row.Glyph, new Vector2(box.X + U(8f), box.Y + box.Height / 2f), U(12f), row.Color);
            var right = box.Right - (row.Join is null ? 0f : U(64f));
            _kit.TextClipped(row.Text, new RectangleF(box.X + U(22f), box.Y, right - box.X - U(22f), box.Height), U(12f), FontWeight.Medium, hover ? Fg : Fg2, 0, U(8));
            if (row.Opens != Panel.None) AddHit(box, () => OpenPanel(row.Opens, DateTime.UtcNow));
            if (row.Join is { } link) Chip(new RectangleF(box.Right - U(58f), box.Y, U(58f), U(22f)), L.T("Join"), () => OpenLink?.Invoke(link), accent: true);
            y += U(GlanceRowH);
        }
    }

    private string WeatherText() => Weather?.Current is { } w
        ? string.Join(" ", new[] { $"{(int)MathF.Round(w.Temperature)}°", WeatherService.Describe(w.Code) }.Where(t => t.Length > 0))
        : "";

    private int LyricIndex(IReadOnlyList<LyricLine> lines, MediaInfo media)
    {
        var at = media.LivePosition + TimeSpan.FromMilliseconds(120);
        var index = -1;
        for (var i = 0; i < lines.Count && lines[i].At <= at; i++) index = i;
        return index;
    }

    private bool HasLyrics(MediaInfo media) => Lyrics?.For(media).Count > 0;

    private string LyricText(MediaInfo media)
    {
        var lines = Lyrics?.For(media) ?? [];
        if (lines.Count == 0) return "";
        var index = LyricIndex(lines, media);
        return index < 0 || lines[index].Text.Length == 0 ? "♪" : lines[index].Text;
    }

    private bool LyricInPill(MediaInfo media) => _settings.Media.LyricsInCompact && media.IsPlaying && HasLyrics(media);

    private DateTime? NextLyric(DateTime now)
    {
        var media = CurrentMedia;
        if (!media.IsPlaying || _view is not (ViewKind.MediaCompact or ViewKind.MediaExpanded)) return null;
        var lines = Lyrics?.For(media) ?? [];
        var index = LyricIndex(lines, media) + 1;
        return index < lines.Count ? now + (lines[index].At - media.LivePosition - TimeSpan.FromMilliseconds(110)) : null;
    }

    private void TickExtras(DateTime now)
    {
        if (_view is ViewKind.MediaCompact or ViewKind.MediaExpanded && LyricText(CurrentMedia) is var lyric && lyric != _lastLyric)
        {
            _lastLyric = lyric;
            _pendingFrame = true;
        }
        if (_view == ViewKind.Mixer && now >= _nextMixer && _dragRegion is null)
        {
            _nextMixer = now.AddSeconds(1.5);
            _audio.RefreshApps();
            _pendingFrame = true;
        }
        if (_view == ViewKind.Notices && History.Unseen > 0)
        {
            History.MarkSeen();
            _pendingFrame = true;
        }
        if (_hovered && _view == ViewKind.Notification && _notice?.Entry is { Seen: false } shown) shown.Seen = true;
    }

    private void OpenHistory() => OpenPanel(Panel.Notices, DateTime.UtcNow);

    private List<NoticeRow> NoticeList()
    {
        var rows = new List<NoticeRow>();
        foreach (var (app, entries) in History.Groups())
        {
            rows.Add(new NoticeRow(entries[0], entries.Count, entries.Count > 1, false));
            if (entries.Count > 1 && _openGroup == app) rows.AddRange(entries.Select(e => new NoticeRow(e, 1, false, true)));
        }
        return rows;
    }

    private ID2D1Bitmap1? NoticeIcon(NoticeEntry entry)
    {
        if (entry.Icon is null) return null;
        var key = entry.AppId.Length > 0 ? entry.AppId : entry.App;
        if (_noticeIcons.TryGetValue(key, out var bitmap)) return bitmap;
        if (_noticeIcons.Count > 40) ClearNoticeIcons();
        (bitmap, _) = ImageLoader.Load(_kit.Gpu, entry.Icon, 96);
        _noticeIcons[key] = bitmap;
        return bitmap;
    }

    private void ClearNoticeIcons()
    {
        foreach (var bitmap in _noticeIcons.Values) bitmap?.Dispose();
        _noticeIcons.Clear();
    }

    private static string AgoText(DateTime at)
    {
        var age = DateTime.Now - at;
        if (age.TotalMinutes < 1) return L.T("now");
        if (age.TotalMinutes < 60) return L.F("{0} min", (int)age.TotalMinutes);
        return at.Date == DateTime.Today ? at.ToString("t", L.Culture) : at.ToString("ddd", L.Culture);
    }

    private void OpenEntry(NoticeEntry entry)
    {
        ActivateNotice?.Invoke(new Notice { App = entry.App, AppId = entry.AppId, Url = entry.Url });
        History.Remove(entry);
        OpenPanel(Panel.None, DateTime.UtcNow);
    }

    private void DrawNotices(RectangleF r)
    {
        var pad = U(14f);
        var rows = NoticeList();
        var quiet = _settings.Notifications.DoNotDisturb || FocusQuiet;
        PanelHeader(r, L.T("Notifications"), quiet ? L.T("Quiet") : History.Items.Count > 0 ? $"{History.Items.Count}" : null);
        if (rows.Count == 0)
        {
            _kit.Glyph("\uEA8F", new Vector2(r.X + r.Width / 2f, r.Y + U(62f)), U(20f), Fg2);
            _kit.Text(L.T(_settings.Notifications.Enabled ? "Nothing here yet" : "Island notifications are off"), r.X + r.Width / 2f, r.Y + U(80f), U(13f), FontWeight.Medium, Fg2, TextAlign.Center);
            return;
        }
        Chip(new RectangleF(r.Right - pad - U(76f), r.Y + U(11f), U(76f), U(24f)), L.T("Clear all"), () =>
        {
            History.Clear();
            _openGroup = null;
        });
        _noticeScroll = Math.Clamp(_noticeScroll, 0, Math.Max(0, rows.Count - NoticeRows));
        var y = r.Y + U(46f);
        foreach (var row in rows.Skip(_noticeScroll).Take(NoticeRows))
        {
            DrawNoticeRow(new RectangleF(r.X + pad, y, r.Width - pad * 2f, U(NoticeRowH - 4f)), row);
            y += U(NoticeRowH);
        }
        ScrollBar(r, r.Y + U(48f), NoticeRows * U(NoticeRowH) - U(8f), NoticeRows, rows.Count, _noticeScroll);
    }

    private void DrawNoticeRow(RectangleF box, NoticeRow row)
    {
        var entry = row.Entry;
        var hover = _hoverRegion is not null && box.Contains(_cursor.X, _cursor.Y);
        if (hover) _kit.Fill(box, U(12f), Ctl);
        var x = box.X + U(row.Child ? 30f : 8f);
        if (!row.Child)
        {
            var icon = new RectangleF(x, box.Y + (box.Height - U(28f)) / 2f, U(28f), U(28f));
            if (NoticeIcon(entry) is { } bitmap) _kit.Image(bitmap, icon, U(7f));
            else
            {
                _kit.Fill(icon, U(8f), Accent);
                Icons.Bell(_kit, new Vector2(icon.X + icon.Width / 2f, icon.Y + icon.Height / 2f), U(15f), new Color4(1, 1, 1, 1));
            }
            x = icon.Right + U(10f);
        }
        var right = box.Right - U(hover ? row.Child ? 34f : 60f : 62f);
        var body = _settings.Notifications.ShowBody && entry.Body.Length > 0 ? $"{entry.Title}: {entry.Body}" : entry.Title;
        var top = row.Child ? entry.Title : row.Group ? $"{entry.App}  ·  {row.Count}" : entry.App;
        var under = row.Child ? _settings.Notifications.ShowBody ? entry.Body : "" : body;
        var single = under.Length == 0;
        _kit.TextClipped(top, new RectangleF(x, box.Y + (single ? 0f : U(4f)), right - x, single ? box.Height : U(17f)), U(12.5f), FontWeight.SemiBold, Fg, 0, U(10));
        if (!single) _kit.TextClipped(under, new RectangleF(x, box.Y + U(21f), right - x, U(17f)), U(11.5f), FontWeight.Regular, Fg2, 0, U(12));
        AddHit(box, () =>
        {
            if (row.Group) _openGroup = _openGroup == entry.App ? null : entry.App;
            else OpenEntry(entry);
        });
        var cy = box.Y + box.Height / 2f;
        if (!hover)
        {
            _kit.Text(AgoText(entry.At), box.Right - U(10f), cy - U(8f), U(11f), FontWeight.Medium, Tertiary, TextAlign.Right);
            return;
        }
        GlyphButton(new Vector2(box.Right - U(18f), cy), U(10f), "\uE711", () =>
        {
            if (row.Group) History.RemoveApp(entry.App);
            else History.Remove(entry);
        });
        if (!row.Child)
        {
            GlyphButton(new Vector2(box.Right - U(44f), cy), U(12f), "\uE7ED", () =>
            {
                MuteApp?.Invoke(entry.App);
                History.RemoveApp(entry.App);
            });
        }
    }

    private void ScrollBar(RectangleF r, float top, float height, int visible, int total, int offset)
    {
        if (total <= visible) return;
        var h = height * visible / total;
        _kit.Fill(new RectangleF(r.Right - U(8f), top + (height - h) * offset / Math.Max(1, total - visible), U(3f), h), U(1.5f), Fg.WithA(0.3f));
    }

    private void DrawMixer(RectangleF r)
    {
        var pad = U(16f);
        var apps = _audio.Apps;
        PanelHeader(r, L.T("App volume"));
        Chip(new RectangleF(r.Right - pad - U(104f), r.Y + U(11f), U(104f), U(24f)), L.T("Sound output"), () =>
        {
            _panel = Panel.None;
            _devicesOpen = true;
        });
        if (apps.Count == 0)
        {
            _kit.Text(L.T("No apps are playing sound"), r.X + r.Width / 2f, r.Y + U(56f), U(13f), FontWeight.Medium, Fg2, TextAlign.Center);
            return;
        }
        _mixerScroll = Math.Clamp(_mixerScroll, 0, Math.Max(0, apps.Count - MixerRows));
        var y = r.Y + U(46f);
        foreach (var app in apps.Skip(_mixerScroll).Take(MixerRows))
        {
            var row = new RectangleF(r.X + pad, y, r.Width - pad * 2f, U(MixerRowH));
            var cy = row.Y + row.Height / 2f;
            var icon = new RectangleF(row.X, cy - U(13f), U(26f), U(26f));
            if (app.Path is { } path && ThumbBitmap(path) is { } bitmap) _kit.Image(bitmap, icon, U(6f), app.Muted ? 0.45f : 1f);
            else Icons.Speaker(_kit, new Vector2(icon.X + icon.Width / 2f, cy), U(16f), Fg2, 0.66f, false);
            _kit.TextClipped(app.Name, new RectangleF(icon.Right + U(10f), row.Y, U(118f), row.Height), U(12.5f), FontWeight.Medium, app.Muted ? Fg2 : Fg, 0, U(10));
            var x0 = icon.Right + U(138f);
            var x1 = row.Right - U(68f);
            var hit = new RectangleF(x0, cy - U(12f), x1 - x0, U(24f));
            var height = U(hit == _dragRegion?.Bounds || IsHover(hit) ? 7f : 5f);
            var track = new RectangleF(x0, cy - height / 2f, x1 - x0, height);
            _kit.Fill(track, height / 2f, Ctl);
            var level = app.Muted ? 0f : app.Volume;
            if (level > 0f) _kit.Fill(new RectangleF(track.X, track.Y, MathF.Max(height, track.Width * level), height), height / 2f, Fg.WithA(0.9f));
            _kit.Text($"{(int)MathF.Round(level * 100f)}%", row.Right - U(28f), cy - U(8f), U(11.5f), FontWeight.SemiBold, Fg2, TextAlign.Right);
            var key = app.Key;
            AddHit(hit, drag: v => _audio.SetAppVolume(key, v), tag: key);
            var mute = new RectangleF(row.Right - U(24f), cy - U(12f), U(24f), U(24f));
            if (IsHover(mute)) _kit.Circle(new Vector2(mute.X + mute.Width / 2f, cy), U(12f), Ctl);
            Icons.Speaker(_kit, new Vector2(mute.X + mute.Width / 2f, cy), U(13f), app.Muted ? AlertRed : Fg2, app.Volume, app.Muted);
            AddHit(mute, () => _audio.ToggleAppMute(key));
            y += U(MixerRowH);
        }
        ScrollBar(r, r.Y + U(50f), MixerRows * U(MixerRowH) - U(8f), MixerRows, apps.Count, _mixerScroll);
    }

    private void DrawNoticeActions(RectangleF r, Notice notice)
    {
        if (notice.Actions.Count == 0) return;
        var pad = U(16f);
        var gap = U(8f);
        var width = (r.Width - pad * 2f - gap * (notice.Actions.Count - 1)) / notice.Actions.Count;
        for (var i = 0; i < notice.Actions.Count; i++)
        {
            var action = notice.Actions[i];
            Chip(new RectangleF(r.X + pad + i * (width + gap), r.Bottom - U(NoticeActionH), width, U(28f)), action.Label, () =>
            {
                DismissNotice();
                action.Run();
            }, accent: i == 0);
        }
    }

    private const float NoticeActionH = 40f;
}
