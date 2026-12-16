using System.Diagnostics;
using System.IO;
using System.Windows;
using Orb.Core;
using Orb.Settings.Controls;

namespace Orb.Settings.Pages;

internal static class AdvancedPage
{
    public static SettingsPage Create(PageBuilder b, Action reset) => b.Build("advanced", "Advanced", "", "#636366", p =>
    {
        var a = p.S.Advanced;

        p.Group("Performance", "Liquid Glass reads the screen behind the island. On battery you can trade it for a lighter look.");
        p.Segmented("Glass on battery", null, () => a.GlassOnBattery, v => a.GlassOnBattery = v,
            (GlassQuality.Full, "Full"), (GlassQuality.Reduced, "Reduced"), (GlassQuality.Solid, "Solid"));
        p.Toggle("Reduce transparency", "Always draw glass themes as solid.", () => a.ReducedTransparency, v => a.ReducedTransparency = v);
        p.Toggle("Debug overlay", "Shows frame timing on the island.", () => a.ShowDebugOverlay, v => a.ShowDebugOverlay = v);

        p.Group("Data");
        p.Actions("Settings file", SettingsStore.FilePath, Ui.Button("Show in Explorer", OpenFolder));
        p.Actions("Reset everything", "Restores every setting to its default.", Ui.Button("Reset…", () =>
        {
            var answer = Ui.Ask(L.T("Reset all Orb settings to their defaults?"), MessageBoxButton.OKCancel, MessageBoxImage.Warning);
            if (answer == MessageBoxResult.OK) reset();
        }, "DangerButton"));
    });

    public static void OpenFolder()
    {
        Directory.CreateDirectory(SettingsStore.Directory);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{SettingsStore.Directory}\"") { UseShellExecute = true });
    }
}
