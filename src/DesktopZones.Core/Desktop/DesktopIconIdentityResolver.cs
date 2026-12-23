namespace DesktopZones.Core.Desktop;

/// <summary>
/// 按“文件系统路径 → 解析名称 → Shell 项目 ID → 显示名称”的优先级生成稳定图标身份。
/// </summary>
public static class DesktopIconIdentityResolver
{
    public static string Resolve(DesktopIcon icon)
    {
        ArgumentNullException.ThrowIfNull(icon);

        if (!string.IsNullOrWhiteSpace(icon.FileSystemPath))
        {
            return ResolveFileSystemPath(icon.FileSystemPath);
        }

        if (!string.IsNullOrWhiteSpace(icon.ParsingName))
        {
            return $"parsing:{icon.ParsingName.Trim()}";
        }

        if (!string.IsNullOrWhiteSpace(icon.ItemId))
        {
            return $"itemid:{icon.ItemId}";
        }

        return $"display:{icon.DisplayName.Trim()}";
    }

    internal static string ResolveFileSystemPath(string path) => $"path:{NormalizePath(path)}";

    private static string NormalizePath(string path)
    {
        var trimmed = path.Trim();

        try
        {
            return Path.GetFullPath(trimmed).ToUpperInvariant();
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            return trimmed.ToUpperInvariant();
        }
    }
}
