using System.Drawing;
using System.Numerics;
using Orb.Rendering;
using Orb.Core;
using Orb.Services;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace Orb.Island;

internal sealed partial class IslandScene
{
    private readonly HashSet<ShelfItem> _picked = [];
    private readonly Dictionary<ClipEntry, ID2D1Bitmap1?> _clipBitmaps = [];
    private string _shelfNote = "";
    private DateTime _shelfNoteUntil;
    private ClipEntry? _clipCandidate;
    private ClipEntry? _clipDrag;
    private RectangleF _railShelf;
    private bool _searching;
    private string _query = "";

    public Func<bool>? PickKeyDown { get; set; }
    public Func<IReadOnlyList<ShelfItem>, bool>? CopyFiles { get; set; }
    public Action<IReadOnlyList<ShelfItem>>? ZipFiles { get; set; }
    public Func<ClipEntry, bool>? ClipToShelf { get; set; }
    public Action<bool>? Typing { get; set; }

    private List<ShelfItem> PickedItems() => Shelf?.Items.Where(_picked.Contains).ToList() ?? [];

    private void TogglePicked(ShelfItem item)
    {
        if (!_picked.Remove(item)) _picked.Add(item);
    }

    public void ShowShelfNote(string text)
    {
        _shelfNote = text;
        _shelfNoteUntil = DateTime.UtcNow.AddSeconds(2.5);
        _pendingFrame = true;
    }

    private void DrawShelfTools(RectangleF r, float pad, IReadOnlyList<ShelfItem> items, bool noted)
    {
        var chosen = _picked.Count > 0 ? PickedItems() : items.ToList();
        var y = r.Y + U(24f);
        var x = r.Right - pad - U(14f);
        if (_picked.Count > 0)
        {
            GlyphButton(new Vector2(x, y), U(12f), "\uE711", _picked.Clear, Fg);
            x -= U(32f);
            GlyphButton(new Vector2(x, y), U(14f), "\uE74D", () => RemoveWithUndo(chosen), Fg);
            x -= U(32f);
            var unpin = chosen.All(i => i.Pinned);
            GlyphButton(new Vector2(x, y), U(14f), unpin ? "\uE77A" : "\uE718", () => Shelf?.SetPinned(chosen, !unpin), Fg);
            x -= U(32f);
        }
        else if (items.Any(i => !i.Pinned))
        {
            HoldClear(new RectangleF(r.Right - pad - U(116f), r.Y + U(11f), U(112f), U(26f)));
            x = r.Right - pad - U(136f);
        }
        GlyphButton(new Vector2(x, y), U(14f), "\uF012", () => ZipFiles?.Invoke(chosen), Fg);
        GlyphButton(new Vector2(x - U(32f), y), U(14f), "\uE8C8", () =>
        {
            if (CopyFiles?.Invoke(chosen) == true) ShowShelfNote(L.N(chosen.Count, "{0} file copied", "{0} files copied"));
        }, Fg);
        var hint = _hoverRegion?.Bounds is { } over && over.Contains(x, y) ? "Zip into Downloads" : _hoverRegion?.Bounds is { } copy && copy.Contains(x - U(32f), y) ? "Copy files" : "";
        if (hint.Length > 0 && !noted) _kit.Text(L.T(hint), x - U(54f), y - U(8f), U(11.5f), FontWeight.Medium, Tertiary, TextAlign.Right);
    }

    private void DrawShelfMarks(RectangleF rect, ShelfItem item, bool hover, bool picked)
    {
        if (hover || picked || _picked.Count > 0)
        {
            var c = new Vector2(rect.X + U(13f), rect.Y + U(13f));
            _kit.Circle(c, U(8f), picked ? Accent : new Color4(0f, 0f, 0f, 0.45f));
            _kit.Ring(c, U(8f), new Color4(1f, 1f, 1f, picked ? 0.95f : 0.7f), U(1.4f));
            if (picked) Icons.Check(_kit, c, U(9f), new Color4(1f, 1f, 1f, 1f));
            AddHit(new RectangleF(c.X - U(11f), c.Y - U(11f), U(22f), U(22f)), () => TogglePicked(item), tag: new ShelfActionTag(item));
        }
        if (!hover && !item.Pinned) return;
        var pin = new Vector2(rect.Right - U(13f), rect.Y + U(13f));
        _kit.Circle(pin, U(9f), item.Pinned ? Accent : new Color4(0f, 0f, 0f, 0.45f));
        _kit.Glyph("\uE718", pin, U(9.5f), new Color4(1f, 1f, 1f, 1f));
        AddHit(new RectangleF(pin.X - U(11f), pin.Y - U(11f), U(22f), U(22f)), () => Shelf?.SetPinned([item], !item.Pinned), tag: new ShelfActionTag(item));
    }

    private bool OverShelfTarget(float x, float y) => RectangleF.Inflate(_railShelf, U(14f), U(12f)).Contains(x, y);

    private void SendToShelf(ClipEntry entry)
    {
        if (ClipToShelf?.Invoke(entry) != true) return;
        OpenPanel(Panel.Shelf, DateTime.UtcNow);
    }

    private void DrawClipGhost()
    {
        if (_clipDrag is not { } entry) return;
        var over = OverShelfTarget(_cursor.X, _cursor.Y);
        var text = L.T(over ? "Drop to add to shelf" : "Drag onto the shelf icon");
        var width = _kit.TextWidth(text, U(12f), FontWeight.SemiBold) + U(44f);
        var box = new RectangleF(_cursor.X + U(12f), _cursor.Y - U(58f), width, U(28f));
        _kit.Fill(box, U(14f), over ? Accent : new Color4(0.16f, 0.16f, 0.18f, 0.96f));
        _kit.Glyph(entry.Image is null ? "\uE8C8" : "\uE91B", new Vector2(box.X + U(18f), box.Y + box.Height / 2f), U(13f), new Color4(1, 1, 1, 1));
        _kit.Text(text, box.X + U(32f), box.Y + U(6f), U(12f), FontWeight.SemiBold, new Color4(1, 1, 1, 1));
    }

    private ID2D1Bitmap1? ClipBitmap(ClipEntry entry)
    {
        if (entry.Image is null) return null;
        if (_clipBitmaps.TryGetValue(entry, out var bitmap)) return bitmap;
        if (_clipBitmaps.Count > 24) ClearClipBitmaps();
        (bitmap, _) = ImageLoader.Load(_kit.Gpu, entry.Image, 160);
        _clipBitmaps[entry] = bitmap;
        return bitmap;
    }

    private void ClearClipBitmaps()
    {
        foreach (var bitmap in _clipBitmaps.Values) bitmap?.Dispose();
        _clipBitmaps.Clear();
    }

    private List<ClipEntry> Found(IReadOnlyList<ClipEntry> items)
    {
        var query = _query.Trim();
        if (query.Length == 0) return items.ToList();
        return items.Where(i => (i.Image is null ? i.Text : i.Preview).Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
    }

    private void BeginSearch()
    {
        _query = "";
        _clipScroll = 0;
        _searching = true;
        _pendingFrame = true;
        Typing?.Invoke(true);
    }

    public void EndSearch(bool giveBack = true)
    {
        if (!_searching) return;
        _searching = false;
        _query = "";
        _clipScroll = 0;
        _pendingFrame = true;
        _leaveTime = DateTime.UtcNow;
        if (giveBack) Typing?.Invoke(false);
    }

    public void Type(char c)
    {
        if (!_searching) return;
        switch (c)
        {
            case '\u001B':
                EndSearch();
                return;
            case '\r':
                if (Found(Clipboard?.Items ?? []) is { Count: > 0 } found)
                {
                    OpenPanel(Panel.None, DateTime.UtcNow);
                    Clipboard?.Use(found[0], _settings.Clipboard.PasteOnClick);
                }
                return;
            case '\b':
                if (_query.Length > 0) _query = _query[..^(_query.Length > 1 && char.IsLowSurrogate(_query[^1]) ? 2 : 1)];
                break;
            case '\u007F':
                _query = _query.TrimEnd();
                _query = _query[..(_query.LastIndexOf(' ') + 1)];
                break;
            default:
                if (char.IsControl(c) || _query.Length >= 80) return;
                _query += c;
                break;
        }
        _clipScroll = 0;
        _pendingFrame = true;
    }

    private void DrawSearch(RectangleF box)
    {
        _kit.Fill(box, box.Height / 2f, Ctl);
        _kit.Glyph("\uE721", new Vector2(box.X + U(18f), box.Y + box.Height / 2f), U(13f), Fg2);
        var area = new RectangleF(box.X + U(34f), box.Y, box.Width - U(74f), box.Height);
        if (_query.Length == 0) _kit.TextClipped(L.T("Search what you copied"), area, U(13f), FontWeight.Regular, Tertiary);
        var width = _kit.TextWidth(_query, U(13f), FontWeight.Medium);
        var overflow = MathF.Max(0f, width - area.Width + U(4f));
        _kit.TextClipped(_query, area, U(13f), FontWeight.Medium, Fg, L.StartsRtl(_query) ? 0f : overflow);
        if (MathF.Sin(_time * 6f) > -0.2f) _kit.Fill(new RectangleF(area.X + MathF.Min(width, area.Width - U(4f)) + U(1f), box.Y + U(7f), U(1.6f), box.Height - U(14f)), U(0.8f), Accent);
        _marqueeActive = true;
        GlyphButton(new Vector2(box.Right - U(18f), box.Y + box.Height / 2f), U(11f), "\uE711", () => EndSearch(), Fg2);
    }
}
