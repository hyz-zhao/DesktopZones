using DesktopZones.Core.Geometry;

namespace DesktopZones.Desktop.Tests;

public sealed class DesktopLayerGeometryTests
{
    [Fact]
    public void ClipToMonitor_ClipsBoundsUsingNegativeCoordinates()
    {
        var zoneBounds = new PixelRect(-300, -200, 1000, 700);
        var monitorBounds = new PixelRect(0, -135, 1920, 1080);

        var result = DesktopLayerGeometry.ClipToMonitor(zoneBounds, monitorBounds);

        Assert.Equal(new PixelRect(0, -135, 700, 635), result);
    }

    [Fact]
    public void ClipToMonitor_KeepsBoundsWhenFullyInsideMonitor()
    {
        var zoneBounds = new PixelRect(40, 50, 300, 200);
        var monitorBounds = new PixelRect(0, -135, 1920, 1080);

        var result = DesktopLayerGeometry.ClipToMonitor(zoneBounds, monitorBounds);

        Assert.Equal(zoneBounds, result);
    }

    [Fact]
    public void ClipToMonitor_ReturnsNullWhenBoundsDoNotOverlap()
    {
        var zoneBounds = new PixelRect(2000, 0, 100, 100);
        var monitorBounds = new PixelRect(0, 0, 1920, 1080);

        var result = DesktopLayerGeometry.ClipToMonitor(zoneBounds, monitorBounds);

        Assert.Null(result);
    }

    [Fact]
    public void ToMonitorLocal_SupportsSecondaryMonitorWithNegativeY()
    {
        var monitorBounds = new PixelRect(1920, -135, 1707, 1067);
        var clippedBounds = new PixelRect(2000, -100, 300, 200);

        var result = DesktopLayerGeometry.ToMonitorLocal(clippedBounds, monitorBounds);

        Assert.Equal(new PixelRect(80, 35, 300, 200), result);
    }

    [Fact]
    public void ToDipRect_ConvertsPhysicalPixelsUsingPerAxisScale()
    {
        var localBounds = new PixelRect(100, 50, 500, 250);

        var result = DesktopLayerGeometry.ToDipRect(localBounds, 1.25, 1.5);

        Assert.Equal(80.0, result.X, 6);
        Assert.Equal(100.0 / 3.0, result.Y, 6);
        Assert.Equal(400.0, result.Width, 6);
        Assert.Equal(500.0 / 3.0, result.Height, 6);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-0.25)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ToDipRect_ThrowsForInvalidHorizontalScale(double scaleX)
    {
        var bounds = new PixelRect(0, 0, 100, 100);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => DesktopLayerGeometry.ToDipRect(bounds, scaleX, 1.0));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-0.25)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ToDipRect_ThrowsForInvalidVerticalScale(double scaleY)
    {
        var bounds = new PixelRect(0, 0, 100, 100);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => DesktopLayerGeometry.ToDipRect(bounds, 1.0, scaleY));
    }

    [Fact]
    public void DesktopMonitorInfo_ContainsSupportsNegativeCoordinates()
    {
        var monitor = new DesktopMonitorInfo(
            @"\\.\DISPLAY1",
            new PixelRect(1920, -135, 1707, 1067),
            new PixelRect(1920, -135, 1707, 1019),
            false,
            1.25,
            1.25);

        Assert.True(monitor.Contains(new PixelPoint(1920, -135)));
        Assert.True(monitor.Contains(new PixelPoint(3626, 931)));
        Assert.False(monitor.Contains(new PixelPoint(1919, 0)));
        Assert.False(monitor.Contains(new PixelPoint(3627, 0)));
        Assert.False(monitor.Contains(new PixelPoint(2000, 932)));
    }
}
