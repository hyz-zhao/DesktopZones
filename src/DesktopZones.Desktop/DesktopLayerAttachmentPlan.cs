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

    /// <summary>
    /// 兼容模式：非置顶顶层窗口紧邻桌面宿主上方。保持鼠标穿透，避免被不透明桌面/动态壁纸遮挡。
    /// 该模式会轻微叠色于原生图标之上，并非真正位于图标下方。
    /// </summary>
    TopLevelAboveDesktopHost = 2,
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
