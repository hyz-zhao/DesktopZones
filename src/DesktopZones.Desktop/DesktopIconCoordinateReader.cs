using System.ComponentModel;
using System.Runtime.InteropServices;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;
using DesktopZones.Desktop.Interop;

namespace DesktopZones.Desktop;

public static class DesktopIconCoordinateReader
{
    public static DesktopIconCoordinateSpace Read()
    {
        var host = new DesktopHostLocator().Locate();
        var view = NativeMethods.FindWindowEx(host.DefViewHandle, IntPtr.Zero, "SysListView32", null);
        if (view == IntPtr.Zero)
        {
            throw new DesktopLayerException("没有找到原生桌面图标视图，无法转换图标位置。");
        }

        var origin = new NativePoint();
        if (!NativeMethods.ClientToScreen(view, ref origin))
        {
            throw new DesktopLayerException("读取桌面图标客户区原点失败。", new Win32Exception(Marshal.GetLastPInvokeError()));
        }

        return new DesktopIconCoordinateSpace(new PixelPoint(origin.X, origin.Y));
    }
}
