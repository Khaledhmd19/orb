using System.Buffers.Binary;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Orb.Services;

internal static class ClipImage
{
    private const int InfoHeader = 40;

    public static byte[]? BitmapFile(byte[] dib)
    {
        if (dib.Length < InfoHeader) return null;
        var headerSize = BinaryPrimitives.ReadInt32LittleEndian(dib);
        if (headerSize < InfoHeader || headerSize > dib.Length) return null;
        var bits = BinaryPrimitives.ReadInt16LittleEndian(dib.AsSpan(14));
        var compression = BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(16));
        var used = BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(32));
        var colors = bits <= 8 ? used > 0 ? used : 1 << bits : 0;
        var offset = 14L + headerSize + (compression == 3 && headerSize == InfoHeader ? 12 : 0) + colors * 4L;
        if (offset > dib.Length + 14L) return null;
        var file = new byte[dib.Length + 14];
        file[0] = (byte)'B';
        file[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(2), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), (int)offset);
        dib.CopyTo(file, 14);
        return file;
    }

    public static async Task<(byte[] Png, int Width, int Height)> EncodeAsync(byte[] source)
    {
        using var bitmap = await DecodeAsync(source);
        using var output = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
        encoder.SetSoftwareBitmap(bitmap);
        await encoder.FlushAsync();
        var png = new byte[output.Size];
        await output.GetInputStreamAt(0).ReadAsync(png.AsBuffer(), (uint)png.Length, InputStreamOptions.None);
        return (png, bitmap.PixelWidth, bitmap.PixelHeight);
    }

    public static async Task<byte[]> ToDibAsync(byte[] png)
    {
        using var bitmap = await DecodeAsync(png);
        var width = bitmap.PixelWidth;
        var height = bitmap.PixelHeight;
        var stride = width * 4;
        var pixels = new byte[stride * height];
        bitmap.CopyToBuffer(pixels.AsBuffer());
        var dib = new byte[InfoHeader + pixels.Length];
        BinaryPrimitives.WriteInt32LittleEndian(dib, InfoHeader);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), width);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), height);
        BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(12), 1);
        BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(14), 32);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(20), pixels.Length);
        for (var y = 0; y < height; y++) pixels.AsSpan(y * stride, stride).CopyTo(dib.AsSpan(InfoHeader + (height - 1 - y) * stride));
        return dib;
    }

    private static async Task<SoftwareBitmap> DecodeAsync(byte[] source)
    {
        using var input = new InMemoryRandomAccessStream();
        await input.WriteAsync(source.AsBuffer());
        input.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(input);
        return await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
    }
}
