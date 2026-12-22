using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TimeTracker.App.UiSmoke;

/// <summary>
/// Saves pictures and notes for a person to look at. They go to <c>TT_SCREENSHOT_DIR</c>
/// (uploaded as a CI artifact) or, without it, to a temp folder.
/// </summary>
internal static class Capture
{
    private static readonly string Dir = Directory.CreateDirectory(
        Environment.GetEnvironmentVariable("TT_SCREENSHOT_DIR") is { Length: > 0 } set
            ? set
            : Path.Join(Path.GetTempPath(), "tt-ui-screenshots")).FullName;

    public static void Note(string line)
        => File.AppendAllText(Path.Join(Dir, "observations.txt"), line + Environment.NewLine);

    /// <summary>A WPF window, rendered from its visual tree. Call on the UI thread.</summary>
    public static void Wpf(Window window, string name)
    {
        StaHost.Pump();
        window.UpdateLayout();
        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight),
            96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);

        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Join(Dir, name + ".png"));
        png.Save(file);
    }

    /// <summary>
    /// A Win32 window (the message boxes), copied off the screen, so it has to be on top.
    /// </summary>
    public static void Screen(AutomationElement window, string name)
    {
        var r = window.Current.BoundingRectangle;
        Assert.False(r.IsEmpty, "The pop-up has no rectangle.");
        using var bitmap = new Bitmap((int)r.Width, (int)r.Height);
        using var graphics = Graphics.FromImage(bitmap);

        // A box found the moment it is created is not drawn yet, and the screen still shows
        // whatever was there before. So copy until the strip behind its buttons is the plain
        // dialog colour, which also shows nothing is covering it at that point.
        var strip = System.Drawing.SystemColors.Control.ToArgb();
        var ready = SpinWait.SpinUntil(() =>
        {
            graphics.CopyFromScreen((int)r.X, (int)r.Y, 0, 0, bitmap.Size);
            return bitmap.GetPixel(20, bitmap.Height - 20).ToArgb() == strip;
        }, TimeSpan.FromSeconds(10));

        // Saved even when the check fails, so the artifact shows what was on screen instead.
        bitmap.Save(Path.Join(Dir, name + ".png"), ImageFormat.Png);
        Assert.True(ready, "The pop-up was never painted on top of the screen.");
    }
}
