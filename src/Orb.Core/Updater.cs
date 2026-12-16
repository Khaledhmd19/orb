using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;

namespace Orb.Core;

public enum UpdateStage { Idle, Checking, Current, Available, Downloading, Ready, Installing, Failed }

public sealed class Updater
{
    private const int MaxManifestBytes = 1024 * 1024;
    private const int DownloadAttempts = 4;
    private static readonly HttpClient Http = new(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15), PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = Timeout.InfiniteTimeSpan };
    private readonly SemaphoreSlim _gate = new(1, 1);

    public static Version Current { get; } = Trim(Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0));

    public static bool IsInstalled { get; } = File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    public Updater()
    {
        try
        {
            if (File.Exists(UpdateState.ManifestPath)) Manifest = UpdateFeed.Read(File.ReadAllText(UpdateState.ManifestPath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        if (HasUpdate) Stage = IsDownloaded() ? UpdateStage.Ready : UpdateStage.Available;
        else Clean();
    }

    public UpdateStage Stage { get; private set; }
    public UpdateManifest? Manifest { get; private set; }
    public double Progress { get; private set; }
    public string? Error { get; private set; }

    public event Action? Changed;

    public bool HasUpdate => Manifest is { } m && Parse(m.Version) > Current;

    public IReadOnlyList<UpdateRelease> NewReleases => Manifest?.Releases.Where(r => Parse(r.Version) > Current && Parse(r.Version) <= Parse(Manifest.Version)).OrderByDescending(r => Parse(r.Version)).ToList() ?? [];

    public UpdateRelease? CurrentRelease => Manifest?.Releases.FirstOrDefault(r => Parse(r.Version) == Current);

    private static string InstallerPath(UpdateManifest manifest) => Path.Combine(UpdateState.Directory, manifest.File);

    public async Task<bool> CheckAsync()
    {
        await _gate.WaitAsync();
        try
        {
            Set(UpdateStage.Checking);
            var text = await FetchManifestAsync();
            if (UpdateFeed.Read(text) is not { } manifest) return Fail("The update information didn't pass the safety check.");
            if (Manifest is null || Parse(manifest.Version) >= Parse(Manifest.Version))
            {
                Manifest = manifest;
                UpdateState.Write(UpdateState.ManifestPath, text);
            }
            UpdateState.Change(s => s.LastCheckUtc = DateTime.UtcNow);
            Set(!HasUpdate ? UpdateStage.Current : IsDownloaded() ? UpdateStage.Ready : UpdateStage.Available);
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            return Fail("Couldn't check for updates. Try again later.");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> DownloadAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (Manifest is not { } manifest || !HasUpdate) return false;
            Progress = 0;
            Set(UpdateStage.Downloading);
            Directory.CreateDirectory(UpdateState.Directory);
            await using var guard = await LockAsync();
            if (!IsDownloaded())
            {
                var path = InstallerPath(manifest);
                var partial = $"{path}.{manifest.Sha256[..8]}.partial";
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        await FetchFileAsync(UpdateFeed.FileUrl(manifest), partial, manifest.Size);
                        break;
                    }
                    catch (Exception ex) when (attempt < DownloadAttempts && ex is HttpRequestException or IOException or OperationCanceledException)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(2 * attempt));
                    }
                }
                if (!Matches(partial, manifest))
                {
                    File.Delete(partial);
                    return Fail("The download didn't pass the safety check, so it wasn't installed.");
                }
                File.Move(partial, path, overwrite: true);
            }
            Progress = 1;
            Set(UpdateStage.Ready);
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or UnauthorizedAccessException)
        {
            return Fail("The download didn't finish. Check your connection and try again.");
        }
        finally
        {
            _gate.Release();
        }
    }

    public bool Install(bool openSettings, bool startApp)
    {
        if (Manifest is not { } manifest || !IsInstalled || !_gate.Wait(0)) return false;
        try
        {
            if (!IsDownloaded()) return Fail("The download didn't pass the safety check, so it wasn't installed.");
            UpdateState.Change(s =>
            {
                s.Attempts = s.AttemptVersion == manifest.Version ? s.Attempts + 1 : 1;
                s.AttemptVersion = manifest.Version;
            });
            var info = new ProcessStartInfo(InstallerPath(manifest)) { UseShellExecute = false };
            foreach (var argument in new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/UPDATE=1", $"/OPENSETTINGS={(openSettings ? 1 : 0)}", $"/STARTAPP={(startApp ? 1 : 0)}", $"/DIR={AppContext.BaseDirectory.TrimEnd('\\')}", $"/LOG={Path.Combine(UpdateState.Directory, "install.log")}" }) info.ArgumentList.Add(argument);
            var process = Process.Start(info);
            Set(UpdateStage.Installing);
            if (process is not null) _ = WatchAsync(process);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return Fail("Windows blocked the installer. You can download it from the website instead.");
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task WatchAsync(Process process)
    {
        using (process) await process.WaitForExitAsync();
        await Task.Delay(1500);
        if (Stage == UpdateStage.Installing) Fail("The update didn't install. Try again, or download it from the website.");
    }

    private bool Fail(string error)
    {
        Error = error;
        Set(UpdateStage.Failed);
        return false;
    }

    private void Set(UpdateStage stage)
    {
        Stage = stage;
        if (stage != UpdateStage.Failed) Error = null;
        Changed?.Invoke();
    }

    private static async Task<string> FetchManifestAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var response = await Http.GetAsync(UpdateFeed.ManifestUrl, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var memory = new MemoryStream();
        var buffer = new byte[16384];
        int read;
        while ((read = await stream.ReadAsync(buffer, timeout.Token)) > 0)
        {
            memory.Write(buffer, 0, read);
            if (memory.Length > MaxManifestBytes) throw new HttpRequestException("manifest too large");
        }
        return System.Text.Encoding.UTF8.GetString(memory.ToArray());
    }

    private async Task FetchFileAsync(string url, string partial, long size)
    {
        await using var file = new FileStream(partial, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        if (file.Length > size) file.SetLength(0);
        if (file.Length == size) return;
        using var stall = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (file.Length > 0) request.Headers.Range = new RangeHeaderValue(file.Length, null);
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stall.Token);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != HttpStatusCode.PartialContent) file.SetLength(0);
        file.Seek(0, SeekOrigin.End);
        await using var stream = await response.Content.ReadAsStreamAsync(stall.Token);
        var buffer = new byte[131072];
        var reported = 0L;
        int read;
        while ((read = await stream.ReadAsync(buffer, stall.Token)) > 0)
        {
            if (file.Length + read > size) throw new HttpRequestException("unexpected size");
            await file.WriteAsync(buffer.AsMemory(0, read), stall.Token);
            stall.CancelAfter(TimeSpan.FromSeconds(60));
            if (Environment.TickCount64 - reported < 120) continue;
            reported = Environment.TickCount64;
            Progress = (double)file.Length / size;
            Changed?.Invoke();
        }
        if (file.Length != size) throw new HttpRequestException("incomplete");
    }

    private static async Task<FileStream> LockAsync()
    {
        var path = Path.Combine(UpdateState.Directory, "download.lock");
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (Exception ex) when (attempt < 1200 && ex is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(500);
            }
        }
    }

    private bool IsDownloaded() => Manifest is { } manifest && Matches(InstallerPath(manifest), manifest);

    private static bool Matches(string path, UpdateManifest manifest)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length != manifest.Size) return false;
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).Equals(manifest.Sha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void Clean()
    {
        try
        {
            if (!Directory.Exists(UpdateState.Directory)) return;
            foreach (var file in Directory.EnumerateFiles(UpdateState.Directory).Where(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".partial", StringComparison.OrdinalIgnoreCase))) File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static Version Parse(string text) => Version.TryParse(text, out var version) ? Trim(version) : new Version(0, 0, 0);

    private static Version Trim(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
}
