using DesktopZones.Core.Desktop;

namespace DesktopZones.Core.Zones;

public sealed record DesktopPathRename(string OldPath, string NewPath);

/// <summary>只跟随实际收到的重命名事件。不按名称猜测；无法确认时保留原归属。</summary>
public static class DesktopIconRenameReconciler
{
    public static IReadOnlyDictionary<string, string> Match(IReadOnlyList<DesktopIcon> previous,
        IReadOnlyList<DesktopIcon> current, IReadOnlyList<DesktopPathRename> renames)
    {
        if (renames.Count == 0) return new Dictionary<string, string>();

        var tracked = CountFileIdentities(previous).Where(pair => pair.Value == 1)
            .ToDictionary(pair => pair.Key, pair => pair.Key, StringComparer.Ordinal);
        foreach (var rename in renames)
        {
            if (!Path.IsPathFullyQualified(rename.OldPath) || !Path.IsPathFullyQualified(rename.NewPath)) continue;
            var oldId = DesktopIconIdentityResolver.ResolveFileSystemPath(rename.OldPath);
            var newId = DesktopIconIdentityResolver.ResolveFileSystemPath(rename.NewPath);
            if (oldId == newId) continue;
            var matched = tracked.Remove(oldId, out var original);
            // 如果新路径原本也指向一个已知图标，无法确定覆盖关系，宁可不迁移涉及的归属。
            if (!tracked.Remove(newId) && matched) tracked.Add(newId, original!);
        }

        var present = CountFileIdentities(current);
        return tracked.Where(pair => pair.Key != pair.Value && !present.ContainsKey(pair.Value) && present.GetValueOrDefault(pair.Key) == 1)
            .ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);
    }

    public static DesktopZone[] RemapAssignments(IReadOnlyList<DesktopZone> zones, IReadOnlyDictionary<string, string> confirmed)
    {
        var assigned = zones.SelectMany(zone => zone.IconIdentities).ToHashSet(StringComparer.Ordinal);
        return zones.Select(zone =>
        {
            var updated = zone.IconIdentities.Select(id => confirmed.TryGetValue(id, out var next) && !assigned.Contains(next) ? next : id).ToArray();
            return updated.SequenceEqual(zone.IconIdentities, StringComparer.Ordinal) ? zone : zone.WithIconIdentities(updated);
        }).ToArray();
    }

    private static Dictionary<string, int> CountFileIdentities(IReadOnlyList<DesktopIcon> icons) => icons
        .Where(icon => !string.IsNullOrWhiteSpace(icon.FileSystemPath))
        .GroupBy(DesktopIconIdentityResolver.Resolve, StringComparer.Ordinal)
        .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
}
