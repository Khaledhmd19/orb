using System.Drawing;
using Orb.Core;

namespace Orb.Island;

internal enum ViewKind
{
    None,
    Idle,
    Glance,
    MediaCompact,
    MediaPeek,
    MediaExpanded,
    MediaDevices,
    Osd,
    ActivityCompact,
    ActivityExpanded,
    Notification,
    Shelf,
    Quick,
    Timer,
    Stats,
    Clipboard,
    Calendar,
    Rail,
    Notices,
    Mixer,
}

internal enum Panel
{
    None,
    Quick,
    Shelf,
    Timer,
    Stats,
    Clipboard,
    Calendar,
    Notices,
    Mixer,
}

internal enum OsdKind
{
    Volume,
    Brightness,
    Mic,
    CapsLock,
    Battery,
    Bluetooth,
    Toggle,
}

internal sealed class OsdState
{
    public OsdKind Kind { get; set; }
    public float Value { get; set; }
    public bool Flag { get; set; }
    public string Text { get; set; } = "";
    public string Glyph { get; set; } = "";
    public string Detail { get; set; } = "";
    public DateTime Until { get; set; }
}

internal sealed class Activity
{
    public string Id { get; set; } = "";
    public string Source { get; set; } = "";
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public float? Progress { get; set; }
    public string Icon { get; set; } = "";
    public OrbColor? Color { get; set; }
    public string State { get; set; } = "running";
    public DateTime Created { get; } = DateTime.UtcNow;
    public DateTime Updated { get; set; } = DateTime.UtcNow;
    public DateTime? DismissAt { get; set; }
    public string? Url { get; set; }

    public bool IsDone => State is "done" or "completed" or "success";
    public bool IsFailed => State is "failed" or "error";
}

internal sealed class Notice
{
    public string App { get; set; } = "";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public byte[]? Icon { get; set; }
    public string AppId { get; set; } = "";
    public string? Url { get; set; }
    public string? SettingsPage { get; set; }
    public OrbColor? Color { get; set; }
    public int DurationMs { get; set; } = 4500;
    public bool IsPreview { get; set; }
    public EffectStyle? Style { get; set; }
    public bool NoEffect { get; set; }
    public Services.NoticeEntry? Entry { get; set; }
    public Action? Click { get; set; }
    public List<(string Label, Action Run)> Actions { get; init; } = [];
    public DateTime Shown { get; set; }
    public DateTime Until { get; set; }
}

internal sealed class HitRegion(RectangleF bounds, Action? click = null, Action<float>? drag = null, bool hand = true)
{
    public RectangleF Bounds { get; } = bounds;
    public Action? Click { get; } = click;
    public Action<float>? Drag { get; } = drag;
    public bool Hand { get; } = hand;
    public object? Tag { get; init; }
    public bool Reversed { get; init; }
}
