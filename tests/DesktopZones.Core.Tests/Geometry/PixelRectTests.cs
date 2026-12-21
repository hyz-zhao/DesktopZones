using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Tests.Geometry;

public sealed class PixelRectTests
{
    [Fact]
    public void Contains_UsesHalfOpenBounds_AndSupportsNegativeCoordinates()
    {
        var rect = new PixelRect(-100, -50, 200, 100);

        Assert.True(rect.Contains(new PixelPoint(-100, -50)));
        Assert.True(rect.Contains(new PixelPoint(99, 49)));
        Assert.False(rect.Contains(new PixelPoint(100, 50)));
        Assert.False(rect.Contains(new PixelPoint(-101, -50)));
    }

    [Fact]
    public void EmptyRect_DoesNotContainOrIntersect()
    {
        var rect = new PixelRect(0, 0, 0, 100);

        Assert.True(rect.IsEmpty);
        Assert.False(rect.Contains(new PixelPoint(0, 0)));
        Assert.False(rect.IntersectsWith(new PixelRect(-10, -10, 20, 20)));
    }

    [Fact]
    public void IntersectsWith_RequiresPositiveOverlap()
    {
        var rect = new PixelRect(-20, -20, 40, 40);

        Assert.True(rect.IntersectsWith(new PixelRect(0, 0, 20, 20)));
        Assert.False(rect.IntersectsWith(new PixelRect(20, -20, 20, 40)));
    }
}
