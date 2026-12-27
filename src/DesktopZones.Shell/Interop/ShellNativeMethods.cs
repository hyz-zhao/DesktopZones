using System.Runtime.InteropServices;

namespace DesktopZones.Shell.Interop;

internal static class ShellNativeMethods
{
    [DllImport("ole32.dll", ExactSpelling = true)]
    public static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

    [DllImport("ole32.dll", ExactSpelling = true)]
    public static extern void CoUninitialize();

    [DllImport("ole32.dll", ExactSpelling = true)]
    public static extern int CoCreateInstance(
        ref Guid rclsid,
        IntPtr pUnkOuter,
        uint dwClsContext,
        ref Guid riid,
        out IntPtr ppv);

    [DllImport("shell32.dll", PreserveSig = true)]
    public static extern int SHCreateItemWithParent(
        IntPtr pidlParent,
        IntPtr psfParent,
        IntPtr pidl,
        ref Guid riid,
        out IntPtr ppvItem);

    [DllImport("shell32.dll", ExactSpelling = true)]
    public static extern uint ILGetSize(IntPtr pidl);

    [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    public static extern int SHParseDisplayName(string name, IntPtr bindContext, out IntPtr item, uint requestedAttributes, IntPtr attributes);

    [DllImport("shell32.dll", ExactSpelling = true)]
    public static extern int SHOpenFolderAndSelectItems(IntPtr folderOrItem, uint count, IntPtr items, uint flags);

    public static IntPtr AllocateVariantInt32(int value)
    {
        var pointer = AllocateEmptyVariant();
        Marshal.WriteInt16(pointer, 0, 3); // VT_I4
        Marshal.WriteInt32(pointer, 8, value);
        return pointer;
    }

    public static IntPtr AllocateEmptyVariant()
    {
        // VARIANT 在 x64 为 24 字节，在 x86 为 16 字节；VT_EMPTY 即全零。
        var size = IntPtr.Size == 8 ? 24 : 16;
        var pointer = Marshal.AllocCoTaskMem(size);
        var zeroes = new byte[size];
        Marshal.Copy(zeroes, 0, pointer, size);
        return pointer;
    }
}
