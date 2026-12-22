using DesktopZones.Core.Geometry;

namespace DesktopZones.Desktop.Tests;

public sealed class DesktopBoxGeometryTests
{
    private static readonly DesktopMonitorInfo Monitor = new("negative", new PixelRect(-2560, -135, 2560, 1600),
        new PixelRect(-2560, -135, 2560, 1528), false, 1.5, 1.5);

    [Fact]
    public void Compact_UsesLogicalSizeAndPreservesNegativeMonitorCoordinates()
    {
        var compact = DesktopBoxGeometry.Compact(new NormalizedRect(0.1, 0.1, 0.7, 0.8), Monitor);
        var bounds = compact.ToPixelRect(Monitor.Bounds);
        Assert.Equal(540, bounds.Width);
        Assert.Equal(420, bounds.Height);
        Assert.Equal(-2304, bounds.X);
        Assert.Equal(25, bounds.Y);
    }

    [Fact]
    public void Resize_ClampsMinimumAndWorkAreaWithoutLosingReachableTitle()
    {
        var small = DesktopBoxGeometry.ClampToWorkArea(new PixelRect(9000, 9000, 1, 1), Monitor);
        Assert.Equal(330, small.Width);
        Assert.Equal(240, small.Height);
        Assert.Equal(Monitor.WorkArea.Right, small.Right);
        Assert.Equal(Monitor.WorkArea.Bottom, small.Bottom);
        var huge = DesktopBoxGeometry.ClampToWorkArea(new PixelRect(-9000, -9000, 10000, 10000), Monitor);
        Assert.Equal(Monitor.WorkArea, huge);
    }

    [Fact]
    public void DefaultBoxes_AreSmallAndDoNotOverlapOnSameMonitor()
    {
        var first = DesktopBoxGeometry.DefaultBounds(Monitor, 0).ToPixelRect(Monitor.Bounds);
        var second = DesktopBoxGeometry.DefaultBounds(Monitor, 1).ToPixelRect(Monitor.Bounds);
        Assert.False(first.IntersectsWith(second));
        Assert.Equal(540, first.Width);
        Assert.Equal(420, first.Height);
        Assert.Equal(first, DesktopBoxGeometry.ToNormalized(first, Monitor).ToPixelRect(Monitor.Bounds));
    }
}
