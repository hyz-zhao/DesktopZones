using DesktopZones.Core.Geometry;

namespace DesktopZones.Desktop;

/// <summary>
/// 用于验证浮层窗口样式、父窗口和实际物理边界的诊断快照。
/// </summary>
public sealed record DesktopLayerWindowDiagnostics(
    IntPtr WindowHandle,
    IntPtr ParentHandle,
    int WindowStyle,
    int ExtendedStyle,
    PixelRect? WindowBounds,
    bool IsClickThrough,
    bool IsInteractive,
    DesktopLayerAttachmentMode? AttachmentMode);
