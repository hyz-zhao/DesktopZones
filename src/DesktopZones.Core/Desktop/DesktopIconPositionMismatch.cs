using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Desktop;

/// <summary>
/// 写入后位置校验中发现的单个图标差异。
/// </summary>
public sealed record DesktopIconPositionMismatch(
    string IconIdentity,
    PixelPoint ExpectedPosition,
    PixelPoint? ActualPosition,
    string Reason);