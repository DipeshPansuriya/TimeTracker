using TimeTracker.Core;

namespace TimeTracker.Core.Tests;

public class WindowFitTests
{
    [Theory]
    [InlineData(728, 1.25, 582.4)]   // 1366x768 at 125%, taskbar taken off
    [InlineData(1040, 1.5, 693.333)] // 1080p at 150%
    [InlineData(1040, 1.0, 1040)]    // normal screen: far above every window
    public void Max_height_is_the_work_area_in_wpf_units(int pixels, double scale, double expected)
        => Assert.Equal(expected, WindowFit.MaxHeight(pixels, scale), 3);

    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(728, 0)]
    public void Unusable_screen_figures_leave_the_height_unlimited(int pixels, double scale)
        => Assert.Equal(double.PositiveInfinity, WindowFit.MaxHeight(pixels, scale));
}
