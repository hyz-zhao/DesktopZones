using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;

namespace DesktopZones.Core.Tests.Zones;

public sealed class DesktopZoneIconReorderTests
{
    [Theory]
    [InlineData("A", "D", true, "BCDA")]
    [InlineData("D", "A", false, "DABC")]
    [InlineData("A", "C", false, "BACD")]
    [InlineData("D", "B", true, "ABDC")]
    public void Move_InsertsBeforeOrAfterAnchorWithoutChangingOwnership(string source, string anchor, bool after, string expected)
    {
        var workspace = Workspace();
        var before = workspace.GetZone("work");

        Assert.True(workspace.MoveIconWithinZone("work", source, anchor, after));

        var work = workspace.GetZone("work");
        Assert.Equal(expected, string.Concat(work.IconIdentities));
        Assert.True(work.IsLocked);
        Assert.Equal(before.Bounds, work.Bounds);
        Assert.Equal("work", workspace.FindZoneIdForIcon(source));
        Assert.Equal(["E"], workspace.GetZone("daily").IconIdentities);
    }

    [Theory]
    [InlineData("A", "A", false)]
    [InlineData("A", "A", true)]
    [InlineData("A", "B", false)]
    [InlineData("B", "A", true)]
    public void Move_ToSameSlotIsANoOp(string source, string anchor, bool after)
    {
        var workspace = Workspace();
        var before = workspace.GetZone("work");

        Assert.False(workspace.MoveIconWithinZone("work", source, anchor, after));
        Assert.Same(before, workspace.GetZone("work"));
    }

    [Theory]
    [InlineData("A", "E")]
    [InlineData("E", "A")]
    [InlineData("A", "missing")]
    public void Move_RejectsItemsOutsideTheTargetZone(string source, string anchor)
    {
        var workspace = Workspace();

        Assert.Throws<DesktopZoneException>(() => workspace.MoveIconWithinZone("work", source, anchor, false));
        Assert.Equal(["A", "B", "C", "D"], workspace.GetZone("work").IconIdentities);
        Assert.Equal("daily", workspace.FindZoneIdForIcon("E"));
    }

    [Theory]
    [InlineData(DesktopZoneSortMode.DisplayName)]
    [InlineData(DesktopZoneSortMode.Kind)]
    public void Move_DoesNotChangeAutomaticallySortedZones(DesktopZoneSortMode mode)
    {
        var workspace = Workspace(mode);
        var before = workspace.GetZone("work");

        Assert.Throws<DesktopZoneException>(() => workspace.MoveIconWithinZone("work", "A", "D", true));
        Assert.Same(before, workspace.GetZone("work"));
    }

    [Theory]
    [InlineData(false, "ADBCE")]
    [InlineData(true, "ABDCE")]
    public void Transfer_IntoManualZoneCanInsertAtAnchor(bool after, string expected)
    {
        var workspace = Workspace();
        workspace.AssignIcon("daily", "D");
        workspace.AssignIcon("work", "E");

        workspace.TransferIcon("daily", "work", "D", "B", after);

        Assert.Equal(expected, string.Concat(workspace.GetZone("work").IconIdentities));
        Assert.Empty(workspace.GetZone("daily").IconIdentities);
        Assert.Equal("work", workspace.FindZoneIdForIcon("D"));
    }

    [Fact]
    public void Transfer_IntoEmptyOrAutomaticallySortedZoneKeepsSortMode()
    {
        var workspace = Workspace(DesktopZoneSortMode.DisplayName);
        workspace.UnassignIcon("E");

        workspace.TransferIcon("work", "daily", "A");
        workspace.TransferIcon("daily", "work", "A");

        Assert.Equal(["B", "C", "D", "A"], workspace.GetZone("work").IconIdentities);
        Assert.Equal(DesktopZoneSortMode.DisplayName, workspace.GetZone("work").Layout.SortMode);
    }

    [Theory]
    [InlineData("E", null)]
    [InlineData("A", "missing")]
    [InlineData("A", "B")]
    public void Transfer_RejectsStaleSourceOrTargetWithoutChangingEitherZone(string identity, string? anchor)
    {
        var workspace = Workspace();

        Assert.Throws<DesktopZoneException>(() => workspace.TransferIcon("work", "daily", identity, anchor));
        Assert.Equal(["A", "B", "C", "D"], workspace.GetZone("work").IconIdentities);
        Assert.Equal(["E"], workspace.GetZone("daily").IconIdentities);
    }

    private static DesktopZoneWorkspace Workspace(DesktopZoneSortMode mode = DesktopZoneSortMode.Manual)
    {
        var bounds = new NormalizedRect(0, 0, 0.2, 0.2);
        return new DesktopZoneWorkspace([
            new DesktopZone("work", "工作", "monitor", bounds, layout: new DesktopZoneLayoutOptions(sortMode: mode),
                iconIdentities: ["A", "B", "C", "D"], isLocked: true),
            new DesktopZone("daily", "日常", "monitor", bounds, iconIdentities: ["E"]),
        ]);
    }
}
