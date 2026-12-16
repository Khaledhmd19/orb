using Orb.Core;
using Orb.Native;

namespace Orb.Services;

internal sealed class HotkeyManager
{
    private readonly nint _hwnd;
    private readonly Dictionary<int, string> _ids = [];

    public HotkeyManager(nint hwnd)
    {
        _hwnd = hwnd;
    }

    public event Action<string>? Pressed;

    public List<string> Failed { get; } = [];

    public void Apply(HotkeySettings settings)
    {
        Clear();
        if (!settings.Enabled) return;
        var next = 1;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var action in ActionCatalog.All)
        {
            var key = settings.KeyFor(action.Id);
            if (string.IsNullOrWhiteSpace(key)) continue;
            if (!KeyChord.TryParse(key, out var mods, out var vk)) continue;
            if (!used.Add(key))
            {
                Failed.Add(action.Id);
                continue;
            }
            var native = User32.MOD_NOREPEAT |
                (mods.HasFlag(KeyChord.Mods.Alt) ? User32.MOD_ALT : 0) |
                (mods.HasFlag(KeyChord.Mods.Ctrl) ? User32.MOD_CONTROL : 0) |
                (mods.HasFlag(KeyChord.Mods.Shift) ? User32.MOD_SHIFT : 0) |
                (mods.HasFlag(KeyChord.Mods.Win) ? User32.MOD_WIN : 0);
            var id = next++;
            if (User32.RegisterHotKey(_hwnd, id, native, vk)) _ids[id] = action.Id;
            else
            {
                Failed.Add(action.Id);
                Log.Warn("hotkey", $"{action.Id} {key} is taken by another app");
            }
        }
    }

    public void Handle(nint wParam)
    {
        if (_ids.TryGetValue((int)wParam, out var action)) Pressed?.Invoke(action);
    }

    public void Clear()
    {
        foreach (var id in _ids.Keys) User32.UnregisterHotKey(_hwnd, id);
        _ids.Clear();
        Failed.Clear();
    }
}
