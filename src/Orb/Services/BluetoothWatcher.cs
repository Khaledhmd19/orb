using Windows.Devices.Enumeration;

namespace Orb.Services;

internal sealed class BluetoothWatcher : IDisposable
{
    private const string IsConnected = "System.Devices.Aep.IsConnected";
    private const string BatteryKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    private readonly Dictionary<string, (string Name, bool Connected)> _devices = [];
    private DeviceWatcher? _watcher;
    private bool _enumerated;

    public event Action<string, bool, int?>? ConnectionChanged;

    public void Start()
    {
        try
        {
            var selector = "System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\" AND System.Devices.Aep.IsPaired:=System.StructuredQueryType.Boolean#True";
            _watcher = DeviceInformation.CreateWatcher(selector, [IsConnected, BatteryKey, "System.ItemNameDisplay"], DeviceInformationKind.AssociationEndpoint);
            _watcher.Added += (_, d) => Track(d.Id, d.Name, d.Properties, false);
            _watcher.Updated += (_, u) => Update(u);
            _watcher.Removed += (_, u) => { lock (_devices) _devices.Remove(u.Id); };
            _watcher.EnumerationCompleted += (_, _) => _enumerated = true;
            _watcher.Start();
        }
        catch (Exception ex)
        {
            Log.Info($"bluetooth unavailable: {ex.Message}");
        }
    }

    private void Track(string id, string name, IReadOnlyDictionary<string, object> props, bool raise)
    {
        var connected = props.TryGetValue(IsConnected, out var c) && c is bool b && b;
        lock (_devices) _devices[id] = (name, connected);
        if (raise) ConnectionChanged?.Invoke(name, connected, Battery(props));
    }

    private void Update(DeviceInformationUpdate update)
    {
        if (!update.Properties.TryGetValue(IsConnected, out var c) || c is not bool connected) return;
        string name;
        bool previous;
        lock (_devices)
        {
            if (!_devices.TryGetValue(update.Id, out var entry)) return;
            name = entry.Name;
            previous = entry.Connected;
            _devices[update.Id] = (name, connected);
        }
        if (_enumerated && previous != connected)
        {
            ConnectionChanged?.Invoke(name, connected, Battery(update.Properties));
        }
    }

    private static int? Battery(IReadOnlyDictionary<string, object> props) =>
        props.TryGetValue(BatteryKey, out var v) && v is byte level ? level : null;

    public void Dispose()
    {
        try
        {
            if (_watcher is { Status: DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted }) _watcher.Stop();
        }
        catch (Exception)
        {
        }
    }
}
