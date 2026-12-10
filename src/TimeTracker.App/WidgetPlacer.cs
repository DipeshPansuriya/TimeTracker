using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using TimeTracker.Core;
using Forms = System.Windows.Forms;

namespace TimeTracker.App;

/// <summary>
/// Keeps the widget on the monitor it is on (issue #1). Works in physical pixels through
/// Win32 so it is correct on mixed-DPI, multi-monitor desktops; the arithmetic lives in
/// <see cref="WidgetPlacement"/> where it is unit tested.
/// </summary>
internal sealed class WidgetPlacer
{
    private const uint SwpNoSize = 0x0001, SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010;

    private readonly Window _window;
    private bool _docked = true;     // starts parked above the taskbar, as before
    private bool _fitting;

    private WidgetPlacer(Window window) => _window = window;

    public static void Attach(Window window)
    {
        var placer = new WidgetPlacer(window);

        window.Loaded += (_, _) => placer.Refit(placer._docked);
        // Height changes (task row appears, etc.): stay on the same monitor, keep the
        // bottom anchor if it had one, never hang off an edge.
        window.SizeChanged += (_, _) => placer.Refit(placer._docked);
        // Dragging, including onto another monitor, only records whether it ended up docked.
        window.LocationChanged += (_, _) => { if (!placer._fitting) placer._docked = placer.IsDocked(); };

        void OnDisplayChanged(object? s, EventArgs e)
            => window.Dispatcher.BeginInvoke(() => placer.Refit(dockBottom: false));
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        window.Closed += (_, _) => SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
    }

    private static List<PixelRect> WorkAreas() =>
        [.. Forms.Screen.AllScreens.Select(s =>
            new PixelRect(s.WorkingArea.Left, s.WorkingArea.Top, s.WorkingArea.Width, s.WorkingArea.Height))];

    private bool TryGetRect(out IntPtr hwnd, out PixelRect rect)
    {
        hwnd = new WindowInteropHelper(_window).Handle;
        rect = default;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r)) return false;
        rect = new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        return true;
    }

    private bool IsDocked()
        => TryGetRect(out _, out var rect) && WidgetPlacement.IsDockedToBottom(WorkAreas(), rect);

    private void Refit(bool dockBottom)
    {
        if (!TryGetRect(out var hwnd, out var rect)) return;

        var fitted = WidgetPlacement.Fit(WorkAreas(), rect, dockBottom);
        if (fitted == rect) return;

        _fitting = true;
        try { SetWindowPos(hwnd, IntPtr.Zero, fitted.Left, fitted.Top, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate); }
        finally { _fitting = false; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
