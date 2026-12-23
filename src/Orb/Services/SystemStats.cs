using System.Net.NetworkInformation;
using Orb.Native;

namespace Orb.Services;

internal sealed class SystemStats : IDisposable
{
    public const int HistoryLength = 48;

    private readonly object _gate = new();
    private readonly float[] _down = new float[HistoryLength];
    private readonly float[] _up = new float[HistoryLength];
    private readonly float[] _cpu = new float[HistoryLength];
    private Timer? _timer;
    private long _lastRx;
    private long _lastTx;
    private ulong _lastIdle;
    private ulong _lastTotal;
    private DateTime _lastSample;
    private volatile bool _paused;
    private volatile bool _gpuWanted;
    private readonly GpuMeter _gpuMeter = new();

    public float DownBytesPerSec { get; private set; }
    public float UpBytesPerSec { get; private set; }
    public float Cpu { get; private set; }
    public float Memory { get; private set; }
    public float? Gpu { get; private set; }
    public double MemoryUsedGb { get; private set; }
    public double MemoryTotalGb { get; private set; }

    public event Action? Updated;

    public bool GpuWanted
    {
        get => _gpuWanted;
        set => _gpuWanted = value;
    }

    public void Start()
    {
        if (_timer is not null) return;
        _lastSample = DateTime.UtcNow;
        (_lastRx, _lastTx) = ReadNetwork();
        ReadCpu(out _lastIdle, out _lastTotal);
        _timer = new Timer(_ => Sample(), null, 1000, 1000);
    }

    public void SetPaused(bool paused)
    {
        if (paused == _paused) return;
        _paused = paused;
        if (!paused)
        {
            _lastSample = DateTime.UtcNow;
            (_lastRx, _lastTx) = ReadNetwork();
            ReadCpu(out _lastIdle, out _lastTotal);
        }
    }

    public void CopyHistory(float[] down, float[] up, float[] cpu)
    {
        lock (_gate)
        {
            _down.CopyTo(down, 0);
            _up.CopyTo(up, 0);
            _cpu.CopyTo(cpu, 0);
        }
    }

    private void Sample()
    {
        if (_paused) return;
        try
        {
            var now = DateTime.UtcNow;
            var seconds = Math.Max(0.2, (now - _lastSample).TotalSeconds);
            _lastSample = now;
            var (rx, tx) = ReadNetwork();
            var down = Math.Max(0, rx - _lastRx) / (float)seconds;
            var up = Math.Max(0, tx - _lastTx) / (float)seconds;
            _lastRx = rx;
            _lastTx = tx;

            ReadCpu(out var idle, out var total);
            var dTotal = total - _lastTotal;
            var dIdle = idle - _lastIdle;
            var cpu = dTotal == 0 ? 0f : Math.Clamp(1f - dIdle / (float)dTotal, 0f, 1f);
            _lastIdle = idle;
            _lastTotal = total;

            var mem = new MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (Kernel32X.GlobalMemoryStatusEx(ref mem))
            {
                Memory = mem.dwMemoryLoad / 100f;
                MemoryTotalGb = mem.ullTotalPhys / 1073741824.0;
                MemoryUsedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0;
            }

            if (_gpuWanted)
            {
                if (_gpuMeter.Read() is { } gpu) Gpu = gpu;
            }
            else
            {
                _gpuMeter.Close();
            }

            lock (_gate)
            {
                Push(_down, down);
                Push(_up, up);
                Push(_cpu, cpu);
            }
            DownBytesPerSec = down;
            UpBytesPerSec = up;
            Cpu = cpu;
            Updated?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Error("stats", ex);
        }
    }

    private static void Push(float[] buffer, float value)
    {
        Array.Copy(buffer, 1, buffer, 0, buffer.Length - 1);
        buffer[^1] = value;
    }

    private static (long Rx, long Tx) ReadNetwork()
    {
        long rx = 0;
        long tx = 0;
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2)) continue;
            var description = nic.Description;
            if (description.Contains("Virtual", StringComparison.OrdinalIgnoreCase) ||
                description.Contains("VPN", StringComparison.OrdinalIgnoreCase) ||
                description.Contains("WireGuard", StringComparison.OrdinalIgnoreCase) ||
                description.Contains("Wintun", StringComparison.OrdinalIgnoreCase) ||
                description.Contains("TAP-", StringComparison.OrdinalIgnoreCase) ||
                description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase) ||
                description.Contains("VMware", StringComparison.OrdinalIgnoreCase) ||
                description.Contains("Loopback", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var stats = nic.GetIPv4Statistics();
                rx += stats.BytesReceived;
                tx += stats.BytesSent;
            }
            catch (Exception)
            {
            }
        }
        return (rx, tx);
    }

    private static void ReadCpu(out ulong idle, out ulong total)
    {
        Kernel32X.GetSystemTimes(out var i, out var k, out var u);
        idle = i.Value;
        total = k.Value + u.Value;
    }

    public static string FormatSpeed(float bytesPerSec, bool bits)
    {
        var value = bits ? bytesPerSec * 8 : bytesPerSec;
        string[] units = bits ? ["b", "Kb", "Mb", "Gb"] : ["B", "KB", "MB", "GB"];
        var u = 0;
        while (value >= 1000 && u < units.Length - 1)
        {
            value /= 1024;
            u++;
        }
        var text = value >= 100 || u == 0 ? $"{value:0}" : value >= 10 ? $"{value:0.#}" : $"{value:0.0}";
        return $"{text} {units[u]}/s";
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var u = 0;
        while (value >= 1000 && u < units.Length - 1)
        {
            value /= 1024;
            u++;
        }
        return u == 0 ? $"{value:0} {units[u]}" : value >= 100 ? $"{value:0} {units[u]}" : $"{value:0.#} {units[u]}";
    }

    public void Dispose() => _timer?.Dispose();
}
