using System.Drawing;
using System.Numerics;
using Orb.Animation;
using Orb.Core;
using Orb.Rendering;
using Orb.Services;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace Orb.Island;

internal sealed partial class IslandScene
{
    private const float QuickTop = 46f;
    private const float QuickTileH = 84f;
    private const float QuickGap = 9f;
    private const float QuickFooter = 27f;
    private const float QuickRadius = 19f;
    private const int QuickTrayPerPage = QuickGrid.Cols * QuickGrid.Rows;

    private sealed record QuickGesture(string Id, string Mode);

    private sealed class TileAnim
    {
        private static readonly SpringConfig Cfg = new(0.2f, 0.88f);

        public TileAnim(RectangleF r)
        {
            X = new Spring(r.X, Cfg) { Epsilon = 0.05f };
            Y = new Spring(r.Y, Cfg) { Epsilon = 0.05f };
            W = new Spring(r.Width, Cfg) { Epsilon = 0.05f };
            H = new Spring(r.Height, Cfg) { Epsilon = 0.05f };
        }

        public Spring X { get; }
        public Spring Y { get; }
        public Spring W { get; }
        public Spring H { get; }

        public bool Settled => X.IsSettled && Y.IsSettled && W.IsSettled && H.IsSettled;

        public void Set(RectangleF r, bool snap)
        {
            if (snap)
            {
                X.Snap(r.X);
                Y.Snap(r.Y);
                W.Snap(r.Width);
                H.Snap(r.Height);
                return;
            }
            X.SetTarget(r.X);
            Y.SetTarget(r.Y);
            W.SetTarget(r.Width);
            H.SetTarget(r.Height);
        }

        public void Update(float dt)
        {
            X.Update(dt);
            Y.Update(dt);
            W.Update(dt);
            H.Update(dt);
        }

        public RectangleF Rect => new(X.Value, Y.Value, MathF.Max(1f, W.Value), MathF.Max(1f, H.Value));
    }

    private bool _qEdit;
    private bool _qAdd;
    private List<QuickTile>? _qWork;
    private List<QuickTile>? _qBase;
    private (string Id, string Mode, Vector2 Start, float StartScroll, QuickTile Origin, RectangleF OriginRect)? _qg;
    private RectangleF? _qFollow;
    private (float TileW, float TileH, float Gap, float X, float Y, float W, float H, float Pitch) _qGeom;
    private readonly Dictionary<string, TileAnim> _qAnim = [];
    private readonly Spring _qScroll = new(0, new SpringConfig(0.32f, 0.92f)) { Epsilon = 0.05f };
    private readonly Spring _qAddScroll = new(0, new SpringConfig(0.32f, 0.92f)) { Epsilon = 0.05f };
    private int _qPage;
    private int _qAddPage;
    private DateTime _qNextFlip;
    private DateTime? _qEdgeSince;
    private float? _qSwipeStart;
    private float _qSwipeDx;
    private bool _qSwiping;

    public Action<List<QuickTile>>? SaveQuickLayout { get; set; }

    private List<QuickTile> QuickLayout()
    {
        if (_qWork is not null) return _qWork;
        var q = _settings.QuickActions;
        var layout = q.Layout.Where(t => ActionCatalog.Get(t.Id) is { Quick: true } && !q.Hidden.Contains(t.Id)).ToList();
        return layout.Count > 0 ? QuickGrid.Arrange(layout, null) : QuickGrid.Default(q.Hidden);
    }

    private int QuickPages(List<QuickTile> layout)
    {
        var pages = QuickGrid.PageCount(layout);
        return _qEdit ? Math.Min(pages + 1, QuickGrid.MaxPages) : pages;
    }

    private List<ActionDef> QuickTray()
    {
        var used = QuickLayout().Select(t => t.Id).ToHashSet();
        return ActionCatalog.All.Where(a => a.Quick && !used.Contains(a.Id) && !_settings.QuickActions.Hidden.Contains(a.Id)).ToList();
    }

    private static int TrayPages(int count) => Math.Max(1, (count + QuickTrayPerPage - 1) / QuickTrayPerPage);

    private RectangleF LayoutRect(QuickTile t)
    {
        var g = _qGeom;
        return new RectangleF(
            t.P * g.Pitch + t.C * (g.TileW + g.Gap),
            t.R * (g.TileH + g.Gap),
            t.W * g.TileW + (t.W - 1) * g.Gap,
            t.H * g.TileH + (t.H - 1) * g.Gap);
    }

    private void CommitQuick(List<QuickTile> layout)
    {
        SaveQuickLayout?.Invoke(QuickGrid.Compact(layout.Select(QuickGrid.Copy).ToList()));
        _pendingFrame = true;
    }

    private void GoToQuickPage(int page)
    {
        if (_qAdd) _qAddPage = Math.Clamp(page, 0, TrayPages(QuickTray().Count) - 1);
        else _qPage = Math.Clamp(page, 0, QuickPages(QuickLayout()) - 1);
        _pendingFrame = true;
    }

    public void ScrollQuick(int delta)
    {
        if (!_qAdd && !_qEdit && _hoverRegion?.Tag is "volume")
        {
            _audio.StepVolume(delta / 120f * _settings.Osd.VolumeStep / 100f, quiet: true);
            return;
        }
        var now = DateTime.UtcNow;
        if (now < _qNextFlip) return;
        _qNextFlip = now.AddMilliseconds(240);
        GoToQuickPage((_qAdd ? _qAddPage : _qPage) + (delta > 0 ? -1 : 1));
    }

    private void BeginQuickSwipe(float x)
    {
        _qSwipeStart = x;
        _qSwipeDx = 0f;
        _qSwiping = false;
    }

    private bool UpdateQuickSwipe(float x)
    {
        if (_qSwipeStart is not { } start) return false;
        _qSwipeDx = x - start;
        if (!_qSwiping && MathF.Abs(_qSwipeDx) > U(10f)) _qSwiping = true;
        if (_qSwiping) _hoverRegion = null;
        _pendingFrame |= _qSwiping;
        return _qSwiping;
    }

    private bool EndQuickSwipe()
    {
        var swiped = _qSwiping;
        if (swiped && MathF.Abs(_qSwipeDx) > U(48f)) GoToQuickPage((_qAdd ? _qAddPage : _qPage) + (_qSwipeDx > 0 ? -1 : 1));
        _qSwipeStart = null;
        _qSwipeDx = 0f;
        _qSwiping = false;
        _pendingFrame |= swiped;
        return swiped;
    }

    private void BeginQuickGesture(QuickGesture g, float x, float y)
    {
        var layout = QuickLayout();
        var tile = layout.FirstOrDefault(t => t.Id == g.Id);
        if (tile is null) return;
        _qWork = layout;
        _qBase = layout.Select(QuickGrid.Copy).ToList();
        _qEdgeSince = null;
        _qg = (g.Id, g.Mode, new Vector2(x, y), _qScroll.Value, QuickGrid.Copy(tile), LayoutRect(tile));
        _qFollow = LayoutRect(tile);
    }

    private void UpdateQuickGesture(float x, float y)
    {
        if (_qg is not { } g || _qWork is null || _qBase is null) return;
        var geom = _qGeom;
        var pitchX = geom.TileW + geom.Gap;
        var pitchY = geom.TileH + geom.Gap;
        var dx = x - g.Start.X + (_qScroll.Value - g.StartScroll);
        var dy = y - g.Start.Y;
        var o = g.Origin;
        var or = g.OriginRect;
        var page = o.P * geom.Pitch;
        var follow = or;
        int p = o.P, c = o.C, r = o.R, w = o.W, h = o.H;
        switch (g.Mode)
        {
            case "move":
                follow = new RectangleF(or.X + dx, Math.Clamp(or.Y + dy, -U(12f), geom.H - or.Height + U(12f)), or.Width, or.Height);
                p = _qPage;
                c = Math.Clamp((int)MathF.Round((follow.X - p * geom.Pitch) / pitchX), 0, QuickGrid.Cols - o.W);
                r = Math.Clamp((int)MathF.Round(follow.Y / pitchY), 0, QuickGrid.Rows - o.H);
                break;
            case "e":
            {
                var width = Math.Clamp(or.Width + dx, geom.TileW, page + geom.W - or.X);
                follow = new RectangleF(or.X, or.Y, width, or.Height);
                w = Math.Clamp((int)MathF.Round((width + geom.Gap) / pitchX), 1, QuickGrid.Cols - o.C);
                break;
            }
            case "w":
            {
                var left = Math.Clamp(or.X + dx, page, or.Right - geom.TileW);
                follow = new RectangleF(left, or.Y, or.Right - left, or.Height);
                c = Math.Clamp((int)MathF.Round((left - page) / pitchX), 0, o.C + o.W - 1);
                w = o.C + o.W - c;
                break;
            }
            case "s":
            {
                var height = Math.Clamp(or.Height + dy, geom.TileH, geom.H - or.Y);
                follow = new RectangleF(or.X, or.Y, or.Width, height);
                h = Math.Clamp((int)MathF.Round((height + geom.Gap) / pitchY), 1, QuickGrid.Rows - o.R);
                break;
            }
            case "n":
            {
                var top = Math.Clamp(or.Y + dy, 0f, or.Bottom - geom.TileH);
                follow = new RectangleF(or.X, top, or.Width, or.Bottom - top);
                r = Math.Clamp((int)MathF.Round(top / pitchY), 0, o.R + o.H - 1);
                h = o.R + o.H - r;
                break;
            }
        }
        _qFollow = follow;
        var current = _qWork.FirstOrDefault(t => t.Id == g.Id);
        if (current is null || current.P != p || current.C != c || current.R != r || current.W != w || current.H != h)
        {
            var next = _qBase.Select(QuickGrid.Copy).ToList();
            var moved = next.First(t => t.Id == g.Id);
            (moved.P, moved.C, moved.R, moved.W, moved.H) = (p, c, r, w, h);
            _qWork = QuickGrid.Arrange(next, g.Id);
        }
        _pendingFrame = true;
    }

    private void EndQuickGesture()
    {
        var changed = _qWork;
        _qFollow = null;
        _qWork = null;
        _qBase = null;
        _qg = null;
        if (changed is not null) CommitQuick(changed);
        _pendingFrame = true;
    }

    private void RemoveQuickTile(string id) => CommitQuick(QuickLayout().Where(t => t.Id != id).ToList());

    private void AddQuickTile(ActionDef action)
    {
        var layout = QuickLayout();
        if (QuickGrid.Place(layout, action.Id, Math.Min(_qPage, QuickGrid.PageCount(layout) - 1))) CommitQuick(layout);
    }

    private void TickEdgeFlip(DateTime now, int pages)
    {
        var left = _cursor.X < _qGeom.X + U(14f);
        var right = _cursor.X > _qGeom.X + _qGeom.W - U(14f);
        if (_qg is not { Mode: "move" } || !left && !right)
        {
            _qEdgeSince = null;
            return;
        }
        _qEdgeSince ??= now;
        if ((now - _qEdgeSince.Value).TotalMilliseconds < 450) return;
        _qEdgeSince = now.AddMilliseconds(250);
        _qPage = Math.Clamp(_qPage + (left ? -1 : 1), 0, pages - 1);
    }

    private void TickQuick(float dt)
    {
        if (_view != ViewKind.Quick)
        {
            _qSwipeStart = null;
            _qSwiping = false;
            _qAdd = false;
            return;
        }
        if (_qGeom.TileW <= 0f) return;
        var pages = QuickPages(QuickLayout());
        TickEdgeFlip(DateTime.UtcNow, pages);
        if (_qg is not null) UpdateQuickGesture(_cursor.X, _cursor.Y);
        var layout = QuickLayout();
        var ids = layout.Select(t => t.Id).ToHashSet();
        foreach (var key in _qAnim.Keys.Where(k => !ids.Contains(k)).ToList()) _qAnim.Remove(key);
        foreach (var tile in layout)
        {
            var target = LayoutRect(tile);
            var fresh = false;
            if (!_qAnim.TryGetValue(tile.Id, out var anim))
            {
                anim = new TileAnim(target);
                _qAnim[tile.Id] = anim;
                fresh = true;
            }
            if (_qg is { } g && g.Id == tile.Id && _qFollow is { } follow) anim.Set(follow, snap: true);
            else anim.Set(target, snap: fresh);
            anim.Update(dt);
        }

        var trayPages = TrayPages(QuickTray().Count);
        _qPage = Math.Clamp(_qPage, 0, pages - 1);
        _qAddPage = Math.Clamp(_qAddPage, 0, trayPages - 1);
        ScrollTo(_qScroll, _qPage, pages, !_qAdd, dt);
        ScrollTo(_qAddScroll, _qAddPage, trayPages, _qAdd, dt);
    }

    private void ScrollTo(Spring scroll, int page, int pages, bool active, float dt)
    {
        var target = page * _qGeom.Pitch;
        if (active && _qSwiping)
        {
            var blocked = page == 0 && _qSwipeDx > 0 || page == pages - 1 && _qSwipeDx < 0;
            scroll.Snap(target - _qSwipeDx * (blocked ? 0.25f : 1f));
            return;
        }
        if (Motion.Reduced) scroll.Snap(target);
        else scroll.SetTarget(target);
        scroll.Update(dt);
    }

    private bool QuickAnimating() =>
        _view == ViewKind.Quick && (_qg is not null || !_qScroll.IsSettled || !_qAddScroll.IsSettled || _qAnim.Values.Any(a => !a.Settled));

    private void DrawSwitch(RectangleF box, bool on)
    {
        _kit.Fill(box, box.Height / 2f, on ? new Color4(1, 1, 1, 0.95f) : Fg.WithA(0.25f));
        var d = box.Height - U(4f);
        var x = on ? box.Right - d - U(2f) : box.X + U(2f);
        _kit.Circle(new Vector2(x + d / 2f, box.Y + box.Height / 2f), d / 2f, on ? Accent : new Color4(1, 1, 1, 0.9f));
    }

    private string QuickStatus(ActionDef action, bool? state)
    {
        if (action.Id == "mic-mute") return L.T(state == true ? "Muted" : "Live");
        if (state is { } on) return L.T(on ? "On" : "Off");
        switch (action.Id)
        {
            case "shelf":
                return (Shelf?.Items.Count ?? 0) switch { 0 => L.T("Empty"), var n => L.N(n, "{0} file", "{0} files") };
            case "clipboard":
                return (Clipboard?.Items.Count ?? 0) switch { 0 => L.T("Empty"), var n => L.N(n, "{0} item", "{0} items") };
            case "timer":
                return !_timer.Active ? L.T("Not running") : _timer.IsStopwatch ? StopwatchText(_timer.Elapsed(DateTime.UtcNow)) : TimerText(_timer.Remaining(DateTime.UtcNow));
            case "timer-focus":
                return L.F("{0} min", _settings.Timers.FocusMinutes);
            case "stats":
                return $"CPU {(int)MathF.Round((Stats?.Cpu ?? 0f) * 100)}%";
            case "calendar":
                return NextEventText(always: true) is { Length: > 0 } next ? next : L.T(_settings.Calendar.Enabled ? "All clear" : "Not set up");
            case "play-pause":
                return L.T(CurrentMedia is { HasContent: true } m ? m.IsPlaying ? "Playing" : "Paused" : "Nothing playing");
            case "cycle-theme":
                return L.T(_theme.Name);
            case "next-idle":
                return IdleName(_settings.Behavior.IdleContent);
            case "screenshot":
                return L.T("Snip");
            case "wifi" or "bluetooth":
                return L.T("Unavailable");
            default:
                return L.T(action.Group);
        }
    }

    private void Badge(Vector2 center, float radius, string glyph, Color4 tint, bool on)
    {
        _kit.Circle(center, radius, on ? new Color4(1, 1, 1, 0.24f) : tint.WithA(0.2f));
        _kit.Glyph(glyph, center, radius * 0.98f, on ? new Color4(1, 1, 1, 1) : tint);
    }

    private void TileText(string text, float x, float y, float width, float size, FontWeight weight, Color4 color) =>
        _kit.TextClipped(text, new RectangleF(x, y, width, U(size) * 1.4f), U(size), weight, color, 0f, U(12f));

    private void DrawQuickTile(RectangleF rect, ActionDef action, bool? state, int cw, int ch, bool interactive)
    {
        switch (action.Id)
        {
            case "volume":
                DrawVolumeTile(rect, ch, interactive);
                return;
            case "now-playing" when cw >= 2:
                DrawMediaTile(rect, ch, interactive);
                return;
            case "stats" when cw >= 2 && Stats is not null:
                DrawStatsTile(rect, ch);
                return;
        }
        var on = state == true;
        var tint = DrawKit.C(ActionCatalog.Tint(action));
        var ink = on ? new Color4(1, 1, 1, 1) : Fg;
        var soft = on ? new Color4(1, 1, 1, 0.82f) : Fg2;
        var status = QuickStatus(action, state);
        var inset = U(11f);
        if (cw >= 2 && ch == 1)
        {
            var radius = U(21f);
            var c = new Vector2(rect.X + inset + U(3f) + radius, rect.Y + rect.Height / 2f);
            Badge(c, radius, action.Glyph, tint, on);
            var tx = c.X + radius + U(11f);
            var width = rect.Right - tx - (state is null ? inset : U(54f));
            TileText(L.T(action.Label), tx, c.Y - (status.Length > 0 ? U(19f) : U(10f)), width, 13.5f, FontWeight.SemiBold, ink);
            TileText(status, tx, c.Y + U(1f), width, 11.5f, FontWeight.Regular, soft);
            if (state is not null) DrawSwitch(new RectangleF(rect.Right - U(47f), c.Y - U(9f), U(34f), U(18f)), on);
            return;
        }
        var large = ch >= 2;
        var r = U(large ? 22f : 16.5f);
        Badge(new Vector2(rect.X + inset + r, rect.Y + inset + r), r, action.Glyph, tint, on);
        if (large && state is not null) DrawSwitch(new RectangleF(rect.Right - U(45f), rect.Y + inset + r - U(9f), U(34f), U(18f)), on);
        var labelSize = large ? 14f : 12f;
        var bottom = rect.Bottom - U(9f);
        var textW = rect.Width - inset * 2f + U(4f);
        if (status.Length > 0)
        {
            TileText(L.T(action.Label), rect.X + inset, bottom - U(large ? 37f : 31f), textW, labelSize, FontWeight.SemiBold, ink);
            TileText(status, rect.X + inset, bottom - U(large ? 17f : 15f), textW, large ? 11.5f : 10.5f, FontWeight.Regular, soft);
        }
        else
        {
            TileText(L.T(action.Label), rect.X + inset, bottom - U(large ? 20f : 18f), textW, labelSize, FontWeight.SemiBold, ink);
        }
    }

    private void DrawVolumeTile(RectangleF rect, int ch, bool interactive)
    {
        var level = _audio.Muted ? 0f : Math.Clamp(_audio.Volume, 0f, 1f);
        _kit.PushClip(rect, U(QuickRadius));
        _kit.Fill(new RectangleF(rect.X, rect.Y, rect.Width * level, rect.Height), 0f, Fg.WithA(0.2f));
        _kit.PopLayer();
        var icon = new Vector2(rect.X + U(28f), ch >= 2 ? rect.Y + U(30f) : rect.Y + rect.Height / 2f);
        if (rect.Width <= U(120f)) icon.Y = rect.Y + U(28f);
        Icons.Speaker(_kit, icon, U(20f), Fg, _audio.Volume, _audio.Muted);
        var percent = _audio.Muted ? L.T("Muted") : $"{(int)MathF.Round(_audio.Volume * 100)}%";
        if (rect.Width > U(120f))
        {
            TileText(L.T("Volume"), rect.X + U(52f), icon.Y - U(9.5f), rect.Width - U(112f), 13.5f, FontWeight.SemiBold, Fg);
            _kit.Text(percent, rect.Right - U(14f), icon.Y - U(9f), U(13f), FontWeight.SemiBold, Fg2, TextAlign.Right);
        }
        else
        {
            TileText(percent, rect.X + U(12f), rect.Bottom - U(26f), rect.Width - U(20f), 12f, FontWeight.SemiBold, Fg2);
        }
        if (!interactive) return;
        AddHit(rect, drag: v => _audio.SetVolume(v, quiet: true), tag: "volume");
        AddHit(new RectangleF(icon.X - U(15f), icon.Y - U(15f), U(30f), U(30f)), _audio.ToggleMute);
    }

    private void DrawMediaTile(RectangleF rect, int ch, bool interactive)
    {
        var m = CurrentMedia;
        var has = _settings.Media.Enabled && m.HasContent;
        var inset = U(12f);
        var artSize = ch >= 2 ? U(56f) : rect.Height - inset * 2f;
        var art = new RectangleF(rect.X + inset, rect.Y + inset, artSize, artSize);
        if (has)
        {
            DrawArt(art, U(13f));
        }
        else
        {
            _kit.Fill(art, U(13f), Ctl);
            Icons.Note(_kit, new Vector2(art.X + art.Width / 2f, art.Y + art.Height / 2f), art.Width * 0.5f, Fg2);
        }
        var title = has ? m.Title : L.T("Nothing playing");
        var subtitle = has ? Subtitle(m) : L.T("Play something to see it");
        Action<Vector2, float, Color4> play = (c, s, col) =>
        {
            if (m.IsPlaying) Icons.Pause(_kit, c, s, col);
            else Icons.Play(_kit, c, s, col);
        };
        if (ch >= 2)
        {
            if (has) TileText(m.AppName, art.Right + U(10f), art.Y + U(2f), rect.Right - inset - art.Right - U(10f), 11f, FontWeight.Medium, Fg2);
            TileText(title, rect.X + inset, art.Bottom + U(9f), rect.Width - inset * 2f, 13.5f, FontWeight.SemiBold, Fg);
            TileText(subtitle, rect.X + inset, art.Bottom + U(27f), rect.Width - inset * 2f, 11.5f, FontWeight.Regular, Fg2);
            var cy = rect.Bottom - U(27f);
            var cx = rect.X + rect.Width / 2f;
            using var upright = _kit.Upright(rect.X, rect.Right);
            TileButton(new Vector2(cx - U(48f), cy), U(16f), has && (m.CanPrevious || m.CanNext), interactive, _media.Previous, (c, s, col) => Icons.Previous(_kit, c, s, col));
            TileButton(new Vector2(cx, cy), U(21f), has, interactive, _media.PlayPause, play);
            TileButton(new Vector2(cx + U(48f), cy), U(16f), has && m.CanNext, interactive, _media.Next, (c, s, col) => Icons.Next(_kit, c, s, col));
            return;
        }
        var x = art.Right + U(11f);
        var width = rect.Right - x - U(46f);
        TileText(title, x, rect.Y + rect.Height / 2f - U(19f), width, 13f, FontWeight.SemiBold, Fg);
        TileText(subtitle, x, rect.Y + rect.Height / 2f + U(1f), width, 11.5f, FontWeight.Regular, Fg2);
        TileButton(new Vector2(rect.Right - U(26f), rect.Y + rect.Height / 2f), U(18f), has, interactive, _media.PlayPause, play);
    }

    private void TileButton(Vector2 center, float size, bool enabled, bool interactive, Action click, Action<Vector2, float, Color4> icon)
    {
        if (interactive) Button(center, size, enabled, click, icon);
        else icon(center, size, Fg.WithA(Fg.A * (enabled ? 1f : 0.3f)));
    }

    private void DrawStatsTile(RectangleF rect, int ch)
    {
        var s = Stats!;
        var green = new Color4(0.19f, 0.82f, 0.35f, 1f);
        var blue = new Color4(0.04f, 0.52f, 1f, 1f);
        var cy = ch >= 2 ? rect.Y + U(48f) : rect.Y + rect.Height / 2f;
        var half = rect.Width / 2f;
        Gauge(new Vector2(rect.X + U(35f), cy), "CPU", s.Cpu, s.Cpu > 0.85f ? AlertRed : green);
        Gauge(new Vector2(rect.X + half + U(29f), cy), "RAM", s.Memory, s.Memory > 0.9f ? AlertRed : blue);
        if (ch < 2) return;
        var bits = _settings.Stats.BitsPerSecond;
        var y = rect.Y + U(96f);
        _kit.Text("↓", rect.X + U(14f), y, U(12.5f), FontWeight.SemiBold, blue);
        _kit.Text(SystemStats.FormatSpeed(s.DownBytesPerSec, bits), rect.X + U(28f), y, U(12.5f), FontWeight.SemiBold, Fg);
        _kit.Text("↑", rect.X + half + U(4f), y, U(12.5f), FontWeight.SemiBold, Fg2);
        _kit.Text(SystemStats.FormatSpeed(s.UpBytesPerSec, bits), rect.X + half + U(18f), y, U(12.5f), FontWeight.Medium, Fg2);
        s.CopyHistory(_histDown, _histUp, _histCpu);
        Spark(new RectangleF(rect.X + U(14f), y + U(24f), rect.Width - U(28f), rect.Bottom - y - U(38f)), _histDown, MathF.Max(1024f, _histDown.Max()), blue);
    }

    private void Gauge(Vector2 c, string name, float value, Color4 color)
    {
        var radius = U(22f);
        var width = U(5f);
        _kit.Ring(c, radius, Ctl, width);
        _kit.Arc(c, radius, 0f, 360f * Math.Clamp(value, 0.005f, 1f), color, width);
        _kit.Text($"{(int)MathF.Round(value * 100)}", c.X, c.Y - U(9.5f), U(13.5f), FontWeight.SemiBold, Fg, TextAlign.Center);
        _kit.Text(name, c.X + radius + U(8f), c.Y - U(7.5f), U(11f), FontWeight.SemiBold, Fg2);
    }

    private void TileSurface(RectangleF rect, Color4 tint, bool on, bool hover)
    {
        var radius = U(QuickRadius);
        if (on)
        {
            var lift = hover ? 1.08f : 1f;
            _kit.FillVertical(rect, radius,
                new Color4(MathF.Min(1f, tint.R * lift + 0.06f), MathF.Min(1f, tint.G * lift + 0.06f), MathF.Min(1f, tint.B * lift + 0.06f), 0.96f),
                new Color4(tint.R * 0.8f * lift, tint.G * 0.8f * lift, tint.B * 0.8f * lift, 0.96f));
        }
        else
        {
            _kit.Fill(rect, radius, hover ? Ctl.WithA(MathF.Min(1f, Ctl.A * 1.7f)) : Ctl);
        }
        var line = MathF.Max(1f, U(0.8f));
        rect.Inflate(-line / 2f, -line / 2f);
        _kit.Stroke(rect, radius, Fg.WithA(on ? 0.16f : 0.07f), line);
    }

    private void DrawQuick(RectangleF r)
    {
        PanelHeader(r, L.T(_qAdd ? "Add actions" : "Quick Actions"));
        var pad = U(16f);
        var width = r.Width - pad * 2f;
        var gap = U(QuickGap);
        var tileW = (width - gap * (QuickGrid.Cols - 1)) / QuickGrid.Cols;
        _qGeom = (tileW, U(QuickTileH), gap, r.X + pad, r.Y + U(QuickTop), width, QuickGrid.Rows * U(QuickTileH) + (QuickGrid.Rows - 1) * gap, r.Width);

        var done = new RectangleF(r.Right - pad - U(64f), r.Y + U(10f), U(64f), U(26f));
        if (_qAdd)
        {
            Chip(done, L.T("Done"), () =>
            {
                _qAdd = false;
                _pendingFrame = true;
            }, accent: true);
            DrawAddSheet(r);
            return;
        }

        Chip(done, L.T(_qEdit ? "Done" : "Edit"), () =>
        {
            _qEdit = !_qEdit;
            _pendingFrame = true;
        }, accent: _qEdit);
        if (_qEdit)
        {
            Chip(new RectangleF(done.X - U(58f), done.Y, U(52f), U(26f)), L.T("+ Add"), () =>
            {
                _qAdd = true;
                _qAddPage = 0;
                _qAddScroll.Snap(0f);
                _pendingFrame = true;
            });
        }

        var layout = QuickLayout();
        var viewport = new RectangleF(r.X, _qGeom.Y - U(10f), r.Width, _qGeom.H + U(20f));
        var scroll = _qScroll.Value;
        var settled = MathF.Abs(scroll - _qPage * _qGeom.Pitch) < U(2f);
        _kit.PushClip(viewport, 0f);

        if (_qg is { } active && layout.FirstOrDefault(t => t.Id == active.Id) is { } target)
        {
            var ghost = LayoutRect(target);
            ghost.Offset(_qGeom.X - scroll, _qGeom.Y);
            _kit.Fill(ghost, U(QuickRadius), Accent.WithA(0.16f));
            _kit.Stroke(ghost, U(QuickRadius), Accent.WithA(0.55f), U(1.5f));
        }
        if (_qEdit && _qg is null && layout.All(t => t.P != _qPage))
        {
            _kit.Text(L.T("Drag a tile here"), r.X + r.Width / 2f, _qGeom.Y + _qGeom.H / 2f - U(9f), U(13f), FontWeight.Medium, Fg2, TextAlign.Center);
        }

        var index = 0;
        foreach (var tile in layout.OrderBy(t => _qg is { } a && a.Id == t.Id ? 1 : 0))
        {
            index++;
            var action = ActionCatalog.Get(tile.Id);
            if (action is null || !_qAnim.TryGetValue(tile.Id, out var anim)) continue;
            var rect = anim.Rect;
            rect.Offset(_qGeom.X - scroll, _qGeom.Y);
            if (rect.Right < viewport.X - U(20f) || rect.X > viewport.Right + U(20f)) continue;
            var state = QuickState?.Invoke(action.Id);
            var dragging = _qg is { } g && g.Id == tile.Id;
            var interactive = settled && !_qEdit && tile.P == _qPage;
            var hover = interactive && _hoverRegion is not null && rect.Contains(_cursor.X, _cursor.Y);
            var saved = _kit.Dc.Transform;
            var center = _kit.Map(new Vector2(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f));
            if (_qEdit && !dragging && !Motion.Reduced)
            {
                _marqueeActive = true;
                _kit.Dc.Transform = Matrix3x2.CreateRotation(MathF.Sin(_time * 22f + index * 1.7f) * 0.01f, center) * saved;
            }
            else if (dragging)
            {
                _kit.Dc.Transform = Matrix3x2.CreateScale(1.035f, center) * saved;
            }
            if (interactive && action.Id != "volume")
            {
                var id = action.Id;
                AddHit(rect, () => RunAction?.Invoke(id));
            }
            TileSurface(rect, DrawKit.C(ActionCatalog.Tint(action)), state == true, hover);
            DrawQuickTile(rect, action, state, tile.W, tile.H, interactive);
            _kit.Dc.Transform = saved;

            if (_qEdit && settled && tile.P == _qPage) DrawEditControls(rect, tile, viewport);
        }
        _kit.PopLayer();
        DrawPager(r, QuickPages(layout), _qPage);
    }

    private void DrawEditControls(RectangleF rect, QuickTile tile, RectangleF viewport)
    {
        var id = tile.Id;
        AddHit(rect, tag: new QuickGesture(id, "move"), hand: false);
        var mid = new Vector2(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f);
        if (_qg is { } g ? g.Id == id : rect.Contains(_cursor.X, _cursor.Y))
        {
            Handle(new Vector2(rect.X, mid.Y), id, "w", true, viewport);
            Handle(new Vector2(rect.Right, mid.Y), id, "e", true, viewport);
            Handle(new Vector2(mid.X, rect.Y), id, "n", false, viewport);
            Handle(new Vector2(mid.X, rect.Bottom), id, "s", false, viewport);
        }
        var badge = new Vector2(rect.X + U(5f), rect.Y + U(5f));
        _kit.Circle(badge, U(9f), AlertRed);
        _kit.Line(badge + new Vector2(-U(3.5f), 0), badge + new Vector2(U(3.5f), 0), new Color4(1, 1, 1, 1), U(1.8f));
        AddHit(new RectangleF(badge.X - U(11f), badge.Y - U(11f), U(22f), U(22f)), () => RemoveQuickTile(id));
    }

    private void DrawPager(RectangleF r, int pages, int current)
    {
        if (pages <= 1) return;
        var gap = U(13f);
        var y = r.Bottom - U(12f);
        var x0 = r.X + r.Width / 2f - gap * (pages - 1) / 2f;
        if (current > 0) GlyphButton(new Vector2(x0 - U(24f), y), U(9.5f), L.Rtl ? "" : "", () => GoToQuickPage(current - 1));
        if (current < pages - 1) GlyphButton(new Vector2(x0 + gap * (pages - 1) + U(24f), y), U(9.5f), L.Rtl ? "" : "", () => GoToQuickPage(current + 1));
        for (var i = 0; i < pages; i++)
        {
            var c = new Vector2(x0 + i * gap, y);
            var page = i;
            _kit.Circle(c, U(i == current ? 3.4f : 2.7f), Fg.WithA(i == current ? 0.92f : 0.28f));
            AddHit(new RectangleF(c.X - gap / 2f, c.Y - U(10f), gap, U(20f)), () => GoToQuickPage(page));
        }
    }

    private void DrawAddSheet(RectangleF r)
    {
        var tray = QuickTray();
        var g = _qGeom;
        if (tray.Count == 0)
        {
            _kit.Text(L.T("Everything is already on the grid"), r.X + r.Width / 2f, g.Y + g.H / 2f - U(9f), U(13f), FontWeight.Medium, Fg2, TextAlign.Center);
            return;
        }
        var scroll = _qAddScroll.Value;
        var settled = MathF.Abs(scroll - _qAddPage * g.Pitch) < U(2f);
        var viewport = new RectangleF(r.X, g.Y - U(10f), r.Width, g.H + U(20f));
        _kit.PushClip(viewport, 0f);
        for (var i = 0; i < tray.Count; i++)
        {
            var action = tray[i];
            var slot = new QuickTile { P = i / QuickTrayPerPage, R = i % QuickTrayPerPage / QuickGrid.Cols, C = i % QuickGrid.Cols };
            var rect = LayoutRect(slot);
            rect.Offset(g.X - scroll, g.Y);
            if (rect.Right < viewport.X || rect.X > viewport.Right) continue;
            var tint = DrawKit.C(ActionCatalog.Tint(action));
            TileSurface(rect, tint, false, IsHover(rect));
            var badge = U(16.5f);
            Badge(new Vector2(rect.X + U(11f) + badge, rect.Y + U(11f) + badge), badge, action.Glyph, tint, false);
            TileText(L.T(action.Label), rect.X + U(11f), rect.Bottom - U(27f), rect.Width - U(18f), 12f, FontWeight.SemiBold, Fg);
            var plus = new Vector2(rect.Right - U(16f), rect.Y + U(16f));
            _kit.Circle(plus, U(8.5f), Accent);
            _kit.Line(plus + new Vector2(-U(3.5f), 0), plus + new Vector2(U(3.5f), 0), new Color4(1, 1, 1, 1), U(1.6f));
            _kit.Line(plus + new Vector2(0, -U(3.5f)), plus + new Vector2(0, U(3.5f)), new Color4(1, 1, 1, 1), U(1.6f));
            if (settled && slot.P == _qAddPage) AddHit(rect, () => AddQuickTile(action));
        }
        _kit.PopLayer();
        DrawPager(r, TrayPages(tray.Count), _qAddPage);
    }

    private void Handle(Vector2 center, string id, string mode, bool vertical, RectangleF viewport)
    {
        var inside = new RectangleF(viewport.X - U(20f), viewport.Y, viewport.Width + U(40f), viewport.Height);
        if (!inside.Contains(center.X, center.Y)) return;
        var pill = vertical ? new RectangleF(center.X - U(2.5f), center.Y - U(10f), U(5f), U(20f)) : new RectangleF(center.X - U(10f), center.Y - U(2.5f), U(20f), U(5f));
        _kit.Fill(pill, U(2.5f), new Color4(1, 1, 1, 0.95f));
        var hit = mode switch
        {
            "e" => new RectangleF(center.X - U(20f), center.Y - U(14f), U(23f), U(28f)),
            "w" => new RectangleF(center.X - U(3f), center.Y - U(14f), U(23f), U(28f)),
            "n" => new RectangleF(center.X - U(14f), center.Y - U(3f), U(28f), U(23f)),
            _ => new RectangleF(center.X - U(14f), center.Y - U(20f), U(28f), U(23f)),
        };
        hit = RectangleF.Intersect(hit, inside);
        if (hit.Width > 0 && hit.Height > 0) AddHit(hit, tag: new QuickGesture(id, mode), hand: true);
    }
}
