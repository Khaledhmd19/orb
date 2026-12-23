using System.Drawing;
using System.Numerics;
using Orb.Core;
using Orb.Rendering;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace Orb.Island;

internal sealed partial class IslandScene
{
    private bool _marqueeActive;

    private static Vector4 Premul(OrbColor c, float alpha = 1f)
    {
        var a = Math.Clamp(c.A * alpha, 0f, 1f);
        return new Vector4(c.R * a, c.G * a, c.B * a, a);
    }

    public bool ResolveGlass()
    {
        var wantsGlass = _theme.Material == ThemeMaterial.Glass && !_settings.Advanced.ReducedTransparency && CaptureAvailable;
        if (wantsGlass && BatterySaver && _settings.Advanced.GlassOnBattery == GlassQuality.Solid) wantsGlass = false;
        GlassActive = wantsGlass;
        return wantsGlass;
    }

    public IslandUniforms BuildUniforms(float backdropWidth, float backdropHeight)
    {
        var t = _theme;
        var shape = ShapeRect;
        var radius = MathF.Min(_r.Value * (shape.Height / MathF.Max(_h.Value, 1f)), MathF.Min(shape.Width, shape.Height) / 2f);
        var rect = _kit.Map(ToEdge(shape, radius));
        var capsule = Math.Clamp((radius / MathF.Max(MathF.Min(shape.Width, shape.Height) / 2f, 1f) - 0.72f) / 0.28f, 0f, 1f);
        var n = _settings.Appearance.CornerStyle == CornerStyle.Round ? 2f : 4.2f + (2f - 4.2f) * capsule;

        var u = new IslandUniforms
        {
            Rect = new Vector4(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f, rect.Width / 2f, rect.Height / 2f),
            Shape = new Vector4(radius, n, Attached ? 1 : 0, _time),
            Viewport = new Vector4(CanvasWidth, CanvasHeight, S, 0),
        };

        var b = Math.Clamp(_bubble.Value, 0f, 1.2f);
        if (b > 0.01f)
        {
            var br = _kit.Map(BubbleRect);
            u.Rect2 = new Vector4(br.X + br.Width / 2f, br.Y + br.Height / 2f, br.Width / 2f, br.Height / 2f);
            u.Shape2 = new Vector4(br.Width / 2f, 9f * S * Math.Clamp(1.2f - b, 0.25f, 1f), 1, 0);
        }

        var glass = ResolveGlass();
        var angle = t.GradientAngle * MathF.PI / 180f;
        u.Grad = new Vector4(MathF.Cos(angle), MathF.Sin(angle), t.AnimatedGradient ? 1 : 0, Math.Clamp(_opacity.Value, 0f, 1f));

        if (glass)
        {
            var reduced = BatterySaver && _settings.Advanced.GlassOnBattery == GlassQuality.Reduced;
            var lodBoost = MathF.Log2(MathF.Max(S, 0.5f));
            u.Glass = new Vector4(1, MathF.Max(0, t.GlassBlur + lodBoost + (reduced ? 0.8f : 0f)), reduced ? t.GlassRefraction * 0.5f : t.GlassRefraction, t.GlassEdgeWidth * S);
            u.Glass2 = new Vector4(t.GlassSaturation, t.GlassBrightness, reduced ? 0f : t.GlassChromatic, t.GlassSpecular);
            u.Tint = Premul(OrbColor.Parse(t.GlassTint, OrbColor.Transparent));
            u.Backdrop = new Vector4(0, 0, 1f / MathF.Max(backdropWidth, 1f), 1f / MathF.Max(backdropHeight, 1f));
        }
        else if (t.Material == ThemeMaterial.Glass)
        {
            var tint = OrbColor.Parse(t.GlassTint, OrbColor.Black);
            var baseColor = t.IsDark ? new OrbColor(0.11f, 0.11f, 0.12f) : new OrbColor(0.95f, 0.95f, 0.97f);
            var solid = baseColor.Lerp(tint with { A = 1f }, tint.A);
            u.Fill = Premul(solid);
            u.Fill2 = Premul(solid);
        }
        else
        {
            u.Fill = Premul(OrbColor.Parse(t.Fill, OrbColor.Black));
            u.Fill2 = Premul(OrbColor.Parse(t.Fill2, OrbColor.Black));
        }

        var border = OrbColor.Parse(t.BorderColor, OrbColor.Transparent);
        u.Border = Premul(border);
        u.BorderParams = new Vector4(MathF.Max(t.BorderWidth, 0f) * S, t.BorderHighlight, 0, 0);

        var shadow = OrbColor.Parse(t.ShadowColor, OrbColor.Black);
        u.Shadow = Premul(shadow, t.ShadowOpacity);
        u.ShadowParams = new Vector4(t.ShadowRadius * S, t.ShadowOffsetY * S, 0, 0);

        switch (t.Glow)
        {
            case GlowMode.Static:
                u.Glow = Premul(OrbColor.Parse(t.GlowColor, OrbColor.White));
                u.GlowParams = new Vector4(1, t.GlowRadius * S, t.GlowIntensity, 0);
                break;
            case GlowMode.Accent:
                u.Glow = Premul(_accent);
                u.GlowParams = new Vector4(1, t.GlowRadius * S, t.GlowIntensity * (CurrentMedia.IsPlaying ? 1f : 0.55f), 0);
                break;
            case GlowMode.Aurora:
                u.Glow = Premul(OrbColor.White);
                u.GlowParams = new Vector4(2, t.GlowRadius * S, t.GlowIntensity, 0);
                break;
        }
        return u;
    }

    public void DrawContent(float dt)
    {
        _hits.Clear();
        _marqueeActive = false;
        var dc = _kit.Dc;
        var shape = ShapeRect;
        var radius = MathF.Min(_r.Value * (shape.Height / MathF.Max(_h.Value, 1f)), MathF.Min(shape.Width, shape.Height) / 2f);
        var opacity = Math.Clamp(_opacity.Value, 0f, 1f);
        if (opacity <= 0.003f) return;

        var clip = ToEdge(shape, radius);

        foreach (var (kind, slot) in _slots)
        {
            var alpha = Math.Clamp(slot.Alpha.Value, 0f, 1f) * opacity;
            if (alpha <= 0.004f || kind == ViewKind.None) continue;
            var size = TargetSize(kind);
            var w = size.Width * S;
            var h = size.Height * S;
            var rect = new RectangleF(LeftFor(w), TopFor(h), w, h);
            var anchor = Side
                ? new Vector2(_kit.MapX(Anchor < 0 ? rect.X : rect.Right), rect.Y + h / 2f)
                : new Vector2(_kit.MapX(rect.X + w / 2f), Bottom ? rect.Bottom : rect.Y);
            if (IsCompact(kind) && DotsVisible) rect = Side ? new RectangleF(rect.X, rect.Y, rect.Width, rect.Height - U(DotLane)) : new RectangleF(rect.X, rect.Y, rect.Width - U(DotLane), rect.Height);
            if (HasRail(kind) && kind != ViewKind.Rail) rect = new RectangleF(rect.X, rect.Y, rect.Width, rect.Height - U(RailH));
            var scale = slot.Scale.Value;
            _kit.PushClip(clip, radius, alpha);
            dc.Transform = Matrix3x2.CreateTranslation(_kit.Rtl ? -slot.Offset.Value : slot.Offset.Value, 0f) * Matrix3x2.CreateScale(scale, anchor);
            var collectHits = kind == _view && alpha > 0.5f;
            var hitStart = _hits.Count;
            DrawView(kind, rect, dt);
            if (!collectHits && _hits.Count > hitStart) _hits.RemoveRange(hitStart, _hits.Count - hitStart);
            dc.Transform = Matrix3x2.Identity;
            _kit.PopLayer();
        }

        if (_railA.Value > 0.01f)
        {
            var railAlpha = Math.Clamp(_railA.Value, 0f, 1f) * opacity;
            _kit.PushClip(clip, radius, railAlpha);
            DrawRail(shape, _view != ViewKind.Rail && HasRail(_view));
            _kit.PopLayer();
        }

        if (IsCompact(_view) && DotsVisible)
        {
            _kit.PushClip(clip, radius, opacity);
            DrawPrivacyDots(shape);
            _kit.PopLayer();
        }

        var bubble = Math.Clamp(_bubble.Value, 0f, 1f);
        if (bubble > 0.3f)
        {
            var br = BubbleRect;
            var center = new Vector2(br.X + br.Width / 2f, br.Y + br.Height / 2f);
            _kit.PushOpacity(Math.Clamp((bubble - 0.3f) / 0.7f, 0f, 1f) * opacity, RectangleF.Inflate(br, U(8f), U(8f)));
            if (OverBubble && !_expanded) _kit.Circle(center, br.Width / 2f, Ctl);
            if (BubbleActivity is { } activity) DrawActivityBadge(activity, center, br.Width / 2f, _bubbleProgress.Value, icon: true);
            else DrawShelfSatellite(center, br.Width / 2f);
            _kit.PopLayer();
            if (_bubbleIsActivity)
            {
                AddHit(br, ExpandBubble);
            }
            else
            {
                AddHit(br, () => OpenPanel(Panel.Shelf, DateTime.UtcNow));
            }
        }

        DrawClipGhost();
        if (_settings.Advanced.ShowDebugOverlay) DrawDebugOverlay(dt);
    }

    private float _fps;

    public float FrameCpuMs { get; set; }

    private void DrawDebugOverlay(float dt)
    {
        if (dt > 0) _fps = _fps <= 0 ? 1f / dt : _fps * 0.9f + 0.1f / dt;
        var text = $"{_fps:0} fps · {FrameCpuMs:0.0} ms · {_view}";
        var size = 11f * S;
        var width = _kit.TextWidth(text, size, FontWeight.Medium) + 16f * S;
        var box = new RectangleF(LeftFor(width), CanvasHeight - 26f * S, width, 20f * S);
        _kit.Fill(box, box.Height / 2f, new Color4(0f, 0f, 0f, 0.72f));
        _kit.Text(text, box.X + width / 2f, box.Y + 3f * S, size, FontWeight.Medium, new Color4(0.4f, 1f, 0.55f, 1f), TextAlign.Center);
    }
}
