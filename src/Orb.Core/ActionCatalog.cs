namespace Orb.Core;

public enum ActionKind
{
    Button,
    Toggle,
}

public sealed record ActionDef(string Id, string Title, string Group, ActionKind Kind, string Glyph, string DefaultKey = "", bool Quick = true, string? Short = null)
{
    public string Label => Short ?? Title;
}

public static class ActionCatalog
{
    public static readonly IReadOnlyList<ActionDef> All =
    [
        new("quick", "Quick actions", "Panels", ActionKind.Button, "", "Ctrl+Alt+Q", false),
        new("shelf", "File shelf", "Panels", ActionKind.Button, "", "Ctrl+Alt+J"),
        new("clipboard", "Clipboard history", "Panels", ActionKind.Button, "", "Ctrl+Alt+V", true, "Clipboard"),
        new("calendar", "Calendar", "Panels", ActionKind.Button, "", "Ctrl+Alt+C"),
        new("timer", "Timer", "Panels", ActionKind.Button, "", "Ctrl+Alt+T"),
        new("stats", "System stats", "Panels", ActionKind.Button, "", "Ctrl+Alt+I", true, "Stats"),
        new("notices", "Notification history", "Panels", ActionKind.Button, "\uEA8F", "", true, "History"),
        new("mixer", "App volume", "Panels", ActionKind.Button, "\uE9E9", "", true, "App volume"),
        new("expand", "Expand or collapse island", "Panels", ActionKind.Button, "", "Ctrl+Alt+G", false),

        new("now-playing", "Now playing", "Media", ActionKind.Button, "\uE8D6"),
        new("volume", "Volume", "Media", ActionKind.Button, "\uE767"),
        new("play-pause", "Play / pause", "Media", ActionKind.Button, "", "Ctrl+Alt+P", true, "Play/Pause"),
        new("next", "Next track", "Media", ActionKind.Button, "", "Ctrl+Alt+Right"),
        new("previous", "Previous track", "Media", ActionKind.Button, "", "Ctrl+Alt+Left"),
        new("volume-up", "Volume up", "Media", ActionKind.Button, "", "Ctrl+Alt+Up"),
        new("volume-down", "Volume down", "Media", ActionKind.Button, "", "Ctrl+Alt+Down"),
        new("mute", "Mute volume", "Media", ActionKind.Toggle, "", "Ctrl+Alt+M", true, "Mute"),
        new("mic-mute", "Mute microphone", "Media", ActionKind.Toggle, "", "Ctrl+Alt+Shift+M", true, "Mic"),
        new("visualizer", "Audio visualizer", "Media", ActionKind.Toggle, "", "Ctrl+Alt+Shift+V", true, "Visualizer"),

        new("dnd", "Do not disturb", "Focus", ActionKind.Toggle, "", "Ctrl+Alt+D", true, "DND"),
        new("keep-awake", "Keep PC awake", "Focus", ActionKind.Toggle, "", "Ctrl+Alt+K", true, "Keep awake"),
        new("notifications", "Island notifications", "Focus", ActionKind.Toggle, "", "Ctrl+Alt+N", true, "Notifications"),
        new("banners", "Hide Windows banners", "Focus", ActionKind.Toggle, "", "", true, "Win banners"),
        new("effects", "Screen effects", "Focus", ActionKind.Toggle, "", "Ctrl+Alt+E"),
        new("network-speed", "Network speed", "Focus", ActionKind.Toggle, "", "Ctrl+Alt+B"),
        new("hide-island", "Hide island", "Focus", ActionKind.Toggle, "", "Ctrl+Alt+H"),

        new("timer-focus", "Start focus session", "Timer", ActionKind.Button, "", "Ctrl+Alt+F", true, "Focus"),
        new("timer-stop", "Stop timer", "Timer", ActionKind.Button, "", "Ctrl+Alt+Shift+T"),
        new("stopwatch", "Stopwatch", "Timer", ActionKind.Toggle, "", "Ctrl+Alt+W"),

        new("screenshot", "Screenshot", "Tools", ActionKind.Button, "", "Ctrl+Alt+X"),
        new("dark-mode", "Windows dark mode", "Tools", ActionKind.Toggle, "", "Ctrl+Alt+L", true, "Dark mode"),
        new("cycle-theme", "Next island theme", "Tools", ActionKind.Button, "", "Ctrl+Alt+Y", true, "Next theme"),
        new("next-idle", "Next idle display", "Tools", ActionKind.Button, "\uE7F4", "", true, "Idle display"),
        new("show-desktop", "Show desktop", "Tools", ActionKind.Button, ""),
        new("lock", "Lock PC", "Tools", ActionKind.Button, ""),
        new("calculator", "Calculator", "Tools", ActionKind.Button, ""),
        new("bluetooth", "Bluetooth", "Tools", ActionKind.Toggle, ""),
        new("wifi", "Wi-Fi", "Tools", ActionKind.Toggle, ""),
        new("clear-shelf", "Clear shelf", "Tools", ActionKind.Button, "", "", false),
        new("clear-clipboard", "Clear clipboard history", "Tools", ActionKind.Button, "", "", false),
        new("settings", "Open settings", "Tools", ActionKind.Button, "", "Ctrl+Alt+OemComma"),
        new("quit", "Quit Orb", "Tools", ActionKind.Button, "", "", false),
    ];

    private static readonly Dictionary<string, ActionDef> ById = All.ToDictionary(a => a.Id);

    public static ActionDef? Get(string id) => ById.GetValueOrDefault(id);

    public static OrbColor Tint(ActionDef action) => OrbColor.Parse(action.Id switch
    {
        "shelf" or "keep-awake" or "effects" => "#FF9F0A",
        "clipboard" or "stats" => "#30D158",
        "calendar" or "timer-stop" or "mic-mute" => "#FF453A",
        "wifi" or "bluetooth" or "network-speed" => "#0A84FF",
        "screenshot" or "cycle-theme" => "#BF5AF2",
        "dark-mode" => "#5E5CE6",
        "lock" or "settings" or "hide-island" => "#8E8E93",
        _ => action.Group switch
        {
            "Media" => "#FF375F",
            "Focus" => "#5E5CE6",
            "Timer" => "#FF9F0A",
            "Tools" => "#30B0C7",
            _ => "#0A84FF",
        },
    }, OrbColor.White);
}

public sealed record EffectEventDef(string Id, string Title, string Color, bool DefaultOn, EffectStyle Style);

public static class EffectEvents
{
    public static readonly IReadOnlyList<EffectEventDef> All =
    [
        new("notification", "Notification arrives", "#0A84FF", true, EffectStyle.Bloom),
        new("calendar", "Meeting about to start", "#FF9F0A", true, EffectStyle.Halo),
        new("download", "Download finishes", "#30D158", true, EffectStyle.Stardust),
        new("timer", "Timer ends", "#FF9F0A", true, EffectStyle.Halo),
        new("power", "Charger connected or removed", "#30D158", true, EffectStyle.Streaks),
        new("bluetooth", "Bluetooth device connects", "#5E9EFF", true, EffectStyle.Liquid),
        new("drop", "File added to the shelf", "#BF5AF2", true, EffectStyle.Liquid),
        new("track", "Track changes", "#FF375F", false, EffectStyle.Aurora),
        new("clipboard", "Something is copied", "#64D2FF", false, EffectStyle.Bloom),
        new("mic", "Microphone muted or unmuted", "#FF453A", false, EffectStyle.Bloom),
        new("test", "Preview", "#0A84FF", true, EffectStyle.Halo),
    ];

    private static readonly Dictionary<string, EffectEventDef> ById = All.ToDictionary(e => e.Id);

    public static EffectEventDef? Get(string id) => ById.GetValueOrDefault(id);
}

public static class KeyChord
{
    [Flags]
    public enum Mods : uint
    {
        None = 0,
        Alt = 1,
        Ctrl = 2,
        Shift = 4,
        Win = 8,
    }

    private static readonly Dictionary<string, uint> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Space"] = 0x20, ["Enter"] = 0x0D, ["Tab"] = 0x09, ["Escape"] = 0x1B, ["Back"] = 0x08,
        ["PageUp"] = 0x21, ["PageDown"] = 0x22, ["End"] = 0x23, ["Home"] = 0x24,
        ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28,
        ["Insert"] = 0x2D, ["Delete"] = 0x2E,
        ["OemComma"] = 0xBC, ["OemPeriod"] = 0xBE, ["OemMinus"] = 0xBD, ["OemPlus"] = 0xBB,
        ["OemQuestion"] = 0xBF, ["OemSemicolon"] = 0xBA, ["OemQuotes"] = 0xDE, ["OemOpenBrackets"] = 0xDB,
        ["OemCloseBrackets"] = 0xDD, ["OemPipe"] = 0xDC, ["OemTilde"] = 0xC0,
    };

    private static readonly (string Name, string Symbol)[] Symbols =
    [
        ("OemComma", ","), ("OemPeriod", "."), ("OemMinus", "-"), ("OemPlus", "="), ("OemQuestion", "/"),
        ("OemSemicolon", ";"), ("OemQuotes", "'"), ("OemOpenBrackets", "["), ("OemCloseBrackets", "]"),
        ("OemPipe", "\\"), ("OemTilde", "`"),
    ];

    public static bool TryParse(string? text, out Mods mods, out uint vk)
    {
        mods = Mods.None;
        vk = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        foreach (var raw in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl" or "control":
                    mods |= Mods.Ctrl;
                    break;
                case "alt":
                    mods |= Mods.Alt;
                    break;
                case "shift":
                    mods |= Mods.Shift;
                    break;
                case "win" or "windows":
                    mods |= Mods.Win;
                    break;
                default:
                    if (!TryKey(raw, out vk)) return false;
                    break;
            }
        }
        return vk != 0 && mods != Mods.None;
    }

    private static bool TryKey(string name, out uint vk)
    {
        vk = 0;
        if (Named.TryGetValue(name, out vk)) return true;
        if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0]))
        {
            vk = char.ToUpperInvariant(name[0]);
            return true;
        }
        if (name.Length is 2 or 3 && (name[0] is 'F' or 'f') && int.TryParse(name.AsSpan(1), out var n) && n is >= 1 and <= 24)
        {
            vk = (uint)(0x6F + n);
            return true;
        }
        return false;
    }

    public static string Display(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var result = text;
        foreach (var (name, symbol) in Symbols) result = result.Replace(name, symbol);
        return result.Replace("+", " + ");
    }
}
