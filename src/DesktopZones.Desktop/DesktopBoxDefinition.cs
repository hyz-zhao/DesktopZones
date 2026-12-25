using DesktopZones.Core.Zones;

namespace DesktopZones.Desktop;

public sealed record DesktopBoxDefinition(DesktopZone Zone, DesktopMonitorInfo Monitor, IReadOnlyList<DesktopBoxEntry> Items);

public sealed class DesktopBoxBoundsChangedEventArgs(string zoneId, string monitorId, Core.Geometry.NormalizedRect bounds) : EventArgs
{
    public string ZoneId { get; } = zoneId;
    public string MonitorId { get; } = monitorId;
    public Core.Geometry.NormalizedRect Bounds { get; } = bounds;
}

public sealed class DesktopBoxFilesDroppedEventArgs(string zoneId, IReadOnlyList<string> paths) : EventArgs
{
    public string ZoneId { get; } = zoneId;
    public IReadOnlyList<string> Paths { get; } = paths;
    public bool Accepted { get; set; }
}

public sealed class DesktopBoxItemPlacementEventArgs(
    string sourceZoneId, string targetZoneId, string identity, string? anchorIdentity, bool insertAfter) : EventArgs
{
    public string SourceZoneId { get; } = sourceZoneId;
    public string TargetZoneId { get; } = targetZoneId;
    public string Identity { get; } = identity;
    public string? AnchorIdentity { get; } = anchorIdentity;
    public bool InsertAfter { get; } = insertAfter;
}
