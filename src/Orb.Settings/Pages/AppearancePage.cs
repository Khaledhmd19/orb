using System.Windows.Media;
using Orb.Core;

namespace Orb.Settings.Pages;

internal static class AppearancePage
{
    public static SettingsPage Create(PageBuilder b, Action rebuild) => b.Build("appearance", "Appearance", "", "#0A84FF", p =>
    {
        var a = p.S.Appearance;

        p.Group("Language", "Changes the island and this window. Arabic also flips the layout to read from right to left.");
        p.Choice("Language", null, () => p.S.Language, v =>
        {
            if (p.S.Language == v) return;
            p.S.Language = v;
            rebuild();
        },
        [
            (AppLanguage.System, "Same as Windows"),
            (AppLanguage.English, "English"),
            (AppLanguage.Arabic, "العربية"),
        ]);

        p.Group("Accent", "Album Art pulls the dominant colour from whatever is playing.");
        p.Segmented("Accent colour", null, () => a.AccentSource, v => a.AccentSource = v,
            (AccentSource.AlbumArt, "Album Art"), (AccentSource.System, "System"), (AccentSource.Custom, "Custom"));
        p.Color("Custom accent", null, () => a.AccentColor, v => a.AccentColor = v)
            .When(() => a.AccentSource == AccentSource.Custom);

        p.Group("Shape");
        p.Segmented("Corner style", "Squircle uses Apple's continuous curvature.", () => a.CornerStyle, v => a.CornerStyle = v,
            (CornerStyle.Squircle, "Squircle"), (CornerStyle.Round, "Round"));
        p.Slider("Size", "Scales the whole island.", () => a.Scale, v => a.Scale = (float)v, 0.7, 1.5, 0.05, v => PageBuilder.Format(v, "×", 2));
        p.Slider("Idle width", null, () => a.IdleWidth, v => a.IdleWidth = (float)v, 60, 260, 2, v => PageBuilder.Format(v, " px"));
        p.Slider("Idle height", null, () => a.IdleHeight, v => a.IdleHeight = (float)v, 20, 56, 1, v => PageBuilder.Format(v, " px"));
        p.Slider("Expanded width", null, () => a.ExpandedWidth, v => a.ExpandedWidth = (float)v, 320, 680, 4, v => PageBuilder.Format(v, " px"));

        p.Group("Typography");
        var fonts = Fonts.SystemFontFamilies
            .Select(f => f.Source)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (!fonts.Contains(a.FontFamily, StringComparer.OrdinalIgnoreCase)) fonts.Insert(0, a.FontFamily);
        p.Choice("Font", "Any font installed on this PC.", () => a.FontFamily, v => a.FontFamily = v,
            fonts.Select(f => (f, f)).ToList(), 230);

        p.Group("Motion", "Reduced swaps springs for quick fades.");
        p.Choice("Animation style", null, () => a.Motion, v => a.Motion = v,
        [
            (MotionStyle.Apple, "Apple"),
            (MotionStyle.Gentle, "Gentle"),
            (MotionStyle.Bouncy, "Bouncy"),
            (MotionStyle.Snappy, "Snappy"),
            (MotionStyle.Reduced, "Reduced motion"),
        ]);
        p.Slider("Opening speed", "Higher is faster.", () => a.MotionSpeed, v =>
        {
            a.CloseSpeed ??= a.MotionSpeed;
            a.MotionSpeed = (float)v;
        }, 0.25, 3, 0.05, v => PageBuilder.Format(v, "×", 2));
        p.Slider("Closing speed", "Higher is faster.", () => a.CloseSpeed ?? a.MotionSpeed, v => a.CloseSpeed = (float)v, 0.25, 3, 0.05, v => PageBuilder.Format(v, "×", 2));
        p.Preview("Try it", null, ("Open and close", "motion"));
    });
}
