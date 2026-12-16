using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace Orb.Media;

internal sealed record AudioDevice(string Id, string Name, bool IsDefault);

internal sealed unsafe partial class AudioService : IDisposable
{
    private readonly UiDispatcher _ui;
    private readonly MMDeviceEnumerator _enumerator = new();
    private MMDeviceNotificationClient? _notifications;
    private MMDevice? _output;
    private MMDevice? _input;
    private bool _suppressNextOsd;

    public AudioService(UiDispatcher ui) => _ui = ui;

    public float Volume { get; private set; }
    public bool Muted { get; private set; }
    public bool MicMuted { get; private set; }
    public string OutputName { get; private set; } = "";
    public IReadOnlyList<AudioDevice> Outputs { get; private set; } = [];

    public event Action<float, bool, bool>? VolumeChanged;
    public event Action<bool>? MicMuteChanged;
    public event Action? DevicesChanged;

    public void Start()
    {
        try
        {
            _notifications = _enumerator.CreateNotificationClient(false);
            _notifications.DefaultDeviceChanged += (_, _) => _ui.Post(Rebind);
            _notifications.DeviceAdded += (_, _) => _ui.Post(RefreshDevices);
            _notifications.DeviceRemoved += (_, _) => _ui.Post(RefreshDevices);
            _notifications.DeviceStateChanged += (_, _) => _ui.Post(RefreshDevices);
        }
        catch (Exception ex)
        {
            Log.Error("audio.notify", ex);
        }
        Rebind();
    }

    private void Rebind()
    {
        try
        {
            if (_output is not null) _output.AudioEndpointVolume.OnVolumeNotification -= OnOutputVolume;
            if (_input is not null) _input.AudioEndpointVolume.OnVolumeNotification -= OnInputVolume;
            _output?.Dispose();
            _input?.Dispose();
            _output = _enumerator.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var o) ? o : null;
            _input = _enumerator.TryGetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications, out var i) ? i : null;
            if (_output is not null)
            {
                _output.AudioEndpointVolume.OnVolumeNotification += OnOutputVolume;
                Volume = _output.AudioEndpointVolume.MasterVolumeLevelScalar;
                Muted = _output.AudioEndpointVolume.Mute;
                OutputName = _output.FriendlyName;
            }
            if (_input is not null)
            {
                _input.AudioEndpointVolume.OnVolumeNotification += OnInputVolume;
                MicMuted = _input.AudioEndpointVolume.Mute;
            }
        }
        catch (Exception ex)
        {
            Log.Error("audio.rebind", ex);
        }
        RefreshDevices();
    }

    private void RefreshDevices()
    {
        try
        {
            var defaultId = _output?.ID;
            var list = new List<AudioDevice>();
            foreach (var d in _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                list.Add(new AudioDevice(d.ID, d.FriendlyName, d.ID == defaultId));
                d.Dispose();
            }
            Outputs = list;
            DevicesChanged?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Error("audio.devices", ex);
        }
    }

    private void OnOutputVolume(AudioVolumeNotificationData data)
    {
        var volume = data.MasterVolume;
        var muted = data.Muted;
        _ui.Post(() =>
        {
            var changed = MathF.Abs(volume - Volume) > 0.001f || muted != Muted;
            Volume = volume;
            Muted = muted;
            var showOsd = !_suppressNextOsd;
            _suppressNextOsd = false;
            if (changed) VolumeChanged?.Invoke(volume, muted, showOsd);
        });
    }

    private void OnInputVolume(AudioVolumeNotificationData data)
    {
        var muted = data.Muted;
        _ui.Post(() =>
        {
            if (muted == MicMuted) return;
            MicMuted = muted;
            MicMuteChanged?.Invoke(muted);
        });
    }

    public void SetVolume(float value, bool quiet = false)
    {
        if (_output is null) return;
        value = Math.Clamp(value, 0f, 1f);
        try
        {
            _suppressNextOsd = quiet;
            _output.AudioEndpointVolume.MasterVolumeLevelScalar = value;
            if (value > 0 && _output.AudioEndpointVolume.Mute) _output.AudioEndpointVolume.Mute = false;
            Volume = value;
        }
        catch (Exception ex)
        {
            Log.Error("audio.volume", ex);
        }
    }

    public void StepVolume(float delta, bool quiet = false) => SetVolume(MathF.Round((Volume + delta) * 100f) / 100f, quiet);

    public void ToggleMute()
    {
        if (_output is null) return;
        try
        {
            _output.AudioEndpointVolume.Mute = !_output.AudioEndpointVolume.Mute;
        }
        catch (Exception ex)
        {
            Log.Error("audio.mute", ex);
        }
    }

    public void ToggleMicMute()
    {
        if (_input is null) return;
        try
        {
            _input.AudioEndpointVolume.Mute = !_input.AudioEndpointVolume.Mute;
        }
        catch (Exception ex)
        {
            Log.Error("audio.mic", ex);
        }
    }

    public void SetDefaultOutput(string id)
    {
        try
        {
            var clsid = new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
            var iid = new Guid("F8679F50-850A-41CF-9C72-430F290290C8");
            CoCreateInstance(clsid, 0, 1, iid, out var policy).ThrowIfFailedHr();
            try
            {
                var vtbl = *(void***)policy;
                var setDefault = (delegate* unmanaged[Stdcall]<nint, char*, int, int>)vtbl[13];
                fixed (char* p = id)
                {
                    for (var role = 0; role < 3; role++) setDefault(policy, p, role);
                }
            }
            finally
            {
                Marshal.Release(policy);
            }
        }
        catch (Exception ex)
        {
            Log.Error("audio.setdefault", ex);
        }
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint result);

    public void Dispose()
    {
        try
        {
            if (_output is not null) _output.AudioEndpointVolume.OnVolumeNotification -= OnOutputVolume;
            if (_input is not null) _input.AudioEndpointVolume.OnVolumeNotification -= OnInputVolume;
        }
        catch (Exception)
        {
        }
        _notifications?.Dispose();
        _output?.Dispose();
        _input?.Dispose();
        _enumerator.Dispose();
    }
}

internal static class HrExtensions
{
    public static void ThrowIfFailedHr(this int hr)
    {
        if (hr < 0) Marshal.ThrowExceptionForHR(hr);
    }
}
