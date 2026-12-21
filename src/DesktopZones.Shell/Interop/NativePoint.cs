using System.Runtime.InteropServices;

namespace DesktopZones.Shell.Interop;

[StructLayout(LayoutKind.Sequential)]
internal struct NativePoint
{
    public int X;
    public int Y;
}
