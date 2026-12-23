using System.Diagnostics;
using Microsoft.Win32;

namespace Orb.Services;

internal sealed record PrivacyUse(IReadOnlyList<string> Microphone, IReadOnlyList<string> Camera)
{
    public static readonly PrivacyUse None = new([], []);

    public bool Any => Microphone.Count > 0 || Camera.Count > 0;

    public bool Same(PrivacyUse other) => Microphone.SequenceEqual(other.Microphone) && Camera.SequenceEqual(other.Camera);
}

internal sealed class PrivacyWatcher : IDisposable
{
    private const string StoreKey = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
    private readonly DateTime _booted = DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
    private Timer? _timer;
    private bool _enabled;

    public PrivacyUse Current { get; private set; } = PrivacyUse.None;

    public event Action<PrivacyUse>? Changed;

    public void Configure(bool enabled)
    {
        if (enabled == _enabled) return;
        _enabled = enabled;
        _timer?.Dispose();
        _timer = enabled ? new Timer(_ => Poll(), null, 0, 1500) : null;
        if (!enabled) Update(PrivacyUse.None);
    }

    private void Poll()
    {
        try
        {
            if (_enabled) Update(new PrivacyUse(Read("microphone"), Read("webcam")));
        }
        catch (Exception ex)
        {
            Log.Error("privacy", ex);
        }
    }

    private void Update(PrivacyUse use)
    {
        if (use.Same(Current)) return;
        Current = use;
        Changed?.Invoke(use);
    }

    private List<string> Read(string capability)
    {
        var apps = new List<string>();
        using var root = Registry.CurrentUser.OpenSubKey(StoreKey + capability);
        if (root is null) return apps;
        foreach (var name in root.GetSubKeyNames())
        {
            using var key = root.OpenSubKey(name);
            if (key is null) continue;
            if (name != "NonPackaged")
            {
                if (InUse(key)) Add(apps, PackageName(name));
                continue;
            }
            foreach (var path in key.GetSubKeyNames())
            {
                using var app = key.OpenSubKey(path);
                if (app is null || !InUse(app)) continue;
                var exe = Path.GetFileNameWithoutExtension(path.Replace('#', '\\'));
                if (IsRunning(exe)) Add(apps, FriendlyName(path.Replace('#', '\\'), exe));
            }
        }
        apps.Sort(StringComparer.OrdinalIgnoreCase);
        return apps;
    }

    private static void Add(List<string> apps, string name)
    {
        if (!apps.Contains(name)) apps.Add(name);
    }

    private bool InUse(RegistryKey key)
    {
        if (key.GetValue("LastUsedTimeStart") is not long start || start <= 0) return false;
        if (key.GetValue("LastUsedTimeStop") is long stop && stop != 0) return false;
        return DateTime.FromFileTimeUtc(start) >= _booted;
    }

    private static bool IsRunning(string exe)
    {
        var processes = Process.GetProcessesByName(exe);
        foreach (var p in processes) p.Dispose();
        return processes.Length > 0;
    }

    private static string PackageName(string family)
    {
        var name = family.Split('_')[0];
        return name.Split('.')[^1] is { Length: > 2 } last ? last : name;
    }

    private static string FriendlyName(string path, string exe) => AppNames.For(path) ?? exe;

    public void Dispose()
    {
        _enabled = false;
        _timer?.Dispose();
    }
}
