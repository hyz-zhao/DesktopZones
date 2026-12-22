using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Desktop;

/// <summary>Shell 图标位置相对桌面视图客户区；区域使用屏幕物理像素。两者不能直接混用。</summary>
public readonly record struct DesktopIconCoordinateSpace(PixelPoint ScreenOrigin)
{
    public PixelPoint ToScreen(PixelPoint shellPosition) => new(
        checked(shellPosition.X + ScreenOrigin.X), checked(shellPosition.Y + ScreenOrigin.Y));

    public PixelPoint ToShell(PixelPoint screenPosition) => new(
        checked(screenPosition.X - ScreenOrigin.X), checked(screenPosition.Y - ScreenOrigin.Y));
}
