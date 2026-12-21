using System.Runtime.InteropServices;
using System.Text;
using DesktopZones.Desktop.Interop;

namespace DesktopZones.Desktop;

/// <summary>
/// 根据桌面窗口的 Z 顺序选择浮层挂载位置，不向 Explorer 发送会改变窗口树的消息。
/// </summary>
public sealed class DesktopLayerAttachmentPlanner
{
    private const string WorkerWClassName = "WorkerW";
    private const string DefViewClassName = "SHELLDLL_DefView";

    public DesktopLayerAttachmentPlan CreatePlan(DesktopHostInfo desktopHost, bool preferWallpaperAttachment = false)
    {
        ArgumentNullException.ThrowIfNull(desktopHost);

        if (!NativeMethods.IsWindow(desktopHost.HostHandle))
        {
            throw new DesktopLayerException("桌面图标宿主窗口已经失效。");
        }

        // HWND 存在不代表能被 DWM 合成显示；桌面或动态壁纸可能遮挡整个子浮层。
        // 默认选择可见性更可靠的非置顶、鼠标穿透兼容模式。旧路径仅用于显式技术验证。
        if (!preferWallpaperAttachment)
        {
            return new DesktopLayerAttachmentPlan(
                desktopHost,
                DesktopLayerAttachmentMode.TopLevelAboveDesktopHost,
                IntPtr.Zero,
                IntPtr.Zero,
                string.Empty);
        }

        var topLevelWindows = EnumerateTopLevelWindows();
        var hostIndex = topLevelWindows.IndexOf(desktopHost.HostHandle);

        if (hostIndex >= 0)
        {
            for (var index = hostIndex + 1; index < topLevelWindows.Count; index++)
            {
                var candidate = topLevelWindows[index];
                if (!IsWallpaperWorkerCandidate(candidate))
                {
                    continue;
                }

                return new DesktopLayerAttachmentPlan(
                    desktopHost,
                    DesktopLayerAttachmentMode.ChildOfWallpaperWorker,
                    candidate,
                    IntPtr.Zero,
                    WorkerWClassName);
            }
        }

        return new DesktopLayerAttachmentPlan(
            desktopHost,
            DesktopLayerAttachmentMode.TopLevelBehindDesktopHost,
            IntPtr.Zero,
            desktopHost.HostHandle,
            string.Empty);
    }

    private static List<IntPtr> EnumerateTopLevelWindows()
    {
        var windows = new List<IntPtr>();
        NativeMethods.EnumWindowsProc callback = (windowHandle, parameter) =>
        {
            windows.Add(windowHandle);
            return true;
        };

        NativeMethods.EnumWindows(callback, IntPtr.Zero);
        GC.KeepAlive(callback);
        return windows;
    }

    private static bool IsWallpaperWorkerCandidate(IntPtr windowHandle)
    {
        if (!NativeMethods.IsWindowVisible(windowHandle))
        {
            return false;
        }

        var className = TryReadClassName(windowHandle);
        if (!string.Equals(className, WorkerWClassName, StringComparison.Ordinal))
        {
            return false;
        }

        if (NativeMethods.FindWindowEx(
                windowHandle,
                IntPtr.Zero,
                DefViewClassName,
                null) != IntPtr.Zero)
        {
            return false;
        }

        return NativeMethods.GetWindowRect(windowHandle, out var rect)
            && rect.Width > 0
            && rect.Height > 0;
    }

    private static string? TryReadClassName(IntPtr windowHandle)
    {
        var buffer = new StringBuilder(256);
        var length = NativeMethods.GetClassName(windowHandle, buffer, buffer.Capacity);
        return length == 0 ? null : buffer.ToString();
    }
}
