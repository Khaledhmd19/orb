using System.Drawing;
using System.Globalization;
using System.Numerics;
using Orb.Core;
using Orb.Media;
using Orb.Rendering;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace Orb.Island;

internal sealed partial class IslandScene
{
    private Color4 Fg => DrawKit.C(OrbColor.Parse(_theme.Foreground, OrbColor.White));
    private Color4 Fg2 => DrawKit.C(OrbColor.Parse(_theme.SecondaryForeground, OrbColor.White.WithAlpha(0.6f)));
    private Color4 Ctl => DrawKit.C(OrbColor.Parse(_theme.ControlFill, OrbColor.White.WithAlpha(0.15f)));
    private Color4 Accent => DrawKit.C(_accent);
    private Color4 Tertiary => Fg2.WithA(Fg2.A * 0.75f);

    private void DrawView(ViewKind kind, RectangleF r, float dt)
    {
        switch (kind)
        {
            case ViewKind.Idle:
                DrawIdle(r);
                break;
            case ViewKind.Shelf:
                DrawShelf(r);
                break;
            case ViewKind.Quick:
                DrawQuick(r);
                break;
            case ViewKind.Timer:
                DrawTimer(r);
                break;
            case ViewKind.Stats:
                DrawStats(r);
                break;
            case ViewKind.Clipboard:
                DrawClipboard(r);
                break;
            case ViewKind.Calendar:
                DrawCalendar(r);
                break;
            case ViewKind.Glance:
                DrawGlance(r);
                break;
            case ViewKind.Notices:
                DrawNotices(r);
                break;
            case ViewKind.Mixer:
                DrawMixer(r);
                break;
            case ViewKind.MediaCompact:
                DrawMediaCompact(r, dt);
                break;
            case ViewKind.MediaPeek:
                DrawMediaPeek(r, dt);
                break;
            case ViewKind.MediaExpanded:
                DrawMediaExpanded(r, dt);
                break;
            case ViewKind.MediaDevices:
                DrawDevices(r);
                break;
            case ViewKind.Osd:
                DrawOsd(r);
                break;
            case ViewKind.ActivityCompact:
                DrawActivityCompact(r);
                break;
            case ViewKind.ActivityExpanded:
                DrawActivityExpanded(r);
                break;
            case ViewKind.Notification:
                DrawNotification(r);
                break;
        }
    }

    private float U(float dip) => dip * S;

    private void Marquee(string text, RectangleF box, float size, FontWeight weight, Color4 color)
    {
        var width = _kit.TextWidth(text, size, weight);
        if (width <= box.Width + 0.5f)
        {
            _kit.TextClipped(text, box, size, weight, color);
            return;
        }
        _marqueeActive = true;
        if (!_marquee.TryGetValue(text, out var start))
        {
            if (_marquee.Count > 40) _marquee.Clear();
            start = DateTime.UtcNow;
            _marquee[text] = start;
        }
        var gap = size * 3f;
        var cycle = width + gap;
        var speed = U(28f);
        var pause = 2.2f;
        var elapsed = (float)(DateTime.UtcNow - start).TotalSeconds;
        var period = pause + cycle / speed;
        var tIn = elapsed % period;
        var scroll = tIn < pause ? 0f : (tIn - pause) * speed;
        _kit.TextClipped(text, box, size, weight, color, scroll, U(14f));
    }

    private void DrawArt(RectangleF r, float radius)
    {
        if (_art is not null)
        {
            _kit.Image(_art, r, radius);
            _kit.Stroke(r, radius, new Color4(1, 1, 1, 0.08f), MathF.Max(1f, U(0.6f)));
        }
        else
        {
            var a = _accent;
            _kit.Fill(r, radius, new Color4(a.R * 0.55f, a.G * 0.55f, a.B * 0.55f, 1f));
            Icons.Note(_kit, new Vector2(r.X + r.Width / 2f, r.Y + r.Height / 2f), r.Width * 0.62f, new Color4(1, 1, 1, 0.92f));
        }
    }

    private void DrawBars(RectangleF r, float dt, float maxHeightFrac = 1f)
    {
        var style = _settings.Media.Visualizer;
        if (style == VisualizerStyle.Off) return;
        var media = CurrentMedia;
        var bands = _visualizer.Sample(dt, media.IsPlaying);
        var n = bands.Length;
        if (n == 0) return;
        var gap = U(2.2f);
        var bw = MathF.Max(U(2.4f), (r.Width - gap * (n - 1)) / n);
        var totalW = bw * n + gap * (n - 1);
        var x0 = r.Right - totalW;
        var cy = r.Y + r.Height / 2f;
        var idle = !media.IsPlaying || !_visualizer.HasSignal;
        for (var i = 0; i < n; i++)
        {
            var v = bands[i];
            if (idle)
            {
                v = media.IsPlaying ? 0.18f + 0.12f * MathF.Sin(_time * 5.5f + i * 1.3f) : 0.08f;
                _marqueeActive |= media.IsPlaying;
            }
            var color = BarColor(i, n);
            var x = x0 + i * (bw + gap);
            switch (style)
            {
                case VisualizerStyle.Bars:
                {
                    var h = MathF.Max(bw, r.Height * maxHeightFrac * Math.Clamp(v, 0.06f, 1f));
                    _kit.Fill(new RectangleF(x, cy - h / 2f, bw, h), bw / 2f, color);
                    break;
                }
                case VisualizerStyle.Dots:
                {
                    var rad = bw * 0.5f + bw * 0.45f * v;
                    _kit.Circle(new Vector2(x + bw / 2f, cy), rad, color.WithA(color.A * (0.45f + 0.55f * v)));
                    break;
                }
                case VisualizerStyle.Wave:
                {
                    var h = MathF.Max(U(2f), r.Height * maxHeightFrac * Math.Clamp(v, 0.05f, 1f) * 0.5f);
                    var yOff = MathF.Sin(_time * 3f + i * 0.9f) * h * 0.35f;
                    _kit.Fill(new RectangleF(x, cy - h / 2f + yOff, bw, h), bw / 2f, color);
                    break;
                }
            }
        }
    }

    private Color4 BarColor(int i, int n) => _settings.Media.VisualizerColor switch
    {
        VisualizerColor.Rainbow => DrawKit.C(OrbColor.FromHsv(i / (float)Math.Max(1, n) * 0.85f + _time * 0.03f, 0.65f, 1f)),
        VisualizerColor.Foreground => Fg,
        _ => Accent,
    };

    private void DrawMediaCompact(RectangleF r, float dt)
    {
        var m = CurrentMedia;
        var pad = U(5.5f);
        if (Side)
        {
            var side = r.Width - pad * 2f;
            DrawArt(new RectangleF(r.X + pad, r.Y + pad, side, side), side * 0.3f);
            var span = U(3f) * _settings.Media.VisualizerBars + U(2.2f) * (_settings.Media.VisualizerBars - 1);
            span = MathF.Min(span, side);
            DrawBars(new RectangleF(r.X + (r.Width - span) / 2f, r.Y + side + pad * 2f, span, U(16f)), dt);
            return;
        }
        var art = r.Height - pad * 2f;
        var artRect = new RectangleF(r.X + pad + U(2), r.Y + pad, art, art);
        DrawArt(artRect, art * 0.3f);
        var barsW = U(4.5f) * _settings.Media.VisualizerBars + U(2.2f) * (_settings.Media.VisualizerBars - 1);
        var barsRect = new RectangleF(r.Right - pad - U(8) - barsW, r.Y + r.Height * 0.25f, barsW, r.Height * 0.5f);
        DrawBars(barsRect, dt);
        if (_settings.Media.ShowTitleInCompact)
        {
            var x = artRect.Right + U(10);
            var box = new RectangleF(x, r.Y, barsRect.Left - U(10) - x, r.Height);
            if (LyricInPill(m) && LyricText(m) is { Length: > 1 } lyric) _kit.TextClipped(lyric, box, U(12.5f), FontWeight.SemiBold, Fg, 0f, U(14f));
            else Marquee(m.Title, box, U(12.5f), FontWeight.SemiBold, Fg);
        }
    }

    private void DrawMediaPeek(RectangleF r, float dt)
    {
        var m = CurrentMedia;
        var pad = U(11f);
        var art = r.Height - pad * 2f;
        var artRect = new RectangleF(r.X + pad, r.Y + pad, art, art);
        DrawArt(artRect, U(11f));
        var barsW = U(4.5f) * _settings.Media.VisualizerBars + U(2.2f) * (_settings.Media.VisualizerBars - 1);
        var barsRect = new RectangleF(r.Right - U(20) - barsW, r.Y + r.Height * 0.3f, barsW, r.Height * 0.4f);
        DrawBars(barsRect, dt);
        var x = artRect.Right + U(12);
        var w = barsRect.Left - U(12) - x;
        var subtitle = Subtitle(m);
        var titleY = subtitle.Length > 0 ? r.Y + U(13) : r.Y + (r.Height - U(20)) / 2f;
        Marquee(m.Title, new RectangleF(x, titleY, w, U(20)), U(14f), FontWeight.SemiBold, Fg);
        if (subtitle.Length > 0) Marquee(subtitle, new RectangleF(x, r.Y + U(34), w, U(18)), U(12.5f), FontWeight.Regular, Fg2);
    }

    private static string Subtitle(MediaInfo m) => !string.IsNullOrWhiteSpace(m.Artist) ? m.Artist : m.Album;

    private static string Clock(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture) : t.ToString(@"m\:ss", CultureInfo.InvariantCulture);
    }

    private void DrawMediaExpanded(RectangleF r, float dt)
    {
        var m = CurrentMedia;
        var pad = U(20f);
        var artSize = U(68f);
        var artRect = new RectangleF(r.X + pad, r.Y + pad, artSize, artSize);
        DrawArt(artRect, U(16f));

        var barsW = U(3.6f) * _settings.Media.VisualizerBars + U(2.2f) * (_settings.Media.VisualizerBars - 1);
        var barsRect = new RectangleF(r.Right - pad - barsW, r.Y + pad + U(4), barsW, U(22));
        DrawBars(barsRect, dt);

        var tx = artRect.Right + U(14);
        var tw = barsRect.Left - U(12) - tx;
        var subtitle = Subtitle(m);
        Marquee(m.Title, new RectangleF(tx, r.Y + pad + U(4), tw, U(22)), U(15.5f), FontWeight.SemiBold, Fg);
        if (subtitle.Length > 0) Marquee(subtitle, new RectangleF(tx, r.Y + pad + U(27), r.Right - pad - tx, U(19)), U(13f), FontWeight.Regular, Fg2);
        if (!HasRail(ViewKind.MediaExpanded)) DrawShortcuts(r, pad, labels: false);
        if (_settings.Media.ShowSourceApp && !string.IsNullOrEmpty(m.AppName))
        {
            var label = m.SessionCount > 1 ? L.Rtl ? $"‹  {m.AppName}" : $"{m.AppName}  ›" : m.AppName;
            var lw = _kit.TextWidth(label, U(11.5f), FontWeight.Medium);
            var ly = r.Y + pad + (subtitle.Length > 0 ? U(50) : U(29));
            _kit.Circle(new Vector2(tx + U(3.5f), ly + U(8.2f)), U(3f), Accent);
            _kit.Text(label, tx + U(11), ly, U(11.5f), FontWeight.Medium, Tertiary);
            if (m.SessionCount > 1) AddHit(new RectangleF(tx - U(4), ly - U(3), lw + U(20), U(22)), _media.CycleSource);
        }

        if (HasLyrics(m))
        {
            _kit.TextClipped(LyricText(m), new RectangleF(r.X + pad, artRect.Bottom + U(10f), r.Width - pad * 2f, U(20f)), U(13f), FontWeight.SemiBold, Accent, 0f, U(14f));
            r = new RectangleF(r.X, r.Y + U(LyricH), r.Width, r.Height - U(LyricH));
        }
        DrawTransport(r, m, r.Y + pad + artSize + U(18));

        var vy = r.Y + U(193);
        Icons.Speaker(_kit, new Vector2(r.X + pad + U(8), vy), U(15), Fg2, _audio.Volume, _audio.Muted);
        AddHit(new RectangleF(r.X + pad - U(2), vy - U(11), U(22), U(22)), _audio.ToggleMute);
        var vx0 = r.X + pad + U(26);
        var vx1 = r.Right - pad - U(34);
        var vh = U(4f) + U(3f) * _volumeHover.Value;
        var vtrack = new RectangleF(vx0, vy - vh / 2f, vx1 - vx0, vh);
        _kit.Fill(vtrack, vh / 2f, Ctl);
        var vol = _audio.Muted ? 0f : _audio.Volume;
        if (vol > 0) _kit.Fill(new RectangleF(vtrack.X, vtrack.Y, MathF.Max(vh, vtrack.Width * vol), vh), vh / 2f, Fg2.WithA(0.95f));
        _volumeHit = AddHit(new RectangleF(vtrack.X, vy - U(10), vtrack.Width, U(20)), drag: v => _audio.SetVolume(v, quiet: true));
        Button(new Vector2(r.Right - pad - U(10), vy), U(17), true, () => _devicesOpen = true, (c, s, col) => Icons.Headphones(_kit, c, s, col.WithA(col.A * 0.8f)));
    }

    private void DrawTransport(RectangleF r, MediaInfo m, float barY)
    {
        using var upright = _kit.Upright(r.X, r.Right);
        var pad = U(20f);
        var barRect = new RectangleF(r.X + pad, barY, r.Width - pad * 2f, U(5));
        var pos = m.LivePosition;
        var frac = m.Duration > TimeSpan.Zero ? (float)(pos.TotalSeconds / m.Duration.TotalSeconds) : 0f;
        if (_seekPreview is { } sp && (_dragRegion?.Tag is "seek" || DateTime.UtcNow < _seekPreviewUntil))
        {
            frac = sp;
            pos = TimeSpan.FromSeconds(m.Duration.TotalSeconds * sp);
        }
        else
        {
            _seekPreview = null;
        }
        var grow = _progressHover.Value;
        var bh = U(5f) + U(3f) * grow;
        var track = new RectangleF(barRect.X, barRect.Y + U(2.5f) - bh / 2f, barRect.Width, bh);
        _kit.Fill(track, bh / 2f, Ctl);
        if (frac > 0)
        {
            _kit.Fill(new RectangleF(track.X, track.Y, MathF.Max(bh, track.Width * Math.Clamp(frac, 0, 1)), bh), bh / 2f, Fg.WithA(0.92f));
        }
        if (m.CanSeek)
        {
            var hit = new RectangleF(track.X, track.Y - U(9), track.Width, bh + U(18));
            AddHit(hit, drag: v => _seekPreview = v, tag: "seek");
        }
        var timeY = track.Bottom + U(4);
        _kit.Text(Clock(pos), track.X, timeY, U(11f), FontWeight.Medium, Tertiary);
        if (m.Duration > TimeSpan.Zero)
        {
            _kit.Text("-" + Clock(m.Duration - pos), track.Right, timeY, U(11f), FontWeight.Medium, Tertiary, TextAlign.Right);
        }

        var cy = r.Y + U(156);
        var cx = r.X + r.Width / 2f;
        Button(new Vector2(cx - U(58), cy), U(20), m.CanPrevious || m.CanNext, _media.Previous, (c, s, col) => Icons.Previous(_kit, c, s, col));
        Button(new Vector2(cx, cy), U(26), true, _media.PlayPause, (c, s, col) =>
        {
            if (m.IsPlaying) Icons.Pause(_kit, c, s, col);
            else Icons.Play(_kit, c, s, col);
        });
        Button(new Vector2(cx + U(58), cy), U(20), m.CanNext, _media.Next, (c, s, col) => Icons.Next(_kit, c, s, col));
        if (m.CanShuffle)
        {
            var on = m.Shuffle == true;
            Button(new Vector2(r.X + pad + U(10), cy), U(18), true, _media.ToggleShuffle, (c, s, col) => Icons.Shuffle(_kit, c, s, on ? Accent : col.WithA(col.A * 0.7f)));
        }
        if (m.CanRepeat)
        {
            var mode = m.Repeat;
            Button(new Vector2(r.Right - pad - U(10), cy), U(18), true, _media.CycleRepeat, (c, s, col) => Icons.Repeat(_kit, c, s, mode > 0 ? Accent : col.WithA(col.A * 0.7f), mode == 2));
        }
    }

    private void Button(Vector2 center, float size, bool enabled, Action click, Action<Vector2, float, Color4> icon)
    {
        var hit = new RectangleF(center.X - size * 0.95f, center.Y - size * 0.95f, size * 1.9f, size * 1.9f);
        var hovered = enabled && IsHover(hit);
        if (hovered) _kit.Circle(center, size * 0.95f, Ctl);
        icon(center, size, enabled ? Fg : Fg.WithA(Fg.A * 0.3f));
        if (enabled) AddHit(hit, click);
    }

    private void DrawDevices(RectangleF r)
    {
        var pad = U(20f);
        Button(new Vector2(r.X + pad + U(6), r.Y + U(28)), U(15), true, () => _devicesOpen = false, (c, s, col) =>
        {
            _kit.Line(c + new Vector2(U(3), -U(6)), c + new Vector2(-U(3), 0), col, U(2));
            _kit.Line(c + new Vector2(-U(3), 0), c + new Vector2(U(3), U(6)), col, U(2));
        });
        _kit.Text(L.T("Sound Output"), r.X + pad + U(24), r.Y + U(17), U(15f), FontWeight.SemiBold, Fg);
        Chip(new RectangleF(r.Right - pad - U(96f), r.Y + U(15f), U(96f), U(24f)), L.T("App volume"), () => OpenPanel(Panel.Mixer, DateTime.UtcNow));
        var y = r.Y + U(52);
        foreach (var device in _audio.Outputs.Take(6))
        {
            var row = new RectangleF(r.X + U(10), y, r.Width - U(20), U(34));
            var hovered = _hoverRegion is not null && _hoverRegion.Bounds == row;
            if (hovered || device.IsDefault) _kit.Fill(row, U(12), device.IsDefault ? Ctl : Ctl.WithA(Ctl.A * 0.6f));
            Icons.Speaker(_kit, new Vector2(row.X + U(20), row.Y + row.Height / 2f), U(14), device.IsDefault ? Accent : Fg2, 0.66f, false);
            _kit.TextClipped(device.Name, new RectangleF(row.X + U(38), row.Y, row.Width - U(80), row.Height), U(13f), device.IsDefault ? FontWeight.SemiBold : FontWeight.Regular, Fg, 0, U(12));
            if (device.IsDefault) Icons.Check(_kit, new Vector2(row.Right - U(20), row.Y + row.Height / 2f), U(15), Accent);
            var id = device.Id;
            AddHit(row, () =>
            {
                _audio.SetDefaultOutput(id);
                _devicesOpen = false;
            });
            y += U(38);
        }
    }

    private void DrawOsd(RectangleF r)
    {
        var osd = _osd;
        if (osd is null) return;
        var cy = r.Y + r.Height / 2f;
        var iconC = new Vector2(r.X + U(24), cy);
        var level = Math.Clamp(_osdLevel.Value, 0f, 1f);
        switch (osd.Kind)
        {
            case OsdKind.Volume:
            case OsdKind.Brightness:
            {
                if (osd.Kind == OsdKind.Volume) Icons.Speaker(_kit, iconC, U(17), Fg, level, osd.Flag);
                else Icons.Sun(_kit, iconC, U(17), Fg, level);
                var x0 = r.X + U(46);
                var pct = osd.Kind == OsdKind.Volume && osd.Flag ? L.T("Muted") : $"{(int)MathF.Round(osd.Value * 100)}";
                var x1 = r.Right - MathF.Max(U(56), U(32) + _kit.TextWidth(pct, U(13f), FontWeight.SemiBold));
                var bh = U(6f);
                var track = new RectangleF(x0, cy - bh / 2f, x1 - x0, bh);
                _kit.Fill(track, bh / 2f, Ctl);
                var shown = osd.Kind == OsdKind.Volume && osd.Flag ? 0f : level;
                if (shown > 0) _kit.Fill(new RectangleF(track.X, track.Y, MathF.Max(bh, track.Width * shown), bh), bh / 2f, Fg);
                _kit.Text(pct, r.Right - U(20), cy - U(9), U(13f), FontWeight.SemiBold, Fg, TextAlign.Right);
                _volumeHit = osd.Kind == OsdKind.Volume ? AddHit(new RectangleF(track.X, cy - U(12), track.Width, U(24)), drag: v =>
                {
                    _audio.SetVolume(v, quiet: true);
                    ShowOsd(OsdKind.Volume, v, false);
                }) : null;
                break;
            }
            case OsdKind.Mic:
                Icons.Mic(_kit, iconC, U(17), osd.Flag ? new Color4(1f, 0.27f, 0.23f, 1f) : Fg, osd.Flag);
                _kit.Text(L.T(osd.Flag ? "Microphone Off" : "Microphone On"), r.X + U(46), cy - U(9.5f), U(13.5f), FontWeight.SemiBold, Fg);
                break;
            case OsdKind.CapsLock:
                Icons.CapsLock(_kit, iconC, U(17), osd.Flag ? Accent : Fg, osd.Flag);
                _kit.Text(L.T(osd.Flag ? "Caps Lock On" : "Caps Lock Off"), r.X + U(46), cy - U(9.5f), U(13.5f), FontWeight.SemiBold, Fg);
                break;
            case OsdKind.Battery:
            {
                var low = osd.Value < 0.2f && !osd.Flag;
                var fill = osd.Flag ? new Color4(0.2f, 0.84f, 0.35f, 1f) : low ? new Color4(1f, 0.27f, 0.23f, 1f) : Fg;
                _kit.Text(osd.Text, r.X + U(20), cy - U(9.5f), U(13.5f), FontWeight.SemiBold, Fg);
                _kit.Text(osd.Detail, r.Right - U(52), cy - U(9.5f), U(13.5f), FontWeight.SemiBold, osd.Flag ? fill : Fg, TextAlign.Right);
                Icons.Battery(_kit, new Vector2(r.Right - U(28), cy), U(19), Fg, fill, level, osd.Flag);
                break;
            }
            case OsdKind.Toggle:
                DrawToggleOsd(r, osd);
                break;
            case OsdKind.Bluetooth:
                Icons.Bluetooth(_kit, iconC, U(17), osd.Flag ? Accent : Fg2);
                _kit.TextClipped(osd.Text, new RectangleF(r.X + U(46), r.Y, r.Width - U(140), r.Height), U(13.5f), FontWeight.SemiBold, Fg, 0, U(10));
                _kit.Text(osd.Detail, r.Right - U(20), cy - U(9.5f), U(12.5f), FontWeight.Medium, Fg2, TextAlign.Right);
                break;
        }
    }

    private Color4 ActivityColor(Activity a) => a.IsFailed
        ? new Color4(1f, 0.27f, 0.23f, 1f)
        : a.IsDone ? new Color4(0.2f, 0.84f, 0.35f, 1f) : a.Color is { } c ? DrawKit.C(c) : Accent;

    private void DrawActivityBadge(Activity a, Vector2 c, float radius, float progress, bool icon = false)
    {
        var color = ActivityColor(a);
        var ring = radius * 0.62f;
        var width = MathF.Max(U(2.4f), radius * 0.16f);
        if (a.IsDone)
        {
            Icons.Check(_kit, c, radius * 1.05f, color);
            return;
        }
        if (a.IsFailed)
        {
            Icons.Cross(_kit, c, radius * 1.0f, color);
            return;
        }
        _kit.Ring(c, ring, color.WithA(0.25f), width);
        if (a.Progress is not null)
        {
            _kit.Arc(c, ring, 0, 360f * Math.Clamp(progress, 0f, 1f), color, width);
        }
        else
        {
            Icons.Spinner(_kit, c, ring, color, _time, width);
        }
        if (icon) DrawActivityIcon(a, c, ring * 1.05f, Fg);
    }

    private void DrawActivityIcon(Activity a, Vector2 c, float size, Color4 color)
    {
        switch (a.Icon)
        {
            case "download":
                Icons.Download(_kit, c, size, color);
                break;
            case "music":
            case "note":
                Icons.Note(_kit, c, size, color);
                break;
            case "bell":
                Icons.Bell(_kit, c, size, color);
                break;
            case "timer":
                _kit.Glyph("\uE916", c, size, color);
                break;
            case "check":
                Icons.Check(_kit, c, size, color);
                break;
            default:
                if (!string.IsNullOrEmpty(a.Icon) && a.Icon.Length <= 2)
                {
                    _kit.Text(a.Icon, c.X, c.Y - size * 0.62f, size * 0.95f, FontWeight.Regular, color, TextAlign.Center);
                }
                else
                {
                    Icons.Gear(_kit, c, size, color);
                }
                break;
        }
    }

    private void DrawActivityCompact(RectangleF r)
    {
        var a = PrimaryActivity;
        if (a is null) return;
        var cy = r.Y + r.Height / 2f;
        var color = ActivityColor(a);
        if (Side)
        {
            var cx = r.X + r.Width / 2f;
            var note = a.Icon == "timer" ? a.Title : a.Progress is not null ? $"{(int)MathF.Round(_activityProgress.Value * 100)}%" : "";
            DrawActivityIcon(a, new Vector2(cx, r.Y + U(note.Length > 0 ? 20f : 28f)), U(16), color);
            _kit.Text(note, cx, cy - U(8f), U(12f), FontWeight.SemiBold, Fg, TextAlign.Center);
            DrawActivityBadge(a, new Vector2(cx, r.Bottom - U(note.Length > 0 ? 22f : 28f)), U(15f), _activityProgress.Value);
            return;
        }
        DrawActivityIcon(a, new Vector2(r.X + U(22), cy), U(16), color);
        var right = r.Right - U(22);
        DrawActivityBadge(a, new Vector2(right, cy), r.Height * 0.36f, _activityProgress.Value);
        var label = a.Progress is { } p && !a.IsDone && !a.IsFailed && a.Icon != "timer" ? $"{(int)MathF.Round(_activityProgress.Value * 100)}%" : "";
        var lw = string.IsNullOrEmpty(label) ? 0 : _kit.TextWidth(label, U(12f), FontWeight.SemiBold) + U(8);
        if (lw > 0) _kit.Text(label, right - r.Height * 0.36f - U(8), cy - U(8.5f), U(12f), FontWeight.SemiBold, Fg2, TextAlign.Right);
        var x = r.X + U(42);
        Marquee(a.Title, new RectangleF(x, r.Y, right - r.Height * 0.36f - U(10) - lw - x, r.Height), U(12.5f), FontWeight.SemiBold, Fg);
    }

    private void DrawActivityExpanded(RectangleF r)
    {
        var a = ExpandedActivity;
        if (a is null) return;
        var pad = U(20f);
        var color = ActivityColor(a);
        var iconC = new Vector2(r.X + pad + U(22), r.Y + pad + U(22));
        _kit.Circle(iconC, U(22), color.WithA(0.18f));
        DrawActivityIcon(a, iconC, U(20), color);
        var tx = r.X + pad + U(56);
        var tw = r.Right - pad - tx - U(40);
        Marquee(a.Title, new RectangleF(tx, r.Y + pad + U(2), tw, U(22)), U(15f), FontWeight.SemiBold, Fg);
        var sub = string.IsNullOrEmpty(a.Subtitle) ? a.Source : a.Subtitle;
        Marquee(sub, new RectangleF(tx, r.Y + pad + U(24), tw, U(19)), U(12.5f), FontWeight.Regular, Fg2);
        DrawActivityBadge(a, new Vector2(r.Right - pad - U(14), iconC.Y), U(15), _activityProgress.Value);

        var barY = r.Y + U(86);
        var bh = U(6f);
        var track = new RectangleF(r.X + pad, barY, r.Width - pad * 2f, bh);
        _kit.Fill(track, bh / 2f, Ctl);
        if (a.Progress is not null)
        {
            var p = Math.Clamp(_activityProgress.Value, 0f, 1f);
            if (p > 0) _kit.Fill(new RectangleF(track.X, track.Y, MathF.Max(bh, track.Width * p), bh), bh / 2f, color);
            _kit.Text($"{(int)MathF.Round(p * 100)}%", track.Right, barY + U(11), U(11.5f), FontWeight.Medium, Tertiary, TextAlign.Right);
        }
        else
        {
            var seg = track.Width * 0.28f;
            var x = track.X + (track.Width + seg) * ((_time * 0.6f) % 1f) - seg;
            _kit.PushClip(track, bh / 2f);
            _kit.Fill(new RectangleF(x, track.Y, seg, bh), bh / 2f, color);
            _kit.PopLayer();
        }
        var meta = !string.IsNullOrEmpty(a.Source) ? a.Source : "";
        if (_activities.Count > 1) meta = string.IsNullOrEmpty(meta) ? L.F("+{0} more", _activities.Count - 1) : $"{meta}  ·  {L.F("+{0} more", _activities.Count - 1)}";
        _kit.Text(meta, track.X, barY + U(11), U(11.5f), FontWeight.Medium, Tertiary);
        DrawShortcuts(r, pad, labels: false);
    }

    private void DrawNotification(RectangleF r)
    {
        var n = _notice;
        if (n is null) return;
        DrawNoticeActions(r, n);
        if (n.Actions.Count > 0) r = new RectangleF(r.X, r.Y, r.Width, r.Height - U(NoticeActionH - 4f));
        var pad = U(16f);
        var icon = new RectangleF(r.X + pad, r.Y + (r.Height - U(40)) / 2f, U(40), U(40));
        if (_noticeIcon is not null)
        {
            _kit.Image(_noticeIcon, icon, U(10));
        }
        else
        {
            var c = n.Color is { } nc ? DrawKit.C(nc) : Accent;
            _kit.Fill(icon, U(11), c);
            Icons.Bell(_kit, new Vector2(icon.X + icon.Width / 2f, icon.Y + icon.Height / 2f), U(22), new Color4(1, 1, 1, 1));
        }
        var tx = icon.Right + U(12);
        var tw = r.Right - pad - tx;
        var hasBody = !string.IsNullOrWhiteSpace(n.Body) && _settings.Notifications.ShowBody;
        var top = hasBody ? r.Y + U(14) : r.Y + (r.Height - U(38)) / 2f;
        var appW = _kit.Text(n.App, tx, top, U(11.5f), FontWeight.SemiBold, Tertiary);
        if (_hovered) GlyphButton(new Vector2(r.Right - pad - U(6), top + U(7)), U(11f), "\uE711", DismissNotice, Fg);
        else _kit.Text(L.T("now"), r.Right - pad, top, U(11.5f), FontWeight.Medium, Tertiary, TextAlign.Right);
        if (_noticeQueue.Count > 0) _kit.Text(L.F("+{0} more", _noticeQueue.Count), tx + appW + U(8), top, U(11.5f), FontWeight.Medium, Tertiary);
        Marquee(n.Title, new RectangleF(tx, top + U(16), tw, U(21)), U(14f), FontWeight.SemiBold, Fg);
        if (hasBody)
        {
            _kit.TextClipped(n.Body, new RectangleF(tx, top + U(37), tw, U(19)), U(12.5f), FontWeight.Regular, Fg2, 0, U(16));
        }
        var life = (float)((n.Until - DateTime.UtcNow).TotalMilliseconds / Math.Max(1, n.DurationMs));
        if (!_hovered && life > 0 && n.Actions.Count == 0)
        {
            var bw = U(28);
            _kit.Fill(new RectangleF(r.X + (r.Width - bw) / 2f, r.Bottom - U(7), bw * Math.Clamp(life, 0, 1), U(2.5f)), U(1.25f), Fg2.WithA(0.35f));
        }
        _ = appW;
    }

    private float GlanceHeight() => 92f + GlanceRows().Count * GlanceRowH;

    private void DrawGlance(RectangleF r)
    {
        var now = DateTime.Now;
        var pad = U(20f);
        var time = now.ToString("t", L.Culture);
        _kit.Text(time, r.X + pad, r.Y + U(13f), U(34f), FontWeight.SemiBold, Fg);
        var chipW = U(92f);
        var date = now.ToString(L.T("dddd, MMMM d"), L.Culture);
        var weather = WeatherText();
        if (weather.Length > 0)
        {
            var timeW = _kit.TextWidth(time, U(34f), FontWeight.SemiBold);
            _kit.TextClipped(weather, new RectangleF(r.X + pad + timeW + U(12f), r.Y + U(23f), r.Width - pad * 2f - chipW - timeW - U(20f), U(18f)), U(13f), FontWeight.SemiBold, Fg, 0f, U(8f));
            _kit.TextClipped(Weather?.Current?.Place ?? "", new RectangleF(r.X + pad + timeW + U(12f), r.Y + U(39f), r.Width - pad * 2f - chipW - timeW - U(20f), U(15f)), U(11f), FontWeight.Medium, Fg2, 0f, U(8f));
        }
        _kit.Text(date, r.X + pad + U(2), r.Y + U(57f), U(13f), FontWeight.Medium, Fg2);

        var chipH = U(26f);
        var chipX = r.Right - pad - chipW;
        var battery = BatteryInfo?.Invoke();
        var hasBattery = battery is { HasBattery: true };
        var y = r.Y + (hasBattery ? U(18f) : U(34f));
        if (battery is { HasBattery: true } b)
        {
            var fill = b.Charging ? new Color4(0.2f, 0.84f, 0.35f, 1f) : b.Percent < 20 ? new Color4(1f, 0.27f, 0.23f, 1f) : Fg;
            var chip = new RectangleF(chipX, y, chipW, chipH);
            StatusChip(chip, $"{b.Percent}%", false);
            Icons.Battery(_kit, new Vector2(chip.X + U(20f), chip.Y + chipH / 2f), U(17f), Fg, fill, b.Percent / 100f, b.Charging);
            y += chipH + U(6f);
        }
        var volume = new RectangleF(chipX, y, chipW, chipH);
        StatusChip(volume, _audio.Muted ? L.T("Muted") : $"{(int)MathF.Round(_audio.Volume * 100)}%", IsHover(volume));
        Icons.Speaker(_kit, new Vector2(volume.X + U(19f), volume.Y + chipH / 2f), U(14f), Fg, _audio.Volume, _audio.Muted);
        AddHit(volume, () => OpenPanel(Panel.Mixer, DateTime.UtcNow));
        AddHit(new RectangleF(volume.X, volume.Y, U(34f), volume.Height), _audio.ToggleMute);

        DrawGlanceRows(r, pad);
        if (!HasRail(ViewKind.Glance)) DrawShortcuts(r, pad, labels: true);
    }

    private void StatusChip(RectangleF r, string text, bool hover)
    {
        _kit.Fill(r, r.Height / 2f, hover ? Ctl.WithA(MathF.Min(1f, Ctl.A * 1.8f)) : Ctl.WithA(Ctl.A * 0.7f));
        _kit.Text(text, r.Right - U(12f), r.Y + (r.Height - U(12.5f) * 1.33f) / 2f, U(12.5f), FontWeight.SemiBold, Fg, TextAlign.Right);
    }
}
