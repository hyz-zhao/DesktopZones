using DesktopZones.Core.Zones;

namespace DesktopZones.Desktop;

public sealed record DesktopBoxDefinition(DesktopZone Zone, DesktopMonitorInfo Monitor, IReadOnlyList<DesktopBoxEntry> Items);

public sealed class DesktopBoxBoundsChangedEventArgs(string zoneId, string monitorId, Core.Geometry.NormalizedRect bounds) : EventArgs
{
    public string ZoneId { get; } = zoneId;
    public string MonitorId { get; } = monitorId;
    public Core.Geometry.NormalizedRect Bounds { get; } = bounds;
}
