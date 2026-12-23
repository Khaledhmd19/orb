namespace Orb.Services;

internal sealed class NoticeEntry
{
    public string App { get; init; } = "";
    public string AppId { get; init; } = "";
    public string Title { get; init; } = "";
    public string Body { get; init; } = "";
    public byte[]? Icon { get; init; }
    public string? Url { get; init; }
    public DateTime At { get; init; } = DateTime.Now;
    public bool Seen { get; set; }
}

internal sealed class NoticeHistory
{
    private const int MaxEntries = 100;
    private readonly List<NoticeEntry> _items = [];

    public IReadOnlyList<NoticeEntry> Items => _items;

    public int Unseen => _items.Count(i => !i.Seen);

    public void Add(NoticeEntry entry)
    {
        _items.Insert(0, entry);
        if (_items.Count > MaxEntries) _items.RemoveAt(_items.Count - 1);
    }

    public IReadOnlyList<(string App, IReadOnlyList<NoticeEntry> Entries)> Groups() =>
        _items.GroupBy(i => i.App, StringComparer.OrdinalIgnoreCase).Select(g => (g.First().App, (IReadOnlyList<NoticeEntry>)g.ToList())).ToList();

    public void Remove(NoticeEntry entry) => _items.Remove(entry);

    public void RemoveApp(string app) => _items.RemoveAll(i => string.Equals(i.App, app, StringComparison.OrdinalIgnoreCase));

    public void Clear() => _items.Clear();

    public void MarkSeen()
    {
        foreach (var item in _items) item.Seen = true;
    }
}
