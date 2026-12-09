using TimeTracker.Core;

namespace TimeTracker.Core.Tests;

public sealed class WidgetPlacementTests
{
    // Primary 1920x1040 work area at the origin, secondary to its right, a third to its left.
    private static readonly PixelRect Primary = new(0, 0, 1920, 1040);
    private static readonly PixelRect Right = new(1920, 0, 1920, 1080);
    private static readonly PixelRect Left = new(-1280, 100, 1280, 900);
    private static readonly PixelRect[] Areas = [Primary, Right, Left];

    [Fact]
    public void AWidgetFullyInsideASecondaryMonitor_IsLeftWhereItIs()
    {
        var widget = new PixelRect(2500, 300, 300, 400);
        Assert.Equal(widget, WidgetPlacement.Fit(Areas, widget, dockBottom: false));
    }

    [Fact]
    public void AWidgetOnTheSecondaryMonitor_IsClampedToThatMonitorNotThePrimary()
    {
        // Centre is on the right-hand monitor, but it hangs off that monitor's right edge.
        var widget = new PixelRect(3700, 300, 300, 400);
        var fitted = WidgetPlacement.Fit(Areas, widget, dockBottom: false);

        Assert.Equal(Right.Right - 300, fitted.Left);
        Assert.Equal(300, fitted.Top);
    }

    [Fact]
    public void AWidgetLeftOnAMonitorThatWasUnplugged_ComesBackOntoTheNearestOne()
    {
        var gone = new PixelRect(5000, 200, 300, 400);
        var fitted = WidgetPlacement.Fit([Primary, Right], gone, dockBottom: false);

        Assert.Equal(Right.Right - 300, fitted.Left);
        Assert.True(fitted.Left >= Right.Left && fitted.Right <= Right.Right);
    }

    [Fact]
    public void ANegativeCoordinateMonitor_IsRespected()
    {
        var widget = new PixelRect(-1000, 150, 300, 400);
        Assert.Equal(widget, WidgetPlacement.Fit(Areas, widget, dockBottom: false));
    }

    [Fact]
    public void ATallerWidget_IsPulledUpOffTheBottomEdge()
    {
        var widget = new PixelRect(1500, 900, 300, 400);
        var fitted = WidgetPlacement.Fit(Areas, widget, dockBottom: false);

        Assert.Equal(Primary.Bottom - 400, fitted.Top);
    }

    [Fact]
    public void DockBottom_KeepsTheBottomEdgeAnchoredWithAMargin()
    {
        var widget = new PixelRect(1500, 200, 300, 400);
        var fitted = WidgetPlacement.Fit(Areas, widget, dockBottom: true, margin: 12);

        Assert.Equal(Primary.Bottom - 400 - 12, fitted.Top);
    }

    [Fact]
    public void IsDockedToBottom_IsTrueOnlyNearTheBottomOfItsOwnMonitor()
    {
        Assert.True(WidgetPlacement.IsDockedToBottom(Areas, new PixelRect(2000, 1080 - 400 - 12, 300, 400)));
        Assert.False(WidgetPlacement.IsDockedToBottom(Areas, new PixelRect(2000, 100, 300, 400)));
    }

    [Fact]
    public void WithNoMonitorsKnown_TheRectangleIsReturnedUnchanged()
    {
        var widget = new PixelRect(10, 10, 300, 400);
        Assert.Equal(widget, WidgetPlacement.Fit([], widget, dockBottom: true));
    }

    [Fact]
    public void AWidgetBiggerThanTheMonitor_PinsToTheTopLeft()
    {
        var small = new PixelRect(0, 0, 200, 200);
        var fitted = WidgetPlacement.Fit([small], new PixelRect(50, 50, 300, 400), dockBottom: false);

        Assert.Equal(0, fitted.Left);
        Assert.Equal(0, fitted.Top);
    }
}
