using DesktopZones.Core.Geometry;

namespace DesktopZones.Desktop;

internal sealed record DesktopBoxPlacement(DesktopBoxDefinition Definition, DesktopMonitorInfo Monitor, PixelRect Bounds)
{
    public bool IsTemporary => !string.Equals(Definition.Zone.MonitorId, Monitor.DeviceName, StringComparison.OrdinalIgnoreCase);
}

/// <summary>把已保存的布局投影到当前显示器；离线回退和工作区裁剪都只影响显示。</summary>
internal static class DesktopBoxPlacementPlanner
{
    public static IReadOnlyList<DesktopBoxPlacement> Plan(IReadOnlyList<DesktopBoxDefinition> definitions, IReadOnlyList<DesktopMonitorInfo> monitors)
    {
        var available = monitors.Where(monitor => !monitor.Bounds.IsEmpty && !monitor.WorkArea.IsEmpty).ToArray();
        var primary = available.FirstOrDefault(monitor => monitor.IsPrimary) ?? available.FirstOrDefault();
        if (primary is null) return [];

        var placements = new DesktopBoxPlacement?[definitions.Count];
        var occupied = new List<PixelRect>();
        for (var index = 0; index < definitions.Count; index++)
        {
            var definition = definitions[index];
            if (definition.Zone.IsCollapsed) continue;
            var monitor = available.FirstOrDefault(item => string.Equals(item.DeviceName, definition.Zone.MonitorId, StringComparison.OrdinalIgnoreCase));
            if (monitor is null) continue;

            var bounds = DesktopBoxGeometry.ClampToWorkArea(definition.Zone.Bounds.ToPixelRect(monitor.Bounds), monitor);
            placements[index] = new DesktopBoxPlacement(definition, monitor, bounds);
            if (monitor == primary) occupied.Add(bounds);
        }

        var compact = DesktopBoxGeometry.DefaultBounds(primary, 0).ToPixelRect(primary.Bounds);
        var work = primary.WorkArea;
        var gapX = Math.Max(1, (int)Math.Round(16 * primary.DpiScaleX));
        var gapY = Math.Max(1, (int)Math.Round(16 * primary.DpiScaleY));
        using var slots = GridSlots().Where(bounds => occupied.All(other => !bounds.IntersectsWith(other))).GetEnumerator();
        var overflow = 0;
        for (var index = 0; index < definitions.Count; index++)
        {
            if (placements[index] is not null || definitions[index].Zone.IsCollapsed) continue;
            // 所有空位用完时错开临时框标题，不挪动已在主屏上的框。
            var bounds = slots.MoveNext() ? slots.Current : Cascade(overflow++);
            placements[index] = new DesktopBoxPlacement(definitions[index], primary, bounds);
        }

        return placements.OfType<DesktopBoxPlacement>().ToArray();

        IEnumerable<PixelRect> GridSlots()
        {
            var left = work.X + Math.Min(gapX, (work.Width - compact.Width) / 2);
            var top = work.Y + Math.Min(gapY, (work.Height - compact.Height) / 2);
            for (var y = top; y <= work.Bottom - compact.Height; y += compact.Height + gapY)
            for (var x = left; x <= work.Right - compact.Width; x += compact.Width + gapX)
                yield return compact with { X = x, Y = y };
        }

        PixelRect Cascade(int index)
        {
            var step = Math.Max(1, (int)Math.Round(42 * primary.DpiScaleY));
            var rows = (work.Height - compact.Height) / step + 1;
            var columns = (work.Width - compact.Width) / gapX + 1;
            return compact with { X = work.X + index / rows % columns * gapX, Y = work.Y + index % rows * step };
        }
    }
}
