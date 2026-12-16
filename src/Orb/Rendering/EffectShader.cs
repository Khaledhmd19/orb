using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Orb.Rendering;

[StructLayout(LayoutKind.Sequential)]
internal struct EffectUniforms
{
    public Vector4 View;
    public Vector4 Island;
    public Vector4 Anim;
    public Vector4 Extra;
    public Vector4 ColorA;
    public Vector4 ColorB;
    public Vector4 ColorC;
    public Vector4 ColorD;
}

internal sealed class EffectShader : IDisposable
{
    private const int SparkCount = 260;
    private static readonly string[] Passes = ["PSHalo", "PSBloom", "PSAurora", "PSStreaks", "PSLiquid", "PSStardust", "PSFrame", "PSSpark", "PSSoft"];
    private static readonly HashSet<string> SoftPasses = ["PSBloom", "PSAurora", "PSStardust"];

    private readonly Gpu _gpu;
    private readonly Task<Dictionary<string, byte[]>> _compiled;
    private readonly Dictionary<string, ID3D11PixelShader> _pixel = [];
    private readonly ID3D11Buffer _constants;
    private readonly ID3D11SamplerState _sampler;
    private readonly ID3D11BlendState _blend;
    private ID3D11VertexShader? _full;
    private ID3D11VertexShader? _spark;
    private ID3D11Texture2D? _softTexture;
    private ID3D11RenderTargetView? _softTarget;
    private ID3D11ShaderResourceView? _softView;
    private int _softWidth;
    private int _softHeight;

    public EffectShader(Gpu gpu)
    {
        _gpu = gpu;
        _compiled = Task.Run(CompileAll);
        _constants = gpu.Device.CreateBuffer(new BufferDescription(
            (uint)Marshal.SizeOf<EffectUniforms>(), BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write));
        _sampler = gpu.Device.CreateSamplerState(new SamplerDescription(
            Filter.MinMagMipLinear, TextureAddressMode.Clamp, TextureAddressMode.Clamp, TextureAddressMode.Clamp));
        _blend = gpu.Device.CreateBlendState(new BlendDescription(Blend.One, Blend.InverseSourceAlpha));
    }

    private static Dictionary<string, byte[]> CompileAll()
    {
        using var stream = typeof(EffectShader).Assembly.GetManifestResourceStream("Orb.Shaders.Effects.hlsl")
            ?? throw new InvalidOperationException("Missing shader Effects.hlsl");
        using var reader = new StreamReader(stream);
        var source = reader.ReadToEnd();
        var flags = ShaderFlags.OptimizationLevel3 | ShaderFlags.EnableStrictness;
        byte[] Build(string entry, string profile) => Compiler.Compile(source, entry, "Effects.hlsl", profile, flags, EffectFlags.None).ToArray();
        var result = new Dictionary<string, byte[]>
        {
            ["VSMain"] = Build("VSMain", "vs_4_0"),
            ["VSSpark"] = Build("VSSpark", "vs_4_0"),
        };
        foreach (var pass in Passes) result[pass] = Build(pass, "ps_4_0");
        return result;
    }

    private ID3D11PixelShader Pixel(string pass)
    {
        if (!_pixel.TryGetValue(pass, out var shader)) _pixel[pass] = shader = _gpu.Device.CreatePixelShader(_compiled.Result[pass]);
        return shader;
    }

    private void EnsureSoft(int width, int height)
    {
        if (_softTexture is not null && width == _softWidth && height == _softHeight) return;
        ReleaseSoft();
        _softWidth = width;
        _softHeight = height;
        _softTexture = _gpu.Device.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.R16G16B16A16_Float,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.ShaderResource | BindFlags.RenderTarget,
        });
        _softTarget = _gpu.Device.CreateRenderTargetView(_softTexture);
        _softView = _gpu.Device.CreateShaderResourceView(_softTexture);
    }

    public void ReleaseSoft()
    {
        _softView?.Dispose();
        _softTarget?.Dispose();
        _softTexture?.Dispose();
        _softView = null;
        _softTarget = null;
        _softTexture = null;
    }

    public void Draw(ID3D11RenderTargetView target, int width, int height, string pass, in EffectUniforms uniforms, ID3D11ShaderResourceView? source)
    {
        if (SoftPasses.Contains(pass))
        {
            var w = Math.Max(1, width / 2);
            var h = Math.Max(1, height / 2);
            EnsureSoft(w, h);
            _gpu.Context.ClearRenderTargetView(_softTarget!, new Color4(0, 0, 0, 0));
            var half = uniforms;
            half.View.Z *= 0.5f;
            Fill(_softTarget!, w, h, pass, half, null);
            Fill(target, width, height, "PSSoft", uniforms, _softView);
        }
        else
        {
            Fill(target, width, height, pass, uniforms, source);
        }
        if (pass == "PSStardust") DrawSparks();
        _gpu.Context.OMSetBlendState(null);
        _gpu.Context.OMSetRenderTargets((ID3D11RenderTargetView)null!, null);
    }

    private void DrawSparks()
    {
        _spark ??= _gpu.Device.CreateVertexShader(_compiled.Result["VSSpark"]);
        var ctx = _gpu.Context;
        ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
        ctx.VSSetShader(_spark);
        ctx.PSSetShader(Pixel("PSSpark"));
        ctx.DrawInstanced(4, SparkCount, 0, 0);
    }

    private unsafe void Fill(ID3D11RenderTargetView target, int width, int height, string pass, in EffectUniforms uniforms, ID3D11ShaderResourceView? source)
    {
        _full ??= _gpu.Device.CreateVertexShader(_compiled.Result["VSMain"]);
        var ctx = _gpu.Context;
        var mapped = ctx.Map(_constants, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
        *(EffectUniforms*)mapped.DataPointer = uniforms;
        ctx.Unmap(_constants, 0);

        ctx.OMSetRenderTargets(target, null);
        ctx.OMSetBlendState(_blend);
        ctx.RSSetViewport(0, 0, width, height, 0, 1);
        ctx.IASetInputLayout(null);
        ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        ctx.VSSetShader(_full);
        ctx.VSSetConstantBuffer(0, _constants);
        ctx.PSSetShader(Pixel(pass));
        ctx.PSSetConstantBuffer(0, _constants);
        ctx.PSSetSampler(0, _sampler);
        if (source is not null) ctx.PSSetShaderResource(0, source);
        ctx.Draw(3, 0);
        if (source is not null) ctx.PSSetShaderResource(0, null!);
    }

    public void Dispose()
    {
        ReleaseSoft();
        foreach (var shader in _pixel.Values) shader.Dispose();
        _full?.Dispose();
        _spark?.Dispose();
        _blend.Dispose();
        _sampler.Dispose();
        _constants.Dispose();
    }
}
