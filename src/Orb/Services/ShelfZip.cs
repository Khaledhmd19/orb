using System.IO.Compression;
using Orb.Native;

namespace Orb.Services;

internal static class ShelfZip
{
    public static string Create(IReadOnlyList<string> paths)
    {
        var folder = Shell32X.KnownFolder(Shell32X.FolderDownloads) ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var target = FreePath(folder, $"Shelf {DateTime.Now:yyyy-MM-dd HH.mm}", ".zip");
        var temp = target + ".part";
        try
        {
            using (var archive = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var path in paths)
                {
                    var name = UniqueName(used, Path.GetFileName(path.TrimEnd('\\', '/')));
                    if (Directory.Exists(path)) AddFolder(archive, path, name);
                    else if (File.Exists(path)) archive.CreateEntryFromFile(path, name);
                }
            }
            File.Move(temp, target);
            return target;
        }
        catch
        {
            if (File.Exists(temp)) File.Delete(temp);
            throw;
        }
    }

    public static string FreePath(string folder, string stem, string extension)
    {
        var path = Path.Combine(folder, stem + extension);
        for (var i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{stem} ({i}){extension}");
        return path;
    }

    private static void AddFolder(ZipArchive archive, string folder, string name)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var any = false;
        foreach (var file in Directory.EnumerateFiles(folder, "*", options))
        {
            any = true;
            archive.CreateEntryFromFile(file, name + "/" + Path.GetRelativePath(folder, file).Replace('\\', '/'));
        }
        if (!any) archive.CreateEntry(name + "/");
    }

    private static string UniqueName(HashSet<string> used, string name)
    {
        var candidate = name;
        for (var i = 2; !used.Add(candidate); i++) candidate = $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}";
        return candidate;
    }
}
