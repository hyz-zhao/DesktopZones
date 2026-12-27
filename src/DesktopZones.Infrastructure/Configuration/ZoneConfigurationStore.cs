using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;

namespace DesktopZones.Infrastructure.Configuration;

/// <summary>
/// 仅保存 DesktopZones 自身的配置；原子替换，并保留上一次成功保存的 .bak 文件。
/// 未知版本和无效配置一律拒绝加载，不降级覆盖。
/// </summary>
public sealed class ZoneConfigurationStore
{
    public const int CurrentSchemaVersion = 1;
    private const int MaxConfigurationBytes = 4 * 1024 * 1024;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public DesktopZoneWorkspace Load(string path)
        => Load(path, out _);

    public DesktopZoneWorkspace Load(string path, out bool needsCompactLayout)
    {
        needsCompactLayout = false;
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxConfigurationBytes)
        {
            throw new InvalidDataException("区域配置超过 4 MB，已拒绝加载。");
        }

        try
        {
            using var reader = new StreamReader(stream);
            var document = JsonSerializer.Deserialize<ConfigurationDocument>(reader.ReadToEnd(), Options)
                ?? throw new InvalidDataException("区域配置不能为空。");
            if (document.SchemaVersion != CurrentSchemaVersion)
            {
                throw new InvalidDataException($"不支持配置版本 {document.SchemaVersion}，当前支持版本为 {CurrentSchemaVersion}。原文件不会被覆盖。");
            }
            if (document.BoxLayoutVersion is < 0 or > 1)
            {
                throw new InvalidDataException("不支持当前收纳框布局版本，原文件不会被覆盖。");
            }

            if (document.Zones is null || document.Zones.Any(zone => zone is null))
            {
                throw new InvalidDataException("区域配置缺少有效的区域列表。");
            }

            needsCompactLayout = document.BoxLayoutVersion < 1;
            return new DesktopZoneWorkspace(document.Zones.Select(zone => zone.ToZone()));
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or DesktopZoneException)
        {
            throw new InvalidDataException("区域配置无效，原文件不会被覆盖。", exception);
        }
    }

    public void Save(string path, DesktopZoneWorkspace workspace, bool keepBackup = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(workspace);
        var document = new ConfigurationDocument(
            CurrentSchemaVersion,
            workspace.Zones.Select(ZoneData.FromZone).ToArray(), BoxLayoutVersion: 1);
        var json = JsonSerializer.Serialize(document, Options) + "\n";
        if (Encoding.UTF8.GetByteCount(json) > MaxConfigurationBytes)
        {
            throw new InvalidDataException("区域配置超过 4 MB，未保存。");
        }
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var temporaryPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, json, new System.Text.UTF8Encoding(false));
            if (File.Exists(fullPath))
            {
                File.Replace(temporaryPath, fullPath, keepBackup ? fullPath + ".bak" : null);
            }
            else
            {
                File.Move(temporaryPath, fullPath);
            }
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private sealed record ConfigurationDocument(int SchemaVersion, IReadOnlyList<ZoneData> Zones, int BoxLayoutVersion = 0);

    private sealed record ZoneData(
        string Id,
        string Title,
        string MonitorId,
        NormalizedRect Bounds,
        DesktopZoneStyle Style,
        DesktopZoneLayoutOptions Layout,
        IReadOnlyList<string> IconIdentities,
        bool IsLocked,
        bool IsCollapsed)
    {
        public DesktopZone ToZone()
        {
            if (Bounds is null || Style is null || Layout is null || IconIdentities is null)
            {
                throw new InvalidDataException("区域配置缺少坐标、样式、布局或图标列表。");
            }

            return new DesktopZone(Id, Title, MonitorId, Bounds, Style, Layout, IconIdentities, IsLocked, IsCollapsed);
        }

        public static ZoneData FromZone(DesktopZone zone)
        {
            return new ZoneData(zone.Id, zone.Title, zone.MonitorId, zone.Bounds, zone.Style,
                zone.Layout, zone.IconIdentities, zone.IsLocked, zone.IsCollapsed);
        }
    }
}
