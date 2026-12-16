using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Orb.Services;

internal sealed record IncomingNotification(uint Id, string App, string AppId, string Title, string Body, byte[]? Icon);

internal sealed class NotificationListener : IDisposable
{
    private UserNotificationListener? _listener;
    private readonly HashSet<uint> _seen = [];
    private Timer? _poll;
    private int _polling;
    private volatile bool _paused;
    private volatile bool _rebaseline;

    public event Action<IncomingNotification>? Received;

    public string Status { get; private set; } = "not started";

    public async Task StartAsync()
    {
        try
        {
            _listener = UserNotificationListener.Current;
            var access = await _listener.RequestAccessAsync();
            if (access != UserNotificationListenerAccessStatus.Allowed)
            {
                Status = $"access {access}";
                Log.Info($"notifications: {Status}");
                return;
            }
            foreach (var n in await _listener.GetNotificationsAsync(NotificationKinds.Toast)) _seen.Add(n.Id);
            try
            {
                _listener.NotificationChanged += (sender, e) =>
                {
                    if (e.ChangeKind == UserNotificationChangedKind.Added) _ = FetchAsync(e.UserNotificationId);
                };
                Status = "listening";
            }
            catch (Exception)
            {
                _poll = new Timer(_ => _ = PollAsync(), null, _paused ? Timeout.Infinite : 1000, _paused ? Timeout.Infinite : 1500);
                Status = "polling";
            }
            Log.Info($"notifications: {Status}");
        }
        catch (Exception ex)
        {
            Status = "unavailable (needs app identity)";
            Log.Info($"notifications unavailable: {ex.Message}");
        }
    }

    public void SetPaused(bool paused)
    {
        if (paused == _paused) return;
        _paused = paused;
        if (!paused) _rebaseline = true;
        _poll?.Change(paused ? Timeout.Infinite : 0, paused ? Timeout.Infinite : 1500);
    }

    private async Task PollAsync()
    {
        if (_listener is null || Interlocked.Exchange(ref _polling, 1) == 1) return;
        try
        {
            if (_rebaseline)
            {
                _rebaseline = false;
                foreach (var n in await _listener.GetNotificationsAsync(NotificationKinds.Toast)) _seen.Add(n.Id);
                return;
            }
            await PollCoreAsync();
        }
        finally
        {
            Interlocked.Exchange(ref _polling, 0);
        }
    }

    private async Task PollCoreAsync()
    {
        if (_listener is null) return;
        try
        {
            foreach (var n in await _listener.GetNotificationsAsync(NotificationKinds.Toast))
            {
                if (_seen.Add(n.Id)) await Publish(n);
            }
        }
        catch (Exception ex)
        {
            Log.Error("notifications.poll", ex);
        }
    }

    private async Task FetchAsync(uint id)
    {
        if (_listener is null || !_seen.Add(id)) return;
        try
        {
            var n = _listener.GetNotification(id);
            if (n is not null) await Publish(n);
        }
        catch (Exception ex)
        {
            Log.Error("notifications.fetch", ex);
        }
    }

    private async Task Publish(UserNotification n)
    {
        var binding = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
        var texts = binding?.GetTextElements()?.Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToList() ?? [];
        var title = texts.FirstOrDefault() ?? "";
        var body = string.Join(" ", texts.Skip(1));
        var app = n.AppInfo?.DisplayInfo?.DisplayName ?? "";
        byte[]? icon = null;
        try
        {
            var logo = n.AppInfo?.DisplayInfo?.GetLogo(new Windows.Foundation.Size(64, 64));
            if (logo is not null)
            {
                using var stream = await logo.OpenReadAsync();
                using var managed = stream.AsStreamForRead();
                using var ms = new MemoryStream();
                await managed.CopyToAsync(ms);
                icon = ms.ToArray();
            }
        }
        catch (Exception)
        {
        }
        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(body)) return;
        Received?.Invoke(new IncomingNotification(n.Id, app, n.AppInfo?.AppUserModelId ?? "", title, body, icon));
    }

    public void Dispose() => _poll?.Dispose();
}
