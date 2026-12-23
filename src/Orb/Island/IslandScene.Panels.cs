using System.Drawing;
using System.Globalization;
using System.Numerics;
using Orb.Animation;
using Orb.Core;
using Orb.Rendering;
using Orb.Services;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace Orb.Island;

internal sealed partial class IslandScene
{
    private const string TimerActivityId = "orb-timer";
    private const int ShelfPerPage = 5;
    private const int ClipRows = 5;
    private const int CalendarRows = 4;

    private Panel _panel;
    private DateTime _holdUntil;
    private DateTime _openedAt;
    private bool _dropActive;
    private int _dropCount;
    private int _shelfPage;
    private int _clipScroll;
    private bool _pendingFrame;
    private int _lastTimerSecond = -1;
    private ShelfItem? _dragCandidate;
    private Vector2 _dragOrigin;
    private readonly TimerEngine _timer = new();
    private readonly Dictionary<string, ID2D1Bitmap1> _thumbBitmaps = [];
    private readonly float[] _histDown = new float[SystemStats.HistoryLength];
    private readonly float[] _histUp = new float[SystemStats.HistoryLength];
    private readonly float[] _histCpu = new float[SystemStats.HistoryLength];

    public ShelfStore? Shelf { get; set; }
    public ThumbnailCache? Thumbs { get; set; }
    public ClipboardHistory? Clipboard { get; set; }
    public SystemStats? Stats { get; set; }
    public CalendarService? Calendar { get; set; }
    public Func<string, bool?>? QuickState { get; set; }
    public Action<string>? RunAction { get; set; }
    public Action<IReadOnlyList<ShelfItem>>? DragOutRequested { get; set; }
    public Action<Notice>? ActivateNotice { get; set; }
    public Action<Activity>? ActivateActivity { get; set; }
    public Action<string, OrbColor?>? Effect { get; set; }
    public Action<TimerKind>? TimerFinished { get; set; }

    public TimerEngine Timer => _timer;

    public bool HiddenBySystem => _hiddenBySystem;

    public OrbColor CurrentAccent => _accent;

    public RectangleF IslandShape => _kit.Map(ShapeRect);

    public bool WantsStats => _view == ViewKind.Idle && (IdleShows(IdleContent.NetworkSpeed) || IdleShows(IdleContent.System)) || _view is ViewKind.Stats or ViewKind.Quick;

    public Panel ActivePanel => _expanded ? _panel : Panel.None;

    public bool DropActive => _dropActive;

    public void RequestFrame() => _pendingFrame = true;

    public void OpenPanel(Panel panel, DateTime now)
    {
        if (panel == Panel.None)
        {
            _panel = Panel.None;
            _expanded = false;
            EndSearch();
            return;
        }
        if (panel == Panel.Shelf && !_settings.Shelf.Enabled) return;
        if (panel == Panel.Clipboard && !_settings.Clipboard.Enabled) return;
        if (panel == Panel.Quick && !_settings.QuickActions.Enabled) return;
        if (panel == Panel.Notices) DropNotices(n => n.Entry is not null);
        _panel = panel;
        _expanded = true;
        _devicesOpen = false;
        _peekUntil = now;
        _openedAt = now;
        _holdUntil = now.AddSeconds(_hovered ? 2 : 5);
        _clipScroll = 0;
        _shelfPage = 0;
        _noticeScroll = 0;
        _mixerScroll = 0;
        _nextMixer = now;
        _picked.Clear();
        if (panel != Panel.Clipboard) EndSearch();
    }

    public void TogglePanel(Panel panel, DateTime now)
    {
        if (_expanded && _panel == panel) OpenPanel(Panel.None, now);
        else OpenPanel(panel, now);
    }

    public void ToggleExpanded(DateTime now)
    {
        if (_expanded) OpenPanel(Panel.None, now);
        else
        {
            Expand(now);
            _holdUntil = now.AddSeconds(5);
        }
    }

    public bool DropEnter(int count)
    {
        if (!_settings.Shelf.Enabled) return false;
        _dropActive = true;
        _dropCount = count;
        if (_settings.Shelf.OpenOnDrag)
        {
            _panel = Panel.Shelf;
            _expanded = true;
            _holdUntil = DateTime.UtcNow.AddSeconds(2);
        }
        _pendingFrame = true;
        return true;
    }

    public void DropLeave()
    {
        _dropActive = false;
        _pendingFrame = true;
    }

    public void DropFinished(int added)
    {
        _dropActive = false;
        _panel = Panel.Shelf;
        _expanded = true;
        _shelfPage = 0;
        _holdUntil = DateTime.UtcNow.AddSeconds(3);
        _pendingFrame = true;
        if (added > 0) Effect?.Invoke("drop", null);
    }

    public void StartTimer(TimerKind kind, TimeSpan total, string label)
    {
        var now = DateTime.UtcNow;
        _timerExtended = false;
        if (kind != TimerKind.Focus || !_timer.Active) _focusMissed = 0;
        _timer.Start(kind, total, label, now);
        _lastTimerSecond = -1;
        SyncTimerActivity(now);
        if (FocusQuiet) DropNotices(n => n.Entry is not null);
        _pendingFrame = true;
    }

    public void StopTimer()
    {
        var focus = _timer is { Active: true, Kind: TimerKind.Focus };
        _timer.Stop();
        RemoveActivity(TimerActivityId);
        if (focus && _focusMissed > 0)
        {
            PostNotice(new Notice { App = L.T("Timer"), Title = MissedText(), DurationMs = 5500, Color = TimerColor, Click = OpenHistory });
            _focusMissed = 0;
        }
        _pendingFrame = true;
    }

    public void PauseResumeTimer()
    {
        var now = DateTime.UtcNow;
        if (_timer.Paused) _timer.Resume(now);
        else _timer.Pause(now);
        _lastTimerSecond = -1;
        SyncTimerActivity(now);
        _pendingFrame = true;
    }

    public void StartFocus()
    {
        var t = _settings.Timers;
        StartTimer(TimerKind.Focus, TimeSpan.FromMinutes(Math.Max(1, t.FocusMinutes)), L.T("Focus"));
    }

    private static string TimerText(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        var total = (int)Math.Ceiling(t.TotalSeconds);
        return total >= 3600
            ? $"{total / 3600}:{total / 60 % 60:00}:{total % 60:00}"
            : $"{total / 60}:{total % 60:00}";
    }

    private static string StopwatchText(TimeSpan t)
    {
        var total = (int)Math.Floor(t.TotalSeconds);
        return total >= 3600
            ? $"{total / 3600}:{total / 60 % 60:00}:{total % 60:00}"
            : $"{total / 60}:{total % 60:00}";
    }

    private void SyncTimerActivity(DateTime now)
    {
        if (!_timer.Active) return;
        var second = _timer.IsStopwatch ? (int)_timer.Elapsed(now).TotalSeconds : (int)Math.Ceiling(_timer.Remaining(now).TotalSeconds);
        if (second == _lastTimerSecond && _activities.Any(a => a.Id == TimerActivityId)) return;
        _lastTimerSecond = second;
        var text = _timer.IsStopwatch ? StopwatchText(_timer.Elapsed(now)) : TimerText(_timer.Remaining(now));
        var label = _timer.Paused ? $"{_timer.Label} · {L.T("Paused")}" : _timer.Label;
        var a = _activities.FirstOrDefault(x => x.Id == TimerActivityId);
        if (a is null)
        {
            a = new Activity { Id = TimerActivityId, Source = L.T("Timer"), Icon = "timer" };
            _activities.Add(a);
        }
        a.Title = text;
        a.Subtitle = label;
        a.Progress = _timer.IsStopwatch ? null : _timer.Fraction(now);
        a.State = "running";
        a.Updated = now;
        a.DismissAt = null;
        _pendingFrame = true;
    }

    private void TickTimer(DateTime now)
    {
        if (!_timer.Active) return;
        var kind = _timer.Kind;
        var total = _timer.Total;
        var label = _timer.Label;
        if (_timer.Tick(now))
        {
            RemoveActivity(TimerActivityId);
            var title = kind switch
            {
                TimerKind.Focus => "Focus session complete",
                TimerKind.ShortBreak or TimerKind.LongBreak => "Break is over",
                _ => "Timer finished",
            };
            var missed = kind == TimerKind.Focus && _focusMissed > 0;
            var notice = new Notice { App = L.T("Timer"), Title = L.T(title), Body = missed ? MissedText() : label, DurationMs = 12000, Color = TimerColor, Click = missed ? OpenHistory : null };
            if (kind is TimerKind.ShortBreak or TimerKind.LongBreak) notice.Actions.Add((L.T("Start focus"), StartFocus));
            notice.Actions.Add((L.T("+5 min"), () =>
            {
                StartTimer(kind, TimeSpan.FromMinutes(5), label);
                _timerExtended = true;
            }));
            if (kind is TimerKind.Countdown or TimerKind.Focus) notice.Actions.Add((L.T("Restart"), () => StartTimer(kind, total, label)));
            PostNotice(notice);
            _focusMissed = 0;
            var counted = kind == TimerKind.Focus && !_timerExtended;
            Effect?.Invoke("timer", null);
            TimerFinished?.Invoke(kind);
            if (_settings.Timers.AutoStartBreak && kind == TimerKind.Focus)
            {
                if (counted) _timer.FocusDone++;
                var longBreak = _timer.FocusDone % 4 == 0;
                StartTimer(longBreak ? TimerKind.LongBreak : TimerKind.ShortBreak,
                    TimeSpan.FromMinutes(Math.Max(1, longBreak ? _settings.Timers.LongBreakMinutes : _settings.Timers.ShortBreakMinutes)),
                    L.T(longBreak ? "Long break" : "Break"));
            }
            else if (counted)
            {
                _timer.FocusDone++;
            }
            return;
        }
        SyncTimerActivity(now);
    }

    private static readonly OrbColor TimerColor = new(1f, 0.62f, 0.04f);

    private string MissedText() => L.N(_focusMissed, "{0} notification while you focused", "{0} notifications while you focused");

    private bool IsHover(RectangleF r) => _hoverRegion is not null && _hoverRegion.Bounds == _kit.Logical(r);

    private void Chip(RectangleF r, string text, Action click, bool accent = false)
    {
        var hover = IsHover(r);
        var fill = accent ? Accent.WithA(hover ? 1f : 0.88f) : hover ? Ctl.WithA(MathF.Min(1f, Ctl.A * 1.9f)) : Ctl;
        _kit.Fill(r, r.Height / 2f, fill);
        _kit.Text(text, r.X + r.Width / 2f, r.Y + (r.Height - U(13f) * 1.3f) / 2f, U(12f), FontWeight.SemiBold, accent ? new Color4(1, 1, 1, 1) : Fg, TextAlign.Center);
        AddHit(r, click);
    }

    private void GlyphButton(Vector2 center, float size, string glyph, Action click, Color4? color = null)
    {
        var hit = new RectangleF(center.X - size * 1.1f, center.Y - size * 1.1f, size * 2.2f, size * 2.2f);
        if (IsHover(hit)) _kit.Circle(center, size * 1.05f, Ctl);
        _kit.Glyph(glyph, center, size, color ?? Fg2);
        AddHit(hit, click);
    }

    private void PanelHeader(RectangleF r, string title, string? detail = null)
    {
        var pad = U(18f);
        var w = _kit.Text(title, r.X + pad, r.Y + U(13f), U(15f), FontWeight.SemiBold, Fg);
        if (!string.IsNullOrEmpty(detail)) _kit.Text(detail, r.X + pad + w + U(8), r.Y + U(16f), U(12f), FontWeight.Medium, Tertiary);
    }

    private void Dots(RectangleF r, int pages, int current, Action<int> set)
    {
        if (pages <= 1) return;
        var gap = U(12f);
        var x0 = r.X + r.Width / 2f - gap * (pages - 1) / 2f;
        var y = r.Bottom - U(10f);
        for (var i = 0; i < pages; i++)
        {
            var c = new Vector2(x0 + i * gap, y);
            _kit.Circle(c, U(2.6f), i == current ? Fg.WithA(0.9f) : Fg.WithA(0.28f));
            var index = i;
            AddHit(new RectangleF(c.X - U(6), c.Y - U(8), U(12), U(16)), () => set(index));
        }
    }

    public const float RailH = 60f;
    private const float ShortcutH = 34f;
    private const float ShortcutTallH = 48f;
    private const float ShortcutPad = 16f;

    private SizeF PanelSize(ViewKind kind)
    {
        var size = PanelSizeCore(kind);
        return new SizeF(size.Width, size.Height + RailH);
    }

    private bool HasRail(ViewKind kind) => kind switch
    {
        ViewKind.MediaExpanded or ViewKind.Glance => _settings.Behavior.HoverView != HoverView.Overview,
        ViewKind.Quick or ViewKind.Shelf or ViewKind.Clipboard or ViewKind.Timer or ViewKind.Calendar or ViewKind.Stats or ViewKind.Notices or ViewKind.Mixer or ViewKind.Rail => true,
        _ => false,
    };

    private static int RailIndex(ViewKind kind) => kind switch
    {
        ViewKind.MediaExpanded or ViewKind.Glance => 0,
        ViewKind.Quick or ViewKind.Calendar or ViewKind.Stats or ViewKind.Mixer => 1,
        ViewKind.Shelf => 2,
        ViewKind.Clipboard => 3,
        ViewKind.Timer => 4,
        ViewKind.Notices => 5,
        _ => -1,
    };

    private static int PanelOrder(ViewKind kind) => kind switch
    {
        ViewKind.MediaExpanded or ViewKind.Glance => 0,
        ViewKind.Quick => 1,
        ViewKind.Shelf => 2,
        ViewKind.Clipboard => 3,
        ViewKind.Timer => 4,
        ViewKind.Calendar => 5,
        ViewKind.Stats => 6,
        ViewKind.Mixer => 7,
        ViewKind.Notices => 8,
        _ => -1,
    };

    private List<(int Index, string Glyph)> RailItems()
    {
        var items = new List<(int, string)> { (0, MediaVisible(CurrentMedia) ? "\uE8D6" : "\uE80F") };
        if (_settings.QuickActions.Enabled) items.Add((1, "\uF0E2"));
        if (_settings.Shelf.Enabled) items.Add((2, "\uE8B7"));
        if (_settings.Clipboard.Enabled) items.Add((3, "\uE77F"));
        items.Add((4, "\uE916"));
        if (_settings.Notifications.Enabled || History.Items.Count > 0) items.Add((5, "\uEA8F"));
        return items;
    }

    private int RailSlot(ViewKind kind) => RailItems().FindIndex(i => i.Index == RailIndex(kind));

    private static string RailName(int index) => L.T(index switch
    {
        1 => "Actions",
        2 => "Shelf",
        3 => "Clipboard",
        4 => "Timer",
        5 => "Alerts",
        _ => "",
    });

    private bool RailDot(int index) => index == 2 && (Shelf?.Items.Count ?? 0) > 0 || index == 5 && History.Unseen > 0;

    private void DrawShortcuts(RectangleF r, float pad, bool labels)
    {
        var items = RailItems().Where(i => i.Index > 0).ToList();
        var gap = U(8f);
        var height = U(labels ? ShortcutTallH : ShortcutH);
        var width = (r.Width - pad * 2f - gap * (items.Count - 1)) / items.Count;
        var top = r.Bottom - U(ShortcutPad) - height;
        for (var i = 0; i < items.Count; i++)
        {
            var (index, glyph) = items[i];
            var tile = new RectangleF(r.X + pad + i * (width + gap), top, width, height);
            var hover = IsHover(tile);
            _kit.Fill(tile, U(labels ? 14f : 12f), hover ? Ctl.WithA(MathF.Min(1f, Ctl.A * 1.8f)) : Ctl.WithA(Ctl.A * 0.7f));
            var c = new Vector2(tile.X + tile.Width / 2f, labels ? tile.Y + U(17f) : tile.Y + tile.Height / 2f);
            _kit.Glyph(glyph, c, U(15f), hover ? Fg : Fg2);
            if (labels) _kit.Text(RailName(index), c.X, tile.Y + U(28f), U(10.5f), FontWeight.Medium, hover ? Fg : Fg2, TextAlign.Center);
            if (RailDot(index)) _kit.Circle(c + new Vector2(U(10f), -U(7f)), U(3f), Accent);
            AddHit(tile, () => OpenRailItem(index));
        }
    }

    private void OpenRailItem(int index)
    {
        var now = DateTime.UtcNow;
        switch (index)
        {
            case 0:
                OpenOverview(now);
                break;
            case 1:
                OpenPanel(Panel.Quick, now);
                break;
            case 2:
                OpenPanel(Panel.Shelf, now);
                break;
            case 3:
                OpenPanel(Panel.Clipboard, now);
                break;
            case 4:
                OpenPanel(Panel.Timer, now);
                break;
            case 5:
                OpenPanel(Panel.Notices, now);
                break;
        }
    }

    private void DrawRail(RectangleF shape, bool showPill)
    {
        var items = RailItems();
        var n = items.Count;
        var itemW = U(n > 5 ? 48f : 56f);
        var itemH = U(40f);
        var gap = U(n > 5 ? 5f : 8f);
        var pad = U(4f);
        var totalW = n * itemW + (n - 1) * gap + pad * 2f;
        var x0 = shape.X + (shape.Width - totalW) / 2f;
        var y0 = shape.Bottom - U(RailH) + U(6f);
        var box = new RectangleF(x0, y0, totalW, itemH + pad * 2f);
        _kit.Fill(box, box.Height / 2.2f, Ctl.WithA(Ctl.A * 0.6f));
        var pitch = itemW + gap;
        if (showPill && RailIndex(_view) >= 0)
        {
            _kit.Fill(new RectangleF(x0 + pad + _railPos.Value * pitch, y0 + pad, itemW, itemH), U(18f), Fg.WithA(0.16f));
        }
        var live = HasRail(_view) && _railA.Value > 0.5f;
        for (var i = 0; i < n; i++)
        {
            var item = new RectangleF(x0 + pad + i * pitch, y0 + pad, itemW, itemH);
            var (index, glyph) = items[i];
            var active = showPill && index == RailIndex(_view);
            var hover = live && IsHover(item);
            if (hover && !active) _kit.Fill(item, U(18f), Fg.WithA(0.08f));
            if (index == 2)
            {
                _railShelf = item;
                if (_clipDrag is not null) _kit.Fill(item, U(18f), Accent.WithA(OverShelfTarget(_cursor.X, _cursor.Y) ? 0.75f : 0.3f));
            }
            var c = new Vector2(item.X + item.Width / 2f, item.Y + item.Height / 2f);
            _kit.Glyph(glyph, c, U(18f), active || hover ? Fg : Fg2);
            if (RailDot(index)) _kit.Circle(new Vector2(item.Right - U(15f), item.Y + U(9f)), U(3.6f), Accent);
            if (live)
            {
                AddHit(item, () => OpenRailItem(index));
            }
        }
    }

    private SizeF PanelSizeCore(ViewKind kind)
    {
        var w = _settings.Appearance.ExpandedWidth;
        switch (kind)
        {
            case ViewKind.Quick:
            {
                return new SizeF(w, QuickTop + QuickGrid.Rows * QuickTileH + (QuickGrid.Rows - 1) * QuickGap + QuickFooter);
            }
            case ViewKind.Shelf:
                return new SizeF(w, 184f);
            case ViewKind.Timer:
                return new SizeF(w, 178f);
            case ViewKind.Stats:
                return new SizeF(w, 196f);
            case ViewKind.Calendar:
            {
                var rows = Math.Clamp(Calendar?.Upcoming().Count ?? 0, 1, CalendarRows);
                return new SizeF(w, 58f + rows * 42f + 12f);
            }
            case ViewKind.Notices:
                return new SizeF(w, 46f + Math.Clamp(NoticeList().Count, History.Items.Count == 0 ? 1 : 2, NoticeRows) * NoticeRowH + 12f);
            case ViewKind.Mixer:
                return new SizeF(w, 46f + Math.Clamp(_audio.Apps.Count, 1, MixerRows) * MixerRowH + 8f);
            case ViewKind.Clipboard:
            {
                var rows = Math.Clamp(Clipboard?.Items.Count ?? 0, 1, ClipRows);
                return new SizeF(w, 58f + rows * 38f + 12f);
            }
        }
        return new SizeF(w, 120f);
    }

    private ViewKind PanelView() => _panel switch
    {
        Panel.Quick => ViewKind.Quick,
        Panel.Shelf => ViewKind.Shelf,
        Panel.Timer => ViewKind.Timer,
        Panel.Stats => ViewKind.Stats,
        Panel.Clipboard => ViewKind.Clipboard,
        Panel.Calendar => ViewKind.Calendar,
        Panel.Notices => ViewKind.Notices,
        Panel.Mixer => ViewKind.Mixer,
        _ => ViewKind.None,
    };

    private ID2D1Bitmap1? ThumbBitmap(string path)
    {
        if (_thumbBitmaps.TryGetValue(path, out var bitmap)) return bitmap;
        var data = Thumbs?.Get(path);
        if (data is not { } t) return null;
        if (_thumbBitmaps.Count > 80)
        {
            foreach (var b in _thumbBitmaps.Values) b.Dispose();
            _thumbBitmaps.Clear();
        }
        unsafe
        {
            fixed (byte* p = t.Pixels)
            {
                var props = new BitmapProperties1(new Vortice.DCommon.PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96, BitmapOptions.None);
                bitmap = _kit.Dc.CreateBitmap(new Vortice.Mathematics.SizeI(t.Width, t.Height), (nint)p, (uint)(t.Width * 4), props);
            }
        }
        _thumbBitmaps[path] = bitmap;
        return bitmap;
    }

    private sealed record ShelfActionTag(ShelfItem Item);

    private const int HoldClearMs = 900;
    private readonly List<(ShelfItem Item, int Index)> _undoItems = [];
    private string _undoText = "";
    private DateTime _undoUntil;
    private DateTime? _holdClearStart;
    private bool _bubbleIsActivity;

    private bool UndoActive => _undoItems.Count > 0 && DateTime.UtcNow < _undoUntil;

    private bool ShelfSatelliteVisible() =>
        _settings.Shelf.Enabled && (Shelf?.Items.Count ?? 0) > 0 && _view is ViewKind.Idle or ViewKind.Rail or ViewKind.MediaCompact or ViewKind.MediaPeek or ViewKind.ActivityCompact or ViewKind.Glance or ViewKind.MediaExpanded && !_bubbleIsActivity;

    public void RemoveWithUndo(ShelfItem item)
    {
        RemoveWithUndo([item]);
    }

    private void RemoveWithUndo(IReadOnlyCollection<ShelfItem> items)
    {
        if (Shelf?.Remove(items) is not { Count: > 0 } removed) return;
        _picked.Clear();
        _undoItems.Clear();
        _undoItems.AddRange(removed);
        _undoText = removed.Count == 1 ? L.F("Removed {0}", removed[0].Item.Name) : L.N(removed.Count, "Removed {0} file", "Removed {0} files");
        _undoUntil = DateTime.UtcNow.AddSeconds(5);
        _pendingFrame = true;
    }

    public void ClearWithUndo()
    {
        if (Shelf is null || Shelf.Items.All(i => i.Pinned)) return;
        var all = Shelf.Items.Select((item, index) => (item, index)).Where(x => !x.item.Pinned).ToList();
        _picked.Clear();
        Shelf.Clear();
        _undoItems.Clear();
        _undoItems.AddRange(all);
        _undoText = L.T("Shelf cleared");
        _undoUntil = DateTime.UtcNow.AddSeconds(6);
        _pendingFrame = true;
    }

    private void Undo()
    {
        if (_undoItems.Count == 0 || Shelf is null) return;
        Shelf.Restore(_undoItems);
        _undoItems.Clear();
        _undoUntil = default;
        _pendingFrame = true;
    }

    private void TickShelf(DateTime now)
    {
        if (_undoItems.Count > 0 && now >= _undoUntil)
        {
            _undoItems.Clear();
            _pendingFrame = true;
        }
        if (_holdClearStart is { } start && (now - start).TotalMilliseconds >= HoldClearMs)
        {
            _holdClearStart = null;
            _swallowUp = true;
            ClearWithUndo();
        }
    }

    private void DrawShelfSatellite(Vector2 c, float radius)
    {
        _kit.Glyph("\uE8B7", c, radius * 0.9f, Fg);
        var count = Shelf?.Items.Count ?? 0;
        var badge = new Vector2(c.X + radius * 0.62f, c.Y - radius * 0.62f);
        var text = count > 99 ? "99+" : count.ToString(CultureInfo.InvariantCulture);
        var bw = MathF.Max(U(15f), _kit.TextWidth(text, U(9.5f), FontWeight.SemiBold) + U(8f));
        var bar = new RectangleF(badge.X - bw / 2f, badge.Y - U(7.5f), bw, U(15f));
        _kit.Fill(bar, U(7.5f), Accent);
        _kit.Text(text, badge.X, badge.Y - U(6.4f), U(9.5f), FontWeight.SemiBold, new Color4(0.02f, 0.1f, 0.08f, 1f), TextAlign.Center);
    }

    private void HoldClear(RectangleF rect)
    {
        var hover = IsHover(rect) || _holdClearStart is not null;
        _kit.Fill(rect, rect.Height / 2f, hover ? Ctl.WithA(MathF.Min(1f, Ctl.A * 1.8f)) : Ctl);
        if (_holdClearStart is { } start)
        {
            var progress = Math.Clamp((float)(DateTime.UtcNow - start).TotalMilliseconds / HoldClearMs, 0f, 1f);
            _kit.PushClip(rect, rect.Height / 2f);
            _kit.Fill(new RectangleF(rect.X, rect.Y, rect.Width * progress, rect.Height), 0f, new Color4(1f, 0.37f, 0.34f, 0.78f));
            _kit.PopLayer();
            _marqueeActive = true;
        }
        _kit.Text(L.T(_holdClearStart is null ? "Hold to clear" : "Keep holding"), rect.X + rect.Width / 2f, rect.Y + (rect.Height - U(11.5f) * 1.3f) / 2f, U(11.5f), FontWeight.SemiBold, Fg, TextAlign.Center);
        AddHit(rect, tag: "holdclear");
    }

    private void DrawShelf(RectangleF r)
    {
        var items = Shelf?.Items ?? [];
        _picked.RemoveWhere(p => !items.Contains(p));
        var noted = _shelfNoteUntil > DateTime.UtcNow;
        PanelHeader(r, L.T("Shelf"), noted ? _shelfNote : _picked.Count > 0 ? L.F("{0} selected", _picked.Count) : items.Count > 0 ? $"{items.Count}" : null);
        var pad = U(16f);
        var area = new RectangleF(r.X + pad, r.Y + U(46f), r.Width - pad * 2f, r.Height - U(46f) - U(12f));
        if (UndoActive)
        {
            var bar = new RectangleF(r.X + pad + U(86f), r.Y + U(9f), r.Width - pad * 2f - U(86f), U(30f));
            _kit.Fill(bar, bar.Height / 2f, Ctl.WithA(MathF.Min(1f, Ctl.A * 2f)));
            _kit.TextClipped(_undoText, new RectangleF(bar.X + U(14f), bar.Y, bar.Width - U(90f), bar.Height), U(12.5f), FontWeight.Medium, Fg, 0, U(8));
            Chip(new RectangleF(bar.Right - U(66f), bar.Y + U(3f), U(60f), U(24f)), L.T("Undo"), Undo, accent: true);
            var life = (float)((_undoUntil - DateTime.UtcNow).TotalSeconds / 5.0);
            _kit.Fill(new RectangleF(bar.X + U(14f), bar.Bottom - U(2.5f), (bar.Width - U(28f)) * Math.Clamp(life, 0f, 1f), U(1.5f)), U(0.75f), Accent.WithA(0.7f));
            _marqueeActive = true;
        }
        else if (items.Count > 0 && !_dropActive)
        {
            DrawShelfTools(r, pad, items, noted);
        }

        if (_dropActive)
        {
            var glow = 0.55f + 0.25f * MathF.Sin(_time * 5f);
            _kit.Fill(area, U(18f), Accent.WithA(0.14f));
            _kit.Stroke(area, U(18f), Accent.WithA(glow), U(2f));
            _kit.Glyph("\uE896", new Vector2(area.X + area.Width / 2f, area.Y + area.Height / 2f - U(14f)), U(26f), Accent);
            _kit.Text(L.N(Math.Max(1, _dropCount), "Drop to add to shelf", "Drop to add {0} items"), area.X + area.Width / 2f, area.Y + area.Height / 2f + U(8f), U(13.5f), FontWeight.SemiBold, Fg, TextAlign.Center);
            _marqueeActive = true;
            return;
        }

        if (items.Count == 0)
        {
            _kit.Fill(area, U(18f), Ctl.WithA(Ctl.A * 0.55f));
            _kit.Glyph("\uE8B7", new Vector2(area.X + area.Width / 2f, area.Y + area.Height / 2f - U(16f)), U(24f), Fg2);
            _kit.Text(L.T("Drop files here"), area.X + area.Width / 2f, area.Y + area.Height / 2f + U(2f), U(13.5f), FontWeight.SemiBold, Fg, TextAlign.Center);
            _kit.Text(L.T("They stay put until you drag them out"), area.X + area.Width / 2f, area.Y + area.Height / 2f + U(22f), U(11.5f), FontWeight.Regular, Fg2, TextAlign.Center);
            return;
        }

        var pages = (int)Math.Ceiling(items.Count / (double)ShelfPerPage);
        _shelfPage = Math.Clamp(_shelfPage, 0, pages - 1);
        var gap = U(8f);
        var tileW = (area.Width - gap * (ShelfPerPage - 1)) / ShelfPerPage;
        var tileH = area.Height - (pages > 1 ? U(10f) : 0f);
        for (var i = 0; i < ShelfPerPage; i++)
        {
            var index = _shelfPage * ShelfPerPage + i;
            if (index >= items.Count) break;
            var item = items[index];
            var rect = new RectangleF(area.X + i * (tileW + gap), area.Y, tileW, tileH);
            var hover = _hoverRegion?.Tag is ShelfItem over && over == item || _hoverRegion?.Tag is ShelfActionTag hovered && hovered.Item == item;
            var exists = item.Exists;
            var picked = _picked.Contains(item);
            if (picked) _kit.Fill(rect, U(14f), Accent.WithA(0.26f));
            else if (hover) _kit.Fill(rect, U(14f), Ctl.WithA(Ctl.A * 0.7f));
            var thumbSize = U(52f);
            var thumb = new RectangleF(rect.X + (rect.Width - thumbSize) / 2f, rect.Y + U(8f), thumbSize, thumbSize);
            var bitmap = ThumbBitmap(item.Path);
            if (bitmap is not null) _kit.Image(bitmap, thumb, U(8f), exists ? 1f : 0.35f);
            else
            {
                _kit.Fill(thumb, U(10f), Ctl);
                _kit.Glyph("\uE8A5", new Vector2(thumb.X + thumb.Width / 2f, thumb.Y + thumb.Height / 2f), U(22f), Fg2);
            }
            _kit.Text(FitName(item.Name, rect.Width - U(8), U(10.5f)), rect.X + rect.Width / 2f, rect.Y + U(65f), U(10.5f), FontWeight.Medium, exists ? Fg : Fg2.WithA(0.5f), TextAlign.Center);
            AddHit(rect, () =>
            {
                if (_picked.Count > 0 || PickKeyDown?.Invoke() == true) TogglePicked(item);
                else ShelfStore.Open(item);
            }, tag: item);
            DrawShelfMarks(rect, item, hover, picked);
            if (hover)
            {
                var inset = U(6f);
                var y = rect.Y + U(85f);
                var actionW = (rect.Width - inset * 2f - U(4f)) / 2f;
                var reveal = new RectangleF(rect.X + inset, y, actionW, U(25f));
                var remove = new RectangleF(reveal.Right + U(4f), y, actionW, U(25f));
                var revealHover = IsHover(reveal);
                var removeHover = IsHover(remove);
                _kit.Fill(reveal, U(9f), revealHover ? Fg.WithA(0.22f) : Fg.WithA(0.12f));
                _kit.Glyph("\uED25", new Vector2(reveal.X + reveal.Width / 2f, reveal.Y + reveal.Height / 2f), U(13f), Fg);
                _kit.Fill(remove, U(9f), removeHover ? new Color4(1f, 0.37f, 0.34f, 0.9f) : Fg.WithA(0.12f));
                _kit.Glyph("\uE74D", new Vector2(remove.X + remove.Width / 2f, remove.Y + remove.Height / 2f), U(13f), Fg);
                var tag = new ShelfActionTag(item);
                AddHit(reveal, () => ShelfStore.Reveal(item), tag: tag);
                AddHit(remove, () => RemoveWithUndo(item), tag: tag);
            }
        }
        Dots(r, pages, _shelfPage, p => _shelfPage = p);
    }

    private string FitName(string name, float width, float size)
    {
        if (_kit.TextWidth(name, size, FontWeight.Medium) <= width) return name;
        var ext = Path.GetExtension(name);
        var stem = Path.GetFileNameWithoutExtension(name);
        while (stem.Length > 1)
        {
            stem = stem[..^1];
            var candidate = stem + "…" + ext;
            if (_kit.TextWidth(candidate, size, FontWeight.Medium) <= width) return candidate;
        }
        return name;
    }

    private void DrawClipboard(RectangleF r)
    {
        var items = Clipboard?.Items ?? [];
        var pad = U(14f);
        if (_searching)
        {
            DrawSearch(new RectangleF(r.X + pad, r.Y + U(9f), r.Width - pad * 2f, U(30f)));
            items = Found(items);
        }
        else
        {
            PanelHeader(r, L.T("Clipboard"), items.Count > 0 ? $"{items.Count}" : null);
            if (items.Count > 0)
            {
                Chip(new RectangleF(r.Right - pad - U(56), r.Y + U(11), U(56), U(24)), L.T("Clear"), () => Clipboard?.Clear());
                GlyphButton(new Vector2(r.Right - pad - U(76), r.Y + U(23)), U(14f), "\uE721", BeginSearch, Fg);
            }
        }
        if (items.Count == 0)
        {
            var area = new RectangleF(r.X + pad, r.Y + U(46f), r.Width - pad * 2f, U(36f));
            _kit.Text(L.T(_searching ? "No matches" : _settings.Clipboard.Enabled ? "What you copy will show up here" : "Clipboard history is off"), area.X + area.Width / 2f, area.Y + U(8f), U(13f), FontWeight.Medium, Fg2, TextAlign.Center);
            return;
        }
        _clipScroll = Math.Clamp(_clipScroll, 0, Math.Max(0, items.Count - ClipRows));
        var y = r.Y + U(48f);
        for (var i = 0; i < ClipRows && _clipScroll + i < items.Count; i++)
        {
            var entry = items[_clipScroll + i];
            var row = new RectangleF(r.X + pad, y, r.Width - pad * 2f, U(34f));
            var hover = IsHover(row) || _hoverRegion is not null && row.Contains(_cursor.X, _cursor.Y);
            if (hover) _kit.Fill(row, U(11f), Ctl);
            var textRight = row.Right - (hover ? U(_settings.Shelf.Enabled ? 88f : 62f) : U(12f));
            if (entry.Pinned) _kit.Glyph("", new Vector2(row.X + U(16), row.Y + row.Height / 2f), U(11f), Accent);
            var x = row.X + (entry.Pinned ? U(30f) : U(14f));
            if (ClipBitmap(entry) is { } picture)
            {
                _kit.Image(picture, new RectangleF(x, row.Y + U(3f), U(46f), row.Height - U(6f)), U(6f));
                x += U(56f);
            }
            _kit.TextClipped(entry.Preview, new RectangleF(x, row.Y, textRight - x, row.Height), U(13f), FontWeight.Regular, Fg, 0, U(12));
            var paste = _settings.Clipboard.PasteOnClick;
            AddHit(row, () =>
            {
                OpenPanel(Panel.None, DateTime.UtcNow);
                Clipboard?.Use(entry, paste);
            }, tag: entry);
            if (hover)
            {
                var pin = new Vector2(row.Right - U(44), row.Y + row.Height / 2f);
                var del = new Vector2(row.Right - U(18), row.Y + row.Height / 2f);
                GlyphButton(pin, U(11f), entry.Pinned ? "" : "", () => Clipboard?.TogglePin(entry), entry.Pinned ? Accent : Fg2);
                GlyphButton(del, U(10f), "", () => Clipboard?.Remove(entry));
                if (_settings.Shelf.Enabled) GlyphButton(new Vector2(row.Right - U(70), row.Y + row.Height / 2f), U(12f), "\uE8B7", () => SendToShelf(entry));
            }
            y += U(38f);
        }
        if (items.Count > ClipRows)
        {
            var track = new RectangleF(r.Right - U(8), r.Y + U(48f), U(3f), ClipRows * U(38f) - U(4f));
            var h = track.Height * ClipRows / items.Count;
            var offset = (track.Height - h) * _clipScroll / Math.Max(1, items.Count - ClipRows);
            _kit.Fill(new RectangleF(track.X, track.Y + offset, track.Width, h), U(1.5f), Fg.WithA(0.3f));
        }
    }

    private static string UntilText(DateTime start, DateTime now)
    {
        var d = start - now;
        if (d <= TimeSpan.Zero) return L.T("now");
        if (d.TotalMinutes < 1) return L.T("in under a minute");
        if (d.TotalMinutes < 60) return L.F("in {0} min", (int)Math.Ceiling(d.TotalMinutes));
        if (d.TotalHours < 24) return L.F("in {0} h {1} min", (int)d.TotalHours, d.Minutes);
        return start.ToString("ddd", L.Culture);
    }

    public string NextEventText(bool always = false)
    {
        if (!_settings.Calendar.Enabled || !always && !_settings.Calendar.ShowInGlance || Calendar?.Next() is not { } e) return "";
        var now = DateTime.Now;
        return e.Start <= now ? $"{e.Title} · {L.T("now")}" : $"{e.Title} · {UntilText(e.Start, now)}";
    }

    private void DrawCalendar(RectangleF r)
    {
        var events = Calendar?.Upcoming() ?? [];
        PanelHeader(r, L.T("Calendar"));
        var pad = U(14f);
        if (events.Count == 0)
        {
            var message = !_settings.Calendar.Enabled ? L.T("Add a calendar link in Settings > Tools") : string.IsNullOrEmpty(Calendar?.Status) ? L.T("Nothing coming up") : Calendar.Status;
            _kit.Text(message, r.X + r.Width / 2f, r.Y + U(54f), U(13f), FontWeight.Medium, Fg2, TextAlign.Center);
            return;
        }
        var now = DateTime.Now;
        var y = r.Y + U(48f);
        foreach (var e in events.Take(CalendarRows))
        {
            var row = new RectangleF(r.X + pad, y, r.Width - pad * 2f, U(38f));
            var live = e.Start <= now;
            _kit.Fill(new RectangleF(row.X + U(4), row.Y + U(5), U(3.5f), row.Height - U(10)), U(1.75f), live ? new Color4(0.2f, 0.84f, 0.35f, 1f) : Accent);
            var trailing = row.Width - U(110);
            if (e.JoinUrl is { } link)
            {
                Chip(new RectangleF(row.Right - U(64), row.Y + U(7), U(58), U(24)), L.T("Join"), () => OpenLink?.Invoke(link), accent: live || e.Start - now < TimeSpan.FromMinutes(10));
                trailing -= U(66);
            }
            var time = e.AllDay ? L.T("All day") : e.Start.Date == now.Date ? e.Start.ToString("t", L.Culture) : e.Start.ToString("ddd", L.Culture) + " " + e.Start.ToString("t", L.Culture);
            _kit.TextClipped(e.Title, new RectangleF(row.X + U(16), row.Y + U(2), trailing, U(18)), U(13f), FontWeight.SemiBold, Fg, 0, U(10));
            var sub = string.IsNullOrEmpty(e.Location) ? time : $"{time} · {e.Location}";
            _kit.TextClipped(sub, new RectangleF(row.X + U(16), row.Y + U(20), trailing, U(16)), U(11.5f), FontWeight.Regular, Fg2, 0, U(10));
            _kit.Text(live ? L.T("now") : UntilText(e.Start, now), row.Right - U(e.JoinUrl is null ? 8 : 74), row.Y + U(10), U(11.5f), FontWeight.Medium, live ? new Color4(0.2f, 0.84f, 0.35f, 1f) : Tertiary, TextAlign.Right);
            y += U(42f);
        }
    }

    private void DrawTimer(RectangleF r)
    {
        var now = DateTime.UtcNow;
        PanelHeader(r, _timer.Active ? (_timer.IsStopwatch ? L.T("Stopwatch") : _timer.Label) : L.T("Timer"));
        var pad = U(18f);
        if (!_timer.Active)
        {
            var presets = _settings.Timers.Presets.Where(m => m > 0).Take(6).ToList();
            var gap = U(8f);
            var chipW = (r.Width - pad * 2f - gap * (presets.Count - 1)) / Math.Max(1, presets.Count);
            for (var i = 0; i < presets.Count; i++)
            {
                var minutes = presets[i];
                var rect = new RectangleF(r.X + pad + i * (chipW + gap), r.Y + U(52f), chipW, U(40f));
                var hover = IsHover(rect);
                _kit.Fill(rect, U(13f), hover ? Ctl.WithA(MathF.Min(1f, Ctl.A * 1.8f)) : Ctl);
                _kit.Text(minutes.ToString(CultureInfo.InvariantCulture), rect.X + rect.Width / 2f, rect.Y + U(5f), U(16f), FontWeight.SemiBold, Fg, TextAlign.Center);
                _kit.Text(L.N(minutes, "min", "min"), rect.X + rect.Width / 2f, rect.Y + U(23f), U(10f), FontWeight.Medium, Fg2, TextAlign.Center);
                AddHit(rect, () => StartTimer(TimerKind.Countdown, TimeSpan.FromMinutes(minutes), L.F("{0} min timer", minutes)));
            }
            var by = r.Y + U(108f);
            var half = (r.Width - pad * 2f - gap) / 2f;
            Chip(new RectangleF(r.X + pad, by, half, U(40f)), L.F("Focus · {0} min", _settings.Timers.FocusMinutes), StartFocus, accent: true);
            Chip(new RectangleF(r.X + pad + half + gap, by, half, U(40f)), L.T("Stopwatch"), () => StartTimer(TimerKind.Stopwatch, TimeSpan.Zero, L.T("Stopwatch")));
            return;
        }

        var text = _timer.IsStopwatch ? StopwatchText(_timer.Elapsed(now)) : TimerText(_timer.Remaining(now));
        _kit.Text(text, r.X + pad, r.Y + U(44f), U(44f), FontWeight.SemiBold, _timer.Paused ? Fg2 : Fg);
        _marqueeActive = !_timer.Paused;
        var ctrl = r.Y + U(70f);
        GlyphButton(new Vector2(r.Right - pad - U(70), ctrl), U(20f), _timer.Paused ? "" : "", PauseResumeTimer, Fg);
        GlyphButton(new Vector2(r.Right - pad - U(20), ctrl), U(18f), "", StopTimer, Fg2);
        if (!_timer.IsStopwatch)
        {
            var track = new RectangleF(r.X + pad, r.Y + U(122f), r.Width - pad * 2f, U(6f));
            _kit.Fill(track, U(3f), Ctl);
            var frac = _timer.Fraction(now);
            var color = _timer.Kind is TimerKind.ShortBreak or TimerKind.LongBreak ? new Color4(0.2f, 0.84f, 0.35f, 1f) : Accent;
            if (frac > 0) _kit.Fill(new RectangleF(track.X, track.Y, MathF.Max(U(6f), track.Width * frac), track.Height), U(3f), color);
            _kit.Text(L.F("of {0}", Clock(_timer.Total)) + (FocusQuiet ? $"  ·  {L.T("Notifications paused")}" : ""), track.X, track.Bottom + U(8f), U(11.5f), FontWeight.Medium, Tertiary);
            if (_timer.FocusDone > 0) _kit.Text(L.N(_timer.FocusDone, "{0} focus session done", "{0} focus sessions done"), track.Right, track.Bottom + U(8f), U(11.5f), FontWeight.Medium, Tertiary, TextAlign.Right);
        }
    }

    private void DrawStats(RectangleF r)
    {
        PanelHeader(r, L.T("System"));
        var s = Stats;
        if (s is null) return;
        s.CopyHistory(_histDown, _histUp, _histCpu);
        var pad = U(18f);
        var gap = U(12f);
        var top = r.Y + U(48f);
        var h = r.Height - U(48f) - U(16f);
        var netW = (r.Width - pad * 2f - gap) * 0.54f;
        var rightW = r.Width - pad * 2f - gap - netW;
        var bits = _settings.Stats.BitsPerSecond;

        var net = new RectangleF(r.X + pad, top, netW, h);
        _kit.Fill(net, U(14f), Ctl.WithA(Ctl.A * 0.7f));
        _kit.Text(L.T("Network"), net.X + U(12), net.Y + U(9), U(11f), FontWeight.SemiBold, Tertiary);
        _kit.Text("↓ " + SystemStats.FormatSpeed(s.DownBytesPerSec, bits), net.X + U(12), net.Y + U(26), U(15f), FontWeight.SemiBold, Fg);
        _kit.Text("↑ " + SystemStats.FormatSpeed(s.UpBytesPerSec, bits), net.X + U(12), net.Y + U(48), U(12.5f), FontWeight.Medium, Fg2);
        var graph = new RectangleF(net.X + U(10), net.Y + U(74), net.Width - U(20), net.Height - U(74) - U(10));
        var max = 1024f;
        foreach (var v in _histDown) max = MathF.Max(max, v);
        foreach (var v in _histUp) max = MathF.Max(max, v);
        Spark(graph, _histDown, max, Accent);
        Spark(graph, _histUp, max, Fg2.WithA(0.7f));

        if (s.Gpu is { } gpu)
        {
            var slot = (h - U(12f)) / 3f;
            Meter(new RectangleF(net.Right + gap, top, rightW, slot), "CPU", s.Cpu, 0.85f);
            Meter(new RectangleF(net.Right + gap, top + slot + U(6f), rightW, slot), "GPU", gpu, 0.95f);
            Meter(new RectangleF(net.Right + gap, top + (slot + U(6f)) * 2f, rightW, slot), L.T("Memory"), s.Memory, 0.9f, $"{s.MemoryUsedGb:0.0} / {s.MemoryTotalGb:0} GB");
            return;
        }
        var cpu = new RectangleF(net.Right + gap, top, rightW, (h - U(8)) / 2f);
        _kit.Fill(cpu, U(14f), Ctl.WithA(Ctl.A * 0.7f));
        _kit.Text("CPU", cpu.X + U(12), cpu.Y + U(8), U(11f), FontWeight.SemiBold, Tertiary);
        _kit.Text($"{(int)MathF.Round(s.Cpu * 100)}%", cpu.Right - U(12), cpu.Y + U(6), U(17f), FontWeight.SemiBold, Fg, TextAlign.Right);
        Bar(new RectangleF(cpu.X + U(12), cpu.Bottom - U(14), cpu.Width - U(24), U(5)), s.Cpu, s.Cpu > 0.85f ? new Color4(1f, 0.27f, 0.23f, 1f) : Accent);

        var mem = new RectangleF(cpu.X, cpu.Bottom + U(8), rightW, cpu.Height);
        _kit.Fill(mem, U(14f), Ctl.WithA(Ctl.A * 0.7f));
        _kit.Text(L.T("Memory"), mem.X + U(12), mem.Y + U(8), U(11f), FontWeight.SemiBold, Tertiary);
        _kit.Text($"{(int)MathF.Round(s.Memory * 100)}%", mem.Right - U(12), mem.Y + U(6), U(17f), FontWeight.SemiBold, Fg, TextAlign.Right);
        Bar(new RectangleF(mem.X + U(12), mem.Bottom - U(14), mem.Width - U(24), U(5)), s.Memory, s.Memory > 0.9f ? new Color4(1f, 0.27f, 0.23f, 1f) : Accent);
        _kit.Text($"{s.MemoryUsedGb:0.0} / {s.MemoryTotalGb:0} GB", mem.X + U(12), mem.Y + U(27), U(11f), FontWeight.Medium, Fg2);
    }

    private void Meter(RectangleF box, string label, float value, float limit, string detail = "")
    {
        _kit.Fill(box, U(12f), Ctl.WithA(Ctl.A * 0.7f));
        var w = _kit.Text(label, box.X + U(12f), box.Y + U(7f), U(11f), FontWeight.SemiBold, Tertiary);
        _kit.Text(detail, box.X + U(18f) + w, box.Y + U(8f), U(10f), FontWeight.Medium, Tertiary);
        _kit.Text($"{(int)MathF.Round(value * 100)}%", box.Right - U(12f), box.Y + U(4.5f), U(14f), FontWeight.SemiBold, Fg, TextAlign.Right);
        Bar(new RectangleF(box.X + U(12f), box.Bottom - U(10f), box.Width - U(24f), U(4f)), value, value >= limit ? AlertRed : Accent);
    }

    private void Bar(RectangleF track, float value, Color4 color)
    {
        _kit.Fill(track, track.Height / 2f, Ctl);
        if (value > 0.001f) _kit.Fill(new RectangleF(track.X, track.Y, MathF.Max(track.Height, track.Width * Math.Clamp(value, 0, 1)), track.Height), track.Height / 2f, color);
    }

    private void Spark(RectangleF area, float[] data, float max, Color4 color)
    {
        var n = data.Length;
        var step = area.Width / (n - 1);
        var prev = new Vector2(area.X, area.Bottom - area.Height * Math.Clamp(data[0] / max, 0, 1));
        for (var i = 1; i < n; i++)
        {
            var p = new Vector2(area.X + i * step, area.Bottom - area.Height * Math.Clamp(data[i] / max, 0, 1));
            _kit.Line(prev, p, color, U(1.8f));
            prev = p;
        }
    }

    private void DrawToggleOsd(RectangleF r, OsdState osd)
    {
        var cy = r.Y + r.Height / 2f;
        var on = osd.Flag;
        var iconC = new Vector2(r.X + U(24), cy);
        _kit.Glyph(osd.Glyph, iconC, U(17f), on ? Accent : Fg);
        _kit.TextClipped(osd.Text, new RectangleF(r.X + U(46), r.Y, r.Width - U(130), r.Height), U(13.5f), FontWeight.SemiBold, Fg, 0, U(10));
        var pill = new RectangleF(r.Right - U(62), cy - U(10), U(46), U(20));
        _kit.Fill(pill, U(10f), on ? Accent : Ctl);
        _kit.Text(L.T(on ? "On" : "Off"), pill.X + pill.Width / 2f, pill.Y + U(2.5f), U(12f), FontWeight.SemiBold, on ? new Color4(1, 1, 1, 1) : Fg2, TextAlign.Center);
    }

    private void HandleWheelPanel(int delta)
    {
        var steps = delta > 0 ? -1 : 1;
        switch (_view)
        {
            case ViewKind.Quick:
                ScrollQuick(delta);
                break;
            case ViewKind.Shelf:
                var pages = (int)Math.Ceiling((Shelf?.Items.Count ?? 0) / (double)ShelfPerPage);
                _shelfPage = Math.Clamp(_shelfPage + steps, 0, Math.Max(0, pages - 1));
                break;
            case ViewKind.Clipboard:
                _clipScroll = Math.Max(0, _clipScroll + steps);
                break;
            case ViewKind.Notices:
                _noticeScroll = Math.Max(0, _noticeScroll + steps);
                break;
            case ViewKind.Mixer:
                _mixerScroll = Math.Max(0, _mixerScroll + steps);
                break;
        }
        _holdUntil = DateTime.UtcNow.AddSeconds(4);
        _pendingFrame = true;
    }

    private void SyncPanelTimers(DateTime now)
    {
        TickTimer(now);
        TickShelf(now);
        if (_searching && !(_expanded && _panel == Panel.Clipboard)) EndSearch();
        if (!(_expanded && _panel == Panel.Quick) && (_qEdit || _qg is not null))
        {
            _qEdit = false;
            _qAdd = false;
            _qg = null;
            _qFollow = null;
            _qWork = null;
            _qBase = null;
        }
        if (_hovered && (now - _openedAt).TotalSeconds >= 0.6 / Motion.Open.Speed) _holdUntil = now;
    }
}
