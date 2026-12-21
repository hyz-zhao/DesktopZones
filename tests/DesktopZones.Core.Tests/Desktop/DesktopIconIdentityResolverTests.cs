using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Tests.Desktop;

public sealed class DesktopIconIdentityResolverTests
{
    [Fact]
    public void Resolve_PrefersNormalizedFileSystemPath()
    {
        var icon = CreateIcon(
            fileSystemPath: @"c:\users\demo\desktop\example.lnk",
            parsingName: "shell:desktop\\example.lnk",
            itemId: "AQAAAA==",
            displayName: "Example");

        var identity = DesktopIconIdentityResolver.Resolve(icon);

        Assert.Equal(@"path:C:\USERS\DEMO\DESKTOP\EXAMPLE.LNK", identity);
    }

    [Fact]
    public void Resolve_FallsBackThroughParsingNameItemIdAndDisplayName()
    {
        var parsingIcon = CreateIcon(parsingName: "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}");
        var itemIcon = CreateIcon(itemId: "AQAAAA==");
        var displayIcon = CreateIcon(displayName: " 此电脑 ");

        Assert.Equal("parsing:::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", DesktopIconIdentityResolver.Resolve(parsingIcon));
        Assert.Equal("itemid:AQAAAA==", DesktopIconIdentityResolver.Resolve(itemIcon));
        Assert.Equal("display:此电脑", DesktopIconIdentityResolver.Resolve(displayIcon));
    }

    private static DesktopIcon CreateIcon(
        string? fileSystemPath = null,
        string? parsingName = null,
        string? itemId = null,
        string? displayName = null)
    {
        return new DesktopIcon(
            Index: 0,
            DisplayName: displayName ?? "Item",
            ParsingName: parsingName,
            FileSystemPath: fileSystemPath,
            ItemId: itemId,
            Kind: DesktopIconKind.Unknown,
            Position: new PixelPoint(0, 0));
    }
}
