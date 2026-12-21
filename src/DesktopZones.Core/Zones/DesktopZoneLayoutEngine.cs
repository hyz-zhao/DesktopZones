using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Zones;

/// <summary>
/// 根据区域定义、显示器边界和当前桌面快照生成确定性网格布局。不访问 Shell，也不移动真实文件。
/// </summary>
public static class DesktopZoneLayoutEngine
{
    public static DesktopZoneLayoutPlan CreatePlan(
        DesktopSnapshot snapshot,
        IReadOnlyList<DesktopZoneMonitor> monitors,
        DesktopZoneWorkspace workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        return CreatePlan(snapshot, monitors, workspace.Zones);
    }

    public static DesktopZoneLayoutPlan CreatePlan(
        DesktopSnapshot snapshot,
        IReadOnlyList<DesktopZoneMonitor> monitors,
        IReadOnlyList<DesktopZone> zones)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(monitors);
        ArgumentNullException.ThrowIfNull(zones);

        if (snapshot.Icons is null)
        {
            throw new ArgumentException("桌面快照缺少图标列表。", nameof(snapshot));
        }

        var spacing = snapshot.Spacing
            ?? throw new DesktopZoneLayoutException(
                DesktopZoneLayoutErrorCode.IconSpacingUnavailable,
                "当前桌面快照没有可用的图标间距，无法计算区域网格。");

        if (spacing.Width <= 0 || spacing.Height <= 0)
        {
            throw new DesktopZoneLayoutException(
                DesktopZoneLayoutErrorCode.InvalidIconSpacing,
                $"图标间距必须为正数，当前为 {spacing.Width} x {spacing.Height}。");
        }

        var monitorIndex = BuildMonitorIndex(monitors);
        var iconIndex = BuildIconIndex(snapshot.Icons);
        ValidateAndIndexZones(zones);

        var zoneResults = new List<DesktopZoneLayoutResult>(zones.Count);
        var placements = new List<DesktopZoneLayoutPlacement>();
        var overflow = new List<DesktopZoneLayoutOverflow>();
        var diagnostics = new List<DesktopZoneLayoutDiagnostic>();

        foreach (var zone in zones)
        {
            LayoutZone(
                zone,
                monitorIndex,
                iconIndex,
                spacing,
                zoneResults,
                placements,
                overflow,
                diagnostics);
        }

        return new DesktopZoneLayoutPlan(
            spacing,
            zoneResults.AsReadOnly(),
            placements.AsReadOnly(),
            overflow.AsReadOnly(),
            diagnostics.AsReadOnly());
    }

    private static void LayoutZone(
        DesktopZone zone,
        IReadOnlyDictionary<string, DesktopZoneMonitor> monitorIndex,
        IReadOnlyDictionary<string, List<DesktopIcon>> iconIndex,
        PixelSize spacing,
        List<DesktopZoneLayoutResult> zoneResults,
        List<DesktopZoneLayoutPlacement> placements,
        List<DesktopZoneLayoutOverflow> overflow,
        List<DesktopZoneLayoutDiagnostic> diagnostics)
    {
        PixelRect? zoneBounds = null;
        PixelRect? contentBounds = null;
        var columns = 0;
        var rows = 0;
        var capacity = 0;
        var canPlace = false;

        if (!monitorIndex.TryGetValue(zone.MonitorId, out var monitor))
        {
            diagnostics.Add(new DesktopZoneLayoutDiagnostic(
                DesktopZoneLayoutDiagnosticCode.MonitorNotFound,
                zone.Id,
                null,
                $"区域“{zone.Title}”所属显示器 {zone.MonitorId} 不存在，已保留配置但不会放置图标。"));
        }
        else
        {
            zoneBounds = zone.Bounds.ToPixelRect(monitor.Bounds);

            if (zone.IsCollapsed)
            {
                diagnostics.Add(new DesktopZoneLayoutDiagnostic(
                    DesktopZoneLayoutDiagnosticCode.ZoneCollapsed,
                    zone.Id,
                    null,
                    $"区域“{zone.Title}”处于折叠状态，不参与图标排版。"));
            }
            else
            {
                ComputeGrid(
                    zone,
                    monitor,
                    zoneBounds.Value,
                    spacing,
                    out contentBounds,
                    out columns,
                    out rows,
                    out capacity,
                    diagnostics);
                canPlace = capacity > 0 && contentBounds is not null;
            }
        }

        var candidates = ResolveIcons(zone, iconIndex, diagnostics);
        SortCandidates(zone.Layout.SortMode, candidates);

        var placedCount = 0;
        var overflowCount = 0;

        if (zone.IsCollapsed)
        {
            zoneResults.Add(new DesktopZoneLayoutResult(
                zone.Id,
                zoneBounds,
                null,
                0,
                0,
                0,
                zone.IconIdentities.Count,
                candidates.Count,
                0,
                0));
            return;
        }

        for (var order = 0; order < candidates.Count; order++)
        {
            var candidate = candidates[order];

            if (canPlace && order < capacity)
            {
                var (row, column) = ResolveCell(
                    zone.Layout.Direction,
                    order,
                    columns,
                    rows);
                var content = contentBounds!.Value;
                var target = new PixelPoint(
                    checked(content.X + (column * spacing.Width)),
                    checked(content.Y + (row * spacing.Height)));

                placements.Add(new DesktopZoneLayoutPlacement(
                    zone.Id,
                    candidate.Identity,
                    target,
                    row,
                    column,
                    order));
                placedCount++;
            }
            else
            {
                overflow.Add(new DesktopZoneLayoutOverflow(
                    zone.Id,
                    candidate.Identity,
                    order));
                overflowCount++;
            }
        }

        if (overflowCount > 0)
        {
            diagnostics.Add(new DesktopZoneLayoutDiagnostic(
                DesktopZoneLayoutDiagnosticCode.ZoneCapacityExceeded,
                zone.Id,
                null,
                $"区域“{zone.Title}”有 {overflowCount} 个图标无法放入当前容量（{capacity}），未静默隐藏。"));
        }

        zoneResults.Add(new DesktopZoneLayoutResult(
            zone.Id,
            zoneBounds,
            contentBounds,
            columns,
            rows,
            capacity,
            zone.IconIdentities.Count,
            candidates.Count,
            placedCount,
            overflowCount));
    }

    private static void ComputeGrid(
        DesktopZone zone,
        DesktopZoneMonitor monitor,
        PixelRect zoneBounds,
        PixelSize spacing,
        out PixelRect? contentBounds,
        out int columns,
        out int rows,
        out int capacity,
        List<DesktopZoneLayoutDiagnostic> diagnostics)
    {
        contentBounds = null;
        columns = 0;
        rows = 0;
        capacity = 0;

        var monitorOverlap = Intersect(zoneBounds, monitor.Bounds);
        if (monitorOverlap is null)
        {
            diagnostics.Add(new DesktopZoneLayoutDiagnostic(
                DesktopZoneLayoutDiagnosticCode.ZoneOutsideMonitor,
                zone.Id,
                null,
                $"区域“{zone.Title}”没有与显示器 {monitor.Id} 的边界重叠。"));
            return;
        }

        if (!Contains(monitor.Bounds, zoneBounds))
        {
            diagnostics.Add(new DesktopZoneLayoutDiagnostic(
                DesktopZoneLayoutDiagnosticCode.ZonePartiallyOutsideMonitor,
                zone.Id,
                null,
                $"区域“{zone.Title}”部分超出显示器 {monitor.Id} 边界。"));
        }

        var workAreaOverlap = Intersect(zoneBounds, monitor.WorkArea);
        if (workAreaOverlap is null)
        {
            diagnostics.Add(new DesktopZoneLayoutDiagnostic(
                DesktopZoneLayoutDiagnosticCode.ZoneOutsideWorkArea,
                zone.Id,
                null,
                $"区域“{zone.Title}”没有与显示器 {monitor.Id} 的工作区重叠。"));
            return;
        }

        if (!Contains(monitor.WorkArea, zoneBounds))
        {
            diagnostics.Add(new DesktopZoneLayoutDiagnostic(
                DesktopZoneLayoutDiagnosticCode.ZonePartiallyOutsideWorkArea,
                zone.Id,
                null,
                $"区域“{zone.Title}”部分超出显示器 {monitor.Id} 的工作区，超出部分不会用于排版。"));
        }

        var usableBounds = Intersect(monitorOverlap.Value, monitor.WorkArea);
        if (usableBounds is null)
        {
            diagnostics.Add(new DesktopZoneLayoutDiagnostic(
                DesktopZoneLayoutDiagnosticCode.ZoneOutsideWorkArea,
                zone.Id,
                null,
                $"区域“{zone.Title}”与显示器 {monitor.Id} 的工作区没有可用的重叠区域。"));
            return;
        }

        var horizontalInset = zone.Style.BorderThickness + zone.Layout.Padding;
        var topInset = zone.Style.BorderThickness + zone.Style.TitleBarHeight + zone.Layout.Padding;
        var bottomInset = zone.Style.BorderThickness + zone.Layout.Padding;

        var width = usableBounds.Value.Width - (horizontalInset * 2);
        var height = usableBounds.Value.Height - topInset - bottomInset;

        if (width <= 0 || height <= 0)
        {
            diagnostics.Add(new DesktopZoneLayoutDiagnostic(
                DesktopZoneLayoutDiagnosticCode.ContentAreaEmpty,
                zone.Id,
                null,
                $"区域“{zone.Title}”扣除标题栏、边框和内边距后没有可用内容区。"));
            return;
        }

        var content = new PixelRect(
            usableBounds.Value.X + horizontalInset,
            usableBounds.Value.Y + topInset,
            width,
            height);
        contentBounds = content;

        columns = width / spacing.Width;
        rows = height / spacing.Height;

        if (columns <= 0 || rows <= 0)
        {
            diagnostics.Add(new DesktopZoneLayoutDiagnostic(
                DesktopZoneLayoutDiagnosticCode.ContentAreaEmpty,
                zone.Id,
                null,
                $"区域“{zone.Title}”的内容区 {width} x {height} 无法容纳一个 {spacing.Width} x {spacing.Height} 的图标网格单元。"));
            return;
        }

        var longCapacity = (long)columns * rows;
        capacity = longCapacity > int.MaxValue ? int.MaxValue : (int)longCapacity;
    }

    private static List<IconCandidate> ResolveIcons(
        DesktopZone zone,
        IReadOnlyDictionary<string, List<DesktopIcon>> iconIndex,
        List<DesktopZoneLayoutDiagnostic> diagnostics)
    {
        var candidates = new List<IconCandidate>(zone.IconIdentities.Count);

        foreach (var identity in zone.IconIdentities)
        {
            if (!iconIndex.TryGetValue(identity, out var matches))
            {
                diagnostics.Add(new DesktopZoneLayoutDiagnostic(
                    DesktopZoneLayoutDiagnosticCode.IconNotFound,
                    zone.Id,
                    identity,
                    $"区域“{zone.Title}”引用的图标不存在于当前桌面快照：{identity}"));
                continue;
            }

            if (matches.Count != 1)
            {
                diagnostics.Add(new DesktopZoneLayoutDiagnostic(
                    DesktopZoneLayoutDiagnosticCode.AmbiguousIconIdentity,
                    zone.Id,
                    identity,
                    $"区域“{zone.Title}”引用的图标身份不唯一，已跳过：{identity}"));
                continue;
            }

            candidates.Add(new IconCandidate(identity, matches[0]));
        }

        return candidates;
    }

    private static void SortCandidates(
        DesktopZoneSortMode sortMode,
        List<IconCandidate> candidates)
    {
        switch (sortMode)
        {
            case DesktopZoneSortMode.Manual:
                return;

            case DesktopZoneSortMode.DisplayName:
                candidates.Sort(CompareByDisplayName);
                return;

            case DesktopZoneSortMode.Kind:
                candidates.Sort(CompareByKind);
                return;

            default:
                throw new ArgumentOutOfRangeException(nameof(sortMode), "区域图标排序方式无效。");
        }
    }

    private static int CompareByDisplayName(IconCandidate left, IconCandidate right)
    {
        var displayNameComparison = StringComparer.OrdinalIgnoreCase.Compare(
            left.Icon.DisplayName?.Trim() ?? string.Empty,
            right.Icon.DisplayName?.Trim() ?? string.Empty);

        return displayNameComparison != 0
            ? displayNameComparison
            : StringComparer.Ordinal.Compare(left.Identity, right.Identity);
    }

    private static int CompareByKind(IconCandidate left, IconCandidate right)
    {
        var kindComparison = left.Icon.Kind.CompareTo(right.Icon.Kind);
        return kindComparison != 0
            ? kindComparison
            : CompareByDisplayName(left, right);
    }

    private static (int Row, int Column) ResolveCell(
        DesktopZoneLayoutDirection direction,
        int order,
        int columns,
        int rows)
    {
        return direction switch
        {
            DesktopZoneLayoutDirection.Row => (order / columns, order % columns),
            DesktopZoneLayoutDirection.Column => (order % rows, order / rows),
            _ => throw new ArgumentOutOfRangeException(nameof(direction), "区域排列方向无效。"),
        };
    }

    private static Dictionary<string, DesktopZoneMonitor> BuildMonitorIndex(
        IReadOnlyList<DesktopZoneMonitor> monitors)
    {
        var result = new Dictionary<string, DesktopZoneMonitor>(StringComparer.Ordinal);

        foreach (var monitor in monitors)
        {
            if (monitor is null)
            {
                throw new ArgumentException("显示器集合不能包含 null。", nameof(monitors));
            }

            if (!result.TryAdd(monitor.Id, monitor))
            {
                throw new DesktopZoneLayoutException(
                    DesktopZoneLayoutErrorCode.DuplicateMonitorId,
                    $"显示器标识重复：{monitor.Id}");
            }
        }

        return result;
    }

    private static Dictionary<string, List<DesktopIcon>> BuildIconIndex(
        IReadOnlyList<DesktopIcon> icons)
    {
        var result = new Dictionary<string, List<DesktopIcon>>(StringComparer.Ordinal);

        foreach (var icon in icons)
        {
            if (icon is null)
            {
                throw new DesktopZoneLayoutException(
                    DesktopZoneLayoutErrorCode.InvalidIcon,
                    "桌面快照包含 null 图标。");
            }

            var identity = DesktopIconIdentityResolver.Resolve(icon);
            if (!result.TryGetValue(identity, out var matches))
            {
                matches = [];
                result.Add(identity, matches);
            }

            matches.Add(icon);
        }

        return result;
    }

    private static void ValidateAndIndexZones(IReadOnlyList<DesktopZone> zones)
    {
        var zoneIds = new HashSet<string>(StringComparer.Ordinal);
        var iconOwners = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var zone in zones)
        {
            if (zone is null)
            {
                throw new ArgumentException("区域集合不能包含 null。", nameof(zones));
            }

            if (!zoneIds.Add(zone.Id))
            {
                throw new DesktopZoneLayoutException(
                    DesktopZoneLayoutErrorCode.DuplicateZoneId,
                    $"区域标识重复：{zone.Id}",
                    zone.Id);
            }

            foreach (var iconIdentity in zone.IconIdentities)
            {
                if (iconOwners.TryGetValue(iconIdentity, out var ownerZoneId))
                {
                    throw new DesktopZoneLayoutException(
                        DesktopZoneLayoutErrorCode.DuplicateIconAssignment,
                        $"图标“{iconIdentity}”同时属于区域 {ownerZoneId} 和 {zone.Id}。",
                        zone.Id,
                        iconIdentity);
                }

                iconOwners.Add(iconIdentity, zone.Id);
            }
        }
    }

    private static PixelRect? Intersect(PixelRect left, PixelRect right)
    {
        var x = Math.Max(left.X, right.X);
        var y = Math.Max(left.Y, right.Y);
        var rightEdge = Math.Min(left.Right, right.Right);
        var bottomEdge = Math.Min(left.Bottom, right.Bottom);

        if (x >= rightEdge || y >= bottomEdge)
        {
            return null;
        }

        return new PixelRect(x, y, rightEdge - x, bottomEdge - y);
    }

    private static bool Contains(PixelRect outer, PixelRect inner)
    {
        return !inner.IsEmpty
            && inner.X >= outer.X
            && inner.Y >= outer.Y
            && inner.Right <= outer.Right
            && inner.Bottom <= outer.Bottom;
    }

    private sealed record IconCandidate(string Identity, DesktopIcon Icon);
}
