using System.Diagnostics;
using System.Numerics;
using Microsoft.Win32;
using Orb.Core;
using Orb.Island;
using Orb.Native;
using Orb.Rendering;
using Orb.Services;

namespace Orb;

internal sealed unsafe partial class OrbApp
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private void Persist()
    {
        try
        {
            _store.Save(_settings);
        }
        catch (Exception ex)
        {
            Log.Error("settings.save", ex);
        }
        ApplySettings(_settings, first: false);
    }

    private bool? QuickState(string id) => id switch
    {
        "mute" => _audio.Muted,
        "mic-mute" => _audio.MicMuted,
        "visualizer" => _settings.Media.Visualizer != VisualizerStyle.Off,
        "dnd" => _settings.Notifications.DoNotDisturb,
        "keep-awake" => _settings.QuickActions.KeepAwake,
        "notifications" => _settings.Notifications.Enabled,
        "banners" => _settings.Notifications.SuppressWindowsBanners,
        "effects" => _settings.Effects.Enabled,
        "network-speed" => IdleShows(IdleContent.NetworkSpeed),
        "hide-island" => _scene.Paused,
        "stopwatch" => _scene.Timer.Active && _scene.Timer.IsStopwatch,
        "dark-mode" => IsDarkMode(),
        "bluetooth" => _radios.TryGetValue("bluetooth", out var bt) ? bt : null,
        "wifi" => _radios.TryGetValue("wifi", out var wifi) ? wifi : null,
        _ => null,
    };

    private bool IdleShows(IdleContent content) => _settings.Behavior.IdleContent == content || _settings.Behavior.IdleContentExtra == content;

    private void ToggleIdle(IdleContent content)
    {
        var b = _settings.Behavior;
        if (IdleShows(content))
        {
            if (b.IdleContent == content) b.IdleContent = IdleContent.Nothing;
            if (b.IdleContentExtra == content) b.IdleContentExtra = IdleContent.Nothing;
        }
        else if (b.IdleContent == IdleContent.Nothing) b.IdleContent = content;
        else b.IdleContentExtra = content;
    }

    private static bool IsDarkMode()
    {
        using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
    }

    private static void SetDarkMode(bool dark)
    {
        using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey, writable: true);
        if (key is null) return;
        var value = dark ? 0 : 1;
        key.SetValue("AppsUseLightTheme", value, RegistryValueKind.DWord);
        key.SetValue("SystemUsesLightTheme", value, RegistryValueKind.DWord);
        User32.SendMessageTimeout(0xFFFF, WM.SETTINGCHANGE, 0, "ImmersiveColorSet", 2, 200, out _);
    }

    private void RunAction(string id)
    {
        try
        {
            RunActionCore(id);
        }
        catch (Exception ex)
        {
            Log.Error($"action.{id}", ex);
        }
        _dirty = true;
    }

    private void Toggled(string id)
    {
        var def = ActionCatalog.Get(id);
        if (def is null) return;
        var state = QuickState(id) ?? false;
        _scene.ShowToggle(L.T(def.Title), def.Glyph, state);
    }

    private void RunActionCore(string id)
    {
        var now = DateTime.UtcNow;
        var step = Math.Max(1, _settings.Osd.VolumeStep) / 100f;
        switch (id)
        {
            case "quick":
                _scene.TogglePanel(Panel.Quick, now);
                break;
            case "shelf":
                _scene.TogglePanel(Panel.Shelf, now);
                break;
            case "clipboard":
                _scene.TogglePanel(Panel.Clipboard, now);
                break;
            case "timer":
                _scene.TogglePanel(Panel.Timer, now);
                break;
            case "calendar":
                _scene.TogglePanel(Panel.Calendar, now);
                break;
            case "stats":
                _scene.TogglePanel(Panel.Stats, now);
                break;
            case "notices":
                _scene.TogglePanel(Panel.Notices, now);
                break;
            case "mixer":
                _scene.TogglePanel(Panel.Mixer, now);
                break;
            case "expand":
                _scene.ToggleExpanded(now);
                break;
            case "now-playing":
                _scene.OpenOverview(now);
                break;
            case "volume":
                _scene.ShowOsd(OsdKind.Volume, _audio.Volume, _audio.Muted);
                break;
            case "next-idle":
            {
                var values = Enum.GetValues<IdleContent>();
                _settings.Behavior.IdleContent = values[(Array.IndexOf(values, _settings.Behavior.IdleContent) + 1) % values.Length];
                if (_settings.Behavior.IdleContentExtra == _settings.Behavior.IdleContent) _settings.Behavior.IdleContentExtra = IdleContent.Nothing;
                Persist();
                _scene.ShowOsd(OsdKind.Toggle, 1f, true, IslandScene.IdleName(_settings.Behavior.IdleContent), "", "\uE7F4");
                break;
            }
            case "play-pause":
                _media.PlayPause();
                break;
            case "next":
                _media.Next();
                break;
            case "previous":
                _media.Previous();
                break;
            case "volume-up":
                _audio.StepVolume(step);
                break;
            case "volume-down":
                _audio.StepVolume(-step);
                break;
            case "mute":
                _audio.ToggleMute();
                break;
            case "mic-mute":
                _audio.ToggleMicMute();
                break;
            case "visualizer":
                _settings.Media.Visualizer = _settings.Media.Visualizer == VisualizerStyle.Off ? VisualizerStyle.Bars : VisualizerStyle.Off;
                Persist();
                Toggled(id);
                break;
            case "dnd":
                _settings.Notifications.DoNotDisturb = !_settings.Notifications.DoNotDisturb;
                Persist();
                Toggled(id);
                break;
            case "keep-awake":
                _settings.QuickActions.KeepAwake = !_settings.QuickActions.KeepAwake;
                Persist();
                Toggled(id);
                break;
            case "notifications":
                _settings.Notifications.Enabled = !_settings.Notifications.Enabled;
                Persist();
                Toggled(id);
                break;
            case "banners":
                _settings.Notifications.SuppressWindowsBanners = !_settings.Notifications.SuppressWindowsBanners;
                Persist();
                Toggled(id);
                break;
            case "effects":
                _settings.Effects.Enabled = !_settings.Effects.Enabled;
                Persist();
                Toggled(id);
                if (_settings.Effects.Enabled) TriggerEffect("test", null);
                break;
            case "network-speed":
                ToggleIdle(IdleContent.NetworkSpeed);
                Persist();
                Toggled(id);
                break;
            case "hide-island":
                _scene.Paused = !_scene.Paused;
                _tray.Paused = _scene.Paused;
                if (!_scene.Paused) Toggled(id);
                break;
            case "timer-focus":
                _scene.StartFocus();
                break;
            case "timer-stop":
                _scene.StopTimer();
                break;
            case "stopwatch":
                if (_scene.Timer.Active && _scene.Timer.IsStopwatch) _scene.StopTimer();
                else _scene.StartTimer(TimerKind.Stopwatch, TimeSpan.Zero, L.T("Stopwatch"));
                Toggled(id);
                break;
            case "screenshot":
                _scene.OpenPanel(Panel.None, now);
                _ = RadioControl.DelayThen(220, () => User32.Chord(User32.VK_LWIN, User32.VK_SHIFT, 'S'));
                break;
            case "dark-mode":
                SetDarkMode(!IsDarkMode());
                Toggled(id);
                break;
            case "cycle-theme":
            {
                var all = ThemePresets.All;
                var index = all.ToList().FindIndex(t => string.Equals(t.Id, _settings.Appearance.Theme, StringComparison.OrdinalIgnoreCase));
                var next = all[(index + 1) % all.Count];
                _settings.Appearance.Theme = next.Id;
                Persist();
                _scene.ShowOsd(OsdKind.Toggle, 1f, true, L.T(next.Name), "", "");
                break;
            }
            case "show-desktop":
                User32.Chord(User32.VK_LWIN, 'D');
                break;
            case "lock":
                User32.LockWorkStation();
                break;
            case "calculator":
                Process.Start(new ProcessStartInfo("calc.exe") { UseShellExecute = true });
                break;
            case "bluetooth":
                ToggleRadio("bluetooth");
                break;
            case "wifi":
                ToggleRadio("wifi");
                break;
            case "clear-shelf":
                _shelf.Clear();
                break;
            case "clear-clipboard":
                _clipboard.Clear();
                break;
            case "settings":
                OpenSettings();
                break;
            case "quit":
                _quit = true;
                break;
        }
    }

    private void RefreshRadios()
    {
        _ = RadioControl.ReadAsync().ContinueWith(t => _ui.Post(() =>
        {
            foreach (var (k, v) in t.Result) _radios[k] = v;
            _dirty = true;
        }), TaskContinuationOptions.OnlyOnRanToCompletion);
    }

    private void ToggleRadio(string key)
    {
        _ = RadioControl.ToggleAsync(key).ContinueWith(t => _ui.Post(() =>
        {
            if (t.Result is not { } state) return;
            _radios[key] = state;
            Toggled(key);
            _dirty = true;
        }), TaskContinuationOptions.OnlyOnRanToCompletion);
    }

    private void DragOut(IReadOnlyList<ShelfItem> items)
    {
        if (Diagnostics) Log.Info($"diag dragout {string.Join(" | ", items.Select(i => i.Path))}");
        var effect = DragDrop.StartDrag(items.Select(i => i.Path).ToList());
        if (Diagnostics) Log.Info($"diag dragout effect={effect}");
        _scene.AfterExternalDrag();
        if (effect == Ole32.DROPEFFECT_MOVE || _settings.Shelf.RemoveAfterDragOut && effect != Ole32.DROPEFFECT_NONE) _shelf.Remove(items);
        _dirty = true;
    }

    private void ZipFiles(IReadOnlyList<ShelfItem> items)
    {
        var paths = items.Select(i => i.Path).ToList();
        _scene.ShowShelfNote(L.T("Zipping…"));
        _ = Task.Run(() =>
        {
            try
            {
                var zip = ShelfZip.Create(paths);
                _ui.Post(() =>
                {
                    _shelf.Add([zip], _settings.Shelf.MaxItems);
                    _scene.ShowShelfNote(L.T("Saved in Downloads"));
                });
            }
            catch (Exception ex)
            {
                Log.Error("shelf.zip", ex);
                _ui.Post(() => _scene.ShowShelfNote(L.T("Couldn't make the zip")));
            }
        });
    }

    private bool ClipToShelf(ClipEntry entry)
    {
        if (ClipboardHistory.SaveFile(entry) is not { } path) return false;
        _shelf.Add([path], _settings.Shelf.MaxItems);
        return true;
    }

    private void Typing(bool on)
    {
        if (on)
        {
            _typedFrom = User32.GetForegroundWindow();
            _window.TakeFocus();
            return;
        }
        if (_typedFrom != 0 && User32.GetForegroundWindow() == _window.Handle) User32.SetForegroundWindow(_typedFrom);
        _typedFrom = 0;
    }

    private void MuteApp(string app)
    {
        _settings.Notifications.Mute(app);
        Persist();
    }

    private void ReceiveNotification(string app, string appId, string title, string body, byte[]? icon)
    {
        var settings = _settings.Notifications;
        var rule = settings.RuleFor(app);
        if (rule?.Mode == NotificationMode.Mute) return;
        if (rule?.Mode == NotificationMode.HideText)
        {
            title = L.T("New notification");
            body = "";
        }
        var entry = new NoticeEntry { App = app, AppId = appId, Title = title, Body = body, Icon = icon };
        _scene.History.Add(entry);
        _dirty = true;
        if (settings.DoNotDisturb) return;
        if (_scene.FocusQuiet)
        {
            _scene.CountFocusMiss();
            return;
        }
        _scene.PostNotice(new Notice
        {
            App = app,
            AppId = appId,
            Title = title,
            Body = body,
            Icon = icon,
            DurationMs = settings.DurationMs,
            Entry = entry,
            Style = rule?.Effect,
            NoEffect = rule?.NoEffect == true,
        });
    }

    private void ActivateNotice(Notice notice)
    {
        try
        {
            if (notice.SettingsPage is { } page)
            {
                OpenSettings(page);
                return;
            }
            if (!string.IsNullOrEmpty(notice.Url))
            {
                OpenTarget(notice.Url);
                return;
            }
            if (string.IsNullOrEmpty(notice.AppId)) return;
            if (!AppLauncher.Activate(notice.AppId, notice.App)) Log.Warn("notification", $"could not open {notice.AppId}");
        }
        catch (Exception ex)
        {
            Log.Error("notification.click", ex);
        }
    }

    private void ActivateActivity(Orb.Island.Activity activity)
    {
        if (string.IsNullOrEmpty(activity.Url)) return;
        OpenTarget(activity.Url);
    }

    private static void OpenTarget(string target)
    {
        try
        {
            if (File.Exists(target))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{target}\"") { UseShellExecute = true });
            }
            else if (Directory.Exists(target) || Uri.TryCreate(target, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            Log.Error("open", ex);
        }
    }

    private void CalendarTick()
    {
        var c = _settings.Calendar;
        if (!c.Enabled || !c.Alerts) return;
        var now = DateTime.Now;
        foreach (var e in _calendar.Upcoming())
        {
            var lead = e.Start - now;
            if (e.AllDay || lead > TimeSpan.FromMinutes(Math.Max(1, c.AlertMinutes)) || lead < TimeSpan.FromMinutes(-1)) continue;
            var key = $"{e.Start:O}|{e.Title}";
            if (!_alerted.Add(key)) continue;
            if (_alerted.Count > 200) _alerted.Clear();
            var minutes = Math.Max(0, (int)Math.Ceiling(lead.TotalMinutes));
            var body = minutes <= 0 ? L.T("Starting now") : L.F("Starts in {0} min", minutes);
            if (!string.IsNullOrEmpty(e.Location)) body += $" · {e.Location}";
            if (!_settings.Notifications.DoNotDisturb)
            {
                var notice = new Notice { App = L.T("Calendar"), Title = e.Title, Body = body, DurationMs = e.JoinUrl is null ? 7000 : 15000, Color = new OrbColor(1f, 0.62f, 0.04f), Click = () => _scene.OpenPanel(Panel.Calendar, DateTime.UtcNow) };
                if (e.JoinUrl is { } link) notice.Actions.Add((L.T("Join"), () => OpenTarget(link)));
                _scene.PostNotice(notice);
            }
            TriggerEffect("calendar", null);
            _dirty = true;
        }
    }

    private void OnTimerFinished(TimerKind kind)
    {
        if (_settings.Timers.PlaySound) User32.MessageBeep(0x40);
    }

    private static float CornerFor(EffectSettings fx) => fx.CornerMode == EffectCornerMode.Custom ? fx.CornerRadius : 0f;

    private static readonly Vector4[] Spectrum = [new(1f, 0.18f, 0.47f, 1f), new(0.5f, 0.32f, 1f, 1f), new(0.06f, 0.72f, 1f, 1f), new(1f, 0.58f, 0.2f, 1f)];

    private static Vector4[] PaletteFor(OrbColor color)
    {
        var (h, s, v) = color.ToHsv();
        v = Math.Clamp(v, 0.75f, 1f);
        var drift = h is > 0.02f and < 0.2f ? 0.03f : 0.08f;
        Vector4 Shade(float hue, float saturation, float value)
        {
            var c = OrbColor.FromHsv(hue - MathF.Floor(hue), Math.Clamp(saturation, 0f, 1f), value);
            return new Vector4(c.R, c.G, c.B, 1f);
        }
        return [Shade(h, s, v), Shade(h + drift, s * 0.85f, 1f), Shade(h + drift / 4f, s * 0.75f, 1f), Shade(h - 0.07f, s * 0.95f, v)];
    }

    private void TriggerEffect(string eventId, OrbColor? color)
    {
        var fx = _settings.Effects;
        if (eventId == "corners")
        {
            _overlay.ShowFrame(CornerFor(fx));
            _dirty = true;
            return;
        }
        EffectStyle? chosen = null;
        if (eventId.StartsWith("notification:", StringComparison.Ordinal))
        {
            if (Enum.TryParse<EffectStyle>(eventId[13..], true, out var picked) && picked != EffectStyle.Auto) chosen = picked;
            eventId = "notification";
        }
        var style = chosen ?? fx.StyleFor(eventId);
        if (eventId.StartsWith("test:", StringComparison.Ordinal))
        {
            if (Enum.TryParse<EffectStyle>(eventId[5..], true, out var asked) && asked != EffectStyle.Auto) style = asked;
            eventId = "test";
        }
        if (!fx.Enabled || !fx.For(eventId).Enabled) return;
        if (fx.QuietInFullscreen && _scene.HiddenBySystem) return;
        var fallback = new OrbColor(0.04f, 0.52f, 1f);
        var palette = fx.ColorMode switch
        {
            EffectColorMode.Rainbow => Spectrum,
            EffectColorMode.Accent => PaletteFor(_scene.CurrentAccent),
            EffectColorMode.Custom => PaletteFor(OrbColor.Parse(fx.CustomColor, fallback)),
            _ => PaletteFor(color ?? OrbColor.Parse(EffectEvents.Get(eventId)?.Color ?? "#0A84FF", fallback)),
        };
        _overlay.Trigger(new EffectRequest(style, palette, Math.Clamp(fx.Size, 0.5f, 2f), Math.Clamp(fx.Intensity, 0.05f, 1f), fx.Length, Math.Clamp(fx.RippleDepth, 0.05f, 1f), CornerFor(fx)));
        _dirty = true;
    }

    private void OnStats()
    {
        if (_scene.WantsStats) _dirty = true;
        var d = _settings.Downloads;
        if (!d.Enabled || !d.DetectNetworkActivity)
        {
            if (_heavyActive) _scene.RemoveActivity("net:heavy");
            _heavyActive = false;
            _heavySince = default;
            return;
        }
        var now = DateTime.UtcNow;
        var threshold = Math.Max(256, d.NetworkThresholdKBps) * 1024f;
        var down = _stats.DownBytesPerSec;
        if (_trackedDownloads.Count > 0)
        {
            if (_heavyActive)
            {
                _heavyActive = false;
                _scene.RemoveActivity("net:heavy");
            }
            _heavySince = default;
            return;
        }
        if (down >= threshold)
        {
            _calmSince = default;
            if (_heavySince == default) _heavySince = now;
            if (!_heavyActive && (now - _heavySince).TotalSeconds >= 5) _heavyActive = true;
            if (_heavyActive)
            {
                _scene.PostActivity(new ActivityRequest
                {
                    Id = "net:heavy",
                    Source = L.T("Network"),
                    Title = L.T("Downloading"),
                    Subtitle = SystemStats.FormatSpeed(down, _settings.Stats.BitsPerSecond),
                    Icon = "download",
                });
                _dirty = true;
            }
        }
        else if (_heavyActive || _heavySince != default)
        {
            if (_calmSince == default) _calmSince = now;
            if (down < threshold * 0.25f && (now - _calmSince).TotalSeconds >= 6)
            {
                if (_heavyActive) _scene.RemoveActivity("net:heavy");
                _heavyActive = false;
                _heavySince = default;
                _calmSince = default;
                _dirty = true;
            }
        }
    }

    private void OnDownloadProgress(DownloadInfo d)
    {
        _trackedDownloads.Add(d.Id);
        _scene.PostActivity(new ActivityRequest
        {
            Id = "dl:" + d.Id,
            Source = L.T("Downloads"),
            Title = d.Name,
            Subtitle = d.Speed > 1024 ? $"{SystemStats.FormatBytes(d.Bytes)} · {SystemStats.FormatSpeed(d.Speed, _settings.Stats.BitsPerSecond)}" : SystemStats.FormatBytes(d.Bytes),
            Icon = "download",
            Url = _settings.Downloads.OpenOnClick ? d.Folder : null,
        });
        _dirty = true;
    }

    private void OnDownloadCompleted(DownloadInfo d)
    {
        _trackedDownloads.Remove(d.Id);
        _scene.PostActivity(new ActivityRequest
        {
            Id = "dl:" + d.Id,
            Source = L.T("Downloads"),
            Title = L.T("Download complete"),
            Subtitle = d.Name,
            Icon = "download",
            State = "done",
            Url = _settings.Downloads.OpenOnClick ? d.Path : null,
        });
        TriggerEffect("download", null);
        _dirty = true;
    }
}
