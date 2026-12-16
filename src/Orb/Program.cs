using System.Diagnostics;
using Orb.Core;

namespace Orb;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--restore-banners"))
        {
            Services.BannerSuppressor.Restore();
            return 0;
        }

        using var mutex = new Mutex(true, SettingsStore.IsSandbox ? @"Local\Orb.Island.Sandbox" : @"Local\Orb.Island", out var created);
        if (!created && !args.Contains("--restarted"))
        {
            var settings = Path.Combine(AppContext.BaseDirectory, OrbApi.SettingsExe);
            if (File.Exists(settings))
            {
                Process.Start(new ProcessStartInfo(settings) { UseShellExecute = true });
            }
            return 0;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) Log.Error("unhandled", ex);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error("task", e.Exception);
            e.SetObserved();
        };

        using var app = new OrbApp();
        try
        {
            app.Run();
        }
        catch (Exception ex)
        {
            Log.Error("fatal", ex);
            return 1;
        }
        return 0;
    }
}
