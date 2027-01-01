using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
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

    /// <summary>A picture already drawn, such as the tray menu.</summary>
    public static void Bitmap(Bitmap bitmap, string name)
        => bitmap.Save(Path.Join(Dir, name + ".png"), ImageFormat.Png);

    /// <summary>
    /// A Win32 window (the message boxes), painted by itself, so it does not matter what
    /// covers it. Best effort: a missing or black picture is written to the notes and never
    /// fails the test.
    /// </summary>
    public static void PopUp(AutomationElement window, string name)
    {
        try
        {
            var size = window.Current.BoundingRectangle;
            var hwnd = new IntPtr(window.Current.NativeWindowHandle);
            using var bitmap = new Bitmap((int)size.Width, (int)size.Height);

            // A box found the moment it is created has a title bar but a still black inside,
            // so print until the strip behind its buttons has been painted.
            var painted = SpinWait.SpinUntil(() =>
            {
                using var graphics = Graphics.FromImage(bitmap);
                var hdc = graphics.GetHdc();
                var printed = PrintWindow(hwnd, hdc, 2 /* PW_RENDERFULLCONTENT */);
                graphics.ReleaseHdc(hdc);
                var strip = bitmap.GetPixel(20, bitmap.Height - 20);
                return printed && strip.R + strip.G + strip.B > 0;
            }, TimeSpan.FromSeconds(10));

            bitmap.Save(Path.Join(Dir, name + ".png"), ImageFormat.Png);
            if (!painted) Note($"PICTURE BLACK: {name}.png, the pop-up was never painted.");
        }
        catch (Exception e) when (e is ElementNotAvailableException or ArgumentException
                                    or ExternalException or OverflowException)
        {
            Note($"PICTURE MISSING: {name}.png, {e.Message}");
        }
    }

    // No managed API renders another window's contents; a screen copy shows whatever covers it.
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
}
