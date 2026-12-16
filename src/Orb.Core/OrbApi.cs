namespace Orb.Core;

public static class OrbApi
{
    public const int DefaultPort = 47800;
    public const string ActivityRoute = "/activity";
    public const string NotifyRoute = "/notify";
    public const string PreviewRoute = "/preview";
    public const string StatusRoute = "/status";
    public const string QuitRoute = "/quit";
    public const string SettingsExe = "Orb.Settings.exe";

    public static readonly string[] PreviewKinds = ["media", "track", "volume", "brightness", "notification", "activity", "battery", "bluetooth", "quick", "shelf", "timer", "stats", "clipboard", "toggle", "effect", "calendar", "corners", "quickedit"];

    public static string BaseUrl(int port) => $"http://localhost:{port}";
}

public sealed class ActivityRequest
{
    public string Id { get; set; } = "";
    public string? Source { get; set; }
    public string Title { get; set; } = "";
    public string? Subtitle { get; set; }
    public double? Progress { get; set; }
    public string? Icon { get; set; }
    public string? Color { get; set; }
    public string State { get; set; } = "running";
    public int? DismissAfterMs { get; set; }
    public string? Url { get; set; }
}

public sealed class NotifyRequest
{
    public string Title { get; set; } = "";
    public string? Body { get; set; }
    public string? App { get; set; }
    public string? Icon { get; set; }
    public string? Color { get; set; }
    public int? DurationMs { get; set; }
    public string? Url { get; set; }
}
