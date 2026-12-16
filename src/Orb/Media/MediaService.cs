using Windows.Media;
using Windows.Media.Control;
using SessionManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Orb.Media;

internal sealed class MediaService : IDisposable
{
    private readonly UiDispatcher _ui;
    private readonly object _gate = new();
    private readonly HashSet<Session> _hooked = [];
    private readonly VlcClient _vlc = new();
    private SessionManager? _manager;
    private Timer? _refresh;
    private string? _pinnedSessionId;
    private string _artKey = "";
    private byte[]? _art;
    private int _artVersion;
    private byte[]? _publishedArt;
    private HashSet<string> _hidden = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public MediaService(UiDispatcher ui)
    {
        _ui = ui;
        _refresh = new Timer(_ => _ = RefreshAsync(), null, Timeout.Infinite, Timeout.Infinite);
        _vlc.Changed += () => Schedule(0);
    }

    public MediaInfo Current { get; private set; } = new();

    public event Action<MediaInfo>? Changed;

    public async Task StartAsync()
    {
        try
        {
            _manager = await SessionManager.RequestAsync();
            _manager.SessionsChanged += (_, _) => { HookSessions(); Schedule(); };
            _manager.CurrentSessionChanged += (_, _) => Schedule();
            HookSessions();
            Schedule(0);
        }
        catch (Exception ex)
        {
            Log.Error("media.start", ex);
        }
    }

    public void SetHiddenSources(IEnumerable<string> sources)
    {
        _hidden = new HashSet<string>(sources, StringComparer.OrdinalIgnoreCase);
        Schedule();
    }

    public void ConfigureVlc(bool enabled, int port, string password) => _vlc.Configure(enabled, port, password);

    private bool IsVlc => Current.AppId == VlcClient.AppId;

    private void HookSessions()
    {
        if (_manager is null) return;
        lock (_gate)
        {
            foreach (var s in _manager.GetSessions())
            {
                if (!_hooked.Add(s)) continue;
                s.MediaPropertiesChanged += (_, _) => Schedule();
                s.PlaybackInfoChanged += (_, _) => Schedule();
                s.TimelinePropertiesChanged += (_, _) => Schedule(150);
            }
        }
    }

    private void Schedule(int delayMs = 60)
    {
        if (_disposed) return;
        _refresh?.Change(delayMs, Timeout.Infinite);
    }

    private Session? PickSession(IReadOnlyList<Session> sessions)
    {
        var visible = sessions.Where(s => !IsHidden(s.SourceAppUserModelId)).ToList();
        if (visible.Count == 0) return null;
        if (_pinnedSessionId is not null && _pinnedSessionId != VlcClient.AppId)
        {
            var pinned = visible.FirstOrDefault(s => s.SourceAppUserModelId == _pinnedSessionId);
            if (pinned is not null) return pinned;
            _pinnedSessionId = null;
        }
        var current = _manager?.GetCurrentSession();
        if (current is not null && visible.Contains(current) && IsPlaying(current)) return current;
        var playing = visible.FirstOrDefault(IsPlaying);
        if (playing is not null) return playing;
        if (current is not null && visible.Contains(current)) return current;
        return visible[0];
    }

    private bool IsHidden(string appId) =>
        _hidden.Count > 0 && (_hidden.Contains(appId) || _hidden.Contains(FriendlyName(appId)));

    private static bool IsPlaying(Session s)
    {
        try
        {
            return s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private Session? CurrentSession()
    {
        if (_manager is null) return null;
        try
        {
            return PickSession(_manager.GetSessions());
        }
        catch (Exception)
        {
            return null;
        }
    }

    private async Task RefreshAsync()
    {
        if (_disposed) return;
        try
        {
            var (smtc, count, hasVlc) = await ReadSmtcAsync();
            var vlc = hasVlc || IsHidden(VlcClient.AppId) ? null : _vlc.Current;
            if (vlc is null && _pinnedSessionId == VlcClient.AppId) _pinnedSessionId = null;
            var chosen = Choose(smtc, vlc) ?? new MediaInfo();
            if (!ReferenceEquals(chosen.Art, _publishedArt))
            {
                _publishedArt = chosen.Art;
                _artVersion++;
            }
            Publish(chosen with { ArtVersion = _artVersion, SessionCount = count + (vlc is null ? 0 : 1) });
        }
        catch (Exception ex)
        {
            Log.Error("media.refresh", ex);
        }
    }

    private MediaInfo? Choose(MediaInfo? smtc, MediaInfo? vlc)
    {
        if (vlc is null) return smtc;
        if (smtc is null || _pinnedSessionId == VlcClient.AppId) return vlc;
        if (_pinnedSessionId == smtc.SessionId) return smtc;
        return vlc.IsPlaying && !smtc.IsPlaying ? vlc : smtc;
    }

    private async Task<(MediaInfo? Info, int Count, bool HasVlc)> ReadSmtcAsync()
    {
        if (_manager is null) return (null, 0, false);
        HookSessions();
        var sessions = _manager.GetSessions();
        var count = sessions.Count(s => !IsHidden(s.SourceAppUserModelId));
        var hasVlc = sessions.Any(s => FriendlyName(s.SourceAppUserModelId) == "VLC");
        var session = PickSession(sessions);
        if (session is null) return (null, count, hasVlc);

        var props = await session.TryGetMediaPropertiesAsync();
        var playback = session.GetPlaybackInfo();
        var timeline = session.GetTimelineProperties();
        var controls = playback?.Controls;
        var title = props?.Title ?? "";
        var artist = props?.Artist ?? "";
        if (string.IsNullOrEmpty(artist)) artist = props?.AlbumArtist ?? "";

        var artKey = $"{session.SourceAppUserModelId}|{title}|{artist}|{props?.Thumbnail is not null}";
        if (artKey != _artKey || (_art is null && props?.Thumbnail is not null))
        {
            var bytes = await ReadThumbnailAsync(props);
            if (bytes is not null || artKey != _artKey) _art = bytes;
            _artKey = artKey;
        }

        var duration = timeline is null ? TimeSpan.Zero : timeline.EndTime - timeline.StartTime;
        var position = timeline is null ? TimeSpan.Zero : timeline.Position - timeline.StartTime;
        var sampled = timeline?.LastUpdatedTime.UtcDateTime ?? DateTime.UtcNow;
        if (sampled.Year < 2000 || sampled > DateTime.UtcNow.AddSeconds(5)) sampled = DateTime.UtcNow;

        var info = new MediaInfo
        {
            SessionId = session.SourceAppUserModelId,
            AppId = session.SourceAppUserModelId,
            AppName = FriendlyName(session.SourceAppUserModelId),
            Title = title,
            Artist = artist,
            Album = props?.AlbumTitle ?? "",
            IsPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
            Duration = duration < TimeSpan.Zero ? TimeSpan.Zero : duration,
            Position = position < TimeSpan.Zero ? TimeSpan.Zero : position,
            PositionSampledUtc = sampled,
            CanPrevious = controls?.IsPreviousEnabled ?? false,
            CanNext = controls?.IsNextEnabled ?? false,
            CanSeek = (controls?.IsPlaybackPositionEnabled ?? false) && duration > TimeSpan.Zero,
            CanShuffle = controls?.IsShuffleEnabled ?? false,
            CanRepeat = controls?.IsRepeatEnabled ?? false,
            Shuffle = playback?.IsShuffleActive,
            Repeat = playback?.AutoRepeatMode switch
            {
                MediaPlaybackAutoRepeatMode.List => 1,
                MediaPlaybackAutoRepeatMode.Track => 2,
                _ => 0,
            },
            Art = _art,
        };
        return (info, count, hasVlc);
    }

    private static async Task<byte[]?> ReadThumbnailAsync(GlobalSystemMediaTransportControlsSessionMediaProperties? props)
    {
        if (props?.Thumbnail is null) return null;
        try
        {
            using var stream = await props.Thumbnail.OpenReadAsync();
            using var managed = stream.AsStreamForRead();
            using var ms = new MemoryStream();
            await managed.CopyToAsync(ms);
            return ms.Length > 0 ? ms.ToArray() : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void Publish(MediaInfo info)
    {
        _ui.Post(() =>
        {
            Current = info;
            Changed?.Invoke(info);
        });
    }

    public void PlayPause()
    {
        if (IsVlc) _vlc.PlayPause();
        else Run(s => s.TryTogglePlayPauseAsync().AsTask());
    }

    public void Next()
    {
        if (IsVlc) _vlc.Next();
        else Run(s => s.TrySkipNextAsync().AsTask());
    }

    public void Previous()
    {
        if (IsVlc) _vlc.Previous();
        else Run(s => s.TrySkipPreviousAsync().AsTask());
    }

    public void Seek(TimeSpan position)
    {
        if (IsVlc) _vlc.Seek(position);
        else Run(s => s.TryChangePlaybackPositionAsync(position.Ticks).AsTask());
    }

    public void ToggleShuffle()
    {
        if (IsVlc) _vlc.ToggleShuffle();
        else Run(s => s.TryChangeShuffleActiveAsync(!(Current.Shuffle ?? false)).AsTask());
    }

    public void CycleRepeat()
    {
        if (IsVlc)
        {
            _vlc.CycleRepeat();
            return;
        }
        var next = Current.Repeat switch
        {
            0 => MediaPlaybackAutoRepeatMode.List,
            1 => MediaPlaybackAutoRepeatMode.Track,
            _ => MediaPlaybackAutoRepeatMode.None,
        };
        Run(s => s.TryChangeAutoRepeatModeAsync(next).AsTask());
    }

    public void CycleSource()
    {
        var ids = _manager?.GetSessions().Select(s => s.SourceAppUserModelId).Where(id => !IsHidden(id)).ToList() ?? [];
        if (_vlc.Current is not null && !IsHidden(VlcClient.AppId) && !ids.Any(id => FriendlyName(id) == "VLC")) ids.Add(VlcClient.AppId);
        if (ids.Count < 2) return;
        var index = ids.IndexOf(Current.SessionId);
        _pinnedSessionId = ids[(index + 1) % ids.Count];
        Schedule(0);
    }

    private void Run(Func<Session, Task> action)
    {
        var session = CurrentSession();
        if (session is null) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await action(session);
            }
            catch (Exception ex)
            {
                Log.Error("media.control", ex);
            }
            Schedule(120);
        });
    }

    public static string FriendlyName(string appId)
    {
        if (string.IsNullOrEmpty(appId)) return "";
        var id = appId.ToLowerInvariant();
        if (id.Contains("spotify")) return "Spotify";
        if (id.Contains("msedge")) return "Edge";
        if (id.Contains("chrome")) return "Chrome";
        if (id.Contains("firefox") || id.Contains("308046b0af4a39cb")) return "Firefox";
        if (id.Contains("brave")) return "Brave";
        if (id.Contains("opera")) return "Opera";
        if (id.Contains("vivaldi")) return "Vivaldi";
        if (id.Contains("zunemusic")) return "Media Player";
        if (id.Contains("zunevideo")) return "Movies & TV";
        if (id.Contains("vlc")) return "VLC";
        if (id.Contains("youtube") || id.Contains("th-ch")) return "YouTube Music";
        if (id.Contains("applemusic") || id.Contains("appleinc")) return "Apple Music";
        if (id.Contains("tidal")) return "TIDAL";
        if (id.Contains("deezer")) return "Deezer";
        if (id.Contains("discord")) return "Discord";
        if (id.Contains("orb")) return "Orb";
        var name = appId;
        var bang = name.IndexOf('!');
        if (bang > 0) name = name[(bang + 1)..];
        name = Path.GetFileNameWithoutExtension(name);
        var dot = name.LastIndexOf('.');
        if (dot >= 0 && dot < name.Length - 1) name = name[(dot + 1)..];
        return name.Length > 0 ? char.ToUpperInvariant(name[0]) + name[1..] : appId;
    }

    public void Dispose()
    {
        _disposed = true;
        _refresh?.Dispose();
        _vlc.Dispose();
    }
}
