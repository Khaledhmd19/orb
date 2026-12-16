using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Orb.Core;

public sealed record UpdateRelease(string Version, string? Date, List<string> Notes);

public sealed record UpdateManifest(string App, string Version, string File, long Size, string Sha256, List<UpdateRelease> Releases);

public static partial class UpdateFeed
{
    public const string App = "orb";
    public const string Repository = "Khaledhmd19/orb";
    private const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEsS9VzGFjQcSx+EV1c8aGF9euE2gIaT2nUAKYFjtn5X2UYsf505uH0ovCejnh09salDsbrsHPlj0xtv81kzqV2Q==";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record Envelope(string Payload, string Signature);

    public static string ReleasesPage => $"https://github.com/{Repository}/releases";

    private static string Root => SettingsStore.IsSandbox && Environment.GetEnvironmentVariable("ORB_UPDATE_FEED") is { Length: > 0 } custom ? custom.TrimEnd('/') : ReleasesPage;

    public static string ManifestUrl => $"{Root}/latest/download/update.json";

    public static string FileUrl(UpdateManifest manifest) => $"{Root}/download/v{manifest.Version}/{manifest.File}";

    public static UpdateManifest? Read(string text)
    {
        try
        {
            var envelope = JsonSerializer.Deserialize<Envelope>(text, JsonOptions);
            if (envelope is not { Payload: not null, Signature: not null }) return null;
            var payload = Convert.FromBase64String(envelope.Payload);
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(PublicKey), out _);
            if (!key.VerifyData(payload, Convert.FromBase64String(envelope.Signature), HashAlgorithmName.SHA256)) return null;
            var manifest = JsonSerializer.Deserialize<UpdateManifest>(Encoding.UTF8.GetString(payload), JsonOptions);
            return manifest is { App: App, Size: > 0, Sha256.Length: 64, Releases: not null } && SafeFile().IsMatch(manifest.File ?? "") && Version.TryParse(manifest.Version, out _) ? manifest : null;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or CryptographicException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]*\.exe$")]
    private static partial Regex SafeFile();
}
