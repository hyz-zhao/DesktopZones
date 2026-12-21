using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopZones.Core.Desktop;

namespace DesktopZones.Infrastructure.Snapshots;

/// <summary>
/// 将完整桌面快照以 UTF-8 JSON 原子写入本地磁盘，并提供带版本校验的读取能力。
/// 该类型只操作快照文件，不操作真实桌面文件。
/// </summary>
public sealed class DesktopSnapshotStore
{
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    public DesktopSnapshotDocument Save(
        string path,
        DesktopSnapshot snapshot,
        DateTimeOffset? savedAtUtc = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("快照保存路径不能为空。", nameof(path));
        }

        var validationError = GetSnapshotValidationError(snapshot);
        if (validationError is not null)
        {
            throw new ArgumentException(validationError, nameof(snapshot));
        }

        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new ArgumentException("无法确定快照保存目录。", nameof(path));
        Directory.CreateDirectory(directory);

        var document = new DesktopSnapshotDocument(
            CurrentSchemaVersion,
            savedAtUtc ?? DateTimeOffset.UtcNow,
            snapshot);
        var json = JsonSerializer.Serialize(document, SerializerOptions);
        var temporaryPath = Path.Combine(
            directory,
            $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            File.WriteAllText(temporaryPath, json, Utf8WithoutBom);
            File.Move(temporaryPath, fullPath, overwrite: true);
            return document;
        }
        finally
        {
            TryDeleteTemporaryFile(temporaryPath);
        }
    }

    public DesktopSnapshotDocument Load(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("快照读取路径不能为空。", nameof(path));
        }

        var fullPath = Path.GetFullPath(path);
        var json = File.ReadAllText(fullPath, Encoding.UTF8);

        DesktopSnapshotDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<DesktopSnapshotDocument>(json, SerializerOptions);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("快照文件不是有效的 DesktopZones JSON。", exception);
        }

        if (document is null)
        {
            throw new InvalidDataException("快照文件内容为空。");
        }

        if (document.SchemaVersion != CurrentSchemaVersion)
        {
            throw new InvalidDataException(
                $"不支持快照版本 {document.SchemaVersion}，当前仅支持版本 {CurrentSchemaVersion}。");
        }

        var validationError = GetSnapshotValidationError(document.Snapshot);
        if (validationError is not null)
        {
            throw new InvalidDataException($"快照内容无效：{validationError}");
        }

        return document;
    }

    private static string? GetSnapshotValidationError(DesktopSnapshot? snapshot)
    {
        if (snapshot is null)
        {
            return "快照不能为 null。";
        }

        if (snapshot.Icons is null)
        {
            return "快照缺少图标列表。";
        }

        if (snapshot.Warnings is null)
        {
            return "快照缺少警告列表。";
        }

        if (snapshot.ItemCount < 0)
        {
            return "快照图标数量不能为负数。";
        }

        foreach (var icon in snapshot.Icons)
        {
            if (icon is null)
            {
                return "快照图标列表包含 null。";
            }

            if (icon.Index < 0)
            {
                return $"快照包含负数图标索引：{icon.Index}。";
            }
        }

        return null;
    }

    private static void TryDeleteTemporaryFile(string temporaryPath)
    {
        try
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // 临时文件清理失败不应覆盖原始保存结果或异常。
        }
    }
}