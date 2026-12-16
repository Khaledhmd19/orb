using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Orb.Core;

namespace Orb.Settings.Controls;

internal sealed class ListEditor : StackPanel
{
    private readonly Func<List<string>> _items;
    private readonly Action _changed;
    private readonly string _emptyText;
    private readonly Func<string?>? _picker;
    private readonly string _placeholder;
    private readonly StackPanel _rows = new();

    public ListEditor(Func<List<string>> items, Action changed, string emptyText, string placeholder, Func<string?>? picker = null)
    {
        _items = items;
        _changed = changed;
        _emptyText = emptyText;
        _placeholder = placeholder;
        _picker = picker;
        Children.Add(_rows);
        Children.Add(BuildAddRow());
        Render();
    }

    private void Render()
    {
        _rows.Children.Clear();
        var items = _items();
        if (items.Count == 0)
        {
            var empty = Ui.Text(L.T(_emptyText), 12.5, "TextTertiaryBrush");
            empty.Margin = new Thickness(0, 2, 0, 8);
            _rows.Children.Add(empty);
            return;
        }

        foreach (var item in items.ToList())
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var remove = new Button { Style = Ui.Style("GhostIconButton"), Content = "", ToolTip = L.T("Remove") };
            remove.Click += (_, _) =>
            {
                _items().Remove(item);
                _changed();
                Render();
            };
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            var chip = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 4, 9, 4),
                Child = Ui.Text(item, 12.5),
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            chip.Child.SetValue(FlowDirectionProperty, Ui.Flow(L.StartsRtl(item)));
            chip.Res(Border.BackgroundProperty, "SearchBrush");
            row.Children.Add(chip);
            _rows.Children.Add(row);
        }
    }

    private FrameworkElement BuildAddRow()
    {
        if (_picker is not null)
        {
            var pick = Ui.Button(_placeholder, () =>
            {
                var picked = _picker();
                if (string.IsNullOrWhiteSpace(picked)) return;
                Add(picked);
            });
            pick.HorizontalAlignment = HorizontalAlignment.Left;
            return pick;
        }

        var panel = new DockPanel();
        var box = new TextBox();
        var add = Ui.Button("Add", () => { });
        add.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(add, Dock.Right);
        void Commit()
        {
            var text = box.Text.Trim();
            if (text.Length == 0) return;
            Add(text);
            box.Clear();
        }
        add.Click += (_, _) => Commit();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Commit();
        };
        var placeholder = Ui.Text(L.T(_placeholder), 13, "TextTertiaryBrush");
        placeholder.IsHitTestVisible = false;
        placeholder.Margin = new Thickness(9, 0, 0, 0);
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        box.TextChanged += (_, _) =>
        {
            placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            box.FlowDirection = Ui.Flow(box.Text.Length == 0 ? L.Rtl : L.StartsRtl(box.Text));
        };
        var host = new Grid();
        host.Children.Add(box);
        host.Children.Add(placeholder);
        panel.Children.Add(add);
        panel.Children.Add(host);
        return panel;
    }

    private void Add(string value)
    {
        var items = _items();
        if (items.Contains(value, StringComparer.OrdinalIgnoreCase)) return;
        items.Add(value);
        _changed();
        Render();
    }
}
