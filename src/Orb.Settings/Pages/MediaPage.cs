using Orb.Core;
using Orb.Settings.Controls;

namespace Orb.Settings.Pages;

internal static class MediaPage
{
    public static SettingsPage Create(PageBuilder b) => b.Build("media", "Media", "", "#FF2D55", p =>
    {
        var m = p.S.Media;

        p.Group("Now Playing", "Works with any app that reports to Windows media controls: Spotify, browsers, YouTube Music, Windows Media Player and more.");
        p.Toggle("Show media", null, () => m.Enabled, v => m.Enabled = v);
        p.Toggle("Show title in compact island", null, () => m.ShowTitleInCompact, v => m.ShowTitleInCompact = v);
        p.Toggle("Show source app", null, () => m.ShowSourceApp, v => m.ShowSourceApp = v);
        p.Toggle("Peek on track change", null, () => m.AutoExpandOnTrackChange, v => m.AutoExpandOnTrackChange = v);
        p.Slider("Peek duration", null, () => m.TrackChangePeekMs, v => m.TrackChangePeekMs = (int)v, 500, 8000, 100, v => PageBuilder.Format(v / 1000, " s", 1))
            .When(() => m.AutoExpandOnTrackChange);
        p.Preview("Try it", null, ("Now Playing", "media"), ("Track Change", "track"));

        p.Group("Lyrics", "Off by default. When on, Orb sends the song's title, artist and length to lrclib.net to look up the words. Not every song has them.");
        p.Toggle("Show lyrics", null, () => m.Lyrics, v => m.Lyrics = v);
        p.Toggle("Show the current line in the compact island", "Takes the place of the song title.", () => m.LyricsInCompact, v => m.LyricsInCompact = v).When(() => m.Lyrics);

        p.Group("App Volume", "Change the volume of each app from the island.");
        p.Preview("Try it", null, ("Open app volume", "mixer"));

        p.Group("Visualizer");
        p.Segmented("Style", null, () => m.Visualizer, v => m.Visualizer = v,
            (VisualizerStyle.Bars, "Bars"), (VisualizerStyle.Wave, "Wave"), (VisualizerStyle.Dots, "Dots"), (VisualizerStyle.Off, "Off"));
        p.Segmented("Colour", null, () => m.VisualizerColor, v => m.VisualizerColor = v,
            (VisualizerColor.Accent, "Accent"), (VisualizerColor.Rainbow, "Rainbow"), (VisualizerColor.Foreground, "Mono"))
            .When(() => m.Visualizer != VisualizerStyle.Off);
        p.Stepper("Bars", null, () => m.VisualizerBars, v => m.VisualizerBars = v, 3, 16)
            .When(() => m.Visualizer != VisualizerStyle.Off);
        p.Slider("Sensitivity", null, () => m.VisualizerSensitivity, v => m.VisualizerSensitivity = (float)v, 0.2, 3, 0.05, v => PageBuilder.Format(v, "×", 2))
            .When(() => m.Visualizer != VisualizerStyle.Off);

        p.Group("Hidden Sources", "Apps listed here never take over the island. Use the app's name or ID, e.g. msedge or Spotify.");
        p.Block(new ListEditor(() => m.HiddenSources, p.Changer(), "No hidden sources.", "App name or ID"), "hidden sources apps ignore");

        p.Group("VLC", "VLC 3 doesn't report to Windows media controls. Turn on its web interface in VLC: Tools › Preferences › Show All › Interface › Main interfaces › Web, then set a password under Lua.");
        p.Toggle("Connect to VLC", null, () => m.VlcEnabled, v => m.VlcEnabled = v);
        p.Stepper("Port", null, () => m.VlcPort, v => m.VlcPort = v, 1, 65535).When(() => m.VlcEnabled);
        p.Password("Password", "Required. Orb connects only once this matches VLC's web password.", () => m.VlcPassword, v => m.VlcPassword = v).When(() => m.VlcEnabled);
    });
}
