using System.Runtime.InteropServices;
using System.Text.Json;
using Orb.Core;
using Orb.Native;

namespace Orb.Services;

internal sealed class ClipEntry
{
    public string Text { get; set; } = "";
    public DateTime Utc { get; set; } = DateTime.UtcNow;
    public bool Pinned { get; set; }
    public string Source { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore]
    public string Preview
    {
        get
        {
            var single = Text.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Trim();
            return single.Length > 140 ? single[..140] : single;
        }
    }
}

internal sealed class ClipboardHistory
{
    private static readonly string FilePath = Path.Combine(SettingsStore.Directory, "clipboard.json");
    private readonly nint _hwnd;
    private readonly List<ClipEntry> _items = [];
    private readonly uint _excludeFormat = User32.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private readonly uint _historyFormat = User32.RegisterClipboardFormat("CanIncludeInClipboardHistory");
    private DateTime _selfWriteUntil;
    private bool _started;
    private ClipboardSettings _settings = new();

    public ClipboardHistory(nint hwnd)
    {
        _hwnd = hwnd;
    }

    public IReadOnlyList<ClipEntry> Items => _items;

    public int Version { get; private set; }

    public event Action<ClipEntry>? Captured;

    public void Configure(ClipboardSettings settings)
    {
        var wasPersisting = _settings.PersistHistory;
        _settings = settings;
        if (settings.Enabled && !_started)
        {
            _started = User32.AddClipboardFormatListener(_hwnd);
            if (settings.PersistHistory) Load();
        }
        else if (!settings.Enabled && _started)
        {
            User32.RemoveClipboardFormatListener(_hwnd);
            _started = false;
        }
        if (wasPersisting && !settings.PersistHistory) DeleteFile();
        else if (settings.PersistHistory && !wasPersisting) Save();
        Trim();
    }

    public void OnUpdate()
    {
        if (!_settings.Enabled || DateTime.UtcNow < _selfWriteUntil) return;
        try
        {
            var text = ReadText(out var skip);
            if (skip || string.IsNullOrWhiteSpace(text) || text.Length > 100_000) return;
            var source = OwnerName();
            if (_settings.IgnoredApps.Any(a => string.Equals(a, source, StringComparison.OrdinalIgnoreCase))) return;
            var existing = _items.FirstOrDefault(i => i.Text == text);
            ClipEntry entry;
            if (existing is not null)
            {
                _items.Remove(existing);
                existing.Utc = DateTime.UtcNow;
                entry = existing;
            }
            else
            {
                entry = new ClipEntry { Text = text, Source = source };
            }
            _items.Insert(0, entry);
            Trim();
            Commit();
            Captured?.Invoke(entry);
        }
        catch (Exception ex)
        {
            Log.Error("clipboard", ex);
        }
    }

    private string ReadText(out bool skip)
    {
        skip = false;
        if (!Open()) return "";
        try
        {
            if (User32.IsClipboardFormatAvailable(_excludeFormat))
            {
                skip = true;
                return "";
            }
            if (User32.IsClipboardFormatAvailable(_historyFormat))
            {
                var handle = User32.GetClipboardData(_historyFormat);
                if (handle != 0)
                {
                    var data = Kernel32X.GlobalLock(handle);
                    if (data != 0)
                    {
                        var value = Marshal.ReadInt32(data);
                        Kernel32X.GlobalUnlock(handle);
                        if (value == 0)
                        {
                            skip = true;
                            return "";
                        }
                    }
                }
            }
            if (!User32.IsClipboardFormatAvailable(User32.CF_UNICODETEXT)) return "";
            var h = User32.GetClipboardData(User32.CF_UNICODETEXT);
            if (h == 0) return "";
            var ptr = Kernel32X.GlobalLock(h);
            if (ptr == 0) return "";
            try
            {
                return Marshal.PtrToStringUni(ptr) ?? "";
            }
            finally
            {
                Kernel32X.GlobalUnlock(h);
            }
        }
        finally
        {
            User32.CloseClipboard();
        }
    }

    private bool Open()
    {
        for (var i = 0; i < 6; i++)
        {
            if (User32.OpenClipboard(_hwnd)) return true;
            Thread.Sleep(15);
        }
        return false;
    }

    private static string OwnerName()
    {
        var owner = User32.GetClipboardOwner();
        if (owner == 0) return "";
        User32.GetWindowThreadProcessId(owner, out var pid);
        return Kernel32X.ProcessName(pid) ?? "";
    }

    public bool SetText(string text)
    {
        if (!Open()) return false;
        try
        {
            _selfWriteUntil = DateTime.UtcNow.AddMilliseconds(600);
            User32.EmptyClipboard();
            var bytes = (text.Length + 1) * 2;
            var handle = Kernel32X.GlobalAlloc(Kernel32X.GMEM_MOVEABLE, (nuint)bytes);
            if (handle == 0) return false;
            var ptr = Kernel32X.GlobalLock(handle);
            Marshal.Copy((text + "\0").ToCharArray(), 0, ptr, text.Length + 1);
            Kernel32X.GlobalUnlock(handle);
            if (User32.SetClipboardData(User32.CF_UNICODETEXT, handle) == 0)
            {
                Kernel32X.GlobalFree(handle);
                return false;
            }
            return true;
        }
        finally
        {
            User32.CloseClipboard();
        }
    }

    public void Use(ClipEntry entry, bool paste)
    {
        if (!SetText(entry.Text)) return;
        _items.Remove(entry);
        entry.Utc = DateTime.UtcNow;
        _items.Insert(0, entry);
        Commit();
        if (paste)
        {
            Task.Run(async () =>
            {
                await Task.Delay(180);
                User32.Chord(User32.VK_CONTROL, 'V');
            });
        }
    }

    public void Remove(ClipEntry entry)
    {
        if (_items.Remove(entry)) Commit();
    }

    public void TogglePin(ClipEntry entry)
    {
        entry.Pinned = !entry.Pinned;
        _items.Remove(entry);
        var index = entry.Pinned ? 0 : _items.Count(i => i.Pinned);
        _items.Insert(Math.Min(index, _items.Count), entry);
        Commit();
    }

    public void Clear()
    {
        _items.RemoveAll(i => !i.Pinned);
        Commit();
    }

    private void Trim()
    {
        var max = Math.Max(5, _settings.MaxItems);
        while (_items.Count > max)
        {
            var index = _items.FindLastIndex(i => !i.Pinned);
            if (index < 0) break;
            _items.RemoveAt(index);
        }
    }

    private void Commit()
    {
        Version++;
        if (_settings.PersistHistory) Save();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return;
            var loaded = JsonSerializer.Deserialize<List<ClipEntry>>(File.ReadAllText(FilePath), SettingsStore.JsonOptions);
            if (loaded is null) return;
            _items.Clear();
            _items.AddRange(loaded);
            Version++;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Error("clipboard.load", ex);
        }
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
            Log.Error("clipboard.save", ex);
        }
    }

    private static void DeleteFile()
    {
        try
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("clipboard.delete", ex);
        }
    }

    public void Shutdown()
    {
        if (_started) User32.RemoveClipboardFormatListener(_hwnd);
        _started = false;
    }
}
