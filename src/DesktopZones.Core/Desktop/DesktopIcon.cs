using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Desktop;

/// <summary>
/// 原生桌面图标的只读快照。位置使用桌面视图返回的像素坐标。
/// PositionAvailable 为 false 时表示扫描阶段未能可靠读取坐标，禁止据此移动或恢复。
/// </summary>
public sealed record DesktopIcon(
    int Index,
    string DisplayName,
    string? ParsingName,
    string? FileSystemPath,
    string? ItemId,
    DesktopIconKind Kind,
    PixelPoint Position,
    bool PositionAvailable = true);