using Orb.Settings.Controls;

namespace Orb.Settings.Pages;

internal static class NotificationsPage
{
    public static SettingsPage Create(PageBuilder b) => b.Build("notifications", "Notifications", "", "#FF3B30", p =>
    {
        var n = p.S.Notifications;

        p.Group(null, "Windows asks once for permission to let Orb read notifications.");
        p.Toggle("Show notifications in the island", null, () => n.Enabled, v => n.Enabled = v);
        p.Toggle("Show message preview", null, () => n.ShowBody, v => n.ShowBody = v);
        p.Slider("Display time", null, () => n.DurationMs, v => n.DurationMs = (int)v, 1000, 15000, 250, v => PageBuilder.Format(v / 1000, " s", 1));
        p.Toggle("Stay quiet in fullscreen", null, () => n.QuietInFullscreen, v => n.QuietInFullscreen = v);
        p.Toggle("Do not disturb", "Hides island notifications until you turn this off.", () => n.DoNotDisturb, v => n.DoNotDisturb = v);
        p.Toggle("Replace Windows banners", "Stops the Windows pop-ups so only the island shows them. Notifications still reach the Action Center, and Orb restores the banners when it quits.", () => n.SuppressWindowsBanners, v => n.SuppressWindowsBanners = v);
        p.Preview("Try it", null, ("Notification", "notification"), ("Open history", "notices"));

        p.Group("Rules for Apps", "Use the app name shown on its notifications. You can also mute an app from the notification history. The history is only kept until Orb closes.");
        p.Block(new RuleEditor(n, p.Changer()), "app rules muted apps mute hide text effect notifications");
    });
}
