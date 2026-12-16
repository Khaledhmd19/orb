using System.Windows;
using Orb.Core;
using Orb.Settings.Services;

namespace Orb.Settings;

public partial class App : Application
{
    public const string WindowTitle = "Orb Settings";
    private const string MutexName = "Orb.Settings.SingleInstance";
    private Mutex? _mutex;
    private bool _ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        _mutex = new Mutex(true, SettingsStore.IsSandbox ? MutexName + ".Sandbox" : MutexName, out _ownsMutex);
        if (!_ownsMutex)
        {
            Native.ActivateWindow(WindowTitle);
            Shutdown();
            return;
        }

        base.OnStartup(e);
        ThemeManager.Initialize(this);
        var pageIndex = Array.IndexOf(e.Args, "--page");
        var page = pageIndex >= 0 && pageIndex + 1 < e.Args.Length ? e.Args[pageIndex + 1] : null;
        var window = new MainWindow(page);
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_mutex is not null)
        {
            if (_ownsMutex) _mutex.ReleaseMutex();
            _mutex.Dispose();
        }
        base.OnExit(e);
    }
}
