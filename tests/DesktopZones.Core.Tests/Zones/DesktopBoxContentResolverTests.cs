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
