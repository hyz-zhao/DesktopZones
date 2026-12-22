using System.Text;
using System.Text.Json;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Zones;

namespace DesktopZones.Infrastructure.Snapshots;

/// <summary>保存本次实际移动图标的原位置及显示器环境。重启后仍可恢复，只恢复参与该次操作的图标。</summary>
public sealed class DesktopLayoutRecoveryStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public void Save(string path, DesktopSnapshot snapshot, IReadOnlyList<DesktopIconMove> moves,
        DesktopIconCoordinateSpace coordinates, IReadOnlyList<DesktopZoneMonitor> monitors)
    {
        var identities = moves.Select(move => move.IconIdentity).ToHashSet(StringComparer.Ordinal);
        var affected = snapshot.Icons.Where(icon => identities.Contains(DesktopIconIdentityResolver.Resolve(icon))).ToArray();
        var document = new DesktopLayoutRecoveryDocument(1, DateTimeOffset.UtcNow, coordinates, monitors, snapshot with { Icons = affected });
        Validate(document);
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(document, Options) + "\n", new UTF8Encoding(false));
            File.Move(temporary, fullPath, true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    public DesktopLayoutRecoveryDocument Load(string path)
    {
        try
        {
            var document = JsonSerializer.Deserialize<DesktopLayoutRecoveryDocument>(File.ReadAllText(path), Options)
                ?? throw new InvalidDataException("恢复快照为空。");
            Validate(document);
            return document;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            throw new InvalidDataException("恢复快照无效，无法恢复图标位置。", exception);
        }
    }

    private static void Validate(DesktopLayoutRecoveryDocument document)
    {
        if (document.SchemaVersion != 1 || document.Monitors is null || document.Monitors.Count == 0
            || document.Monitors.Any(monitor => monitor is null)
            || document.Snapshot?.Icons is not { Count: > 0 } icons
            || icons.Any(icon => icon is null || !icon.PositionAvailable))
        {
            throw new InvalidDataException("恢复快照版本或内容无效。");
        }

        if (icons.Select(DesktopIconIdentityResolver.Resolve).Distinct(StringComparer.Ordinal).Count() != icons.Count)
        {
            throw new InvalidDataException("恢复快照含重复图标身份。");
        }
    }
}

public sealed record DesktopLayoutRecoveryDocument(int SchemaVersion, DateTimeOffset SavedAtUtc,
    DesktopIconCoordinateSpace Coordinates, IReadOnlyList<DesktopZoneMonitor> Monitors, DesktopSnapshot Snapshot)
{
    public void EnsureSameDisplayEnvironment(DesktopIconCoordinateSpace currentCoordinates, IReadOnlyList<DesktopZoneMonitor> currentMonitors)
    {
        if (Coordinates != currentCoordinates || !Monitors.OrderBy(monitor => monitor.Id, StringComparer.Ordinal)
            .SequenceEqual(currentMonitors.OrderBy(monitor => monitor.Id, StringComparer.Ordinal)))
        {
            throw new InvalidOperationException("显示器位置、分辨率或任务栏工作区已变化。请恢复原显示器环境后再恢复原位置，避免把图标恢复到屏幕外。");
        }
    }
}
