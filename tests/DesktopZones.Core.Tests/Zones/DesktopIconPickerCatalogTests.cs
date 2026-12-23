using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;

namespace DesktopZones.Core.Tests.Zones;

public sealed class DesktopIconPickerCatalogTests
{
    [Fact]
    public void Browse_PutsUngroupedFirstAndShowsWhetherEachIconCanBeAdded()
    {
        var inTarget = Icon(0, "Alpha", DesktopIconKind.Shortcut);
        var inOther = Icon(1, "Beta", DesktopIconKind.Folder);
        var ungrouped = Icon(2, "Zulu", DesktopIconKind.File);
        var workspace = new DesktopZoneWorkspace([Zone("work", "工作与学习", inTarget), Zone("daily", "常用与灵感", inOther)]);

        var catalog = new DesktopIconPickerCatalog([inTarget, inOther, ungrouped], workspace, "work");

        Assert.Equal(["Zulu", "Beta", "Alpha"], catalog.Items.Select(item => item.Icon.DisplayName));
        Assert.Equal([DesktopIconPickerStatus.Ungrouped, DesktopIconPickerStatus.InAnotherZone, DesktopIconPickerStatus.InTargetZone],
            catalog.Items.Select(item => item.Status));
        Assert.Equal("常用与灵感", catalog.Items[1].OwnerTitle);
        Assert.True(catalog.Items[1].CanAdd);
        Assert.False(catalog.Items[2].CanAdd);
        Assert.Same(inOther, Assert.Single(catalog.Filter("bETA")).Icon);
        Assert.Single(catalog.Filter(null, onlyUngrouped: true));
        Assert.Equal("daily", workspace.FindZoneIdForIcon(catalog.Items[1].Identity));
    }

    [Fact]
    public void Filter_FindsHiddenFilenameAndDisplayNameWithTypeAndOwnershipFilters()
    {
        var shortcut = Icon(0, "浏览器", DesktopIconKind.Shortcut, @"C:\Users\Public\Desktop\Orca Browser.lnk");
        var folder = Icon(1, "Orca 资料", DesktopIconKind.Folder, @"C:\Users\Demo\Desktop\Orca 资料");
        var file = Icon(2, "需求文档", DesktopIconKind.File);
        var catalog = new DesktopIconPickerCatalog([file, folder, shortcut], new([Zone("work", "工作"), Zone("daily", "常用", shortcut)]), "work");

        Assert.Equal(2, catalog.Filter(" orca ").Count);
        Assert.Same(shortcut, Assert.Single(catalog.Filter("浏览器 .LnK", DesktopIconKind.Shortcut)).Icon);
        Assert.Same(folder, Assert.Single(catalog.Filter("orca", onlyUngrouped: true)).Icon);
        Assert.Same(folder, Assert.Single(catalog.Filter("orca", DesktopIconKind.Folder)).Icon);
        Assert.Empty(catalog.Filter("orca", DesktopIconKind.File));
        Assert.Empty(catalog.Filter("no results"));
    }

    [Fact]
    public void Browse_DistinguishesSameNamesWithDifferentPathsButBlocksAmbiguousIdentity()
    {
        var personal = Icon(0, "项目", DesktopIconKind.Folder, @"C:\Users\Demo\Desktop\项目");
        var shared = Icon(1, "项目", DesktopIconKind.Folder, @"C:\Users\Public\Desktop\项目");
        var duplicate = personal with { Index = 2 };
        var catalog = new DesktopIconPickerCatalog([personal, duplicate, shared], new([Zone("work", "工作")]), "work");

        var matches = catalog.Filter("项目", DesktopIconKind.Folder);
        Assert.Equal(3, matches.Count);
        Assert.Same(shared, Assert.Single(matches, match => match.CanAdd).Icon);
        Assert.All(matches.Where(match => !match.CanAdd), match => Assert.Equal(DesktopIconPickerStatus.Ambiguous, match.Status));
        Assert.Same(shared, Assert.Single(catalog.Filter("项目", onlyUngrouped: true)).Icon);
    }

    private static DesktopIcon Icon(int index, string name, DesktopIconKind kind, string? path = null) =>
        new(index, name, $"demo:{index}", path, null, kind, default);

    private static DesktopZone Zone(string id, string title, params DesktopIcon[] icons) =>
        new(id, title, "display", new NormalizedRect(0, 0, 0.1, 0.1), iconIdentities: icons.Select(DesktopIconIdentityResolver.Resolve));
}
