using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Desktop;

/// <summary>
/// 经校验后的单个图标移动项。SourceIndex 来自移动前重新读取的当前快照。
/// </summary>
public sealed record DesktopIconMove(
    int SourceIndex,
    string IconIdentity,
    PixelPoint SourcePosition,
    PixelPoint TargetPosition);