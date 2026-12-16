using System.Diagnostics;
using Orb.Core;

namespace Orb;

internal static class Log
{
    private static readonly object Gate = new();
    private static readonly string FilePath = Path.Combine(SettingsStore.Directory, "orb.log");

    static Log()
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.Directory);
            if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 512 * 1024)
            {
                File.Delete(FilePath);
            }
        }
        catch (IOException)
        {
        }
    }

    public static void Info(string message) => Write("INFO", message);

    public static void Error(string area, Exception ex) => Write("ERROR", $"{area}: {ex}");

    public static void Warn(string area, string message) => Write("WARN", $"{area}: {message}");

    private static void Write(string level, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
        Debug.WriteLine(line);
        lock (Gate)
        {
            try
            {
                File.AppendAllText(FilePath, line + Environment.NewLine);
            }
            catch (IOException)
            {
            }
        }
    }
}
