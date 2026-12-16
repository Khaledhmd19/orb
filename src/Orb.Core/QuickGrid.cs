namespace Orb.Core;

public static class QuickGrid
{
    public const int Cols = 4;
    public const int Rows = 2;
    public const int MaxPages = 8;

    private static readonly string[][] DefaultPages =
    [
        ["now-playing", "wifi", "bluetooth", "volume"],
        ["shelf", "clipboard", "timer", "screenshot", "stats", "calendar", "timer-focus"],
        ["dnd", "mic-mute", "keep-awake", "dark-mode", "effects", "cycle-theme", "lock", "settings"],
    ];

    public static (int W, int H) DefaultSize(string id) => id switch
    {
        "now-playing" => (2, 2),
        "volume" or "stats" => (2, 1),
        _ => (1, 1),
    };

    public static QuickTile Copy(QuickTile t) => new() { Id = t.Id, P = t.P, C = t.C, R = t.R, W = t.W, H = t.H };

    public static int PageCount(IReadOnlyCollection<QuickTile> tiles) => tiles.Count == 0 ? 1 : tiles.Max(t => t.P) + 1;

    public static List<QuickTile> Default(IReadOnlyCollection<string> hidden)
    {
        var result = new List<QuickTile>();
        for (var page = 0; page < DefaultPages.Length; page++)
        {
            foreach (var id in DefaultPages[page].Where(id => !hidden.Contains(id))) Place(result, id, page);
        }
        return Compact(result);
    }

    public static bool Place(List<QuickTile> tiles, string id, int fromPage)
    {
        var (w, h) = DefaultSize(id);
        var tile = new QuickTile { Id = id, P = fromPage, W = w, H = h };
        if (!MoveToFree(tile, tiles)) return false;
        tiles.Add(tile);
        return true;
    }

    public static List<QuickTile> Arrange(IEnumerable<QuickTile> tiles, string? pin)
    {
        var items = tiles.Select(t => Clamp(Copy(t))).ToList();
        var placed = items.Where(t => t.Id == pin).ToList();
        foreach (var tile in items.Where(t => t.Id != pin).OrderBy(t => t.P).ThenBy(t => t.R).ThenBy(t => t.C))
        {
            if (Overlaps(tile, placed) && !MoveToFree(tile, placed)) continue;
            placed.Add(tile);
        }
        return placed;
    }

    public static List<QuickTile> Compact(List<QuickTile> tiles)
    {
        var pages = tiles.Select(t => t.P).Distinct().Order().ToList();
        foreach (var tile in tiles) tile.P = pages.IndexOf(tile.P);
        return tiles;
    }

    public static List<QuickTile> UpgradeRows(IReadOnlyCollection<QuickTile> old, IReadOnlyCollection<string> hidden)
    {
        if (old.Count == 0) return [];
        var mine = old.Select(Copy).ToList();
        foreach (var tile in mine)
        {
            tile.P = tile.R / Rows;
            tile.R %= Rows;
        }
        var result = Compact(Arrange(mine, null));
        var firstNew = PageCount(result);
        var used = result.Select(t => t.Id).ToHashSet();
        foreach (var id in DefaultPages.SelectMany(p => p).Where(id => !used.Contains(id) && !hidden.Contains(id)))
        {
            Place(result, id, firstNew);
        }
        return result.Where(t => t.P < firstNew + 2).ToList();
    }

    private static QuickTile Clamp(QuickTile t)
    {
        t.W = Math.Clamp(t.W, 1, Cols);
        t.H = Math.Clamp(t.H, 1, Rows);
        t.C = Math.Clamp(t.C, 0, Cols - t.W);
        t.R = Math.Clamp(t.R, 0, Rows - t.H);
        t.P = Math.Clamp(t.P, 0, MaxPages - 1);
        return t;
    }

    private static bool MoveToFree(QuickTile tile, List<QuickTile> placed)
    {
        var start = tile.P;
        for (var i = 0; i < MaxPages; i++)
        {
            tile.P = (start + i) % MaxPages;
            for (tile.R = 0; tile.R <= Rows - tile.H; tile.R++)
            {
                for (tile.C = 0; tile.C <= Cols - tile.W; tile.C++)
                {
                    if (!Overlaps(tile, placed)) return true;
                }
            }
        }
        return false;
    }

    private static bool Overlaps(QuickTile t, List<QuickTile> placed) =>
        placed.Any(q => q.P == t.P && t.C < q.C + q.W && q.C < t.C + t.W && t.R < q.R + q.H && q.R < t.R + t.H);
}
