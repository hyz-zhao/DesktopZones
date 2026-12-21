namespace DesktopZones.Shell;

internal sealed class ShellPositioningException : Exception
{
    public ShellPositioningException(string message, bool writeAttempted)
        : base(message)
    {
        WriteAttempted = writeAttempted;
    }

    public ShellPositioningException(string operation, int hresult, bool writeAttempted)
        : base(ShellDesktopException.FormatHResultMessage(operation, hresult))
    {
        WriteAttempted = writeAttempted;
    }

    public ShellPositioningException(string message, Exception innerException, bool writeAttempted)
        : base(message, innerException)
    {
        WriteAttempted = writeAttempted;
    }

    public bool WriteAttempted { get; }
}