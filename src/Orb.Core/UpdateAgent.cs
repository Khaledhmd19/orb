namespace Orb.Core;

public sealed class UpdateAgent : IDisposable
{
    private const int MaxInstallAttempts = 2;
    private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(6);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan TickEvery = TimeSpan.FromSeconds(SettingsStore.IsSandbox ? 3 : 60);
    private readonly Updater _updater = new();
    private readonly Func<UpdateMode> _mode;
    private readonly Func<bool> _canRestart;
    private readonly Func<bool> _canNotify;
    private readonly CancellationTokenSource _stop = new();
    private DateTime _retryUtc;
    private bool _announced;

    public UpdateAgent(Func<UpdateMode> mode, Func<bool> canRestart, Func<bool> canNotify)
    {
        _mode = mode;
        _canRestart = canRestart;
        _canNotify = canNotify;
    }

    public event Action<string>? Available;
    public event Action<string>? Updated;
    public event Action<string, Exception?>? Report;

    public string? PendingVersion => _updater.HasUpdate ? _updater.Manifest?.Version : null;

    public void Start() => _ = Task.Run(LoopAsync);

    private async Task LoopAsync()
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(SettingsStore.IsSandbox ? 2 : 20), _stop.Token);
            using var timer = new PeriodicTimer(TickEvery);
            do
            {
                try
                {
                    Announce();
                    await TickAsync();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Report?.Invoke("tick", ex);
                }
            }
            while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void Announce()
    {
        if (_announced) return;
        var current = Updater.Current.ToString(3);
        var last = UpdateState.Load().LastVersion;
        var updated = Version.TryParse(last, out var before) && before < Updater.Current;
        if (updated && !_canNotify()) return;
        _announced = true;
        if (last == current) return;
        UpdateState.Change(s => s.LastVersion = current);
        if (updated) Updated?.Invoke(current);
    }

    private async Task TickAsync()
    {
        var mode = _mode();
        if (mode == UpdateMode.Manual) return;
        var state = UpdateState.Load();
        var now = DateTime.UtcNow;
        var due = state.LastCheckUtc is not { } last || last > now || now - last > CheckEvery;
        if (due && now >= _retryUtc && !await _updater.CheckAsync())
        {
            _retryUtc = now + RetryAfter;
            Report?.Invoke($"check failed: {_updater.Error}", null);
        }
        if (_updater.Manifest is not { } manifest || !_updater.HasUpdate) return;
        var gaveUp = state.AttemptVersion == manifest.Version && state.Attempts >= MaxInstallAttempts;
        if (mode == UpdateMode.Notify || gaveUp || !Updater.IsInstalled)
        {
            if (state.NotifiedVersion == manifest.Version || !_canNotify()) return;
            UpdateState.Change(s => s.NotifiedVersion = manifest.Version);
            Available?.Invoke(manifest.Version);
            return;
        }
        if (_updater.Stage != UpdateStage.Ready)
        {
            if (DateTime.UtcNow < _retryUtc) return;
            if (!await _updater.DownloadAsync())
            {
                _retryUtc = DateTime.UtcNow + RetryAfter;
                Report?.Invoke($"download failed: {_updater.Error}", null);
                return;
            }
        }
        if (_mode() != UpdateMode.Automatic || !_canRestart()) return;
        Report?.Invoke($"installing {manifest.Version}", null);
        _updater.Install(openSettings: false, startApp: true);
        _retryUtc = DateTime.UtcNow + RetryAfter;
    }

    public void Dispose() => _stop.Cancel();
}
