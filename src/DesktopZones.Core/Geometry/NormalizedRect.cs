namespace DesktopZones.Core.Geometry;

/// <summary>
/// 相对显示器边界的归一化矩形。坐标和尺寸使用显示器宽高比例表示，允许超出 0..1 以保留越界配置。
/// </summary>
public sealed record NormalizedRect
{
    public NormalizedRect(double x, double y, double width, double height)
    {
        if (!double.IsFinite(x))
        {
            throw new ArgumentOutOfRangeException(nameof(x), "归一化 X 坐标必须是有限数值。");
        }

        if (!double.IsFinite(y))
        {
            throw new ArgumentOutOfRangeException(nameof(y), "归一化 Y 坐标必须是有限数值。");
        }

        if (!double.IsFinite(width) || width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "归一化宽度必须是大于零的有限数值。");
        }

        if (!double.IsFinite(height) || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height), "归一化高度必须是大于零的有限数值。");
        }

        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public double X { get; }

    public double Y { get; }

    public double Width { get; }

    public double Height { get; }

    public NormalizedRect WithPosition(double x, double y)
    {
        return new NormalizedRect(x, y, Width, Height);
    }

    public NormalizedRect WithSize(double width, double height)
    {
        return new NormalizedRect(X, Y, width, height);
    }

    /// <summary>
    /// 将归一化坐标转换为虚拟桌面物理像素坐标，支持负坐标显示器。
    /// </summary>
    public PixelRect ToPixelRect(PixelRect monitorBounds)
    {
        if (monitorBounds.IsEmpty)
        {
            throw new ArgumentException("显示器边界必须具有正宽度和正高度。", nameof(monitorBounds));
        }

        var leftOffset = RoundToPixels(X, monitorBounds.Width);
        var topOffset = RoundToPixels(Y, monitorBounds.Height);
        var rightOffset = RoundToPixels(X + Width, monitorBounds.Width);
        var bottomOffset = RoundToPixels(Y + Height, monitorBounds.Height);

        var left = checked(monitorBounds.X + leftOffset);
        var top = checked(monitorBounds.Y + topOffset);
        var right = checked(monitorBounds.X + rightOffset);
        var bottom = checked(monitorBounds.Y + bottomOffset);

        return new PixelRect(left, top, right - left, bottom - top);
    }

    private static int RoundToPixels(double normalized, int length)
    {
        var value = Math.Round(normalized * length, MidpointRounding.AwayFromZero);
        if (!double.IsFinite(value) || value < int.MinValue || value > int.MaxValue)
        {
            throw new OverflowException("归一化坐标转换后的像素值超出 32 位整数范围。");
        }

        return (int)value;
    }
}
