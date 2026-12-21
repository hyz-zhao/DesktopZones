using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;
using DesktopZones.Infrastructure.Snapshots;
using DesktopZones.Shell;

namespace DesktopZones.ShellProbe;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        var options = new ProbeOptions();

        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];

            switch (argument)
            {
                case "--help":
                case "-h":
                    PrintHelp();
                    return 0;

                case "--json":
                    options.ShowJson = true;
                    break;

                case "--allow-write":
                    options.AllowWrite = true;
                    break;

                case "--save":
                    if (!TryReadOptionValue(args, ref index, argument, out var savePath, out var saveError))
                    {
                        return PrintArgumentError(saveError!);
                    }

                    options.SavePath = savePath;
                    break;

                case "--restore":
                    if (!TryReadOptionValue(args, ref index, argument, out var restorePath, out var restoreError))
                    {
                        return PrintArgumentError(restoreError!);
                    }

                    options.RestorePath = restorePath;
                    break;

                case "--move":
                    if (!TryReadOptionValue(args, ref index, argument, out var moveValue, out var moveError))
                    {
                        return PrintArgumentError(moveError!);
                    }

                    if (!TryParseMoveSpec(moveValue, out var moveSpec, out var parseError))
                    {
                        return PrintArgumentError(parseError!);
                    }

                    options.MoveSpecs.Add(moveSpec);
                    break;

                default:
                    return PrintArgumentError($"未知参数：{argument}");
            }
        }

        var validationError = ValidateOptions(options);
        if (validationError is not null)
        {
            return PrintArgumentError(validationError);
        }

        try
        {
            return Execute(options);
        }
        catch (DesktopIconMovePlanException exception)
        {
            Console.Error.WriteLine($"移动计划被拒绝（{exception.Code}）：{exception.Message}");
            return 1;
        }
        catch (ShellDesktopException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
        catch (InvalidDataException exception)
        {
            Console.Error.WriteLine($"快照文件无效：{exception.Message}");
            return 1;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"操作失败：{exception.Message}");
            return 1;
        }
    }

    private static int Execute(ProbeOptions options)
    {
        var currentSnapshot = new ShellDesktopSnapshotReader().Read();
        var snapshotStore = new DesktopSnapshotStore();

        DesktopSnapshotDocument? restoreDocument = null;
        if (options.RestorePath is not null)
        {
            restoreDocument = snapshotStore.Load(options.RestorePath);
        }

        var isMoveOperation = options.MoveSpecs.Count > 0 || restoreDocument is not null;
        if (!isMoveOperation)
        {
            if (options.SavePath is not null)
            {
                snapshotStore.Save(options.SavePath, currentSnapshot);
                Console.Error.WriteLine($"已保存只读桌面快照：{Path.GetFullPath(options.SavePath)}");
            }

            WriteSnapshot(currentSnapshot, options.ShowJson);
            return 0;
        }

        DesktopIconMovePlan plan;
        if (restoreDocument is not null)
        {
            plan = DesktopIconMovePlanner.CreateRestorePlan(currentSnapshot, restoreDocument.Snapshot);
        }
        else
        {
            var requests = ResolveMoveRequests(currentSnapshot, options.MoveSpecs);
            plan = DesktopIconMovePlanner.CreatePlan(currentSnapshot, requests);
        }

        var savePath = options.SavePath;
        Action<DesktopSnapshot>? snapshotBeforeWrite = null;
        if (options.AllowWrite && savePath is not null)
        {
            snapshotBeforeWrite = snapshot =>
            {
                snapshotStore.Save(savePath, snapshot);
                Console.Error.WriteLine($"已保存移动前完整快照：{Path.GetFullPath(savePath)}");
            };
        }

        var result = new ShellDesktopIconMover().Apply(
            plan,
            new ShellDesktopMoveOptions(options.AllowWrite, snapshotBeforeWrite));

        if (!options.AllowWrite && savePath is not null)
        {
            snapshotStore.Save(savePath, result.SnapshotBefore);
            Console.Error.WriteLine($"已保存只读预演快照：{Path.GetFullPath(savePath)}");
        }

        if (options.ShowJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, JsonOptions));
        }
        else
        {
            PrintMoveResult(result, options);
        }

        return result.IsSuccess ? 0 : 1;
    }

    private static IReadOnlyList<DesktopIconMoveRequest> ResolveMoveRequests(
        DesktopSnapshot snapshot,
        IReadOnlyList<MoveSpec> moveSpecs)
    {
        var iconsByIndex = new Dictionary<int, DesktopIcon>();
        foreach (var icon in snapshot.Icons)
        {
            if (!iconsByIndex.TryAdd(icon.Index, icon))
            {
                throw new InvalidDataException($"桌面快照中存在重复图标索引：{icon.Index}。");
            }
        }

        var requests = new List<DesktopIconMoveRequest>(moveSpecs.Count);
        foreach (var moveSpec in moveSpecs)
        {
            if (!iconsByIndex.TryGetValue(moveSpec.Index, out var icon))
            {
                throw new DesktopIconMovePlanException(
                    DesktopIconMovePlanErrorCode.IconNotFound,
                    $"当前桌面快照中未找到索引 {moveSpec.Index} 的图标。");
            }

            requests.Add(new DesktopIconMoveRequest(
                DesktopIconIdentityResolver.Resolve(icon),
                moveSpec.TargetPosition));
        }

        return requests;
    }

    private static string? ValidateOptions(ProbeOptions options)
    {
        if (options.MoveSpecs.Count > 0 && options.RestorePath is not null)
        {
            return "--move 与 --restore 不能同时使用。";
        }

        if (options.AllowWrite && options.MoveSpecs.Count == 0 && options.RestorePath is null)
        {
            return "--allow-write 必须与 --move 或 --restore 一起使用。";
        }

        if (options.AllowWrite && string.IsNullOrWhiteSpace(options.SavePath))
        {
            return "启用 --allow-write 前必须通过 --save 保存移动前完整快照。";
        }

        if (options.SavePath is not null
            && options.RestorePath is not null
            && PathsEqual(options.SavePath, options.RestorePath))
        {
            return "--save 与 --restore 不能指向同一个文件，以免覆盖恢复快照。";
        }

        return null;
    }

    private static bool TryReadOptionValue(
        string[] args,
        ref int index,
        string option,
        out string value,
        out string? error)
    {
        if (index + 1 >= args.Length)
        {
            value = string.Empty;
            error = $"{option} 缺少参数值。";
            return false;
        }

        value = args[++index];
        if (string.IsNullOrWhiteSpace(value))
        {
            error = $"{option} 的参数值不能为空。";
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryParseMoveSpec(string value, out MoveSpec moveSpec, out string? error)
    {
        moveSpec = default;

        var colonIndex = value.IndexOf(':');
        if (colonIndex <= 0 || colonIndex == value.Length - 1)
        {
            error = "--move 格式应为 <索引>:<x>,<y>，例如 12:200,300 或 12:-120,-80。";
            return false;
        }

        var indexText = value[..colonIndex].Trim();
        var coordinatesText = value[(colonIndex + 1)..].Trim();
        var commaIndex = coordinatesText.IndexOf(',');

        if (commaIndex <= 0
            || commaIndex == coordinatesText.Length - 1
            || coordinatesText.IndexOf(',', commaIndex + 1) >= 0)
        {
            error = "--move 坐标部分应为 <x>,<y>，支持负数。";
            return false;
        }

        var xText = coordinatesText[..commaIndex].Trim();
        var yText = coordinatesText[(commaIndex + 1)..].Trim();

        if (!int.TryParse(indexText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var iconIndex)
            || iconIndex < 0)
        {
            error = "--move 的图标索引必须是非负整数。";
            return false;
        }

        if (!int.TryParse(xText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x)
            || !int.TryParse(yText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var y))
        {
            error = "--move 的 x、y 坐标必须是 32 位整数。";
            return false;
        }

        moveSpec = new MoveSpec(iconIndex, new PixelPoint(x, y));
        error = null;
        return true;
    }

    private static bool PathsEqual(string left, string right)
    {
        try
        {
            return string.Equals(
                Path.GetFullPath(left),
                Path.GetFullPath(right),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException
            or NotSupportedException
            or PathTooLongException)
        {
            return false;
        }
    }

    private static int PrintArgumentError(string message)
    {
        Console.Error.WriteLine($"参数错误：{message}");
        Console.Error.WriteLine("使用 --help 查看帮助。");
        return 2;
    }

    private static void WriteSnapshot(DesktopSnapshot snapshot, bool showJson)
    {
        if (showJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(snapshot, JsonOptions));
        }
        else
        {
            PrintSnapshot(snapshot);
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("DesktopZones.ShellProbe - Windows 桌面 Shell 扫描与位置验证工具");
        Console.WriteLine();
        Console.WriteLine("用法：");
        Console.WriteLine("  dotnet run --project tools/DesktopZones.ShellProbe/DesktopZones.ShellProbe.csproj [-- [选项]]");
        Console.WriteLine();
        Console.WriteLine("选项：");
        Console.WriteLine("  --json                    以 UTF-8 JSON 输出结果");
        Console.WriteLine("  --save <snapshot.json>    保存当前完整桌面快照；写入模式下为必备移动前快照");
        Console.WriteLine("  --move <index>:<x>,<y>    指定当前图标索引的目标坐标，可重复使用");
        Console.WriteLine("  --restore <snapshot.json> 按已保存快照恢复图标位置");
        Console.WriteLine("  --allow-write             显式允许调用 IFolderView.SelectAndPositionItems");
        Console.WriteLine("  --help                    显示本帮助信息");
        Console.WriteLine();
        Console.WriteLine("说明：");
        Console.WriteLine("  - 默认严格只读；--move / --restore 不带 --allow-write 时只做只读预演。");
        Console.WriteLine("  - --allow-write 必须同时提供 --save，确保写入前已保存完整快照。");
        Console.WriteLine("  - 写入前会重新读取桌面并按稳定身份校验；写入后校验位置，失败时尝试整批回滚。");
        Console.WriteLine("  - 只调整 Shell 图标显示位置，不移动、重命名或删除真实文件。");
        Console.WriteLine("  - 不会修改 Windows 的自动排列或 Folder Flags；自动排列开启时直接拒绝。");
    }

    private static void PrintSnapshot(DesktopSnapshot snapshot)
    {
        Console.WriteLine("DesktopZones Shell 桌面扫描（严格只读）");
        Console.WriteLine("========================================");
        Console.WriteLine($"桌面窗口句柄: {FormatHandle(snapshot.DesktopWindowHandle)}");
        Console.WriteLine($"图标数量: {snapshot.ItemCount}");
        Console.WriteLine($"视图模式: {FormatViewMode(snapshot.ViewMode)}");
        Console.WriteLine($"图标间距: {FormatSize(snapshot.Spacing)}");
        Console.WriteLine($"默认间距: {FormatSize(snapshot.DefaultSpacing)}");
        Console.WriteLine($"自动排列: {FormatAutoArrange(snapshot.AutoArrange)}");
        Console.WriteLine($"Folder Flags: {FormatFlags(snapshot.FolderFlags)}");
        Console.WriteLine($"成功读取图标条目: {snapshot.Icons.Count}");
        Console.WriteLine();
        Console.WriteLine("图标列表:");

        if (snapshot.Icons.Count == 0)
        {
            Console.WriteLine("  （无）");
        }
        else
        {
            foreach (var icon in snapshot.Icons)
            {
                Console.WriteLine($"  [{icon.Index:D3}] {icon.DisplayName}");
                Console.WriteLine($"        解析名: {FormatOptional(icon.ParsingName)}");
                Console.WriteLine($"        文件路径: {FormatOptional(icon.FileSystemPath)}");
                Console.WriteLine($"        类型: {icon.Kind}");
                Console.WriteLine($"        坐标: ({icon.Position.X}, {icon.Position.Y}){FormatPositionAvailability(icon)}");
                Console.WriteLine($"        Item ID: {FormatOptional(icon.ItemId)}");
            }
        }

        Console.WriteLine();
        Console.WriteLine($"警告（{snapshot.Warnings.Count}）:");
        if (snapshot.Warnings.Count == 0)
        {
            Console.WriteLine("  （无）");
        }
        else
        {
            foreach (var warning in snapshot.Warnings)
            {
                Console.WriteLine($"  - {warning}");
            }
        }

        Console.WriteLine();
        Console.WriteLine("本次运行未移动、选择或修改任何桌面图标和文件。");
    }

    private static void PrintMoveResult(ShellDesktopMoveResult result, ProbeOptions options)
    {
        Console.WriteLine("DesktopZones 图标位置操作结果");
        Console.WriteLine("==============================");
        Console.WriteLine($"状态: {FormatMoveStatus(result.Status)}");
        Console.WriteLine($"写入已尝试: {(result.WriteAttempted ? "是" : "否")}");
        Console.WriteLine($"移动项数量: {result.Moves.Count}");

        foreach (var move in result.Moves)
        {
            Console.WriteLine($"  [{move.SourceIndex:D3}] {move.IconIdentity}");
            Console.WriteLine(
                $"        原位置 ({move.SourcePosition.X}, {move.SourcePosition.Y})"
                + $" -> 目标 ({move.TargetPosition.X}, {move.TargetPosition.Y})");
        }

        Console.WriteLine();
        Console.WriteLine($"结果: {result.Message}");

        if (!string.IsNullOrWhiteSpace(result.RollbackMessage))
        {
            Console.WriteLine($"回滚: {result.RollbackMessage}");
        }

        if (options.AllowWrite && options.SavePath is not null)
        {
            Console.WriteLine($"移动前快照: {Path.GetFullPath(options.SavePath)}");
        }
    }

    private static string FormatMoveStatus(ShellDesktopMoveStatus status)
    {
        return status switch
        {
            ShellDesktopMoveStatus.DryRun => "只读预演（未写入）",
            ShellDesktopMoveStatus.Applied => "已应用并通过位置校验",
            ShellDesktopMoveStatus.Failed => "执行失败（未写入）",
            ShellDesktopMoveStatus.RolledBack => "写入失败，已整批回滚",
            ShellDesktopMoveStatus.RollbackFailed => "写入失败，回滚未完成",
            _ => status.ToString(),
        };
    }

    private static string FormatHandle(long handle)
    {
        return handle == 0 ? "不可用 (0x0)" : $"0x{handle:X}";
    }

    private static string FormatViewMode(uint? viewMode)
    {
        return viewMode is null ? "不可用" : $"{viewMode.Value} (0x{viewMode.Value:X8})";
    }

    private static string FormatSize(PixelSize? size)
    {
        return size is null ? "不可用" : $"{size.Value.Width} x {size.Value.Height}";
    }

    private static string FormatAutoArrange(bool? autoArrange)
    {
        return autoArrange switch
        {
            true => "开启",
            false => "关闭",
            null => "不可用",
        };
    }

    private static string FormatFlags(uint? flags)
    {
        return flags is null ? "不可用" : $"0x{flags.Value:X8}";
    }

    private static string FormatPositionAvailability(DesktopIcon icon)
    {
        return icon.PositionAvailable ? string.Empty : " [不可用]";
    }

    private static string FormatOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "（无）" : value;
    }

    private sealed class ProbeOptions
    {
        public bool ShowJson { get; set; }

        public bool AllowWrite { get; set; }

        public string? SavePath { get; set; }

        public string? RestorePath { get; set; }

        public List<MoveSpec> MoveSpecs { get; } = [];
    }

    private readonly record struct MoveSpec(int Index, PixelPoint TargetPosition);
}