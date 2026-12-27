using System.Runtime.InteropServices;
using DesktopZones.Shell.Interop;

namespace DesktopZones.Shell;

/// <summary>让资源管理器选中这个文件或文件夹本身，不打开它，也不解析快捷方式的目标。</summary>
public static class ShellFileLocation
{
    public static void Reveal(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("需要项目的完整文件路径。", nameof(path));
        if (!File.Exists(path) && !Directory.Exists(path))
            throw new FileNotFoundException("原项目不存在或暂不可访问，请重新扫描后再试。");

        var initialized = ShellNativeMethods.CoInitializeEx(IntPtr.Zero, ShellConstants.COINIT_APARTMENTTHREADED | ShellConstants.COINIT_DISABLE_OLE1DDE);
        if (initialized < 0) throw new ShellDesktopException("初始化资源管理器接口", initialized);

        var item = IntPtr.Zero;
        try
        {
            var parsed = ShellNativeMethods.SHParseDisplayName(path, IntPtr.Zero, out item, 0, IntPtr.Zero);
            if (parsed < 0) throw new ShellDesktopException("定位原项目", parsed);
            if (item == IntPtr.Zero) throw new ShellDesktopException("定位原项目", ShellConstants.E_POINTER);
            // count=0 时传入完整项目 PIDL，Shell 打开父目录并选中项目，而不是进入该文件夹。
            var opened = ShellNativeMethods.SHOpenFolderAndSelectItems(item, 0, IntPtr.Zero, 0);
            if (opened < 0) throw new ShellDesktopException("打开项目所在位置", opened);
        }
        finally
        {
            if (item != IntPtr.Zero) Marshal.FreeCoTaskMem(item);
            ShellNativeMethods.CoUninitialize();
        }
    }
}
