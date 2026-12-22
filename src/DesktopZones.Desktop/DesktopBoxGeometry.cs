using DesktopZones.Core.Geometry;

namespace DesktopZones.Desktop;

public static class DesktopBoxGeometry
{
    public static PixelRect ClampToWorkArea(PixelRect bounds, DesktopMonitorInfo monitor)
    {
        var work = monitor.WorkArea;
        var width = Math.Clamp(bounds.Width, Math.Min(work.Width, (int)Math.Ceiling(220 * monitor.DpiScaleX)), work.Width);
        var height = Math.Clamp(bounds.Height, Math.Min(work.Height, (int)Math.Ceiling(160 * monitor.DpiScaleY)), work.Height);
        return new PixelRect(Math.Clamp(bounds.X, work.X, work.Right - width),
            Math.Clamp(bounds.Y, work.Y, work.Bottom - height), width, height);
    }

    public static NormalizedRect Compact(NormalizedRect bounds, DesktopMonitorInfo monitor)
    {
        var physical = bounds.ToPixelRect(monitor.Bounds);
        return ToNormalized(ClampToWorkArea(physical with
        {
            Width = Math.Min(physical.Width, (int)Math.Round(360 * monitor.DpiScaleX)),
            Height = Math.Min(physical.Height, (int)Math.Round(280 * monitor.DpiScaleY)),
        }, monitor), monitor);
    }

    public static NormalizedRect DefaultBounds(DesktopMonitorInfo monitor, int index)
    {
        var width = (int)Math.Round(360 * monitor.DpiScaleX);
        var height = (int)Math.Round(280 * monitor.DpiScaleY);
        var gap = (int)Math.Round(20 * monitor.DpiScaleX);
        var columns = Math.Max(1, (monitor.WorkArea.Width - gap) / (width + gap));
        var bounds = new PixelRect(monitor.WorkArea.X + gap + index % columns * (width + gap),
            monitor.WorkArea.Y + gap + index / columns * (height + gap), width, height);
        return ToNormalized(ClampToWorkArea(bounds, monitor), monitor);
    }

    public static NormalizedRect ToNormalized(PixelRect bounds, DesktopMonitorInfo monitor) => new(
        (double)(bounds.X - monitor.Bounds.X) / monitor.Bounds.Width,
        (double)(bounds.Y - monitor.Bounds.Y) / monitor.Bounds.Height,
        (double)bounds.Width / monitor.Bounds.Width, (double)bounds.Height / monitor.Bounds.Height);
}
