using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Orb.Core;

public enum ShareKind
{
    Theme,
    Config,
}

public sealed class ShareEnvelope
{
    public string Format { get; set; } = "orb";
    public int Version { get; set; } = 1;
    public ShareKind Kind { get; set; }
    public ThemeSpec? Theme { get; set; }
    public OrbSettings? Settings { get; set; }
}

public static class ShareFormats
{
    public const string CodePrefix = "orb1:";
    public const string ThemeExtension = ".orbtheme";
    public const string ConfigExtension = ".orbconfig";
    private const int MaxBytes = 512 * 1024;

    public static string ExportTheme(ThemeSpec theme)
    {
        var copy = theme.Clone();
        copy.Id = "custom";
        return JsonSerializer.Serialize(new ShareEnvelope { Kind = ShareKind.Theme, Theme = copy }, SettingsStore.JsonOptions);
    }

    public static string ExportConfig(OrbSettings settings)
    {
        var json = JsonSerializer.Serialize(settings, SettingsStore.JsonOptions);
        var copy = JsonSerializer.Deserialize<OrbSettings>(json, SettingsStore.JsonOptions) ?? new OrbSettings();
        copy.Media.VlcPassword = "";
        copy.Calendar.Urls = [];
        copy.Weather.City = "";
        return JsonSerializer.Serialize(new ShareEnvelope { Kind = ShareKind.Config, Settings = copy }, SettingsStore.JsonOptions);
    }

    public static string ToCode(string json)
    {
        var raw = Encoding.UTF8.GetBytes(json);
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            gzip.Write(raw);
        }
        return CodePrefix + Convert.ToBase64String(output.ToArray()).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    public static bool TryParse(string text, out ShareEnvelope? envelope, out string error)
    {
        envelope = null;
        error = "";
        try
        {
            text = text.Trim();
            if (text.StartsWith(CodePrefix, StringComparison.Ordinal))
            {
                var b64 = text[CodePrefix.Length..].Replace('-', '+').Replace('_', '/');
                b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
                using var input = new MemoryStream(Convert.FromBase64String(b64));
                using var gzip = new GZipStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream();
                var buffer = new byte[8192];
                int read;
                while ((read = gzip.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    if (output.Length > MaxBytes)
                    {
                        error = L.T("That share code is too large.");
                        return false;
                    }
                }
                text = Encoding.UTF8.GetString(output.ToArray());
            }
            if (text.Length > MaxBytes)
            {
                error = L.T("That file is too large.");
                return false;
            }
            var parsed = JsonSerializer.Deserialize<ShareEnvelope>(text, SettingsStore.JsonOptions);
            if (parsed is null || parsed.Format != "orb" || parsed.Version != 1)
            {
                error = L.T("This isn't an Orb theme or config.");
                return false;
            }
            if (parsed.Kind == ShareKind.Theme && parsed.Theme is null || parsed.Kind == ShareKind.Config && parsed.Settings is null)
            {
                error = L.T("The file is empty.");
                return false;
            }
            if (parsed.Kind == ShareKind.Config)
            {
                var node = JsonNode.Parse(text, new JsonNodeOptions { PropertyNameCaseInsensitive = true }, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                parsed.Settings = SettingsStore.FromNode(node?["settings"]);
            }
            envelope = parsed;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidDataException or ArgumentException)
        {
            error = L.T("Couldn't read that. Is it an Orb theme or config?");
            return false;
        }
    }
}
