using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Orb.Core;
using Orb.Settings.Controls;

namespace Orb.Settings.Pages;

internal static class EffectsPage
{
    public static readonly IReadOnlyList<(EffectStyle Style, string Name, string Description)> Styles =
    [
        (EffectStyle.Auto, "Automatic", "Picks an effect that suits each event."),
        (EffectStyle.Halo, "Halo", "Light flows out of the island and around the whole screen."),
        (EffectStyle.Bloom, "Bloom", "A soft burst of light around the island only."),
        (EffectStyle.Aurora, "Aurora", "Curtains of northern light hang from the top."),
        (EffectStyle.Streaks, "Streaks", "Two lights race around the edges and meet at the bottom."),
        (EffectStyle.Liquid, "Liquid", "A wave of glass rolls across the screen."),
        (EffectStyle.Stardust, "Stardust", "Glowing sparks burst out of the island."),
    ];

    public static SettingsPage Create(PageBuilder b, Action rebuild) => b.Build("effects", "Screen Effects", "", "#BF5AF2", p =>
    {
        var fx = p.S.Effects;

        p.Group(null, "Light and motion that start at the island. Effects never block clicks and don't appear in screenshots.");
        p.Toggle("Screen effects", null, () => fx.Enabled, v => fx.Enabled = v);
        p.Toggle("Stay quiet in fullscreen apps", null, () => fx.QuietInFullscreen, v => fx.QuietInFullscreen = v);
        var changed = p.Changer();
        p.Actions("Some events use a different effect", "They were set one by one under Events below, so you see more than one effect.", Ui.Button("Use one for all", () =>
        {
            fx.UseEverywhere(fx.Style);
            changed();
            rebuild();
        })).When(() => fx.Enabled && fx.HasOverrides);

        p.Element(new EffectGallery(fx, p.Changer(), style => _ = p.Client.PreviewAsync(style == EffectStyle.Auto ? "effect" : $"effect:{style.ToString().ToLowerInvariant()}")).Root, () => fx.Enabled);

        p.Group("Look", null, () => fx.Enabled);
        p.Segmented("Colour", null, () => fx.ColorMode, v => fx.ColorMode = v,
            (EffectColorMode.Event, "By event"), (EffectColorMode.Accent, "Accent"), (EffectColorMode.Custom, "Custom"), (EffectColorMode.Rainbow, "Spectrum"));
        p.Color("Custom colour", null, () => fx.CustomColor, v => fx.CustomColor = v).When(() => fx.ColorMode == EffectColorMode.Custom);
        p.Slider("Size", "How far the light reaches.", () => fx.Size, v => fx.Size = (float)v, 0.5, 2, 0.05, v => PageBuilder.Format(v * 100, "%"));
        p.Slider("Brightness", null, () => fx.Intensity, v => fx.Intensity = (float)v, 0.1, 1, 0.05, v => PageBuilder.Format(v * 100, "%"));
        p.Slider("Length", "Lower is shorter and snappier.", () => fx.Length, v => fx.Length = (float)v, 0.5, 2, 0.05, v => PageBuilder.Format(v * 100, "%"));
        p.Slider("Liquid depth", "How strong the glass wave looks.", () => fx.RippleDepth, v => fx.RippleDepth = (float)v, 0.1, 1, 0.05, v => PageBuilder.Format(v * 100, "%"));
        p.Preview("Try it", null, ("Play effect", "effect"));

        p.Group("Events", "Default follows the effect picked above.", () => fx.Enabled);
        (int Value, string Text)[] choices = [(-2, "Off"), (-1, "Default"), .. Styles.Where(s => s.Style != EffectStyle.Auto).Select(s => ((int)s.Style, s.Name))];
        foreach (var e in EffectEvents.All.Where(e => e.Id != "test"))
        {
            var id = e.Id;
            p.Choice(e.Title, null, () => fx.For(id) is { Enabled: true } on ? (int)(on.Style is null or EffectStyle.Auto ? (EffectStyle)(-1) : on.Style) : -2, v =>
            {
                var style = fx.For(id).Style;
                fx.Events[id] = new EffectEventSettings { Enabled = v != -2, Style = v == -2 ? style : v == -1 ? null : (EffectStyle)v };
            }, choices, 170);
        }

        p.Group("Screen Corners", "Auto assumes square corners, which is right for nearly every monitor and laptop.", () => fx.Enabled);
        p.Segmented("Corners", null, () => fx.CornerMode, v => fx.CornerMode = v,
            (EffectCornerMode.Auto, "Auto"), (EffectCornerMode.Sharp, "Square"), (EffectCornerMode.Custom, "Rounded"));
        p.Slider("Corner radius", "Match your display's corners.", () => fx.CornerRadius, v => fx.CornerRadius = (float)v, 0, 80, 1, v => PageBuilder.Format(v, " px"))
            .When(() => fx.CornerMode == EffectCornerMode.Custom);
        p.Preview("Check corners", "Draws a thin frame so you can see whether it meets the glass.", ("Test corners", "corners"));
    });
}

internal sealed class EffectGallery
{
    private readonly EffectSettings _effects;
    private readonly Action _changed;
    private readonly Action<EffectStyle> _play;
    private readonly Dictionary<EffectStyle, Border> _cards = [];

    public EffectGallery(EffectSettings effects, Action changed, Action<EffectStyle> play)
    {
        _effects = effects;
        _changed = changed;
        _play = play;
        var panel = new WrapPanel { Margin = new Thickness(-6, -4, -6, 18) };
        foreach (var (style, name, description) in EffectsPage.Styles) panel.Children.Add(Card(style, name, description));
        Root = panel;
        RefreshSelection();
    }

    public FrameworkElement Root { get; }

    private Border Card(EffectStyle style, string name, string description)
    {
        var picture = new Border
        {
            Height = 101,
            CornerRadius = new CornerRadius(8),
            FlowDirection = FlowDirection.LeftToRight,
            Background = new ImageBrush(new BitmapImage(new Uri($"pack://application:,,,/Assets/Effects/{style.ToString().ToLowerInvariant()}.jpg"))) { Stretch = Stretch.UniformToFill },
        };

        var title = Ui.Text(L.T(name), 12.5, "TextPrimaryBrush", FontWeights.SemiBold);
        title.Margin = new Thickness(4, 8, 4, 1);
        var detail = Ui.Text(L.T(description), 11.5, "TextSecondaryBrush");
        detail.TextWrapping = TextWrapping.Wrap;
        detail.TextTrimming = TextTrimming.None;
        detail.Height = 32;
        detail.Margin = new Thickness(4, 0, 4, 2);

        var stack = new StackPanel();
        stack.Children.Add(picture);
        stack.Children.Add(title);
        stack.Children.Add(detail);

        var card = new Border
        {
            Width = 192,
            Margin = new Thickness(6),
            Padding = new Thickness(6),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(2),
            Child = stack,
            Cursor = Cursors.Hand,
        };
        card.Res(Border.BackgroundProperty, "CardBrush");
        card.MouseLeftButtonUp += (_, _) => Select(style);
        _cards[style] = card;
        return card;
    }

    private void Select(EffectStyle style)
    {
        if (_effects.Style != style)
        {
            _effects.Style = style;
            RefreshSelection();
            _changed();
        }
        _play(style);
    }

    private void RefreshSelection()
    {
        foreach (var (style, card) in _cards)
        {
            if (style == _effects.Style) card.Res(Border.BorderBrushProperty, "SelectionRingBrush");
            else card.BorderBrush = Brushes.Transparent;
        }
    }
}
