using Orb.Core;
using Orb.Settings.Controls;
using Orb.Settings.Services;

namespace Orb.Settings.Pages;

internal static class BehaviorPage
{
    private static readonly (IdleContent, string)[] IdleOptions =
    [
        (IdleContent.Nothing, "Nothing"),
        (IdleContent.Clock, "Clock"),
        (IdleContent.Date, "Date"),
        (IdleContent.NetworkSpeed, "Internet speed"),
        (IdleContent.System, "CPU and memory"),
        (IdleContent.Battery, "Battery"),
        (IdleContent.Volume, "Volume"),
        (IdleContent.NextEvent, "Next meeting"),
    ];

    public static SettingsPage Create(PageBuilder b) => b.Build("behavior", "Behavior", "", "#8E8E93", p =>
    {
        var s = p.S.Behavior;

        p.Group("Visibility");
        p.Choice("When idle", "What the island does when nothing is happening.", () => s.IdleMode, v => s.IdleMode = v,
        [
            (IdleMode.AlwaysVisible, "Show a small pill"),
            (IdleMode.HiddenUntilActivity, "Hide until something happens"),
            (IdleMode.MediaOnly, "Show only while media plays"),
        ], 230);
        p.Toggle("Hide in fullscreen apps", "Games, videos and presentations.", () => s.HideInFullscreen, v => s.HideInFullscreen = v);
        p.Toggle("Step aside over maximized title bars", "Hides the idle pill when a maximized window's title bar is underneath.", () => s.HideOnMaximizedTitleBar, v => s.HideOnMaximizedTitleBar = v);
        p.Toggle("Start with Windows", null, () => s.StartWithWindows, v => s.StartWithWindows = v);

        p.Group("Idle Display", "What the small pill shows when nothing else is going on. Pick a second item to show both side by side.");
        p.Choice("Show", null, () => s.IdleContent, v => s.IdleContent = v, IdleOptions, 210);
        p.Choice("Also show", null, () => s.IdleContentExtra, v => s.IdleContentExtra = v, IdleOptions, 210)
            .When(() => s.IdleContent != IdleContent.Nothing);
        p.Toggle("Show speed when nothing is moving", null, () => p.S.Stats.ShowZeroSpeed, v => p.S.Stats.ShowZeroSpeed = v)
            .When(() => s.IdleContent == IdleContent.NetworkSpeed || s.IdleContentExtra == IdleContent.NetworkSpeed);

        p.Group("Hover View", "What opens when you point at the island. The clock view and the player keep their own look, with small section icons in the corner.");
        p.Choice("When hovering", null, () => s.HoverView, v => s.HoverView = v,
        [
            (HoverView.Overview, "Clock and info, or the player"),
            (HoverView.OverviewAndSections, "Same, with a section bar below"),
            (HoverView.Sections, "Only the section bar"),
        ], 250);
        p.Preview("Try it", null, ("Show hover view", "hover"));

        p.Group("Hide While These Apps Are In Front", "Handy for games and presentations. Use the process name, e.g. Valorant or POWERPNT.");
        p.Block(new ListEditor(() => s.HideWhenForeground, p.Changer(), "No apps.", "App name"), "hide apps foreground games");

        p.Group("Position");
        p.Choice("Display", null, () => s.Monitor, v => s.Monitor = v,
        [
            (MonitorMode.Primary, "Primary display"),
            (MonitorMode.FollowCursor, "Follow the cursor"),
            (MonitorMode.Specific, "A specific display"),
        ], 210);
        var monitors = Native.GetMonitors();
        var monitorOptions = monitors.Select(m => ((string?)m.Device, m.FriendlyName)).ToList();
        if (s.MonitorDevice is not null && monitors.All(m => m.Device != s.MonitorDevice))
        {
            monitorOptions.Insert(0, (s.MonitorDevice, L.F("{0} (disconnected)", s.MonitorDevice)));
        }
        p.Choice("Which display", null, () => s.MonitorDevice, v => s.MonitorDevice = v, monitorOptions, 250)
            .When(() => s.Monitor == MonitorMode.Specific);
        p.Toggle("Attach to top edge", "Notch style: flat top that melts into the screen edge.", () => s.AttachedToEdge, v => s.AttachedToEdge = v);
        p.Slider("Top offset", null, () => s.TopOffset, v => s.TopOffset = (float)v, 0, 48, 1, v => PageBuilder.Format(v, " px"))
            .When(() => !s.AttachedToEdge);
        p.Slider("Horizontal offset", "Nudge left or right of centre.", () => s.HorizontalOffset, v => s.HorizontalOffset = (float)v, -600, 600, 5, v => PageBuilder.Format(v, " px"));

        p.Group("Interaction");
        p.Segmented("Expand on", null, () => s.ExpandTrigger, v => s.ExpandTrigger = v,
            (ExpandTrigger.Hover, "Hover"), (ExpandTrigger.Click, "Click"));
        p.Slider("Hover delay", null, () => s.HoverDelayMs, v => s.HoverDelayMs = (int)v, 0, 1000, 10, v => PageBuilder.Format(v, " ms"))
            .When(() => s.ExpandTrigger == ExpandTrigger.Hover);
        p.Slider("Collapse delay", "How long it stays open after the cursor leaves.", () => s.CollapseDelayMs, v => s.CollapseDelayMs = (int)v, 0, 3000, 10, v => PageBuilder.Format(v, " ms"));
        p.Segmented("Click on compact island", null, () => s.CompactClick, v => s.CompactClick = v,
            (CompactClickAction.Expand, "Expand"), (CompactClickAction.PlayPause, "Play / Pause"));
        p.Segmented("Scroll wheel", null, () => s.Scroll, v => s.Scroll = v,
            (ScrollAction.Volume, "Volume"), (ScrollAction.Seek, "Seek"), (ScrollAction.None, "Nothing"));
    });
}
