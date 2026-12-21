using System.Runtime.InteropServices;
using DesktopZones.Core.Geometry;

namespace DesktopZones.Desktop.Interop;

[StructLayout(LayoutKind.Sequential)]
internal struct NativePoint
{
    public int X;

    public int Y;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeRect
{
    public int Left;

    public int Top;

    public int Right;

    public int Bottom;

    public int Width => Right - Left;

    public int Height => Bottom - Top;

    public PixelRect ToPixelRect()
    {
        return new PixelRect(Left, Top, Width, Height);
    }
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct MonitorInfoEx
{
    public int Size;

    public NativeRect Monitor;

    public NativeRect WorkArea;

    public uint Flags;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
    public string DeviceName;
}
