using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Orb.Core;
using Orb.Settings.Controls;

namespace Orb.Settings.Pages;

internal static class AboutPage
{
    public static SettingsPage Create(PageBuilder b) => b.Build("about", "About", "", "#8E8E93", p =>
    {
        p.Element(Hero());

        p.Group();
        p.Actions("Settings folder", null, Ui.Button("Open", AdvancedPage.OpenFolder));
        var quitHint = Ui.Text("", 12, "TextSecondaryBrush");
        quitHint.VerticalAlignment = VerticalAlignment.Center;
        var quit = Ui.Button("Quit Orb", () => { }, "DangerButton");
        quit.Click += async (_, _) =>
        {
            var ok = await p.Client.QuitAsync();
            quitHint.Text = L.T(ok ? "Orb has quit." : "Orb isn't running.");
        };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(quitHint);
        quit.Margin = new Thickness(10, 0, 0, 0);
        panel.Children.Add(quit);
        p.Row("Quit Orb", "Stops the island until you start it again.", panel);
    });

    private static FrameworkElement Hero()
    {
        var orb = new Border
        {
            Width = 84,
            Height = 84,
            CornerRadius = new CornerRadius(42),
            Background = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.35, 0.3),
                Center = new Point(0.45, 0.4),
                RadiusX = 0.7,
                RadiusY = 0.7,
                GradientStops =
                {
                    new GradientStop(Ui.Hex("#9AD8FF"), 0),
                    new GradientStop(Ui.Hex("#5E5CE6"), 0.45),
                    new GradientStop(Ui.Hex("#1B1340"), 1),
                },
            },
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Direction = 270, Opacity = 0.3, Color = Ui.Hex("#5E5CE6") },
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var shine = new Border
        {
            Width = 44,
            Height = 22,
            CornerRadius = new CornerRadius(22, 22, 12, 12),
            Margin = new Thickness(0, 10, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Background = new LinearGradientBrush(Color.FromArgb(150, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90),
        };
        orb.Child = shine;

        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.1.0";
        var name = Ui.Text("Orb", 30, "TextPrimaryBrush", FontWeights.Bold);
        name.FontFamily = Ui.DisplayFont;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.Margin = new Thickness(0, 16, 0, 0);
        var ver = Ui.Text(L.F("Version {0}", version), 13, "TextSecondaryBrush");
        ver.HorizontalAlignment = HorizontalAlignment.Center;
        var desc = Ui.Text(L.T("A living island for Windows: media, notifications and live activities, right where your eyes already are."), 13, "TextSecondaryBrush");
        desc.TextWrapping = TextWrapping.Wrap;
        desc.TextTrimming = TextTrimming.None;
        desc.TextAlignment = TextAlignment.Center;
        desc.MaxWidth = 380;
        desc.Margin = new Thickness(0, 10, 0, 0);
        desc.HorizontalAlignment = HorizontalAlignment.Center;

        var stack = new StackPanel { Margin = new Thickness(0, 6, 0, 28) };
        stack.Children.Add(orb);
        stack.Children.Add(name);
        stack.Children.Add(ver);
        stack.Children.Add(desc);
        return stack;
    }
}
