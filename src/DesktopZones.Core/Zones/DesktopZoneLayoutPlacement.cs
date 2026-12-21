using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Zones;

/// <summary>
/// 单个图标在虚拟桌面物理像素坐标中的目标位置，不直接执行写入。
/// </summary>
public sealed record DesktopZoneLayoutPlacement(
    string ZoneId,
    string IconIdentity,
    PixelPoint TargetPosition,
    int Row,
    int Column,
    int Order);
