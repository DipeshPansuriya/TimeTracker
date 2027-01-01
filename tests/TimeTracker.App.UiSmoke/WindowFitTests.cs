using System.Windows;
using System.Windows.Controls;

namespace TimeTracker.App.UiSmoke;

/// <summary>
/// On a short screen (small or scaled-up) a window stops at the work area, its content
/// scrolls and its buttons stay inside it. The work-area height is faked, so this runs the
/// same on any runner resolution.
/// </summary>
public sealed class WindowFitTests : IDisposable
{
    private const double Short = 420;

    public void Dispose()
    {
        StaHost.Run(() => ScreenFit.WorkAreaHeightOverride = null);
        StaHost.CloseWindows();
    }

    [Fact]
    public void SettingsWindow_keeps_save_and_cancel_on_a_short_screen() => StaHost.Run(() =>
    {
        using var data = new TestData();
        Check(new SettingsWindow(data.Model), "short-screen-settings", Short, "Save", "Cancel");
    });

    [Fact]
    public void ReviewWindow_keeps_its_buttons_on_a_short_screen() => StaHost.Run(() =>
    {
        using var data = new TestData();
        // Two seeded activities make this dialog shorter than Short, so it needs less room to scroll.
        Check(new ReviewWindow(data.Model), "short-screen-review", 260, "Complete day", "Keep working");
    });

    [Fact]
    public void EditActivityWindow_keeps_save_and_cancel_on_a_short_screen() => StaHost.Run(() =>
    {
        using var data = new TestData();
        var done = data.Model.Log.Activities.First(a => !a.IsRunning);
        Check(new EditActivityWindow(done), "short-screen-edit-activity", Short, "Save", "Cancel");
    });

    [Fact]
    public void SummaryWindow_keeps_close_on_a_short_screen() => StaHost.Run(() =>
    {
        using var data = new TestData();
        Check(new SummaryWindow(data.Model), "short-screen-summary", Short, "Close", "Export CSV");
    });

    private static void Check(Window window, string picture, double workArea, params string[] buttons)
    {
        ScreenFit.WorkAreaHeightOverride = workArea;
        window.ShowActivated = false;
        window.Show();
        StaHost.Pump();
        window.UpdateLayout();

        Assert.True(window.ActualHeight <= workArea, $"Window is {window.ActualHeight} high.");

        foreach (var text in buttons)
        {
            var button = Assert.Single(Descendants(window).OfType<Button>(), b => text.Equals(b.Content));
            var bounds = button.TransformToAncestor(window)
                .TransformBounds(new Rect(button.RenderSize));
            Assert.True(bounds.Height > 0 && bounds.Top >= 0 && bounds.Bottom <= window.ActualHeight,
                $"'{text}' is at {bounds.Top}..{bounds.Bottom} in a {window.ActualHeight} high window.");
        }

        var scroller = Assert.IsType<ScrollViewer>(window.FindName("Scroller"));
        Assert.True(scroller.ScrollableHeight > 0, "The content cannot scroll.");

        Capture.Wpf(window, picture);
        window.Close();
        StaHost.Pump();
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
        => LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>()
            .SelectMany(child => Descendants(child).Prepend(child));
}
