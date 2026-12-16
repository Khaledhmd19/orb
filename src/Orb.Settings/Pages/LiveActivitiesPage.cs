using System.Windows;
using System.Windows.Controls;
using Orb.Core;
using Orb.Settings.Controls;

namespace Orb.Settings.Pages;

internal static class LiveActivitiesPage
{
    public static SettingsPage Create(PageBuilder b) => b.Build("live", "Live Activities", "", "#34C759", p =>
    {
        var l = p.S.LiveActivities;

        p.Group(null, "Any app or script can show progress in the island, like Pluck downloads or a long build.");
        p.Toggle("Allow live activities", null, () => l.Enabled, v => l.Enabled = v);
        p.Stepper("Local port", "Orb only listens on this computer.", () => l.Port, v => l.Port = v, 1024, 65535);
        p.Toggle("Celebrate completion", "A short check mark when an activity finishes.", () => l.ShowCompletion, v => l.ShowCompletion = v);
        p.Preview("Try it", null, ("Activity", "activity"));

        p.Group("Send an Activity");
        var example = new TextBox
        {
            IsReadOnly = true,
            FlowDirection = FlowDirection.LeftToRight,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = Ui.MonoFont,
            FontSize = 12,
            Padding = new Thickness(10, 8, 10, 8),
            Text = Example(l.Port),
        };
        p.Block(example, "api curl example activity endpoint");
    });

    private static string Example(int port) =>
        $"curl -X POST {OrbApi.BaseUrl(port)}{OrbApi.ActivityRoute} -H \"Content-Type: application/json\" " +
        "-d \"{\\\"id\\\":\\\"build\\\",\\\"title\\\":\\\"Building\\\",\\\"progress\\\":0.4}\"";
}
