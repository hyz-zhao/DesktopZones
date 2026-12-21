using System.Windows;
using DesktopZones.Core.Geometry;

namespace DesktopZones.Desktop;

/// <summary>
/// 桌面浮层使用的纯几何转换，所有物理坐标均支持负值。
/// </summary>
public static class DesktopLayerGeometry
{
    public static PixelRect? ClipToMonitor(PixelRect bounds, PixelRect monitorBounds)
    {
        var left = Math.Max(bounds.X, monitorBounds.X);
        var top = Math.Max(bounds.Y, monitorBounds.Y);
        var right = Math.Min(bounds.Right, monitorBounds.Right);
        var bottom = Math.Min(bounds.Bottom, monitorBounds.Bottom);

        if (left >= right || top >= bottom)
        {
            return null;
        }

        return new PixelRect(left, top, right - left, bottom - top);
    }

    public static PixelRect ToMonitorLocal(PixelRect monitorClippedBounds, PixelRect monitorBounds)
    {
        return new PixelRect(
            monitorClippedBounds.X - monitorBounds.X,
            monitorClippedBounds.Y - monitorBounds.Y,
            monitorClippedBounds.Width,
            monitorClippedBounds.Height);
    }

    public static Rect ToDipRect(
        PixelRect localPhysicalBounds,
        double dpiScaleX,
        double dpiScaleY)
    {
        if (!double.IsFinite(dpiScaleX) || dpiScaleX <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpiScaleX), "水平 DPI 缩放必须为正数。");
        }

        if (!double.IsFinite(dpiScaleY) || dpiScaleY <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpiScaleY), "垂直 DPI 缩放必须为正数。");
        }

        return new Rect(
            localPhysicalBounds.X / dpiScaleX,
            localPhysicalBounds.Y / dpiScaleY,
            localPhysicalBounds.Width / dpiScaleX,
            localPhysicalBounds.Height / dpiScaleY);
    }
}
