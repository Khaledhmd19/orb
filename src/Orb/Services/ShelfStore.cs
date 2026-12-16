using System.Text.Json;
using Orb.Core;
using Orb.Native;

namespace Orb.Services;

internal sealed class ShelfItem
{
    public string Path { get; set; } = "";
    public DateTime AddedUtc { get; set; } = DateTime.UtcNow;

    [System.Text.Json.Serialization.JsonIgnore]
    public string Name => System.IO.Path.GetFileName(Path.TrimEnd('\\', '/')) is { Length: > 0 } n ? n : Path;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Exists => File.Exists(Path) || Directory.Exists(Path);
}

internal sealed class ShelfStore
{
    private static readonly string FilePath = System.IO.Path.Combine(SettingsStore.Directory, "shelf.json");
    private readonly List<ShelfItem> _items = [];

    public IReadOnlyList<ShelfItem> Items => _items;

    public int Version { get; private set; }

    public event Action? Changed;

    public void Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var loaded = JsonSerializer.Deserialize<List<ShelfItem>>(File.ReadAllText(FilePath), SettingsStore.JsonOptions);
            if (loaded is null) return;
            _items.Clear();
            _items.AddRange(loaded.Where(i => !string.IsNullOrWhiteSpace(i.Path)));
            Version++;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Error("shelf.load", ex);
        }
    }

    public int Add(IEnumerable<string> paths, int max)
    {
        var added = 0;
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            if (_items.Any(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase))) continue;
            _items.Insert(0, new ShelfItem { Path = path });
            added++;
        }
        while (_items.Count > Math.Max(1, max)) _items.RemoveAt(_items.Count - 1);
        if (added > 0) Commit();
        return added;
    }

    public int Remove(ShelfItem item)
    {
        var index = _items.IndexOf(item);
        if (index < 0) return -1;
        _items.RemoveAt(index);
        Commit();
        return index;
    }

    public void Restore(IEnumerable<(ShelfItem Item, int Index)> removed)
    {
        foreach (var (item, index) in removed.OrderBy(x => x.Index))
        {
            _items.Insert(Math.Min(index, _items.Count), item);
        }
        Commit();
    }

    public void Clear()
    {
        if (_items.Count == 0) return;
        _items.Clear();
        Commit();
    }

    private void Commit()
    {
        Version++;
        Changed?.Invoke();
        Save();
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.Directory);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(_items, SettingsStore.JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("shelf.save", ex);
        }
    }

    public static void Reveal(ShelfItem item)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{item.Path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("shelf.reveal", ex);
        }
    }

    public static void Open(ShelfItem item)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(item.Path) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
        }
        catch (Exception ex)
        {
            Log.Error("shelf.open", ex);
        }
    }
}

internal sealed class ThumbnailCache
{
    private readonly Dictionary<string, (byte[] Pixels, int Width, int Height)?> _ready = [];
    private readonly HashSet<string> _pending = [];
    private readonly UiDispatcher _ui;

    public ThumbnailCache(UiDispatcher ui)
    {
        _ui = ui;
    }

    public event Action<string>? Loaded;

    public (byte[] Pixels, int Width, int Height)? Get(string path)
    {
        if (_ready.TryGetValue(path, out var cached)) return cached;
        if (_pending.Add(path))
        {
            Task.Run(() =>
            {
                var result = DragDrop.Thumbnail(path, 128);
                _ui.Post(() =>
                {
                    _pending.Remove(path);
                    _ready[path] = result;
                    Loaded?.Invoke(path);
                });
            });
        }
        return null;
    }
}
