using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Orb.Rendering;

[StructLayout(LayoutKind.Sequential)]
internal struct IslandUniforms
{
    public Vector4 Rect;
    public Vector4 Shape;
    public Vector4 Rect2;
    public Vector4 Shape2;
    public Vector4 Fill;
    public Vector4 Fill2;
    public Vector4 Grad;
    public Vector4 Border;
    public Vector4 BorderParams;
    public Vector4 Shadow;
    public Vector4 ShadowParams;
    public Vector4 Glass;
    public Vector4 Glass2;
    public Vector4 Tint;
    public Vector4 Glow;
    public Vector4 GlowParams;
    public Vector4 Backdrop;
    public Vector4 Viewport;
}

internal sealed class IslandShader : IDisposable
{
    private readonly Gpu _gpu;
    private readonly ID3D11VertexShader _vs;
    private readonly ID3D11PixelShader _ps;
    private readonly ID3D11Buffer _constants;
    private readonly ID3D11SamplerState _sampler;
    private readonly ID3D11Texture2D _emptyTexture;
    private readonly ID3D11ShaderResourceView _emptyView;

    public IslandShader(Gpu gpu)
    {
        _gpu = gpu;
        var source = LoadSource("Island.hlsl");
        var vsCode = Compile(source, "VSMain", "vs_4_0");
        var psCode = Compile(source, "PSMain", "ps_4_0");
        _vs = gpu.Device.CreateVertexShader(vsCode.Span);
        _ps = gpu.Device.CreatePixelShader(psCode.Span);
        _constants = gpu.Device.CreateBuffer(new BufferDescription(
            (uint)Marshal.SizeOf<IslandUniforms>(), BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write));
        _sampler = gpu.Device.CreateSamplerState(new SamplerDescription(
            Filter.MinMagMipLinear, TextureAddressMode.Clamp, TextureAddressMode.Clamp, TextureAddressMode.Clamp));
        var desc = new Texture2DDescription
        {
            Width = 1,
            Height = 1,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.ShaderResource,
        };
        _emptyTexture = gpu.Device.CreateTexture2D(desc);
        _emptyView = gpu.Device.CreateShaderResourceView(_emptyTexture);
    }

    private static string LoadSource(string name)
    {
        using var stream = typeof(IslandShader).Assembly.GetManifestResourceStream($"Orb.Shaders.{name}")
            ?? throw new InvalidOperationException($"Missing shader {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static ReadOnlyMemory<byte> Compile(string source, string entry, string profile)
    {
        var flags = ShaderFlags.OptimizationLevel3 | ShaderFlags.EnableStrictness;
        return Compiler.Compile(source, entry, "Island.hlsl", profile, flags, EffectFlags.None);
    }

    public unsafe void Draw(ID3D11RenderTargetView target, int width, int height, in IslandUniforms uniforms, ID3D11ShaderResourceView? backdrop)
    {
        var ctx = _gpu.Context;
        var mapped = ctx.Map(_constants, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
        *(IslandUniforms*)mapped.DataPointer = uniforms;
        ctx.Unmap(_constants, 0);

        ctx.OMSetRenderTargets(target, null);
        ctx.RSSetViewport(0, 0, width, height, 0, 1);
        ctx.IASetInputLayout(null);
        ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        ctx.VSSetShader(_vs);
        ctx.PSSetShader(_ps);
        ctx.PSSetConstantBuffer(0, _constants);
        ctx.PSSetSampler(0, _sampler);
        ctx.PSSetShaderResource(0, backdrop ?? _emptyView);
        ctx.Draw(3, 0);
        ctx.PSSetShaderResource(0, null!);
        ctx.OMSetRenderTargets((ID3D11RenderTargetView)null!, null);
    }

    public void Dispose()
    {
        _emptyView.Dispose();
        _emptyTexture.Dispose();
        _sampler.Dispose();
        _constants.Dispose();
        _ps.Dispose();
        _vs.Dispose();
    }
}
