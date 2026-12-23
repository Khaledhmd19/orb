using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Orb.Native;

namespace Orb.Island;

internal enum MouseButton
{
    Left,
    Right,
    Middle,
}

internal sealed unsafe class IslandWindow : IDisposable
{
    private const string ClassName = "OrbIslandWindow";
    public const uint WakeMessage = WM.APP + 1;
    public const uint TrayMessage = WM.APP + 2;
    public const uint NudgeMessage = WM.APP + 3;

    private static IslandWindow? s_instance;
    private bool _clickThrough = true;
    private bool _trackingLeave;
    private uint _taskbarCreated;

    public nint Handle { get; private set; }

    public event Action<int, int>? MouseMove;
    public event Action? MouseLeave;
    public event Action<MouseButton, int, int>? MouseDown;
    public event Action<MouseButton, int, int>? MouseUp;
    public event Action<int>? MouseWheel;
    public event Action<int>? MouseHWheel;
    public event Action? DisplayChanged;
    public event Action? Wake;
    public event Action<uint>? TrayEvent;
    public event Action? TaskbarCreated;
    public event Action<uint, nint, nint>? SystemMessage;
    public event Action<char>? Character;
    public event Action? FocusLost;

    public bool CursorIsHand { get; set; }

    public void Create()
    {
        s_instance = this;
        var instance = Kernel32.GetModuleHandle(null);
        fixed (char* cls = ClassName)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = instance,
                hCursor = User32.LoadCursor(0, User32.IDC_ARROW),
                lpszClassName = cls,
            };
            User32.RegisterClassExW(&wc);
        }

        var ex = WS.EX_TOPMOST | WS.EX_TOOLWINDOW | WS.EX_NOACTIVATE | WS.EX_NOREDIRECTIONBITMAP | WS.EX_LAYERED | WS.EX_TRANSPARENT;
        Handle = User32.CreateWindowExW(ex, ClassName, "Orb", WS.POPUP, 0, 0, 1, 1, 0, 0, instance, 0);
        if (Handle == 0) throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastWin32Error()}");

        User32.SetLayeredWindowAttributes(Handle, 0, 255, User32.LWA_ALPHA);
        Dwm.SetBool(Handle, Dwm.DWMWA_TRANSITIONS_FORCEDISABLED, true);
        Dwm.SetBool(Handle, Dwm.DWMWA_EXCLUDED_FROM_PEEK, true);
        Wts.WTSRegisterSessionNotification(Handle, Wts.NOTIFY_FOR_THIS_SESSION);
        _taskbarCreated = User32.RegisterWindowMessage("TaskbarCreated");
    }

    public void SetBounds(int x, int y, int width, int height)
    {
        User32.SetWindowPos(Handle, User32.HWND_TOPMOST, x, y, width, height,
            User32.SWP_NOACTIVATE | User32.SWP_NOOWNERZORDER | User32.SWP_NOSENDCHANGING);
    }

    public void Show() => User32.ShowWindow(Handle, User32.SW_SHOWNOACTIVATE);

    public void Hide() => User32.ShowWindow(Handle, User32.SW_HIDE);

    public void BringToTop() =>
        User32.SetWindowPos(Handle, User32.HWND_TOPMOST, 0, 0, 0, 0,
            User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE | User32.SWP_NOOWNERZORDER);

    public void SetExcludedFromCapture(bool excluded) =>
        User32.SetWindowDisplayAffinity(Handle, excluded ? User32.WDA_EXCLUDEFROMCAPTURE : User32.WDA_NONE);

    public bool ClickThrough
    {
        get => _clickThrough;
        set
        {
            if (_clickThrough == value) return;
            _clickThrough = value;
            var ex = (uint)User32.GetWindowLongPtr(Handle, User32.GWL_EXSTYLE);
            ex = value ? ex | WS.EX_TRANSPARENT : ex & ~WS.EX_TRANSPARENT;
            User32.SetWindowLongPtr(Handle, User32.GWL_EXSTYLE, (nint)ex);
            if (value) _trackingLeave = false;
        }
    }

    public void TakeFocus()
    {
        User32.SetForegroundWindow(Handle);
        User32.SetFocus(Handle);
    }

    public void PostWake() => User32.PostMessage(Handle, WakeMessage, 0, 0);

    public void PostNudge() => User32.PostMessage(Handle, NudgeMessage, 0, 0);

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        var self = s_instance;
        if (self is null || self.Handle != hwnd) return User32.DefWindowProcW(hwnd, msg, wParam, lParam);
        try
        {
            return self.Handle_(msg, wParam, lParam);
        }
        catch (Exception ex)
        {
            Log.Error("wndproc", ex);
            return User32.DefWindowProcW(hwnd, msg, wParam, lParam);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private nint Handle_(uint msg, nint wParam, nint lParam)
    {
        switch (msg)
        {
            case WM.MOUSEACTIVATE:
                return User32.MA_NOACTIVATE;
            case WM.SETCURSOR:
                User32.SetCursor(User32.LoadCursor(0, CursorIsHand ? User32.IDC_HAND : User32.IDC_ARROW));
                return 1;
            case WM.MOUSEMOVE:
                if (!_trackingLeave)
                {
                    var tme = new TRACKMOUSEEVENT { cbSize = (uint)sizeof(TRACKMOUSEEVENT), dwFlags = User32.TME_LEAVE, hwndTrack = Handle };
                    User32.TrackMouseEvent(ref tme);
                    _trackingLeave = true;
                }
                MouseMove?.Invoke(Bits.LoWord(lParam), Bits.HiWord(lParam));
                return 0;
            case WM.MOUSELEAVE:
                _trackingLeave = false;
                MouseLeave?.Invoke();
                return 0;
            case WM.LBUTTONDOWN:
            case WM.LBUTTONDBLCLK:
                MouseDown?.Invoke(MouseButton.Left, Bits.LoWord(lParam), Bits.HiWord(lParam));
                return 0;
            case WM.LBUTTONUP:
                MouseUp?.Invoke(MouseButton.Left, Bits.LoWord(lParam), Bits.HiWord(lParam));
                return 0;
            case WM.RBUTTONDOWN:
                MouseDown?.Invoke(MouseButton.Right, Bits.LoWord(lParam), Bits.HiWord(lParam));
                return 0;
            case WM.RBUTTONUP:
                MouseUp?.Invoke(MouseButton.Right, Bits.LoWord(lParam), Bits.HiWord(lParam));
                return 0;
            case WM.MBUTTONUP:
                MouseUp?.Invoke(MouseButton.Middle, Bits.LoWord(lParam), Bits.HiWord(lParam));
                return 0;
            case WM.MOUSEWHEEL:
                MouseWheel?.Invoke(Bits.HiWord(wParam));
                return 0;
            case WM.MOUSEHWHEEL:
                MouseHWheel?.Invoke(Bits.HiWord(wParam));
                return 0;
            case WM.DISPLAYCHANGE:
            case WM.DPICHANGED:
                DisplayChanged?.Invoke();
                return 0;
            case WakeMessage:
                Wake?.Invoke();
                return 0;
            case NudgeMessage:
                return 0;
            case TrayMessage:
                TrayEvent?.Invoke((uint)Bits.LoWord(lParam));
                return 0;
            case WM.CHAR:
                Character?.Invoke((char)wParam);
                return 0;
            case WM.KILLFOCUS:
                FocusLost?.Invoke();
                return 0;
            case WM.CLOSE:
                return 0;
        }

        if (msg == _taskbarCreated && _taskbarCreated != 0)
        {
            TaskbarCreated?.Invoke();
            return 0;
        }

        if (msg is WM.SETTINGCHANGE or WM.POWERBROADCAST or WM.DEVICECHANGE or WM.WTSSESSION_CHANGE or WMX.HOTKEY or WMX.CLIPBOARDUPDATE)
        {
            SystemMessage?.Invoke(msg, wParam, lParam);
        }

        return User32.DefWindowProcW(Handle, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (Handle != 0)
        {
            Wts.WTSUnRegisterSessionNotification(Handle);
            User32.DestroyWindow(Handle);
            Handle = 0;
        }
        s_instance = null;
    }
}
