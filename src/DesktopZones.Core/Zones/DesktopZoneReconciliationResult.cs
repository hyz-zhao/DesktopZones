namespace DesktopZones.Core.Zones;

/// <summary>
/// 一次桌面快照与区域归属对账后的结果。
/// </summary>
public sealed record DesktopZoneReconciliationResult(
    IReadOnlyList<string> PresentIconIdentities,
    IReadOnlyList<string> AssignedIconIdentities,
    IReadOnlyList<string> UngroupedIconIdentities,
    IReadOnlyList<string> RemovedMissingIconIdentities,
    IReadOnlyList<string> AmbiguousIconIdentities);
