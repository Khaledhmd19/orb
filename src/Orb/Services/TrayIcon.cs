using Orb.Core;
using Orb.Island;
using Orb.Native;

namespace Orb.Services;

internal sealed unsafe class TrayIcon : IDisposable
{
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_RBUTTONUP = 0x0205;
    private const uint WM_CONTEXTMENU = 0x007B;
    private const uint NIN_SELECT = 0x0400;

    public const int CmdSettings = 1;
    public const int CmdPause = 2;
    public const int CmdQuit = 3;
    public const int CmdQuick = 4;
    public const int CmdShelf = 5;
    public const int CmdClipboard = 6;
    public const int CmdTimer = 7;
    public const int CmdCalendar = 8;
    public const int CmdUpdate = 9;
    public const int CmdNotices = 10;
    public const int CmdMixer = 11;
    public const int CmdThemeBase = 100;

    private readonly IslandWindow _window;
    private nint _icon;
    private bool _added;

    public TrayIcon(IslandWindow window)
    {
        _window = window;
        window.TrayEvent += OnTrayEvent;
        window.TaskbarCreated += () =>
        {
            _added = false;
            Add();
        };
    }

    public event Action<int>? Command;
    public Func<IReadOnlyList<(int Id, string Text, bool Checked)>>? ThemeItems { get; set; }
    public Func<string?>? PendingUpdate { get; set; }
    public bool Paused { get; set; }

    public void Add()
    {
        if (_added) return;
        if (_icon == 0 && Environment.ProcessPath is { } exe)
        {
            nint small;
            if (User32.ExtractIconEx(exe, 0, null, &small, 1) > 0) _icon = small;
        }
        var data = Create(Shell32.NIF_MESSAGE | Shell32.NIF_ICON | Shell32.NIF_TIP | Shell32.NIF_SHOWTIP);
        SetTip(ref data, "Orb");
        _added = Shell32.Shell_NotifyIcon(Shell32.NIM_ADD, &data);
        data.uVersion = Shell32.NOTIFYICON_VERSION_4;
        Shell32.Shell_NotifyIcon(Shell32.NIM_SETVERSION, &data);
    }

    private NOTIFYICONDATAW Create(uint flags) => new()
    {
        cbSize = (uint)sizeof(NOTIFYICONDATAW),
        hWnd = _window.Handle,
        uID = 1,
        uFlags = flags,
        uCallbackMessage = IslandWindow.TrayMessage,
        hIcon = _icon,
    };

    private static void SetTip(ref NOTIFYICONDATAW data, string tip)
    {
        fixed (char* p = data.szTip)
        {
            var span = new Span<char>(p, 128);
            span.Clear();
            tip.AsSpan(0, Math.Min(tip.Length, 127)).CopyTo(span);
        }
    }

    private void OnTrayEvent(uint evt)
    {
        switch (evt)
        {
            case WM_LBUTTONUP or NIN_SELECT:
                Command?.Invoke(CmdSettings);
                break;
            case WM_RBUTTONUP or WM_CONTEXTMENU:
                ShowMenu();
                break;
        }
    }

    public void ShowMenu()
    {
        var menu = User32.CreatePopupMenu();
        var themes = User32.CreatePopupMenu();
        try
        {
            if (PendingUpdate?.Invoke() is { } version)
            {
                User32.AppendMenu(menu, User32.MF_STRING, CmdUpdate, L.F("Update to {0}…", version));
                User32.AppendMenu(menu, User32.MF_SEPARATOR, 0, null);
            }
            User32.AppendMenu(menu, User32.MF_STRING, CmdQuick, L.T("Quick actions"));
            User32.AppendMenu(menu, User32.MF_STRING, CmdShelf, L.T("File shelf"));
            User32.AppendMenu(menu, User32.MF_STRING, CmdClipboard, L.T("Clipboard history"));
            User32.AppendMenu(menu, User32.MF_STRING, CmdTimer, L.T("Timer"));
            User32.AppendMenu(menu, User32.MF_STRING, CmdCalendar, L.T("Calendar"));
            User32.AppendMenu(menu, User32.MF_STRING, CmdNotices, L.T("Notification history"));
            User32.AppendMenu(menu, User32.MF_STRING, CmdMixer, L.T("App volume"));
            User32.AppendMenu(menu, User32.MF_SEPARATOR, 0, null);
            User32.AppendMenu(menu, User32.MF_STRING, CmdSettings, L.T("Settings…"));
            foreach (var (id, text, isChecked) in ThemeItems?.Invoke() ?? [])
            {
                User32.AppendMenu(themes, User32.MF_STRING | (isChecked ? User32.MF_CHECKED : 0), (nuint)id, L.T(text));
            }
            User32.AppendMenu(menu, 0x0010, (nuint)themes, L.T("Theme"));
            User32.AppendMenu(menu, User32.MF_STRING | (Paused ? User32.MF_CHECKED : 0), CmdPause, L.T("Hide Orb"));
            User32.AppendMenu(menu, User32.MF_SEPARATOR, 0, null);
            User32.AppendMenu(menu, User32.MF_STRING, CmdQuit, L.T("Quit Orb"));
            User32.GetCursorPos(out var pt);
            User32.SetForegroundWindow(_window.Handle);
            var cmd = User32.TrackPopupMenuEx(menu, User32.TPM_RETURNCMD | User32.TPM_RIGHTBUTTON | User32.TPM_BOTTOMALIGN | (L.Rtl ? User32.TPM_LAYOUTRTL : 0), pt.X, pt.Y, _window.Handle, 0);
            User32.PostMessage(_window.Handle, 0, 0, 0);
            if (cmd != 0) Command?.Invoke(cmd);
        }
        finally
        {
            User32.DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_added)
        {
            var data = Create(0);
            Shell32.Shell_NotifyIcon(Shell32.NIM_DELETE, &data);
            _added = false;
        }
        if (_icon != 0)
        {
            User32.DestroyIcon(_icon);
            _icon = 0;
        }
    }
}
