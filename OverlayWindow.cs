using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace RaceOverlay;

internal sealed class OverlayWindow : Window
{
    private readonly PanelSettings panel;
    private readonly PanelView view;
    private readonly Grid layoutHandles = new();
    private readonly DispatcherTimer dragTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private IntPtr handle;
    private Desktop.Point anchor;
    private (int X, int Y, int Width, int Height) initial;
    private bool resizing;

    public bool IsDragging => dragTimer.IsEnabled;
    public event Action? LayoutChanged;

    public OverlayWindow(PanelSettings panel)
    {
        this.panel = panel;
        Title = panel.Title;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = panel.Width;
        Height = panel.Height;

        var root = new Grid();
        view = new PanelView(panel);
        root.Children.Add(view);
        layoutHandles.Children.Add(Handle("↔  Move", false));
        layoutHandles.Children.Add(Handle("◢  Resize", true));
        layoutHandles.Visibility = Visibility.Collapsed;
        root.Children.Add(layoutHandles);
        Content = root;
        dragTimer.Tick += (_, _) => Drag();
        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle).AddHook(WindowMessage);
            Desktop.SetInput(handle, false);
            Desktop.Place(handle, panel);
        };
        Closed += (_, _) => dragTimer.Stop();
    }

    public void Display(bool show, bool editing, TimingFrame? frame)
    {
        if (show && !IsVisible)
        {
            Show();
            ApplyPlacement();
        }
        var handles = editing ? Visibility.Visible : Visibility.Collapsed;
        if (layoutHandles.Visibility != handles)
        {
            if (!editing) EndDrag();
            layoutHandles.Visibility = handles;
            Desktop.SetInput(handle, editing);
        }
        if (!show)
        {
            if (IsVisible) Hide();
            return;
        }
        view.Update(frame, editing);
    }

    public void ApplyPlacement()
    {
        if (handle != IntPtr.Zero) Desktop.Place(handle, panel);
    }

    private Border Handle(string text, bool resize)
    {
        var border = new Border
        {
            Child = new TextBlock { Text = text, Foreground = Brushes.Black, FontWeight = FontWeights.Bold, FontSize = 11 },
            Background = PanelView.Brush("#87E9CE"),
            Padding = new Thickness(9, 4, 9, 4),
            HorizontalAlignment = resize ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            VerticalAlignment = resize ? VerticalAlignment.Bottom : VerticalAlignment.Top,
            Cursor = resize ? Cursors.SizeNWSE : Cursors.SizeAll
        };
        border.MouseLeftButtonDown += (_, e) =>
        {
            if (!Desktop.GetCursorPos(out anchor)) return;
            initial = (panel.X, panel.Y, panel.Width, panel.Height);
            resizing = resize;
            dragTimer.Start();
            e.Handled = true;
        };
        return border;
    }

    private void Drag()
    {
        if (Desktop.GetAsyncKeyState(1) >= 0 || !Desktop.GetCursorPos(out var cursor))
        {
            EndDrag();
            return;
        }

        var dx = cursor.X - anchor.X;
        var dy = cursor.Y - anchor.Y;
        if (resizing)
        {
            panel.Width = Math.Clamp(initial.Width + dx, 220, 7680);
            panel.Height = Math.Clamp(initial.Height + dy, 100, 4320);
        }
        else
        {
            panel.X = initial.X + dx;
            panel.Y = initial.Y + dy;
        }
        ApplyPlacement();
    }

    private void EndDrag()
    {
        if (!dragTimer.IsEnabled) return;
        dragTimer.Stop();
        if (!Desktop.IsVisibleOnDesktop(panel))
        {
            panel.X = initial.X;
            panel.Y = initial.Y;
            ApplyPlacement();
        }
        LayoutChanged?.Invoke();
    }

    private static IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != Desktop.MouseActivate) return IntPtr.Zero;
        handled = true;
        return new IntPtr(3); // MA_NOACTIVATE, so the drag handle still receives the click.
    }
}
