using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Orb.Core;

namespace Orb.Settings.Controls;

internal sealed class ColorWell : Border
{
    private static readonly string[] Presets =
    [
        "#FF3B30", "#FF9500", "#FFCC00", "#34C759", "#00C7BE", "#30B0C7", "#32ADE6", "#007AFF",
        "#5856D6", "#AF52DE", "#FF2D55", "#A2845E", "#8E8E93", "#1D1D1F", "#000000", "#FFFFFF",
    ];

    private readonly Border _swatch;
    private readonly Border _bigSwatch;
    private readonly Popup _popup;
    private readonly Slider _hue = new() { Minimum = 0, Maximum = 1 };
    private readonly Slider _saturation = new() { Minimum = 0, Maximum = 1 };
    private readonly Slider _brightness = new() { Minimum = 0, Maximum = 1 };
    private readonly Slider _alpha = new() { Minimum = 0, Maximum = 1 };
    private readonly TextBox _hex = new() { Width = 110, FlowDirection = FlowDirection.LeftToRight };
    private OrbColor _color;
    private bool _updating;

    public ColorWell(OrbColor color)
    {
        _color = color;
        Width = 46;
        Height = 26;
        CornerRadius = new CornerRadius(7);
        BorderThickness = new Thickness(1);
        Padding = new Thickness(3);
        Cursor = Cursors.Hand;
        this.Res(BackgroundProperty, "ControlBrush").Res(BorderBrushProperty, "ControlBorderBrush");

        _swatch = new Border { CornerRadius = new CornerRadius(4) };
        Child = Layered(_swatch, 4);

        _bigSwatch = new Border { CornerRadius = new CornerRadius(8), Height = 36 };
        _popup = new Popup
        {
            PlacementTarget = this,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            HorizontalOffset = -12,
            VerticalOffset = -6,
            Child = BuildPopup(),
        };

        MouseLeftButtonUp += (_, _) =>
        {
            SyncEditors();
            _popup.IsOpen = true;
        };
        UpdateSwatches();
    }

    public event Action<OrbColor>? ColorChanged;

    private static Grid Layered(Border swatch, double radius)
    {
        var grid = new Grid();
        grid.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = Ui.Checkerboard() });
        grid.Children.Add(swatch);
        return grid;
    }

    private Border BuildPopup()
    {
        var presets = new WrapPanel { Width = 224 };
        foreach (var hex in Presets)
        {
            var color = OrbColor.Parse(hex);
            var dot = new Border
            {
                Width = 22,
                Height = 22,
                Margin = new Thickness(2),
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(color.ToMedia()),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)),
                Cursor = Cursors.Hand,
            };
            dot.MouseLeftButtonUp += (_, _) => SetColor(color with { A = _color.A }, notify: true, syncEditors: true);
            presets.Children.Add(dot);
        }

        foreach (var slider in new[] { _hue, _saturation, _brightness, _alpha })
        {
            slider.ValueChanged += (_, _) => FromSliders();
        }

        _hex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) FromHex();
        };
        _hex.LostKeyboardFocus += (_, _) => FromHex();

        var stack = new StackPanel();
        stack.Children.Add(Layered(_bigSwatch, 8));
        stack.Children.Add(Spacer(10));
        stack.Children.Add(presets);
        stack.Children.Add(Spacer(8));
        stack.Children.Add(SliderRow("Hue", _hue));
        stack.Children.Add(SliderRow("Saturation", _saturation));
        stack.Children.Add(SliderRow("Brightness", _brightness));
        stack.Children.Add(SliderRow("Opacity", _alpha));
        stack.Children.Add(Spacer(6));
        var hexRow = new DockPanel();
        var hexLabel = Ui.Text("Hex", 12, "TextSecondaryBrush");
        hexLabel.VerticalAlignment = VerticalAlignment.Center;
        hexRow.Children.Add(hexLabel);
        _hex.HorizontalAlignment = HorizontalAlignment.Right;
        _hex.FontFamily = Ui.MonoFont;
        hexRow.Children.Add(_hex);
        stack.Children.Add(hexRow);

        var card = new Border
        {
            Margin = new Thickness(12),
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Child = stack,
            FlowDirection = Ui.Flow(L.Rtl),
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 5, Direction = 270, Opacity = 0.25 },
        };
        card.Res(BackgroundProperty, "PopupBrush").Res(BorderBrushProperty, "PopupBorderBrush");
        return card;
    }

    private static FrameworkElement Spacer(double height) => new Border { Height = height };

    private static Grid SliderRow(string label, Slider slider)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var text = Ui.Text(L.T(label), 12, "TextSecondaryBrush");
        text.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(slider, 1);
        grid.Children.Add(text);
        grid.Children.Add(slider);
        return grid;
    }

    private void FromSliders()
    {
        if (_updating) return;
        var color = OrbColor.FromHsv((float)_hue.Value, (float)_saturation.Value, (float)_brightness.Value, (float)_alpha.Value);
        SetColor(color, notify: true, syncEditors: false);
        _updating = true;
        _hex.Text = _color.ToHex();
        _updating = false;
    }

    private void FromHex()
    {
        if (_updating) return;
        var parsed = OrbColor.Parse(_hex.Text, _color);
        SetColor(parsed, notify: parsed != _color, syncEditors: true);
    }

    private void SetColor(OrbColor color, bool notify, bool syncEditors)
    {
        _color = color;
        UpdateSwatches();
        if (syncEditors) SyncEditors();
        if (notify) ColorChanged?.Invoke(color);
    }

    private void SyncEditors()
    {
        _updating = true;
        var (h, s, v) = _color.ToHsv();
        _hue.Value = h;
        _saturation.Value = s;
        _brightness.Value = v;
        _alpha.Value = _color.A;
        _hex.Text = _color.ToHex();
        _updating = false;
    }

    private void UpdateSwatches()
    {
        var brush = new SolidColorBrush(_color.ToMedia());
        _swatch.Background = brush;
        _bigSwatch.Background = brush;
    }
}
