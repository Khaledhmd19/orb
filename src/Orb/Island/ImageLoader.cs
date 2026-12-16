using Orb.Core;
using Orb.Rendering;
using Vortice.Direct2D1;
using Vortice.WIC;

namespace Orb.Island;

internal static class ImageLoader
{
    public static (ID2D1Bitmap1? Bitmap, OrbColor? Dominant) Load(Gpu gpu, byte[]? bytes, int maxSize = 256)
    {
        if (bytes is null || bytes.Length == 0) return (null, null);
        try
        {
            using var stream = new MemoryStream(bytes);
            using var decoder = gpu.Wic.CreateDecoderFromStream(stream, DecodeOptions.CacheOnLoad);
            using var frame = decoder.GetFrame(0);
            var size = frame.Size;
            using var scaler = gpu.Wic.CreateBitmapScaler();
            var scale = Math.Min(1.0, maxSize / (double)Math.Max(size.Width, size.Height));
            var w = Math.Max(1, (uint)(size.Width * scale));
            var h = Math.Max(1, (uint)(size.Height * scale));
            scaler.Initialize(frame, w, h, Vortice.WIC.BitmapInterpolationMode.Fant);
            using var converter = gpu.Wic.CreateFormatConverter();
            converter.Initialize(scaler, PixelFormat.Format32bppPBGRA, BitmapDitherType.None, null, 0, BitmapPaletteType.Custom);
            var bitmap = gpu.D2D.CreateBitmapFromWicBitmap(converter, null);
            var dominant = Dominant(gpu, converter, w, h);
            return (bitmap, dominant);
        }
        catch (Exception ex)
        {
            Log.Error("image.load", ex);
            return (null, null);
        }
    }

    private static OrbColor? Dominant(Gpu gpu, IWICBitmapSource source, uint w, uint h)
    {
        using var scaler = gpu.Wic.CreateBitmapScaler();
        scaler.Initialize(source, 24, 24, Vortice.WIC.BitmapInterpolationMode.Fant);
        var pixels = new byte[24 * 24 * 4];
        scaler.CopyPixels(24 * 4, pixels);
        double r = 0, g = 0, b = 0, weight = 0;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var a = pixels[i + 3] / 255.0;
            if (a < 0.5) continue;
            var pb = pixels[i] / 255.0 / a;
            var pg = pixels[i + 1] / 255.0 / a;
            var pr = pixels[i + 2] / 255.0 / a;
            var c = new OrbColor((float)pr, (float)pg, (float)pb);
            var (_, s, v) = c.ToHsv();
            var wgt = 0.05 + s * s * v;
            r += pr * wgt;
            g += pg * wgt;
            b += pb * wgt;
            weight += wgt;
        }
        if (weight <= 0) return null;
        var color = new OrbColor((float)(r / weight), (float)(g / weight), (float)(b / weight));
        var (hh, ss, vv) = color.ToHsv();
        return OrbColor.FromHsv(hh, Math.Clamp(ss * 1.25f, 0.35f, 0.95f), Math.Clamp(vv * 1.15f, 0.72f, 1f));
    }
}
