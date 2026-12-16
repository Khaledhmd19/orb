using System.Windows;
using Orb.Core;
using Orb.Settings.Controls;

namespace Orb.Settings.Pages;

internal static class QuickActionsPage
{
    public static SettingsPage Create(PageBuilder b) => b.Build("quick", "Quick Actions", "", "#FF9F0A", p =>
    {
        var q = p.S.QuickActions;

        p.Group(null, "Pages of toggles, shortcuts and live tiles. Scroll, swipe or click the dots to change page. Press Edit in the panel to move tiles between pages and resize them.");
        p.Toggle("Quick actions panel", null, () => q.Enabled, v => q.Enabled = v);
        p.Preview("Try it", null, ("Open panel", "quick"), ("Edit layout", "quickedit"));
        var changed = p.Changer();
        p.Actions("Layout", "Puts every tile back in its original place.", Ui.Button("Reset layout\u2026", () =>
        {
            var answer = Ui.Ask(L.T("Reset the quick actions layout to the default pages?"), MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (answer != MessageBoxResult.OK) return;
            q.Layout.Clear();
            changed();
        }));

        foreach (var group in ActionCatalog.All.Where(a => a.Quick).GroupBy(a => a.Group))
        {
            p.Group(group.Key, group.Key == "Panels" ? "Tiles that open another panel." : null);
            foreach (var action in group)
            {
                var id = action.Id;
                p.Toggle(action.Title, action.Kind == ActionKind.Toggle ? "Toggle" : "Button", () => !q.Hidden.Contains(id), v =>
                {
                    q.Hidden.Remove(id);
                    if (!v) q.Hidden.Add(id);
                });
            }
        }
    });
}
