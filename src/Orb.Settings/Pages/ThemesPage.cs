using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Orb.Core;
using Orb.Settings.Controls;

namespace Orb.Settings.Pages;

internal static class ThemesPage
{
    public const string CustomId = "custom";

    public static SettingsPage Create(PageBuilder b, Action rebuild) => b.Build("themes", "Themes", "", "#AF52DE", p =>
    {
        var a = p.S.Appearance;
        var changed = p.Changer();
        var gallery = new ThemeGallery(p.S, changed, rebuild);
        p.Element(gallery.Root);

        p.Group();
        p.Preview("Preview on the island", "Shows a sample on the running island with the selected theme.", ("Now Playing", "media"), ("Notification", "notification"));

        bool IsCustom() => string.Equals(a.Theme, CustomId, StringComparison.OrdinalIgnoreCase);
        ThemeSpec Spec() => a.CustomTheme ?? p.S.ResolveTheme();
        void Edit(Action<ThemeSpec> apply)
        {
            if (a.CustomTheme is null)
            {
                var clone = p.S.ResolveTheme().Clone();
                clone.Id = CustomId;
                clone.Name = L.T("Custom");
                a.CustomTheme = clone;
            }
            apply(a.CustomTheme);
            gallery.RefreshCustom();
        }

        p.Group("Custom Theme", null, IsCustom);
        p.Choice("Start from", "Copies a preset into your custom theme.", () => "", id =>
        {
            if (string.IsNullOrEmpty(id)) return;
            var clone = ThemePresets.Get(id).Clone();
            clone.Id = CustomId;
            clone.Name = a.CustomTheme?.Name ?? L.T("Custom");
            a.CustomTheme = clone;
            p.Settings.Touch();
            rebuild();
        }, [("", "Choose a preset…"), .. ThemePresets.All.Select(t => (t.Id, t.Name))]);
        p.TextInput("Name", null, () => Spec().Name, v => Edit(t => t.Name = v));
        p.TextInput("Description", null, () => Spec().Description, v => Edit(t => t.Description = v), 260);
        p.Toggle("Dark appearance", "Tells Orb whether this theme is dark.", () => Spec().IsDark, v => Edit(t => t.IsDark = v));
        p.Segmented("Material", null, () => Spec().Material, v => Edit(t => t.Material = v),
            (ThemeMaterial.Solid, "Solid"), (ThemeMaterial.Glass, "Glass"));

        p.Group("Fill", null, () => IsCustom() && Spec().Material == ThemeMaterial.Solid);
        p.Color("Colour", null, () => Spec().Fill, v => Edit(t => t.Fill = v));
        p.Color("Second colour", "Used for the gradient.", () => Spec().Fill2, v => Edit(t => t.Fill2 = v));
        p.Slider("Gradient angle", null, () => Spec().GradientAngle, v => Edit(t => t.GradientAngle = (float)v), 0, 360, 1, v => PageBuilder.Format(v, "°"));
        p.Toggle("Animate gradient", null, () => Spec().AnimatedGradient, v => Edit(t => t.AnimatedGradient = v));

        p.Group("Glass", null, () => IsCustom() && Spec().Material == ThemeMaterial.Glass);
        p.Slider("Blur", null, () => Spec().GlassBlur, v => Edit(t => t.GlassBlur = (float)v), 0, 6, 0.1, v => PageBuilder.Format(v, "", 1));
        p.Slider("Refraction", "How strongly the edges bend the background.", () => Spec().GlassRefraction, v => Edit(t => t.GlassRefraction = (float)v), 0, 1, 0.01, v => PageBuilder.Format(v * 100, "%"));
        p.Slider("Edge width", null, () => Spec().GlassEdgeWidth, v => Edit(t => t.GlassEdgeWidth = (float)v), 0, 40, 1, v => PageBuilder.Format(v, " px"));
        p.Color("Tint", null, () => Spec().GlassTint, v => Edit(t => t.GlassTint = v));
        p.Slider("Saturation", null, () => Spec().GlassSaturation, v => Edit(t => t.GlassSaturation = (float)v), 0, 2.5, 0.05, v => PageBuilder.Format(v, "×", 2));
        p.Slider("Brightness", null, () => Spec().GlassBrightness, v => Edit(t => t.GlassBrightness = (float)v), 0.5, 1.5, 0.01, v => PageBuilder.Format(v, "×", 2));
        p.Slider("Chromatic aberration", "Rainbow fringing at the glass edge.", () => Spec().GlassChromatic, v => Edit(t => t.GlassChromatic = (float)v), 0, 1, 0.01, v => PageBuilder.Format(v * 100, "%"));
        p.Slider("Specular highlight", null, () => Spec().GlassSpecular, v => Edit(t => t.GlassSpecular = (float)v), 0, 1, 0.01, v => PageBuilder.Format(v * 100, "%"));

        p.Group("Content", null, IsCustom);
        p.Color("Text", null, () => Spec().Foreground, v => Edit(t => t.Foreground = v));
        p.Color("Secondary text", null, () => Spec().SecondaryForeground, v => Edit(t => t.SecondaryForeground = v));
        p.Color("Control fill", "Behind buttons and progress tracks.", () => Spec().ControlFill, v => Edit(t => t.ControlFill = v));

        p.Group("Border", null, IsCustom);
        p.Color("Colour", null, () => Spec().BorderColor, v => Edit(t => t.BorderColor = v));
        p.Slider("Width", null, () => Spec().BorderWidth, v => Edit(t => t.BorderWidth = (float)v), 0, 4, 0.1, v => PageBuilder.Format(v, " px", 1));
        p.Slider("Top highlight", "Makes the top edge catch the light.", () => Spec().BorderHighlight, v => Edit(t => t.BorderHighlight = (float)v), 0, 1, 0.01, v => PageBuilder.Format(v * 100, "%"));

        p.Group("Shadow", null, IsCustom);
        p.Color("Colour", null, () => Spec().ShadowColor, v => Edit(t => t.ShadowColor = v));
        p.Slider("Opacity", null, () => Spec().ShadowOpacity, v => Edit(t => t.ShadowOpacity = (float)v), 0, 1, 0.01, v => PageBuilder.Format(v * 100, "%"));
        p.Slider("Radius", null, () => Spec().ShadowRadius, v => Edit(t => t.ShadowRadius = (float)v), 0, 48, 1, v => PageBuilder.Format(v, " px"));
        p.Slider("Offset", null, () => Spec().ShadowOffsetY, v => Edit(t => t.ShadowOffsetY = (float)v), 0, 24, 1, v => PageBuilder.Format(v, " px"));

        p.Group("Glow", null, IsCustom);
        p.Segmented("Glow", null, () => Spec().Glow, v => Edit(t => t.Glow = v),
            (GlowMode.None, "None"), (GlowMode.Static, "Colour"), (GlowMode.Accent, "Accent"), (GlowMode.Aurora, "Aurora"));
        p.Color("Glow colour", null, () => Spec().GlowColor, v => Edit(t => t.GlowColor = v))
            .When(() => Spec().Glow == GlowMode.Static);
        p.Slider("Glow radius", null, () => Spec().GlowRadius, v => Edit(t => t.GlowRadius = (float)v), 0, 40, 1, v => PageBuilder.Format(v, " px"))
            .When(() => Spec().Glow != GlowMode.None);
        p.Slider("Glow intensity", null, () => Spec().GlowIntensity, v => Edit(t => t.GlowIntensity = (float)v), 0, 1, 0.01, v => PageBuilder.Format(v * 100, "%"))
            .When(() => Spec().Glow != GlowMode.None);
    });
}

internal sealed class ThemeGallery
{
    private readonly OrbSettings _settings;
    private readonly Action _changed;
    private readonly Action _rebuild;
    private readonly Dictionary<string, Border> _cards = new(StringComparer.OrdinalIgnoreCase);
    private Border? _customWallpaper;

    public ThemeGallery(OrbSettings settings, Action changed, Action rebuild)
    {
        _settings = settings;
        _changed = changed;
        _rebuild = rebuild;
        var panel = new WrapPanel { Margin = new Thickness(-6, 0, -6, 16) };
        foreach (var theme in ThemePresets.All)
        {
            panel.Children.Add(Card(theme.Id, theme.Name, theme.Description, theme));
        }
        panel.Children.Add(Card(ThemesPage.CustomId, "Custom", "Your own mix of every setting.", settings.Appearance.CustomTheme));
        Root = panel;
        RefreshSelection();
    }

    public FrameworkElement Root { get; }

    public void RefreshCustom()
    {
        if (_customWallpaper is null) return;
        _customWallpaper.Child = PreviewContent(_settings.Appearance.CustomTheme);
    }

    private Border Card(string id, string name, string description, ThemeSpec? theme)
    {
        var wallpaper = new Border
        {
            Height = 74,
            CornerRadius = new CornerRadius(8),
            Background = ThemePreview.Wallpaper(),
            ClipToBounds = true,
            Child = PreviewContent(theme),
        };
        if (id == ThemesPage.CustomId) _customWallpaper = wallpaper;

        var label = Ui.Text(L.T(name), 12.5, "TextPrimaryBrush", FontWeights.SemiBold);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.Margin = new Thickness(0, 7, 0, 1);

        var stack = new StackPanel();
        stack.Children.Add(wallpaper);
        stack.Children.Add(label);

        var scale = new ScaleTransform(1, 1);
        var card = new Border
        {
            Width = 150,
            Margin = new Thickness(6),
            Padding = new Thickness(6),
            CornerRadius = new CornerRadius(12),
            Child = stack,
            Cursor = Cursors.Hand,
            ToolTip = new ToolTip { Content = L.T(description), FlowDirection = Ui.Flow(L.Rtl) },
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = scale,
        };
        card.Res(Border.BackgroundProperty, "CardBrush");
        card.MouseEnter += (_, _) => Zoom(scale, 1.035);
        card.MouseLeave += (_, _) => Zoom(scale, 1);
        card.MouseLeftButtonUp += (_, _) => Select(id);
        _cards[id] = card;
        return card;
    }

    private static FrameworkElement PreviewContent(ThemeSpec? theme)
    {
        if (theme is null)
        {
            var plus = Ui.Icon("", 20, null);
            plus.Foreground = Brushes.White;
            plus.Opacity = 0.9;
            return plus;
        }
        var preview = ThemePreview.Build(theme, 96, 28, "#FF375F");
        preview.VerticalAlignment = VerticalAlignment.Top;
        preview.Margin = new Thickness(0, 10, 0, 0);
        return preview;
    }

    private static void Zoom(ScaleTransform scale, double to)
    {
        var animation = Ui.Ease(to, 180);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    private void Select(string id)
    {
        var a = _settings.Appearance;
        if (string.Equals(a.Theme, id, StringComparison.OrdinalIgnoreCase)) return;
        var needsRebuild = false;
        if (id == ThemesPage.CustomId && a.CustomTheme is null)
        {
            var clone = _settings.ResolveTheme().Clone();
            clone.Id = ThemesPage.CustomId;
            clone.Name = L.T("Custom");
            a.CustomTheme = clone;
            needsRebuild = true;
        }
        a.Theme = id;
        RefreshSelection();
        _changed();
        if (needsRebuild) _rebuild();
    }

    private void RefreshSelection()
    {
        foreach (var (id, card) in _cards)
        {
            var selected = string.Equals(_settings.Appearance.Theme, id, StringComparison.OrdinalIgnoreCase);
            if (selected)
            {
                card.BorderThickness = new Thickness(2);
                card.Padding = new Thickness(5);
                card.Res(Border.BorderBrushProperty, "SelectionRingBrush");
            }
            else
            {
                card.BorderThickness = new Thickness(1);
                card.Padding = new Thickness(6);
                card.Res(Border.BorderBrushProperty, "CardBorderBrush");
            }
        }
    }
}
