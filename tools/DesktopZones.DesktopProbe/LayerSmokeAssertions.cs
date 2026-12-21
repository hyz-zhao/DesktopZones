using System.Runtime.InteropServices;
using DesktopZones.Desktop;

namespace DesktopZones.DesktopProbe;

/// <summary>验证实际 HWND 层级与命中测试，不发送鼠标输入、不选择或移动图标。</summary>
internal static class LayerSmokeAssertions
{
    internal static void Verify(DesktopLayerService service)
    {
        var hostHandle = service.AttachmentPlan!.DesktopHost.HostHandle;
        var order = new List<IntPtr>();
        EnumWindowsCallback callback = (handle, _) =>
        {
            order.Add(handle);
            return true;
        };
        if (!EnumWindows(callback, IntPtr.Zero))
        {
            throw new DesktopLayerException("无法验证浮层 Z 顺序。");
        }

        GC.KeepAlive(callback);
        var layerHandles = service.Windows.Select(window => window.GetDiagnostics().WindowHandle).ToHashSet();
        foreach (var window in service.Windows)
        {
            var diagnostics = window.GetDiagnostics();
            const int noActivate = 0x08000000;
            const int topmost = 0x00000008;
            if (!IsWindowVisible(diagnostics.WindowHandle) || !diagnostics.IsClickThrough
                || diagnostics.IsInteractive || (diagnostics.ExtendedStyle & noActivate) == 0
                || (diagnostics.ExtendedStyle & topmost) != 0)
            {
                throw new DesktopLayerException("浮层必须可见、鼠标穿透、不激活且非置顶。");
            }

            var index = order.IndexOf(diagnostics.WindowHandle);
            var hostIndex = order.IndexOf(hostHandle);
            if (diagnostics.AttachmentMode == DesktopLayerAttachmentMode.TopLevelAboveDesktopHost
                && (index < 0 || hostIndex < 0 || index >= hostIndex))
            {
                throw new DesktopLayerException("兼容浮层必须位于桌面宿主上方。");
            }

            var expected = window.Monitor.Bounds;
            if (diagnostics.WindowBounds is not { } actual
                || Math.Abs(actual.X - expected.X) > 1 || Math.Abs(actual.Y - expected.Y) > 1
                || Math.Abs(actual.Width - expected.Width) > 1 || Math.Abs(actual.Height - expected.Height) > 1)
            {
                throw new DesktopLayerException("浮层实际物理边界与显示器不一致。");
            }

            // 标题/底色等非透明位置也必须穿透；命中可为原生桌面或其他应用，不能为本程序浮层。
            foreach (var zone in window.Zones.Where(zone => zone.Bounds.IntersectsWith(expected)))
            {
                var point = new ScreenPoint
                {
                    X = Math.Max(zone.Bounds.X, expected.X) + 20,
                    Y = Math.Max(zone.Bounds.Y, expected.Y) + 20,
                };
                var target = WindowFromPoint(point);
                if (layerHandles.Contains(target) || layerHandles.Contains(GetAncestor(target, 2)))
                {
                    throw new DesktopLayerException("浮层标题或底色截获了原生鼠标命中。");
                }
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ScreenPoint
    {
        public int X;
        public int Y;
    }

    private delegate bool EnumWindowsCallback(IntPtr handle, IntPtr parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(ScreenPoint point);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr handle, uint flags);
}
