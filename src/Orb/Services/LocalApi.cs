using System.Net;
using System.Text;
using System.Text.Json;
using Orb.Core;

namespace Orb.Services;

internal sealed class LocalApi : IDisposable
{
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;

    public int Port { get; private set; }

    public Func<IEnumerable<string>>? FailedHotkeys { get; set; }

    public event Action<ActivityRequest>? ActivityPosted;
    public event Action<string>? ActivityRemoved;
    public event Action<NotifyRequest>? NotifyPosted;
    public event Action<string>? PreviewRequested;
    public event Action? QuitRequested;

    public void Start(int port)
    {
        if (_listener is not null && Port == port) return;
        Stop();
        Port = port;
        try
        {
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://localhost:{port}/");
            _listener.Start();
            _cts = new CancellationTokenSource();
            _ = Task.Run(() => LoopAsync(_listener, _cts.Token));
            Log.Info($"api listening on {port}");
        }
        catch (Exception ex)
        {
            Log.Error("api.start", ex);
            _listener = null;
        }
    }

    private async Task LoopAsync(HttpListener listener, CancellationToken token)
    {
        while (!token.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await listener.GetContextAsync();
            }
            catch (Exception)
            {
                return;
            }
            _ = Task.Run(() => HandleAsync(ctx));
        }
    }

    private async Task HandleAsync(HttpListenerContext ctx)
    {
        var req = ctx.Request;
        var res = ctx.Response;
        try
        {
            if (!string.IsNullOrEmpty(req.Headers["Origin"]) || !IPAddress.IsLoopback(req.RemoteEndPoint.Address))
            {
                await Reply(res, 403, new { error = "forbidden" });
                return;
            }

            var path = req.Url?.AbsolutePath.TrimEnd('/').ToLowerInvariant() ?? "";
            switch (req.HttpMethod, path)
            {
                case ("GET", OrbApi.StatusRoute):
                    await Reply(res, 200, new { app = "Orb", version = typeof(LocalApi).Assembly.GetName().Version?.ToString(3), port = Port, hotkeysFailed = FailedHotkeys?.Invoke().ToArray() ?? [] });
                    return;
                case ("POST", OrbApi.ActivityRoute):
                {
                    var body = await Read<ActivityRequest>(req);
                    if (body is null || string.IsNullOrWhiteSpace(body.Id))
                    {
                        await Reply(res, 400, new { error = "id is required" });
                        return;
                    }
                    ActivityPosted?.Invoke(body);
                    await Reply(res, 200, new { ok = true });
                    return;
                }
                case ("DELETE", OrbApi.ActivityRoute):
                {
                    var id = req.QueryString["id"];
                    if (string.IsNullOrWhiteSpace(id))
                    {
                        await Reply(res, 400, new { error = "id is required" });
                        return;
                    }
                    ActivityRemoved?.Invoke(id);
                    await Reply(res, 200, new { ok = true });
                    return;
                }
                case ("POST", OrbApi.NotifyRoute):
                {
                    var body = await Read<NotifyRequest>(req);
                    if (body is null || string.IsNullOrWhiteSpace(body.Title))
                    {
                        await Reply(res, 400, new { error = "title is required" });
                        return;
                    }
                    NotifyPosted?.Invoke(body);
                    await Reply(res, 200, new { ok = true });
                    return;
                }
                case ("POST", OrbApi.PreviewRoute):
                {
                    var body = await Read<Dictionary<string, string>>(req);
                    var kind = body is not null && body.TryGetValue("kind", out var k) ? k : "media";
                    PreviewRequested?.Invoke(kind);
                    await Reply(res, 200, new { ok = true });
                    return;
                }
                case ("POST", OrbApi.QuitRoute):
                    await Reply(res, 200, new { ok = true });
                    QuitRequested?.Invoke();
                    return;
                default:
                    await Reply(res, 404, new { error = "not found" });
                    return;
            }
        }
        catch (Exception ex)
        {
            Log.Error("api.handle", ex);
            try
            {
                await Reply(res, 500, new { error = "internal error" });
            }
            catch (Exception)
            {
            }
        }
    }

    private static async Task<T?> Read<T>(HttpListenerRequest req)
    {
        if (!req.HasEntityBody) return default;
        using var reader = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8);
        var text = await reader.ReadToEndAsync();
        if (text.Length > 64 * 1024) return default;
        try
        {
            return JsonSerializer.Deserialize<T>(text, SettingsStore.JsonOptions);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static async Task Reply(HttpListenerResponse res, int status, object body)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(body, SettingsStore.JsonOptions);
        res.StatusCode = status;
        res.ContentType = "application/json";
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes);
        res.Close();
    }

    public void Stop()
    {
        try
        {
            _cts?.Cancel();
            _listener?.Close();
        }
        catch (Exception)
        {
        }
        _listener = null;
        _cts = null;
    }

    public void Dispose() => Stop();
}
