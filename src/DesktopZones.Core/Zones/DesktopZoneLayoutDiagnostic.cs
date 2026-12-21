namespace DesktopZones.Core.Zones;

public enum DesktopZoneLayoutDiagnosticCode
{
    MonitorNotFound = 0,
    ZoneCollapsed = 1,
    ZoneOutsideMonitor = 2,
    ZonePartiallyOutsideMonitor = 3,
    ZoneOutsideWorkArea = 4,
    ZonePartiallyOutsideWorkArea = 5,
    ContentAreaEmpty = 6,
    IconNotFound = 7,
    AmbiguousIconIdentity = 8,
    ZoneCapacityExceeded = 9,
}

public sealed record DesktopZoneLayoutDiagnostic(
    DesktopZoneLayoutDiagnosticCode Code,
    string ZoneId,
    string? IconIdentity,
    string Message);
