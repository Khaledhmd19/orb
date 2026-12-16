using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Orb.Core;
using Orb.Settings.Controls;

namespace Orb.Settings.Pages;

internal static class UpdatesPage
{
    public static SettingsPage Create(PageBuilder b, Updater updater, out Action refresh)
    {
        var title = Ui.Text("", 15, "TextPrimaryBrush", FontWeights.SemiBold);
        title.TextWrapping = TextWrapping.Wrap;
        var detail = Ui.Text("", 12, "TextSecondaryBrush");
        detail.TextWrapping = TextWrapping.Wrap;
        detail.TextTrimming = TextTrimming.None;
        detail.Margin = new Thickness(0, 3, 0, 0);
        var fill = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left }.Res(Border.BackgroundProperty, "AccentBrush");
        var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 12, 0, 2), Child = fill }.Res(Border.BackgroundProperty, "TrackBrush");
        var check = Ui.Button("Check for updates", async () => await updater.CheckAsync());
        var install = Ui.Button("Update now", async () => await InstallAsync(updater), "AccentButton");
        var website = Ui.Button("Open website", () => Open(UpdateFeed.ReleasesPage));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 0, 0) };
        foreach (var button in new[] { website, check, install })
        {
            button.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(button);
        }
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(title);
        texts.Children.Add(detail);
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(buttons, 1);
        head.Children.Add(texts);
        head.Children.Add(buttons);
        var status = new StackPanel();
        status.Children.Add(head);
        status.Children.Add(track);
        var notes = new StackPanel();

        var page = b.Build("updates", "Updates", "", "#30B0C7", p =>
        {
            p.Group();
            p.Block(status, $"update version {L.T("Updates")}");

            p.Group("How to update");
            p.Choice("New versions", "Automatic installs them while you're away from the PC. Ask me first shows a message and waits for you.", () => p.S.Updates.Mode, v => p.S.Updates.Mode = v,
            [
                (UpdateMode.Automatic, "Automatic"),
                (UpdateMode.Notify, "Ask me first"),
                (UpdateMode.Manual, "Only when I check"),
            ], 200);

            p.Group("What's new");
            p.Block(notes, $"changes {L.T("What's new")}").When(() => notes.Children.Count > 0);
        });

        void Refresh()
        {
            var stage = updater.Stage;
            var busy = stage is UpdateStage.Checking or UpdateStage.Downloading or UpdateStage.Installing;
            var current = Updater.Current.ToString(3);
            var latest = updater.Manifest?.Version ?? current;
            var checkedUtc = UpdateState.Load().LastCheckUtc;
            title.Text = stage switch
            {
                UpdateStage.Checking => L.T("Checking for updates…"),
                UpdateStage.Downloading => L.F("Downloading Orb {0}…", latest),
                UpdateStage.Installing => L.F("Installing Orb {0}…", latest),
                _ when updater.HasUpdate => L.F("Orb {0} is available", latest),
                _ when checkedUtc is not null => L.T("Orb is up to date"),
                _ => L.F("Version {0}", current),
            };
            detail.Text = updater.Error is { } error ? L.T(error)
                : stage == UpdateStage.Installing ? L.T("Orb closes for a moment and comes back by itself.")
                : updater.HasUpdate ? L.F("You have version {0}.", current)
                : checkedUtc is { } at ? L.F("Version {0}. Last checked {1}.", current, at.ToLocalTime().ToString("g", L.Culture))
                : L.T("Not checked yet.");
            track.Visibility = stage is UpdateStage.Downloading or UpdateStage.Installing ? Visibility.Visible : Visibility.Collapsed;
            fill.Width = Math.Max(0, track.ActualWidth * (stage == UpdateStage.Installing ? 1 : updater.Progress));
            check.IsEnabled = !busy;
            install.IsEnabled = !busy;
            install.Visibility = updater.HasUpdate && Updater.IsInstalled ? Visibility.Visible : Visibility.Collapsed;
            check.Visibility = updater.HasUpdate && stage != UpdateStage.Failed ? Visibility.Collapsed : Visibility.Visible;
            website.Visibility = updater.HasUpdate && (!Updater.IsInstalled || stage == UpdateStage.Failed) ? Visibility.Visible : Visibility.Collapsed;
            ShowNotes(notes, updater.HasUpdate ? updater.NewReleases : updater.CurrentRelease is { } release ? [release] : []);
            page.Refresh();
        }

        track.SizeChanged += (_, _) => fill.Width = Math.Max(0, track.ActualWidth * (updater.Stage == UpdateStage.Installing ? 1 : updater.Progress));
        refresh = Refresh;
        Refresh();
        return page;
    }

    private static async Task InstallAsync(Updater updater)
    {
        if (updater.Stage != UpdateStage.Ready && !await updater.DownloadAsync()) return;
        updater.Install(openSettings: true, startApp: IsRunning());
    }

    private static bool IsRunning()
    {
        var running = Process.GetProcessesByName("Orb");
        foreach (var process in running) process.Dispose();
        return running.Length > 0;
    }

    private static void Open(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception)
        {
        }
    }

    private static void ShowNotes(StackPanel host, IReadOnlyList<UpdateRelease> releases)
    {
        var key = string.Join('|', releases.Select(r => r.Version));
        if (host.Tag as string == key) return;
        host.Tag = key;
        host.Children.Clear();
        foreach (var release in releases)
        {
            var heading = Ui.Text(L.F("Version {0}", release.Version) + (release.Date is null ? "" : $"  ·  {release.Date}"), 13.5, "TextPrimaryBrush", FontWeights.SemiBold);
            heading.Margin = new Thickness(0, host.Children.Count > 0 ? 16 : 0, 0, 4);
            host.Children.Add(heading);
            var list = new StackPanel { FlowDirection = Ui.Flow(release.Notes.Any(L.HasRtl)) };
            foreach (var note in release.Notes)
            {
                var line = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var dot = Ui.Text("•", 13, "TextSecondaryBrush");
                dot.Margin = new Thickness(0, 0, 8, 0);
                DockPanel.SetDock(dot, Dock.Left);
                line.Children.Add(dot);
                var text = Ui.Text(note, 13, "TextSecondaryBrush");
                text.TextWrapping = TextWrapping.Wrap;
                text.TextTrimming = TextTrimming.None;
                line.Children.Add(text);
                list.Children.Add(line);
            }
            host.Children.Add(list);
        }
    }
}
