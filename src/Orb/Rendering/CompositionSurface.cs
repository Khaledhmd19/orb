using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using AlphaMode = Vortice.DXGI.AlphaMode;

namespace Orb.Rendering;

internal sealed class CompositionSurface : IDisposable
{
    private readonly Gpu _gpu;
    private readonly IDCompositionTarget _target;
    private readonly IDCompositionVisual _visual;
    private IDXGISwapChain2 _swapChain;
    private ID2D1Bitmap1? _targetBitmap;
    private ID3D11RenderTargetView? _rtv;
    private ID3D11Texture2D? _backBuffer;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public nint FrameWaitHandle { get; private set; }

    public CompositionSurface(Gpu gpu, nint hwnd, int width, int height)
    {
        _gpu = gpu;
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        _swapChain = CreateSwapChain();
        _gpu.Composition.CreateTargetForHwnd(hwnd, true, out _target).CheckError();
        _visual = _gpu.Composition.CreateVisual();
        _visual.SetContent(_swapChain);
        _target.SetRoot(_visual);
        _gpu.Composition.Commit();
    }

    private IDXGISwapChain2 CreateSwapChain()
    {
        var desc = new SwapChainDescription1
        {
            Width = (uint)Width,
            Height = (uint)Height,
            Format = Format.B8G8R8A8_UNorm,
            Stereo = false,
            SampleDescription = new SampleDescription(1, 0),
            BufferUsage = Usage.RenderTargetOutput,
            BufferCount = 2,
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipSequential,
            AlphaMode = AlphaMode.Premultiplied,
            Flags = SwapChainFlags.FrameLatencyWaitableObject,
        };
        using var sc1 = _gpu.DxgiFactory.CreateSwapChainForComposition(_gpu.Device, desc, null);
        var sc2 = sc1.QueryInterface<IDXGISwapChain2>();
        sc2.MaximumFrameLatency = 1;
        FrameWaitHandle = sc2.FrameLatencyWaitableObject;
        return sc2;
    }

    public void Resize(int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if (width == Width && height == Height) return;
        ReleaseTargets();
        Width = width;
        Height = height;
        _swapChain.ResizeBuffers(2, (uint)Width, (uint)Height, Format.B8G8R8A8_UNorm, SwapChainFlags.FrameLatencyWaitableObject).CheckError();
    }

    public ID3D11Texture2D BackBuffer => _backBuffer ??= _swapChain.GetBuffer<ID3D11Texture2D>(0);

    public ID3D11RenderTargetView RenderTargetView => _rtv ??= _gpu.Device.CreateRenderTargetView(BackBuffer);

    public ID2D1Bitmap1 TargetBitmap
    {
        get
        {
            if (_targetBitmap is null)
            {
                using var surface = _swapChain.GetBuffer<IDXGISurface>(0);
                var props = new BitmapProperties1(
                    new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
                    96, 96, BitmapOptions.Target | BitmapOptions.CannotDraw);
                _targetBitmap = _gpu.D2D.CreateBitmapFromDxgiSurface(surface, props);
            }
            return _targetBitmap;
        }
    }

    public void Present()
    {
        var hr = _swapChain.Present(1, PresentFlags.None);
        if (hr.Failure) throw new SharpGen.Runtime.SharpGenException(hr);
    }

    private void ReleaseTargets()
    {
        _gpu.D2D.Target = null;
        _targetBitmap?.Dispose();
        _targetBitmap = null;
        _rtv?.Dispose();
        _rtv = null;
        _backBuffer?.Dispose();
        _backBuffer = null;
        _gpu.Context.ClearState();
        _gpu.Context.Flush();
    }

    public void Dispose()
    {
        ReleaseTargets();
        _visual.Dispose();
        _target.Dispose();
        _swapChain.Dispose();
    }
}
