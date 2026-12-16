using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Foundation.Metadata;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace Orb.Rendering;

internal sealed unsafe partial class BackdropCapture : IDisposable
{
    private static readonly Guid IID_IGraphicsCaptureItemInterop = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    private static readonly Guid IID_IGraphicsCaptureItem = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid IID_IDirect3DDxgiInterfaceAccess = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");
    private static readonly Guid IID_ID3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    private readonly Gpu _gpu;
    private readonly Action _onFrame;
    private IDirect3DDevice? _device;
    private GraphicsCaptureItem? _item;
    private Direct3D11CaptureFramePool? _pool;
    private GraphicsCaptureSession? _session;
    private ID3D11Texture2D? _texture;
    private ID3D11ShaderResourceView? _view;
    private int _pending;
    private nint _monitor;
    private bool _dirtyRegions;
    private bool _needsFull = true;
    private bool _focusGrew;
    private System.Drawing.RectangleF _focus;
    private Direct3D11CaptureFrame? _held;
    private const int PoolBuffers = 3;

    public BackdropCapture(Gpu gpu, Action onFrame)
    {
        _gpu = gpu;
        _onFrame = onFrame;
    }

    public static bool IsSupported
    {
        get
        {
            try
            {
                return GraphicsCaptureSession.IsSupported();
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    public bool IsRunning => _session is not null;

    public ID3D11ShaderResourceView? View => _view;

    public ID3D11Texture2D? Texture => _texture;

    public int RegionX { get; private set; }
    public int RegionY { get; private set; }
    public int RegionWidth { get; private set; }
    public int RegionHeight { get; private set; }

    public void Start(nint monitor)
    {
        if (_session is not null && _monitor == monitor) return;
        Stop();
        _monitor = monitor;
        try
        {
            _device ??= CreateWinRtDevice(_gpu.DxgiDevice.NativePointer);
            _item = CreateItemForMonitor(monitor);
            _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_device, DirectXPixelFormat.B8G8R8A8UIntNormalized, PoolBuffers, _item.Size);
            _pool.FrameArrived += OnFrameArrived;
            _session = _pool.CreateCaptureSession(_item);
            _session.IsCursorCaptureEnabled = false;
            if (ApiInformation.IsPropertyPresent("Windows.Graphics.Capture.GraphicsCaptureSession", "IsBorderRequired"))
            {
                _session.IsBorderRequired = false;
            }
            if (ApiInformation.IsPropertyPresent("Windows.Graphics.Capture.GraphicsCaptureSession", "MinUpdateInterval"))
            {
                _session.MinUpdateInterval = TimeSpan.FromMilliseconds(33);
            }
            _dirtyRegions = ApiInformation.IsPropertyPresent("Windows.Graphics.Capture.GraphicsCaptureSession", "DirtyRegionMode");
            if (_dirtyRegions) _session.DirtyRegionMode = GraphicsCaptureDirtyRegionMode.ReportOnly;
            _needsFull = true;
            _session.StartCapture();
        }
        catch (Exception ex)
        {
            Log.Error("capture.start", ex);
            Stop();
        }
    }

    public void SetRegion(int x, int y, int width, int height)
    {
        if (x == RegionX && y == RegionY && width == RegionWidth && height == RegionHeight && _texture is not null) return;
        RegionX = x;
        RegionY = y;
        RegionWidth = Math.Max(1, width);
        RegionHeight = Math.Max(1, height);
        _view?.Dispose();
        _texture?.Dispose();
        var desc = new Texture2DDescription
        {
            Width = (uint)RegionWidth,
            Height = (uint)RegionHeight,
            MipLevels = 0,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.ShaderResource | BindFlags.RenderTarget,
            MiscFlags = ResourceOptionFlags.GenerateMips,
        };
        _texture = _gpu.Device.CreateTexture2D(desc);
        _view = _gpu.Device.CreateShaderResourceView(_texture);
        _needsFull = true;
        Interlocked.Exchange(ref _pending, 1);
    }

    private void OnFrameArrived(Direct3D11CaptureFramePool sender, object args)
    {
        if (Interlocked.Exchange(ref _pending, 1) == 0)
        {
            _onFrame();
        }
    }

    public bool TryUpdate()
    {
        if (_pool is null || _texture is null) return false;
        if (_focusGrew && _held is not null)
        {
            _focusGrew = false;
            var held = _held;
            _held = null;
            using (held) Copy(held);
            return true;
        }
        if (Interlocked.Exchange(ref _pending, 0) == 0) return false;

        var touched = _needsFull || !_dirtyRegions;
        Direct3D11CaptureFrame? latest = null;
        while (_pool.TryGetNextFrame() is { } frame)
        {
            if (!touched && Touches(frame)) touched = true;
            latest?.Dispose();
            latest = frame;
        }
        if (latest is null) return false;

        if (latest.ContentSize.Width != _item!.Size.Width || latest.ContentSize.Height != _item.Size.Height)
        {
            _pool.Recreate(_device, DirectXPixelFormat.B8G8R8A8UIntNormalized, PoolBuffers, latest.ContentSize);
            touched = true;
        }
        _held?.Dispose();
        _held = null;
        if (!touched)
        {
            _held = latest;
            return false;
        }
        _needsFull = false;
        using (latest) Copy(latest);
        return true;
    }

    private void Copy(Direct3D11CaptureFrame frame)
    {
        using var source = GetTexture(frame.Surface);
        var srcDesc = source.Description;
        var left = Math.Clamp(RegionX, 0, (int)srcDesc.Width);
        var top = Math.Clamp(RegionY, 0, (int)srcDesc.Height);
        var right = Math.Clamp(RegionX + RegionWidth, 0, (int)srcDesc.Width);
        var bottom = Math.Clamp(RegionY + RegionHeight, 0, (int)srcDesc.Height);
        if (right <= left || bottom <= top) return;
        var box = new Box(left, top, 0, right, bottom, 1);
        _gpu.Context.CopySubresourceRegion(_texture, 0, (uint)(left - RegionX), (uint)(top - RegionY), 0, source, 0, box);
        _gpu.Context.GenerateMips(_view);
    }

    private bool Touches(Direct3D11CaptureFrame frame)
    {
        if (frame.DirtyRegionMode != GraphicsCaptureDirtyRegionMode.ReportOnly) return true;
        var f = Focus;
        if (f.IsEmpty) return true;
        var fx = RegionX + (int)f.Left;
        var fy = RegionY + (int)f.Top;
        var fr = RegionX + (int)MathF.Ceiling(f.Right);
        var fb = RegionY + (int)MathF.Ceiling(f.Bottom);
        foreach (var r in frame.DirtyRegions)
        {
            if (r.X == RegionX && r.Y == RegionY && r.Width == RegionWidth && r.Height == RegionHeight) continue;
            if (r.X < fr && r.X + r.Width > fx && r.Y < fb && r.Y + r.Height > fy) return true;
        }
        return false;
    }

    public System.Drawing.RectangleF Focus
    {
        get => _focus;
        set
        {
            if (!_focus.Contains(value)) _focusGrew = true;
            _focus = value;
        }
    }

    public void Stop()
    {
        try
        {
            _held?.Dispose();
            _held = null;
            _session?.Dispose();
            if (_pool is not null)
            {
                _pool.FrameArrived -= OnFrameArrived;
                _pool.Dispose();
            }
        }
        catch (Exception ex)
        {
            Log.Error("capture.stop", ex);
        }
        _session = null;
        _pool = null;
        _item = null;
        _monitor = 0;
    }

    public void Dispose()
    {
        Stop();
        _view?.Dispose();
        _texture?.Dispose();
        _view = null;
        _texture = null;
    }

    private static GraphicsCaptureItem CreateItemForMonitor(nint monitor)
    {
        var factory = ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem");
        var iid = IID_IGraphicsCaptureItemInterop;
        Marshal.QueryInterface(factory.ThisPtr, in iid, out var interop).ThrowIfFailed();
        try
        {
            var vtbl = *(void***)interop;
            var createForMonitor = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)vtbl[4];
            var itemIid = IID_IGraphicsCaptureItem;
            nint result;
            createForMonitor(interop, monitor, &itemIid, &result).ThrowIfFailed();
            try
            {
                return GraphicsCaptureItem.FromAbi(result);
            }
            finally
            {
                Marshal.Release(result);
            }
        }
        finally
        {
            Marshal.Release(interop);
        }
    }

    private static IDirect3DDevice CreateWinRtDevice(nint dxgiDevice)
    {
        CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice, out var inspectable).ThrowIfFailed();
        try
        {
            return MarshalInterface<IDirect3DDevice>.FromAbi(inspectable);
        }
        finally
        {
            Marshal.Release(inspectable);
        }
    }

    private static ID3D11Texture2D GetTexture(IDirect3DSurface surface)
    {
        var abi = MarshalInterface<IDirect3DSurface>.FromManaged(surface);
        try
        {
            var iid = IID_IDirect3DDxgiInterfaceAccess;
            Marshal.QueryInterface(abi, in iid, out var access).ThrowIfFailed();
            try
            {
                var vtbl = *(void***)access;
                var getInterface = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)vtbl[3];
                var texIid = IID_ID3D11Texture2D;
                nint tex;
                getInterface(access, &texIid, &tex).ThrowIfFailed();
                return new ID3D11Texture2D(tex);
            }
            finally
            {
                Marshal.Release(access);
            }
        }
        finally
        {
            Marshal.Release(abi);
        }
    }

    [LibraryImport("d3d11.dll")]
    private static partial int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint graphicsDevice);
}

internal static class HResultExtensions
{
    public static void ThrowIfFailed(this int hr)
    {
        if (hr < 0) Marshal.ThrowExceptionForHR(hr);
    }
}
