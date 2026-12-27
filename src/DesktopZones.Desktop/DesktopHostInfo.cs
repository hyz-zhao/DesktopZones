using DesktopZones.Core.Geometry;

namespace DesktopZones.Desktop;

/// <summary>
/// 承载 Windows 原生桌面图标视图的顶层宿主窗口信息。
/// </summary>
public sealed record DesktopHostInfo(
    IntPtr HostHandle,
    IntPtr DefViewHandle,
    string HostClassName,
    string DefViewClassName,
    PixelRect HostWindowBounds,
    PixelRect DefViewWindowBounds,
    PixelRect DefViewClientScreenBounds,
    bool HostVisible,
    bool DefViewVisible,
    uint ViewProcessId = 0);
