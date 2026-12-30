using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace RaceOverlay;

internal sealed class HomeWindow : Window
{
    private static readonly Brush BackgroundColor = PanelView.Brush("#0C151E");
    private static readonly Brush Surface = PanelView.Brush("#142330");
    private static readonly Brush Field = PanelView.Brush("#223443");
    private static readonly Brush BorderColor = PanelView.Brush("#2A4050");
    private static readonly Brush Ink = PanelView.Brush("#F2F7FC");
    private static readonly Brush Muted = PanelView.Brush("#A5B6C5");
    private static readonly Brush Mint = PanelView.Brush("#87E9CE");

    private readonly LayoutStore store = new();
    private readonly TimingFeed feed = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(83) };
    private readonly DispatcherTimer save = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly Dictionary<Widget, OverlayWindow> windows = [];
    private readonly PanelSettings[] panels;
    private readonly StackPanel editor = new();
    private readonly StackPanel choices = new();
    private readonly TextBlock sessionStatus = new();
    private readonly TextBlock layoutStatus = new();
    private readonly TextBlock previewLabel = new();
    private readonly Button arrange = new();
    private readonly Border previewFrame = new();
    private readonly Viewbox previewScale = new() { StretchDirection = StretchDirection.DownOnly };
    private readonly Dictionary<string, TextBox> bounds = [];
    private PanelSettings selected;
    private PanelView preview;
    private bool editing;
    private bool hotkeyAvailable;
    private IntPtr handle;
    private IntPtr foreground;
    private int foregroundPid;
    private bool simulatorForeground;

    public HomeWindow()
    {
        panels = store.Load();
        selected = panels[0];
        preview = new PanelView(selected);
        Title = "Race Overlay";
        Width = 1130;
        Height = 800;
        MinWidth = 790;
        MinHeight = 580;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = BackgroundColor;
        Foreground = Ink;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;

        var page = new DockPanel { Margin = new Thickness(24) };

        var titlebar = new DockPanel { Margin = new Thickness(0, 0, 0, 17) };
        DockPanel.SetDock(titlebar, Dock.Top);
        page.Children.Add(titlebar);

        StyleButton(arrange, "Arrange on desktop", primary: true);
        arrange.Click += (_, _) => SetEditing(!editing);
        arrange.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(arrange, Dock.Right);
        titlebar.Children.Add(arrange);
        var heading = new StackPanel();
        heading.Children.Add(Label("Race Overlay", 30, Ink, true));
        sessionStatus.Foreground = Mint;
        sessionStatus.Margin = new Thickness(0, 5, 0, 0);
        heading.Children.Add(sessionStatus);
        titlebar.Children.Add(heading);

        layoutStatus.Foreground = Muted;
        layoutStatus.TextWrapping = TextWrapping.Wrap;
        layoutStatus.Margin = new Thickness(0, 12, 0, 0);
        DockPanel.SetDock(layoutStatus, Dock.Bottom);
        page.Children.Add(layoutStatus);

        var left = new DockPanel { Width = 205, Margin = new Thickness(0, 0, 18, 0) };
        DockPanel.SetDock(left, Dock.Left);
        page.Children.Add(left);
        var listTitle = Section("Overlays");
        DockPanel.SetDock(listTitle, Dock.Top);
        left.Children.Add(listTitle);
        left.Children.Add(choices);

        var main = new Grid();
        main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
        main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        page.Children.Add(main);
        var scroll = new ScrollViewer { Content = editor, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        editor.Margin = new Thickness(15, 0, 15, 15);
        main.Children.Add(Card(scroll));

        var previewStack = new StackPanel { Margin = new Thickness(15) };
        var previewCard = Card(previewStack);
        previewCard.Margin = new Thickness(14, 0, 0, 0);
        Grid.SetColumn(previewCard, 1);
        main.Children.Add(previewCard);
        previewLabel.Foreground = Muted;
        previewStack.Children.Add(Section("Preview"));
        previewStack.Children.Add(previewLabel);
        previewScale.Child = preview;
        previewFrame.Child = previewScale;
        previewFrame.Height = 300;
        previewFrame.Margin = new Thickness(0, 12, 0, 0);
        previewFrame.Background = BackgroundColor;
        previewFrame.CornerRadius = new CornerRadius(12);
        previewStack.Children.Add(previewFrame);
        Content = page;

        BuildChoices();
        BuildEditor();
        RefreshStatus();
        save.Tick += (_, _) => Save();
        timer.Tick += (_, _) => Tick();
        timer.Start();
        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle).AddHook(WindowMessage);
            hotkeyAvailable = Desktop.RegisterHotKey(handle, Desktop.EditHotkey, 0x4006, 0x4F);
            RefreshStatus();
        };
        Closed += (_, _) =>
        {
            timer.Stop();
            if (save.IsEnabled) Save();
            if (hotkeyAvailable) Desktop.UnregisterHotKey(handle, Desktop.EditHotkey);
            foreach (var window in windows.Values) window.Close();
            feed.Dispose();
        };
    }

    private void Tick()
    {
        var active = Desktop.GetForegroundWindow();
        if (active != foreground)
        {
            foreground = active;
            Desktop.GetWindowThreadProcessId(active, out foregroundPid);
            simulatorForeground = Desktop.IsSimulator(foregroundPid);
        }
        var layoutVisible = editing && (foregroundPid == Environment.ProcessId || simulatorForeground);
        var frame = feed.Latest;
        var desktopFrame = frame ?? (layoutVisible ? TimingFrame.Demo : null);

        foreach (var panel in panels)
        {
            var visible = panel.Enabled && (layoutVisible || simulatorForeground);
            if (visible && !windows.ContainsKey(panel.Widget))
            {
                EnsureReachable(panel);
                var window = new OverlayWindow(panel);
                window.LayoutChanged += () =>
                {
                    if (selected == panel) UpdateBounds();
                    MarkChanged();
                };
                windows.Add(panel.Widget, window);
            }
            if (windows.TryGetValue(panel.Widget, out var existing))
                existing.Display(visible, layoutVisible, desktopFrame);
        }

        // The editor shares the live renderer. Sample data is used whenever the sim is disconnected.
        if (IsVisible && WindowState != WindowState.Minimized)
            preview.Update(frame ?? TimingFrame.Demo, false);
        previewLabel.Text = frame is null ? "Sample session" : "Live session";
        preview.Width = selected.Width;
        preview.Height = selected.Height;
        sessionStatus.Text = frame is not null ? $"{frame.Track}  ·  {frame.Session}"
            : feed.Error is { } error ? $"Telemetry error · {error}" : "Waiting for iRacing telemetry";
    }

    private void BuildChoices()
    {
        choices.Children.Clear();
        foreach (var panel in panels)
        {
            var row = new DockPanel();
            var button = new Button();
            StyleButton(button, panel.Title, primary: selected == panel);
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Click += (_, _) =>
            {
                selected = panel;
                BuildChoices();
                BuildEditor();
                preview = new PanelView(selected);
                previewScale.Child = preview;
                Tick();
            };
            var enabled = new CheckBox
            {
                IsChecked = panel.Enabled, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 9, 0),
                ToolTip = $"Show {panel.Title}"
            };
            System.Windows.Automation.AutomationProperties.SetName(enabled, $"Show {panel.Title}");
            enabled.Click += (_, _) => { panel.Enabled = enabled.IsChecked == true; MarkChanged(); };
            DockPanel.SetDock(enabled, Dock.Left);
            row.Children.Add(enabled);
            row.Children.Add(button);
            row.Margin = new Thickness(0, 0, 0, 8);
            choices.Children.Add(row);
        }
    }

    private void BuildEditor()
    {
        editor.Children.Clear();
        bounds.Clear();
        var panel = selected;
        editor.Children.Add(Section(panel.Title));

        var fields = new WrapPanel();
        foreach (var name in panel.AvailableFields)
        {
            var check = new CheckBox
            {
                Content = name, Foreground = Ink, IsChecked = panel.Fields.Contains(name),
                Margin = new Thickness(0, 4, 13, 7)
            };
            fields.Children.Add(check);
            check.Click += (_, _) =>
            {
                if (check.IsChecked == true) panel.Fields.Add(name);
                else panel.Fields.Remove(name);
                if (fieldOrder is not null) fieldOrder.Items.Refresh();
                MarkChanged();
            };
        }
        editor.Children.Add(Label("Visible fields", 12, Muted, true));
        editor.Children.Add(fields);

        fieldOrder = null;
        if (panel.Widget is Widget.Relative)
        {
            editor.Children.Add(Label("Column order", 12, Muted, true));
            var order = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var controls = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
            var list = new ListBox { ItemsSource = panel.Fields, Height = 65 };
            fieldOrder = list;
            DockPanel.SetDock(controls, Dock.Right);
            foreach (var step in new[] { -1, 1 })
            {
                var button = new Button { Margin = new Thickness(0, 0, 0, 4) };
                StyleButton(button, step < 0 ? "Move up" : "Move down");
                button.Click += (_, _) =>
                {
                    var index = list.SelectedIndex;
                    if (index < 0 || index + step < 0 || index + step >= panel.Fields.Count) return;
                    (panel.Fields[index], panel.Fields[index + step]) = (panel.Fields[index + step], panel.Fields[index]);
                    list.Items.Refresh();
                    list.SelectedIndex = index + step;
                    MarkChanged();
                };
                controls.Children.Add(button);
            }
            order.Children.Add(controls);
            order.Children.Add(list);
            editor.Children.Add(order);
        }

        editor.Children.Add(Section("Appearance"));
        var appearance = new UniformGrid { Columns = 2 };
        appearance.Children.Add(Choice("Accent", ["Mint", "Amber", "Blue", "Rose"], panel.Accent, value => panel.Accent = value));
        appearance.Children.Add(Choice("Driver names", ["Full name", "Initial + last", "Last name"], panel.NameFormat, value => panel.NameFormat = value));
        appearance.Children.Add(Choice("Text size", ["11", "12", "14", "16", "18", "20", "22"], panel.FontSize.ToString(), value => panel.FontSize = int.Parse(value)));
        appearance.Children.Add(Choice("Timing decimals", ["1", "2", "3"], panel.Precision.ToString(), value => panel.Precision = int.Parse(value)));
        if (panel.Widget != Widget.HeadToHead)
            appearance.Children.Add(Choice("Max rows", ["3", "5", "7", "8", "9", "12", "16", "20"], panel.Rows.ToString(), value => panel.Rows = int.Parse(value)));
        if (panel.Widget == Widget.Pace)
            appearance.Children.Add(Choice("Laps to average", ["3", "5", "8", "10", "15", "20"], panel.Lookback.ToString(), value => panel.Lookback = int.Parse(value)));
        editor.Children.Add(appearance);

        var header = new CheckBox { Content = "Show title", IsChecked = panel.Header, Foreground = Ink, Margin = new Thickness(0, 2, 0, 8) };
        header.Click += (_, _) => { panel.Header = header.IsChecked == true; MarkChanged(); };
        editor.Children.Add(header);
        editor.Children.Add(Label("Background opacity", 12, Muted, true));
        var opacity = new Slider { Minimum = 15, Maximum = 100, Value = panel.Opacity * 100, TickFrequency = 5, IsSnapToTickEnabled = true };
        opacity.ValueChanged += (_, _) => { panel.Opacity = opacity.Value / 100; MarkChanged(); };
        System.Windows.Automation.AutomationProperties.SetName(opacity, "Background opacity");
        editor.Children.Add(opacity);

        editor.Children.Add(Section("Placement"));
        editor.Children.Add(Label("Desktop pixels · negative positions support monitors left or above", 11, Muted));
        var placement = new UniformGrid { Columns = 4 };
        foreach (var caption in new[] { "X", "Y", "Width", "Height" })
        {
            var input = new TextBox
            {
                Background = Field, BorderBrush = BorderColor, Foreground = Ink,
                Padding = new Thickness(7, 5, 7, 5)
            };
            System.Windows.Automation.AutomationProperties.SetName(input, caption);
            input.KeyDown += (_, e) => { if (e.Key == Key.Enter) ApplyBounds(); };
            bounds.Add(caption, input);
            placement.Children.Add(Labeled(caption, input));
        }
        editor.Children.Add(placement);
        var actions = new WrapPanel();
        var apply = new Button { Margin = new Thickness(0, 0, 6, 0) };
        StyleButton(apply, "Apply position");
        apply.Click += (_, _) => ApplyBounds();
        actions.Children.Add(apply);
        var center = new Button();
        StyleButton(center, "Center on this monitor");
        center.Click += (_, _) =>
        {
            if (Desktop.ForegroundMonitor() is not { } monitor) return;
            panel.X = monitor.Left + Math.Max(0, (monitor.Right - monitor.Left - panel.Width) / 2);
            panel.Y = monitor.Top + Math.Max(0, (monitor.Bottom - monitor.Top - panel.Height) / 2);
            PositionChanged();
        };
        actions.Children.Add(center);
        editor.Children.Add(actions);
        UpdateBounds();
    }

    private ListBox? fieldOrder;

    private void ApplyBounds()
    {
        if (!int.TryParse(bounds["X"].Text, out var x) || x is < -100000 or > 100000 ||
            !int.TryParse(bounds["Y"].Text, out var y) || y is < -100000 or > 100000 ||
            !int.TryParse(bounds["Width"].Text, out var w) || w is < 220 or > 7680 ||
            !int.TryParse(bounds["Height"].Text, out var h) || h is < 100 or > 4320)
        {
            layoutStatus.Text = "Enter whole-pixel coordinates, a width of 220–7680, and a height of 100–4320.";
            return;
        }

        var target = new PanelSettings { X = x, Y = y };
        if (!Desktop.IsVisibleOnDesktop(target))
        {
            layoutStatus.Text = "The panel’s top-left corner needs to be on a connected display.";
            return;
        }

        (selected.X, selected.Y, selected.Width, selected.Height) = (x, y, w, h);
        PositionChanged();
    }

    private void PositionChanged()
    {
        if (windows.TryGetValue(selected.Widget, out var window)) window.ApplyPlacement();
        UpdateBounds();
        MarkChanged();
    }

    private void UpdateBounds()
    {
        bounds["X"].Text = selected.X.ToString();
        bounds["Y"].Text = selected.Y.ToString();
        bounds["Width"].Text = selected.Width.ToString();
        bounds["Height"].Text = selected.Height.ToString();
    }

    private void EnsureReachable(PanelSettings panel)
    {
        if (Desktop.IsVisibleOnDesktop(panel) || Desktop.ForegroundMonitor() is not { } monitor) return;
        panel.X = monitor.Left + 36;
        panel.Y = monitor.Top + 60;
        if (panel == selected) UpdateBounds();
        MarkChanged();
    }

    private void MarkChanged()
    {
        save.Stop();
        save.Start();
    }

    private void Save()
    {
        save.Stop();
        store.Save(panels);
        RefreshStatus();
    }

    private void SetEditing(bool value)
    {
        editing = value;
        arrange.Content = editing ? "Lock overlays" : "Arrange on desktop";
        Tick();
        if (!editing && save.IsEnabled) Save();
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        var action = editing ? "Drag or resize the enabled overlays, then lock the layout."
            : "Locked · overlays appear over the active iRacing window.";
        var shortcut = hotkeyAvailable ? "  Ctrl+Shift+O toggles layout mode." : "  Use the layout button to toggle editing.";
        layoutStatus.Text = store.Error ?? action + shortcut;
    }

    private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == Desktop.Hotkey && wParam.ToInt32() == Desktop.EditHotkey)
        {
            handled = true;
            SetEditing(!editing);
        }
        return IntPtr.Zero;
    }

    private FrameworkElement Choice(string caption, string[] values, string value, Action<string> change)
    {
        var box = new ComboBox
        {
            ItemsSource = values, SelectedItem = value, Padding = new Thickness(7, 4, 7, 4)
        };
        System.Windows.Automation.AutomationProperties.SetName(box, caption);
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is not string selection) return;
            change(selection);
            MarkChanged();
        };
        return Labeled(caption, box);
    }

    private static StackPanel Labeled(string caption, UIElement control)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 3, 7, 8) };
        var label = Label(caption, 11, Muted);
        label.Margin = new Thickness(0, 0, 0, 3);
        stack.Children.Add(label);
        stack.Children.Add(control);
        return stack;
    }

    private static Border Card(UIElement child) => new()
    {
        Child = child, Background = Surface, BorderBrush = BorderColor,
        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12)
    };

    private static TextBlock Label(string text, double size, Brush color, bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = color,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
    };

    private static TextBlock Section(string text)
    {
        var label = Label(text, 16, Ink, true);
        label.Margin = new Thickness(0, 13, 0, 9);
        return label;
    }

    private static void StyleButton(Button button, string title, bool primary = false)
    {
        button.Content = title;
        button.Foreground = primary ? BackgroundColor : Ink;
        button.Background = primary ? Mint : Field;
        button.FontWeight = FontWeights.SemiBold;
        button.Padding = new Thickness(11, 7, 11, 7);
        button.BorderThickness = new Thickness(0);
        button.Cursor = Cursors.Hand;
        var chrome = new FrameworkElementFactory(typeof(Border));
        chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        chrome.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background")
            { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetBinding(MarginProperty, new System.Windows.Data.Binding("Padding")
            { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        content.SetBinding(HorizontalAlignmentProperty, new System.Windows.Data.Binding("HorizontalContentAlignment")
            { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        chrome.AppendChild(content);
        button.Template = new ControlTemplate(typeof(Button)) { VisualTree = chrome };
    }
}
