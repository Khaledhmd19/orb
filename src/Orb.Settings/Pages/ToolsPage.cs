using Microsoft.Win32;
using Orb.Core;
using Orb.Settings.Controls;

namespace Orb.Settings.Pages;

internal static class ToolsPage
{
    public static SettingsPage Create(PageBuilder b) => b.Build("tools", "Tools", "", "#30B0C7", p =>
    {
        var shelf = p.S.Shelf;
        var clip = p.S.Clipboard;
        var timer = p.S.Timers;
        var stats = p.S.Stats;
        var dl = p.S.Downloads;
        var cal = p.S.Calendar;
        var weather = p.S.Weather;

        p.Group("File Shelf", "Drag files onto the island to park them, then drag them out into any app. Click the circle on a file, or Ctrl+click, to pick several. Pinned files stay when you clear the shelf. Files stay where they are; the shelf only remembers where.");
        p.Toggle("Enable the shelf", null, () => shelf.Enabled, v => shelf.Enabled = v);
        p.Toggle("Open when dragging files near the island", null, () => shelf.OpenOnDrag, v => shelf.OpenOnDrag = v);
        p.Stepper("Items kept", null, () => shelf.MaxItems, v => shelf.MaxItems = v, 4, 60);
        p.Toggle("Remove after dragging out", null, () => shelf.RemoveAfterDragOut, v => shelf.RemoveAfterDragOut = v);
        p.Preview("Try it", null, ("Open shelf", "shelf"));

        p.Group("Clipboard History", "What you copy is kept in memory so you can paste it again. Drag an item onto the shelf icon to keep it as a file. Passwords copied from password managers are skipped.");
        p.Toggle("Keep clipboard history", null, () => clip.Enabled, v => clip.Enabled = v);
        p.Stepper("Items kept", null, () => clip.MaxItems, v => clip.MaxItems = v, 5, 100).When(() => clip.Enabled);
        p.Toggle("Keep copied images", "The last 10 images. They are never saved after Orb closes.", () => clip.Images, v => clip.Images = v).When(() => clip.Enabled);
        p.Toggle("Paste when you click an item", "Sends Ctrl+V to the app you were using.", () => clip.PasteOnClick, v => clip.PasteOnClick = v).When(() => clip.Enabled);
        p.Toggle("Remember history after restart", "Saved unencrypted in your Orb folder.", () => clip.PersistHistory, v => clip.PersistHistory = v).When(() => clip.Enabled);
        p.Preview("Try it", null, ("Open clipboard", "clipboard"));

        p.Group("Ignored Apps", "Text copied from these apps is never recorded. Use the process name, e.g. KeePass.");
        p.Block(new ListEditor(() => clip.IgnoredApps, p.Changer(), "No ignored apps.", "App name"), "clipboard ignored apps");

        p.Group("Timer");
        p.Stepper("Focus session", "Minutes", () => timer.FocusMinutes, v => timer.FocusMinutes = v, 1, 180);
        p.Stepper("Short break", "Minutes", () => timer.ShortBreakMinutes, v => timer.ShortBreakMinutes = v, 1, 60);
        p.Stepper("Long break", "Minutes, after every fourth session", () => timer.LongBreakMinutes, v => timer.LongBreakMinutes = v, 1, 90);
        p.Toggle("Start the break automatically", null, () => timer.AutoStartBreak, v => timer.AutoStartBreak = v);
        p.Toggle("Pause notifications during focus", "They wait in the notification history. Meeting alerts still show.", () => timer.QuietDuringFocus, v => timer.QuietDuringFocus = v);
        p.Toggle("Play a sound when time is up", null, () => timer.PlaySound, v => timer.PlaySound = v);
        p.Preview("Try it", null, ("Open timer", "timer"));

        p.Group("Calendar", "Shows your next meeting in the island and alerts you before it starts. Paste a calendar's private iCal link (Google Calendar: Settings > your calendar > Secret address in iCal format; Outlook: a published ICS link). The link works like a password, so it stays on this PC and is never included when you export settings.");
        p.Toggle("Show my calendar", null, () => cal.Enabled, v => cal.Enabled = v);
        p.Toggle("Show next meeting in the hover view", null, () => cal.ShowInGlance, v => cal.ShowInGlance = v).When(() => cal.Enabled);
        p.Toggle("Alert before meetings", null, () => cal.Alerts, v => cal.Alerts = v).When(() => cal.Enabled);
        p.Stepper("Alert lead time", "Minutes", () => cal.AlertMinutes, v => cal.AlertMinutes = v, 1, 60).When(() => cal.Enabled && cal.Alerts);
        p.Stepper("Look ahead", "Days", () => cal.DaysAhead, v => cal.DaysAhead = v, 1, 30).When(() => cal.Enabled);
        p.Preview("Try it", null, ("Open calendar", "calendar"));
        p.Group("Calendar Links", "https links, webcal links, or the path of an .ics file.");
        p.Block(new ListEditor(() => cal.Urls, p.Changer(), "No calendars added.", "Paste a calendar link"), "calendar links ics");

        p.Group("Weather", "Off by default. When on, Orb sends the city to open-meteo.com to get the forecast. It never uses your location.");
        p.Toggle("Show weather in the hover view", null, () => weather.Enabled, v => weather.Enabled = v);
        p.TextInput("City", null, () => weather.City, v => weather.City = v).When(() => weather.Enabled);
        p.Segmented("Temperature", null, () => weather.Fahrenheit, v => weather.Fahrenheit = v, (false, "°C"), (true, "°F")).When(() => weather.Enabled);

        p.Group("Network and System", "To show speed, CPU, memory or GPU in the small pill, see Behavior > Idle Display.");
        p.Segmented("Units", null, () => stats.BitsPerSecond, v => stats.BitsPerSecond = v,
            (false, "Bytes (MB/s)"), (true, "Bits (Mb/s)"));
        p.Preview("Try it", null, ("Open stats", "stats"));

        p.Group("Downloads", "Shows downloads you start in your browser, Free Download Manager or Telegram by watching the files they save. Other network traffic is ignored.");
        p.Toggle("Show download progress", null, () => dl.Enabled, v => dl.Enabled = v);
        p.Segmented("Where", null, () => dl.Placement, v => dl.Placement = v,
            (DownloadPlacement.Beside, "Circle beside island"), (DownloadPlacement.Inside, "Inside island")).When(() => dl.Enabled);
        p.Toggle("Include Telegram", "Files larger than about 10 MB saved to Downloads\\Telegram Desktop.", () => dl.WatchTelegram, v => dl.WatchTelegram = v).When(() => dl.Enabled);
        p.Toggle("Also guess from network traffic", "Treats any busy connection as a download, so streaming and updates trigger it too.", () => dl.DetectNetworkActivity, v => dl.DetectNetworkActivity = v).When(() => dl.Enabled);
        p.Slider("Busy threshold", null, () => dl.NetworkThresholdKBps, v => dl.NetworkThresholdKBps = (int)v, 256, 20480, 256, v => PageBuilder.Format(v / 1024, " MB/s", 1))
            .When(() => dl.Enabled && dl.DetectNetworkActivity);
        p.Toggle("Open the file when clicked", null, () => dl.OpenOnClick, v => dl.OpenOnClick = v).When(() => dl.Enabled);
        p.Preview("Try it", null, ("Sample download", "activity"));

        p.Group("Extra Download Folders", "Your Downloads folder is always watched. Add any other folder your browser or download manager saves to.");
        p.Block(new ListEditor(() => dl.Folders, p.Changer(), "No extra folders.", "Folder path", PickFolder), "download folders watch");
    });

    private static string? PickFolder()
    {
        var dialog = new OpenFolderDialog { Title = L.T("Choose a folder to watch") };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }
}
