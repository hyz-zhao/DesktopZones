namespace DesktopZones.Core.Zones;

public enum DesktopZoneErrorCode
{
    DuplicateZoneId = 0,
    ZoneNotFound = 1,
    ZoneLocked = 2,
    DuplicateIconAssignment = 3,
    InvalidIconOrder = 4,
}

public sealed class DesktopZoneException : Exception
{
    public DesktopZoneException(
        DesktopZoneErrorCode code,
        string message,
        string? zoneId = null)
        : base(message)
    {
        Code = code;
        ZoneId = zoneId;
    }

    public DesktopZoneErrorCode Code { get; }

    public string? ZoneId { get; }
}
