using System.IO;
using System.Windows;
using Microsoft.Win32;
using Orb.Core;
using Orb.Settings.Controls;
using Orb.Settings.Services;

namespace Orb.Settings.Pages;

internal static class SharePage
{
    public static SettingsPage Create(PageBuilder b) => b.Build("share", "Share & Backup", "", "#34C759", p =>
    {
        p.Group("Theme", "Share the theme you're using with a friend, or try one they sent you.");
        p.Actions("Export theme", "Saves the current theme as a .orbtheme file.", Ui.Button("Export…", () => ExportTheme(p)));
        p.Actions("Import theme", "Opens a .orbtheme file and switches to it.", Ui.Button("Import…", () => ImportFile(p, ShareKind.Theme)));
        p.Actions("Share code", "A short text you can paste into a chat.", Ui.Button("Copy code", () => CopyCode(p, ShareKind.Theme)), Ui.Button("Paste code", () => PasteCode(p)));

        p.Group("Everything", "Your whole setup: appearance, behaviour, shortcuts, effects and tools. Your VLC password is never included.");
        p.Actions("Export settings", "Saves everything as a .orbconfig file.", Ui.Button("Export…", () => ExportConfig(p)));
        p.Actions("Import settings", "Replaces your current settings.", Ui.Button("Import…", () => ImportFile(p, ShareKind.Config)));
        p.Actions("Share code", null, Ui.Button("Copy code", () => CopyCode(p, ShareKind.Config)));
    });

    private static ThemeSpec CurrentTheme(PageBuilder p) => p.S.ResolveTheme();

    private static void ExportTheme(PageBuilder p)
    {
        var theme = CurrentTheme(p);
        var dialog = new SaveFileDialog
        {
            Title = L.T("Export theme"),
            Filter = $"{L.T("Orb theme")} (*.orbtheme)|*.orbtheme",
            FileName = Sanitize(theme.Name),
            DefaultExt = ShareFormats.ThemeExtension,
        };
        if (dialog.ShowDialog() != true) return;
        Write(dialog.FileName, ShareFormats.ExportTheme(theme));
    }

    private static void ExportConfig(PageBuilder p)
    {
        p.Settings.Flush();
        var dialog = new SaveFileDialog
        {
            Title = L.T("Export settings"),
            Filter = $"{L.T("Orb config")} (*.orbconfig)|*.orbconfig",
            FileName = "orb-settings",
            DefaultExt = ShareFormats.ConfigExtension,
        };
        if (dialog.ShowDialog() != true) return;
        Write(dialog.FileName, ShareFormats.ExportConfig(p.S));
    }

    private static void Write(string path, string json)
    {
        try
        {
            File.WriteAllText(path, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Ask($"{L.T("Couldn't save the file.")}\n\n{ex.Message}", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static void ImportFile(PageBuilder p, ShareKind kind)
    {
        var dialog = new OpenFileDialog
        {
            Title = L.T(kind == ShareKind.Theme ? "Import theme" : "Import settings"),
            Filter = kind == ShareKind.Theme ? $"{L.T("Orb theme")} (*.orbtheme)|*.orbtheme|{L.T("All files")} (*.*)|*.*" : $"{L.T("Orb config")} (*.orbconfig)|*.orbconfig|{L.T("All files")} (*.*)|*.*",
        };
        if (dialog.ShowDialog() != true) return;
        string text;
        try
        {
            var info = new FileInfo(dialog.FileName);
            if (info.Length > 512 * 1024)
            {
                Ui.Ask(L.T("That file is too large to be an Orb theme or config."), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            text = File.ReadAllText(dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Ask($"{L.T("Couldn't open the file.")}\n\n{ex.Message}", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Apply(p, text, kind);
    }

    private static void CopyCode(PageBuilder p, ShareKind kind)
    {
        p.Settings.Flush();
        var json = kind == ShareKind.Theme ? ShareFormats.ExportTheme(CurrentTheme(p)) : ShareFormats.ExportConfig(p.S);
        var code = ShareFormats.ToCode(json);
        Clipboard.SetText(code);
        Ui.Ask(L.T(kind == ShareKind.Theme ? "Theme code copied. Paste it in a message to share it." : "Settings code copied. Paste it in a message to share it."), MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static void PasteCode(PageBuilder p)
    {
        var text = Clipboard.ContainsText() ? Clipboard.GetText() : "";
        if (!text.TrimStart().StartsWith(ShareFormats.CodePrefix, StringComparison.Ordinal))
        {
            Ui.Ask(L.F("Copy an Orb share code first. It starts with \"{0}\".", ShareFormats.CodePrefix), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        Apply(p, text, null);
    }

    private static void Apply(PageBuilder p, string text, ShareKind? expected)
    {
        if (!ShareFormats.TryParse(text, out var envelope, out var error) || envelope is null)
        {
            Ui.Ask(error, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (expected is { } want && want != envelope.Kind)
        {
            Ui.Ask(L.T(envelope.Kind == ShareKind.Theme ? "That file is a theme, not a full settings backup." : "That file is a full settings backup, not a theme."), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (envelope.Kind == ShareKind.Theme && envelope.Theme is { } theme)
        {
            theme.Id = ThemesPage.CustomId;
            if (string.IsNullOrWhiteSpace(theme.Name)) theme.Name = L.T("Imported");
            p.S.Appearance.CustomTheme = theme;
            p.S.Appearance.Theme = ThemesPage.CustomId;
            p.Settings.Imported();
            Ui.Ask(L.F("\"{0}\" is now your custom theme.", theme.Name), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else if (envelope.Settings is { } settings)
        {
            var answer = Ui.Ask(L.T("Replace all your current settings with the imported ones?"), MessageBoxButton.OKCancel, MessageBoxImage.Question);
            if (answer != MessageBoxResult.OK) return;
            p.Settings.Replace(settings);
        }
    }

    private static string Sanitize(string name)
    {
        var clean = string.Concat((string.IsNullOrWhiteSpace(name) ? "theme" : name).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));
        return clean.Trim();
    }
}
