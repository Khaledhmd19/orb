using Orb.Core;
using Orb.Settings.Controls;
using Orb.Settings.Services;

namespace Orb.Settings.Pages;

internal static class PositionPage
{
    public static SettingsPage Create(PageBuilder b) => b.Build("position", "Position", "\uE7F4", "#5E5CE6", p =>
    {
        var s = p.S.Behavior;

        p.Group("Place on Screen", "The island always opens toward the middle of the screen. On the left or right side the small pill stands upright. If a top position covers window buttons, turn on Step aside over maximized title bars in Behavior.");
        var picker = new PlacementPicker(s, p.Changer());
        p.Block(picker, "position placement place top bottom left right side center corner");
        p.Segmented("Style", "Attached joins the island to the edge of the screen, like a notch.", () => s.AttachedToEdge, v =>
        {
            s.AttachedToEdge = v;
            picker.Refresh();
        }, (false, "Floating"), (true, "Attached"));

        p.Group("Spacing");
        p.Slider("Gap from the top or bottom", null, () => s.TopOffset, v => s.TopOffset = (float)v, 0, 48, 1, v => PageBuilder.Format(v, " px"))
            .When(() => !s.AttachedToEdge && !s.IsSide);
        p.Slider("Gap from the side", null, () => s.SideOffset, v => s.SideOffset = (float)v, 0, 120, 1, v => PageBuilder.Format(v, " px"))
            .When(() => !s.IsCenter && !(s.IsSide && s.AttachedToEdge));
        p.Slider("Shift left or right", "Moves it away from the exact middle.", () => s.HorizontalOffset, v => s.HorizontalOffset = (float)v, -600, 600, 5, v => PageBuilder.Format(v, " px"))
            .When(() => s.IsCenter);
        p.Slider("Shift up or down", "Moves it away from the exact middle.", () => s.VerticalOffset, v => s.VerticalOffset = (float)v, -600, 600, 5, v => PageBuilder.Format(v, " px"))
            .When(() => s.IsSide);

        p.Group("Display");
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
    });
}
