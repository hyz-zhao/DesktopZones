using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Tests.Geometry;

public sealed class NormalizedRectTests
{
    [Fact]
    public void ToPixelRect_SupportsNegativeMonitorOrigin()
    {
        var monitor = new PixelRect(-1920, -135, 1920, 1080);
        var normalized = new NormalizedRect(0.25, 0.25, 0.5, 0.5);

        var result = normalized.ToPixelRect(monitor);

        Assert.Equal(new PixelRect(-1440, 135, 960, 540), result);
    }

    [Fact]
    public void ToPixelRect_RoundsNormalizedEdgesAwayFromZero()
    {
        var monitor = new PixelRect(10, 20, 101, 101);
        var normalized = new NormalizedRect(0.005, 0.005, 0.5, 0.5);

        var result = normalized.ToPixelRect(monitor);

        Assert.Equal(11, result.X);
        Assert.Equal(21, result.Y);
        Assert.Equal(50, result.Width);
        Assert.Equal(50, result.Height);
    }

    [Theory]
    [InlineData(double.NaN, 0.0, 0.5, 0.5)]
    [InlineData(0.0, double.PositiveInfinity, 0.5, 0.5)]
    [InlineData(0.0, 0.0, 0.0, 0.5)]
    [InlineData(0.0, 0.0, 0.5, -0.1)]
    public void Constructor_RejectsInvalidGeometry(
        double x,
        double y,
        double width,
        double height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new NormalizedRect(x, y, width, height));
    }
}
