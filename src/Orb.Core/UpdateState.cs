using System.Text.Json;

namespace Orb.Core;

public sealed class UpdateState
{
    public DateTime? LastCheckUtc { get; set; }
    public string? LastVersion { get; set; }
    public string? NotifiedVersion { get; set; }
    public string? AttemptVersion { get; set; }
    public int Attempts { get; set; }

    public static string Directory { get; } = SettingsStore.IsSandbox
        ? Path.Combine(SettingsStore.Directory, "updates")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Orb", "updates");

    public static string ManifestPath { get; } = Path.Combine(Directory, "update.json");

    private static string FilePath { get; } = Path.Combine(Directory, "state.json");

    public static UpdateState Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<UpdateState>(File.ReadAllText(FilePath)) ?? new UpdateState() : new UpdateState();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new UpdateState();
        }
    }

    public static void Change(Action<UpdateState> change)
    {
        var state = Load();
        change(state);
        Write(FilePath, JsonSerializer.Serialize(state));
    }

    public static void Write(string path, string text)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            var temp = $"{path}.{Environment.ProcessId}.tmp";
            File.WriteAllText(temp, text);
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
