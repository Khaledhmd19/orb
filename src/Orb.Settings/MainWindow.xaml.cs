using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Orb.Core;
using Orb.Settings.Controls;
using Orb.Settings.Pages;
using Orb.Settings.Services;

namespace Orb.Settings;

public partial class MainWindow : Window
{
    private readonly SettingsService _settings = new();
    private readonly OrbClient _client;
    private List<SettingsPage> _pages = [];
    private readonly Updater _updater = new();
    private Action _refreshUpdates = () => { };
    private FrameworkElement? _updateDot;
    private string _query = "";
    private bool _micaActive;

    public MainWindow(string? initialPage = null)
    {
        InitializeComponent();
        Title = App.WindowTitle;
        _client = new OrbClient(() => _settings.Current.LiveActivities.Port);

        MinimizeButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaximizeButton.Click += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        CloseButton.Click += (_, _) => Close();
        StateChanged += (_, _) => OnStateChanged();

        SearchBox.TextChanged += (_, _) => OnSearch();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && SearchBox.Text.Length > 0)
            {
                SearchBox.Clear();
                e.Handled = true;
            }
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                SearchBox.Focus();
                e.Handled = true;
            }
        };
        Nav.SelectionChanged += (_, _) => ShowSelected();

        _settings.Reloaded += () => Rebuild();
        ThemeManager.Changed += ApplyBackdrop;
        _updater.Changed += () => Dispatcher.BeginInvoke(OnUpdaterChanged);

        BuildPages();
        Nav.SelectedIndex = Math.Max(0, _pages.FindIndex(p => string.Equals(p.Key, initialPage, StringComparison.OrdinalIgnoreCase)));
        if (_settings.Current.Updates.Mode != UpdateMode.Manual && (UpdateState.Load().LastCheckUtc is not { } last || DateTime.UtcNow - last > TimeSpan.FromMinutes(30))) _ = _updater.CheckAsync();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyBackdrop();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _settings.Dispose();
        base.OnClosing(e);
    }

    private void ApplyBackdrop()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var source = HwndSource.FromHwnd(hwnd);
        if (source?.CompositionTarget is not null) source.CompositionTarget.BackgroundColor = Colors.Transparent;
        _micaActive = Native.TrySetBackdrop(hwnd, ThemeManager.IsDark);
        if (_micaActive)
        {
            Background = Brushes.Transparent;
            Sidebar.SetResourceReference(Border.BackgroundProperty, L.Rtl ? "SidebarFallbackBrush" : "SidebarBrush");
        }
        else
        {
            SetResourceReference(BackgroundProperty, "WindowFallbackBrush");
            Sidebar.SetResourceReference(Border.BackgroundProperty, "SidebarFallbackBrush");
        }
    }

    private void OnStateChanged()
    {
        var maximized = WindowState == WindowState.Maximized;
        RootGrid.Margin = maximized ? new Thickness(7) : new Thickness(0);
        MaximizeButton.Content = maximized ? "" : "";
    }

    private void BuildPages()
    {
        L.Apply(_settings.Current.Language);
        RootGrid.FlowDirection = Ui.Flow(L.Rtl);
        ApplyBackdrop();
        SearchPlaceholder.Text = L.T("Search");
        var builder = new PageBuilder(_settings, _client, () => _query);
        _pages =
        [
            AppearancePage.Create(builder, () => Dispatcher.BeginInvoke(Rebuild)),
            ThemesPage.Create(builder, () => Dispatcher.BeginInvoke(Rebuild)),
            PositionPage.Create(builder),
            BehaviorPage.Create(builder),
            MediaPage.Create(builder),
            OsdPage.Create(builder),
            NotificationsPage.Create(builder),
            LiveActivitiesPage.Create(builder),
            QuickActionsPage.Create(builder),
            ShortcutsPage.Create(builder),
            ToolsPage.Create(builder),
            EffectsPage.Create(builder, () => Dispatcher.BeginInvoke(Rebuild)),
            SharePage.Create(builder),
            AdvancedPage.Create(builder, _settings.Reset),
            UpdatesPage.Create(builder, _updater, out _refreshUpdates),
            AboutPage.Create(builder),
        ];

        Nav.Items.Clear();
        foreach (var page in _pages)
        {
            Nav.Items.Add(new ListBoxItem { Content = NavContent(page), Tag = page });
        }
        ApplyFilter();
        OnUpdaterChanged();
    }

    private void OnUpdaterChanged()
    {
        _refreshUpdates();
        if (_updateDot is not null) _updateDot.Visibility = _updater.HasUpdate ? Visibility.Visible : Visibility.Collapsed;
    }

    private FrameworkElement NavContent(SettingsPage page)
    {
        var tile = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(6),
            Background = new LinearGradientBrush(Lighten(Ui.Hex(page.Tile)), Ui.Hex(page.Tile), 90),
            Child = new TextBlock
            {
                Text = page.Glyph,
                FontFamily = Ui.IconFont,
                FontSize = 12,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        var title = new TextBlock
        {
            Text = page.Title,
            FontSize = 13.5,
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(tile);
        panel.Children.Add(title);
        if (page.Key == "updates")
        {
            _updateDot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center }.Res(Border.BackgroundProperty, "DangerBrush");
            panel.Children.Add(_updateDot);
        }
        return panel;
    }

    private static Color Lighten(Color c) => Color.FromRgb(
        (byte)Math.Min(255, c.R + 30),
        (byte)Math.Min(255, c.G + 30),
        (byte)Math.Min(255, c.B + 30));

    private void Rebuild()
    {
        var key = (Nav.SelectedItem as ListBoxItem)?.Tag is SettingsPage selected ? selected.Key : null;
        var offset = Scroller.VerticalOffset;
        PageHost.Content = null;
        BuildPages();
        var index = _pages.FindIndex(p => p.Key == key);
        Nav.SelectedIndex = Math.Max(0, index);
        ShowSelected(animate: false);
        Dispatcher.BeginInvoke(() => Scroller.ScrollToVerticalOffset(offset), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void OnSearch()
    {
        _query = SearchBox.Text.Trim();
        SearchPlaceholder.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        ListBoxItem? firstVisible = null;
        foreach (ListBoxItem item in Nav.Items)
        {
            var page = (SettingsPage)item.Tag;
            var visible = page.Matches(_query);
            item.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (visible) firstVisible ??= item;
            page.Refresh(_query);
        }

        if (Nav.SelectedItem is ListBoxItem selected && selected.Visibility != Visibility.Visible && firstVisible is not null)
        {
            Nav.SelectedItem = firstVisible;
        }
    }

    private void ShowSelected() => ShowSelected(animate: true);

    private void ShowSelected(bool animate)
    {
        if (Nav.SelectedItem is not ListBoxItem { Tag: SettingsPage page }) return;
        if (ReferenceEquals(PageHost.Content, page.Root)) return;
        page.Refresh(_query);
        PageHost.Content = page.Root;
        Scroller.ScrollToTop();
        if (!animate) return;
        PageHost.Opacity = 0;
        PageHost.BeginAnimation(OpacityProperty, Ui.Ease(1, 220));
        PageOffset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(320))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }
}
