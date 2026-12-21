namespace DesktopZones.Desktop;

public sealed class DesktopLayerException : Exception
{
    public DesktopLayerException(string message)
        : base(message)
    {
    }

    public DesktopLayerException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
