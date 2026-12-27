using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using DesktopZones.Core.Geometry;
using DesktopZones.Desktop.Interop;

namespace DesktopZones.Desktop;

/// <summary>
/// 查找承载原生桌面图标视图的 Progman 或 WorkerW 宿主窗口。
/// </summary>
public sealed class DesktopHostLocator
{
    private const string ProgmanClassName = "Progman";
    private const string WorkerWClassName = "WorkerW";
    private const string DefViewClassName = "SHELLDLL_DefView";

    public DesktopHostInfo? TryLocate()
    {
        DesktopHostInfo? bestCandidate = null;
        var bestScore = int.MinValue;
        var seenHosts = new HashSet<IntPtr>();

        void Consider(IntPtr hostHandle)
        {
            if (hostHandle == IntPtr.Zero || !seenHosts.Add(hostHandle))
            {
                return;
            }

            DesktopHostInfo? candidate;
            try
            {
                candidate = TryReadHostInfo(hostHandle);
            }
            catch (Win32Exception)
            {
                return;
            }
            catch (DesktopLayerException)
            {
                return;
            }

            if (candidate is null)
            {
                return;
            }

            var score = ScoreCandidate(candidate);
            if (score > bestScore)
            {
                bestCandidate = candidate;
                bestScore = score;
            }
        }

        Consider(NativeMethods.FindWindow(ProgmanClassName, null));

        NativeMethods.EnumWindowsProc callback = (windowHandle, parameter) =>
        {
            Consider(windowHandle);
            return true;
        };

        NativeMethods.EnumWindows(callback, IntPtr.Zero);
        GC.KeepAlive(callback);

        return bestCandidate;
    }

    public DesktopHostInfo Locate()
    {
        return TryLocate()
            ?? throw new DesktopLayerException(
                "未找到桌面图标宿主。请确认 Windows Explorer 正在运行。");
    }

    private static DesktopHostInfo? TryReadHostInfo(IntPtr hostHandle)
    {
        if (!NativeMethods.IsWindow(hostHandle))
        {
            return null;
        }

        var hostClassName = ReadClassName(hostHandle);
        if (hostClassName is not ProgmanClassName and not WorkerWClassName)
        {
            return null;
        }

        var defViewHandle = NativeMethods.FindWindowEx(
            hostHandle,
            IntPtr.Zero,
            DefViewClassName,
            null);
        if (defViewHandle == IntPtr.Zero || !NativeMethods.IsWindow(defViewHandle))
        {
            return null;
        }

        var defViewClassName = ReadClassName(defViewHandle);
        if (!string.Equals(defViewClassName, DefViewClassName, StringComparison.Ordinal))
        {
            return null;
        }

        if (!NativeMethods.GetWindowRect(hostHandle, out var hostRect))
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error(),
                "读取桌面宿主窗口矩形失败。");
        }

        if (!NativeMethods.GetWindowRect(defViewHandle, out var defViewRect))
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error(),
                "读取桌面图标视图窗口矩形失败。");
        }

        var clientScreenBounds = ReadClientScreenBounds(defViewHandle);
        NativeMethods.GetWindowThreadProcessId(defViewHandle, out var viewProcessId);

        return new DesktopHostInfo(
            hostHandle,
            defViewHandle,
            hostClassName,
            defViewClassName,
            hostRect.ToPixelRect(),
            defViewRect.ToPixelRect(),
            clientScreenBounds,
            NativeMethods.IsWindowVisible(hostHandle),
            NativeMethods.IsWindowVisible(defViewHandle),
            viewProcessId);
    }

    private static PixelRect ReadClientScreenBounds(IntPtr windowHandle)
    {
        if (!NativeMethods.GetClientRect(windowHandle, out var clientRect))
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error(),
                "读取桌面图标视图客户区失败。");
        }

        var topLeft = new NativePoint();
        var bottomRight = new NativePoint
        {
            X = clientRect.Width,
            Y = clientRect.Height,
        };

        if (!NativeMethods.ClientToScreen(windowHandle, ref topLeft)
            || !NativeMethods.ClientToScreen(windowHandle, ref bottomRight))
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error(),
                "转换桌面图标视图坐标失败。");
        }

        return new PixelRect(
            topLeft.X,
            topLeft.Y,
            bottomRight.X - topLeft.X,
            bottomRight.Y - topLeft.Y);
    }

    private static string ReadClassName(IntPtr windowHandle)
    {
        var buffer = new StringBuilder(256);
        var length = NativeMethods.GetClassName(windowHandle, buffer, buffer.Capacity);
        if (length == 0)
        {
            throw new Win32Exception(
                Marshal.GetLastWin32Error(),
                "读取窗口类名失败。");
        }

        return buffer.ToString();
    }

    private static int ScoreCandidate(DesktopHostInfo candidate)
    {
        var score = 0;

        if (candidate.DefViewVisible)
        {
            score += 4;
        }

        if (candidate.HostVisible)
        {
            score += 2;
        }

        if (string.Equals(candidate.HostClassName, ProgmanClassName, StringComparison.Ordinal))
        {
            score += 1;
        }

        return score;
    }
}
