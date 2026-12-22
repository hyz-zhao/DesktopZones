using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopZones.Core.Desktop;

namespace DesktopZones.Desktop;

/// <summary>只读取 Shell 图标，复制位图后立即释放 HICON；不打开文件内容。</summary>
internal sealed class DesktopFileIconProvider
{
    private readonly Dictionary<string, ImageSource?> _cache = new(StringComparer.OrdinalIgnoreCase);

    internal ImageSource? Get(DesktopIcon? icon)
    {
        var path = icon?.FileSystemPath;
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        if (_cache.TryGetValue(path, out var existing))
        {
            return existing;
        }

        // 缓存仅属于服务会话，限制长期重新扫描产生的图标数量。
        if (_cache.Count >= 1024) _cache.Clear();
        ImageSource? image = null;
        var info = new ShellFileInfo();
        try
        {
            if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<ShellFileInfo>(), 0x00000100) != IntPtr.Zero
                && info.Icon != IntPtr.Zero)
            {
                var bitmap = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(40, 40));
                bitmap.Freeze();
                image = bitmap;
            }
        }
        catch (Exception exception) when (exception is ArgumentException or COMException)
        {
            // 图标提取失败时仍然保留可打开的文字入口。
        }
        finally
        {
            if (info.Icon != IntPtr.Zero) DestroyIcon(info.Icon);
        }

        _cache[path] = image;
        return image;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        public IntPtr Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref ShellFileInfo info, uint size, uint flags);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);
}
