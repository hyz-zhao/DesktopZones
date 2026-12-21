using System.ComponentModel;
using System.Runtime.InteropServices;
using DesktopZones.Core.Geometry;
using DesktopZones.Desktop.Interop;

namespace DesktopZones.Desktop;

/// <summary>
/// 枚举当前会话中的显示器，并返回物理像素边界与每个显示器的有效 DPI 缩放。
/// </summary>
public sealed class DesktopMonitorEnumerator
{
    private const double StandardDpi = 96.0;

    public IReadOnlyList<DesktopMonitorInfo> Enumerate()
    {
        var monitors = new List<DesktopMonitorInfo>();
        Exception? callbackError = null;

        NativeMethods.MonitorEnumProc callback = (
            IntPtr monitorHandle,
            IntPtr deviceContext,
            ref NativeRect monitorRect,
            IntPtr parameter) =>
        {
            if (callbackError is not null)
            {
                return false;
            }

            try
            {
                var monitorInfo = new MonitorInfoEx
                {
                    Size = Marshal.SizeOf<MonitorInfoEx>(),
                };

                if (!NativeMethods.GetMonitorInfo(monitorHandle, ref monitorInfo))
                {
                    throw new Win32Exception(
                        Marshal.GetLastWin32Error(),
                        "读取显示器信息失败。");
                }

                var bounds = monitorInfo.Monitor.ToPixelRect();
                if (bounds.IsEmpty)
                {
                    throw new DesktopLayerException("枚举到的显示器边界为空。");
                }

                var workArea = monitorInfo.WorkArea.ToPixelRect();
                var (dpiScaleX, dpiScaleY) = ReadDpiScale(monitorHandle);
                var deviceName = string.IsNullOrWhiteSpace(monitorInfo.DeviceName)
                    ? $"DISPLAY{monitors.Count + 1}"
                    : monitorInfo.DeviceName;

                monitors.Add(new DesktopMonitorInfo(
                    deviceName,
                    bounds,
                    workArea,
                    (monitorInfo.Flags & NativeMethods.MonitorInfoPrimary) != 0,
                    dpiScaleX,
                    dpiScaleY));
                return true;
            }
            catch (Exception exception)
            {
                callbackError = exception;
                return false;
            }
        };

        var succeeded = NativeMethods.EnumDisplayMonitors(
            IntPtr.Zero,
            IntPtr.Zero,
            callback,
            IntPtr.Zero);
        GC.KeepAlive(callback);

        if (callbackError is not null)
        {
            throw new DesktopLayerException("枚举显示器时发生错误。", callbackError);
        }

        if (!succeeded)
        {
            throw new DesktopLayerException(
                "调用 EnumDisplayMonitors 失败。",
                new Win32Exception(Marshal.GetLastWin32Error()));
        }

        if (monitors.Count == 0)
        {
            throw new DesktopLayerException("当前会话中没有可用的显示器。");
        }

        return monitors;
    }

    private static (double ScaleX, double ScaleY) ReadDpiScale(IntPtr monitorHandle)
    {
        var result = NativeMethods.GetDpiForMonitor(
            monitorHandle,
            NativeMethods.MonitorDpiTypeEffective,
            out var dpiX,
            out var dpiY);

        if (result != 0)
        {
            var exception = Marshal.GetExceptionForHR(result)
                ?? new DesktopLayerException($"读取显示器 DPI 失败，HRESULT=0x{result:X8}。");
            throw new DesktopLayerException("读取显示器 DPI 失败。", exception);
        }

        if (dpiX == 0 || dpiY == 0)
        {
            throw new DesktopLayerException("系统返回了无效的显示器 DPI。");
        }

        return (dpiX / StandardDpi, dpiY / StandardDpi);
    }
}
