using DesktopZones.Core.Desktop;

namespace DesktopZones.Infrastructure.Snapshots;

/// <summary>
/// 带版本号与保存时间的桌面布局快照文件模型。
/// </summary>
public sealed record DesktopSnapshotDocument(
    int SchemaVersion,
    DateTimeOffset SavedAtUtc,
    DesktopSnapshot Snapshot);