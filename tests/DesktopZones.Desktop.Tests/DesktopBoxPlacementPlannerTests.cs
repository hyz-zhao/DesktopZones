using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;

namespace DesktopZones.Desktop.Tests;

public sealed class DesktopBoxPlacementPlannerTests
{
    private static readonly DesktopMonitorInfo Primary = new("main", new PixelRect(0, 0, 1600, 900),
        new PixelRect(0, 0, 1600, 850), true, 1, 1);
    private static readonly DesktopMonitorInfo Secondary = new("second", new PixelRect(-1920, -100, 1920, 1080),
        new PixelRect(-1920, -100, 1920, 1020), false, 1.5, 1.5);

    [Fact]
    public void Place_MissingMonitorUsesPrimaryThenReturnsToOriginalBoundsWithoutEditingZone()
    {
        var original = Zone("work", "second", locked: true);
        var temporarily = Assert.Single(DesktopBoxPlacementPlanner.Plan([original], [Primary]));
        var restored = Assert.Single(DesktopBoxPlacementPlanner.Plan([original], [Primary, Secondary]));

        Assert.Same(original, temporarily.Definition);
        Assert.True(temporarily.IsTemporary);
        Assert.Equal(Primary, temporarily.Monitor);
        Assert.Equal(360, temporarily.Bounds.Width);
        Assert.Equal(280, temporarily.Bounds.Height);
        Assert.False(restored.IsTemporary);
        Assert.Equal(original.Zone.Bounds.ToPixelRect(Secondary.Bounds), restored.Bounds);
        Assert.Equal("second", restored.Definition.Zone.MonitorId);
        Assert.True(restored.Definition.Zone.IsLocked);
        Assert.Equal(["one", "two"], restored.Definition.Zone.IconIdentities);
    }

    [Fact]
    public void Place_KeepsExistingBoxesAndAvoidsOverlapWhenSpaceIsAvailable()
    {
        var existing = Zone("primary-box", "main");
        var first = Zone("first", "disconnected");
        var second = Zone("second", "disconnected");
        var placements = DesktopBoxPlacementPlanner.Plan([first, existing, second], [Primary]);

        Assert.Equal([first, existing, second], placements.Select(item => item.Definition));
        Assert.Equal(existing.Zone.Bounds.ToPixelRect(Primary.Bounds), placements[1].Bounds);
        Assert.False(placements[0].Bounds.IntersectsWith(placements[1].Bounds));
        Assert.False(placements[2].Bounds.IntersectsWith(placements[1].Bounds));
        Assert.False(placements[2].Bounds.IntersectsWith(placements[0].Bounds));
    }

    [Fact]
    public void Place_ShrinkingWorkAreaClampsGeometryEvenWhenTheZoneIsLocked()
    {
        var original = Zone("edge", "SECOND", locked: true);
        var changedDisplay = Secondary with { WorkArea = new PixelRect(-1920, -100, 450, 300) };

        var placement = Assert.Single(DesktopBoxPlacementPlanner.Plan([original], [Primary, changedDisplay]));

        Assert.False(placement.IsTemporary);
        Assert.Equal(changedDisplay, placement.Monitor);
        Assert.InRange(placement.Bounds.X, changedDisplay.WorkArea.X, changedDisplay.WorkArea.Right - placement.Bounds.Width);
        Assert.InRange(placement.Bounds.Y, changedDisplay.WorkArea.Y, changedDisplay.WorkArea.Bottom - placement.Bounds.Height);
        Assert.Same(original, placement.Definition);
    }

    [Fact]
    public void Place_SmallOrMissingWorkAreaNeverCreatesOffscreenBoxes()
    {
        var definition = Zone("work", "offline");
        var tiny = Secondary with { WorkArea = new PixelRect(-1900, -80, 90, 110) };
        Assert.Equal(tiny.WorkArea, Assert.Single(DesktopBoxPlacementPlanner.Plan([definition], [tiny])).Bounds);
        Assert.Empty(DesktopBoxPlacementPlanner.Plan([definition], []));
        Assert.Empty(DesktopBoxPlacementPlanner.Plan([definition], [tiny with { WorkArea = default }]));
    }

    private static DesktopBoxDefinition Zone(string id, string monitorId, bool locked = false) => new(
        new DesktopZone(id, id, monitorId, new NormalizedRect(0.05, 0.07, 0.2, 0.25), iconIdentities: ["one", "two"], isLocked: locked), []);
}
