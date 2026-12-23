using DesktopZones.Core.Desktop;

namespace DesktopZones.Core.Zones;

/// <summary>只接受与当前桌面快照中唯一图标匹配的文件路径，不读取文件或解析快捷方式的目标。</summary>
public static class DesktopBoxDropResolver
{
    public static DesktopBoxDropResult Resolve(IEnumerable<string> paths, IReadOnlyList<DesktopIcon> desktopIcons)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(desktopIcons);

        var uniqueIdentities = desktopIcons.Where(icon => !string.IsNullOrWhiteSpace(icon.FileSystemPath))
            .GroupBy(DesktopIconIdentityResolver.Resolve, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var accepted = new List<string>();
        var rejected = 0;
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            {
                rejected++;
                continue;
            }

            var identity = DesktopIconIdentityResolver.ResolveFileSystemPath(path);
            if (!uniqueIdentities.Contains(identity))
            {
                rejected++;
            }
            else if (seen.Add(identity))
            {
                accepted.Add(identity);
            }
        }

        return new DesktopBoxDropResult(accepted.AsReadOnly(), rejected);
    }
}

public sealed record DesktopBoxDropResult(IReadOnlyList<string> Identities, int RejectedCount);
