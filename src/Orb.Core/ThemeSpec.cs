namespace Orb.Core;

public enum ThemeMaterial
{
    Solid,
    Glass,
}

public enum GlowMode
{
    None,
    Static,
    Accent,
    Aurora,
}

public sealed class ThemeSpec
{
    public string Id { get; set; } = "custom";
    public string Name { get; set; } = "Custom";
    public string Description { get; set; } = "";
    public bool IsDark { get; set; } = true;

    public ThemeMaterial Material { get; set; } = ThemeMaterial.Solid;
    public string Fill { get; set; } = "#000000";
    public string Fill2 { get; set; } = "#000000";
    public float GradientAngle { get; set; } = 90f;
    public bool AnimatedGradient { get; set; }

    public string Foreground { get; set; } = "#FFFFFF";
    public string SecondaryForeground { get; set; } = "#99FFFFFF";
    public string ControlFill { get; set; } = "#26FFFFFF";

    public string BorderColor { get; set; } = "#00FFFFFF";
    public float BorderWidth { get; set; } = 1f;
    public float BorderHighlight { get; set; } = 0f;

    public string ShadowColor { get; set; } = "#000000";
    public float ShadowOpacity { get; set; } = 0.35f;
    public float ShadowRadius { get; set; } = 18f;
    public float ShadowOffsetY { get; set; } = 6f;

    public float GlassBlur { get; set; } = 2.5f;
    public float GlassRefraction { get; set; } = 0.6f;
    public float GlassEdgeWidth { get; set; } = 14f;
    public string GlassTint { get; set; } = "#33000000";
    public float GlassSaturation { get; set; } = 1.35f;
    public float GlassBrightness { get; set; } = 1f;
    public float GlassChromatic { get; set; } = 0.35f;
    public float GlassSpecular { get; set; } = 0.7f;

    public GlowMode Glow { get; set; } = GlowMode.None;
    public string GlowColor { get; set; } = "#FFFFFF";
    public float GlowRadius { get; set; } = 14f;
    public float GlowIntensity { get; set; } = 0.6f;

    public ThemeSpec Clone() => (ThemeSpec)MemberwiseClone();
}
