using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Desktop;

/// <summary>
/// 某一时刻的 Windows 桌面视图状态。
/// </summary>
public sealed record DesktopSnapshot(
    long DesktopWindowHandle,
    int ItemCount,
    uint? ViewMode,
    PixelSize? Spacing,
    PixelSize? DefaultSpacing,
    bool? AutoArrange,
    uint? FolderFlags,
    IReadOnlyList<DesktopIcon> Icons,
    IReadOnlyList<string> Warnings);