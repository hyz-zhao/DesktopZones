using DesktopZones.Core.Desktop;

namespace DesktopZones.Core.Zones;

/// <summary>收纳框内容不受可见容量限制；缺失或重复身份保留占位，避免悄悄丢失归属。</summary>
public static class DesktopBoxContentResolver
{
    public static IReadOnlyList<DesktopBoxEntry> Resolve(DesktopZone zone, IReadOnlyList<DesktopIcon> icons)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(icons);
        var index = icons.GroupBy(DesktopIconIdentityResolver.Resolve)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        var entries = zone.IconIdentities.Select(identity =>
        {
            if (!index.TryGetValue(identity, out var matches))
            {
                return new DesktopBoxEntry(identity, null, "图标已失效，请重新扫描或分配");
            }

            return matches.Length == 1
                ? new DesktopBoxEntry(identity, matches[0], null)
                : new DesktopBoxEntry(identity, null, "图标身份重复，请重新分配");
        });
        if (zone.Layout.SortMode != DesktopZoneSortMode.Manual)
        {
            entries = zone.Layout.SortMode == DesktopZoneSortMode.Kind
                ? entries.OrderBy(entry => entry.Icon?.Kind ?? DesktopIconKind.Unknown)
                    .ThenBy(entry => entry.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(entry => entry.Identity, StringComparer.Ordinal)
                : entries.OrderBy(entry => entry.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(entry => entry.Identity, StringComparer.Ordinal);
        }

        return entries.ToArray();
    }
}

public sealed record DesktopBoxEntry(string Identity, DesktopIcon? Icon, string? Problem)
{
    public string DisplayName => Icon?.DisplayName ?? "失效图标";
    public bool CanOpen => Problem is null && Icon is not null
        && (!string.IsNullOrWhiteSpace(Icon.FileSystemPath) || !string.IsNullOrWhiteSpace(Icon.ParsingName));

    // 快捷方式以自身的路径定位，不使用 ParsingName 或猜测其目标。
    public string? LocationPath => Problem is null && Icon?.FileSystemPath is { Length: > 0 } path && Path.IsPathFullyQualified(path)
        && !string.IsNullOrEmpty(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path))) ? path : null;
}
