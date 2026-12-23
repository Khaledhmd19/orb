using System.Text.Json.Serialization;

namespace Orb.Core;

public enum AccentSource
{
    AlbumArt,
    System,
    Custom,
}

public enum CornerStyle
{
    Squircle,
    Round,
}

public enum MotionStyle
{
    Apple,
    Gentle,
    Bouncy,
    Snappy,
    Reduced,
}

public enum IdleMode
{
    AlwaysVisible,
    HiddenUntilActivity,
    MediaOnly,
}

public enum IdleContent
{
    Nothing,
    Clock,
    Date,
    NetworkSpeed,
    System,
    Battery,
    Volume,
    NextEvent,
}

public enum HoverView
{
    Overview,
    OverviewAndSections,
    Sections,
}

public enum MonitorMode
{
    Primary,
    FollowCursor,
    Specific,
}

public enum IslandPlacement
{
    TopLeft,
    TopCenter,
    TopRight,
    Left,
    Right,
    BottomLeft,
    BottomCenter,
    BottomRight,
}

public enum ExpandTrigger
{
    Hover,
    Click,
}

public enum ScrollAction
{
    Volume,
    Seek,
    None,
}

public enum CompactClickAction
{
    Expand,
    PlayPause,
}

public enum VisualizerStyle
{
    Bars,
    Wave,
    Dots,
    Off,
}

public enum VisualizerColor
{
    Accent,
    Rainbow,
    Foreground,
}

public enum GlassQuality
{
    Full,
    Reduced,
    Solid,
}

public enum UpdateMode
{
    Automatic,
    Notify,
    Manual,
}

public sealed class UpdateSettings
{
    public UpdateMode Mode { get; set; } = UpdateMode.Automatic;
}

public sealed class OrbSettings
{
    public const int CurrentVersion = 4;

    public int Version { get; set; } = CurrentVersion;
    public AppLanguage Language { get; set; } = AppLanguage.System;
    public AppearanceSettings Appearance { get; set; } = new();
    public BehaviorSettings Behavior { get; set; } = new();
    public MediaSettings Media { get; set; } = new();
    public OsdSettings Osd { get; set; } = new();
    public NotificationSettings Notifications { get; set; } = new();
    public LiveActivitySettings LiveActivities { get; set; } = new();
    public ShelfSettings Shelf { get; set; } = new();
    public QuickActionSettings QuickActions { get; set; } = new();
    public HotkeySettings Hotkeys { get; set; } = new();
    public StatsSettings Stats { get; set; } = new();
    public DownloadSettings Downloads { get; set; } = new();
    public ClipboardSettings Clipboard { get; set; } = new();
    public CalendarSettings Calendar { get; set; } = new();
    public TimerSettings Timers { get; set; } = new();
    public EffectSettings Effects { get; set; } = new();
    public AdvancedSettings Advanced { get; set; } = new();
    public UpdateSettings Updates { get; set; } = new();
    public WeatherSettings Weather { get; set; } = new();

    public ThemeSpec ResolveTheme() =>
        string.Equals(Appearance.Theme, "custom", StringComparison.OrdinalIgnoreCase) && Appearance.CustomTheme is not null
            ? Appearance.CustomTheme
            : ThemePresets.Get(Appearance.Theme);
}

public sealed class AppearanceSettings
{
    public string Theme { get; set; } = ThemePresets.DefaultId;
    public ThemeSpec? CustomTheme { get; set; }
    public AccentSource AccentSource { get; set; } = AccentSource.AlbumArt;
    public string AccentColor { get; set; } = "#0A84FF";
    public CornerStyle CornerStyle { get; set; } = CornerStyle.Squircle;
    public float Scale { get; set; } = 1f;
    public float IdleWidth { get; set; } = 124f;
    public float IdleHeight { get; set; } = 34f;
    public float ExpandedWidth { get; set; } = 440f;
    public string FontFamily { get; set; } = "Segoe UI Variable Display";
    public MotionStyle Motion { get; set; } = MotionStyle.Apple;
    public float MotionSpeed { get; set; } = 1f;
    public float? CloseSpeed { get; set; }
}

public sealed class BehaviorSettings
{
    public IdleMode IdleMode { get; set; } = IdleMode.AlwaysVisible;
    public IdleContent IdleContent { get; set; } = IdleContent.Clock;
    public IdleContent IdleContentExtra { get; set; } = IdleContent.Nothing;
    public HoverView HoverView { get; set; } = HoverView.Overview;
    public MonitorMode Monitor { get; set; } = MonitorMode.Primary;
    public string? MonitorDevice { get; set; }
    public IslandPlacement Placement { get; set; } = IslandPlacement.TopCenter;
    public float TopOffset { get; set; } = 8f;
    public float SideOffset { get; set; } = 12f;
    public float VerticalOffset { get; set; }
    public float HorizontalOffset { get; set; }
    public bool AttachedToEdge { get; set; }
    public ExpandTrigger ExpandTrigger { get; set; } = ExpandTrigger.Hover;
    public int HoverDelayMs { get; set; } = 220;
    public int CollapseDelayMs { get; set; } = 450;
    public CompactClickAction CompactClick { get; set; } = CompactClickAction.Expand;
    public ScrollAction Scroll { get; set; } = ScrollAction.Volume;
    public bool HideInFullscreen { get; set; } = true;
    public bool HideOnMaximizedTitleBar { get; set; }
    public List<string> HideWhenForeground { get; set; } = [];
    public bool StartWithWindows { get; set; } = true;
    public bool ShowPrivacyDots { get; set; } = true;

    [JsonIgnore]
    public bool IsSide => Placement is IslandPlacement.Left or IslandPlacement.Right;

    [JsonIgnore]
    public bool IsBottom => Placement is IslandPlacement.BottomLeft or IslandPlacement.BottomCenter or IslandPlacement.BottomRight;

    [JsonIgnore]
    public bool IsCenter => Placement is IslandPlacement.TopCenter or IslandPlacement.BottomCenter;
}

public sealed class WeatherSettings
{
    public bool Enabled { get; set; }
    public string City { get; set; } = "";
    public bool Fahrenheit { get; set; }
}

public sealed class MediaSettings
{
    public bool Enabled { get; set; } = true;
    public bool ShowTitleInCompact { get; set; } = true;
    public bool ShowSourceApp { get; set; } = true;
    public bool AutoExpandOnTrackChange { get; set; } = true;
    public int TrackChangePeekMs { get; set; } = 2600;
    public VisualizerStyle Visualizer { get; set; } = VisualizerStyle.Bars;
    public VisualizerColor VisualizerColor { get; set; } = VisualizerColor.Accent;
    public int VisualizerBars { get; set; } = 5;
    public float VisualizerSensitivity { get; set; } = 1f;
    public List<string> HiddenSources { get; set; } = [];
    public bool VlcEnabled { get; set; }
    public int VlcPort { get; set; } = 8080;
    public string VlcPassword { get; set; } = "";
    public bool Lyrics { get; set; }
    public bool LyricsInCompact { get; set; } = true;
}

public sealed class OsdSettings
{
    public bool ReplaceVolume { get; set; } = true;
    public bool ShowBrightness { get; set; } = true;
    public bool ShowMicMute { get; set; } = true;
    public bool ShowCapsLock { get; set; } = true;
    public bool ShowBattery { get; set; } = true;
    public bool ShowBluetooth { get; set; } = true;
    public int DurationMs { get; set; } = 1500;
    public int VolumeStep { get; set; } = 2;
}

public enum NotificationMode
{
    Show,
    HideText,
    Mute,
}

public sealed class NotificationRule
{
    public string App { get; set; } = "";
    public NotificationMode Mode { get; set; } = NotificationMode.Show;
    public EffectStyle? Effect { get; set; }
    public bool NoEffect { get; set; }
}

public sealed class NotificationSettings
{
    public bool Enabled { get; set; } = true;
    public bool ShowBody { get; set; } = true;
    public int DurationMs { get; set; } = 4500;
    public List<NotificationRule> AppRules { get; set; } = [];
    public bool QuietInFullscreen { get; set; } = true;
    public bool SuppressWindowsBanners { get; set; } = true;
    public bool DoNotDisturb { get; set; }

    public NotificationRule? RuleFor(string app) => AppRules.Find(r => string.Equals(r.App, app, StringComparison.OrdinalIgnoreCase));

    public void Mute(string app)
    {
        var rule = RuleFor(app);
        if (rule is null)
        {
            rule = new NotificationRule { App = app };
            AppRules.Add(rule);
        }
        rule.Mode = NotificationMode.Mute;
    }
}

public sealed class LiveActivitySettings
{
    public bool Enabled { get; set; } = true;
    public int Port { get; set; } = OrbApi.DefaultPort;
    public bool ShowCompletion { get; set; } = true;
}

public sealed class AdvancedSettings
{
    public GlassQuality GlassOnBattery { get; set; } = GlassQuality.Full;
    public bool ReducedTransparency { get; set; }
    public bool ShowDebugOverlay { get; set; }
}

public sealed class ShelfSettings
{
    public bool Enabled { get; set; } = true;
    public bool OpenOnDrag { get; set; } = true;
    public int MaxItems { get; set; } = 24;
    public bool RemoveAfterDragOut { get; set; }
}

public sealed class QuickTile
{
    public string Id { get; set; } = "";
    public int P { get; set; }
    public int C { get; set; }
    public int R { get; set; }
    public int W { get; set; } = 1;
    public int H { get; set; } = 1;
}

public sealed class QuickActionSettings
{
    public List<QuickTile> Layout { get; set; } = [];
    public bool Enabled { get; set; } = true;
    public List<string> Hidden { get; set; } = [];
    public bool KeepAwake { get; set; }
}

public sealed class HotkeySettings
{
    public bool Enabled { get; set; } = true;
    public Dictionary<string, string> Bindings { get; set; } = [];

    public string KeyFor(string actionId)
    {
        if (Bindings.TryGetValue(actionId, out var key)) return key;
        return ActionCatalog.Get(actionId)?.DefaultKey ?? "";
    }
}

public sealed class StatsSettings
{
    public bool ShowZeroSpeed { get; set; } = true;
    public bool BitsPerSecond { get; set; }
}

public enum DownloadPlacement
{
    Beside,
    Inside,
}

public sealed class DownloadSettings
{
    public bool Enabled { get; set; } = true;
    public List<string> Folders { get; set; } = [];
    public DownloadPlacement Placement { get; set; } = DownloadPlacement.Beside;
    public bool WatchTelegram { get; set; } = true;
    public bool DetectNetworkActivity { get; set; }
    public int NetworkThresholdKBps { get; set; } = 2048;
    public bool OpenOnClick { get; set; } = true;
}

public sealed class ClipboardSettings
{
    public bool Enabled { get; set; } = true;
    public int MaxItems { get; set; } = 25;
    public bool PasteOnClick { get; set; } = true;
    public bool PersistHistory { get; set; }
    public bool Images { get; set; } = true;
    public List<string> IgnoredApps { get; set; } = [];
}

public sealed class CalendarSettings
{
    public bool Enabled { get; set; }
    public List<string> Urls { get; set; } = [];
    public int DaysAhead { get; set; } = 7;
    public bool Alerts { get; set; } = true;
    public int AlertMinutes { get; set; } = 5;
    public bool ShowInGlance { get; set; } = true;
}

public sealed class TimerSettings
{
    public int FocusMinutes { get; set; } = 25;
    public int ShortBreakMinutes { get; set; } = 5;
    public int LongBreakMinutes { get; set; } = 15;
    public bool AutoStartBreak { get; set; } = true;
    public bool PlaySound { get; set; } = true;
    public bool QuietDuringFocus { get; set; } = true;
    public List<int> Presets { get; set; } = [1, 5, 10, 15, 30, 60];
}

public enum EffectStyle
{
    Auto,
    Halo,
    Bloom,
    Aurora,
    Streaks,
    Liquid,
    Stardust,
}

public enum EffectCornerMode
{
    Auto,
    Sharp,
    Custom,
}

public enum EffectColorMode
{
    Event,
    Accent,
    Custom,
    Rainbow,
}

public sealed class EffectEventSettings
{
    public bool Enabled { get; set; } = true;
    public EffectStyle? Style { get; set; }
}

public sealed class EffectSettings
{
    public bool Enabled { get; set; } = true;
    public EffectStyle Style { get; set; } = EffectStyle.Auto;
    public EffectColorMode ColorMode { get; set; } = EffectColorMode.Event;
    public string CustomColor { get; set; } = "#0A84FF";
    public float Size { get; set; } = 1f;
    public float Intensity { get; set; } = 0.85f;
    public float Length { get; set; } = 1f;
    public float RippleDepth { get; set; } = 0.7f;
    public EffectCornerMode CornerMode { get; set; } = EffectCornerMode.Auto;
    public float CornerRadius { get; set; } = 18f;
    public bool QuietInFullscreen { get; set; } = true;
    public Dictionary<string, EffectEventSettings> Events { get; set; } = [];

    public EffectEventSettings For(string id)
    {
        if (Events.TryGetValue(id, out var e)) return e;
        var def = EffectEvents.Get(id);
        return new EffectEventSettings { Enabled = def?.DefaultOn ?? true };
    }

    public EffectStyle StyleFor(string id)
    {
        var style = For(id).Style ?? Style;
        return style == EffectStyle.Auto ? EffectEvents.Get(id)?.Style ?? EffectStyle.Halo : style;
    }

    public bool HasOverrides => Events.Any(e => e.Value is { Enabled: true, Style: { } style } && style != Style);

    public void UseEverywhere(EffectStyle style)
    {
        Style = style;
        foreach (var e in Events.Values) e.Style = null;
    }
}
