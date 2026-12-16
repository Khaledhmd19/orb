using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Orb.Settings.Controls;

internal sealed class SegmentedControl : Border
{
    private readonly UniformGrid _cells = new() { Rows = 1 };
    private readonly Border _indicator;
    private readonly TranslateTransform _offset = new();
    private readonly List<TextBlock> _labels = [];
    private int _selected;

    public SegmentedControl(IReadOnlyList<string> options, int selected)
    {
        _selected = Math.Clamp(selected, 0, Math.Max(0, options.Count - 1));
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(2);
        Height = 28;
        this.Res(BackgroundProperty, "SegmentBackgroundBrush");

        _indicator = new Border
        {
            CornerRadius = new CornerRadius(6),
            HorizontalAlignment = HorizontalAlignment.Left,
            RenderTransform = _offset,
            Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Direction = 270, Opacity = 0.16 },
        };
        _indicator.Res(BackgroundProperty, "SegmentSelectedBrush");

        for (var i = 0; i < options.Count; i++)
        {
            var index = i;
            var label = Ui.Text(options[i], 12.5);
            label.Margin = new Thickness(12, 0, 12, 0);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.VerticalAlignment = VerticalAlignment.Center;
            _labels.Add(label);
            var cell = new Border { Background = Brushes.Transparent, Child = label, Cursor = Cursors.Hand };
            cell.MouseLeftButtonUp += (_, _) => Select(index, animate: true, notify: true);
            _cells.Children.Add(cell);
        }

        var grid = new Grid();
        grid.Children.Add(_indicator);
        grid.Children.Add(_cells);
        Child = grid;
        _cells.SizeChanged += (_, _) => Position(animate: false);
        UpdateLabels();
    }

    public event Action<int>? SelectionChanged;

    public int Selected => _selected;

    public void Select(int index, bool animate, bool notify)
    {
        if (index == _selected) return;
        _selected = index;
        Position(animate);
        UpdateLabels();
        if (notify) SelectionChanged?.Invoke(index);
    }

    private void Position(bool animate)
    {
        if (_cells.Children.Count == 0 || _cells.ActualWidth <= 0) return;
        var width = _cells.ActualWidth / _cells.Children.Count;
        _indicator.Width = width;
        var x = width * _selected;
        if (animate)
        {
            _offset.BeginAnimation(TranslateTransform.XProperty, Ui.Ease(x, 320, new BackEase { Amplitude = 0.22, EasingMode = EasingMode.EaseOut }));
        }
        else
        {
            _offset.BeginAnimation(TranslateTransform.XProperty, null);
            _offset.X = x;
        }
    }

    private void UpdateLabels()
    {
        for (var i = 0; i < _labels.Count; i++)
        {
            _labels[i].FontWeight = i == _selected ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }
}
