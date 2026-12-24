using System.Windows;

namespace DesktopZones.Desktop;

internal readonly record struct DesktopBoxInsertionTarget(int AnchorIndex, bool InsertAfter)
{
    public int SlotIndex => AnchorIndex + (InsertAfter ? 1 : 0);
}

internal static class DesktopBoxInsertionGeometry
{
    // WrapPanel 的实际布局按行排列。行右侧的空白表示该行末尾，而不是下一行第一项。
    public static DesktopBoxInsertionTarget? FindTarget(IReadOnlyList<Rect> cells, Point point)
    {
        for (var index = 0; index < cells.Count; index++)
        {
            var cell = cells[index];
            if (point.Y < cell.Top) return new DesktopBoxInsertionTarget(index, false);
            if (point.Y >= cell.Bottom) continue;
            if (point.X < cell.Left + cell.Width / 2) return new DesktopBoxInsertionTarget(index, false);
            if (index == cells.Count - 1 || cells[index + 1].Top > cell.Top)
                return new DesktopBoxInsertionTarget(index, true);
        }

        return cells.Count == 0 ? null : new DesktopBoxInsertionTarget(cells.Count - 1, true);
    }

    public static double ScrollDelta(double y, double height)
    {
        if (height <= 0 || y < 0 || y > height) return 0;
        var edge = Math.Min(28, height / 3);
        if (y < edge) return -18 * (1 - y / edge);
        if (y > height - edge) return 18 * (1 - (height - y) / edge);
        return 0;
    }
}
