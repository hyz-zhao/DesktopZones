namespace DesktopZones.Core.Zones;

/// <summary>
/// 因容量不足或区域不可用而未能放置的图标。调用方必须提示用户处理，不能静默丢弃。
/// </summary>
public sealed record DesktopZoneLayoutOverflow(
    string ZoneId,
    string IconIdentity,
    int Order);
