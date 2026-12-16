using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Orb.Core;

namespace Orb.Settings.Controls;

internal static class ThemePreview
{
    public static Brush Wallpaper()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            GradientStops =
            {
                new GradientStop(Ui.Hex("#3A47D5"), 0),
                new GradientStop(Ui.Hex("#9B4BE0"), 0.45),
                new GradientStop(Ui.Hex("#F0629B"), 0.75),
                new GradientStop(Ui.Hex("#FFB36B"), 1),
            },
        };
        brush.Freeze();
        return brush;
    }

    public static FrameworkElement Build(ThemeSpec theme, double width, double height, string accentHex)
    {
        var root = new Grid { Width = width, Height = height };
        var radius = height / 2;

        var glow = BuildGlow(theme, radius, accentHex);
        if (glow is not null) root.Children.Add(glow);

        var pill = new Border
        {
            CornerRadius = new CornerRadius(radius),
            Background = Fill(theme),
            ClipToBounds = true,
        };
        var shadowColor = Ui.Hex(theme.ShadowColor);
        if (theme.ShadowOpacity > 0.01f)
        {
            pill.Effect = new DropShadowEffect
            {
                Color = shadowColor,
                BlurRadius = theme.ShadowRadius * 0.55,
                ShadowDepth = theme.ShadowOffsetY * 0.35,
                Direction = 270,
                Opacity = Math.Clamp(theme.ShadowOpacity * 1.4, 0, 1),
            };
        }

        var border = BorderBrush(theme);
        if (border is not null)
        {
            pill.BorderBrush = border;
            pill.BorderThickness = new Thickness(Math.Max(0.6, theme.BorderWidth * 0.8));
        }

        var content = new Grid { Margin = new Thickness(height * 0.18, 0, height * 0.32, 0) };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition());
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var art = new Border
        {
            Width = height * 0.62,
            Height = height * 0.62,
            CornerRadius = new CornerRadius(height * 0.16),
            VerticalAlignment = VerticalAlignment.Center,
            Background = new LinearGradientBrush(Ui.Hex("#FF9F0A"), Ui.Hex("#FF375F"), 45),
        };
        content.Children.Add(art);

        var foreground = new SolidColorBrush(Ui.Hex(theme.Foreground));
        var bars = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var h in new[] { 0.35, 0.6, 0.45, 0.7 })
        {
            bars.Children.Add(new Border
            {
                Width = 2.4,
                Height = height * h * 0.7,
                Margin = new Thickness(1, 0, 1, 0),
                CornerRadius = new CornerRadius(1.2),
                Background = theme.Glow == GlowMode.Accent ? Ui.Brush(accentHex) : foreground,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        Grid.SetColumn(bars, 2);
        content.Children.Add(bars);

        var shine = new Border
        {
            CornerRadius = new CornerRadius(radius),
            IsHitTestVisible = false,
            Background = new LinearGradientBrush(
                Color.FromArgb((byte)(theme.Material == ThemeMaterial.Glass ? 70 : 18), 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255),
                new Point(0.5, 0),
                new Point(0.5, 0.6)),
        };

        var layers = new Grid();
        layers.Children.Add(shine);
        layers.Children.Add(content);
        pill.Child = layers;
        root.Children.Add(pill);
        return root;
    }

    private static Brush Fill(ThemeSpec theme)
    {
        if (theme.Material == ThemeMaterial.Glass)
        {
            var tint = OrbColor.Parse(theme.GlassTint, OrbColor.Black);
            var alpha = Math.Clamp(tint.A + 0.08f + theme.GlassBlur * 0.035f, 0.1f, 0.92f);
            var top = (tint with { A = alpha }).ToMedia();
            var bottom = (tint with { A = Math.Clamp(alpha + 0.08f, 0, 0.96f) }).ToMedia();
            return new LinearGradientBrush(top, bottom, 90);
        }

        var angle = theme.GradientAngle;
        var rad = angle * Math.PI / 180;
        var dx = Math.Cos(rad) * 0.5;
        var dy = Math.Sin(rad) * 0.5;
        return new LinearGradientBrush(Ui.Hex(theme.Fill), Ui.Hex(theme.Fill2), new Point(0.5 - dx, 0.5 - dy), new Point(0.5 + dx, 0.5 + dy));
    }

    private static Brush? BorderBrush(ThemeSpec theme)
    {
        var color = OrbColor.Parse(theme.BorderColor, OrbColor.Transparent);
        if (color.A < 0.02f || theme.BorderWidth <= 0) return null;
        var top = color.ToMedia();
        var bottom = (color with { A = color.A * (1 - Math.Clamp(theme.BorderHighlight, 0, 1) * 0.85f) }).ToMedia();
        return new LinearGradientBrush(top, bottom, 90);
    }

    private static FrameworkElement? BuildGlow(ThemeSpec theme, double radius, string accentHex)
    {
        if (theme.Glow == GlowMode.None || theme.GlowIntensity <= 0.01f) return null;
        Brush brush = theme.Glow switch
        {
            GlowMode.Aurora => new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5),
                GradientStops =
                {
                    new GradientStop(Ui.Hex("#30D158"), 0),
                    new GradientStop(Ui.Hex("#64D2FF"), 0.35),
                    new GradientStop(Ui.Hex("#BF5AF2"), 0.7),
                    new GradientStop(Ui.Hex("#FF375F"), 1),
                },
            },
            GlowMode.Accent => Ui.Brush(accentHex),
            _ => Ui.Brush(theme.GlowColor),
        };
        return new Border
        {
            CornerRadius = new CornerRadius(radius + 2),
            Margin = new Thickness(-2),
            Background = brush,
            Opacity = Math.Clamp(theme.GlowIntensity, 0, 1),
            Effect = new BlurEffect { Radius = Math.Max(4, theme.GlowRadius * 0.7) },
            IsHitTestVisible = false,
        };
    }
}
