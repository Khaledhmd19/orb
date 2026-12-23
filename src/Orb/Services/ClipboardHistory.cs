using System.Runtime.InteropServices;
using System.Text;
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
    public byte[]? Image { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public int Width { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public int Height { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string Preview
    {
        get
        {
            if (Image is not null) return $"{L.T("Image")} · {Width} × {Height}";
            var single = Text.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Trim();
            return single.Length > 140 ? single[..140] : single;
        }
    }
}

internal sealed class ClipboardHistory
{
    private const int MaxImages = 10;
    private const int MaxImageBytes = 96 * 1024 * 1024;
    private static readonly string FilePath = Path.Combine(SettingsStore.Directory, "clipboard.json");
    private static readonly string ClipFolder = Path.Combine(SettingsStore.Directory, "Clips");
    private readonly nint _hwnd;
    private readonly UiDispatcher _ui;
    private readonly List<ClipEntry> _items = [];
    private readonly uint _excludeFormat = User32.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
    private readonly uint _historyFormat = User32.RegisterClipboardFormat("CanIncludeInClipboardHistory");
    private readonly uint _pngFormat = User32.RegisterClipboardFormat("PNG");
    private DateTime _selfWriteUntil;
    private bool _started;
    private ClipboardSettings _settings = new();

    public ClipboardHistory(nint hwnd, UiDispatcher ui)
    {
        _hwnd = hwnd;
        _ui = ui;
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
            var source = OwnerName();
            if (_settings.IgnoredApps.Any(a => string.Equals(a, source, StringComparison.OrdinalIgnoreCase))) return;
            var text = ReadText(out var skip, out var image);
            if (skip) return;
            if (image is not null)
            {
                _ = CaptureImageAsync(image, source);
                return;
            }
            if (string.IsNullOrWhiteSpace(text) || text.Length > 100_000) return;
            var existing = _items.FirstOrDefault(i => i.Image is null && i.Text == text);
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

    private async Task CaptureImageAsync(byte[] source, string app)
    {
        try
        {
            var (png, width, height) = await Task.Run(() => ClipImage.EncodeAsync(source));
            _ui.Post(() =>
            {
                if (!_settings.Enabled || !_settings.Images) return;
                var entry = _items.FirstOrDefault(i => i.Image is { } bytes && bytes.AsSpan().SequenceEqual(png));
                if (entry is not null) _items.Remove(entry);
                else entry = new ClipEntry { Image = png, Width = width, Height = height, Source = app };
                entry.Utc = DateTime.UtcNow;
                _items.Insert(0, entry);
                Trim();
                Commit();
                Captured?.Invoke(entry);
            });
        }
        catch (Exception ex)
        {
            Log.Error("clipboard.image", ex);
        }
    }

    private static byte[]? ReadBytes(uint format)
    {
        var handle = User32.GetClipboardData(format);
        if (handle == 0) return null;
        var size = Kernel32X.GlobalSize(handle);
        if (size == 0 || size > MaxImageBytes) return null;
        var data = Kernel32X.GlobalLock(handle);
        if (data == 0) return null;
        try
        {
            var bytes = new byte[(int)size];
            Marshal.Copy(data, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            Kernel32X.GlobalUnlock(handle);
        }
    }

    private byte[]? ReadImage()
    {
        if (!_settings.Images || User32.IsClipboardFormatAvailable(User32.CF_HDROP)) return null;
        if (User32.IsClipboardFormatAvailable(_pngFormat) && ReadBytes(_pngFormat) is { } png) return png;
        return User32.IsClipboardFormatAvailable(User32.CF_DIB) && ReadBytes(User32.CF_DIB) is { } dib ? ClipImage.BitmapFile(dib) : null;
    }

    private string ReadText(out bool skip, out byte[]? image)
    {
        skip = false;
        image = null;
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
            if (!User32.IsClipboardFormatAvailable(User32.CF_UNICODETEXT))
            {
                image = ReadImage();
                return "";
            }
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

    public bool SetText(string text) => Write((User32.CF_UNICODETEXT, Encoding.Unicode.GetBytes(text + "\0")));

    public bool SetFiles(IReadOnlyList<string> paths)
    {
        const int HeaderSize = 20;
        var names = Encoding.Unicode.GetBytes(string.Join('\0', paths) + "\0\0");
        var data = new byte[HeaderSize + names.Length];
        data[0] = HeaderSize;
        data[16] = 1;
        names.CopyTo(data, HeaderSize);
        return Write((User32.CF_HDROP, data));
    }

    public static string? SaveFile(ClipEntry entry)
    {
        try
        {
            var text = entry.Text.Trim().Trim('"');
            if (entry.Image is null && Path.IsPathFullyQualified(text) && (File.Exists(text) || Directory.Exists(text))) return text;
            Directory.CreateDirectory(ClipFolder);
            var path = ShelfZip.FreePath(ClipFolder, $"Clip {entry.Utc.ToLocalTime():yyyy-MM-dd HH.mm.ss}", entry.Image is null ? ".txt" : ".png");
            if (entry.Image is { } image) File.WriteAllBytes(path, image);
            else File.WriteAllText(path, entry.Text);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("clipboard.file", ex);
            return null;
        }
    }

    public static void CleanFiles(IEnumerable<string> keep)
    {
        try
        {
            if (!Directory.Exists(ClipFolder)) return;
            var kept = keep.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var file in Directory.EnumerateFiles(ClipFolder, "Clip *"))
            {
                if (!kept.Contains(file)) File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("clipboard.clean", ex);
        }
    }

    private bool Write(params (uint Format, byte[] Data)[] formats)
    {
        if (!Open()) return false;
        try
        {
            _selfWriteUntil = DateTime.UtcNow.AddMilliseconds(600);
            User32.EmptyClipboard();
            var stored = false;
            foreach (var (format, data) in formats)
            {
                var handle = Kernel32X.GlobalAlloc(Kernel32X.GMEM_MOVEABLE, (nuint)data.Length);
                if (handle == 0) continue;
                var ptr = Kernel32X.GlobalLock(handle);
                Marshal.Copy(data, 0, ptr, data.Length);
                Kernel32X.GlobalUnlock(handle);
                if (User32.SetClipboardData(format, handle) != 0) stored = true;
                else Kernel32X.GlobalFree(handle);
            }
            return stored;
        }
        finally
        {
            User32.CloseClipboard();
        }
    }

    public void Use(ClipEntry entry, bool paste)
    {
        if (entry.Image is { } image)
        {
            _ = UseImageAsync(entry, image, paste);
            return;
        }
        if (SetText(entry.Text)) Used(entry, paste);
    }

    private async Task UseImageAsync(ClipEntry entry, byte[] image, bool paste)
    {
        try
        {
            var dib = await Task.Run(() => ClipImage.ToDibAsync(image));
            _ui.Post(() =>
            {
                if (Write((_pngFormat, image), (User32.CF_DIB, dib))) Used(entry, paste);
            });
        }
        catch (Exception ex)
        {
            Log.Error("clipboard.image", ex);
        }
    }

    private void Used(ClipEntry entry, bool paste)
    {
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
        if (!_settings.Images) _items.RemoveAll(i => i.Image is not null);
        while (_items.Count(i => i is { Image: not null, Pinned: false }) > MaxImages) _items.RemoveAt(_items.FindLastIndex(i => i is { Image: not null, Pinned: false }));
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
            File.WriteAllText(FilePath, JsonSerializer.Serialize(_items.Where(i => i.Image is null), SettingsStore.JsonOptions));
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
