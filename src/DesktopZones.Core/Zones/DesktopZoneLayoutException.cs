namespace DesktopZones.Core.Zones;

public enum DesktopZoneLayoutErrorCode
{
    InvalidIconSpacing = 0,
    IconSpacingUnavailable = 1,
    DuplicateMonitorId = 2,
    DuplicateZoneId = 3,
    DuplicateIconAssignment = 4,
    InvalidIcon = 5,
}

public sealed class DesktopZoneLayoutException : Exception
{
    public DesktopZoneLayoutException(
        DesktopZoneLayoutErrorCode code,
        string message,
        string? zoneId = null,
        string? iconIdentity = null)
        : base(message)
    {
        Code = code;
        ZoneId = zoneId;
        IconIdentity = iconIdentity;
    }

    public DesktopZoneLayoutErrorCode Code { get; }

    public string? ZoneId { get; }

    public string? IconIdentity { get; }
}
