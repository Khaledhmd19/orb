using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Orb.Settings.Controls;

internal sealed class NumberStepper : StackPanel
{
    private readonly TextBox _box;
    private readonly int _min;
    private readonly int _max;
    private readonly int _step;
    private int _value;

    public NumberStepper(int value, int min, int max, int step = 1)
    {
        _min = min;
        _max = max;
        _step = step;
        _value = Math.Clamp(value, min, max);
        Orientation = Orientation.Horizontal;

        _box = new TextBox
        {
            Width = 72,
            Height = 28,
            Padding = new Thickness(7, 0, 7, 0),
            TextAlignment = TextAlignment.Right,
            FlowDirection = FlowDirection.LeftToRight,
            Text = _value.ToString(CultureInfo.InvariantCulture),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _box.LostKeyboardFocus += (_, _) => Commit();
        _box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Commit();
            else if (e.Key == Key.Up) Set(_value + _step);
            else if (e.Key == Key.Down) Set(_value - _step);
        };
        _box.MouseWheel += (_, e) =>
        {
            Set(_value + (e.Delta > 0 ? _step : -_step));
            e.Handled = true;
        };

        var arrows = new Border
        {
            Margin = new Thickness(5, 0, 0, 0),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Width = 20,
            Height = 28,
            Child = BuildArrows(),
        };
        arrows.Res(Border.BackgroundProperty, "ControlBrush").Res(Border.BorderBrushProperty, "ControlBorderBrush");

        Children.Add(_box);
        Children.Add(arrows);
    }

    public event Action<int>? ValueChanged;

    private Grid BuildArrows()
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition());
        var up = ArrowButton("", () => Set(_value + _step));
        var down = ArrowButton("", () => Set(_value - _step));
        Grid.SetRow(down, 1);
        grid.Children.Add(up);
        grid.Children.Add(down);
        return grid;
    }

    private static Button ArrowButton(string glyph, Action action)
    {
        var button = new Button
        {
            Style = Ui.Style("GhostIconButton"),
            Content = glyph,
            FontSize = 7,
            Width = 18,
            Height = 13,
        };
        button.Click += (_, _) => action();
        return button;
    }

    private void Commit()
    {
        if (int.TryParse(_box.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) Set(parsed);
        else _box.Text = _value.ToString(CultureInfo.InvariantCulture);
    }

    private void Set(int value)
    {
        value = Math.Clamp(value, _min, _max);
        _box.Text = value.ToString(CultureInfo.InvariantCulture);
        if (value == _value) return;
        _value = value;
        ValueChanged?.Invoke(value);
    }
}
