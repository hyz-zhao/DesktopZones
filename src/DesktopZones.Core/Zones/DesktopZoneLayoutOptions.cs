namespace DesktopZones.Core.Zones;

/// <summary>
/// 区域内容布局选项。图标网格间距始终来自当前桌面快照。
/// </summary>
public sealed record DesktopZoneLayoutOptions
{
    public DesktopZoneLayoutOptions(
        DesktopZoneLayoutDirection direction = DesktopZoneLayoutDirection.Row,
        DesktopZoneSortMode sortMode = DesktopZoneSortMode.Manual,
        int padding = 12)
    {
        if (!Enum.IsDefined(direction))
        {
            throw new ArgumentOutOfRangeException(nameof(direction), "区域排列方向无效。");
        }

        if (!Enum.IsDefined(sortMode))
        {
            throw new ArgumentOutOfRangeException(nameof(sortMode), "区域图标排序方式无效。");
        }

        if (padding < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(padding), "区域内容内边距不能为负数。");
        }

        Direction = direction;
        SortMode = sortMode;
        Padding = padding;
    }

    public DesktopZoneLayoutDirection Direction { get; }

    public DesktopZoneSortMode SortMode { get; }

    public int Padding { get; }
}
