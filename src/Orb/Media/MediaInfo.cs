namespace Orb.Media;

internal sealed record MediaInfo
{
    public string SessionId { get; init; } = "";
    public string AppId { get; init; } = "";
    public string AppName { get; init; } = "";
    public string Title { get; init; } = "";
    public string Artist { get; init; } = "";
    public string Album { get; init; } = "";
    public bool IsPlaying { get; init; }
    public TimeSpan Position { get; init; }
    public TimeSpan Duration { get; init; }
    public DateTime PositionSampledUtc { get; init; }
    public bool CanPrevious { get; init; }
    public bool CanNext { get; init; }
    public bool CanSeek { get; init; }
    public bool CanShuffle { get; init; }
    public bool CanRepeat { get; init; }
    public bool? Shuffle { get; init; }
    public int Repeat { get; init; }
    public byte[]? Art { get; init; }
    public int ArtVersion { get; init; }
    public int SessionCount { get; init; }

    public bool HasContent => !string.IsNullOrWhiteSpace(Title);

    public TimeSpan LivePosition
    {
        get
        {
            if (!IsPlaying || Duration <= TimeSpan.Zero) return Position;
            var p = Position + (DateTime.UtcNow - PositionSampledUtc);
            return p > Duration ? Duration : p;
        }
    }

    public string TrackKey => $"{AppId}|{Title}|{Artist}";
}
