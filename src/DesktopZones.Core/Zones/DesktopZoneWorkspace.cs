using System.Collections.ObjectModel;
using DesktopZones.Core.Desktop;

namespace DesktopZones.Core.Zones;

/// <summary>
/// 管理区域集合和跨区域唯一的图标归属。该类只处理纯数据，不访问 Shell 或文件系统。
/// </summary>
public sealed class DesktopZoneWorkspace
{
    private readonly List<DesktopZone> _zones = [];
    private readonly ReadOnlyCollection<DesktopZone> _zonesView;
    private readonly List<string> _knownIconOrder = [];
    private readonly HashSet<string> _ambiguousIconIdentities = new(StringComparer.Ordinal);

    public DesktopZoneWorkspace(IEnumerable<DesktopZone>? zones = null)
    {
        _zonesView = _zones.AsReadOnly();

        if (zones is null)
        {
            return;
        }

        var zoneIds = new HashSet<string>(StringComparer.Ordinal);
        var assignedIcons = new HashSet<string>(StringComparer.Ordinal);

        foreach (var zone in zones)
        {
            if (zone is null)
            {
                throw new ArgumentException("区域集合不能包含 null。", nameof(zones));
            }

            if (!zoneIds.Add(zone.Id))
            {
                throw new DesktopZoneException(
                    DesktopZoneErrorCode.DuplicateZoneId,
                    $"区域标识重复：{zone.Id}",
                    zone.Id);
            }

            foreach (var iconIdentity in zone.IconIdentities)
            {
                if (!assignedIcons.Add(iconIdentity))
                {
                    throw new DesktopZoneException(
                        DesktopZoneErrorCode.DuplicateIconAssignment,
                        $"图标“{iconIdentity}”同时属于多个区域。",
                        zone.Id);
                }
            }

            _zones.Add(zone);
        }
    }

    public IReadOnlyList<DesktopZone> Zones => _zonesView;

    /// <summary>
    /// 最近一次对账快照中尚未归入任何区域且身份唯一的图标，保持快照顺序。
    /// </summary>
    public IReadOnlyList<string> UngroupedIconIdentities
    {
        get
        {
            var assigned = BuildAssignedIdentitySet();
            var result = new List<string>(_knownIconOrder.Count);

            foreach (var identity in _knownIconOrder)
            {
                if (!assigned.Contains(identity) && !_ambiguousIconIdentities.Contains(identity))
                {
                    result.Add(identity);
                }
            }

            return result.AsReadOnly();
        }
    }

    public DesktopZone CreateZone(
        string id,
        string title,
        string monitorId,
        Geometry.NormalizedRect bounds,
        DesktopZoneStyle? style = null,
        DesktopZoneLayoutOptions? layout = null,
        bool isLocked = false,
        bool isCollapsed = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        var normalizedId = id.Trim();
        if (_zones.Any(zone => string.Equals(zone.Id, normalizedId, StringComparison.Ordinal)))
        {
            throw new DesktopZoneException(
                DesktopZoneErrorCode.DuplicateZoneId,
                $"区域标识重复：{normalizedId}",
                normalizedId);
        }

        var zone = new DesktopZone(
            normalizedId,
            title,
            monitorId,
            bounds,
            style,
            layout,
            iconIdentities: null,
            isLocked,
            isCollapsed);

        _zones.Add(zone);
        return zone;
    }

    public DesktopZone GetZone(string zoneId)
    {
        var index = FindZoneIndex(zoneId);
        return _zones[index];
    }

    public DesktopZone RenameZone(string zoneId, string title)
    {
        var index = FindZoneIndex(zoneId);
        var updated = _zones[index].Rename(title);
        _zones[index] = updated;
        return updated;
    }

    public DesktopZone MoveZone(string zoneId, Geometry.NormalizedRect bounds)
    {
        var index = FindZoneIndex(zoneId);
        var updated = _zones[index].MoveTo(bounds);
        _zones[index] = updated;
        return updated;
    }

    public DesktopZone ResizeZone(string zoneId, double width, double height)
    {
        var index = FindZoneIndex(zoneId);
        var updated = _zones[index].ResizeTo(width, height);
        _zones[index] = updated;
        return updated;
    }

    public DesktopZone SetZoneLocked(string zoneId, bool isLocked)
    {
        var index = FindZoneIndex(zoneId);
        var updated = _zones[index].SetLocked(isLocked);
        _zones[index] = updated;
        return updated;
    }

    public DesktopZone SetZoneCollapsed(string zoneId, bool isCollapsed)
    {
        var index = FindZoneIndex(zoneId);
        var updated = _zones[index].SetCollapsed(isCollapsed);
        _zones[index] = updated;
        return updated;
    }

    public void DeleteZone(string zoneId)
    {
        var index = FindZoneIndex(zoneId);
        var zone = _zones[index];
        if (zone.IsLocked)
        {
            throw new DesktopZoneException(
                DesktopZoneErrorCode.ZoneLocked,
                $"区域“{zone.Title}”已锁定，不能删除。",
                zone.Id);
        }

        _zones.RemoveAt(index);
    }

    /// <summary>
    /// 将图标分配到指定区域。若图标已属于其他区域，会先从原区域移除，保证跨区域归属唯一。
    /// </summary>
    public DesktopZone AssignIcon(string zoneId, string iconIdentity, int? order = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(iconIdentity);

        var normalizedIdentity = iconIdentity.Trim();
        var targetIndex = FindZoneIndex(zoneId);
        var target = _zones[targetIndex];
        var alreadyInTarget = target.IconIdentities.Contains(normalizedIdentity, StringComparer.Ordinal);

        if (order is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(order), "图标顺序不能为负数。");
        }

        if (alreadyInTarget && order is null)
        {
            RemoveIconFromOtherZones(normalizedIdentity, target.Id);
            return _zones[targetIndex];
        }

        var remaining = target.IconIdentities
            .Where(identity => !string.Equals(identity, normalizedIdentity, StringComparison.Ordinal))
            .ToList();

        if (order is int requestedIndex)
        {
            if (requestedIndex > remaining.Count)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(order),
                    $"图标顺序 {requestedIndex} 超出区域“{target.Title}”的有效范围 0 到 {remaining.Count}。");
            }

            remaining.Insert(requestedIndex, normalizedIdentity);
        }
        else
        {
            remaining.Add(normalizedIdentity);
        }

        RemoveIconFromOtherZones(normalizedIdentity, target.Id);
        _zones[targetIndex] = target.WithIconIdentities(remaining);
        return _zones[targetIndex];
    }

    public bool UnassignIcon(string iconIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(iconIdentity);

        var normalizedIdentity = iconIdentity.Trim();
        var changed = false;

        for (var index = 0; index < _zones.Count; index++)
        {
            var zone = _zones[index];
            if (!zone.IconIdentities.Contains(normalizedIdentity, StringComparer.Ordinal))
            {
                continue;
            }

            _zones[index] = zone.WithIconIdentities(
                zone.IconIdentities.Where(identity =>
                    !string.Equals(identity, normalizedIdentity, StringComparison.Ordinal)));
            changed = true;
        }

        return changed;
    }

    /// <summary>把图标移到同一区域另一图标之前或之后。未改变顺序时返回 false。</summary>
    public bool MoveIconWithinZone(string zoneId, string iconIdentity, string anchorIdentity, bool insertAfter)
    {
        var zone = GetZone(zoneId);
        if (zone.Layout.SortMode != DesktopZoneSortMode.Manual)
        {
            throw new DesktopZoneException(DesktopZoneErrorCode.InvalidIconOrder,
                "请在区域设置中切换为「手动顺序」后再调整图标顺序。", zone.Id);
        }

        var order = zone.IconIdentities.ToList();
        var source = order.IndexOf(iconIdentity);
        var anchor = order.IndexOf(anchorIdentity);
        if (source < 0 || anchor < 0)
        {
            throw new DesktopZoneException(DesktopZoneErrorCode.InvalidIconOrder,
                "只能调整同一区域内的图标。", zone.Id);
        }

        var destination = anchor + (insertAfter ? 1 : 0);
        if (source < destination) destination--;
        if (source == destination) return false;

        order.RemoveAt(source);
        order.Insert(destination, iconIdentity);
        ReorderZoneIcons(zone.Id, order);
        return true;
    }

    /// <summary>只转移收纳归属；可在手动排序的目标区域内指定插入位置。</summary>
    public void TransferIcon(string sourceZoneId, string targetZoneId, string identity, string? anchorIdentity = null, bool insertAfter = false)
    {
        var source = GetZone(sourceZoneId);
        var target = GetZone(targetZoneId);
        if (source.Id == target.Id || !source.IconIdentities.Contains(identity, StringComparer.Ordinal))
        {
            throw new DesktopZoneException(DesktopZoneErrorCode.InvalidIconOrder,
                "图标已不在原区域，未转移归属。", source.Id);
        }

        int? order = null;
        if (anchorIdentity is not null)
        {
            var index = target.IconIdentities.ToList().IndexOf(anchorIdentity);
            if (target.Layout.SortMode != DesktopZoneSortMode.Manual || index < 0)
            {
                throw new DesktopZoneException(DesktopZoneErrorCode.InvalidIconOrder,
                    "目标区域的顺序或内容已变化，请重新拖动。", target.Id);
            }
            order = index + (insertAfter ? 1 : 0);
        }

        AssignIcon(target.Id, identity, order);
    }

    public DesktopZone ReorderZoneIcons(
        string zoneId,
        IEnumerable<string> orderedIconIdentities)
    {
        ArgumentNullException.ThrowIfNull(orderedIconIdentities);

        var index = FindZoneIndex(zoneId);
        var zone = _zones[index];
        var normalizedOrder = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var iconIdentity in orderedIconIdentities)
        {
            if (string.IsNullOrWhiteSpace(iconIdentity))
            {
                throw new DesktopZoneException(
                    DesktopZoneErrorCode.InvalidIconOrder,
                    "图标顺序中不能包含空身份。",
                    zone.Id);
            }

            var normalized = iconIdentity.Trim();
            if (!seen.Add(normalized))
            {
                throw new DesktopZoneException(
                    DesktopZoneErrorCode.InvalidIconOrder,
                    $"图标顺序中重复出现图标身份：{normalized}",
                    zone.Id);
            }

            normalizedOrder.Add(normalized);
        }

        var currentSet = new HashSet<string>(zone.IconIdentities, StringComparer.Ordinal);
        if (!currentSet.SetEquals(seen))
        {
            throw new DesktopZoneException(
                DesktopZoneErrorCode.InvalidIconOrder,
                $"图标顺序必须完整包含区域“{zone.Title}”中的全部图标，且不能加入区域外图标。",
                zone.Id);
        }

        var updated = zone.WithIconIdentities(normalizedOrder);
        _zones[index] = updated;
        return updated;
    }

    public string? FindZoneIdForIcon(string iconIdentity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(iconIdentity);
        var normalizedIdentity = iconIdentity.Trim();

        foreach (var zone in _zones)
        {
            if (zone.IconIdentities.Contains(normalizedIdentity, StringComparer.Ordinal))
            {
                return zone.Id;
            }
        }

        return null;
    }

    /// <summary>
    /// 使用当前桌面快照对账：保留仍存在图标的归属，移除已消失图标，并返回新图标所在的未分组列表。
    /// </summary>
    public DesktopZoneReconciliationResult Reconcile(IReadOnlyList<DesktopIcon> currentIcons)
    {
        ArgumentNullException.ThrowIfNull(currentIcons);

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var presentOrder = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var icon in currentIcons)
        {
            if (icon is null)
            {
                throw new ArgumentException("桌面快照不能包含 null 图标。", nameof(currentIcons));
            }

            var identity = DesktopIconIdentityResolver.Resolve(icon);
            if (seen.Add(identity))
            {
                presentOrder.Add(identity);
                counts[identity] = 1;
            }
            else
            {
                counts[identity]++;
            }
        }

        var presentSet = new HashSet<string>(presentOrder, StringComparer.Ordinal);
        var ambiguous = new HashSet<string>(
            presentOrder.Where(identity => counts[identity] > 1),
            StringComparer.Ordinal);
        var removedMissing = new List<string>();

        for (var index = 0; index < _zones.Count; index++)
        {
            var zone = _zones[index];
            var retained = new List<string>(zone.IconIdentities.Count);
            var changed = false;

            foreach (var identity in zone.IconIdentities)
            {
                if (presentSet.Contains(identity))
                {
                    retained.Add(identity);
                }
                else
                {
                    removedMissing.Add(identity);
                    changed = true;
                }
            }

            if (changed)
            {
                _zones[index] = zone.WithIconIdentities(retained);
            }
        }

        _knownIconOrder.Clear();
        _knownIconOrder.AddRange(presentOrder);
        _ambiguousIconIdentities.Clear();
        _ambiguousIconIdentities.UnionWith(ambiguous);

        var assigned = BuildAssignedIdentitySet();
        var assignedOrder = presentOrder
            .Where(assigned.Contains)
            .ToArray();
        var ungrouped = presentOrder
            .Where(identity => !assigned.Contains(identity) && !ambiguous.Contains(identity))
            .ToArray();
        var ambiguousOrder = presentOrder
            .Where(ambiguous.Contains)
            .ToArray();

        return new DesktopZoneReconciliationResult(
            presentOrder.AsReadOnly(),
            Array.AsReadOnly(assignedOrder),
            Array.AsReadOnly(ungrouped),
            removedMissing.AsReadOnly(),
            Array.AsReadOnly(ambiguousOrder));
    }

    private void RemoveIconFromOtherZones(string iconIdentity, string keepZoneId)
    {
        for (var index = 0; index < _zones.Count; index++)
        {
            var zone = _zones[index];
            if (string.Equals(zone.Id, keepZoneId, StringComparison.Ordinal)
                || !zone.IconIdentities.Contains(iconIdentity, StringComparer.Ordinal))
            {
                continue;
            }

            _zones[index] = zone.WithIconIdentities(
                zone.IconIdentities.Where(identity =>
                    !string.Equals(identity, iconIdentity, StringComparison.Ordinal)));
        }
    }

    private int FindZoneIndex(string zoneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneId);
        var normalizedId = zoneId.Trim();

        for (var index = 0; index < _zones.Count; index++)
        {
            if (string.Equals(_zones[index].Id, normalizedId, StringComparison.Ordinal))
            {
                return index;
            }
        }

        throw new DesktopZoneException(
            DesktopZoneErrorCode.ZoneNotFound,
            $"未找到区域：{normalizedId}",
            normalizedId);
    }

    private HashSet<string> BuildAssignedIdentitySet()
    {
        var assigned = new HashSet<string>(StringComparer.Ordinal);
        foreach (var zone in _zones)
        {
            assigned.UnionWith(zone.IconIdentities);
        }

        return assigned;
    }
}
