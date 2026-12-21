using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Zones;

/// <summary>
/// 单个区域的布局诊断结果。ContentBounds 是扣除标题栏、边框和内边距并裁剪到工作区后的可用内容区。
/// </summary>
public sealed record DesktopZoneLayoutResult(
    string ZoneId,
    PixelRect? ZoneBounds,
    PixelRect? ContentBounds,
    int Columns,
    int Rows,
    int Capacity,
    int ConfiguredIconCount,
    int ResolvedIconCount,
    int PlacedCount,
    int OverflowCount);
