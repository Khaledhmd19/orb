using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Orb.Core;

namespace Orb.Settings.Controls;

internal sealed class RuleEditor : StackPanel
{
    private static readonly (NotificationMode Value, string Name)[] Modes =
    [
        (NotificationMode.Show, "Show"),
        (NotificationMode.HideText, "Hide text"),
        (NotificationMode.Mute, "Mute"),
    ];

    private readonly NotificationSettings _settings;
    private readonly Action _changed;
    private readonly StackPanel _rows = new();

    public RuleEditor(NotificationSettings settings, Action changed)
    {
        _settings = settings;
        _changed = changed;
        Children.Add(_rows);
        Children.Add(BuildAddRow());
        Render();
    }

    private void Render()
    {
        _rows.Children.Clear();
        if (_settings.AppRules.Count == 0)
        {
            var empty = Ui.Text(L.T("No rules yet."), 12.5, "TextTertiaryBrush");
            empty.Margin = new Thickness(0, 2, 0, 8);
            _rows.Children.Add(empty);
            return;
        }
        foreach (var rule in _settings.AppRules.ToList()) _rows.Children.Add(Row(rule));
    }

    private FrameworkElement Row(NotificationRule rule)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var remove = new Button { Style = Ui.Style("GhostIconButton"), Content = "\uE711", ToolTip = L.T("Remove") };
        remove.Click += (_, _) =>
        {
            _settings.AppRules.Remove(rule);
            _changed();
            Render();
        };
        DockPanel.SetDock(remove, Dock.Right);
        row.Children.Add(remove);

        var styles = Enum.GetValues<EffectStyle>().Where(s => s != EffectStyle.Auto).ToList();
        var effect = new ComboBox { Width = 130, Margin = new Thickness(8, 0, 8, 0), ToolTip = L.T("Screen effect") };
        effect.Items.Add(L.T("Default effect"));
        effect.Items.Add(L.T("No effect"));
        foreach (var style in styles) effect.Items.Add(L.T(style.ToString()));
        effect.SelectedIndex = rule.NoEffect ? 1 : rule.Effect is { } current && styles.Contains(current) ? styles.IndexOf(current) + 2 : 0;
        effect.IsEnabled = rule.Mode != NotificationMode.Mute;
        effect.SelectionChanged += (_, _) =>
        {
            rule.NoEffect = effect.SelectedIndex == 1;
            rule.Effect = effect.SelectedIndex > 1 ? styles[effect.SelectedIndex - 2] : null;
            _changed();
        };
        DockPanel.SetDock(effect, Dock.Right);
        row.Children.Add(effect);

        var mode = new SegmentedControl(Modes.Select(m => L.T(m.Name)).ToList(), Array.FindIndex(Modes, m => m.Value == rule.Mode));
        mode.SelectionChanged += i =>
        {
            rule.Mode = Modes[i].Value;
            effect.IsEnabled = rule.Mode != NotificationMode.Mute;
            _changed();
        };
        mode.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(mode, Dock.Right);
        row.Children.Add(mode);

        var name = Ui.Text(rule.App, 13);
        name.VerticalAlignment = VerticalAlignment.Center;
        name.Margin = new Thickness(0, 0, 10, 0);
        row.Children.Add(name);
        return row;
    }

    private FrameworkElement BuildAddRow()
    {
        var panel = new DockPanel();
        var box = new TextBox();
        var add = Ui.Button("Add", () => { });
        add.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(add, Dock.Right);
        void Commit()
        {
            var text = box.Text.Trim();
            if (text.Length == 0 || _settings.RuleFor(text) is not null) return;
            _settings.AppRules.Add(new NotificationRule { App = text, Mode = NotificationMode.Mute });
            _changed();
            Render();
            box.Clear();
        }
        add.Click += (_, _) => Commit();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Commit();
        };
        var placeholder = Ui.Text(L.T("App name"), 13, "TextTertiaryBrush");
        placeholder.IsHitTestVisible = false;
        placeholder.Margin = new Thickness(9, 0, 0, 0);
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        box.TextChanged += (_, _) => placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var host = new Grid();
        host.Children.Add(box);
        host.Children.Add(placeholder);
        panel.Children.Add(add);
        panel.Children.Add(host);
        return panel;
    }
}
