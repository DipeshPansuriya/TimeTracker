namespace TimeTracker.Core;

/// <summary>A rectangle in physical screen pixels. Left/Top may be negative (monitors left of or above the primary).</summary>
public readonly record struct PixelRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;
    public int CenterX => Left + Width / 2;
    public int CenterY => Top + Height / 2;

    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
}

/// <summary>
/// Keeps the floating widget fully visible on the monitor it is on.
/// </summary>
/// <remarks>
/// <c>SystemParameters.WorkArea</c> only describes the primary display, so anything that
/// positioned the widget from it dragged the widget back to the primary monitor (or left it
/// off-screen once a secondary display was unplugged). This works from the list of every
/// monitor's work area instead. Pure pixel arithmetic, so it is testable without a screen.
/// </remarks>
public static class WidgetPlacement
{
    /// <summary>The work area the widget belongs to: the one holding its centre, else the nearest.</summary>
    public static PixelRect? AreaFor(IReadOnlyList<PixelRect> workAreas, PixelRect widget)
    {
        ArgumentNullException.ThrowIfNull(workAreas);
        if (workAreas.Count == 0) return null;

        foreach (var area in workAreas)
            if (area.Contains(widget.CenterX, widget.CenterY)) return area;

        return workAreas.MinBy(a => DistanceSquared(a, widget.CenterX, widget.CenterY));
    }

    /// <summary>
    /// Moves the widget the minimum needed to sit wholly inside its monitor's work area.
    /// With <paramref name="dockBottom"/> it is first re-anchored to the bottom edge, which is
    /// how the widget behaves when its height changes while parked above the taskbar.
    /// </summary>
    public static PixelRect Fit(
        IReadOnlyList<PixelRect> workAreas, PixelRect widget, bool dockBottom, int margin = 12)
    {
        if (AreaFor(workAreas, widget) is not { } area) return widget;

        var top = dockBottom ? area.Bottom - widget.Height - margin : widget.Top;

        // Max(area.Left, ...) last: if the widget is bigger than the monitor, pin top-left.
        var left = Math.Max(area.Left, Math.Min(widget.Left, area.Right - widget.Width));
        top = Math.Max(area.Top, Math.Min(top, area.Bottom - widget.Height));

        return widget with { Left = left, Top = top };
    }

    /// <summary>True when the widget sits on the bottom edge of its monitor (within <paramref name="tolerance"/> px).</summary>
    public static bool IsDockedToBottom(
        IReadOnlyList<PixelRect> workAreas, PixelRect widget, int tolerance = 24)
        => AreaFor(workAreas, widget) is { } area && widget.Bottom >= area.Bottom - tolerance;

    private static long DistanceSquared(PixelRect area, int x, int y)
    {
        long dx = Math.Max(Math.Max(area.Left - x, 0), x - (area.Right - 1));
        long dy = Math.Max(Math.Max(area.Top - y, 0), y - (area.Bottom - 1));
        return dx * dx + dy * dy;
    }
}
