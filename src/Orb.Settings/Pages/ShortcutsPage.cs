using System.Windows;
using System.Windows.Controls;
using Orb.Core;
using Orb.Settings.Controls;

namespace Orb.Settings.Pages;

internal static class ShortcutsPage
{
    public static SettingsPage Create(PageBuilder b) => b.Build("shortcuts", "Shortcuts", "", "#5AC8FA", p =>
    {
        var h = p.S.Hotkeys;

        p.Group(null, "Click a shortcut, then press the keys you want. Backspace clears it, Esc cancels. Shortcuts work everywhere in Windows.");
        p.Toggle("Global shortcuts", null, () => h.Enabled, v => h.Enabled = v);
        var status = Ui.Text("", 12, "TextSecondaryBrush");
        status.TextWrapping = TextWrapping.Wrap;
        status.Margin = new Thickness(4, 0, 4, 14);
        status.Visibility = Visibility.Collapsed;
        p.Element(status);
        _ = p.Client.FailedHotkeysAsync().ContinueWith(t =>
        {
            if (t.Result is not { Length: > 0 } failed) return;
            var names = failed.Select(id => L.T(ActionCatalog.Get(id)?.Title ?? id));
            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                status.Text = L.F("Another app is already using the shortcut for: {0}. Pick a different one.", string.Join(L.T(", "), names));
                status.Visibility = Visibility.Visible;
            });
        }, TaskContinuationOptions.OnlyOnRanToCompletion);

        var boxes = new Dictionary<string, HotkeyBox>();
        foreach (var group in ActionCatalog.All.GroupBy(a => a.Group))
        {
            p.Group(group.Key);
            foreach (var action in group)
            {
                var def = action;
                var hint = Ui.Text("", 12, "TextSecondaryBrush");
                hint.VerticalAlignment = VerticalAlignment.Center;
                hint.Margin = new Thickness(0, 0, 8, 0);
                var changed = p.Changer();
                var box = new HotkeyBox(h.KeyFor(def.Id),
                    chord => ActionCatalog.All.FirstOrDefault(o => o.Id != def.Id && string.Equals(h.KeyFor(o.Id), chord, StringComparison.OrdinalIgnoreCase))?.Title,
                    value =>
                    {
                        if (string.Equals(value, def.DefaultKey, StringComparison.OrdinalIgnoreCase)) h.Bindings.Remove(def.Id);
                        else h.Bindings[def.Id] = value;
                        changed();
                    }, hint);
                boxes[def.Id] = box;
                var reset = Ui.Button("Reset", () =>
                {
                    hint.Text = "";
                    var taken = !string.IsNullOrEmpty(def.DefaultKey)
                        ? ActionCatalog.All.FirstOrDefault(o => o.Id != def.Id && string.Equals(h.KeyFor(o.Id), def.DefaultKey, StringComparison.OrdinalIgnoreCase))?.Title
                        : null;
                    if (taken is not null)
                    {
                        hint.Text = L.F("Already used by {0}", L.T(taken));
                        return;
                    }
                    box.Assign(def.DefaultKey);
                });
                reset.Margin = new Thickness(8, 0, 0, 0);
                var panel = new StackPanel { Orientation = Orientation.Horizontal };
                panel.Children.Add(hint);
                panel.Children.Add(box);
                panel.Children.Add(reset);
                p.Row(def.Title, def.Kind == ActionKind.Toggle ? "Toggle" : null, panel);
            }
        }

        p.Group("Reset");
        p.Actions("All shortcuts", "Restores every shortcut to its default.", Ui.Button("Reset all…", () =>
        {
            var answer = Ui.Ask(L.T("Reset every shortcut to its default?"), MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (answer != MessageBoxResult.OK) return;
            h.Bindings.Clear();
            foreach (var (id, box) in boxes) box.Assign(ActionCatalog.Get(id)?.DefaultKey ?? "");
        }));
    });
}
