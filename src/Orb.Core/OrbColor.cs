using System.Globalization;

namespace Orb.Core;

public readonly record struct OrbColor(float R, float G, float B, float A = 1f)
{
    public static readonly OrbColor Transparent = new(0, 0, 0, 0);
    public static readonly OrbColor Black = new(0, 0, 0);
    public static readonly OrbColor White = new(1, 1, 1);

    public static OrbColor Parse(string? hex, OrbColor fallback = default)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        var s = hex.Trim().TrimStart('#');
        if (!uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) return fallback;
        return s.Length switch
        {
            6 => FromBytes(0xFF, (byte)(v >> 16), (byte)(v >> 8), (byte)v),
            8 => FromBytes((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v),
            _ => fallback,
        };
    }

    public static OrbColor FromBytes(byte a, byte r, byte g, byte b) => new(r / 255f, g / 255f, b / 255f, a / 255f);

    public string ToHex()
    {
        static byte ToByte(float f) => (byte)Math.Clamp(MathF.Round(f * 255f), 0, 255);
        return A >= 0.999f
            ? $"#{ToByte(R):X2}{ToByte(G):X2}{ToByte(B):X2}"
            : $"#{ToByte(A):X2}{ToByte(R):X2}{ToByte(G):X2}{ToByte(B):X2}";
    }

    public OrbColor WithAlpha(float a) => this with { A = a };

    public OrbColor Lerp(OrbColor to, float t) => new(
        R + (to.R - R) * t,
        G + (to.G - G) * t,
        B + (to.B - B) * t,
        A + (to.A - A) * t);

    public float Luminance => 0.2126f * R + 0.7152f * G + 0.0722f * B;

    public static OrbColor FromHsv(float h, float s, float v, float a = 1f)
    {
        h = ((h % 1f) + 1f) % 1f * 6f;
        var i = (int)MathF.Floor(h);
        var f = h - i;
        var p = v * (1 - s);
        var q = v * (1 - s * f);
        var t = v * (1 - s * (1 - f));
        return i switch
        {
            0 => new(v, t, p, a),
            1 => new(q, v, p, a),
            2 => new(p, v, t, a),
            3 => new(p, q, v, a),
            4 => new(t, p, v, a),
            _ => new(v, p, q, a),
        };
    }

    public (float H, float S, float V) ToHsv()
    {
        var max = MathF.Max(R, MathF.Max(G, B));
        var min = MathF.Min(R, MathF.Min(G, B));
        var d = max - min;
        float h = 0;
        if (d > 1e-5f)
        {
            if (max == R) h = ((G - B) / d % 6f + 6f) % 6f;
            else if (max == G) h = (B - R) / d + 2f;
            else h = (R - G) / d + 4f;
            h /= 6f;
        }
        return (h, max <= 0 ? 0 : d / max, max);
    }
}
