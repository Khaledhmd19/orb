using System.Runtime.InteropServices;
using Orb.Native;

namespace Orb.Services;

internal enum HookKey
{
    VolumeUp,
    VolumeDown,
    VolumeMute,
    CapsLock,
}

internal sealed unsafe class KeyboardHook : IDisposable
{
    private const uint WM_KEYDOWN = 0x0100;
    private const uint WM_SYSKEYDOWN = 0x0104;
    private const uint VK_VOLUME_MUTE = 0xAD;
    private const uint VK_VOLUME_DOWN = 0xAE;
    private const uint VK_VOLUME_UP = 0xAF;
    private const uint VK_CAPITAL = 0x14;
    private const uint LLKHF_INJECTED = 0x10;

    private static KeyboardHook? s_instance;
    private Thread? _thread;
    private uint _threadId;
    private nint _hook;
    private volatile bool _interceptVolume;

    public event Action<HookKey>? KeyPressed;

    public bool InterceptVolume
    {
        get => _interceptVolume;
        set => _interceptVolume = value;
    }

    public void Start()
    {
        if (_thread is not null) return;
        s_instance = this;
        var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            _threadId = User32.GetCurrentThreadId();
            _hook = User32.SetWindowsHookEx(User32.WH_KEYBOARD_LL, &HookProc, Kernel32.GetModuleHandle(null), 0);
            if (_hook == 0) Log.Warn("hook", $"SetWindowsHookEx failed {Marshal.GetLastWin32Error()}");
            ready.Set();
            while (User32.GetMessage(out var msg, 0, 0, 0) > 0)
            {
                User32.TranslateMessage(msg);
                User32.DispatchMessage(msg);
            }
            if (_hook != 0) User32.UnhookWindowsHookEx(_hook);
            _hook = 0;
        })
        {
            IsBackground = true,
            Name = "Orb keyboard hook",
            Priority = ThreadPriority.AboveNormal,
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait(2000);
    }

    [UnmanagedCallersOnly]
    private static nint HookProc(int code, nint wParam, nint lParam)
    {
        var self = s_instance;
        if (code >= 0 && self is not null)
        {
            var data = (KBDLLHOOKSTRUCT*)lParam;
            var msg = (uint)wParam;
            var down = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
            var injected = (data->flags & LLKHF_INJECTED) != 0;
            switch (data->vkCode)
            {
                case VK_VOLUME_UP or VK_VOLUME_DOWN or VK_VOLUME_MUTE when self._interceptVolume && !injected:
                    if (down)
                    {
                        var key = data->vkCode switch
                        {
                            VK_VOLUME_UP => HookKey.VolumeUp,
                            VK_VOLUME_DOWN => HookKey.VolumeDown,
                            _ => HookKey.VolumeMute,
                        };
                        self.Raise(key);
                    }
                    return 1;
                case VK_CAPITAL when !down:
                    self.Raise(HookKey.CapsLock);
                    break;
            }
        }
        return User32.CallNextHookEx(0, code, wParam, lParam);
    }

    private void Raise(HookKey key)
    {
        try
        {
            KeyPressed?.Invoke(key);
        }
        catch (Exception ex)
        {
            Log.Error("hook.raise", ex);
        }
    }

    public void Dispose()
    {
        if (_thread is null) return;
        User32.PostThreadMessage(_threadId, WM.QUIT, 0, 0);
        _thread.Join(1000);
        _thread = null;
        s_instance = null;
    }
}
