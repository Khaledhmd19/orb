using System.Globalization;
using System.Text.RegularExpressions;
using Orb.Core;

namespace Orb.Services;

internal sealed record CalendarEvent(DateTime Start, DateTime End, string Title, string Location, bool AllDay, string? JoinUrl = null);

internal sealed partial class CalendarService : IDisposable
{
    private const int MaxBytes = 5 * 1024 * 1024;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly object _gate = new();
    private List<CalendarEvent> _events = [];
    private Timer? _timer;
    private string[] _sources = [];
    private int _days = 7;

    public event Action? Changed;

    public string Status { get; private set; } = "";

    public IReadOnlyList<CalendarEvent> Upcoming()
    {
        var now = DateTime.Now;
        lock (_gate) return _events.Where(e => e.End > now).ToList();
    }

    public CalendarEvent? Next()
    {
        var now = DateTime.Now;
        lock (_gate) return _events.Where(e => e.End > now).OrderBy(e => e.Start).FirstOrDefault();
    }

    public void Configure(CalendarSettings settings)
    {
        var sources = settings.Enabled ? settings.Urls.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).ToArray() : [];
        var key = string.Join('\n', sources) + settings.DaysAhead;
        if (key == string.Join('\n', _sources) + _days) return;
        _sources = sources;
        _days = Math.Clamp(settings.DaysAhead, 1, 30);
        _timer?.Dispose();
        _timer = null;
        if (sources.Length == 0)
        {
            lock (_gate) _events = [];
            Status = "";
            Changed?.Invoke();
            return;
        }
        _timer = new Timer(_ => _ = RefreshAsync(), null, 500, 10 * 60 * 1000);
    }

    public async Task RefreshAsync()
    {
        var all = new List<CalendarEvent>();
        var failures = 0;
        var from = DateTime.Now.AddDays(-1);
        var to = DateTime.Now.AddDays(_days);
        foreach (var source in _sources)
        {
            try
            {
                var text = await Load(source);
                if (text is null)
                {
                    failures++;
                    continue;
                }
                all.AddRange(Parse(text, from, to));
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
            {
                failures++;
                Log.Warn("calendar", ex.GetType().Name);
            }
        }
        lock (_gate) _events = all.OrderBy(e => e.Start).ToList();
        Status = failures == 0 ? "" : L.N(failures, "{0} calendar link couldn't be read", "{0} calendar links couldn't be read");
        Changed?.Invoke();
    }

    private static async Task<string?> Load(string source)
    {
        if (source.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) source = "https://" + source[9..];
        if (File.Exists(source)) return File.ReadAllText(source);
        if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
        using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
        if (!response.IsSuccessStatusCode) return null;
        if (response.Content.Headers.ContentLength is > MaxBytes) return null;
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = await stream.ReadAsync(chunk)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxBytes) return null;
        }
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    private sealed class Prop
    {
        public string Name = "";
        public Dictionary<string, string> Params = new(StringComparer.OrdinalIgnoreCase);
        public string Value = "";
    }

    public static List<CalendarEvent> Parse(string ics, DateTime from, DateTime to)
    {
        var result = new List<CalendarEvent>();
        var lines = Unfold(ics);
        List<Prop>? current = null;
        foreach (var line in lines)
        {
            if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                current = [];
            }
            else if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                if (current is not null) Expand(current, from, to, result);
                current = null;
            }
            else if (current is not null && ParseProp(line) is { } prop)
            {
                current.Add(prop);
            }
        }
        return result;
    }

    private static List<string> Unfold(string text)
    {
        var lines = new List<string>();
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (raw.Length > 0 && (raw[0] == ' ' || raw[0] == '\t') && lines.Count > 0) lines[^1] += raw[1..];
            else lines.Add(raw);
        }
        return lines;
    }

    private static Prop? ParseProp(string line)
    {
        var colon = line.IndexOf(':');
        if (colon <= 0) return null;
        var head = line[..colon].Split(';');
        var prop = new Prop { Name = head[0].ToUpperInvariant(), Value = line[(colon + 1)..] };
        foreach (var p in head.Skip(1))
        {
            var eq = p.IndexOf('=');
            if (eq > 0) prop.Params[p[..eq]] = p[(eq + 1)..].Trim('"');
        }
        return prop;
    }

    private static string Text(string value) => value.Replace("\\n", " ").Replace("\\N", " ").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\");

    private static DateTime? ParseDate(Prop prop, out bool allDay)
    {
        allDay = false;
        var v = prop.Value.Trim();
        if (v.Length == 8 && DateTime.TryParseExact(v, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            allDay = true;
            return date;
        }
        var utc = v.EndsWith('Z');
        if (utc) v = v[..^1];
        if (!DateTime.TryParseExact(v, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)) return null;
        if (utc) return DateTime.SpecifyKind(local, DateTimeKind.Utc).ToLocalTime();
        if (prop.Params.TryGetValue("TZID", out var tzid))
        {
            try
            {
                var zone = TimeZoneInfo.FindSystemTimeZoneById(tzid);
                return TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone, TimeZoneInfo.Local);
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
            {
            }
        }
        return local;
    }

    private static string? JoinLink(List<Prop> props)
    {
        foreach (var name in new[] { "X-GOOGLE-CONFERENCE", "X-MICROSOFT-SKYPETEAMSMEETINGURL", "LOCATION", "URL", "DESCRIPTION" })
        {
            foreach (var prop in props.Where(p => p.Name == name))
            {
                foreach (Match match in Link().Matches(Text(prop.Value)))
                {
                    if (Uri.TryCreate(match.Value.TrimEnd('.', ',', ')'), UriKind.Absolute, out var uri) && IsMeeting(uri)) return uri.AbsoluteUri;
                }
            }
        }
        return null;
    }

    private static bool IsMeeting(Uri uri)
    {
        var host = uri.Host.ToLowerInvariant();
        var path = uri.AbsolutePath;
        bool On(string domain) => host == domain || host.EndsWith("." + domain, StringComparison.Ordinal);
        if (host is "teams.microsoft.com" or "teams.live.com" or "teams.cloud.microsoft") return path.StartsWith("/l/meetup-join", StringComparison.Ordinal) || path.StartsWith("/meet", StringComparison.Ordinal);
        if (On("zoom.us")) return path.StartsWith("/j/", StringComparison.Ordinal) || path.StartsWith("/my/", StringComparison.Ordinal) || path.StartsWith("/w/", StringComparison.Ordinal);
        if (host == "meet.google.com") return path.Length > 3;
        return On("webex.com") && path.Length > 3;
    }

    [GeneratedRegex(@"https://[^\s<>""']+", RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    private static TimeSpan? ParseDuration(string value)
    {
        try
        {
            return System.Xml.XmlConvert.ToTimeSpan(value.TrimStart('+'));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static void Expand(List<Prop> props, DateTime from, DateTime to, List<CalendarEvent> output)
    {
        var startProp = props.FirstOrDefault(p => p.Name == "DTSTART");
        if (startProp is null || ParseDate(startProp, out var allDay) is not { } start) return;
        var title = Text(props.FirstOrDefault(p => p.Name == "SUMMARY")?.Value ?? L.T("(No title)"));
        var location = Text(props.FirstOrDefault(p => p.Name == "LOCATION")?.Value ?? "");
        if (props.FirstOrDefault(p => p.Name == "STATUS")?.Value.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase) == true) return;
        var join = JoinLink(props);
        TimeSpan length;
        var endProp = props.FirstOrDefault(p => p.Name == "DTEND");
        var durProp = props.FirstOrDefault(p => p.Name == "DURATION");
        if (endProp is not null && ParseDate(endProp, out _) is { } end) length = end - start;
        else if (durProp is not null && ParseDuration(durProp.Value) is { } d) length = d;
        else length = allDay ? TimeSpan.FromDays(1) : TimeSpan.FromHours(1);
        if (length <= TimeSpan.Zero) length = TimeSpan.FromMinutes(30);

        var excluded = new HashSet<DateTime>();
        foreach (var ex in props.Where(p => p.Name == "EXDATE"))
        {
            foreach (var piece in ex.Value.Split(','))
            {
                var copy = new Prop { Name = ex.Name, Params = ex.Params, Value = piece };
                if (ParseDate(copy, out _) is { } excludedDate) excluded.Add(excludedDate);
            }
        }

        var rule = props.FirstOrDefault(p => p.Name == "RRULE")?.Value;
        if (rule is null)
        {
            if (start + length > from && start < to) output.Add(new CalendarEvent(start, start + length, title, location, allDay, join));
            return;
        }

        var parts = rule.Split(';').Select(x => x.Split('=')).Where(x => x.Length == 2).ToDictionary(x => x[0].ToUpperInvariant(), x => x[1]);
        var freq = parts.GetValueOrDefault("FREQ", "");
        var interval = parts.TryGetValue("INTERVAL", out var iv) && int.TryParse(iv, out var ivn) ? Math.Max(1, ivn) : 1;
        var count = parts.TryGetValue("COUNT", out var cv) && int.TryParse(cv, out var cn) ? cn : int.MaxValue;
        DateTime? until = null;
        if (parts.TryGetValue("UNTIL", out var uv)) until = ParseDate(new Prop { Value = uv, Params = [] }, out _);
        var days = parts.TryGetValue("BYDAY", out var bd) ? bd.Split(',').Select(DayOf).Where(x => x is not null).Select(x => x!.Value).ToList() : [];

        var produced = 0;
        var cursor = start;
        for (var guard = 0; guard < 5000 && produced < count; guard++)
        {
            IEnumerable<DateTime> candidates = freq == "WEEKLY" && days.Count > 0
                ? days.Select(day => StartOfWeek(cursor).AddDays(((int)day + 6) % 7).Add(start.TimeOfDay)).Where(c => c >= start).OrderBy(c => c)
                : [cursor];
            foreach (var c in candidates)
            {
                if (produced >= count) break;
                if (until is { } u && c > u) return;
                produced++;
                if (c >= to) return;
                if (c + length > from && !excluded.Contains(c)) output.Add(new CalendarEvent(c, c + length, title, location, allDay, join));
            }
            cursor = freq switch
            {
                "DAILY" => cursor.AddDays(interval),
                "WEEKLY" => cursor.AddDays(7 * interval),
                "MONTHLY" => cursor.AddMonths(interval),
                "YEARLY" => cursor.AddYears(interval),
                _ => DateTime.MaxValue,
            };
            if (cursor == DateTime.MaxValue || cursor >= to && freq != "WEEKLY") return;
            if (freq == "WEEKLY" && StartOfWeek(cursor) >= to) return;
        }
    }

    private static DateTime StartOfWeek(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    private static DayOfWeek? DayOf(string code)
    {
        var c = code.Length >= 2 ? code[^2..].ToUpperInvariant() : code;
        return c switch
        {
            "MO" => DayOfWeek.Monday,
            "TU" => DayOfWeek.Tuesday,
            "WE" => DayOfWeek.Wednesday,
            "TH" => DayOfWeek.Thursday,
            "FR" => DayOfWeek.Friday,
            "SA" => DayOfWeek.Saturday,
            "SU" => DayOfWeek.Sunday,
            _ => null,
        };
    }

    public void Dispose() => _timer?.Dispose();
}
