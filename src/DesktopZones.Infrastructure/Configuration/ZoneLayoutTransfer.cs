using DesktopZones.Core.Zones;

namespace DesktopZones.Infrastructure.Configuration;

/// <summary>交换布局配置，不读取或复制图标文件，也不执行导入内容。</summary>
public static class ZoneLayoutTransfer
{
    private const int MaxZones = 64;
    private const int MaxEntries = 10_000;
    private const double MaxLayoutRatio = 16;
    private static readonly ZoneConfigurationStore Store = new();

    public static void Export(string path, string configurationDirectory, DesktopZoneWorkspace workspace)
    {
        var fullPath = Path.GetFullPath(path);
        var relative = Path.GetRelativePath(configurationDirectory, fullPath);
        if (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("请选择配置目录之外的位置，避免覆盖程序配置或恢复文件。");
        }

        Validate(workspace);
        Store.Save(fullPath, workspace, keepBackup: false);
    }

    public static DesktopZoneWorkspace ReadImport(string path)
    {
        var workspace = Store.Load(path);
        Validate(workspace);
        return workspace;
    }

    private static void Validate(DesktopZoneWorkspace workspace)
    {
        if (workspace.Zones.Count > MaxZones || workspace.Zones.Sum(zone => (long)zone.IconIdentities.Count) > MaxEntries)
            throw new InvalidDataException($"布局最多可包含 {MaxZones} 个区域和 {MaxEntries} 个图标入口。");

        // 允许旧布局轻微越界，运行时由工作区裁剪；拒绝超大倍数，避免任意 DPI 下的几何溢出。
        if (workspace.Zones.Any(zone => Math.Abs(zone.Bounds.X) > MaxLayoutRatio || Math.Abs(zone.Bounds.Y) > MaxLayoutRatio
            || zone.Bounds.Width > MaxLayoutRatio || zone.Bounds.Height > MaxLayoutRatio))
        {
            throw new InvalidDataException("布局包含过大的坐标或尺寸，原配置不会被覆盖。");
        }
    }
}
