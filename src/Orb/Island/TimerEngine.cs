namespace Orb.Island;

internal enum TimerKind
{
    Countdown,
    Focus,
    ShortBreak,
    LongBreak,
    Stopwatch,
}

internal sealed class TimerEngine
{
    private DateTime _started;
    private TimeSpan _before;

    public bool Active { get; private set; }
    public bool Paused { get; private set; }
    public TimerKind Kind { get; private set; }
    public TimeSpan Total { get; private set; }
    public string Label { get; private set; } = "";
    public int FocusDone { get; set; }

    public bool IsStopwatch => Kind == TimerKind.Stopwatch;

    public TimeSpan Elapsed(DateTime now) => !Active ? TimeSpan.Zero : Paused ? _before : _before + (now - _started);

    public TimeSpan Remaining(DateTime now) => IsStopwatch ? TimeSpan.Zero : Total - Elapsed(now) is { } r && r > TimeSpan.Zero ? r : TimeSpan.Zero;

    public float Fraction(DateTime now) => IsStopwatch || Total <= TimeSpan.Zero ? 0f : (float)Math.Clamp(Remaining(now).TotalSeconds / Total.TotalSeconds, 0, 1);

    public void Start(TimerKind kind, TimeSpan total, string label, DateTime now)
    {
        Kind = kind;
        Total = total;
        Label = label;
        _started = now;
        _before = TimeSpan.Zero;
        Active = true;
        Paused = false;
    }

    public void Pause(DateTime now)
    {
        if (!Active || Paused) return;
        _before += now - _started;
        Paused = true;
    }

    public void Resume(DateTime now)
    {
        if (!Active || !Paused) return;
        _started = now;
        Paused = false;
    }

    public void Stop()
    {
        Active = false;
        Paused = false;
        _before = TimeSpan.Zero;
    }

    public bool Tick(DateTime now)
    {
        if (!Active || Paused || IsStopwatch) return false;
        if (Elapsed(now) < Total) return false;
        Active = false;
        return true;
    }

    public DateTime? NextTick(DateTime now)
    {
        if (!Active || Paused) return null;
        var elapsed = Elapsed(now);
        var next = TimeSpan.FromSeconds(Math.Floor(elapsed.TotalSeconds) + 1);
        var due = _started + (next - _before);
        if (!IsStopwatch)
        {
            var end = _started + (Total - _before);
            if (end < due) due = end;
        }
        return due;
    }
}
