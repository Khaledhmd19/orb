using Orb.Core;
using Orb.Native;

namespace Orb.Services;

internal sealed record DownloadInfo(string Id, string Name, string Path, long Bytes, float Speed, bool Completed, string Folder);

internal sealed class DownloadWatcher : IDisposable
{
    private const string TelegramFolder = "Telegram Desktop";
    private static readonly string[] PartialExtensions = [".crdownload", ".part", ".partial", ".download", ".opdownload", ".fdmdownload", ".filepart", ".!ut", ".aria2"];
    private static readonly TimeSpan StallAfter = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan SettleAfter = TimeSpan.FromSeconds(2.5);

    private sealed class Tracked
    {
        public string Id = "";
        public string Path = "";
        public bool Partial;
        public bool Announced;
        public int Growths;
        public long LastBytes;
        public DateTime LastTime = DateTime.UtcNow;
        public DateTime LastGrowth;
        public DateTime LastProbe;
        public bool Held;
        public float Speed;
        public int Missing;
    }

    private readonly object _gate = new();
    private readonly Dictionary<string, Tracked> _tracked = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<FileSystemWatcher> _watchers = [];
    private Timer? _timer;
    private int _polling;

    public event Action<DownloadInfo>? Progress;
    public event Action<DownloadInfo>? Completed;
    public event Action<string>? Cancelled;

    public static string? DefaultFolder() => Shell32X.KnownFolder(Shell32X.FolderDownloads);

    public void Configure(bool enabled, bool telegram, IEnumerable<string> folders)
    {
        List<string> shown;
        lock (_gate) shown = _tracked.Values.Where(t => t.Announced).Select(t => t.Id).ToList();
        Stop();
        foreach (var id in shown) Cancelled?.Invoke(id);
        if (!enabled) return;
        var list = new List<string>();
        if (DefaultFolder() is { } d)
        {
            list.Add(d);
            if (telegram) list.Add(System.IO.Path.Combine(d, TelegramFolder));
        }
        list.AddRange(folders.Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f.Trim().TrimEnd('\\', '/')));
        foreach (var folder in list.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(folder)) continue;
            try
            {
                var growing = telegram && string.Equals(System.IO.Path.GetFileName(folder), TelegramFolder, StringComparison.OrdinalIgnoreCase);
                var watcher = new FileSystemWatcher(folder)
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
                    IncludeSubdirectories = false,
                    InternalBufferSize = 32768,
                    EnableRaisingEvents = true,
                };
                watcher.Created += (_, e) => OnSeen(e.FullPath, fresh: true, growing);
                watcher.Changed += (_, e) => OnSeen(e.FullPath, fresh: false, growing: false);
                watcher.Renamed += OnRenamed;
                _watchers.Add(watcher);
                foreach (var file in Directory.EnumerateFiles(folder))
                {
                    if (IsPartial(file)) OnSeen(file, fresh: false, growing: false);
                }
            }
            catch (Exception ex)
            {
                Log.Error("downloads.watch", ex);
            }
        }
        _timer = new Timer(_ => Poll(), null, 700, 700);
    }

    private static bool IsPartial(string path)
    {
        var ext = System.IO.Path.GetExtension(path);
        return PartialExtensions.Any(p => string.Equals(p, ext, StringComparison.OrdinalIgnoreCase));
    }

    private void OnSeen(string path, bool fresh, bool growing)
    {
        var partial = IsPartial(path);
        if (!partial && !growing) return;
        lock (_gate)
        {
            if (_tracked.ContainsKey(path)) return;
            _tracked[path] = new Tracked
            {
                Id = path,
                Path = path,
                Partial = partial,
                LastBytes = fresh ? 0 : Length(path),
                LastGrowth = fresh ? DateTime.UtcNow : DateTime.MinValue,
            };
        }
    }

    private static long Length(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private void OnRenamed(object sender, RenamedEventArgs e)
    {
        var oldPartial = IsPartial(e.OldFullPath);
        var newPartial = IsPartial(e.FullPath);
        Tracked? state;
        lock (_gate)
        {
            _tracked.Remove(e.OldFullPath, out state);
            if (state is not null && (newPartial || !oldPartial))
            {
                state.Path = e.FullPath;
                _tracked[e.FullPath] = state;
                return;
            }
        }
        if (oldPartial && !newPartial)
        {
            Completed?.Invoke(Finished(state?.Id ?? e.OldFullPath, e.FullPath, state?.Speed ?? 0));
        }
        else if (!oldPartial && newPartial)
        {
            OnSeen(e.FullPath, fresh: true, growing: false);
        }
    }

    private static DownloadInfo Finished(string id, string path, float speed) =>
        new(id, System.IO.Path.GetFileName(path), path, Length(path), speed, true, System.IO.Path.GetDirectoryName(path) ?? "");

    private void Poll()
    {
        if (Interlocked.Exchange(ref _polling, 1) == 1) return;
        try
        {
            List<Tracked> snapshot;
            lock (_gate) snapshot = [.. _tracked.Values];
            foreach (var t in snapshot)
            {
                try
                {
                    Check(t);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        finally
        {
            Volatile.Write(ref _polling, 0);
        }
    }

    private bool Drop(Tracked t)
    {
        lock (_gate) return _tracked.Remove(t.Path);
    }

    private void Check(Tracked t)
    {
        var info = new FileInfo(t.Path);
        if (!info.Exists)
        {
            if (++t.Missing >= 3 && Drop(t) && t.Announced) Cancelled?.Invoke(t.Id);
            return;
        }
        t.Missing = 0;
        var now = DateTime.UtcNow;
        var seconds = Math.Max(0.2, (now - t.LastTime).TotalSeconds);
        var delta = Math.Max(0, info.Length - t.LastBytes);
        var instant = delta / (float)seconds;
        t.Speed = t.Speed <= 0 ? instant : t.Speed * 0.6f + instant * 0.4f;
        t.LastBytes = info.Length;
        t.LastTime = now;
        if (delta > 0)
        {
            t.LastGrowth = now;
            t.Growths++;
        }

        if (t.Partial) CheckPartial(t, info, now);
        else CheckGrowing(t, info, now);
    }

    private void CheckPartial(Tracked t, FileInfo info, DateTime now)
    {
        var live = now - t.LastGrowth < StallAfter || IsHeld(t, now);
        if (live && (t.Announced || info.Length > 0))
        {
            t.Announced = true;
            Report(t, info);
        }
        else if (!live && t.Announced)
        {
            t.Announced = false;
            Cancelled?.Invoke(t.Id);
        }
    }

    private void CheckGrowing(Tracked t, FileInfo info, DateTime now)
    {
        if (now - t.LastGrowth < SettleAfter)
        {
            if (t.Growths < 2) return;
            t.Announced = true;
            Report(t, info);
            return;
        }
        if (now - t.LastGrowth < StallAfter && IsHeld(t, now)) return;
        if (Drop(t) && t.Announced) Completed?.Invoke(Finished(t.Id, t.Path, t.Speed));
    }

    private void Report(Tracked t, FileInfo info) =>
        Progress?.Invoke(new DownloadInfo(t.Id, t.Partial ? DisplayName(t.Path) : info.Name, t.Path, info.Length, t.Speed, false, info.DirectoryName ?? ""));

    private static bool IsHeld(Tracked t, DateTime now)
    {
        if (now - t.LastProbe < TimeSpan.FromSeconds(5)) return t.Held;
        t.LastProbe = now;
        try
        {
            using var probe = new FileStream(t.Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            t.Held = false;
        }
        catch (IOException)
        {
            t.Held = true;
        }
        return t.Held;
    }

    public static string DisplayName(string partialPath)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(partialPath);
        return name.StartsWith("Unconfirmed", StringComparison.OrdinalIgnoreCase) ? L.T("Download") : name;
    }

    private void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
        lock (_gate) _tracked.Clear();
    }

    public void Dispose() => Stop();
}
