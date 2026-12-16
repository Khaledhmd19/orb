using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Orb.Core;
using Orb.Settings.Controls;
using Orb.Settings.Services;

namespace Orb.Settings.Pages;

internal sealed class PageBuilder
{
    private readonly Func<string> _query;
    private SettingsPage? _page;
    private SettingsGroup? _group;

    public PageBuilder(SettingsService settings, OrbClient client, Func<string> query)
    {
        Settings = settings;
        Client = client;
        _query = query;
    }

    public SettingsService Settings { get; }

    public OrbClient Client { get; }

    public OrbSettings S => Settings.Current;

    private SettingsPage Page => _page ?? throw new InvalidOperationException("No page");

    public SettingsPage Build(string key, string title, string glyph, string tile, Action<PageBuilder> build)
    {
        title = L.T(title);
        _page = new SettingsPage(key, title, glyph, tile);
        _group = null;
        var heading = Ui.Text(title, 26, "TextPrimaryBrush", FontWeights.Bold);
        heading.FontFamily = Ui.DisplayFont;
        heading.Margin = new Thickness(2, 0, 0, 18);
        _page.Root.Children.Add(heading);
        build(this);
        var page = _page;
        page.Refresh();
        _page = null;
        return page;
    }

    public Action Changer()
    {
        var page = Page;
        return () =>
        {
            Settings.Touch();
            page.Refresh(_query());
        };
    }

    public PageBuilder Group(string? header = null, string? caption = null, Func<bool>? visibleWhen = null)
    {
        header = header is null ? null : L.T(header);
        var container = new StackPanel { Margin = new Thickness(0, 0, 0, 22) };
        if (header is not null)
        {
            var title = Ui.Text(header, 13, "TextPrimaryBrush", FontWeights.SemiBold);
            title.Margin = new Thickness(4, 0, 0, 7);
            container.Children.Add(title);
        }

        var rows = new StackPanel();
        var card = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Child = rows,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 3, ShadowDepth = 0.5, Direction = 270, Opacity = 0.05 },
        };
        card.Res(Border.BackgroundProperty, "CardBrush").Res(Border.BorderBrushProperty, "CardBorderBrush");
        container.Children.Add(card);

        if (caption is not null)
        {
            var text = Ui.Text(L.T(caption), 12, "TextSecondaryBrush");
            text.TextWrapping = TextWrapping.Wrap;
            text.TextTrimming = TextTrimming.None;
            text.Margin = new Thickness(4, 7, 4, 0);
            container.Children.Add(text);
        }

        _group = new SettingsGroup(header, container, rows) { VisibleWhen = visibleWhen };
        Page.Groups.Add(_group);
        Page.Root.Children.Add(container);
        return this;
    }

    public void Element(FrameworkElement element, Func<bool>? visibleWhen = null)
    {
        Page.Root.Children.Add(element);
        if (visibleWhen is not null) Page.Conditional.Add((element, visibleWhen));
    }

    public SettingsRow Row(string label, string? description, FrameworkElement? control)
    {
        var group = _group ?? Group()._group!;
        var grid = new Grid { MinHeight = 44 };
        var separator = new Rectangle { Height = 1, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(14, 0, 0, 0) };
        separator.Res(Shape.FillProperty, "SeparatorBrush");

        var inner = new Grid { Margin = new Thickness(14, 9, 14, 9) };
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(Ui.Text(L.T(label), 13.5));
        if (description is not null)
        {
            var desc = Ui.Text(L.T(description), 12, "TextSecondaryBrush");
            desc.TextWrapping = TextWrapping.Wrap;
            desc.TextTrimming = TextTrimming.None;
            desc.Margin = new Thickness(0, 2, 0, 0);
            labels.Children.Add(desc);
        }
        inner.Children.Add(labels);

        if (control is not null)
        {
            control.VerticalAlignment = VerticalAlignment.Center;
            control.HorizontalAlignment = HorizontalAlignment.Right;
            control.Margin = new Thickness(20, 0, 0, 0);
            Grid.SetColumn(control, 1);
            inner.Children.Add(control);
        }

        grid.Children.Add(inner);
        grid.Children.Add(separator);
        group.RowsPanel.Children.Add(grid);
        var row = new SettingsRow(grid, separator, L.Rtl ? $"{label} {description} {L.T(label)} {L.T(description ?? "")}" : $"{label} {description}");
        group.Rows.Add(row);
        return row;
    }

    public SettingsRow Block(FrameworkElement content, string searchText)
    {
        var group = _group ?? Group()._group!;
        var grid = new Grid();
        var separator = new Rectangle { Height = 1, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(14, 0, 0, 0) };
        separator.Res(Shape.FillProperty, "SeparatorBrush");
        content.Margin = new Thickness(14, 12, 14, 12);
        grid.Children.Add(content);
        grid.Children.Add(separator);
        group.RowsPanel.Children.Add(grid);
        var row = new SettingsRow(grid, separator, searchText);
        group.Rows.Add(row);
        return row;
    }

    public SettingsRow Toggle(string label, string? description, Func<bool> get, Action<bool> set)
    {
        var toggle = new ToggleButton { Style = Ui.Style("SwitchStyle"), IsChecked = get() };
        var changed = Changer();
        toggle.Checked += (_, _) => { set(true); changed(); };
        toggle.Unchecked += (_, _) => { set(false); changed(); };
        return Row(label, description, toggle);
    }

    public SettingsRow Slider(string label, string? description, Func<double> get, Action<double> set, double min, double max, double step, Func<double, string> format)
    {
        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = Math.Clamp(get(), min, max),
            Width = 190,
            SmallChange = step,
            LargeChange = step,
            TickFrequency = step,
            IsSnapToTickEnabled = true,
        };
        if (min < 0) slider.FlowDirection = FlowDirection.LeftToRight;
        var value = Ui.Text(format(slider.Value), 12.5, "TextSecondaryBrush");
        var valueRtl = L.HasRtl(value.Text);
        value.Width = 58;
        value.FlowDirection = Ui.Flow(valueRtl);
        value.TextAlignment = L.Rtl && !valueRtl ? TextAlignment.Left : TextAlignment.Right;
        value.VerticalAlignment = VerticalAlignment.Center;
        value.FontFeatures();
        var changed = Changer();
        slider.ValueChanged += (_, e) =>
        {
            set(e.NewValue);
            value.Text = format(e.NewValue);
            changed();
        };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(slider);
        panel.Children.Add(value);
        return Row(label, description, panel);
    }

    public SettingsRow Segmented<T>(string label, string? description, Func<T> get, Action<T> set, params (T Value, string Text)[] options)
    {
        var current = get();
        var index = Array.FindIndex(options, o => EqualityComparer<T>.Default.Equals(o.Value, current));
        var control = new SegmentedControl(options.Select(o => L.T(o.Text)).ToList(), Math.Max(0, index));
        var changed = Changer();
        control.SelectionChanged += i => { set(options[i].Value); changed(); };
        return Row(label, description, control);
    }

    public SettingsRow Choice<T>(string label, string? description, Func<T> get, Action<T> set, IReadOnlyList<(T Value, string Text)> options, double width = 190)
    {
        var combo = new ComboBox { Width = width };
        foreach (var option in options) combo.Items.Add(L.T(option.Text));
        var current = get();
        var index = options.ToList().FindIndex(o => EqualityComparer<T>.Default.Equals(o.Value, current));
        combo.SelectedIndex = index;
        var changed = Changer();
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex < 0) return;
            set(options[combo.SelectedIndex].Value);
            changed();
        };
        return Row(label, description, combo);
    }

    public SettingsRow Color(string label, string? description, Func<string> get, Action<string> set)
    {
        var well = new ColorWell(OrbColor.Parse(get(), OrbColor.Black));
        var changed = Changer();
        well.ColorChanged += c => { set(c.ToHex()); changed(); };
        return Row(label, description, well);
    }

    public SettingsRow Stepper(string label, string? description, Func<int> get, Action<int> set, int min, int max, int step = 1)
    {
        var stepper = new NumberStepper(get(), min, max, step);
        var changed = Changer();
        stepper.ValueChanged += v => { set(v); changed(); };
        return Row(label, description, stepper);
    }

    public SettingsRow TextInput(string label, string? description, Func<string> get, Action<string> set, double width = 210)
    {
        var box = new TextBox { Width = width, Text = get() };
        var changed = Changer();
        box.TextChanged += (_, _) => { set(box.Text); changed(); };
        return Row(label, description, box);
    }

    public SettingsRow Password(string label, string? description, Func<string> get, Action<string> set, double width = 190)
    {
        var box = new PasswordBox { Width = width, Password = get() };
        var changed = Changer();
        box.PasswordChanged += (_, _) => { set(box.Password); changed(); };
        return Row(label, description, box);
    }

    public SettingsRow Actions(string label, string? description, params Button[] buttons)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var button in buttons)
        {
            button.Margin = new Thickness(8, 0, 0, 0);
            panel.Children.Add(button);
        }
        return Row(label, description, panel);
    }

    public SettingsRow Preview(string label, string? description, params (string Text, string Kind)[] previews)
    {
        var hint = Ui.Text(L.T("Orb isn't running"), 12, "TextSecondaryBrush");
        hint.Opacity = 0;
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.Margin = new Thickness(0, 0, 4, 0);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            hint.BeginAnimation(UIElement.OpacityProperty, Ui.Ease(0, 300));
        };

        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(hint);
        foreach (var (text, kind) in previews)
        {
            var button = Ui.Button(text, async () =>
            {
                var ok = await Client.PreviewAsync(kind);
                if (ok) return;
                hint.BeginAnimation(UIElement.OpacityProperty, Ui.Ease(1, 200));
                timer.Stop();
                timer.Start();
            });
            button.Margin = new Thickness(8, 0, 0, 0);
            panel.Children.Add(button);
        }
        return Row(label, description, panel);
    }

    public static string Format(double value, string unit, int decimals = 0)
    {
        var number = value.ToString("F" + decimals, CultureInfo.InvariantCulture);
        if (!L.Rtl) return number + unit;
        var local = L.T(unit);
        return local == unit ? $"{number}{unit}" : $"\u202A{number}\u202C{local}";
    }
}

internal static class TextBlockExtensions
{
    public static void FontFeatures(this TextBlock block)
    {
        Typography.SetNumeralAlignment(block, FontNumeralAlignment.Tabular);
    }
}
