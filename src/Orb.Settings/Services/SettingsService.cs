using System.IO;
using System.Windows.Threading;
using Orb.Core;

namespace Orb.Settings.Services;

internal sealed class SettingsService : IDisposable
{
    private readonly SettingsStore _store = new();
    private readonly DispatcherTimer _saveTimer;

    public SettingsService()
    {
        Dispatcher = Dispatcher.CurrentDispatcher;
        Current = _store.Load();
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _saveTimer.Tick += (_, _) => Flush();
        _store.Changed += OnExternalChange;
        _store.Watch();
    }

    public Dispatcher Dispatcher { get; }

    public OrbSettings Current { get; private set; }

    public event Action? Changed;

    public event Action? Reloaded;

    public void Touch()
    {
        _saveTimer.Stop();
        _saveTimer.Interval = TimeSpan.FromMilliseconds(250);
        _saveTimer.Start();
        Changed?.Invoke();
    }

    public void Flush()
    {
        _saveTimer.Stop();
        try
        {
            _store.Save(Current);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.AppendAllText(Path.Combine(SettingsStore.Directory, "settings-app.log"), $"{DateTime.Now:HH:mm:ss} save failed: {ex.Message}" + Environment.NewLine);
            }
            catch (IOException)
            {
            }
            _saveTimer.Interval = TimeSpan.FromSeconds(1);
            _saveTimer.Start();
        }
    }

    public void Imported()
    {
        Flush();
        Reloaded?.Invoke();
    }

    public void Replace(OrbSettings settings)
    {
        settings.Media.VlcPassword = Current.Media.VlcPassword;
        settings.Calendar.Urls = Current.Calendar.Urls;
        settings.Weather.City = Current.Weather.City;
        settings.Updates = Current.Updates;
        Current = settings;
        Flush();
        Reloaded?.Invoke();
    }

    public void Reset()
    {
        Current = new OrbSettings();
        Flush();
        Reloaded?.Invoke();
    }

    private void OnExternalChange(OrbSettings settings)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_saveTimer.IsEnabled) return;
            Current = settings;
            Reloaded?.Invoke();
        });
    }

    public void Dispose()
    {
        if (_saveTimer.IsEnabled) Flush();
        _store.Dispose();
    }
}
