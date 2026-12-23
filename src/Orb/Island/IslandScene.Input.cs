using System.Numerics;
using Orb.Animation;
using Orb.Core;
using Orb.Services;

namespace Orb.Island;

internal sealed partial class IslandScene
{
    private HitRegion? _volumeHit;
    private bool _swallowUp;

    public bool WantsHandCursor => (_hoverRegion?.Hand ?? false) || _dragRegion is not null;

    public bool IsDragging => _dragRegion is not null || _clipDrag is not null || _qg is not null || _qSwiping;

    public bool QuickGesturing => _qg is not null || _qSwiping;

    public void SetHovered(bool hovered, DateTime now)
    {
        if (hovered == _hovered) return;
        _hovered = hovered;
        if (hovered)
        {
            _hoverStart = now;
            _pendingFrame = true;
        }
        else
        {
            _leaveTime = now;
            _hoverRegion = null;
            _pendingFrame = true;
        }
    }

    private bool CanExpand => _view is ViewKind.Idle or ViewKind.MediaCompact or ViewKind.MediaPeek or ViewKind.ActivityCompact;

    private void HandleHoverTimers(DateTime now)
    {
        var b = _settings.Behavior;
        if (_hovered && _mutedAt is null && !_expanded && b.ExpandTrigger == ExpandTrigger.Hover && (CanExpand || _view == ViewKind.Rail && OverBubble) && (_view is not ViewKind.Idle || !SectionsOnHover || OverBubble) &&
            (now - _hoverStart).TotalMilliseconds >= b.HoverDelayMs)
        {
            if (!OverBubble) Expand(now);
            else if (_bubbleIsActivity) ExpandBubble();
            else
            {
                OpenPanel(Panel.Shelf, now);
                _holdUntil = now.AddSeconds(0.7);
            }
        }
        if (!_hovered && _expanded && _dragRegion is null && _clipDrag is null && !_searching && !_dropActive && now >= _holdUntil &&
            (now - _leaveTime).TotalMilliseconds >= b.CollapseDelayMs)
        {
            _expanded = false;
            _devicesOpen = false;
            _expandActivity = false;
            _expandFromBubble = false;
            _overview = false;
            _panel = Panel.None;
        }
        if (_hovered && _notice is not null && _view == ViewKind.Notification)
        {
            var min = now.AddMilliseconds(1200);
            if (_notice.Until < min) _notice.Until = min;
        }
    }

    private void Expand(DateTime now)
    {
        _expandActivity = _view == ViewKind.ActivityCompact;
        _expandFromBubble = false;
        _overview = false;
        _panel = Panel.None;
        _expanded = true;
        _peekUntil = now;
    }

    private bool OverBubble => _bubble.Value > 0.5f && BubbleRect.Contains(_cursor.X, _cursor.Y);

    private void ExpandBubble()
    {
        _expandActivity = true;
        _expandFromBubble = true;
        _overview = false;
        _panel = Panel.None;
        _expanded = true;
    }

    public void OpenOverview(DateTime now)
    {
        _panel = Panel.None;
        _expanded = true;
        _overview = true;
        _expandActivity = false;
        _expandFromBubble = false;
        _devicesOpen = false;
        _peekUntil = now;
        _openedAt = now;
        _holdUntil = now.AddSeconds(_hovered ? 2 : 5);
    }

    public void MouseMove(float x, float y)
    {
        SetCursor(x, y);
        x = _cursor.X;
        if (_qg is not null)
        {
            UpdateQuickGesture(x, y);
            return;
        }
        if (_clipDrag is not null)
        {
            _pendingFrame = true;
            return;
        }
        if (_clipCandidate is { } clip && Vector2.Distance(_dragOrigin, _cursor) > U(6f))
        {
            _clipCandidate = null;
            _clipDrag = _settings.Shelf.Enabled ? clip : null;
            _hoverRegion = null;
            return;
        }
        if (_dragCandidate is { } candidate && Vector2.Distance(_dragOrigin, _cursor) > U(6f))
        {
            _dragCandidate = null;
            DragOutRequested?.Invoke(_picked.Contains(candidate) ? PickedItems() : [candidate]);
            return;
        }
        if (_dragRegion is not null)
        {
            Drag(_dragRegion, x);
            return;
        }
        if (UpdateQuickSwipe(x)) return;
        SetHoverRegion(FindRegion(x, y));
    }

    private void SetCursor(float x, float y)
    {
        var inside = x >= 0 && y >= 0;
        _cursor = new Vector2(_kit.MapX(x), y);
        if (inside && _mutedAt is { } at && Vector2.Distance(at, _cursor) > U(14f)) _mutedAt = null;
    }

    public void TrackCursor(float x, float y)
    {
        if (IsDragging || _qSwipeStart is not null || _dragCandidate is not null || _clipCandidate is not null) return;
        SetCursor(x, y);
        x = _cursor.X;
        SetHoverRegion(FindRegion(x, y));
    }

    private void SetHoverRegion(HitRegion? region)
    {
        if (_holdClearStart is not null && region?.Tag is not "holdclear")
        {
            _holdClearStart = null;
            _swallowUp = true;
            _pendingFrame = true;
        }
        if (region?.Bounds == _hoverRegion?.Bounds && Equals(region?.Tag, _hoverRegion?.Tag)) return;
        _hoverRegion = region;
        _pendingFrame = true;
    }

    private HitRegion? FindRegion(float x, float y)
    {
        for (var i = _hits.Count - 1; i >= 0; i--)
        {
            if (_hits[i].Bounds.Contains(x, y)) return _hits[i];
        }
        return null;
    }

    private static void Drag(HitRegion region, float x)
    {
        var b = region.Bounds;
        var v = Math.Clamp((x - b.Left) / MathF.Max(1f, b.Width), 0f, 1f);
        region.Drag?.Invoke(region.Reversed ? 1f - v : v);
    }

    public void MouseDown(MouseButton button, float x, float y)
    {
        if (button != MouseButton.Left) return;
        x = _kit.MapX(x);
        _swallowUp = false;
        var region = FindRegion(x, y);
        _dragCandidate = region?.Tag as ShelfItem;
        _clipCandidate = region?.Tag as ClipEntry;
        if (region?.Tag is QuickGesture quickGesture)
        {
            BeginQuickGesture(quickGesture, x, y);
            return;
        }
        if (region?.Tag is string tag && tag == "holdclear")
        {
            _holdClearStart = DateTime.UtcNow;
            _pendingFrame = true;
            return;
        }
        _dragOrigin = new Vector2(x, y);
        if (region?.Drag is not null)
        {
            _dragRegion = region;
            Drag(region, x);
            return;
        }
        if (_view == ViewKind.Quick) BeginQuickSwipe(x);
        else _press.SetTarget(0.965f, Motion.Press);
    }

    public void MouseUp(MouseButton button, float x, float y, DateTime now)
    {
        x = _kit.MapX(x);
        _dragCandidate = null;
        _clipCandidate = null;
        if (_clipDrag is { } dropped && button == MouseButton.Left)
        {
            _clipDrag = null;
            _press.SetTarget(1f, Motion.Press);
            _pendingFrame = true;
            if (OverShelfTarget(x, y)) SendToShelf(dropped);
            return;
        }
        if (button == MouseButton.Right)
        {
            if (FindRegion(x, y)?.Tag is ShelfItem shelfItem) ShelfStore.Reveal(shelfItem);
            else ShowMenu?.Invoke();
            return;
        }
        if (button == MouseButton.Middle)
        {
            if (MediaVisible(CurrentMedia)) _media.PlayPause();
            return;
        }

        _press.SetTarget(1f, Motion.Press);
        if (_holdClearStart is not null || _swallowUp)
        {
            _holdClearStart = null;
            _swallowUp = false;
            return;
        }
        if (_qg is not null)
        {
            EndQuickGesture();
            return;
        }
        if (EndQuickSwipe()) return;
        if (_dragRegion is not null)
        {
            var region = _dragRegion;
            _dragRegion = null;
            if (region.Tag is "seek" && _seekPreview is { } v)
            {
                var m = CurrentMedia;
                _media.Seek(TimeSpan.FromTicks((long)(m.Duration.Ticks * v)));
                _seekPreviewUntil = now.AddMilliseconds(1600);
            }
            return;
        }

        var hit = FindRegion(x, y);
        if (hit?.Click is not null)
        {
            hit.Click();
            return;
        }

        if (_view == ViewKind.Notification)
        {
            if (_notice is { } notice)
            {
                DismissNotice();
                if (notice.Entry is { } entry) History.Remove(entry);
                if (notice.Click is { } open) open();
                else ActivateNotice?.Invoke(notice);
            }
            return;
        }

        if (!_expanded && (_view == ViewKind.Rail || _view == ViewKind.Idle && SectionsOnHover) && _settings.QuickActions.Enabled)
        {
            OpenPanel(Panel.Quick, now);
            return;
        }

        if (!_expanded)
        {
            if (_settings.Behavior.CompactClick == CompactClickAction.PlayPause && _view is ViewKind.MediaCompact or ViewKind.MediaPeek)
            {
                _media.PlayPause();
            }
            else if (CanExpand)
            {
                Expand(now);
            }
            else if (_view == ViewKind.None || _view == ViewKind.Osd)
            {
                _osd = null;
            }
        }
        else if (_view == ViewKind.Glance)
        {
            OpenPanel(Panel.Quick, now);
        }
        else if (_view == ViewKind.ActivityExpanded && PrimaryActivity is { Url: not null } activity)
        {
            ActivateActivity?.Invoke(activity);
        }
    }

    public void AfterExternalDrag()
    {
        _dragCandidate = null;
        _dragRegion = null;
        _hoverRegion = null;
        _press.SetTarget(1f, Motion.Press);
        _holdUntil = DateTime.UtcNow.AddSeconds(3);
        _pendingFrame = true;
    }

    public void Wheel(int delta)
    {
        if (_view is ViewKind.Quick or ViewKind.Shelf or ViewKind.Clipboard or ViewKind.Notices or ViewKind.Mixer)
        {
            HandleWheelPanel(delta);
            return;
        }
        var steps = delta / 120f;
        switch (_settings.Behavior.Scroll)
        {
            case ScrollAction.Volume:
                _audio.StepVolume(steps * _settings.Osd.VolumeStep / 100f, quiet: _view is ViewKind.MediaExpanded or ViewKind.MediaDevices);
                break;
            case ScrollAction.Seek:
                var m = CurrentMedia;
                if (m.CanSeek) _media.Seek(m.LivePosition + TimeSpan.FromSeconds(5 * steps));
                break;
        }
    }

    private HitRegion AddHit(System.Drawing.RectangleF r, Action? click = null, Action<float>? drag = null, bool hand = true, object? tag = null)
    {
        var h = new HitRegion(_kit.Logical(r), click, drag, hand) { Tag = tag, Reversed = _kit.IsUpright };
        _hits.Add(h);
        return h;
    }
}
