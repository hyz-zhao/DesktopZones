using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Zones;

/// <summary>
/// 区域布局使用的显示器物理边界与工作区。WorkArea 通常不包含任务栏。
/// </summary>
public sealed record DesktopZoneMonitor
{
    public DesktopZoneMonitor(
        string id,
        PixelRect bounds,
        PixelRect workArea,
        bool isPrimary = false)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("显示器标识不能为空。", nameof(id));
        }

        if (bounds.IsEmpty)
        {
            throw new ArgumentException("显示器边界必须具有正宽度和正高度。", nameof(bounds));
        }

        if (workArea.IsEmpty)
        {
            throw new ArgumentException("显示器工作区必须具有正宽度和正高度。", nameof(workArea));
        }

        Id = id.Trim();
        Bounds = bounds;
        WorkArea = workArea;
        IsPrimary = isPrimary;
    }

    public string Id { get; }

    public PixelRect Bounds { get; }

    public PixelRect WorkArea { get; }

    public bool IsPrimary { get; }
}
