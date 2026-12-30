using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RaceOverlay;

internal static class Desktop
{
    internal const int MouseActivate = 0x21;
    internal const int Hotkey = 0x312;
    internal const int EditHotkey = 1;
    private const int ExtendedStyle = -20;
    private const int NoActivate = 0x08000000;
    private const int Transparent = 0x20;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point { public int X, Y; }

    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int processId);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref Rect rect, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rect Monitor, Work; public int Flags; }

    public static Rect? ForegroundMonitor()
    {
        var monitor = MonitorFromWindow(GetForegroundWindow(), 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfo(monitor, ref info) ? info.Work : null;
    }

    public static bool IsVisibleOnDesktop(PanelSettings panel)
    {
        // Require the top-left drag handle to intersect a monitor.
        var rect = new Rect { Left = panel.X, Top = panel.Y, Right = panel.X + 90, Bottom = panel.Y + 26 };
        return MonitorFromRect(ref rect, 0) != IntPtr.Zero;
    }

    public static bool IsSimulator(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.ProcessName.StartsWith("iRacingSim", StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    public static void SetInput(IntPtr handle, bool editing)
    {
        var style = GetWindowLong(handle, ExtendedStyle) | NoActivate;
        SetWindowLong(handle, ExtendedStyle, editing ? style & ~Transparent : style | Transparent);
    }

    public static void Place(IntPtr handle, PanelSettings panel)
    {
        const uint noActivate = 0x10;
        const uint noOwnerZOrder = 0x200;
        SetWindowPos(handle, new IntPtr(-1), panel.X, panel.Y, panel.Width, panel.Height, noActivate | noOwnerZOrder);
    }
}
