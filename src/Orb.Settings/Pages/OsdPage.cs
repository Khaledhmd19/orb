namespace Orb.Settings.Pages;

internal static class OsdPage
{
    public static SettingsPage Create(PageBuilder b) => b.Build("osd", "Volume & Brightness", "", "#FF9500", p =>
    {
        var o = p.S.Osd;

        p.Group("Indicators", "Replacing the volume overlay takes over your volume keys while Orb runs. Quit Orb and Windows' own overlay comes back.");
        p.Toggle("Replace Windows volume overlay", null, () => o.ReplaceVolume, v => o.ReplaceVolume = v);
        p.Toggle("Show brightness changes", null, () => o.ShowBrightness, v => o.ShowBrightness = v);
        p.Toggle("Show microphone mute", null, () => o.ShowMicMute, v => o.ShowMicMute = v);
        p.Toggle("Show Caps Lock", null, () => o.ShowCapsLock, v => o.ShowCapsLock = v);
        p.Toggle("Show battery and charging", null, () => o.ShowBattery, v => o.ShowBattery = v);
        p.Toggle("Show Bluetooth devices", "Connects and battery levels for headphones.", () => o.ShowBluetooth, v => o.ShowBluetooth = v);

        p.Group("Timing");
        p.Slider("Display time", null, () => o.DurationMs, v => o.DurationMs = (int)v, 500, 5000, 100, v => PageBuilder.Format(v / 1000, " s", 1));
        p.Stepper("Volume step", "Percent per key press.", () => o.VolumeStep, v => o.VolumeStep = v, 1, 10);
        p.Preview("Try it", null, ("Volume", "volume"), ("Brightness", "brightness"), ("Battery", "battery"), ("Bluetooth", "bluetooth"));
    });
}
