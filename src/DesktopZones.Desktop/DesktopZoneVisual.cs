using System.Windows.Media;
using DesktopZones.Core.Geometry;

namespace DesktopZones.Desktop;

/// <summary>
/// 供桌面浮层渲染的只读区域样式，坐标使用全局虚拟桌面物理像素。
/// </summary>
public sealed record DesktopZoneVisual(
    string Id,
    string Title,
    PixelRect Bounds,
    Color AccentColor,
    double BackgroundOpacity = 0.16,
    double BorderOpacity = 0.55,
    double CornerRadius = 12);
