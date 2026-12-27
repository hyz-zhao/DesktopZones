using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;

namespace DesktopZones.Core.Tests.Zones;

public sealed class DesktopBoxContentResolverTests
{
    [Fact]
    public void SmallBox_RetainsAllAssignedItemsRegardlessOfViewport()
    {
        var icons = Enumerable.Range(0, 80).Select(index => Icon(index, $"Item{index:D2}")).ToArray();
        var identities = icons.Select(DesktopIconIdentityResolver.Resolve).Reverse().ToArray();
        var zone = Zone(identities);
        var content = DesktopBoxContentResolver.Resolve(zone, icons);
        Assert.Equal(80, content.Count);
        Assert.Equal(identities, content.Select(entry => entry.Identity));
        Assert.All(content, entry => Assert.True(entry.CanOpen));
    }

    [Fact]
    public void MissingAndAmbiguousItems_RemainAsNonLaunchablePlaceholders()
    {
        var duplicate = Icon(0, "Duplicate");
        var duplicateIdentity = DesktopIconIdentityResolver.Resolve(duplicate);
        var entries = DesktopBoxContentResolver.Resolve(Zone(["display:missing", duplicateIdentity]), [duplicate, duplicate with { Index = 1 }]);
        Assert.Equal(2, entries.Count);
        Assert.All(entries, entry => { Assert.False(entry.CanOpen); Assert.NotNull(entry.Problem); });
        Assert.All(entries, entry => Assert.Null(entry.LocationPath));
    }

    [Theory]
    [InlineData(DesktopIconKind.File, "资料.docx")]
    [InlineData(DesktopIconKind.Folder, "项目资料")]
    [InlineData(DesktopIconKind.Shortcut, "浏览器.lnk")]
    public void Location_UsesTheOriginalFileSystemEntryNotItsParsingTarget(DesktopIconKind kind, string name)
    {
        var path = Path.Combine(Path.GetTempPath(), "DesktopZones", name);
        var entry = new DesktopBoxEntry("test", Icon(0, name) with { Kind = kind, FileSystemPath = path, ParsingName = "not-this-item" }, null);

        Assert.Equal(path, entry.LocationPath);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("relative-file.lnk")]
    [InlineData("shell:desktop")]
    public void Location_DoesNotUseRelativeOrVirtualPaths(string? path)
    {
        var entry = new DesktopBoxEntry("test", Icon(0, "系统项目") with { FileSystemPath = path }, null);

        Assert.True(entry.CanOpen);
        Assert.Null(entry.LocationPath);
    }

    [Fact]
    public void Location_DoesNotTryToSelectAFileSystemRoot()
    {
        var root = Path.GetPathRoot(Path.GetTempPath());
        var entry = new DesktopBoxEntry("test", Icon(0, "根目录") with { FileSystemPath = root }, null);

        Assert.Null(entry.LocationPath);
    }

    [Fact]
    public void DisplayNameSort_IsDeterministicAndDoesNotChangeOwnership()
    {
        var icons = new[] { Icon(0, "zeta"), Icon(1, "Alpha"), Icon(2, "beta") };
        var zone = Zone(icons.Select(DesktopIconIdentityResolver.Resolve).ToArray())
            .WithLayout(new DesktopZoneLayoutOptions(sortMode: DesktopZoneSortMode.DisplayName));
        var entries = DesktopBoxContentResolver.Resolve(zone, icons);
        Assert.Equal(["Alpha", "beta", "zeta"], entries.Select(entry => entry.DisplayName));
        Assert.Equal(DesktopIconIdentityResolver.Resolve(icons[0]), zone.IconIdentities[0]);
    }

    private static DesktopIcon Icon(int index, string name) => new(index, name, $"demo:{index}:{name}", null, null, DesktopIconKind.Shortcut, default);
    private static DesktopZone Zone(string[] identities) => new("box", "小框", "display", new NormalizedRect(0, 0, 0.1, 0.1), iconIdentities: identities);
}
