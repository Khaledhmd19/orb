using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Orb.Core;

namespace Orb.Settings.Controls;

internal static class Ui
{
    public static FontFamily IconFont => (FontFamily)Application.Current.FindResource("IconFont");

    public static FontFamily DisplayFont => (FontFamily)Application.Current.FindResource("DisplayFont");

    public static FontFamily MonoFont => (FontFamily)Application.Current.FindResource("MonoFont");

    public static Style Style(string key) => (Style)Application.Current.FindResource(key);

    public static T Res<T>(this T element, DependencyProperty property, string key) where T : FrameworkElement
    {
        element.SetResourceReference(property, key);
        return element;
    }

    public static TextBlock Text(string text, double size = 13, string brush = "TextPrimaryBrush", FontWeight? weight = null)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = weight ?? FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        return block.Res(TextBlock.ForegroundProperty, brush);
    }

    public static TextBlock Icon(string glyph, double size = 14, string? brush = "TextPrimaryBrush")
    {
        var block = new TextBlock
        {
            Text = glyph,
            FontFamily = IconFont,
            FontSize = size,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return brush is null ? block : block.Res(TextBlock.ForegroundProperty, brush);
    }

    public static Button Button(string text, Action onClick, string style = "PushButton")
    {
        var button = new Button { Content = L.T(text), Style = Style(style) };
        button.Click += (_, _) => onClick();
        return button;
    }

    public static FlowDirection Flow(bool rtl) => rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    public static MessageBoxResult Ask(string text, MessageBoxButton buttons, MessageBoxImage image) =>
        MessageBox.Show(text, "Orb", buttons, image, MessageBoxResult.None, L.Rtl ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : MessageBoxOptions.None);

    public static Color ToMedia(this OrbColor c) => System.Windows.Media.Color.FromArgb(
        (byte)Math.Clamp(Math.Round(c.A * 255), 0, 255),
        (byte)Math.Clamp(Math.Round(c.R * 255), 0, 255),
        (byte)Math.Clamp(Math.Round(c.G * 255), 0, 255),
        (byte)Math.Clamp(Math.Round(c.B * 255), 0, 255));

    public static Color Hex(string hex) => OrbColor.Parse(hex, OrbColor.Black).ToMedia();

    public static SolidColorBrush Brush(string hex) => new(Hex(hex));

    public static DoubleAnimation Ease(double to, double ms, IEasingFunction? easing = null) =>
        new(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = easing ?? new CubicEase { EasingMode = EasingMode.EaseOut } };

    public static Brush Checkerboard()
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, 8, 8))));
        var dark = new GeometryGroup();
        dark.Children.Add(new RectangleGeometry(new Rect(0, 0, 4, 4)));
        dark.Children.Add(new RectangleGeometry(new Rect(4, 4, 4, 4)));
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0xD6, 0xD6, 0xDA)), null, dark));
        var brush = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 8, 8),
            ViewportUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        return brush;
    }
}
