namespace DesktopZones.Desktop;

public enum DesktopLayerAttachmentMode
{
    /// <summary>
    /// 挂到位于图标宿主下方的壁纸 WorkerW，浮层可位于壁纸之上、图标之下。
    /// </summary>
    ChildOfWallpaperWorker = 0,

    /// <summary>
    /// 未找到合适的壁纸 WorkerW 时的降级方案：顶层窗口放在桌面宿主之后。
    /// </summary>
    TopLevelBehindDesktopHost = 1,
}

public sealed record DesktopLayerAttachmentPlan(
    DesktopHostInfo DesktopHost,
    DesktopLayerAttachmentMode Mode,
    IntPtr ParentHandle,
    IntPtr InsertAfterHandle,
    string ParentClassName)
{
    public bool IsChildAttachment => Mode == DesktopLayerAttachmentMode.ChildOfWallpaperWorker;
}
