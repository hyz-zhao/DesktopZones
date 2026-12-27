using DesktopZones.Shell.Interop;

namespace DesktopZones.Shell;

/// <summary>只描述读取到的桌面视图能力，不表示相应接口可以安全执行单项隐藏。</summary>
public sealed record DesktopIconVisibilityCapabilities(uint? FolderFlags, int ShellFolderViewResult, int FolderFilterSiteResult)
{
    public bool? NoIconsFlagSet => FolderFlags is { } flags ? (flags & ShellConstants.FWF_NOICONS) != 0 : null;
}
