using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Orb.Core;

namespace Orb.Settings.Controls;

internal sealed class HotkeyBox : Button
{
    private readonly Func<string, string?> _conflict;
    private readonly Action<string> _set;
    private readonly TextBlock _hint;
    private string _value;
    private bool _capturing;

    public HotkeyBox(string value, Func<string, string?> conflict, Action<string> set, TextBlock hint)
    {
        _value = value;
        _conflict = conflict;
        _set = set;
        _hint = hint;
        Style = Ui.Style("PushButton");
        MinWidth = 170;
        Focusable = true;
        FlowDirection = FlowDirection.LeftToRight;
        Refresh();
        Click += (_, _) => Begin();
        LostKeyboardFocus += (_, _) => End();
        PreviewKeyDown += OnKey;
    }

    private void Refresh()
    {
        Content = _capturing ? L.T("Press a shortcut…") : string.IsNullOrEmpty(_value) ? L.T("Not set") : KeyChord.Display(_value);
    }

    private void Begin()
    {
        _capturing = true;
        _hint.Text = "";
        Refresh();
        Focus();
    }

    private void End()
    {
        if (!_capturing) return;
        _capturing = false;
        Refresh();
    }

    public void Assign(string value)
    {
        _value = value;
        _set(value);
        Refresh();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (!_capturing) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.None) return;
        if (key == Key.Escape)
        {
            End();
            return;
        }
        if (key is Key.Back or Key.Delete)
        {
            _capturing = false;
            Assign("");
            return;
        }
        var parts = new List<string>();
        var mods = Keyboard.Modifiers;
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        if (parts.Count == 0)
        {
            _hint.Text = L.T("Include Ctrl, Alt, Shift or Win");
            return;
        }
        parts.Add(KeyName(key));
        var chord = string.Join('+', parts);
        if (!KeyChord.TryParse(chord, out _, out _))
        {
            _hint.Text = L.T("That key can't be used");
            return;
        }
        var other = _conflict(chord);
        if (other is not null)
        {
            _hint.Text = L.F("Already used by {0}", L.T(other));
            return;
        }
        _capturing = false;
        Assign(chord);
    }

    private static string KeyName(Key key)
    {
        if (key >= Key.D0 && key <= Key.D9) return ((int)key - (int)Key.D0).ToString();
        if (key >= Key.NumPad0 && key <= Key.NumPad9) return ((int)key - (int)Key.NumPad0).ToString();
        return key.ToString();
    }
}
