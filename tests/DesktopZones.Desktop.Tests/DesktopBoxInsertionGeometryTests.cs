using System.Windows;

namespace DesktopZones.Desktop.Tests;

public sealed class DesktopBoxInsertionGeometryTests
{
    private static readonly Rect[] Cells = [
        new(0, 0, 80, 88), new(80, 0, 80, 88), new(160, 0, 80, 88),
        new(0, 88, 80, 88), new(80, 88, 80, 88),
    ];

    [Theory]
    [InlineData(10, 20, 0, false)]
    [InlineData(75, 20, 1, false)]
    [InlineData(255, 20, 2, true)]
    [InlineData(12, 118, 3, false)]
    [InlineData(220, 118, 4, true)]
    [InlineData(12, 190, 4, true)]
    public void FindTarget_UsesVisualRowsAndIncludesSpaceAfterTheLastCell(double x, double y, int index, bool after)
    {
        Assert.Equal(new DesktopBoxInsertionTarget(index, after), DesktopBoxInsertionGeometry.FindTarget(Cells, new Point(x, y)));
    }

    [Fact]
    public void FindTarget_UsesMeasuredBoundsAfterWrapping()
    {
        Rect[] narrowCells = [new(0, 0, 80, 88), new(0, 88, 80, 88), new(0, 176, 80, 88)];

        Assert.Equal(new DesktopBoxInsertionTarget(1, true), DesktopBoxInsertionGeometry.FindTarget(narrowCells, new Point(65, 125)));
        Assert.Null(DesktopBoxInsertionGeometry.FindTarget([], new Point(6, 6)));
    }

    [Theory]
    [InlineData(-1, 120, 0)]
    [InlineData(6, 120, -1)]
    [InlineData(60, 120, 0)]
    [InlineData(114, 120, 1)]
    [InlineData(121, 120, 0)]
    [InlineData(18, 36, 0)]
    public void ScrollDelta_OnlyScrollsInsideTopAndBottomEdges(double y, double height, int direction)
    {
        Assert.Equal(direction, Math.Sign(DesktopBoxInsertionGeometry.ScrollDelta(y, height)));
    }
}
