using DesktopZones.Core.Geometry;

namespace DesktopZones.Desktop;

/// <summary>
/// 单个显示器的物理像素布局与有效 DPI 缩放。
/// </summary>
public sealed record DesktopMonitorInfo(
    string DeviceName,
    PixelRect Bounds,
    PixelRect WorkArea,
    bool IsPrimary,
    double DpiScaleX,
    double DpiScaleY)
{
    public bool Contains(PixelPoint point)
    {
        return Bounds.Contains(point);
    }
}
