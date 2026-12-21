namespace DesktopZones.Core.Geometry;

/// <summary>
/// 使用虚拟桌面物理像素坐标的矩形，支持负坐标。
/// </summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    public bool Contains(PixelPoint point)
    {
        return !IsEmpty
            && point.X >= X
            && point.X < Right
            && point.Y >= Y
            && point.Y < Bottom;
    }

    public bool IntersectsWith(PixelRect other)
    {
        return !IsEmpty
            && !other.IsEmpty
            && X < other.Right
            && Right > other.X
            && Y < other.Bottom
            && Bottom > other.Y;
    }
}
