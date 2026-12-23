using System.IO;
using DesktopZones.Core.Desktop;

namespace DesktopZones.App;

internal static class DesktopIconLabels
{
    private static readonly string PersonalDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolderOption.DoNotVerify);
    private static readonly string PublicDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolderOption.DoNotVerify);

    public static string Kind(DesktopIconKind kind) => kind switch
    {
        DesktopIconKind.Shortcut => "快捷方式",
        DesktopIconKind.Folder => "文件夹",
        DesktopIconKind.File => "文件",
        DesktopIconKind.System => "系统",
        _ => "其他",
    };

    public static string Source(DesktopIcon icon) => icon.FileSystemPath
        ?? (icon.ParsingName?.StartsWith("demo:", StringComparison.Ordinal) == true ? "演示桌面" : icon.ParsingName)
        ?? "没有可用的路径";

    public static string Location(DesktopIcon icon)
    {
        if (icon.FileSystemPath is not { Length: > 0 } path) return Source(icon);

        var trimmed = Path.TrimEndingDirectorySeparator(path);
        var parent = Path.GetDirectoryName(trimmed);
        if (string.IsNullOrEmpty(parent)) return path;

        var location = parent.Equals(PersonalDesktop, StringComparison.OrdinalIgnoreCase) ? "个人桌面"
            : parent.Equals(PublicDesktop, StringComparison.OrdinalIgnoreCase) ? "公共桌面"
            : Path.GetFileName(parent) is { Length: > 0 } folderName ? folderName : parent;
        var fileName = Path.GetFileName(trimmed);
        return fileName.Equals(icon.DisplayName, StringComparison.OrdinalIgnoreCase) ? location : $"{location} · {fileName}";
    }
}
