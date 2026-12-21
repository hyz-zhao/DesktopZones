namespace DesktopZones.Core.Desktop;

public enum DesktopIconMovePlanErrorCode
{
    EmptyRequests = 0,
    InvalidIdentity = 1,
    DuplicateRequestIdentity = 2,
    IconNotFound = 3,
    AmbiguousIdentity = 4,
    InvalidSourceIndex = 5,
    DuplicateSourceIndex = 6,
    SourcePositionUnavailable = 7,
    AutoArrangeEnabled = 8,
    AutoArrangeStateUnknown = 9,
    TargetOutsideAllowedAreas = 10,
    DuplicateSavedIdentity = 11,
}

public sealed class DesktopIconMovePlanException : Exception
{
    public DesktopIconMovePlanException(
        DesktopIconMovePlanErrorCode code,
        string message,
        string? iconIdentity = null)
        : base(message)
    {
        Code = code;
        IconIdentity = iconIdentity;
    }

    public DesktopIconMovePlanErrorCode Code { get; }

    public string? IconIdentity { get; }
}