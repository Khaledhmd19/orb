using System.Drawing;
using System.Numerics;
using Orb.Animation;
using Orb.Core;
using Orb.Media;
using Orb.Rendering;
using Vortice.Direct2D1;
using Vortice.Mathematics;

namespace Orb.Island;

internal sealed partial class IslandScene : IDisposable
{
    private sealed class Slot
    {
        public Spring Alpha { get; } = new(0, Motion.Open.Content) { Epsilon = 0.004f };
        public Spring Scale { get; } = new(0.9f, Motion.Open.Content) { Epsilon = 0.002f };
        public Spring Offset { get; } = new(0, Motion.Open.Content) { Epsilon = 0.05f };
        public DateTime ShowAt { get; set; }
    }

    private readonly DrawKit _kit;
    private readonly MediaService _media;
    private readonly AudioService _audio;
    private readonly Visualizer _visualizer;
    private readonly Dictionary<ViewKind, Slot> _slots = [];
    private readonly List<HitRegion> _hits = [];
    private readonly List<Activity> _activities = [];
    private readonly Queue<Notice> _noticeQueue = new();
    private readonly Dictionary<string, DateTime> _marquee = [];

    private readonly Spring _w = new(124, Motion.Open.Morph) { Epsilon = 0.05f };
    private readonly Spring _h = new(34, Motion.Open.Morph) { Epsilon = 0.05f };
    private readonly Spring _r = new(17, Motion.Open.Morph) { Epsilon = 0.05f };
    private readonly Spring _opacity = new(0, Motion.Open.Smooth) { Epsilon = 0.003f };
    private readonly Spring _press = new(1, Motion.Press) { Epsilon = 0.0005f };
    private readonly Spring _bubble = new(0, Motion.Open.Morph) { Epsilon = 0.003f };
    private readonly Spring _progressHover = new(0, Motion.Open.Smooth) { Epsilon = 0.01f };
    private readonly Spring _volumeHover = new(0, Motion.Open.Smooth) { Epsilon = 0.01f };
    private readonly Spring _osdLevel = new(0, new SpringConfig(0.18f, 1f)) { Epsilon = 0.001f };
    private readonly Spring _activityProgress = new(0, new SpringConfig(0.35f, 1f)) { Epsilon = 0.001f };
    private readonly Spring _bubbleProgress = new(0, new SpringConfig(0.35f, 1f)) { Epsilon = 0.001f };
    private readonly Spring _breathe = new(0, Motion.Open.Smooth) { Epsilon = 0.002f };
    private readonly Spring _railA = new(0, Motion.Open.Smooth) { Epsilon = 0.003f };
    private readonly Spring _railPos = new(1, Motion.Open.Morph) { Epsilon = 0.002f };

    private OrbSettings _settings = new();
    private ThemeSpec _theme = ThemePresets.Get(null);
    private ViewKind _view = ViewKind.None;
    private MediaInfo _mediaInfo = new();
    private DateTime _lastPlayingUtc = DateTime.MinValue;
    private ID2D1Bitmap1? _art;
    private int _artVersion = -1;
    private OrbColor? _artColor;
    private OrbColor _accent = new(0.04f, 0.52f, 1f);
    private OrbColor _accentTarget = new(0.04f, 0.52f, 1f);
    private OsdState? _osd;
    private Notice? _notice;
    private ID2D1Bitmap1? _noticeIcon;
    private DateTime _peekUntil;
    private string _lastTrackKey = "";
    private bool _expanded;
    private Vector2? _mutedAt;
    private MotionSet _motion = Motion.Open;
    private bool _devicesOpen;
    private bool _hovered;
    private DateTime _hoverStart;
    private DateTime _leaveTime;
    private HitRegion? _dragRegion;
    private HitRegion? _hoverRegion;
    private Vector2 _cursor;
    private float _time;
    private DateTime _previewUntil;
    private MediaInfo? _previewMedia;
    private bool _hiddenBySystem;
    private bool _paused;
    private bool _maximizedBelow;
    private float? _seekPreview;
    private DateTime _seekPreviewUntil;

    public IslandScene(DrawKit kit, MediaService media, AudioService audio, Visualizer visualizer)
    {
        _kit = kit;
        _media = media;
        _audio = audio;
        _visualizer = visualizer;
        foreach (var kind in Enum.GetValues<ViewKind>()) _slots[kind] = new Slot();
    }

    public string DebugState => $"{_view} expanded={_expanded} panel={_panel} page={_qPage} hits={_hits.Count} shape={ShapeRect} bubble={BubbleRect} hover={_hoverRegion?.Bounds}";

    public float Scale { get; private set; } = 1f;
    public float CanvasWidth { get; private set; }
    public float CanvasHeight { get; private set; }
    public bool GlassActive { get; private set; }
    public bool BatterySaver { get; set; }
    public bool CaptureAvailable { get; set; } = true;
    public Action? OpenSettings { get; set; }
    public Action? ShowMenu { get; set; }
    public Func<(int Percent, bool Charging, bool HasBattery)>? BatteryInfo { get; set; }

    private float S => Scale;
    private int Anchor => _settings.Behavior.Placement switch
    {
        IslandPlacement.TopLeft or IslandPlacement.Left or IslandPlacement.BottomLeft => _kit.Rtl ? 1 : -1,
        IslandPlacement.TopRight or IslandPlacement.Right or IslandPlacement.BottomRight => _kit.Rtl ? -1 : 1,
        _ => 0,
    };

    private float LeftFor(float width) => Anchor switch
    {
        < 0 => SideGap,
        > 0 => CanvasWidth - SideGap - width,
        _ => (CanvasWidth - width) / 2f,
    };

    private bool Side => _settings.Behavior.IsSide;

    private bool Bottom => _settings.Behavior.IsBottom;

    private bool Attached => _settings.Behavior.AttachedToEdge;

    private float SideGap => Side && Attached ? 0f : _settings.Behavior.SideOffset * S;

    private float EdgeGap => Attached ? 0f : _settings.Behavior.TopOffset * S;

    public float BottomPad => Bottom && !Attached ? MathF.Ceiling(24f * S) : 0f;

    private float TopFor(float height) => Side ? (CanvasHeight - height) / 2f : Bottom ? CanvasHeight - BottomPad - EdgeGap - height : EdgeGap;

    private RectangleF ToEdge(RectangleF r, float radius)
    {
        if (!Attached) return r;
        if (Side) return new RectangleF(Anchor < 0 ? r.X - radius : r.X, r.Y, r.Width + radius, r.Height);
        return new RectangleF(r.X, Bottom ? r.Y : r.Y - radius, r.Width, r.Height + radius);
    }

    public bool IsVisible => _opacity.Value > 0.002f || _opacity.Target > 0;

    public bool WantsVisualizer =>
        _settings.Media.Visualizer != VisualizerStyle.Off &&
        CurrentMedia.IsPlaying &&
        _view is ViewKind.MediaCompact or ViewKind.MediaPeek or ViewKind.MediaExpanded &&
        !_hiddenBySystem && !_paused;

    public MediaInfo CurrentMedia => _previewMedia is not null && DateTime.UtcNow < _previewUntil ? _previewMedia : _mediaInfo;

    public void ApplySettings(OrbSettings settings, float dpiScale)
    {
        _settings = settings;
        _theme = settings.ResolveTheme();
        Scale = dpiScale * Math.Clamp(settings.Appearance.Scale, 0.6f, 2f);
        Motion.Apply(settings.Appearance.Motion, settings.Appearance.MotionSpeed, settings.Appearance.CloseSpeed ?? settings.Appearance.MotionSpeed);
        _kit.FontFamily = settings.Appearance.FontFamily;
        var maxW = MathF.Max(settings.Appearance.ExpandedWidth, 440f);
        CanvasWidth = MathF.Ceiling((maxW + 160f + 2f * (settings.Appearance.IdleHeight + 14f)) * S);
        _kit.MirrorWidth = L.Rtl ? CanvasWidth : 0f;
        CanvasHeight = settings.Behavior.IsSide
            ? MathF.Ceiling((MaxPanelH + 2f * (settings.Appearance.IdleHeight + 32f)) * S)
            : MathF.Ceiling((settings.Behavior.TopOffset + MaxPanelH + 48f) * S) + BottomPad;
        _visualizer.BandCount = settings.Media.VisualizerBars;
        _visualizer.Sensitivity = settings.Media.VisualizerSensitivity;
        UpdateAccentTarget();
    }

    public void RefreshAccent() => UpdateAccentTarget();

    public void SetSystemState(bool hiddenBySystem, bool maximizedBelow)
    {
        _hiddenBySystem = hiddenBySystem;
        _maximizedBelow = maximizedBelow;
    }

    public bool Paused
    {
        get => _paused;
        set => _paused = value;
    }

    public void SetMedia(MediaInfo info)
    {
        var previousKey = _mediaInfo.TrackKey;
        _mediaInfo = info;
        if (info.IsPlaying) _lastPlayingUtc = DateTime.UtcNow;
        if (info.ArtVersion != _artVersion)
        {
            _artVersion = info.ArtVersion;
            _art?.Dispose();
            (_art, _artColor) = ImageLoader.Load(_kit.Gpu, info.Art);
            UpdateAccentTarget();
        }
        if (info.HasContent && info.TrackKey != previousKey && info.TrackKey != _lastTrackKey)
        {
            _lastTrackKey = info.TrackKey;
            if (info.IsPlaying && previousKey != "") Effect?.Invoke("track", _artColor);
            if (_settings.Media.AutoExpandOnTrackChange && info.IsPlaying && previousKey != "")
            {
                _peekUntil = DateTime.UtcNow.AddMilliseconds(_settings.Media.TrackChangePeekMs);
            }
        }
    }

    private void UpdateAccentTarget()
    {
        _accentTarget = _settings.Appearance.AccentSource switch
        {
            AccentSource.Custom => OrbColor.Parse(_settings.Appearance.AccentColor, _accentTarget),
            AccentSource.System => SystemAccent.Get(),
            _ => _artColor ?? SystemAccent.Get(),
        };
    }

    public void ShowToggle(string text, string glyph, bool on) => ShowOsd(OsdKind.Toggle, on ? 1f : 0f, on, text, L.T(on ? "On" : "Off"), glyph);

    public void ShowOsd(OsdKind kind, float value, bool flag, string text = "", string detail = "", string glyph = "")
    {
        _osd ??= new OsdState();
        var firstShow = _osd.Until < DateTime.UtcNow || _osd.Kind != kind;
        _osd.Kind = kind;
        _osd.Value = value;
        _osd.Flag = flag;
        _osd.Text = text;
        _osd.Detail = detail;
        _osd.Glyph = glyph;
        _osd.Until = DateTime.UtcNow.AddMilliseconds(_settings.Osd.DurationMs);
        if (firstShow) _osdLevel.Snap(value);
        else _osdLevel.SetTarget(value);
    }

    public void PostActivity(ActivityRequest req)
    {
        var a = _activities.FirstOrDefault(x => x.Id == req.Id);
        if (a is null)
        {
            a = new Activity { Id = req.Id };
            _activities.Add(a);
        }
        a.Source = req.Source ?? a.Source;
        a.Title = string.IsNullOrWhiteSpace(req.Title) ? a.Title : req.Title;
        a.Subtitle = req.Subtitle ?? a.Subtitle;
        a.Progress = req.Progress is { } p ? (float)Math.Clamp(p, 0, 1) : a.Progress;
        a.Icon = req.Icon ?? a.Icon;
        a.Url = req.Url ?? a.Url;
        a.Color = req.Color is null ? a.Color : OrbColor.Parse(req.Color, _accent);
        a.State = (req.State ?? "running").ToLowerInvariant();
        a.Updated = DateTime.UtcNow;
        if (a.IsDone || a.IsFailed)
        {
            var linger = a.IsDone && !_settings.LiveActivities.ShowCompletion ? 0 : 3200;
            a.DismissAt = DateTime.UtcNow.AddMilliseconds(req.DismissAfterMs ?? linger);
            if (a.IsDone) a.Progress = 1;
        }
        else
        {
            a.DismissAt = req.DismissAfterMs is { } ms ? DateTime.UtcNow.AddMilliseconds(ms) : null;
        }
    }

    public void RemoveActivity(string id) => _activities.RemoveAll(a => a.Id == id);

    public void PostNotice(Notice notice)
    {
        if (_noticeQueue.Count > 6) _noticeQueue.Dequeue();
        _noticeQueue.Enqueue(notice);
    }

    public void Preview(string kind)
    {
        var now = DateTime.UtcNow;
        if (_notice is { IsPreview: true }) _notice.Until = now;
        _osd = null;
        _expanded = false;
        _peekUntil = now;
        switch (kind)
        {
            case "media":
            case "track":
                _previewMedia = _mediaInfo.HasContent ? _mediaInfo : new MediaInfo
                {
                    AppId = "orb.preview",
                    AppName = "Orb",
                    Title = "Midnight City",
                    Artist = "M83",
                    Album = "Hurry Up, We're Dreaming",
                    IsPlaying = true,
                    Duration = TimeSpan.FromSeconds(243),
                    Position = TimeSpan.FromSeconds(71),
                    PositionSampledUtc = now,
                    CanNext = true,
                    CanPrevious = true,
                    CanSeek = true,
                };
                _previewUntil = now.AddSeconds(6);
                if (kind == "track") _peekUntil = now.AddMilliseconds(_settings.Media.TrackChangePeekMs);
                else
                {
                    _expanded = true;
                    _leaveTime = now.AddSeconds(4);
                }
                break;
            case "volume":
                ShowOsd(OsdKind.Volume, _audio.Volume, _audio.Muted);
                break;
            case "brightness":
                ShowOsd(OsdKind.Brightness, 0.7f, false);
                break;
            case "battery":
            {
                var b = BatteryInfo?.Invoke() ?? (80, true, true);
                ShowOsd(OsdKind.Battery, b.Percent / 100f, true, L.T("Charging"), $"{b.Percent}%");
                break;
            }
            case "bluetooth":
                ShowOsd(OsdKind.Bluetooth, 0.8f, true, "AirPods Pro", L.T("Connected"));
                break;
            case "hover":
                _overview = true;
                _expanded = true;
                _panel = Panel.None;
                _expandActivity = false;
                _leaveTime = now;
                _holdUntil = now.AddSeconds(6);
                break;
            case "motion":
                _overview = true;
                _expanded = true;
                _panel = Panel.None;
                _expandActivity = false;
                _leaveTime = now;
                _holdUntil = now.AddSeconds(0.6 + 0.9 / Motion.Open.Speed);
                break;
            case "quick":
                OpenPanel(Panel.Quick, now);
                _holdUntil = now.AddSeconds(8);
                break;
            case "shelf":
                OpenPanel(Panel.Shelf, now);
                _holdUntil = now.AddSeconds(8);
                break;
            case "timer":
                OpenPanel(Panel.Timer, now);
                _holdUntil = now.AddSeconds(8);
                break;
            case "stats":
                OpenPanel(Panel.Stats, now);
                _holdUntil = now.AddSeconds(8);
                break;
            case "calendar":
                OpenPanel(Panel.Calendar, now);
                _holdUntil = now.AddSeconds(8);
                break;
            case "clipboard":
                OpenPanel(Panel.Clipboard, now);
                _holdUntil = now.AddSeconds(8);
                break;
            case "notices":
                OpenPanel(Panel.Notices, now);
                _holdUntil = now.AddSeconds(8);
                break;
            case "mixer":
                OpenPanel(Panel.Mixer, now);
                _holdUntil = now.AddSeconds(8);
                break;
            case "toggle":
                ShowToggle(L.T("Do not disturb"), "\uE708", true);
                break;
            case "effect":
                Effect?.Invoke("test", null);
                break;
            case var _ when kind.StartsWith("effect:", StringComparison.Ordinal):
                Effect?.Invoke("test:" + kind[7..], null);
                break;
            case "corners":
                Effect?.Invoke("corners", null);
                break;
            case "quickedit":
                OpenPanel(Panel.Quick, now);
                _holdUntil = now.AddSeconds(30);
                _qEdit = true;
                break;
            case "notification":
                PostNotice(new Notice { App = "Orb", Title = L.T("Looking good"), Body = L.T("This is how notifications appear in your island."), DurationMs = _settings.Notifications.DurationMs, IsPreview = true });
                break;
            case "activity":
                PostActivity(new ActivityRequest { Id = "orb-preview", Source = "Pluck", Title = L.T("Downloading playlist"), Subtitle = L.F("{0} of 30 songs", 12), Progress = 0.4, Icon = "download" });
                _previewActivityStart = now;
                break;
        }
    }

    private DateTime? _previewActivityStart;

    private void TickPreviewActivity(DateTime now)
    {
        if (_previewActivityStart is not { } start) return;
        var t = (float)(now - start).TotalSeconds / 4.5f;
        if (t >= 1f)
        {
            _previewActivityStart = null;
            PostActivity(new ActivityRequest { Id = "orb-preview", Title = L.T("Playlist downloaded"), Subtitle = L.T("30 songs"), State = "done", Progress = 1 });
            return;
        }
        var a = _activities.FirstOrDefault(x => x.Id == "orb-preview");
        if (a is null)
        {
            _previewActivityStart = null;
            return;
        }
        a.Progress = 0.4f + 0.6f * t;
        a.Subtitle = L.F("{0} of 30 songs", (int)(12 + 18 * t));
    }

    private bool MediaVisible(MediaInfo m)
    {
        if (!_settings.Media.Enabled || !m.HasContent) return false;
        if (m.IsPlaying) return true;
        if (_settings.Behavior.IdleMode == IdleMode.MediaOnly) return false;
        return DateTime.UtcNow - _lastPlayingUtc < TimeSpan.FromMinutes(10) || _previewMedia is not null && DateTime.UtcNow < _previewUntil;
    }

    private static Activity? Newest(IEnumerable<Activity> list) =>
        list.OrderByDescending(a => a.IsDone || a.IsFailed).ThenByDescending(a => a.Created).FirstOrDefault();

    private bool IsBeside(Activity a) => a.Icon == "download" && _settings.Downloads.Placement == DownloadPlacement.Beside;

    private Activity? PillActivity => Newest(_activities.Where(a => !IsBeside(a)));

    private Activity? BesideActivity => Newest(_activities.Where(IsBeside));

    private Activity? PrimaryActivity => PillActivity ?? BesideActivity;

    private Activity? ExpandedActivity => _expandFromBubble ? BesideActivity ?? PillActivity : PrimaryActivity;

    private Activity? BubbleActivity => _view switch
    {
        ViewKind.Idle or ViewKind.Rail or ViewKind.Glance or ViewKind.MediaPeek or ViewKind.MediaExpanded => BesideActivity,
        ViewKind.MediaCompact => BesideActivity ?? PillActivity,
        ViewKind.ActivityCompact when PillActivity is not null => BesideActivity,
        _ => null,
    };

    private void ClearNotice()
    {
        _notice = null;
        _noticeIcon?.Dispose();
        _noticeIcon = null;
    }

    private void DropNotices(Predicate<Notice> match)
    {
        var keep = _noticeQueue.Where(n => !match(n)).ToList();
        _noticeQueue.Clear();
        foreach (var notice in keep) _noticeQueue.Enqueue(notice);
        if (_notice is not null && match(_notice)) ClearNotice();
    }

    private void DismissNotice()
    {
        ClearNotice();
        _mutedAt = _cursor;
        _pendingFrame = true;
    }

    private ViewKind Resolve(DateTime now)
    {
        if (_paused) return ViewKind.None;

        if (_notice is not null && now >= _notice.Until && !(_hovered && _view == ViewKind.Notification))
        {
            ClearNotice();
        }
        if (_notice is null && _noticeQueue.Count > 0 && !(_hiddenBySystem && _settings.Notifications.QuietInFullscreen))
        {
            _notice = _noticeQueue.Dequeue();
            _notice.Shown = now;
            _notice.Until = now.AddMilliseconds(_notice.DurationMs);
            if (!_notice.NoEffect) Effect?.Invoke(_notice.Style is { } style ? $"notification:{style}" : "notification", _notice.Color);
            _noticeIcon?.Dispose();
            (_noticeIcon, _) = ImageLoader.Load(_kit.Gpu, _notice.Icon, 96);
        }

        if (_hiddenBySystem) return _notice is not null && !_settings.Notifications.QuietInFullscreen ? ViewKind.Notification : ViewKind.None;
        if (_notice is not null) return ViewKind.Notification;
        if (_osd is not null && now < _osd.Until) return ViewKind.Osd;
        if (_dropActive) return ViewKind.Shelf;
        if (_expanded && _panel != Panel.None) return PanelView();

        var media = CurrentMedia;
        var hasMedia = MediaVisible(media);
        var activity = PrimaryActivity;
        var pill = PillActivity;

        if (_expanded)
        {
            if (hasMedia && _devicesOpen) return ViewKind.MediaDevices;
            if (activity is not null && _expandActivity || pill is not null && !hasMedia && !_overview) return ViewKind.ActivityExpanded;
            if (hasMedia) return ViewKind.MediaExpanded;
            return ViewKind.Glance;
        }

        if (hasMedia && now < _peekUntil) return ViewKind.MediaPeek;
        if (pill is not null && !hasMedia) return ViewKind.ActivityCompact;
        if (hasMedia)
        {
            if (_maximizedBelow && _settings.Behavior.HideOnMaximizedTitleBar && !_hovered && activity is null) return ViewKind.None;
            return ViewKind.MediaCompact;
        }

        if (_maximizedBelow && _settings.Behavior.HideOnMaximizedTitleBar && !_hovered) return ViewKind.None;
        if (_hovered && _mutedAt is null && SectionsOnHover && (_view == ViewKind.Rail || !OverBubble) && (now - _hoverStart).TotalMilliseconds >= 90) return ViewKind.Rail;
        if (_settings.Behavior.IdleMode == IdleMode.AlwaysVisible || _hovered) return ViewKind.Idle;
        return activity is not null ? ViewKind.ActivityCompact : ViewKind.None;
    }

    private bool SectionsOnHover => _settings.Behavior.HoverView == HoverView.Sections && _settings.Behavior.ExpandTrigger == ExpandTrigger.Hover;

    private bool _expandActivity;
    private bool _expandFromBubble;
    private bool _overview;
    private int _lastMinute = -1;

    private const float MaxPanelH = 312f;
    private const float DotLane = 12f;

    private float SideWidth => MathF.Max(_settings.Appearance.IdleHeight, 44f);

    private static bool IsCompact(ViewKind kind) => kind is ViewKind.Idle or ViewKind.MediaCompact or ViewKind.ActivityCompact;

    private SizeF TargetSize(ViewKind kind)
    {
        var size = Side && (kind == ViewKind.None || IsCompact(kind)) ? SideSize(kind) : TargetSizeCore(kind);
        if (!IsCompact(kind) || !DotsVisible) return size;
        return Side ? new SizeF(size.Width, size.Height + DotLane) : new SizeF(size.Width + DotLane, size.Height);
    }

    private SizeF SideSize(ViewKind kind) => kind switch
    {
        ViewKind.Idle => IdleStackSize(),
        ViewKind.MediaCompact => new SizeF(SideWidth, SideWidth + 28f),
        ViewKind.ActivityCompact => new SizeF(SideWidth + 8f, 96f),
        _ => new SizeF(SideWidth * 0.7f, 60f),
    };

    private SizeF TargetSizeCore(ViewKind kind)
    {
        var a = _settings.Appearance;
        var ih = a.IdleHeight;
        var ew = a.ExpandedWidth;
        return kind switch
        {
            ViewKind.None => new SizeF(a.IdleWidth * 0.7f, ih * 0.7f),
            ViewKind.Idle => new SizeF(IdleWidth(), ih),
            ViewKind.Shelf or ViewKind.Quick or ViewKind.Timer or ViewKind.Stats or ViewKind.Clipboard or ViewKind.Calendar or ViewKind.Notices or ViewKind.Mixer => PanelSize(kind),
            ViewKind.Glance => new SizeF(MathF.Min(ew, 372f), GlanceHeight() + (HasRail(kind) ? RailH : ShortcutTallH + ShortcutPad)),
            ViewKind.MediaCompact => new SizeF(CompactMediaWidth(), ih),
            ViewKind.MediaPeek => new SizeF(MathF.Min(ew, 380f), 70f),
            ViewKind.MediaExpanded => new SizeF(ew, 214f + (HasLyrics(CurrentMedia) ? LyricH : 0f) + (HasRail(kind) ? RailH : ShortcutH + ShortcutPad)),
            ViewKind.Rail => new SizeF(344f, RailH),
            ViewKind.MediaDevices => new SizeF(ew, 62f + Math.Min(_audio.Outputs.Count, 6) * 38f),
            ViewKind.Osd => new SizeF(_osd?.Kind is OsdKind.Volume or OsdKind.Brightness ? 300f : 320f, ih + 4f),
            ViewKind.ActivityCompact => new SizeF(MathF.Max(260f, MathF.Min(360f, 120f + _kit.TextWidth(PrimaryActivity?.Title ?? "", 12.5f * S, Vortice.DirectWrite.FontWeight.SemiBold) / S)), ih),
            ViewKind.ActivityExpanded => new SizeF(ew, 124f + ShortcutH + ShortcutPad),
            ViewKind.Notification => new SizeF(ew, (string.IsNullOrWhiteSpace(_notice?.Body) || !_settings.Notifications.ShowBody ? 70f : 86f) + (_notice?.Actions.Count > 0 ? NoticeActionH - 4f : 0f)),
            _ => new SizeF(a.IdleWidth, ih),
        };
    }

    private float CompactMediaWidth()
    {
        if (!_settings.Media.ShowTitleInCompact) return MathF.Max(_settings.Appearance.IdleWidth + 90f, 210f);
        if (LyricInPill(CurrentMedia)) return 330f;
        var title = CurrentMedia.Title;
        var tw = _kit.TextWidth(title, 12.5f * S, Vortice.DirectWrite.FontWeight.SemiBold) / S;
        return Math.Clamp(tw + 110f, 220f, 330f);
    }

    private float TargetRadius(ViewKind kind, SizeF size) => kind switch
    {
        ViewKind.MediaExpanded or ViewKind.MediaDevices or ViewKind.ActivityExpanded or ViewKind.Shelf or ViewKind.Quick or ViewKind.Timer or ViewKind.Stats or ViewKind.Clipboard or ViewKind.Calendar or ViewKind.Notices or ViewKind.Mixer => 34f,
        ViewKind.Glance => 32f,
        ViewKind.Notification => 30f,
        ViewKind.MediaPeek => 26f,
        _ => MathF.Min(size.Width, size.Height) / 2f,
    };

    public bool Update(float dt, DateTime now)
    {
        _time += dt;
        TickPreviewActivity(now);
        SyncPanelTimers(now);
        TickQuick(dt);
        TickExtras(now);
        _activities.RemoveAll(a => a.DismissAt is { } d && now >= d);
        if (_previewMedia is not null && now >= _previewUntil) _previewMedia = null;

        HandleHoverTimers(now);

        var target = Resolve(now);
        if (target != _view) SwitchView(target, now);

        var size = TargetSize(_view == ViewKind.None ? ViewKind.None : _view);
        _w.SetTarget(size.Width * S, _motion.Morph);
        _h.SetTarget(size.Height * S, _motion.Morph);
        _r.SetTarget(TargetRadius(_view, size) * S, _motion.Morph);
        _opacity.SetTarget(_view == ViewKind.None ? 0f : 1f, _motion.Smooth);

        _bubbleIsActivity = BubbleActivity is not null;
        var showBubble = _bubbleIsActivity || ShelfSatelliteVisible();
        _bubble.SetTarget(showBubble ? 1f : 0f, _motion.Morph);

        _breathe.SetTarget(_hovered && _view == ViewKind.Idle ? 1f : 0f);
        _railA.SetTarget(HasRail(_view) ? 1f : 0f, _motion.Smooth);
        if (RailSlot(_view) is >= 0 and var railSlot) _railPos.SetTarget(railSlot, _motion.Morph);
        _progressHover.SetTarget(_hoverRegion?.Tag is "seek" || _dragRegion?.Tag is "seek" ? 1f : 0f);
        _volumeHover.SetTarget(_volumeHit is not null && (_hoverRegion?.Bounds == _volumeHit.Bounds || _dragRegion?.Bounds == _volumeHit.Bounds) ? 1f : 0f);

        if ((_view == ViewKind.ActivityExpanded ? ExpandedActivity : PrimaryActivity) is { Progress: { } p }) _activityProgress.SetTarget(p);
        if (BubbleActivity is { Progress: { } bp }) _bubbleProgress.SetTarget(bp);

        var minute = DateTime.Now.Minute;
        if (minute != _lastMinute)
        {
            _lastMinute = minute;
            if (_view is ViewKind.Idle or ViewKind.Glance) _pendingFrame = true;
        }

        var lerp = 1f - MathF.Exp(-dt * 4f);
        _accent = _accent.Lerp(_accentTarget, lerp);

        foreach (var spring in AllSprings()) spring.Update(dt);
        foreach (var slot in _slots.Values)
        {
            if (now < slot.ShowAt) continue;
            slot.Alpha.Update(dt);
            slot.Scale.Update(dt);
            slot.Offset.Update(dt);
        }

        var pending = _pendingFrame;
        _pendingFrame = false;
        return IsAnimating(now) || pending || QuickAnimating();
    }

    private IEnumerable<Spring> AllSprings()
    {
        yield return _w;
        yield return _h;
        yield return _r;
        yield return _opacity;
        yield return _press;
        yield return _bubble;
        yield return _progressHover;
        yield return _volumeHover;
        yield return _osdLevel;
        yield return _activityProgress;
        yield return _bubbleProgress;
        yield return _breathe;
        yield return _railA;
        yield return _railPos;
    }

    private bool IsAnimating(DateTime now)
    {
        foreach (var s in AllSprings())
        {
            if (!s.IsSettled) return true;
        }
        foreach (var slot in _slots.Values)
        {
            if (!slot.Alpha.IsSettled || !slot.Scale.IsSettled || !slot.Offset.IsSettled) return true;
            if (now < slot.ShowAt) return true;
        }
        if (Math.Abs(_accent.R - _accentTarget.R) + Math.Abs(_accent.G - _accentTarget.G) + Math.Abs(_accent.B - _accentTarget.B) > 0.01f) return true;
        return false;
    }

    public bool NeedsAmbientFrames(DateTime now)
    {
        if (!IsVisible) return false;
        if (_theme.Glow == GlowMode.Aurora || _theme.AnimatedGradient) return true;
        if (WantsVisualizer || _visualizer.IsAnimating) return true;
        if (_view is ViewKind.MediaExpanded && CurrentMedia.IsPlaying) return true;
        if (_view is ViewKind.ActivityCompact or ViewKind.ActivityExpanded && PrimaryActivity is { Progress: null, IsDone: false, IsFailed: false }) return true;
        if (BubbleActivity is { Progress: null, IsDone: false, IsFailed: false }) return true;
        if (_marqueeActive) return true;
        if (_notice is not null || _osd is not null && now < _osd.Until.AddMilliseconds(50)) return true;
        if (_activities.Any(a => a.DismissAt is not null)) return true;
        if (_peekUntil > now) return true;
        return false;
    }

    public TimeSpan? NextWake(DateTime now)
    {
        DateTime? next = null;
        void Consider(DateTime t)
        {
            if (t > now && (next is null || t < next)) next = t;
        }
        if (_osd is not null) Consider(_osd.Until);
        if (_notice is not null) Consider(_notice.Until);
        if (_peekUntil > now) Consider(_peekUntil);
        if (_previewMedia is not null) Consider(_previewUntil);
        foreach (var a in _activities)
        {
            if (a.DismissAt is { } d) Consider(d);
        }
        if (_timer.NextTick(now) is { } timerDue) Consider(timerDue);
        if (_undoItems.Count > 0) Consider(_undoUntil);
        if (_shelfNoteUntil > now) Consider(_shelfNoteUntil);
        if (_view == ViewKind.Mixer) Consider(_nextMixer);
        if (NextLyric(now) is { } lyric) Consider(lyric);
        if (_holdClearStart is { } holdStart) Consider(holdStart.AddMilliseconds(HoldClearMs));
        if (_expanded && _holdUntil > now) Consider(_holdUntil);
        if (_hovered && !_expanded) Consider(_hoverStart.AddMilliseconds(90));
        if (_hovered && !_expanded) Consider(_hoverStart.AddMilliseconds(_settings.Behavior.HoverDelayMs));
        if (!_hovered && _expanded) Consider(_leaveTime.AddMilliseconds(_settings.Behavior.CollapseDelayMs));
        return next is null ? null : next - now;
    }

    private void SwitchView(ViewKind target, DateTime now)
    {
        var size = TargetSize(target);
        _motion = target == ViewKind.None || size.Width * size.Height * S * S < _w.Value * _h.Value * 0.98f ? Motion.Close : Motion.Open;
        var from = PanelOrder(_view);
        var to = PanelOrder(target);
        if (from >= 0 && to >= 0 && from != to)
        {
            var dir = to > from ? 1f : -1f;
            _slots[_view].Offset.SetTarget(-dir * 46f * S, _motion.ContentOut);
            var incoming = _slots[target];
            incoming.Offset.Snap(dir * 46f * S);
            incoming.Offset.SetTarget(0f, _motion.Content);
        }
        else if (target != ViewKind.None)
        {
            _slots[target].Offset.Snap(0f);
        }
        if (_view != ViewKind.None && _slots.TryGetValue(_view, out var old))
        {
            old.Alpha.SetTarget(0f, _motion.ContentOut);
            old.Scale.SetTarget(Motion.Reduced ? 1f : 0.96f, _motion.ContentOut);
            old.ShowAt = now;
        }
        if (target != ViewKind.None)
        {
            var slot = _slots[target];
            if (slot.Alpha.Value < 0.05f)
            {
                slot.Scale.Snap(Motion.Reduced ? 1f : 0.9f);
            }
            slot.Alpha.SetTarget(1f, _motion.Content);
            slot.Scale.SetTarget(1f, _motion.Content);
            slot.ShowAt = now.AddMilliseconds((_view == ViewKind.None ? 40 : 70) / _motion.Speed);
        }
        if (target == ViewKind.Quick) _qAnim.Clear();
        if (target is not ViewKind.MediaExpanded and not ViewKind.MediaDevices) _devicesOpen = false;
        if (_view == ViewKind.None && target != ViewKind.None && _opacity.Value < 0.05f)
        {
            size = TargetSize(ViewKind.None);
            _w.Snap(size.Width * S);
            _h.Snap(size.Height * S);
            _r.Snap(MathF.Min(size.Width, size.Height) * S / 2f);
        }
        _view = target;
    }

    public RectangleF ShapeRect
    {
        get
        {
            var press = _press.Value;
            var breathe = 1f + _breathe.Value * 0.045f;
            var hide = 0.75f + 0.25f * Math.Clamp(_opacity.Value, 0, 1);
            var w = MathF.Max(1, _w.Value * press * breathe * hide);
            var h = MathF.Max(1, _h.Value * press * breathe * hide);
            var vanish = (1f - Math.Clamp(_opacity.Value, 0, 1)) * 6f * S;
            if (Side) return new RectangleF(LeftFor(w) + Anchor * vanish, TopFor(h), w, h);
            var top = Bottom ? TopFor(h) - (_h.Value - h) * 0.15f + vanish : TopFor(h) + (_h.Value - h) * 0.15f - vanish;
            return new RectangleF(LeftFor(w), top, w, h);
        }
    }

    private RectangleF BubbleRect
    {
        get
        {
            var main = ShapeRect;
            var d = _settings.Appearance.IdleHeight * S;
            var t = Math.Clamp(_bubble.Value, 0f, 1.2f);
            var gap = 8f * S;
            var size = d * Math.Clamp(t, 0f, 1f);
            if (Side)
            {
                var half = MathF.Min(main.Width, SideWidth * S) / 2f;
                var sx = Anchor < 0 ? main.Left + half : main.Right - half;
                var cy = main.Bottom - d / 2f + (gap + d) * t;
                return new RectangleF(sx - size / 2f, cy - size / 2f, size, size);
            }
            var cx = Anchor > 0 ? main.Left + d / 2f - (gap + d) * t : main.Right - d / 2f + (gap + d) * t;
            var row = Bottom ? main.Bottom - d : main.Top;
            return new RectangleF(cx - size / 2f, row + (d - size) / 2f, size, size);
        }
    }

    public RectangleF GlassBounds
    {
        get
        {
            var r = _kit.Map(ShapeRect);
            if (_bubble.Value > 0.01f) r = RectangleF.Union(r, _kit.Map(BubbleRect));
            r.Inflate(32f * S, 32f * S);
            return r;
        }
    }

    public bool HitTest(float x, float y, float margin = 0f)
    {
        if (!IsVisible || _opacity.Target <= 0) return false;
        x = _kit.MapX(x);
        var r = ShapeRect;
        r.Inflate((2f + margin) * S, (2f + margin) * S);
        if (r.Contains(x, y)) return true;
        if (_bubble.Value <= 0.5f) return false;
        var bubble = BubbleRect;
        if (bubble.Contains(x, y)) return true;
        var main = ShapeRect;
        var lane = Side ? new RectangleF(bubble.X, main.Y, bubble.Width, main.Height) : new RectangleF(main.X, bubble.Y, main.Width, bubble.Height);
        return _hovered && RectangleF.Union(bubble, lane).Contains(x, y);
    }

    public bool HoverZone(float x, float y)
    {
        var a = _settings.Appearance;
        x = _kit.MapX(x);
        if (Side)
        {
            var reach = SideGap + SideWidth * S * 0.6f;
            var h = a.IdleWidth * S;
            return new RectangleF(Anchor < 0 ? 0f : CanvasWidth - reach, TopFor(h), reach, h).Contains(x, y);
        }
        var w = a.IdleWidth * S;
        var depth = EdgeGap + a.IdleHeight * S * 0.6f;
        return new RectangleF(LeftFor(w), Bottom ? CanvasHeight - BottomPad - depth : 0f, w, depth).Contains(x, y);
    }

    public void Dispose()
    {
        _art?.Dispose();
        _noticeIcon?.Dispose();
        ClearNoticeIcons();
        ClearClipBitmaps();
        foreach (var b in _thumbBitmaps.Values) b.Dispose();
        _thumbBitmaps.Clear();
    }
}
