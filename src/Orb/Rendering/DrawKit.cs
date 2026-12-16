using System.Drawing;
using System.Numerics;
using Orb.Core;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace Orb.Rendering;

internal enum TextAlign
{
    Left,
    Center,
    Right,
}

internal readonly record struct TextRun(IDWriteTextLayout Layout, bool Rtl);

internal sealed class DrawKit : IDisposable
{
    private readonly Gpu _gpu;
    private readonly ID2D1SolidColorBrush _brush;
    private readonly Dictionary<(string, float, FontWeight), IDWriteTextFormat> _formats = [];
    private readonly Dictionary<(string, float, FontWeight, int), TextRun> _layouts = [];
    private readonly Dictionary<(string, float), IDWriteTextLayout> _glyphs = [];
    private readonly Dictionary<float, IDWriteTextFormat> _glyphFormats = [];
    private string? _glyphFamily;
    private readonly ID2D1StrokeStyle _roundStroke;
    private string _family = "Segoe UI Variable Display";
    private float _mirrorWidth;
    private float _shift;
    private bool _upright;

    public DrawKit(Gpu gpu)
    {
        _gpu = gpu;
        _brush = gpu.D2D.CreateSolidColorBrush(new Color4(1, 1, 1, 1));
        _roundStroke = gpu.D2DFactory.CreateStrokeStyle(new StrokeStyleProperties
        {
            StartCap = CapStyle.Round,
            EndCap = CapStyle.Round,
            DashCap = CapStyle.Round,
            LineJoin = LineJoin.Round,
        });
    }

    public ID2D1DeviceContext Dc => _gpu.D2D;
    public Gpu Gpu => _gpu;

    public string FontFamily
    {
        get => _family;
        set
        {
            if (_family == value) return;
            _family = ResolveFamily(value);
            ClearText();
        }
    }

    public float MirrorWidth
    {
        get => _mirrorWidth;
        set
        {
            if (_mirrorWidth > 0 != value > 0) ClearText();
            _mirrorWidth = value;
        }
    }

    public bool Rtl => _mirrorWidth > 0;

    public bool IsUpright => _upright;

    private bool Flipped => Rtl && !_upright;

    public float MapX(float x) => Flipped ? _mirrorWidth - x : x + _shift;

    public Vector2 Map(Vector2 p) => new(MapX(p.X), p.Y);

    public RectangleF Map(RectangleF r) => new(Flipped ? _mirrorWidth - r.Right : r.X + _shift, r.Y, r.Width, r.Height);

    public RectangleF Logical(RectangleF r) => _upright ? new RectangleF(_mirrorWidth - r.Right - _shift, r.Y, r.Width, r.Height) : r;

    public UprightScope Upright(float left, float right)
    {
        if (!Flipped) return default;
        _upright = true;
        _shift = _mirrorWidth - right - left;
        return new UprightScope(this);
    }

    public readonly ref struct UprightScope(DrawKit? kit)
    {
        public void Dispose()
        {
            if (kit is null) return;
            kit._upright = false;
            kit._shift = 0f;
        }
    }

    private string ResolveFamily(string family)
    {
        using var collection = _gpu.DWrite.GetSystemFontCollection(false);
        return collection.FindFamilyName(family, out _) ? family : "Segoe UI";
    }

    public ID2D1SolidColorBrush Brush(Color4 color)
    {
        _brush.Color = color;
        return _brush;
    }

    public static Color4 C(OrbColor c, float alpha = 1f) => new(c.R, c.G, c.B, c.A * alpha);

    public IDWriteTextFormat Format(float size, FontWeight weight)
    {
        var key = (_family, MathF.Round(size, 1), weight);
        if (!_formats.TryGetValue(key, out var format))
        {
            format = _gpu.DWrite.CreateTextFormat(_family, null!, weight, Vortice.DirectWrite.FontStyle.Normal, FontStretch.Normal, key.Item2, "en-us");
            format.WordWrapping = WordWrapping.NoWrap;
            format.ParagraphAlignment = ParagraphAlignment.Near;
            _formats[key] = format;
        }
        return format;
    }

    public TextRun Layout(string text, float size, FontWeight weight)
    {
        var key = (text, MathF.Round(size, 1), weight, _family.GetHashCode());
        if (!_layouts.TryGetValue(key, out var run))
        {
            if (_layouts.Count > 160) ClearLayouts();
            var layout = _gpu.DWrite.CreateTextLayout(text, Format(size, weight), 100000f, 1000f);
            run = new TextRun(layout, Rtl ? L.HasRtl(text) : L.StartsRtl(text));
            if (run.Rtl)
            {
                layout.ReadingDirection = ReadingDirection.RightToLeft;
                layout.TextAlignment = TextAlignment.Trailing;
            }
            _layouts[key] = run;
        }
        return run;
    }

    public SizeF Measure(string text, float size, FontWeight weight = FontWeight.Regular)
    {
        if (string.IsNullOrEmpty(text)) return SizeF.Empty;
        var m = Layout(text, size, weight).Layout.Metrics;
        return new SizeF(m.WidthIncludingTrailingWhitespace, m.Height);
    }

    public float Text(string text, float x, float y, float size, FontWeight weight, Color4 color, TextAlign align = TextAlign.Left)
    {
        if (string.IsNullOrEmpty(text) || color.A <= 0.003f) return 0;
        var layout = Layout(text, size, weight).Layout;
        var m = layout.Metrics;
        var w = m.WidthIncludingTrailingWhitespace;
        var dx = align switch
        {
            TextAlign.Center => -w / 2f,
            TextAlign.Right => Flipped ? 0f : -w,
            _ => Flipped ? -w : 0f,
        };
        Dc.DrawTextLayout(new Vector2(MapX(x) + dx, y), layout, Brush(color), DrawTextOptions.EnableColorFont);
        return w;
    }

    public void TextClipped(string text, RectangleF box, float size, FontWeight weight, Color4 color, float scroll = 0f, float fade = 0f)
    {
        if (string.IsNullOrEmpty(text) || color.A <= 0.003f) return;
        box = Map(box);
        var (layout, rtl) = Layout(text, size, weight);
        var m = layout.Metrics;
        var width = m.WidthIncludingTrailingWhitespace;
        var y = box.Y + (box.Height - m.Height) / 2f;
        var overflow = width > box.Width + 0.5f;
        if (!overflow)
        {
            Dc.DrawTextLayout(new Vector2(Flipped ? box.Right - width : box.X, y), layout, Brush(color), DrawTextOptions.EnableColorFont);
            return;
        }

        ID2D1LinearGradientBrush? mask = null;
        ID2D1GradientStopCollection? stops = null;
        if (fade > 0)
        {
            var f = Math.Clamp(fade / box.Width, 0.001f, 0.45f);
            var startAlpha = scroll > 0.5f ? 0f : 1f;
            stops = Dc.CreateGradientStopCollection(
            [
                new GradientStop(0, new Color4(1, 1, 1, rtl ? 0f : startAlpha)),
                new GradientStop(f, new Color4(1, 1, 1, 1)),
                new GradientStop(1 - f, new Color4(1, 1, 1, 1)),
                new GradientStop(1, new Color4(1, 1, 1, rtl ? startAlpha : 0f)),
            ]);
            mask = Dc.CreateLinearGradientBrush(
                new LinearGradientBrushProperties(new Vector2(box.Left, 0), new Vector2(box.Right, 0)), stops);
        }

        Dc.PushLayer(new LayerParameters1
        {
            ContentBounds = new Vortice.RawRectF(box.Left, box.Top - 4, box.Right, box.Bottom + 4),
            MaskTransform = Matrix3x2.Identity,
            Opacity = 1f,
            OpacityBrush = mask,
            LayerOptions = LayerOptions1.None,
            MaskAntialiasMode = AntialiasMode.PerPrimitive,
        }, null!);
        var x = rtl ? box.Right - width + scroll : box.X - scroll;
        Dc.DrawTextLayout(new Vector2(x, y), layout, Brush(color), DrawTextOptions.EnableColorFont);
        if (scroll > 0)
        {
            var gap = size * 3f;
            Dc.DrawTextLayout(new Vector2(rtl ? x - width - gap : x + width + gap, y), layout, Brush(color), DrawTextOptions.EnableColorFont);
        }
        Dc.PopLayer();
        mask?.Dispose();
        stops?.Dispose();
    }

    public float TextWidth(string text, float size, FontWeight weight) => Measure(text, size, weight).Width;

    private string GlyphFamily()
    {
        if (_glyphFamily is not null) return _glyphFamily;
        using var collection = _gpu.DWrite.GetSystemFontCollection(false);
        _glyphFamily = collection.FindFamilyName("Segoe Fluent Icons", out _) ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
        return _glyphFamily;
    }

    public void Glyph(string glyph, Vector2 center, float size, Color4 color)
    {
        if (string.IsNullOrEmpty(glyph) || color.A <= 0.003f) return;
        var key = (glyph, MathF.Round(size, 1));
        if (!_glyphs.TryGetValue(key, out var layout))
        {
            if (!_glyphFormats.TryGetValue(key.Item2, out var format))
            {
                format = _gpu.DWrite.CreateTextFormat(GlyphFamily(), null!, FontWeight.Regular, Vortice.DirectWrite.FontStyle.Normal, FontStretch.Normal, key.Item2, "en-us");
                format.WordWrapping = WordWrapping.NoWrap;
                _glyphFormats[key.Item2] = format;
            }
            layout = _gpu.DWrite.CreateTextLayout(glyph, format, 1000f, 1000f);
            _glyphs[key] = layout;
        }
        var m = layout.Metrics;
        Dc.DrawTextLayout(new Vector2(MapX(center.X) - m.WidthIncludingTrailingWhitespace / 2f, center.Y - m.Height / 2f), layout, Brush(color), DrawTextOptions.EnableColorFont);
    }

    public void Fill(RectangleF r, float radius, Color4 color)
    {
        if (color.A <= 0.003f) return;
        Dc.FillRoundedRectangle(new RoundedRectangle(Map(r), radius, radius), Brush(color));
    }

    public void FillVertical(RectangleF r, float radius, Color4 top, Color4 bottom)
    {
        using var stops = Dc.CreateGradientStopCollection([new GradientStop(0, top), new GradientStop(1, bottom)]);
        using var brush = Dc.CreateLinearGradientBrush(new LinearGradientBrushProperties(new Vector2(0, r.Top), new Vector2(0, r.Bottom)), stops);
        Dc.FillRoundedRectangle(new RoundedRectangle(Map(r), radius, radius), brush);
    }

    public void Stroke(RectangleF r, float radius, Color4 color, float width)
    {
        if (color.A <= 0.003f) return;
        Dc.DrawRoundedRectangle(new RoundedRectangle(Map(r), radius, radius), Brush(color), width);
    }

    public void Circle(Vector2 c, float r, Color4 color)
    {
        if (color.A <= 0.003f) return;
        Dc.FillEllipse(new Ellipse(Map(c), r, r), Brush(color));
    }

    public void Ring(Vector2 c, float r, Color4 color, float width)
    {
        if (color.A <= 0.003f) return;
        Dc.DrawEllipse(new Ellipse(Map(c), r, r), Brush(color), width);
    }

    public void Line(Vector2 a, Vector2 b, Color4 color, float width)
    {
        if (color.A <= 0.003f) return;
        Dc.DrawLine(Map(a), Map(b), Brush(color), width, _roundStroke);
    }

    public void Arc(Vector2 c, float r, float startDeg, float sweepDeg, Color4 color, float width)
    {
        if (color.A <= 0.003f || MathF.Abs(sweepDeg) < 0.01f) return;
        if (sweepDeg >= 359.9f)
        {
            Ring(c, r, color, width);
            return;
        }
        c = Map(c);
        using var geo = _gpu.D2DFactory.CreatePathGeometry();
        using (var sink = geo.Open())
        {
            var a0 = (startDeg - 90f) * MathF.PI / 180f;
            var a1 = (startDeg + sweepDeg - 90f) * MathF.PI / 180f;
            sink.BeginFigure(c + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * r, FigureBegin.Hollow);
            sink.AddArc(new ArcSegment
            {
                Point = c + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * r,
                Size = new Vortice.Mathematics.Size(r, r),
                RotationAngle = 0,
                SweepDirection = SweepDirection.Clockwise,
                ArcSize = sweepDeg > 180 ? ArcSize.Large : ArcSize.Small,
            });
            sink.EndFigure(FigureEnd.Open);
            sink.Close();
        }
        Dc.DrawGeometry(geo, Brush(color), width, _roundStroke);
    }

    public void Polygon(scoped ReadOnlySpan<Vector2> points, Color4 color, float cornerRadius = 0f)
    {
        if (color.A <= 0.003f || points.Length < 3) return;
        Span<Vector2> mapped = stackalloc Vector2[points.Length];
        for (var i = 0; i < points.Length; i++) mapped[i] = Map(points[i]);
        points = mapped;
        using var geo = _gpu.D2DFactory.CreatePathGeometry();
        using (var sink = geo.Open())
        {
            if (cornerRadius <= 0)
            {
                sink.BeginFigure(points[0], FigureBegin.Filled);
                for (var i = 1; i < points.Length; i++) sink.AddLine(points[i]);
            }
            else
            {
                var n = points.Length;
                sink.BeginFigure(Corner(points, 0, false, cornerRadius), FigureBegin.Filled);
                for (var k = 1; k <= n; k++)
                {
                    var i = k % n;
                    sink.AddLine(Corner(points, i, true, cornerRadius));
                    sink.AddQuadraticBezier(new QuadraticBezierSegment { Point1 = points[i], Point2 = Corner(points, i, false, cornerRadius) });
                }
            }
            sink.EndFigure(FigureEnd.Closed);
            sink.Close();
        }
        Dc.FillGeometry(geo, Brush(color));
    }

    private static Vector2 Corner(ReadOnlySpan<Vector2> points, int i, bool entering, float radius)
    {
        var n = points.Length;
        var p = points[i];
        var q = points[(i + (entering ? n - 1 : 1)) % n];
        var dir = Vector2.Normalize(q - p);
        var len = Vector2.Distance(p, q);
        return p + dir * MathF.Min(radius, len * 0.45f);
    }

    public void PushClip(RectangleF r, float radius, float opacity = 1f)
    {
        r = Map(r);
        var geo = _gpu.D2DFactory.CreateRoundedRectangleGeometry(new RoundedRectangle(r, radius, radius));
        Dc.PushLayer(new LayerParameters1
        {
            ContentBounds = new Vortice.RawRectF(r.Left, r.Top, r.Right, r.Bottom),
            GeometricMask = geo,
            MaskAntialiasMode = AntialiasMode.PerPrimitive,
            MaskTransform = Matrix3x2.Identity,
            Opacity = opacity,
            LayerOptions = LayerOptions1.None,
        }, null!);
        geo.Dispose();
    }

    public void PushOpacity(float opacity, RectangleF bounds)
    {
        bounds = Map(bounds);
        Dc.PushLayer(new LayerParameters1
        {
            ContentBounds = new Vortice.RawRectF(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom),
            MaskTransform = Matrix3x2.Identity,
            Opacity = opacity,
            LayerOptions = LayerOptions1.None,
            MaskAntialiasMode = AntialiasMode.PerPrimitive,
        }, null!);
    }

    public void PopLayer() => Dc.PopLayer();

    public void Image(ID2D1Bitmap bitmap, RectangleF r, float radius, float opacity = 1f)
    {
        var size = bitmap.Size;
        if (size.Width <= 0 || size.Height <= 0) return;
        r = Map(r);
        var scale = MathF.Max(r.Width / size.Width, r.Height / size.Height);
        var ox = r.X + (r.Width - size.Width * scale) / 2f;
        var oy = r.Y + (r.Height - size.Height * scale) / 2f;
        using var brush = Dc.CreateBitmapBrush(bitmap, new BitmapBrushProperties1
        {
            ExtendModeX = ExtendMode.Clamp,
            ExtendModeY = ExtendMode.Clamp,
            InterpolationMode = Vortice.Direct2D1.InterpolationMode.HighQualityCubic,
        }, new BrushProperties { Opacity = opacity, Transform = Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(ox, oy) });
        Dc.FillRoundedRectangle(new RoundedRectangle(r, radius, radius), brush);
    }

    public void ClearText()
    {
        foreach (var l in _glyphs.Values) l.Dispose();
        _glyphs.Clear();
        foreach (var f in _glyphFormats.Values) f.Dispose();
        _glyphFormats.Clear();
        ClearLayouts();
        foreach (var f in _formats.Values) f.Dispose();
        _formats.Clear();
    }

    private void ClearLayouts()
    {
        foreach (var run in _layouts.Values) run.Layout.Dispose();
        _layouts.Clear();
    }

    public void Dispose()
    {
        ClearText();
        _roundStroke.Dispose();
        _brush.Dispose();
    }
}

internal static class ColorExtensions
{
    public static Color4 WithA(this Color4 c, float a) => new(c.R, c.G, c.B, a);
}
