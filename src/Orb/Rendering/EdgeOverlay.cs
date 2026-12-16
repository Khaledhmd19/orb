using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using Orb.Core;
using Orb.Native;
using Vortice.Mathematics;

namespace Orb.Rendering;

internal sealed record EffectRequest(EffectStyle Style, Vector4[] Palette, float Size, float Intensity, float Length, float Depth, float CornerRadius);

internal sealed unsafe class EdgeOverlay : IDisposable
{
    private const string ClassName = "OrbEdgeOverlay";
    private const int MaxRunning = 2;
    private const float RepeatGuard = 0.4f;

    private sealed class Running
    {
        public required string Pass;
        public required EffectRequest Request;
        public float Duration;
        public float Seed;
        public DateTime Asked;
        public DateTime? Start;

        public bool NeedsCapture => Pass == "PSLiquid";
    }

    private readonly Gpu _gpu;
    private readonly List<Running> _running = [];
    private readonly Random _random = new();
    private EffectShader? _shader;
    private BackdropCapture? _capture;
    private CompositionSurface? _surface;
    private bool _captureFailed;
    private bool _captured;
    private nint _hwnd;
    private nint _above;
    private int _x;
    private int _y;
    private int _w;
    private int _h;
    private float _scale = 1f;
    private bool _shown;

    public EdgeOverlay(Gpu gpu)
    {
        _gpu = gpu;
    }

    public string? SnapshotPath { get; set; }

    public nint MonitorHandle { get; set; }

    public RectangleF Island { get; set; }

    public bool Active => _running.Count > 0;

    public void Create(nint above)
    {
        _above = above;
        var instance = Kernel32.GetModuleHandle(null);
        fixed (char* cls = ClassName)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = instance,
                lpszClassName = cls,
            };
            User32.RegisterClassExW(&wc);
        }
        var ex = WS.EX_TOPMOST | WS.EX_TOOLWINDOW | WS.EX_NOACTIVATE | WS.EX_NOREDIRECTIONBITMAP | WS.EX_LAYERED | WS.EX_TRANSPARENT;
        _hwnd = User32.CreateWindowExW(ex, ClassName, "Orb Effects", WS.POPUP, 0, 0, 1, 1, 0, 0, instance, 0);
        if (_hwnd == 0) return;
        User32.SetLayeredWindowAttributes(_hwnd, 0, 255, User32.LWA_ALPHA);
        User32.SetWindowDisplayAffinity(_hwnd, User32.WDA_EXCLUDEFROMCAPTURE);
        Dwm.SetBool(_hwnd, Dwm.DWMWA_TRANSITIONS_FORCEDISABLED, true);
        Dwm.SetBool(_hwnd, Dwm.DWMWA_EXCLUDED_FROM_PEEK, true);
        _shader = new EffectShader(_gpu);
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == WM.MOUSEACTIVATE) return User32.MA_NOACTIVATE;
        if (msg == WM.CLOSE) return 0;
        return User32.DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    public void SetMonitor(int x, int y, int width, int height, float dpiScale)
    {
        _x = x;
        _y = y;
        _scale = dpiScale;
        if (width != _w || height != _h)
        {
            _w = width;
            _h = height;
            _surface?.Resize(width, height);
            _capture?.SetRegion(0, 0, width, height);
        }
        if (_shown) Position(0);
    }

    private void Position(uint flags) =>
        User32.SetWindowPos(_hwnd, _above, _x, _y, _w, _h, User32.SWP_NOACTIVATE | User32.SWP_NOOWNERZORDER | flags);

    private static float BaseDuration(EffectStyle style) => style switch
    {
        EffectStyle.Bloom => 1.9f,
        EffectStyle.Aurora => 4.2f,
        EffectStyle.Streaks => 2.1f,
        EffectStyle.Liquid => 1.7f,
        EffectStyle.Stardust => 2.8f,
        _ => 3.2f,
    };

    public void Trigger(EffectRequest request) => Start("PS" + request.Style, request, BaseDuration(request.Style) * Math.Clamp(request.Length, 0.4f, 2.5f));

    public void ShowFrame(float cornerRadius) => Start("PSFrame", new EffectRequest(EffectStyle.Halo, new Vector4[4], 1f, 1f, 1f, 0f, cornerRadius), 2.6f);

    private void Start(string pass, EffectRequest request, float duration)
    {
        if (_hwnd == 0 || _w <= 0) return;
        var now = DateTime.UtcNow;
        if (_running.Any(r => r.Pass == pass && (now - r.Asked).TotalSeconds < r.Duration * RepeatGuard)) return;
        _surface ??= new CompositionSurface(_gpu, _hwnd, _w, _h);
        if (_running.Count >= MaxRunning) _running.RemoveAt(0);
        var running = new Running { Pass = pass, Request = request, Duration = duration, Seed = _random.NextSingle() * 50f, Asked = now };
        if (running.NeedsCapture) _running.Insert(0, running);
        else _running.Add(running);
        if (_shown) return;
        Position(User32.SWP_SHOWWINDOW);
        _shown = true;
    }

    public void Render()
    {
        if (_surface is null || _shader is null || _hwnd == 0) return;
        var now = DateTime.UtcNow;
        var ready = UpdateCapture();
        foreach (var r in _running)
        {
            if (!r.NeedsCapture || ready || _captureFailed || (now - r.Asked).TotalSeconds > 0.3) r.Start ??= now;
        }
        _running.RemoveAll(r => r.Start is { } start && (now - start).TotalSeconds >= r.Duration);

        var rtv = _surface.RenderTargetView;
        _gpu.Context.ClearRenderTargetView(rtv, new Color4(0, 0, 0, 0));
        foreach (var r in _running)
        {
            if (r.Start is not { } start) continue;
            var source = r.NeedsCapture && ready ? _capture!.View : null;
            _shader.Draw(rtv, _w, _h, r.Pass, Uniforms(r, (float)(now - start).TotalSeconds, source is not null), source);
        }
        if (SnapshotPath is { } path)
        {
            SnapshotPath = null;
            Snapshot.Save(_gpu, _surface.BackBuffer, null, path);
        }
        _surface.Present();
        if (_running.Count > 0 || !_shown) return;
        _shader.ReleaseSoft();
        User32.ShowWindow(_hwnd, User32.SW_HIDE);
        _shown = false;
    }

    private EffectUniforms Uniforms(Running r, float seconds, bool hasSource)
    {
        var island = Island;
        var halfW = MathF.Max(island.Width / 2f / _scale, 30f);
        var halfH = MathF.Max(island.Height / 2f / _scale, 10f);
        var q = r.Request;
        return new EffectUniforms
        {
            View = new Vector4(_w / _scale, _h / _scale, _scale, seconds),
            Island = new Vector4((island.X + island.Width / 2f - _x) / _scale, (island.Y - _y) / _scale + halfH, halfW, halfH),
            Anim = new Vector4(Math.Clamp(seconds / r.Duration, 0f, 1f), q.Intensity, q.Size, q.CornerRadius),
            Extra = new Vector4(q.Depth, r.Seed, hasSource ? 1f : 0f, r.Duration),
            ColorA = q.Palette[0],
            ColorB = q.Palette[1],
            ColorC = q.Palette[2],
            ColorD = q.Palette[3],
        };
    }

    private bool UpdateCapture()
    {
        if (!_running.Any(r => r.NeedsCapture))
        {
            _capture?.Dispose();
            _capture = null;
            return false;
        }
        if (_captureFailed) return false;
        if (_capture is null)
        {
            _capture = new BackdropCapture(_gpu, () => { });
            _capture.SetRegion(0, 0, _w, _h);
            _capture.Focus = new RectangleF(0, 0, _w, _h);
            _capture.Start(MonitorHandle);
            _captured = false;
            if (!_capture.IsRunning)
            {
                _captureFailed = true;
                _capture.Dispose();
                _capture = null;
                return false;
            }
        }
        if (_capture.TryUpdate()) _captured = true;
        return _captured;
    }

    public void Dispose()
    {
        _capture?.Dispose();
        _shader?.Dispose();
        _surface?.Dispose();
        if (_hwnd != 0) User32.DestroyWindow(_hwnd);
        _hwnd = 0;
    }
}
