using System.Windows;
using Microsoft.Win32;

namespace Orb.Settings.Services;

internal static class ThemeManager
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private static Application? _app;
    private static ResourceDictionary? _palette;

    public static bool IsDark { get; private set; }

    public static event Action? Changed;

    public static void Initialize(Application app)
    {
        _app = app;
        _palette = app.Resources.MergedDictionaries.FirstOrDefault(d => d.Source?.OriginalString.Contains("Light.xaml") == true);
        Apply(ReadSystemDark());
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)) return;
            app.Dispatcher.BeginInvoke(() =>
            {
                var dark = ReadSystemDark();
                if (dark != IsDark) Apply(dark);
            });
        };
    }

    private static bool ReadSystemDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
    }

    private static void Apply(bool dark)
    {
        if (_app is null) return;
        IsDark = dark;
        var next = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Orb.Settings;component/Styles/{(dark ? "Dark" : "Light")}.xaml", UriKind.Absolute),
        };
        var dictionaries = _app.Resources.MergedDictionaries;
        var index = _palette is null ? -1 : dictionaries.IndexOf(_palette);
        if (index >= 0) dictionaries[index] = next;
        else dictionaries.Insert(0, next);
        _palette = next;
        Changed?.Invoke();
    }
}
