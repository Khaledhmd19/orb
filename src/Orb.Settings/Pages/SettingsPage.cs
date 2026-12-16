using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace Orb.Settings.Pages;

internal sealed class SettingsPage(string key, string title, string glyph, string tile)
{
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Glyph { get; } = glyph;
    public string Tile { get; } = tile;
    public StackPanel Root { get; } = new() { Margin = new Thickness(32, 4, 32, 36), MaxWidth = 700 };
    public List<SettingsGroup> Groups { get; } = [];
    public List<(FrameworkElement Element, Func<bool> Visible)> Conditional { get; } = [];

    public bool Matches(string query) =>
        query.Length == 0 ||
        Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        Groups.Any(g => g.Rows.Any(r => r.Matches(query)) || (g.Header?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false));

    public void Refresh(string query = "")
    {
        var titleMatch = query.Length == 0 || Title.Contains(query, StringComparison.OrdinalIgnoreCase);
        foreach (var (element, visible) in Conditional)
        {
            element.Visibility = visible() ? Visibility.Visible : Visibility.Collapsed;
        }
        foreach (var group in Groups)
        {
            var headerMatch = group.Header?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false;
            var groupVisible = group.VisibleWhen?.Invoke() ?? true;
            var shown = 0;
            foreach (var row in group.Rows)
            {
                var visible = groupVisible && (row.VisibleWhen?.Invoke() ?? true) && (titleMatch || headerMatch || row.Matches(query));
                row.Container.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                row.Separator.Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (visible) shown++;
            }
            group.Container.Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}

internal sealed class SettingsGroup(string? header, StackPanel container, StackPanel rows)
{
    public string? Header { get; } = header;
    public StackPanel Container { get; } = container;
    public StackPanel RowsPanel { get; } = rows;
    public List<SettingsRow> Rows { get; } = [];
    public Func<bool>? VisibleWhen { get; set; }
}

internal sealed class SettingsRow(Grid container, Rectangle separator, string searchText)
{
    public Grid Container { get; } = container;
    public Rectangle Separator { get; } = separator;
    public string SearchText { get; } = searchText;
    public Func<bool>? VisibleWhen { get; set; }

    public bool Matches(string query) => query.Length == 0 || SearchText.Contains(query, StringComparison.OrdinalIgnoreCase);

    public SettingsRow When(Func<bool> visible)
    {
        VisibleWhen = visible;
        return this;
    }
}
