using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Vortice.WIC;
using DWriteFactory = Vortice.DirectWrite.IDWriteFactory;
using FeatureLevel = Vortice.Direct3D.FeatureLevel;

namespace Orb.Rendering;

internal sealed class Gpu : IDisposable
{
    public ID3D11Device Device { get; }
    public ID3D11DeviceContext Context { get; }
    public IDXGIDevice DxgiDevice { get; }
    public IDXGIFactory2 DxgiFactory { get; }
    public ID2D1Factory1 D2DFactory { get; }
    public ID2D1Device D2DDevice { get; }
    public ID2D1DeviceContext D2D { get; }
    public DWriteFactory DWrite { get; }
    public IWICImagingFactory Wic { get; }
    public IDCompositionDevice Composition { get; }

    public Gpu()
    {
        FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0];
        var flags = DeviceCreationFlags.BgraSupport;
        var hr = D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Hardware, flags, levels, out var device, out var context);
        if (hr.Failure)
        {
            D3D11.D3D11CreateDevice(IntPtr.Zero, DriverType.Warp, flags, levels, out device, out context).CheckError();
        }
        Device = device!;
        Context = context!;
        DxgiDevice = Device.QueryInterface<IDXGIDevice>();
        using (var adapter = DxgiDevice.GetAdapter())
        {
            DxgiFactory = adapter.GetParent<IDXGIFactory2>();
        }
        D2DFactory = D2D1.D2D1CreateFactory<ID2D1Factory1>(FactoryType.SingleThreaded, new FactoryOptions { DebugLevel = DebugLevel.None });
        D2DDevice = D2DFactory.CreateDevice(DxgiDevice);
        D2D = D2DDevice.CreateDeviceContext(DeviceContextOptions.None);
        D2D.TextAntialiasMode = TextAntialiasMode.Grayscale;
        D2D.AntialiasMode = AntialiasMode.PerPrimitive;
        DWrite = Vortice.DirectWrite.DWrite.DWriteCreateFactory<DWriteFactory>(Vortice.DirectWrite.FactoryType.Shared);
        Wic = new IWICImagingFactory();
        Composition = DComp.DCompositionCreateDevice<IDCompositionDevice>(DxgiDevice);
    }

    public bool IsLost => Device.DeviceRemovedReason.Failure;

    public void Dispose()
    {
        Composition.Dispose();
        Wic.Dispose();
        DWrite.Dispose();
        D2D.Dispose();
        D2DDevice.Dispose();
        D2DFactory.Dispose();
        DxgiFactory.Dispose();
        DxgiDevice.Dispose();
        Context.Dispose();
        Device.Dispose();
    }
}
