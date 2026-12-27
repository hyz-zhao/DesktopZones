namespace DesktopZones.Shell.Interop;

internal static class ShellConstants
{
    public const int CSIDL_DESKTOP = 0x0000;
    public const int SWC_DESKTOP = 0x0008;
    public const int SWFO_NEEDDISPATCH = 0x0001;

    public const uint CLSCTX_ALL = 0x00000017;
    public const uint COINIT_APARTMENTTHREADED = 0x00000002;
    public const uint COINIT_DISABLE_OLE1DDE = 0x00000004;

    public const uint SVGIO_ALLVIEW = 0x00000002;

    public const uint SVSI_POSITIONITEM = 0x00000080;
    public const uint SVSI_NOSTATECHANGE = 0x80000000;

    public const uint FWF_AUTOARRANGE = 0x00000001;
    public const uint FWF_SNAPTOGRID = 0x00000004;
    public const uint FWF_NOICONS = 0x00001000;

    public const uint SIGDN_NORMALDISPLAY = 0x00000000;
    public const uint SIGDN_DESKTOPABSOLUTEPARSING = 0x80028000;
    public const uint SIGDN_FILESYSPATH = 0x80058000;

    public const int S_OK = 0;
    public const int S_FALSE = 1;
    public const int E_POINTER = unchecked((int)0x80004003);
    public const int RPC_E_CHANGED_MODE = unchecked((int)0x80010106);
}
