using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Desktop;

/// <summary>
/// 请求将某个稳定身份的桌面图标移动到目标坐标。
/// </summary>
public sealed record DesktopIconMoveRequest(
    string IconIdentity,
    PixelPoint TargetPosition);