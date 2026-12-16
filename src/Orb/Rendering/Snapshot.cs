using System.IO.Compression;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace Orb.Rendering;

internal static class Snapshot
{
    public static unsafe void Save(Gpu gpu, ID3D11Texture2D source, ID3D11Texture2D? backdrop, string path)
    {
        var pixels = Read(gpu, source, out var width, out var height);
        byte[]? under = null;
        if (backdrop is not null)
        {
            under = Read(gpu, backdrop, out var bw, out var bh);
            if (bw != width || bh != height) under = null;
        }

        var rgba = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            var o = i * 4;
            float b = pixels[o], g = pixels[o + 1], r = pixels[o + 2], a = pixels[o + 3];
            if (under is not null)
            {
                var k = 1f - a / 255f;
                b += under[o] * k;
                g += under[o + 1] * k;
                r += under[o + 2] * k;
                a = 255;
            }
            else if (a > 0)
            {
                var s = 255f / a;
                b *= s;
                g *= s;
                r *= s;
            }
            rgba[o] = (byte)Math.Clamp(r, 0, 255);
            rgba[o + 1] = (byte)Math.Clamp(g, 0, 255);
            rgba[o + 2] = (byte)Math.Clamp(b, 0, 255);
            rgba[o + 3] = (byte)Math.Clamp(a, 0, 255);
        }
        WritePng(path, width, height, rgba);
    }

    private static unsafe byte[] Read(Gpu gpu, ID3D11Texture2D source, out int width, out int height)
    {
        var desc = source.Description;
        width = (int)desc.Width;
        height = (int)desc.Height;
        var stagingDesc = new Texture2DDescription
        {
            Width = desc.Width,
            Height = desc.Height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Staging,
            CPUAccessFlags = CpuAccessFlags.Read,
        };
        using var staging = gpu.Device.CreateTexture2D(stagingDesc);
        gpu.Context.CopySubresourceRegion(staging, 0, 0, 0, 0, source, 0, null);
        var map = gpu.Context.Map(staging, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            var result = new byte[width * height * 4];
            for (var y = 0; y < height; y++)
            {
                new ReadOnlySpan<byte>((byte*)map.DataPointer + y * map.RowPitch, width * 4).CopyTo(result.AsSpan(y * width * 4));
            }
            return result;
        }
        finally
        {
            gpu.Context.Unmap(staging, 0);
        }
    }

    private static void WritePng(string path, int width, int height, byte[] rgba)
    {
        using var file = File.Create(path);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        WriteInt(header, 0, width);
        WriteInt(header, 4, height);
        header[8] = 8;
        header[9] = 6;
        Chunk(file, "IHDR", header);
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Fastest, true))
        {
            for (var y = 0; y < height; y++)
            {
                z.WriteByte(0);
                z.Write(rgba, y * width * 4, width * 4);
            }
        }
        Chunk(file, "IDAT", raw.ToArray());
        Chunk(file, "IEND", []);
    }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4];
        WriteInt(len, 0, data.Length);
        s.Write(len);
        var typed = new byte[4 + data.Length];
        System.Text.Encoding.ASCII.GetBytes(type, typed);
        data.CopyTo(typed, 4);
        s.Write(typed);
        var crc = new byte[4];
        WriteInt(crc, 0, (int)Crc32(typed));
        s.Write(crc);
    }

    private static uint Crc32(byte[] data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var d in data)
        {
            c ^= d;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        }
        return c ^ 0xFFFFFFFFu;
    }

    private static void WriteInt(byte[] b, int o, int v)
    {
        b[o] = (byte)(v >> 24);
        b[o + 1] = (byte)(v >> 16);
        b[o + 2] = (byte)(v >> 8);
        b[o + 3] = (byte)v;
    }
}
