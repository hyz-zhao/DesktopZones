using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;

namespace DesktopZones.Core.Tests.Zones;

public sealed class DesktopZoneApplicationPlannerTests
{
    private static readonly DesktopZoneMonitor Monitor = new("screen", new PixelRect(0, 0, 1000, 800), new PixelRect(0, 0, 1000, 800));

    [Fact]
    public void Coordinates_RoundTripNegativeDesktopOrigin()
    {
        var coordinates = new DesktopIconCoordinateSpace(new PixelPoint(-1920, -135));
        Assert.Equal(new PixelPoint(-1820, 65), coordinates.ToScreen(new PixelPoint(100, 200)));
        Assert.Equal(new PixelPoint(100, 200), coordinates.ToShell(new PixelPoint(-1820, 65)));
    }

    [Fact]
    public void CreateLayout_AvoidsUnassignedIcons_AndAlignsShellGrid()
    {
        var selected = Icon(0, "A", 14, 137);
        var unassigned = Icon(1, "B", 90, 237);
        var snapshot = Snapshot([selected, unassigned]);
        var coordinates = new DesktopIconCoordinateSpace(new PixelPoint(0, -135));
        var workspace = Workspace(["display:A"]);
        var layout = DesktopZoneApplicationPlanner.CreateLayout(snapshot, [Monitor], workspace, coordinates);
        var placement = Assert.Single(layout.Placements);
        Assert.Equal(0, (placement.TargetPosition.X - 14) % 76);
        Assert.Equal(0, (placement.TargetPosition.Y + 135 - 37) % 100);
        var obstacle = coordinates.ToScreen(unassigned.Position);
        Assert.True(Math.Abs(placement.TargetPosition.X - obstacle.X) >= 76
            || Math.Abs(placement.TargetPosition.Y - obstacle.Y) >= 100);
        var plan = DesktopZoneApplicationPlanner.CreateMovePlan(snapshot, layout, coordinates);
        Assert.Equal(coordinates.ToShell(placement.TargetPosition), Assert.Single(plan.Moves).TargetPosition);
        Assert.Equal("display:A", plan.Moves[0].IconIdentity);
        Assert.Equal(unassigned.Position, snapshot.Icons[1].Position);
    }

    [Fact]
    public void Application_RejectsOverflow_RatherThanLeavingAssignedItemsBehind()
    {
        var snapshot = Snapshot([Icon(0, "A", 14, 137)]);
        var workspace = Workspace(["display:A"], new NormalizedRect(0, 0, 0.01, 0.01));
        var layout = DesktopZoneApplicationPlanner.CreateLayout(snapshot, [Monitor], workspace, default);
        Assert.Single(layout.Overflow);
        Assert.Throws<InvalidOperationException>(() => DesktopZoneApplicationPlanner.CreateMovePlan(snapshot, layout, default));
    }

    [Fact]
    public void Application_RejectsAutoArrangeEnabled()
    {
        var snapshot = Snapshot([Icon(0, "A", 14, 137)]) with { AutoArrange = true };
        var layout = DesktopZoneApplicationPlanner.CreateLayout(snapshot, [Monitor], Workspace(["display:A"]), default);
        var exception = Assert.Throws<DesktopIconMovePlanException>(() =>
            DesktopZoneApplicationPlanner.CreateMovePlan(snapshot, layout, default));
        Assert.Equal(DesktopIconMovePlanErrorCode.AutoArrangeEnabled, exception.Code);
    }

    [Fact]
    public void RepeatedLayout_PreservesTargetsAfterAssignedIconsMoved()
    {
        var snapshot = Snapshot([Icon(0, "A", 14, 137), Icon(1, "B", 90, 137)]);
        var workspace = Workspace(["display:A", "display:B"]);
        var coordinates = new DesktopIconCoordinateSpace(new PixelPoint(0, -135));
        var first = DesktopZoneApplicationPlanner.CreateLayout(snapshot, [Monitor], workspace, coordinates);
        var moved = snapshot with
        {
            Icons = snapshot.Icons.Select(icon => icon with
            {
                Position = coordinates.ToShell(first.Placements.Single(item => item.IconIdentity == DesktopIconIdentityResolver.Resolve(icon)).TargetPosition),
            }).ToArray()
        };
        var second = DesktopZoneApplicationPlanner.CreateLayout(moved, [Monitor], workspace, coordinates);
        Assert.Equal(first.Placements, second.Placements);
    }

    [Fact]
    public void Application_RejectsMissingIconInsteadOfPartialApply()
    {
        var snapshot = Snapshot([Icon(0, "A", 14, 137)]);
        var layout = DesktopZoneApplicationPlanner.CreateLayout(snapshot, [Monitor], Workspace(["display:A", "display:missing"]), default);
        Assert.Throws<InvalidOperationException>(() => DesktopZoneApplicationPlanner.CreateMovePlan(snapshot, layout, default));
    }

    private static DesktopZoneWorkspace Workspace(string[] identities, NormalizedRect? bounds = null) => new(
    [
        new DesktopZone("work", "工作", Monitor.Id, bounds ?? new NormalizedRect(0.05, 0.05, 0.8, 0.8), iconIdentities: identities),
    ]);

    private static DesktopIcon Icon(int index, string name, int x, int y) =>
        new(index, name, null, null, null, DesktopIconKind.Folder, new PixelPoint(x, y));

    private static DesktopSnapshot Snapshot(DesktopIcon[] icons) =>
        new(1234, icons.Length, 1, new PixelSize(76, 100), new PixelSize(96, 49), false, 4, icons, []);
}
