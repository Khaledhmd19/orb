using System.Diagnostics;
using Orb.Core;
using Orb.Island;
using Orb.Media;
using Orb.Native;
using Orb.Rendering;
using Orb.Services;

namespace Orb;

internal sealed unsafe partial class OrbApp : IDisposable
{
    private const uint PBT_APMPOWERSTATUSCHANGE = 0x000A;
    private const int VK_CAPITAL = 0x14;

    private readonly UiDispatcher _ui = new();
    private readonly SettingsStore _store = new();
    private readonly IslandWindow _window = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private OrbSettings _settings;
    private Gpu _gpu = null!;
    private CompositionSurface _surface = null!;
    private IslandShader _shader = null!;
    private DrawKit _kit = null!;
    private IslandScene _scene = null!;
    private BackdropCapture? _capture;
    private MediaService _media = null!;
    private AudioService _audio = null!;
    private Visualizer _visualizer = null!;
    private readonly KeyboardHook _hook = new();
    private readonly BrightnessWatcher _brightness = new();
    private readonly BluetoothWatcher _bluetooth = new();
    private readonly LocalApi _api = new();
    private readonly NotificationListener _notifications = new();
    private TrayIcon _tray = null!;
    private readonly ShelfStore _shelf = new();
    private readonly SystemStats _stats = new();
    private readonly CalendarService _calendar = new();
    private readonly HashSet<string> _alerted = [];
    private Timer? _calendarTick;
    private UpdateAgent? _updates;
    private readonly DownloadWatcher _downloads = new();
    private ThumbnailCache _thumbs = null!;
    private ClipboardHistory _clipboard = null!;
    private HotkeyManager _hotkeys = null!;
    private EdgeOverlay _overlay = null!;
    private readonly HashSet<string> _trackedDownloads = [];
    private readonly Dictionary<string, bool> _radios = [];
    private DateTime _heavySince;
    private DateTime _calmSince;
    private bool _heavyActive;
    private double _nextRadioPoll;
    private int _monLeft;
    private int _monTop;
    private RECT _workArea;
    private nint _typedFrom;
    private MediaInfo _nowPlaying = new();
    private LyricsService _lyrics = null!;
    private readonly PrivacyWatcher _privacy = new();
    private readonly WeatherService _weather = new();
    private string _downloadKey = "";
    private bool? _bannerState;
    private bool _notificationsStarted;
    private string _lastForeground = "";
    private nint _monitor;
    private int _windowX;
    private int _windowY;
    private bool _quit;
    private (int X, int Y)? _simulated;
    private bool _dirty = true;
    private bool _snapshotPending;
    private bool _locked;
    private bool _backdropPending;
    private double _lastUpdate;
    private double _lastRender;
    private double _nextCursorPoll;
    private double _nextSystemPoll;
    private bool _onBattery;
    private bool _hasBattery;
    private byte _lastAcStatus = 255;
    private nint _foregroundHook;
    private static OrbApp? s_instance;
    private static readonly bool Diagnostics = Environment.GetEnvironmentVariable("ORB_DIAG") == "1";
    private long _diagLoops;
    private long _diagFrames;
    private readonly long[] _diagReasons = new long[16];
    private double _diagStart;

    public OrbApp()
    {
        _settings = _store.Load();
        L.Apply(_settings.Language);
    }

    public void Run()
    {
        s_instance = this;
        if (!File.Exists(SettingsStore.FilePath))
        {
            try
            {
                _store.Save(_settings);
            }
            catch (Exception ex)
            {
                Log.Error("settings.save", ex);
            }
        }

        _window.Create();
        _ui.Attach(_window.PostWake);
        _gpu = new Gpu();
        _surface = new CompositionSurface(_gpu, _window.Handle, 1, 1);
        _shader = new IslandShader(_gpu);
        _kit = new DrawKit(_gpu);
        _overlay = new EdgeOverlay(_gpu);
        _overlay.Create(_window.Handle);
        _thumbs = new ThumbnailCache(_ui);
        _thumbs.Loaded += _ => _dirty = true;
        _clipboard = new ClipboardHistory(_window.Handle, _ui);
        _hotkeys = new HotkeyManager(_window.Handle);
        _hotkeys.Pressed += id => RunAction(id);
        _api.FailedHotkeys = () => _hotkeys.Failed.ToList();
        if (_shelf.Load()) ClipboardHistory.CleanFiles(_shelf.Items.Select(i => i.Path));
        _lyrics = new LyricsService(_ui);
        _shelf.Changed += () => _dirty = true;
        _media = new MediaService(_ui);
        _audio = new AudioService(_ui);
        _visualizer = new Visualizer();
        _scene = new IslandScene(_kit, _media, _audio, _visualizer)
        {
            OpenSettings = () => OpenSettings(),
            ShowMenu = () => _tray.ShowMenu(),
            BatteryInfo = BatteryInfo,
            CaptureAvailable = BackdropCapture.IsSupported,
            Shelf = _shelf,
            Thumbs = _thumbs,
            Clipboard = _clipboard,
            Stats = _stats,
            Calendar = _calendar,
            SaveQuickLayout = layout =>
            {
                _settings.QuickActions.Layout = layout;
                Persist();
            },
            QuickState = QuickState,
            RunAction = RunAction,
            DragOutRequested = DragOut,
            Weather = _weather,
            Lyrics = _lyrics,
            MuteApp = MuteApp,
            OpenLink = OpenTarget,
            PickKeyDown = () => (User32.GetAsyncKeyState(0x11) & 0x8000) != 0,
            CopyFiles = items => _clipboard.SetFiles(items.Select(i => i.Path).ToList()),
            ZipFiles = ZipFiles,
            ClipToShelf = ClipToShelf,
            Typing = Typing,
            ActivateNotice = ActivateNotice,
            ActivateActivity = ActivateActivity,
            Effect = TriggerEffect,
            TimerFinished = OnTimerFinished,
        };
        var dropTarget = new DropTarget
        {
            Entered = paths =>
            {
                if (Diagnostics) Log.Info($"diag drop enter {paths.Count}");
                return _scene.DropEnter(paths.Count);
            },
            Left = () =>
            {
                _scene.DropLeave();
                _dirty = true;
            },
            Dropped = paths =>
            {
                if (Diagnostics) Log.Info($"diag drop {paths.Count}");
                var added = _shelf.Add(paths, _settings.Shelf.MaxItems);
                _scene.DropFinished(added);
                _dirty = true;
            },
        };
        if (!DragDrop.Register(_window.Handle, dropTarget)) Log.Warn("shelf", "drag and drop registration failed");
        _tray = new TrayIcon(_window)
        {
            ThemeItems = () => ThemePresets.All.Select((t, i) => (TrayIcon.CmdThemeBase + i, t.Name, string.Equals(t.Id, _settings.Appearance.Theme, StringComparison.OrdinalIgnoreCase))).ToList(),
        };
        _tray.Command += OnTrayCommand;

        WireWindow();
        WireServices();
        _locked = Wts.IsSessionLocked();
        _notifications.SetPaused(_locked);
        if (Diagnostics) Log.Info($"diag locked={_locked}");
        ApplySettings(_settings, first: true);
        _window.Show();
        _tray.Add();
        _foregroundHook = User32.SetWinEventHook(User32.EVENT_SYSTEM_FOREGROUND, User32.EVENT_SYSTEM_FOREGROUND, 0, &OnForegroundChanged, 0, 0, User32.WINEVENT_OUTOFCONTEXT | User32.WINEVENT_SKIPOWNPROCESS);

        StartUpdates();
        Log.Info("orb started");
        Loop();
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static void OnForegroundChanged(nint hook, uint evt, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (s_instance is { } app)
        {
            app._nextSystemPoll = 0;
            app._window.BringToTop();
        }
    }

    private void WireWindow()
    {
        _window.MouseMove += (x, y) =>
        {
            _scene.MouseMove(x, y);
            _window.CursorIsHand = _scene.WantsHandCursor;
            _dirty = true;
        };
        _window.MouseLeave += () =>
        {
            if (!_scene.IsDragging) _scene.MouseMove(-1, -1);
            _dirty = true;
        };
        _window.MouseDown += (b, x, y) =>
        {
            _scene.MouseDown(b, x, y);
            _dirty = true;
        };
        _window.MouseUp += (b, x, y) =>
        {
            _scene.MouseUp(b, x, y, DateTime.UtcNow);
            _dirty = true;
        };
        _window.MouseWheel += delta =>
        {
            _scene.Wheel(delta);
            _dirty = true;
        };
        _window.Character += c =>
        {
            _scene.Type(c);
            _dirty = true;
        };
        _window.FocusLost += () =>
        {
            _scene.EndSearch(giveBack: false);
            _dirty = true;
        };
        _window.DisplayChanged += () => _ui.Post(() => Place(force: true));
        _window.Wake += () => _dirty = true;
        _window.SystemMessage += OnSystemMessage;
    }

    private void WireServices()
    {
        _store.Changed += s => _ui.Post(() => ApplySettings(s, first: false));
        _store.Watch();

        _media.Changed += info =>
        {
            _nowPlaying = info;
            _scene.SetMedia(info);
            _lyrics.Request(info);
            _dirty = true;
        };
        _ = _media.StartAsync();

        _audio.VolumeChanged += (volume, muted, showOsd) =>
        {
            if (showOsd && _settings.Osd.ReplaceVolume) _scene.ShowOsd(OsdKind.Volume, volume, muted);
            _dirty = true;
        };
        _audio.MicMuteChanged += muted =>
        {
            if (_settings.Osd.ShowMicMute) _scene.ShowOsd(OsdKind.Mic, 0, muted);
            TriggerEffect("mic", null);
            _dirty = true;
        };
        _audio.DevicesChanged += () => _dirty = true;
        _audio.Start();

        _hook.KeyPressed += key => _ui.Post(() => OnHookKey(key));
        _hook.Start();

        _brightness.Changed += level => _ui.Post(() =>
        {
            if (_settings.Osd.ShowBrightness) _scene.ShowOsd(OsdKind.Brightness, level, false);
            _dirty = true;
        });
        _brightness.Start();

        _bluetooth.ConnectionChanged += (name, connected, battery) => _ui.Post(() =>
        {
            if (!_settings.Osd.ShowBluetooth) return;
            var detail = connected ? battery is { } b ? $"{b}%" : L.T("Connected") : L.T("Disconnected");
            _scene.ShowOsd(OsdKind.Bluetooth, (battery ?? 0) / 100f, connected, name, detail);
            if (connected) TriggerEffect("bluetooth", null);
            _dirty = true;
        });
        _bluetooth.Start();

        _api.ActivityPosted += req => _ui.Post(() =>
        {
            if (_settings.LiveActivities.Enabled) _scene.PostActivity(req);
            _dirty = true;
        });
        _api.ActivityRemoved += id => _ui.Post(() =>
        {
            _scene.RemoveActivity(id);
            _dirty = true;
        });
        _api.NotifyPosted += req => _ui.Post(() =>
        {
            var entry = new NoticeEntry { App = req.App ?? "Orb", Title = req.Title, Body = req.Body ?? "", Url = req.Url };
            _scene.History.Add(entry);
            _scene.PostNotice(new Notice
            {
                Entry = entry,
                App = entry.App,
                Title = entry.Title,
                Body = entry.Body,
                Color = req.Color is null ? null : OrbColor.Parse(req.Color),
                Url = req.Url,
                DurationMs = req.DurationMs ?? _settings.Notifications.DurationMs,
            });
            _dirty = true;
        });
        _api.PreviewRequested += kind => _ui.Post(() =>
        {
            if (Diagnostics && kind == "snapshot")
            {
                _snapshotPending = true;
                if (_overlay.Active) _overlay.SnapshotPath = Path.Combine(SettingsStore.Directory, "overlay.png");
            }
            else if (Diagnostics && kind.StartsWith("diag:")) Simulate(kind[5..]);
            else _scene.Preview(kind);
            _dirty = true;
        });
        _api.QuitRequested += () => _ui.Post(() => _quit = true);

        _lyrics.Changed += () => _dirty = true;
        _weather.Changed += () => _ui.Post(() => _dirty = true);
        _privacy.Changed += use => _ui.Post(() =>
        {
            _scene.Privacy = use;
            _dirty = true;
        });
        _calendar.Changed += () => _ui.Post(() => _dirty = true);
        _calendarTick = new Timer(_ => _ui.Post(CalendarTick), null, 15000, 20000);
        _stats.Updated += () =>
        {
            if (_scene.WantsStats || _heavyActive || _settings.Downloads is { Enabled: true, DetectNetworkActivity: true }) _ui.Post(OnStats);
        };
        _stats.Start();

        _downloads.Progress += d => _ui.Post(() => OnDownloadProgress(d));
        _downloads.Completed += d => _ui.Post(() => OnDownloadCompleted(d));
        _downloads.Cancelled += id => _ui.Post(() =>
        {
            _trackedDownloads.Remove(id);
            _scene.RemoveActivity("dl:" + id);
            _dirty = true;
        });

        _notifications.Received += n => _ui.Post(() =>
        {
            if (!_settings.Notifications.Enabled) return;
            if (_bannerState == true && !string.IsNullOrEmpty(n.AppId)) BannerSuppressor.Suppress(n.AppId);
            Log.Info($"notification from {n.App} ({n.AppId})");
            ReceiveNotification(n.App, n.AppId, n.Title, n.Body, n.Icon);
        });

        ReadPower(initial: true);
    }

    private void OnHookKey(HookKey key)
    {
        var step = Math.Max(1, _settings.Osd.VolumeStep) / 100f;
        switch (key)
        {
            case HookKey.VolumeUp:
                _audio.StepVolume(step);
                break;
            case HookKey.VolumeDown:
                _audio.StepVolume(-step);
                break;
            case HookKey.VolumeMute:
                _audio.ToggleMute();
                break;
            case HookKey.CapsLock:
                if (_settings.Osd.ShowCapsLock)
                {
                    var on = (User32.GetKeyState(VK_CAPITAL) & 1) != 0;
                    _scene.ShowOsd(OsdKind.CapsLock, 0, on);
                }
                break;
        }
        _dirty = true;
    }

    private void OnSystemMessage(uint msg, nint wParam, nint lParam)
    {
        if (msg == WMX.HOTKEY)
        {
            _hotkeys.Handle(wParam);
        }
        else if (msg == WMX.CLIPBOARDUPDATE)
        {
            var before = _clipboard.Version;
            _clipboard.OnUpdate();
            if (_clipboard.Version != before) TriggerEffect("clipboard", null);
        }
        else if (msg == WM.POWERBROADCAST && wParam == PBT_APMPOWERSTATUSCHANGE)
        {
            ReadPower(initial: false);
        }
        else if (msg == WM.SETTINGCHANGE)
        {
            if (Diagnostics) Log.Info("diag settingchange");
            _ui.Post(_scene.RefreshAccent);
        }
        else if (msg == WM.WTSSESSION_CHANGE && wParam is Wts.SESSION_LOCK or Wts.SESSION_UNLOCK)
        {
            _locked = wParam == Wts.SESSION_LOCK;
            _notifications.SetPaused(_locked);
            if (Diagnostics) Log.Info($"diag locked={_locked}");
            _ui.Post(UpdateCapture);
        }
        _dirty = true;
    }

    private void ReadPower(bool initial)
    {
        if (!Kernel32.GetSystemPowerStatus(out var status)) return;
        _hasBattery = status.BatteryFlag != 128 && status.BatteryFlag != 255;
        _onBattery = status.ACLineStatus == 0;
        _scene.BatterySaver = _onBattery;
        var changed = _lastAcStatus != 255 && status.ACLineStatus != _lastAcStatus;
        _lastAcStatus = status.ACLineStatus;
        if (!initial && changed && _hasBattery && _settings.Osd.ShowBattery)
        {
            var pct = status.BatteryLifePercent <= 100 ? status.BatteryLifePercent : 0;
            var charging = status.ACLineStatus == 1;
            _scene.ShowOsd(OsdKind.Battery, pct / 100f, charging, L.T(charging ? "Charging" : "On Battery"), $"{pct}%");
            TriggerEffect("power", null);
        }
    }

    private (int Percent, bool Charging, bool HasBattery) BatteryInfo()
    {
        if (!Kernel32.GetSystemPowerStatus(out var status)) return (0, false, false);
        var has = status.BatteryFlag != 128 && status.BatteryFlag != 255;
        var pct = status.BatteryLifePercent <= 100 ? status.BatteryLifePercent : 0;
        return (pct, status.ACLineStatus == 1 && has, has);
    }

    private void ApplySettings(OrbSettings settings, bool first)
    {
        _settings = settings;
        L.Apply(settings.Language);
        Place(force: true);
        _hook.InterceptVolume = settings.Osd.ReplaceVolume;
        _media.SetHiddenSources(settings.Media.HiddenSources);
        _media.ConfigureVlc(settings.Media.Enabled && settings.Media.VlcEnabled && !string.IsNullOrEmpty(settings.Media.VlcPassword), settings.Media.VlcPort, settings.Media.VlcPassword);
        if (settings.LiveActivities.Enabled) _api.Start(settings.LiveActivities.Port);
        else _api.Stop();
        if (!SettingsStore.IsSandbox) StartupRegistration.Apply(settings.Behavior.StartWithWindows);
        if (settings.Notifications.Enabled && !_notificationsStarted)
        {
            _notificationsStarted = true;
            _ = _notifications.StartAsync();
        }
        _clipboard.Configure(settings.Clipboard);
        _calendar.Configure(settings.Calendar);
        _privacy.Configure(settings.Behavior.ShowPrivacyDots);
        _weather.Configure(settings.Weather);
        _lyrics.Enabled = settings.Media.Enabled && settings.Media.Lyrics;
        _lyrics.Request(_nowPlaying);
        _hotkeys.Apply(settings.Hotkeys);
        var downloadKey = $"{settings.Downloads.Enabled}|{settings.Downloads.WatchTelegram}|{string.Join(';', settings.Downloads.Folders)}";
        if (downloadKey != _downloadKey)
        {
            _downloadKey = downloadKey;
            _downloads.Configure(settings.Downloads.Enabled, settings.Downloads.WatchTelegram, settings.Downloads.Folders);
        }
        var banners = !SettingsStore.IsSandbox && settings.Notifications.Enabled && settings.Notifications.SuppressWindowsBanners;
        if (_bannerState != banners && !SettingsStore.IsSandbox)
        {
            _bannerState = banners;
            BannerSuppressor.Apply(banners);
        }
        Kernel32X.SetThreadExecutionState(Kernel32X.ES_CONTINUOUS | (settings.QuickActions.KeepAwake ? Kernel32X.ES_SYSTEM_REQUIRED | Kernel32X.ES_DISPLAY_REQUIRED : 0));
        _dirty = true;
    }

    private nint PickMonitor()
    {
        var b = _settings.Behavior;
        switch (b.Monitor)
        {
            case MonitorMode.FollowCursor:
                User32.GetCursorPos(out var pt);
                return User32.MonitorFromPoint(pt, User32.MONITOR_DEFAULTTONEAREST);
            case MonitorMode.Specific when !string.IsNullOrEmpty(b.MonitorDevice):
                var found = MonitorList.Find(b.MonitorDevice);
                if (found != 0) return found;
                break;
        }
        return User32.MonitorFromPoint(default, User32.MONITOR_DEFAULTTOPRIMARY);
    }

    private float CurrentDpiScale()
    {
        if (_monitor != 0 && ShCore.GetDpiForMonitor(_monitor, ShCore.MDT_EFFECTIVE_DPI, out var dx, out _) == 0) return dx / 96f;
        return 1f;
    }

    private void Place(bool force)
    {
        var monitor = PickMonitor();
        if (!force && monitor == _monitor) return;
        _monitor = monitor;
        MONITORINFOEXW info = default;
        info.cbSize = (uint)sizeof(MONITORINFOEXW);
        if (!User32.GetMonitorInfo(monitor, &info)) return;
        _scene.ApplySettings(_settings, CurrentDpiScale());
        var w = (int)_scene.CanvasWidth;
        var h = (int)_scene.CanvasHeight;
        var m = info.rcMonitor;
        var area = info.rcWork;
        var placement = _settings.Behavior;
        var shift = (int)(placement.HorizontalOffset * CurrentDpiScale());
        var roomX = Math.Max(0, (m.Width - w) / 2);
        var roomY = Math.Max(0, (area.Height - h) / 2);
        _windowX = placement.Placement switch
        {
            IslandPlacement.TopLeft or IslandPlacement.BottomLeft => m.Left,
            IslandPlacement.TopRight or IslandPlacement.BottomRight => m.Right - w,
            IslandPlacement.Left => area.Left,
            IslandPlacement.Right => area.Right - w,
            _ => m.Left + (m.Width - w) / 2 + Math.Clamp(shift, -roomX, roomX),
        };
        _windowY = placement.IsSide
            ? area.Top + (area.Height - h) / 2 + Math.Clamp((int)(placement.VerticalOffset * CurrentDpiScale()), -roomY, roomY)
            : placement.IsBottom ? area.Bottom + (int)_scene.BottomPad - h : m.Top;
        _workArea = area;
        _window.SetBounds(_windowX, _windowY, w, h);
        _surface.Resize(w, h);
        _overlay.SetMonitor(m.Left, m.Top, m.Width, m.Height, CurrentDpiScale());
        _monLeft = m.Left;
        _monTop = m.Top;
        UpdateCapture();
        _dirty = true;
    }

    private void UpdateCapture()
    {
        var glass = _scene.ResolveGlass();
        _window.SetExcludedFromCapture(glass);
        if (!glass || _locked)
        {
            if (_capture is not null)
            {
                _capture.Dispose();
                _capture = null;
            }
            return;
        }
        _capture ??= new BackdropCapture(_gpu, () => _window.PostNudge());
        MONITORINFOEXW info = default;
        info.cbSize = (uint)sizeof(MONITORINFOEXW);
        User32.GetMonitorInfo(_monitor, &info);
        _capture.SetRegion(_windowX - info.rcMonitor.Left, _windowY - info.rcMonitor.Top, _surface.Width, _surface.Height);
        _capture.Start(_monitor);
        if (!_capture.IsRunning)
        {
            _scene.CaptureAvailable = false;
            _window.SetExcludedFromCapture(false);
        }
    }

    private void OnTrayCommand(int cmd)
    {
        switch (cmd)
        {
            case TrayIcon.CmdSettings:
                OpenSettings();
                break;
            case TrayIcon.CmdUpdate:
                OpenSettings("updates");
                break;
            case TrayIcon.CmdPause:
                _scene.Paused = !_scene.Paused;
                _tray.Paused = _scene.Paused;
                break;
            case TrayIcon.CmdQuit:
                _quit = true;
                break;
            case TrayIcon.CmdQuick:
                _scene.OpenPanel(Panel.Quick, DateTime.UtcNow);
                break;
            case TrayIcon.CmdShelf:
                _scene.OpenPanel(Panel.Shelf, DateTime.UtcNow);
                break;
            case TrayIcon.CmdClipboard:
                _scene.OpenPanel(Panel.Clipboard, DateTime.UtcNow);
                break;
            case TrayIcon.CmdCalendar:
                _scene.OpenPanel(Panel.Calendar, DateTime.UtcNow);
                break;
            case TrayIcon.CmdNotices:
                _scene.OpenPanel(Panel.Notices, DateTime.UtcNow);
                break;
            case TrayIcon.CmdMixer:
                _scene.OpenPanel(Panel.Mixer, DateTime.UtcNow);
                break;
            case TrayIcon.CmdTimer:
                _scene.OpenPanel(Panel.Timer, DateTime.UtcNow);
                break;
            case >= TrayIcon.CmdThemeBase when cmd - TrayIcon.CmdThemeBase < ThemePresets.All.Count:
                _settings.Appearance.Theme = ThemePresets.All[cmd - TrayIcon.CmdThemeBase].Id;
                _store.Save(_settings);
                ApplySettings(_settings, first: false);
                break;
        }
        _dirty = true;
    }

    private void StartUpdates()
    {
        _updates = new UpdateAgent(() => _settings.Updates.Mode, () => UserPresence.IsAway() && !_scene.Timer.Active, UserPresence.IsPresent);
        _tray.PendingUpdate = () => _updates.PendingVersion;
        _updates.Available += version => _ui.Post(() => NotifyUpdate(L.F("Orb {0} is available", version), L.T("Click to see what's new and update")));
        _updates.Updated += version => _ui.Post(() => NotifyUpdate(L.F("Orb was updated to {0}", version), L.T("See what changed")));
        _updates.Report += (message, error) =>
        {
            if (error is null) Log.Info($"update {message}");
            else Log.Error("update", error);
        };
        _updates.Start();
    }

    private void NotifyUpdate(string title, string body)
    {
        _scene.PostNotice(new Notice { App = "Orb", Title = title, Body = body, SettingsPage = "updates", DurationMs = 9000 });
        _dirty = true;
    }

    private void OpenSettings(string? page = null)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, OrbApi.SettingsExe),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Orb.Settings", "bin", "Debug", "net10.0-windows", OrbApi.SettingsExe)),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Orb.Settings", "bin", "Release", "net10.0-windows", OrbApi.SettingsExe)),
        };
        var exe = candidates.FirstOrDefault(File.Exists);
        if (exe is null)
        {
            Log.Warn("settings", "Orb.Settings.exe not found");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(exe, page is null ? "" : $"--page {page}") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("settings.open", ex);
        }
    }

    private bool WorkAreaMoved()
    {
        MONITORINFOEXW info = default;
        info.cbSize = (uint)sizeof(MONITORINFOEXW);
        if (!User32.GetMonitorInfo(_monitor, &info)) return false;
        var area = info.rcWork;
        return area.Left != _workArea.Left || area.Top != _workArea.Top || area.Right != _workArea.Right || area.Bottom != _workArea.Bottom;
    }

    private void PollSystem(double now)
    {
        if (now < _nextSystemPoll) return;
        _nextSystemPoll = now + 1.0;
        _stats.GpuWanted = !_locked && _scene.WantsGpu;
        if (_settings.Behavior.Monitor == MonitorMode.FollowCursor) Place(force: false);
        if ((_settings.Behavior.IsSide || _settings.Behavior.IsBottom) && WorkAreaMoved()) Place(force: true);
        var fullscreen = _settings.Behavior.HideInFullscreen && FullscreenDetector.IsFullscreenOn(_monitor, _window.Handle);
        var maximized = !_settings.Behavior.IsSide && !_settings.Behavior.IsBottom && FullscreenDetector.IsMaximizedOn(_monitor);
        var hideApps = _settings.Behavior.HideWhenForeground;
        var appHidden = false;
        if (hideApps.Count > 0)
        {
            User32.GetWindowThreadProcessId(User32.GetForegroundWindow(), out var pid);
            _lastForeground = Kernel32X.ProcessName(pid) ?? "";
            appHidden = hideApps.Any(a => string.Equals(a.Replace(".exe", "", StringComparison.OrdinalIgnoreCase).Trim(), _lastForeground, StringComparison.OrdinalIgnoreCase));
        }
        _scene.SetSystemState(fullscreen || appHidden, maximized);
        if (_scene.ActivePanel == Panel.Quick && now >= _nextRadioPoll)
        {
            _nextRadioPoll = now + 4;
            RefreshRadios();
        }
        var glass = _scene.ResolveGlass();
        if (glass != (_capture is not null)) UpdateCapture();
    }

    private void PollCursor(double now)
    {
        if (now < _nextCursorPoll) return;
        User32.GetCursorPos(out var pt);
        if (_simulated is { } sim) pt = new POINT { X = sim.X + _windowX, Y = sim.Y + _windowY };
        var lx = pt.X - _windowX;
        var ly = pt.Y - _windowY;
        var inCanvas = lx >= -40 && ly >= -40 && lx <= _surface.Width + 40 && ly <= _surface.Height + 40;
        _nextCursorPoll = now + (inCanvas ? 0.016 : 0.06);
        var buttonDown = (User32.GetAsyncKeyState(0x01) & 0x8000) != 0;
        if (!buttonDown && !inCanvas && !Diagnostics && _scene.QuickGesturing) _scene.MouseUp(MouseButton.Left, 0, 0, DateTime.UtcNow);
        var inside = _scene.HitTest(lx, ly, buttonDown ? 26f : 0f);
        var zone = !inside && _scene.HoverZone(lx, ly);
        var hovered = inside || zone || _scene.IsDragging;
        _window.ClickThrough = !(inside || _scene.IsDragging);
        if (inside && !_scene.IsDragging)
        {
            _scene.TrackCursor(lx, ly);
            _window.CursorIsHand = _scene.WantsHandCursor;
        }
        _scene.SetHovered(hovered, DateTime.UtcNow);
        if (!inside && !_scene.IsDragging) _scene.MouseMove(-1, -1);
    }

    private void Simulate(string command)
    {
        var parts = command.Split(':', ',');
        var now = DateTime.UtcNow;
        switch (parts[0])
        {
            case "move":
                _simulated = (int.Parse(parts[1]), int.Parse(parts[2]));
                _nextCursorPoll = 0;
                PollCursor(_clock.Elapsed.TotalSeconds);
                _scene.MouseMove(_simulated.Value.X, _simulated.Value.Y);
                break;
            case "down" when _simulated is { } p:
                _scene.MouseDown(MouseButton.Left, p.X, p.Y);
                break;
            case "up" when _simulated is { } p:
                _scene.MouseUp(MouseButton.Left, p.X, p.Y, now);
                break;
            case "wheel":
                _scene.Wheel(int.Parse(parts[1]));
                break;
            case "action":
                RunAction(parts[1]);
                break;
            case "notify":
                ReceiveNotification(parts[1], "", parts[2], parts[3], null);
                break;
            case "type":
                foreach (var c in parts[1]) _scene.Type(c);
                break;
            case "lyrics":
                _lyrics.Enabled = true;
                _lyrics.Store(_scene.CurrentMedia.TrackKey, LyricsService.Parse(File.ReadAllText(Path.Combine(SettingsStore.Directory, "lyrics.lrc"))));
                break;
            case "privacy":
                _scene.Privacy = new PrivacyUse(parts[1].Length > 0 ? [parts[1]] : [], parts[2].Length > 0 ? [parts[2]] : []);
                break;
        }
        Log.Info($"diag {command} view={_scene.DebugState}");
    }

    private void Loop()
    {
        var handle = _surface.FrameWaitHandle;
        while (!_quit)
        {
            while (User32.PeekMessage(out var msg, 0, 0, 0, User32.PM_REMOVE))
            {
                if (msg.message == WM.QUIT)
                {
                    _quit = true;
                    break;
                }
                User32.TranslateMessage(msg);
                User32.DispatchMessage(msg);
            }
            if (_quit) break;
            _ui.Drain();

            var now = _clock.Elapsed.TotalSeconds;
            PollCursor(now);
            PollSystem(now);

            var dt = (float)Math.Clamp(now - _lastUpdate, 0, 0.1);
            _lastUpdate = now;
            var utc = DateTime.UtcNow;
            var animating = _scene.Update(dt, utc) || _overlay.Active;
            SyncVisualizer();

            if (_capture is not null)
            {
                _capture.Focus = _scene.GlassBounds;
                if (_capture.TryUpdate()) _backdropPending = true;
            }
            var backdrop = _backdropPending && now - _lastRender >= 1.0 / 30.0;
            var ambient = !_locked && (_scene.NeedsAmbientFrames(utc) || _backdropPending);
            var ambientDue = ambient && now - _lastRender >= 1.0 / 30.0;
            var needFrame = !_locked && (animating || _dirty || backdrop || ambientDue);
            if (Diagnostics)
            {
                _diagLoops++;
                if (needFrame) _diagReasons[(animating ? 1 : 0) | (_dirty ? 2 : 0) | (backdrop ? 4 : 0) | (ambientDue ? 8 : 0)]++;
                if (now - _diagStart >= 5)
                {
                    Log.Info($"diag loops={_diagLoops} frames={_diagFrames} reasons=[{string.Join(",", _diagReasons.Select((c, i) => c > 0 ? $"{i}:{c}" : null).Where(x => x is not null))}]");
                    _diagLoops = 0;
                    _diagFrames = 0;
                    Array.Clear(_diagReasons);
                    _diagStart = now;
                }
            }

            if (needFrame)
            {
                var wait = User32.MsgWaitForMultipleObjectsEx(1, &handle, 100, User32.QS_ALLINPUT, User32.MWMO_INPUTAVAILABLE);
                if (wait == 0)
                {
                    var started = Stopwatch.GetTimestamp();
                    RenderFrame((float)Math.Clamp(_clock.Elapsed.TotalSeconds - _lastRender, 0, 0.1));
                    if (_overlay.Active) RenderOverlay();
                    _scene.FrameCpuMs = (float)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    _diagFrames++;
                    _lastRender = _clock.Elapsed.TotalSeconds;
                    _dirty = false;
                    _backdropPending = false;
                }
                continue;
            }

            var timeout = ambient ? Math.Max(1, (int)((1.0 / 30.0 - (now - _lastRender)) * 1000)) : 250;
            timeout = Math.Min(timeout, Math.Max(1, (int)((_nextCursorPoll - now) * 1000)));
            timeout = Math.Min(timeout, Math.Max(1, (int)((_nextSystemPoll - now) * 1000)));
            if (_scene.NextWake(utc) is { } wake) timeout = Math.Min(timeout, Math.Max(1, (int)wake.TotalMilliseconds + 1));
            User32.MsgWaitForMultipleObjectsEx(0, null, (uint)timeout, User32.QS_ALLINPUT, User32.MWMO_INPUTAVAILABLE);
        }
    }

    private void RenderOverlay()
    {
        try
        {
            var island = _scene.IslandShape;
            island.Offset(_windowX, _windowY);
            _overlay.Island = island;
            _overlay.Render();
        }
        catch (Exception ex)
        {
            Log.Error("overlay", ex);
        }
    }

    private void SyncVisualizer()
    {
        var want = _scene.WantsVisualizer && !_locked;
        if (want && !_visualizer.IsRunning) _visualizer.Start();
        else if (!want && _visualizer.IsRunning && !_visualizer.IsAnimating) _visualizer.Stop();
    }

    private void RenderFrame(float dt)
    {
        try
        {
            var uniforms = _scene.BuildUniforms(_capture?.RegionWidth ?? 1, _capture?.RegionHeight ?? 1);
            _shader.Draw(_surface.RenderTargetView, _surface.Width, _surface.Height, uniforms, _scene.GlassActive ? _capture?.View : null);
            var dc = _gpu.D2D;
            dc.Target = _surface.TargetBitmap;
            dc.BeginDraw();
            _scene.DrawContent(dt);
            dc.EndDraw().CheckError();
            dc.Target = null;
            if (_snapshotPending)
            {
                _snapshotPending = false;
                var path = Path.Combine(SettingsStore.Directory, "snapshot.png");
                Snapshot.Save(_gpu, _surface.BackBuffer, _scene.GlassActive ? _capture?.Texture : null, path);
                Log.Info($"diag snapshot {path}");
            }
            _surface.Present();
        }
        catch (Exception ex)
        {
            Log.Error("render", ex);
            if (_gpu.IsLost) Restart();
        }
    }

    private void Restart()
    {
        Log.Warn("render", "device lost, restarting");
        if (Environment.ProcessPath is { } exe)
        {
            Process.Start(new ProcessStartInfo(exe, "--restarted") { UseShellExecute = false });
        }
        _quit = true;
    }

    public void Dispose()
    {
        if (_foregroundHook != 0) User32.UnhookWinEvent(_foregroundHook);
        _hotkeys?.Clear();
        _clipboard?.Shutdown();
        DragDrop.Revoke(_window.Handle);
        _downloads.Dispose();
        _calendarTick?.Dispose();
        _updates?.Dispose();
        _calendar.Dispose();
        _privacy.Dispose();
        _weather.Dispose();
        _stats.Dispose();
        _overlay?.Dispose();
        if (_bannerState == true) BannerSuppressor.Restore();
        Kernel32X.SetThreadExecutionState(Kernel32X.ES_CONTINUOUS);
        _tray?.Dispose();
        _api.Dispose();
        _notifications.Dispose();
        _hook.Dispose();
        _brightness.Dispose();
        _bluetooth.Dispose();
        _visualizer?.Dispose();
        _audio?.Dispose();
        _media?.Dispose();
        _store.Dispose();
        _capture?.Dispose();
        _scene?.Dispose();
        _kit?.Dispose();
        _shader?.Dispose();
        _surface?.Dispose();
        _window.Dispose();
        _gpu?.Dispose();
        s_instance = null;
    }
}
