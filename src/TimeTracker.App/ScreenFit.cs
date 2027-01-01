using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using TimeTracker.Core;
using Forms = System.Windows.Forms;

namespace TimeTracker.App;

/// <summary>
/// Keeps a window no taller than the work area of the screen it opens on, and inside it.
/// The window's own layout decides what scrolls.
/// </summary>
public static class ScreenFit
{
    /// <summary>For tests: stands in for the work-area height, in WPF units.</summary>
    public static double? WorkAreaHeightOverride { get; set; }

    public static void Attach(Window window)
    {
        window.SourceInitialized += (_, _) =>
        {
            // A dialog opens over its owner, so the owner's screen is the one that counts.
            var anchor = new WindowInteropHelper(window.Owner ?? window).Handle;
            window.MaxHeight = WorkAreaHeightOverride ?? WindowFit.MaxHeight(
                Forms.Screen.FromHandle(anchor).WorkingArea.Height,
                VisualTreeHelper.GetDpi(window).DpiScaleY);
        };

        // Centring can run before the height is capped, which would leave an edge off screen.
        window.Loaded += (_, _) => MoveInside(window);
        window.SizeChanged += (_, _) => { if (window.IsLoaded) MoveInside(window); };
    }

    private static void MoveInside(Window window)
    {
        if (window.WindowState != WindowState.Normal) return;

        var screen = Forms.Screen.FromHandle(new WindowInteropHelper(window).Handle).WorkingArea;
        var scale = VisualTreeHelper.GetDpi(window).DpiScaleY;
        double top = screen.Top / scale, bottom = screen.Bottom / scale;

        var fitted = Math.Max(top, Math.Min(window.Top, bottom - window.ActualHeight));
        if (fitted < window.Top) window.Top = fitted;
    }
}
