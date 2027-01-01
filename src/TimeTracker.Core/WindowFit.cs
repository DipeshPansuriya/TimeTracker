namespace TimeTracker.Core;

/// <summary>How tall a window may be on the screen it opens on.</summary>
public static class WindowFit
{
    /// <summary>
    /// The work-area height (screen less taskbar, in pixels) in WPF units at
    /// <paramref name="dpiScale"/>. Unusable figures give no limit.
    /// </summary>
    public static double MaxHeight(int workAreaPixels, double dpiScale)
        => workAreaPixels > 0 && dpiScale > 0 ? workAreaPixels / dpiScale : double.PositiveInfinity;
}
