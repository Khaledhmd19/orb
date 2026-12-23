using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Orb.Core;

namespace Orb.Settings.Controls;

internal sealed class PlacementPicker : Grid
{
    private static readonly (IslandPlacement Value, string Name, int Row, int Column)[] Options =
    [
        (IslandPlacement.TopLeft, "Top left", 0, 0),
        (IslandPlacement.TopCenter, "Top center", 0, 1),
        (IslandPlacement.TopRight, "Top right", 0, 2),
        (IslandPlacement.Left, "Left side", 1, 0),
        (IslandPlacement.Right, "Right side", 1, 2),
        (IslandPlacement.BottomLeft, "Bottom left", 2, 0),
        (IslandPlacement.BottomCenter, "Bottom center", 2, 1),
        (IslandPlacement.BottomRight, "Bottom right", 2, 2),
    ];

    private readonly BehaviorSettings _behavior;
    private readonly Action _changed;
    private readonly List<(IslandPlacement Value, Border Screen, Border Pill, TextBlock Label)> _cards = [];

    public PlacementPicker(BehaviorSettings behavior, Action changed)
    {
        _behavior = behavior;
        _changed = changed;
        FlowDirection = FlowDirection.LeftToRight;
        for (var i = 0; i < 3; i++)
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        foreach (var (value, name, row, column) in Options)
        {
            var card = Card(value, name, row, column);
            SetRow(card, row);
            SetColumn(card, column);
            Children.Add(card);
        }
        Refresh();
    }

    public void Refresh()
    {
        var attached = _behavior.AttachedToEdge;
        foreach (var (value, screen, pill, label) in _cards)
        {
            var selected = value == _behavior.Placement;
            if (selected) screen.Res(Border.BorderBrushProperty, "SelectionRingBrush");
            else screen.BorderBrush = Brushes.Transparent;
            label.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            label.Res(TextBlock.ForegroundProperty, selected ? "TextPrimaryBrush" : "TextSecondaryBrush");
            var side = value is IslandPlacement.Left or IslandPlacement.Right;
            var bottom = value is IslandPlacement.BottomLeft or IslandPlacement.BottomCenter or IslandPlacement.BottomRight;
            var gap = attached ? 0 : 6;
            pill.CornerRadius = !attached ? new CornerRadius(5)
                : value == IslandPlacement.Left ? new CornerRadius(0, 6, 6, 0)
                : value == IslandPlacement.Right ? new CornerRadius(6, 0, 0, 6)
                : bottom ? new CornerRadius(6, 6, 0, 0) : new CornerRadius(0, 0, 6, 6);
            pill.Margin = side ? new Thickness(gap, 0, gap, 0) : new Thickness(7, gap, 7, gap);
        }
    }

    private FrameworkElement Card(IslandPlacement value, string name, int row, int column)
    {
        var pill = new Border
        {
            Width = row == 1 ? 11 : 42,
            Height = row == 1 ? 32 : 11,
            Background = Brushes.Black,
            HorizontalAlignment = column == 0 ? HorizontalAlignment.Left : column == 1 ? HorizontalAlignment.Center : HorizontalAlignment.Right,
            VerticalAlignment = row == 0 ? VerticalAlignment.Top : row == 1 ? VerticalAlignment.Center : VerticalAlignment.Bottom,
        };
        var desktop = new Border
        {
            Height = 66,
            CornerRadius = new CornerRadius(8),
            Background = new LinearGradientBrush(Ui.Hex("#7FB2FF"), Ui.Hex("#B69CFF"), 35),
            Child = pill,
        };
        var screen = new Border
        {
            CornerRadius = new CornerRadius(11),
            BorderThickness = new Thickness(2.5),
            Padding = new Thickness(2.5),
            Child = desktop,
        };
        var label = Ui.Text(L.T(name), 12.5);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.Margin = new Thickness(0, 5, 0, row == 2 ? 0 : 10);
        var stack = new StackPanel { Margin = new Thickness(5, 0, 5, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        stack.Children.Add(screen);
        stack.Children.Add(label);
        stack.MouseLeftButtonUp += (_, _) => Select(value);
        _cards.Add((value, screen, pill, label));
        return stack;
    }

    private void Select(IslandPlacement value)
    {
        if (_behavior.Placement == value) return;
        _behavior.Placement = value;
        Refresh();
        _changed();
    }
}
