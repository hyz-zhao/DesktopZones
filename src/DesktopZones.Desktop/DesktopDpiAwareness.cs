using System.Runtime.InteropServices;
using DesktopZones.Desktop.Interop;

namespace DesktopZones.Desktop;

public enum DesktopDpiAwarenessResult
{
    Enabled = 0,
    AlreadyConfigured = 1,
    Unsupported = 2,
}

/// <summary>
/// 尽早为当前进程启用 Per-Monitor DPI Awareness V2，避免桌面坐标与窗口坐标按逻辑像素缩放。
/// </summary>
public static class DesktopDpiAwareness
{
    public static DesktopDpiAwarenessResult TryEnablePerMonitorV2()
    {
        try
        {
            if (NativeMethods.SetProcessDpiAwarenessContext(
                    NativeMethods.DpiAwarenessContextPerMonitorAwareV2))
            {
                return DesktopDpiAwarenessResult.Enabled;
            }

            return Marshal.GetLastWin32Error() == NativeMethods.ErrorAccessDenied
                ? DesktopDpiAwarenessResult.AlreadyConfigured
                : DesktopDpiAwarenessResult.Unsupported;
        }
        catch (EntryPointNotFoundException)
        {
            try
            {
                if (NativeMethods.SetProcessDPIAware())
                {
                    return DesktopDpiAwarenessResult.Enabled;
                }

                return Marshal.GetLastWin32Error() == NativeMethods.ErrorAccessDenied
                    ? DesktopDpiAwarenessResult.AlreadyConfigured
                    : DesktopDpiAwarenessResult.Unsupported;
            }
            catch (EntryPointNotFoundException)
            {
                return DesktopDpiAwarenessResult.Unsupported;
            }
        }
    }
}
