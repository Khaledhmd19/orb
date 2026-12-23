using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Orb.Core;

public sealed class SettingsStore : IDisposable
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new EffectStyleConverter(), new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private FileSystemWatcher? _watcher;
    private Timer? _debounce;
    private DateTime _lastOwnWriteUtc;

    private static readonly string? Override = Environment.GetEnvironmentVariable("ORB_DATA");

    public static bool IsSandbox => !string.IsNullOrWhiteSpace(Override);

    public static string Directory { get; } = IsSandbox
        ? Path.GetFullPath(Override!)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Orb");

    public static string FilePath { get; } = Path.Combine(Directory, "settings.json");

    public event Action<OrbSettings>? Changed;

    public static OrbSettings? Parse(string json) =>
        FromNode(JsonNode.Parse(json, new JsonNodeOptions { PropertyNameCaseInsensitive = true }, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }));

    public static OrbSettings? FromNode(JsonNode? node)
    {
        var settings = node.Deserialize<OrbSettings>(JsonOptions);
        if (node is null || settings is null) return null;
        var version = node["version"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : 1;
        if (version >= OrbSettings.CurrentVersion) return settings;
        if (version < 4) UpgradeMuted(node, settings.Notifications);
        if (version < 3) UpgradeEffects(settings.Effects);
        if (version < 2) UpgradeLayout(node, settings);
        settings.Version = OrbSettings.CurrentVersion;
        return settings;
    }

    private static void UpgradeMuted(JsonNode node, NotificationSettings notifications)
    {
        if (node["notifications"]?["mutedApps"] is not JsonArray muted) return;
        foreach (var item in muted)
        {
            if (item is JsonValue v && v.TryGetValue<string>(out var app) && !string.IsNullOrWhiteSpace(app)) notifications.Mute(app);
        }
    }

    private static void UpgradeEffects(EffectSettings effects)
    {
        if (effects.Style == EffectStyle.Aurora) effects.Style = EffectStyle.Auto;
        foreach (var e in effects.Events.Values)
        {
            if (e.Style == EffectStyle.Aurora) e.Style = EffectStyle.Halo;
        }
    }

    private static void UpgradeLayout(JsonNode node, OrbSettings settings)
    {
        var speedOff = node["stats"]?["bandwidth"] is JsonValue b && b.TryGetValue<string>(out var mode) && string.Equals(mode, "off", StringComparison.OrdinalIgnoreCase);
        settings.Behavior.IdleContent = speedOff ? IdleContent.Nothing : IdleContent.NetworkSpeed;
        settings.Downloads.DetectNetworkActivity = false;
        settings.QuickActions.Layout = QuickGrid.UpgradeRows(settings.QuickActions.Layout, settings.QuickActions.Hidden);
    }

    public OrbSettings Load() => TryRead() ?? new OrbSettings();

    private static OrbSettings? TryRead()
    {
        for (var attempt = 0; attempt < 5 && File.Exists(FilePath); attempt++)
        {
            try
            {
                using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                return Parse(reader.ReadToEnd());
            }
            catch (JsonException)
            {
                if (attempt == 4) KeepBroken();
                Thread.Sleep(40);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(40);
            }
        }
        return null;
    }

    private static void KeepBroken()
    {
        try
        {
            File.Copy(FilePath, Path.Combine(Directory, "settings.broken.json"), overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void Save(OrbSettings settings)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, json);
        _lastOwnWriteUtc = DateTime.UtcNow;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(temp, FilePath, overwrite: true);
                return;
            }
            catch (IOException) when (attempt < 8)
            {
                Thread.Sleep(40);
            }
        }
    }

    public void Watch()
    {
        System.IO.Directory.CreateDirectory(Directory);
        _debounce = new Timer(_ => Reload(), null, Timeout.Infinite, Timeout.Infinite);
        _watcher = new FileSystemWatcher(Directory, "settings.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true,
        };
        _watcher.Changed += (_, _) => _debounce.Change(60, Timeout.Infinite);
        _watcher.Created += (_, _) => _debounce.Change(60, Timeout.Infinite);
        _watcher.Renamed += (_, _) => _debounce.Change(60, Timeout.Infinite);
    }

    private void Reload()
    {
        if ((DateTime.UtcNow - _lastOwnWriteUtc).TotalMilliseconds < 250) return;
        if (TryRead() is { } settings) Changed?.Invoke(settings);
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounce?.Dispose();
    }
}
