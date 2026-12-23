using System.Runtime.InteropServices;

namespace Orb.Services;

internal sealed unsafe partial class GpuMeter : IDisposable
{
    private const string CounterPath = @"\GPU Engine(*)\Utilization Percentage";
    private const uint PDH_FMT_DOUBLE = 0x00000200;
    private const uint PDH_MORE_DATA = 0x800007D2;

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct CounterItem
    {
        [FieldOffset(0)] public char* Name;
        [FieldOffset(8)] public uint Status;
        [FieldOffset(16)] public double Value;
    }

    private nint _query;
    private nint _counter;
    private bool _failed;
    private bool _primed;
    private byte[] _buffer = new byte[32 * 1024];
    private readonly Dictionary<string, double> _engines = [];

    public float? Read()
    {
        if (_failed) return null;
        if (_query == 0 && !Open()) return null;
        if (PdhCollectQueryData(_query) != 0) return null;
        if (!_primed)
        {
            _primed = true;
            return null;
        }
        var size = (uint)_buffer.Length;
        uint result;
        uint count;
        fixed (byte* p = _buffer) result = PdhGetFormattedCounterArray(_counter, PDH_FMT_DOUBLE, ref size, out count, p);
        if (result == PDH_MORE_DATA)
        {
            _buffer = new byte[size + 8192];
            size = (uint)_buffer.Length;
            fixed (byte* p = _buffer) result = PdhGetFormattedCounterArray(_counter, PDH_FMT_DOUBLE, ref size, out count, p);
        }
        if (result != 0) return null;
        _engines.Clear();
        fixed (byte* p = _buffer)
        {
            var items = (CounterItem*)p;
            for (var i = 0; i < count; i++)
            {
                if (items[i].Status > 1 || items[i].Value <= 0) continue;
                var name = new string(items[i].Name);
                var luid = name.IndexOf("luid", StringComparison.Ordinal);
                var engine = luid < 0 ? name : name[luid..];
                _engines[engine] = _engines.GetValueOrDefault(engine) + items[i].Value;
            }
        }
        return _engines.Count == 0 ? 0f : (float)Math.Clamp(_engines.Values.Max() / 100.0, 0, 1);
    }

    private bool Open()
    {
        if (PdhOpenQuery(0, 0, out _query) == 0 && PdhAddEnglishCounter(_query, CounterPath, 0, out _counter) == 0) return true;
        Log.Warn("gpu", "usage counter unavailable");
        _failed = true;
        Close();
        return false;
    }

    public void Close()
    {
        if (_query != 0) PdhCloseQuery(_query);
        _query = 0;
        _primed = false;
    }

    public void Dispose() => Close();

    [LibraryImport("pdh.dll", EntryPoint = "PdhOpenQueryW")]
    private static partial uint PdhOpenQuery(nint source, nint userData, out nint query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhAddEnglishCounter(nint query, string path, nint userData, out nint counter);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCollectQueryData(nint query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
    private static partial uint PdhGetFormattedCounterArray(nint counter, uint format, ref uint size, out uint count, byte* items);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCloseQuery(nint query);
}
