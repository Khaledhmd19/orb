using System.Management;

namespace Orb.Services;

internal sealed class BrightnessWatcher : IDisposable
{
    private ManagementEventWatcher? _watcher;

    public event Action<float>? Changed;

    public bool IsAvailable { get; private set; }

    public void Start()
    {
        _ = Task.Run(() =>
        {
            try
            {
                var scope = new ManagementScope(@"root\WMI");
                using (var searcher = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT CurrentBrightness FROM WmiMonitorBrightness")))
                {
                    IsAvailable = searcher.Get().Count > 0;
                }
                if (!IsAvailable) return;
                _watcher = new ManagementEventWatcher(scope, new EventQuery("SELECT * FROM WmiMonitorBrightnessEvent"));
                _watcher.EventArrived += (_, e) =>
                {
                    if (e.NewEvent["Brightness"] is byte b) Changed?.Invoke(b / 100f);
                };
                _watcher.Start();
            }
            catch (Exception ex)
            {
                IsAvailable = false;
                Log.Info($"brightness unavailable: {ex.Message}");
            }
        });
    }

    public static void Set(float level)
    {
        _ = Task.Run(() =>
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(new ManagementScope(@"root\WMI"), new ObjectQuery("SELECT * FROM WmiMonitorBrightnessMethods"));
                foreach (ManagementObject m in searcher.Get())
                {
                    m.InvokeMethod("WmiSetBrightness", [1u, (byte)Math.Clamp(level * 100f, 0, 100)]);
                    m.Dispose();
                }
            }
            catch (Exception ex)
            {
                Log.Error("brightness.set", ex);
            }
        });
    }

    public void Dispose()
    {
        try
        {
            _watcher?.Stop();
            _watcher?.Dispose();
        }
        catch (Exception)
        {
        }
    }
}
