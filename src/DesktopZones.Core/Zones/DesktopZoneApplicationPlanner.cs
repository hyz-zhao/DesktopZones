using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Zones;

/// <summary>将区域预览落到原生桌面网格，避让未参与整理的图标，并生成使用 Shell 客户区坐标的移动计划。</summary>
public static class DesktopZoneApplicationPlanner
{
    public static DesktopZoneLayoutPlan CreateLayout(DesktopSnapshot snapshot,
        IReadOnlyList<DesktopZoneMonitor> monitors, DesktopZoneWorkspace workspace,
        DesktopIconCoordinateSpace coordinates)
    {
        var initial = DesktopZoneLayoutEngine.CreatePlan(snapshot, monitors, workspace);
        var spacing = initial.IconSpacing;
        var activeIdentities = initial.Placements.Select(item => item.IconIdentity)
            .Concat(initial.Overflow.Select(item => item.IconIdentity)).ToHashSet(StringComparer.Ordinal);
        var occupied = snapshot.Icons.Where(icon => !activeIdentities.Contains(DesktopIconIdentityResolver.Resolve(icon))
                && icon.PositionAvailable)
            .Select(icon => coordinates.ToScreen(icon.Position)).ToList();
        var gridOrigin = GetGridOrigin(snapshot, coordinates);
        var placements = new List<DesktopZoneLayoutPlacement>();
        var overflow = new List<DesktopZoneLayoutOverflow>();
        var results = new List<DesktopZoneLayoutResult>();
        var diagnostics = initial.Diagnostics.Where(item => item.Code != DesktopZoneLayoutDiagnosticCode.ZoneCapacityExceeded).ToList();

        foreach (var result in initial.Zones)
        {
            var zone = workspace.GetZone(result.ZoneId);
            var candidates = initial.Placements.Where(item => item.ZoneId == zone.Id)
                .Select(item => (item.IconIdentity, item.Order))
                .Concat(initial.Overflow.Where(item => item.ZoneId == zone.Id).Select(item => (item.IconIdentity, item.Order)))
                .OrderBy(item => item.Order).ToArray();
            var cells = new List<(PixelPoint Position, int Row, int Column)>();
            var columns = 0;
            var rows = 0;
            if (result.ContentBounds is { } content && !zone.IsCollapsed)
            {
                var firstX = gridOrigin is { } anchorX ? AlignAtOrAfter(content.X, anchorX.X, spacing.Width) : content.X;
                var firstY = gridOrigin is { } anchorY ? AlignAtOrAfter(content.Y, anchorY.Y, spacing.Height) : content.Y;
                columns = Math.Max(0, (content.Right - firstX) / spacing.Width);
                rows = Math.Max(0, (content.Bottom - firstY) / spacing.Height);
                // 防止手工构造的异常分辨率产生无界网格枚举。
                if ((long)columns * rows > 100_000)
                {
                    throw new InvalidOperationException("区域网格过大，请缩小区域或检查图标间距。");
                }

                for (var index = 0; index < columns * rows; index++)
                {
                    var row = zone.Layout.Direction == DesktopZoneLayoutDirection.Row ? index / columns : index % rows;
                    var column = zone.Layout.Direction == DesktopZoneLayoutDirection.Row ? index % columns : index / rows;
                    var point = new PixelPoint(firstX + column * spacing.Width, firstY + row * spacing.Height);
                    if (!occupied.Any(other => Math.Abs((long)point.X - other.X) < spacing.Width
                        && Math.Abs((long)point.Y - other.Y) < spacing.Height))
                    {
                        cells.Add((point, row, column));
                    }
                }
            }

            var placed = Math.Min(candidates.Length, cells.Count);
            for (var order = 0; order < candidates.Length; order++)
            {
                var candidate = candidates[order];
                if (order < placed)
                {
                    var cell = cells[order];
                    placements.Add(new DesktopZoneLayoutPlacement(zone.Id, candidate.IconIdentity, cell.Position, cell.Row, cell.Column, order));
                    occupied.Add(cell.Position);
                }
                else
                {
                    overflow.Add(new DesktopZoneLayoutOverflow(zone.Id, candidate.IconIdentity, order));
                }
            }

            if (candidates.Length > placed)
            {
                diagnostics.Add(new DesktopZoneLayoutDiagnostic(DesktopZoneLayoutDiagnosticCode.ZoneCapacityExceeded, zone.Id, null,
                    $"区域“{zone.Title}”在对齐系统网格、避让其他图标后，还有 {candidates.Length - placed} 个图标放不下；请扩大区域或调整归属。"));
            }

            results.Add(result with
            {
                Columns = columns,
                Rows = rows,
                Capacity = cells.Count,
                PlacedCount = placed,
                OverflowCount = candidates.Length - placed
            });
        }

        return new DesktopZoneLayoutPlan(spacing, results.AsReadOnly(), placements.AsReadOnly(), overflow.AsReadOnly(), diagnostics.AsReadOnly());
    }

    public static DesktopIconMovePlan CreateMovePlan(DesktopSnapshot snapshot,
        DesktopZoneLayoutPlan layout, DesktopIconCoordinateSpace coordinates)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.Overflow.Count > 0 || layout.Diagnostics.Any(item => item.Code is
            DesktopZoneLayoutDiagnosticCode.IconNotFound or DesktopZoneLayoutDiagnosticCode.AmbiguousIconIdentity
            or DesktopZoneLayoutDiagnosticCode.MonitorNotFound))
        {
            throw new InvalidOperationException("布局中有溢出、缺失图标或不可用显示器。请先处理预览诊断，再应用到桌面。");
        }

        var zones = layout.Zones.Where(zone => zone.ZoneBounds is not null && zone.ConfiguredIconCount > 0).ToArray();
        for (var left = 0; left < zones.Length; left++)
        {
            for (var right = left + 1; right < zones.Length; right++)
            {
                if (zones[left].ZoneBounds!.Value.IntersectsWith(zones[right].ZoneBounds!.Value))
                {
                    throw new InvalidOperationException("参与整理的区域存在重叠，请先调整区域位置。");
                }
            }
        }

        var requests = layout.Placements.Select(item => new DesktopIconMoveRequest(item.IconIdentity, coordinates.ToShell(item.TargetPosition))).ToArray();
        return DesktopIconMovePlanner.CreatePlan(snapshot, requests);
    }

    private static PixelPoint? GetGridOrigin(DesktopSnapshot snapshot, DesktopIconCoordinateSpace coordinates)
    {
        const uint snapToGrid = 0x00000004;
        if ((snapshot.FolderFlags.GetValueOrDefault() & snapToGrid) == 0)
        {
            return null;
        }

        var spacing = snapshot.Spacing!.Value;
        var points = snapshot.Icons.Where(icon => icon.PositionAvailable).Select(icon => icon.Position).ToArray();
        if (points.Length == 0)
        {
            return null;
        }

        static int Remainder(int value, int step) => (int)(((long)value % step + step) % step);
        static int Mode(IEnumerable<int> values) => values.GroupBy(value => value)
            .OrderByDescending(group => group.Count()).ThenBy(group => group.Key).First().Key;
        return coordinates.ToScreen(new PixelPoint(Mode(points.Select(point => Remainder(point.X, spacing.Width))),
            Mode(points.Select(point => Remainder(point.Y, spacing.Height)))));
    }

    private static int AlignAtOrAfter(int minimum, int origin, int spacing)
    {
        var difference = (long)minimum - origin;
        var remainder = (difference % spacing + spacing) % spacing;
        return checked((int)(minimum + (remainder == 0 ? 0 : spacing - remainder)));
    }
}
