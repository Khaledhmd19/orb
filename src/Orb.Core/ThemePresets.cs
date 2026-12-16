namespace Orb.Core;

public static class ThemePresets
{
    public const string DefaultId = "midnight";

    public static IReadOnlyList<ThemeSpec> All { get; } =
    [
        new()
        {
            Id = "midnight",
            Name = "Midnight",
            Description = "Pure black, exactly like the original island.",
            Fill = "#000000",
            Fill2 = "#000000",
            ShadowOpacity = 0.28f,
        },
        new()
        {
            Id = "liquid-glass",
            Name = "Liquid Glass",
            Description = "Clear lensing glass that bends what is behind it.",
            Material = ThemeMaterial.Glass,
            GlassBlur = 1.2f,
            GlassRefraction = 0.85f,
            GlassEdgeWidth = 16f,
            GlassTint = "#24000000",
            GlassSaturation = 1.5f,
            GlassBrightness = 1.04f,
            GlassChromatic = 0.45f,
            GlassSpecular = 0.9f,
            BorderColor = "#8CFFFFFF",
            BorderHighlight = 0.9f,
            ShadowOpacity = 0.22f,
        },
        new()
        {
            Id = "liquid-glass-dark",
            Name = "Liquid Glass Dark",
            Description = "Smoked glass that stays readable on any wallpaper.",
            Material = ThemeMaterial.Glass,
            GlassBlur = 2.4f,
            GlassRefraction = 0.7f,
            GlassEdgeWidth = 14f,
            GlassTint = "#8C0A0A0C",
            GlassSaturation = 1.6f,
            GlassBrightness = 0.95f,
            GlassChromatic = 0.3f,
            GlassSpecular = 0.75f,
            BorderColor = "#59FFFFFF",
            BorderHighlight = 0.8f,
            ShadowOpacity = 0.3f,
        },
        new()
        {
            Id = "frosted",
            Name = "Frosted",
            Description = "Soft, heavily diffused glass like Control Center.",
            Material = ThemeMaterial.Glass,
            GlassBlur = 4.6f,
            GlassRefraction = 0.12f,
            GlassEdgeWidth = 10f,
            GlassTint = "#73161618",
            GlassSaturation = 1.8f,
            GlassBrightness = 1f,
            GlassChromatic = 0f,
            GlassSpecular = 0.35f,
            BorderColor = "#33FFFFFF",
            BorderHighlight = 0.5f,
        },
        new()
        {
            Id = "pearl",
            Name = "Pearl",
            Description = "Bright frosted white with dark type.",
            IsDark = false,
            Material = ThemeMaterial.Glass,
            GlassBlur = 4.2f,
            GlassRefraction = 0.2f,
            GlassEdgeWidth = 10f,
            GlassTint = "#C7F5F5F7",
            GlassSaturation = 1.6f,
            GlassBrightness = 1.05f,
            GlassChromatic = 0f,
            GlassSpecular = 0.4f,
            Foreground = "#1D1D1F",
            SecondaryForeground = "#8A1D1D1F",
            ControlFill = "#14000000",
            BorderColor = "#40FFFFFF",
            BorderHighlight = 0.6f,
            ShadowOpacity = 0.18f,
        },
        new()
        {
            Id = "graphite",
            Name = "Graphite",
            Description = "Brushed dark grey with a crisp top highlight.",
            Fill = "#2C2C2E",
            Fill2 = "#161618",
            GradientAngle = 90f,
            BorderColor = "#40FFFFFF",
            BorderHighlight = 1f,
        },
        new()
        {
            Id = "aurora",
            Name = "Aurora",
            Description = "Black glass ringed by slowly drifting northern lights.",
            Fill = "#050507",
            Fill2 = "#000000",
            Glow = GlowMode.Aurora,
            GlowRadius = 16f,
            GlowIntensity = 0.75f,
            BorderColor = "#26FFFFFF",
            BorderHighlight = 0.4f,
            AnimatedGradient = true,
        },
        new()
        {
            Id = "neon",
            Name = "Neon",
            Description = "Glows in the colour of whatever is playing.",
            Fill = "#000000",
            Fill2 = "#000000",
            Glow = GlowMode.Accent,
            GlowRadius = 12f,
            GlowIntensity = 0.85f,
            BorderColor = "#00FFFFFF",
        },
        new()
        {
            Id = "sunset",
            Name = "Sunset",
            Description = "Warm coral to magenta.",
            Fill = "#FF7A45",
            Fill2 = "#D6246E",
            GradientAngle = 20f,
            BorderColor = "#40FFFFFF",
            BorderHighlight = 0.7f,
            ControlFill = "#33FFFFFF",
            SecondaryForeground = "#C7FFFFFF",
        },
        new()
        {
            Id = "ocean",
            Name = "Ocean",
            Description = "Deep sea blue with a teal shimmer.",
            Fill = "#0A84FF",
            Fill2 = "#0B2E6B",
            GradientAngle = 30f,
            BorderColor = "#40FFFFFF",
            BorderHighlight = 0.7f,
            ControlFill = "#33FFFFFF",
            SecondaryForeground = "#C7FFFFFF",
        },
        new()
        {
            Id = "forest",
            Name = "Forest",
            Description = "Mossy green fading into night.",
            Fill = "#2E7D4F",
            Fill2 = "#0C2415",
            GradientAngle = 40f,
            BorderColor = "#33FFFFFF",
            BorderHighlight = 0.6f,
            ControlFill = "#33FFFFFF",
            SecondaryForeground = "#C7FFFFFF",
        },
        new()
        {
            Id = "vapor",
            Name = "Vapor",
            Description = "Synthwave purple with a cyan edge glow.",
            Fill = "#2A0B4A",
            Fill2 = "#0A0418",
            GradientAngle = 90f,
            Glow = GlowMode.Static,
            GlowColor = "#22E4FF",
            GlowRadius = 10f,
            GlowIntensity = 0.55f,
            BorderColor = "#5922E4FF",
            BorderHighlight = 0.3f,
        },
    ];

    public static ThemeSpec Get(string? id) =>
        All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];
}
