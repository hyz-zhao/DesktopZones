using DesktopZones.Core.Desktop;

namespace DesktopZones.Core.Zones;

/// <summary>为目标区域整理已有桌面快照。搜索和分类不会更改图标归属或访问文件。</summary>
public sealed class DesktopIconPickerCatalog
{
    public IReadOnlyList<DesktopIconPickerEntry> Items { get; }

    public DesktopIconPickerCatalog(IReadOnlyList<DesktopIcon> icons, DesktopZoneWorkspace workspace, string targetZoneId)
    {
        var target = workspace.GetZone(targetZoneId);
        var owners = workspace.Zones.SelectMany(zone => zone.IconIdentities.Select(identity => (Identity: identity, Zone: zone)))
            .ToDictionary(item => item.Identity, item => item.Zone, StringComparer.Ordinal);
        Items = Array.AsReadOnly(icons.GroupBy(DesktopIconIdentityResolver.Resolve, StringComparer.Ordinal).SelectMany(group =>
        {
            owners.TryGetValue(group.Key, out var owner);
            var status = group.Count() > 1 ? DesktopIconPickerStatus.Ambiguous
                : owner is null ? DesktopIconPickerStatus.Ungrouped
                : owner.Id == target.Id ? DesktopIconPickerStatus.InTargetZone : DesktopIconPickerStatus.InAnotherZone;
            return group.Select(icon => new DesktopIconPickerEntry(icon, group.Key, owner?.Id, owner?.Title, status));
        }).OrderBy(item => item.Status)
            .ThenBy(item => item.Icon.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Identity, StringComparer.Ordinal)
            .ToArray());
    }

    public IReadOnlyList<DesktopIconPickerEntry> Filter(string? query, DesktopIconKind? kind = null, bool onlyUngrouped = false)
    {
        var words = query?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
        return Items.Where(item => (kind is null || item.Icon.Kind == kind)
            && (!onlyUngrouped || item.Status == DesktopIconPickerStatus.Ungrouped)
            && words.All(item.Matches)).ToArray();
    }
}

public enum DesktopIconPickerStatus
{
    Ungrouped,
    InAnotherZone,
    InTargetZone,
    Ambiguous,
}

public sealed class DesktopIconPickerEntry
{
    private readonly string? _fileName;

    public DesktopIcon Icon { get; }
    public string Identity { get; }
    public string? OwnerId { get; }
    public string? OwnerTitle { get; }
    public DesktopIconPickerStatus Status { get; }
    public bool CanAdd => Status is DesktopIconPickerStatus.Ungrouped or DesktopIconPickerStatus.InAnotherZone;

    internal DesktopIconPickerEntry(DesktopIcon icon, string identity, string? ownerId, string? ownerTitle, DesktopIconPickerStatus status)
    {
        Icon = icon;
        Identity = identity;
        OwnerId = ownerId;
        OwnerTitle = ownerTitle;
        Status = status;
        _fileName = icon.FileSystemPath is { Length: > 0 } path ? Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) : null;
    }

    internal bool Matches(string word) => Icon.DisplayName.Contains(word, StringComparison.OrdinalIgnoreCase)
        || _fileName?.Contains(word, StringComparison.OrdinalIgnoreCase) == true;
}
