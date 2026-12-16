using System.Drawing;
using System.Numerics;
using Vortice.Mathematics;

namespace Orb.Rendering;

internal static class Icons
{
    public static void Play(DrawKit k, Vector2 c, float s, Color4 color)
    {
        using var upright = k.Upright(c.X, c.X);
        var h = s * 0.5f;
        Span<Vector2> pts = [new(c.X - h * 0.72f, c.Y - h), new(c.X + h * 0.98f, c.Y), new(c.X - h * 0.72f, c.Y + h)];
        k.Polygon(pts, color, s * 0.12f);
    }

    public static void Pause(DrawKit k, Vector2 c, float s, Color4 color)
    {
        using var upright = k.Upright(c.X, c.X);
        var w = s * 0.26f;
        var h = s * 0.92f;
        var gap = s * 0.2f;
        k.Fill(new RectangleF(c.X - gap / 2 - w, c.Y - h / 2, w, h), w * 0.32f, color);
        k.Fill(new RectangleF(c.X + gap / 2, c.Y - h / 2, w, h), w * 0.32f, color);
    }

    public static void Next(DrawKit k, Vector2 c, float s, Color4 color) => Skip(k, c, s, color, 1);

    public static void Previous(DrawKit k, Vector2 c, float s, Color4 color) => Skip(k, c, s, color, -1);

    private static void Skip(DrawKit k, Vector2 c, float s, Color4 color, int dir)
    {
        using var upright = k.Upright(c.X, c.X);
        var h = s * 0.36f;
        var w = s * 0.48f;
        for (var i = 0; i < 2; i++)
        {
            var x0 = c.X + dir * (i == 0 ? -w : 0f);
            if (dir > 0)
            {
                k.Polygon([new(x0, c.Y - h), new(x0 + w, c.Y), new(x0, c.Y + h)], color, s * 0.06f);
            }
            else
            {
                k.Polygon([new(x0, c.Y - h), new(x0, c.Y + h), new(x0 - w, c.Y)], color, s * 0.06f);
            }
        }
    }

    public static void Speaker(DrawKit k, Vector2 c, float s, Color4 color, float level, bool muted)
    {
        using var upright = k.Upright(c.X, c.X);
        var u = s / 20f;
        var d = k.Rtl ? -u : u;
        var bx = c.X - 8 * d;
        Span<Vector2> body = [new(bx, c.Y - 3 * u), new(bx + 3.5f * d, c.Y - 3 * u), new(bx + 8 * d, c.Y - 7.5f * u), new(bx + 8 * d, c.Y + 7.5f * u), new(bx + 3.5f * d, c.Y + 3 * u), new(bx, c.Y + 3 * u)];
        k.Polygon(body, color, 1.1f * u);
        var o = new Vector2(bx + 8.6f * d, c.Y);
        if (muted)
        {
            k.Line(o + new Vector2(3 * d, -3 * u), o + new Vector2(9 * d, 3 * u), color, 1.8f * u);
            k.Line(o + new Vector2(3 * d, 3 * u), o + new Vector2(9 * d, -3 * u), color, 1.8f * u);
            return;
        }
        var waves = level <= 0.001f ? 0 : level < 0.34f ? 1 : level < 0.67f ? 2 : 3;
        for (var i = 0; i < 3; i++)
        {
            var r = (3.2f + i * 3.4f) * u;
            var a = i < waves ? 1f : 0.25f;
            k.Arc(o, r, k.Rtl ? 225f : 45f, 90f, color.WithA(color.A * a), 1.7f * u);
        }
    }

    public static void Sun(DrawKit k, Vector2 c, float s, Color4 color, float level)
    {
        using var upright = k.Upright(c.X, c.X);
        var u = s / 20f;
        k.Circle(c, 3.8f * u, color);
        var len = (1.8f + level * 1.6f) * u;
        for (var i = 0; i < 8; i++)
        {
            var a = i * MathF.PI / 4f;
            var d = new Vector2(MathF.Cos(a), MathF.Sin(a));
            k.Line(c + d * 6.2f * u, c + d * (6.2f * u + len), color, 1.7f * u);
        }
    }

    public static void Bell(DrawKit k, Vector2 c, float s, Color4 color)
    {
        using var upright = k.Upright(c.X, c.X);
        var u = s / 20f;
        Span<Vector2> body = [new(c.X - 6.5f * u, c.Y + 4.5f * u), new(c.X - 5.5f * u, c.Y - 2.5f * u), new(c.X, c.Y - 7.5f * u), new(c.X + 5.5f * u, c.Y - 2.5f * u), new(c.X + 6.5f * u, c.Y + 4.5f * u)];
        k.Polygon(body, color, 3.2f * u);
        k.Circle(new Vector2(c.X, c.Y + 6.6f * u), 1.7f * u, color);
    }

    public static void Bluetooth(DrawKit k, Vector2 c, float s, Color4 color)
    {
        using var upright = k.Upright(c.X, c.X);
        var u = s / 20f;
        var w = 1.8f * u;
        Vector2 top = new(c.X, c.Y - 8 * u), bottom = new(c.X, c.Y + 8 * u);
        k.Line(top, bottom, color, w);
        k.Line(top, new Vector2(c.X + 4.5f * u, c.Y - 3.8f * u), color, w);
        k.Line(new Vector2(c.X + 4.5f * u, c.Y - 3.8f * u), new Vector2(c.X - 4.5f * u, c.Y + 3.8f * u), color, w);
        k.Line(bottom, new Vector2(c.X + 4.5f * u, c.Y + 3.8f * u), color, w);
        k.Line(new Vector2(c.X + 4.5f * u, c.Y + 3.8f * u), new Vector2(c.X - 4.5f * u, c.Y - 3.8f * u), color, w);
    }

    public static void Battery(DrawKit k, Vector2 c, float s, Color4 outline, Color4 fill, float level, bool charging)
    {
        using var upright = k.Upright(c.X, c.X);
        var u = s / 20f;
        var body = new RectangleF(c.X - 11 * u, c.Y - 5.5f * u, 20 * u, 11 * u);
        k.Stroke(body, 3.2f * u, outline.WithA(outline.A * 0.55f), 1.3f * u);
        k.Fill(new RectangleF(body.Right + 1.2f * u, c.Y - 2 * u, 1.6f * u, 4 * u), 0.8f * u, outline.WithA(outline.A * 0.55f));
        var inner = new RectangleF(body.X + 2 * u, body.Y + 2 * u, (body.Width - 4 * u) * Math.Clamp(level, 0.04f, 1f), body.Height - 4 * u);
        k.Fill(inner, 1.6f * u, fill);
        if (charging)
        {
            Span<Vector2> bolt = [new(c.X + 0.5f * u, c.Y - 5 * u), new(c.X - 3 * u, c.Y + 0.6f * u), new(c.X - 0.2f * u, c.Y + 0.6f * u), new(c.X - 1.2f * u, c.Y + 5 * u), new(c.X + 3 * u, c.Y - 0.8f * u), new(c.X + 0.2f * u, c.Y - 0.8f * u)];
            k.Polygon(bolt, new Color4(1, 1, 1, outline.A), 0.3f * u);
        }
    }

    public static void Mic(DrawKit k, Vector2 c, float s, Color4 color, bool muted)
    {
        using var upright = k.Upright(c.X, c.X);
        var u = s / 20f;
        k.Fill(new RectangleF(c.X - 3 * u, c.Y - 8 * u, 6 * u, 11 * u), 3 * u, color);
        k.Arc(new Vector2(c.X, c.Y - 1 * u), 6 * u, 90f, 180f, color, 1.6f * u);
        k.Line(new Vector2(c.X, c.Y + 5 * u), new Vector2(c.X, c.Y + 8 * u), color, 1.6f * u);
        if (muted)
        {
            k.Line(new Vector2(c.X - 7 * u, c.Y - 8 * u), new Vector2(c.X + 7 * u, c.Y + 7 * u), color, 1.8f * u);
        }
    }

    public static void CapsLock(DrawKit k, Vector2 c, float s, Color4 color, bool on)
    {
        using var upright = k.Upright(c.X, c.X);
        var u = s / 20f;
        Span<Vector2> arrow = [new(c.X, c.Y - 8 * u), new(c.X + 7 * u, c.Y - 0.5f * u), new(c.X + 3.4f * u, c.Y - 0.5f * u), new(c.X + 3.4f * u, c.Y + 3.5f * u), new(c.X - 3.4f * u, c.Y + 3.5f * u), new(c.X - 3.4f * u, c.Y - 0.5f * u), new(c.X - 7 * u, c.Y - 0.5f * u)];
        if (on)
        {
            k.Polygon(arrow, color, 1.2f * u);
        }
        else
        {
            for (var i = 0; i < arrow.Length; i++)
            {
                k.Line(arrow[i], arrow[(i + 1) % arrow.Length], color, 1.5f * u);
            }
        }
        k.Fill(new RectangleF(c.X - 3.4f * u, c.Y + 5.5f * u, 6.8f * u, 2.4f * u), 0.8f * u, color);
    }

    public static void Note(DrawKit k, Vector2 c, float s, Color4 color)
    {
        using var upright = k.Upright(c.X, c.X);
        var u = s / 20f;
        k.Circle(new Vector2(c.X - 3.5f * u, c.Y + 5 * u), 3 * u, color);
        k.Circle(new Vector2(c.X + 5 * u, c.Y + 3.4f * u), 3 * u, color);
        k.Line(new Vector2(c.X - 0.8f * u, c.Y + 5 * u), new Vector2(c.X - 0.8f * u, c.Y - 6.5f * u), color, 1.8f * u);
        k.Line(new Vector2(c.X + 7.7f * u, c.Y + 3.4f * u), new Vector2(c.X + 7.7f * u, c.Y - 8 * u), color, 1.8f * u);
        Span<Vector2> beam = [new(c.X - 1.7f * u, c.Y - 7 * u), new(c.X + 8.6f * u, c.Y - 9 * u), new(c.X + 8.6f * u, c.Y - 5.4f * u), new(c.X - 1.7f * u, c.Y - 3.4f * u)];
        k.Polygon(beam, color, 0.5f * u);
    }

    public static void Check(DrawKit k, Vector2 c, float s, Color4 color, float progress = 1f)
    {
        using var upright = k.Upright(c.X, c.X);
        var u = s / 20f;
        var a = new Vector2(c.X - 6 * u, c.Y + 0.5f * u);
        var b = new Vector2(c.X - 1.5f * u, c.Y + 5 * u);
        var d = new Vector2(c.X + 7 * u, c.Y - 5.5f * u);
        var p1 = Math.Clamp(progress * 2f, 0f, 1f);
        var p2 = Math.Clamp(progress * 2f - 1f, 0f, 1f);
        k.Line(a, Vector2.Lerp(a, b, p1), color, 2.2f * u);
        if (p2 > 0) k.Line(b, Vector2.Lerp(b, d, p2), color, 2.2f * u);
    }

    public static void Cross(DrawKit k, Vector2 c, float s, Color4 color)
    {
        using var upright = k.Upright(c.X, c.X);
        var u = s / 20f;
        k.Line(c + new Vector2(-5, -5) * u, c + new Vector2(5, 5) * u, color, 2f * u);
        k.Line(c + new Vector2(-5, 5) * u, c + new Vector2(5, -5) * u, color, 2f * u);
    }

    public static void Download(DrawKit k, Vector2 c, float s, Color4 color)
    {
        using var upright = k.Upright(c.X, c.X);
        var u = s / 20f;
        k.Line(new Vector2(c.X, c.Y - 7 * u), new Vector2(c.X, c.Y + 3 * u), color, 1.9f * u);
        k.Line(new Vector2(c.X - 4.5f * u, c.Y - 1.5f * u), new Vector2(c.X, c.Y + 3 * u), color, 1.9f * u);
        k.Line(new Vector2(c.X + 4.5f * u, c.Y - 1.5f * u), new Vector2(c.X, c.Y + 3 * u), color, 1.9f * u);
        k.Line(new Vector2(c.X - 7 * u, c.Y + 7 * u), new Vector2(c.X + 7 * u, c.Y + 7 * u), color, 1.9f * u);
    }

    public static void Headphones(DrawKit k, Vector2 c, float s, Color4 color)
    {
        using var upright = k.Upright(c.X, c.X);
        var u = s / 20f;
        k.Arc(new Vector2(c.X, c.Y + 1 * u), 7.5f * u, 270f, 180f, color, 1.8f * u);
        k.Fill(new RectangleF(c.X - 8.6f * u, c.Y + 1 * u, 4 * u, 7 * u), 1.6f * u, color);
        k.Fill(new RectangleF(c.X + 4.6f * u, c.Y + 1 * u, 4 * u, 7 * u), 1.6f * u, color);
    }

    public static void Shuffle(DrawKit k, Vector2 c, float s, Color4 color)
    {
        using var upright = k.Upright(c.X, c.X);
        var u = s / 20f;
        var w = 1.6f * u;
        k.Line(new Vector2(c.X - 8 * u, c.Y - 5 * u), new Vector2(c.X - 3 * u, c.Y - 5 * u), color, w);
        k.Line(new Vector2(c.X - 3 * u, c.Y - 5 * u), new Vector2(c.X + 3 * u, c.Y + 5 * u), color, w);
        k.Line(new Vector2(c.X + 3 * u, c.Y + 5 * u), new Vector2(c.X + 8 * u, c.Y + 5 * u), color, w);
        k.Line(new Vector2(c.X - 8 * u, c.Y + 5 * u), new Vector2(c.X - 3 * u, c.Y + 5 * u), color, w);
        k.Line(new Vector2(c.X - 3 * u, c.Y + 5 * u), new Vector2(c.X + 3 * u, c.Y - 5 * u), color, w);
        k.Line(new Vector2(c.X + 3 * u, c.Y - 5 * u), new Vector2(c.X + 8 * u, c.Y - 5 * u), color, w);
        k.Line(new Vector2(c.X + 6 * u, c.Y - 7.2f * u), new Vector2(c.X + 8.2f * u, c.Y - 5 * u), color, w);
        k.Line(new Vector2(c.X + 6 * u, c.Y - 2.8f * u), new Vector2(c.X + 8.2f * u, c.Y - 5 * u), color, w);
        k.Line(new Vector2(c.X + 6 * u, c.Y + 2.8f * u), new Vector2(c.X + 8.2f * u, c.Y + 5 * u), color, w);
        k.Line(new Vector2(c.X + 6 * u, c.Y + 7.2f * u), new Vector2(c.X + 8.2f * u, c.Y + 5 * u), color, w);
    }

    public static void Repeat(DrawKit k, Vector2 c, float s, Color4 color, bool one)
    {
        using var upright = k.Upright(c.X, c.X);
        var u = s / 20f;
        var w = 1.6f * u;
        k.Stroke(new RectangleF(c.X - 7.5f * u, c.Y - 4.5f * u, 15 * u, 9 * u), 3.5f * u, color, w);
        k.Line(new Vector2(c.X + 1 * u, c.Y - 6.8f * u), new Vector2(c.X + 3.2f * u, c.Y - 4.5f * u), color, w);
        k.Line(new Vector2(c.X + 1 * u, c.Y - 2.2f * u), new Vector2(c.X + 3.2f * u, c.Y - 4.5f * u), color, w);
        if (one)
        {
            k.Circle(new Vector2(c.X + 7.5f * u, c.Y + 4.5f * u), 3.4f * u, color);
        }
    }

    public static void Gear(DrawKit k, Vector2 c, float s, Color4 color)
    {
        var u = s / 20f;
        for (var i = 0; i < 8; i++)
        {
            var a = i * MathF.PI / 4f;
            var d = new Vector2(MathF.Cos(a), MathF.Sin(a));
            k.Line(c + d * 5 * u, c + d * 8 * u, color, 2.6f * u);
        }
        k.Ring(c, 5.2f * u, color, 2f * u);
    }

    public static void Spinner(DrawKit k, Vector2 c, float r, Color4 color, float time, float width)
    {
        var start = (time * 360f * 1.1f) % 360f;
        var sweep = 70f + 50f * MathF.Sin(time * 2.2f);
        k.Arc(c, r, start, sweep, color, width);
    }
}
