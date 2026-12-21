using System.Collections.ObjectModel;
using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Zones;

/// <summary>
/// 不可变区域定义。区域以显示器为基准保存归一化位置，并保存本区域图标的稳定身份顺序。
/// </summary>
public sealed record DesktopZone
{
    private readonly ReadOnlyCollection<string> _iconIdentities;

    public DesktopZone(
        string id,
        string title,
        string monitorId,
        NormalizedRect bounds,
        DesktopZoneStyle? style = null,
        DesktopZoneLayoutOptions? layout = null,
        IEnumerable<string>? iconIdentities = null,
        bool isLocked = false,
        bool isCollapsed = false)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("区域标识不能为空。", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("区域标题不能为空。", nameof(title));
        }

        if (string.IsNullOrWhiteSpace(monitorId))
        {
            throw new ArgumentException("区域所属显示器标识不能为空。", nameof(monitorId));
        }

        Id = id.Trim();
        Title = title.Trim();
        MonitorId = monitorId.Trim();
        Bounds = bounds ?? throw new ArgumentNullException(nameof(bounds));
        Style = style ?? new DesktopZoneStyle();
        Layout = layout ?? new DesktopZoneLayoutOptions();
        _iconIdentities = NormalizeIconIdentities(iconIdentities);
        IsLocked = isLocked;
        IsCollapsed = isCollapsed;
    }

    public string Id { get; }

    public string Title { get; }

    public string MonitorId { get; }

    public NormalizedRect Bounds { get; }

    public DesktopZoneStyle Style { get; }

    public DesktopZoneLayoutOptions Layout { get; }

    public IReadOnlyList<string> IconIdentities => _iconIdentities;

    public bool IsLocked { get; }

    /// <summary>
    /// 折叠能力预留标记。折叠区域不参与图标排版。
    /// </summary>
    public bool IsCollapsed { get; }

    public DesktopZone Rename(string title)
    {
        return new DesktopZone(
            Id,
            title,
            MonitorId,
            Bounds,
            Style,
            Layout,
            IconIdentities,
            IsLocked,
            IsCollapsed);
    }

    public DesktopZone MoveTo(NormalizedRect bounds)
    {
        ArgumentNullException.ThrowIfNull(bounds);
        EnsureUnlocked("移动");

        return new DesktopZone(
            Id,
            Title,
            MonitorId,
            bounds,
            Style,
            Layout,
            IconIdentities,
            IsLocked,
            IsCollapsed);
    }

    public DesktopZone ResizeTo(double width, double height)
    {
        EnsureUnlocked("调整大小");
        return MoveTo(Bounds.WithSize(width, height));
    }

    public DesktopZone SetLocked(bool isLocked)
    {
        return new DesktopZone(
            Id,
            Title,
            MonitorId,
            Bounds,
            Style,
            Layout,
            IconIdentities,
            isLocked,
            IsCollapsed);
    }

    public DesktopZone SetCollapsed(bool isCollapsed)
    {
        return new DesktopZone(
            Id,
            Title,
            MonitorId,
            Bounds,
            Style,
            Layout,
            IconIdentities,
            IsLocked,
            isCollapsed);
    }

    public DesktopZone WithStyle(DesktopZoneStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return new DesktopZone(
            Id,
            Title,
            MonitorId,
            Bounds,
            style,
            Layout,
            IconIdentities,
            IsLocked,
            IsCollapsed);
    }

    public DesktopZone WithLayout(DesktopZoneLayoutOptions layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return new DesktopZone(
            Id,
            Title,
            MonitorId,
            Bounds,
            Style,
            layout,
            IconIdentities,
            IsLocked,
            IsCollapsed);
    }

    public DesktopZone WithIconIdentities(IEnumerable<string> iconIdentities)
    {
        ArgumentNullException.ThrowIfNull(iconIdentities);
        return new DesktopZone(
            Id,
            Title,
            MonitorId,
            Bounds,
            Style,
            Layout,
            iconIdentities,
            IsLocked,
            IsCollapsed);
    }

    private void EnsureUnlocked(string operation)
    {
        if (IsLocked)
        {
            throw new DesktopZoneException(
                DesktopZoneErrorCode.ZoneLocked,
                $"区域“{Title}”已锁定，不能{operation}。",
                Id);
        }
    }

    private static ReadOnlyCollection<string> NormalizeIconIdentities(
        IEnumerable<string>? iconIdentities)
    {
        if (iconIdentities is null)
        {
            return Array.AsReadOnly(Array.Empty<string>());
        }

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var iconIdentity in iconIdentities)
        {
            if (string.IsNullOrWhiteSpace(iconIdentity))
            {
                throw new ArgumentException("区域图标身份不能为空。", nameof(iconIdentities));
            }

            var normalized = iconIdentity.Trim();
            if (!seen.Add(normalized))
            {
                throw new ArgumentException(
                    $"区域中重复出现图标身份：{normalized}",
                    nameof(iconIdentities));
            }

            result.Add(normalized);
        }

        return Array.AsReadOnly(result.ToArray());
    }
}
