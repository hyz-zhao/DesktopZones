using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopZones.Core.Geometry;
using DesktopZones.Desktop;

namespace DesktopZones.DesktopProbe;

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
            switch (args[index])
            {
                case "--help":
                case "-h":
                    PrintHelp();
                    return 0;

                case "--json":
                    options.ShowJson = true;
                    break;

                case "--smoke-layer":
                    options.SmokeLayer = true;
                    break;

                case "--smoke-interactive":
                    options.TestInteractive = true;
                    break;

                case "--seconds":
                    if (!TryReadValue(args, ref index, out var secondsValue)
                        || !int.TryParse(
                            secondsValue,
                            NumberStyles.None,
                            CultureInfo.InvariantCulture,
                            out var seconds)
                        || seconds is < 1 or > 30)
                    {
                        return PrintArgumentError("--seconds 必须是 1 到 30 之间的整数。");
                    }

                    options.Seconds = seconds;
                    break;

                default:
                    return PrintArgumentError($"未知参数：{args[index]}");
            }
        }

        if (options.TestInteractive && !options.SmokeLayer)
        {
            return PrintArgumentError("--smoke-interactive 必须与 --smoke-layer 一起使用。");
        }

        try
        {
            return Execute(options);
        }
        catch (DesktopLayerException exception)
        {
            Console.Error.WriteLine(exception.Message);
            if (exception.InnerException is not null)
            {
                Console.Error.WriteLine($"原因：{exception.InnerException.Message}");
            }

            return 1;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"桌面探测失败：{exception.Message}");
            return 1;
        }
    }

    private static int Execute(ProbeOptions options)
    {
        var dpiAwareness = DesktopDpiAwareness.TryEnablePerMonitorV2();
        var monitors = new DesktopMonitorEnumerator().Enumerate();
        var desktopHost = new DesktopHostLocator().Locate();
        var attachmentPlan = new DesktopLayerAttachmentPlanner().CreatePlan(desktopHost);

        List<LayerDiagnosticSnapshot>? layerDiagnostics = null;
        if (options.SmokeLayer)
        {
            layerDiagnostics = RunLayerSmokeTest(
                monitors,
                attachmentPlan,
                options.Seconds,
                options.TestInteractive);
        }

        if (options.ShowJson)
        {
            WriteJson(dpiAwareness, monitors, desktopHost, attachmentPlan, layerDiagnostics);
        }
        else
        {
            WriteReadable(dpiAwareness, monitors, desktopHost, attachmentPlan, layerDiagnostics);
        }

        return 0;
    }

    private static List<LayerDiagnosticSnapshot> RunLayerSmokeTest(
        IReadOnlyList<DesktopMonitorInfo> monitors,
        DesktopLayerAttachmentPlan attachmentPlan,
        int seconds,
        bool testInteractive)
    {
        var zones = new List<DesktopZoneVisual>(monitors.Count);
        foreach (var monitor in monitors)
        {
            var insetX = Math.Min(40, Math.Max(0, monitor.Bounds.Width / 8));
            var insetY = Math.Min(40, Math.Max(0, monitor.Bounds.Height / 8));
            var zoneBounds = new PixelRect(
                monitor.Bounds.X + insetX,
                monitor.Bounds.Y + insetY,
                Math.Max(1, monitor.Bounds.Width - (insetX * 2)),
                Math.Max(1, monitor.Bounds.Height - (insetY * 2)));

            zones.Add(new DesktopZoneVisual(
                $"probe-{monitor.DeviceName}",
                "DesktopZones 浮层验证",
                zoneBounds,
                Color.FromRgb(38, 166, 154),
                0.12,
                0.55,
                16));
        }

        using var service = new DesktopLayerService(TimeSpan.FromMilliseconds(250));
        service.Start(zones);

        if (!service.IsAttached)
        {
            throw new DesktopLayerException(
                service.LastError ?? "桌面浮层服务未能挂载到桌面。");
        }

        var diagnostics = service.Windows
            .Select(window => new LayerDiagnosticSnapshot(
                "常态",
                window.GetDiagnostics()))
            .ToList();
        var handlesBeforeReconcile = diagnostics
            .Select(item => item.Diagnostics.WindowHandle)
            .ToArray();

        if (!service.ReconcileNow())
        {
            throw new DesktopLayerException(
                service.LastError ?? "桌面浮层服务重算失败。");
        }

        var handlesAfterReconcile = service.Windows
            .Select(window => window.GetDiagnostics().WindowHandle)
            .ToArray();
        if (!handlesBeforeReconcile.SequenceEqual(handlesAfterReconcile))
        {
            throw new DesktopLayerException("布局未变化时重算不应重建浮层窗口。");
        }

        if (testInteractive)
        {
            service.SetInteractive(true);
            var interactiveHandlesBeforeReconcile = service.Windows
                .Select(window => window.GetDiagnostics().WindowHandle)
                .ToArray();

            if (!service.ReconcileNow())
            {
                throw new DesktopLayerException(
                    service.LastError ?? "编辑模式重算失败。");
            }

            var interactiveHandlesAfterReconcile = service.Windows
                .Select(window => window.GetDiagnostics().WindowHandle)
                .ToArray();
            if (!interactiveHandlesBeforeReconcile.SequenceEqual(interactiveHandlesAfterReconcile))
            {
                throw new DesktopLayerException("编辑模式重算不应重建浮层窗口。");
            }

            diagnostics.AddRange(service.Windows.Select(window => new LayerDiagnosticSnapshot(
                "编辑模式",
                window.GetDiagnostics())));

            service.SetInteractive(false);
            diagnostics.AddRange(service.Windows.Select(window => new LayerDiagnosticSnapshot(
                "恢复常态",
                window.GetDiagnostics())));
        }

        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(seconds),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);

        if (!service.ReconcileNow())
        {
            throw new DesktopLayerException(service.LastError ?? "浮层持续显示验证失败。");
        }

        LayerSmokeAssertions.Verify(service);
        diagnostics.AddRange(service.Windows.Select(window => new LayerDiagnosticSnapshot(
            "持续显示后：层级、穿透、非置顶校验通过",
            window.GetDiagnostics())));

        return diagnostics;
    }
    private static void WriteReadable(
        DesktopDpiAwarenessResult dpiAwareness,
        IReadOnlyList<DesktopMonitorInfo> monitors,
        DesktopHostInfo desktopHost,
        DesktopLayerAttachmentPlan attachmentPlan,
        IReadOnlyList<LayerDiagnosticSnapshot>? layerDiagnostics)
    {
        Console.WriteLine("DesktopZones 桌面浮层环境探测");
        Console.WriteLine("==============================");
        Console.WriteLine($"DPI 感知: {dpiAwareness}");
        Console.WriteLine();

        Console.WriteLine($"显示器（{monitors.Count}）:");
        foreach (var monitor in monitors)
        {
            Console.WriteLine($"  {monitor.DeviceName}{(monitor.IsPrimary ? " [主屏]" : string.Empty)}");
            Console.WriteLine(
                $"    边界: ({monitor.Bounds.X}, {monitor.Bounds.Y}) "
                + $"{monitor.Bounds.Width} x {monitor.Bounds.Height}");
            Console.WriteLine(
                $"    工作区: ({monitor.WorkArea.X}, {monitor.WorkArea.Y}) "
                + $"{monitor.WorkArea.Width} x {monitor.WorkArea.Height}");
            Console.WriteLine(
                $"    DPI 缩放: {monitor.DpiScaleX:0.###} x {monitor.DpiScaleY:0.###}");
        }

        Console.WriteLine();
        Console.WriteLine("桌面图标宿主:");
        Console.WriteLine($"  宿主句柄: {FormatHandle(desktopHost.HostHandle)} ({desktopHost.HostClassName})");
        Console.WriteLine($"  DefView 句柄: {FormatHandle(desktopHost.DefViewHandle)} ({desktopHost.DefViewClassName})");
        Console.WriteLine(
            $"  宿主矩形: ({desktopHost.HostWindowBounds.X}, {desktopHost.HostWindowBounds.Y}) "
            + $"{desktopHost.HostWindowBounds.Width} x {desktopHost.HostWindowBounds.Height}");
        Console.WriteLine(
            $"  图标客户区: ({desktopHost.DefViewClientScreenBounds.X}, {desktopHost.DefViewClientScreenBounds.Y}) "
            + $"{desktopHost.DefViewClientScreenBounds.Width} x {desktopHost.DefViewClientScreenBounds.Height}");
        Console.WriteLine($"  可见性: 宿主={desktopHost.HostVisible}, DefView={desktopHost.DefViewVisible}");
        Console.WriteLine();

        Console.WriteLine("浮层挂载计划:");
        Console.WriteLine($"  模式: {attachmentPlan.Mode}");
        Console.WriteLine($"  父窗口: {FormatHandle(attachmentPlan.ParentHandle)} ({FormatOptional(attachmentPlan.ParentClassName)})");
        Console.WriteLine($"  插入到窗口之后: {FormatHandle(attachmentPlan.InsertAfterHandle)}");

        if (layerDiagnostics is not null)
        {
            Console.WriteLine();
            Console.WriteLine($"浮层烟雾测试结果（{layerDiagnostics.Count} 条诊断）:");
            foreach (var snapshot in layerDiagnostics)
            {
                var diagnostics = snapshot.Diagnostics;
                Console.WriteLine($"  [{snapshot.Stage}] 窗口: {FormatHandle(diagnostics.WindowHandle)}");
                Console.WriteLine($"    父窗口: {FormatHandle(diagnostics.ParentHandle)}");
                Console.WriteLine($"    物理边界: {FormatOptionalRect(diagnostics.WindowBounds)}");
                Console.WriteLine($"    鼠标穿透: {(diagnostics.IsClickThrough ? "是" : "否")}");
                Console.WriteLine($"    可交互: {(diagnostics.IsInteractive ? "是" : "否")}");
                Console.WriteLine($"    WindowStyle: 0x{diagnostics.WindowStyle:X8}");
                Console.WriteLine($"    ExStyle: 0x{diagnostics.ExtendedStyle:X8}");
            }
        }

        Console.WriteLine();
        Console.WriteLine("本次运行未移动、选择或修改任何桌面图标和文件。");
    }

    private static void WriteJson(
        DesktopDpiAwarenessResult dpiAwareness,
        IReadOnlyList<DesktopMonitorInfo> monitors,
        DesktopHostInfo desktopHost,
        DesktopLayerAttachmentPlan attachmentPlan,
        IReadOnlyList<LayerDiagnosticSnapshot>? layerDiagnostics)
    {
        var report = new
        {
            dpiAwareness = dpiAwareness.ToString(),
            monitors = monitors.Select(monitor => new
            {
                monitor.DeviceName,
                monitor.Bounds,
                monitor.WorkArea,
                monitor.IsPrimary,
                monitor.DpiScaleX,
                monitor.DpiScaleY,
            }),
            desktopHost = new
            {
                hostHandle = FormatHandle(desktopHost.HostHandle),
                defViewHandle = FormatHandle(desktopHost.DefViewHandle),
                desktopHost.HostClassName,
                desktopHost.DefViewClassName,
                desktopHost.HostWindowBounds,
                desktopHost.DefViewWindowBounds,
                desktopHost.DefViewClientScreenBounds,
                desktopHost.HostVisible,
                desktopHost.DefViewVisible,
            },
            attachmentPlan = new
            {
                attachmentPlan.Mode,
                parentHandle = FormatHandle(attachmentPlan.ParentHandle),
                insertAfterHandle = FormatHandle(attachmentPlan.InsertAfterHandle),
                attachmentPlan.ParentClassName,
            },
            layerDiagnostics = layerDiagnostics?.Select(snapshot => new
            {
                stage = snapshot.Stage,
                windowHandle = FormatHandle(snapshot.Diagnostics.WindowHandle),
                parentHandle = FormatHandle(snapshot.Diagnostics.ParentHandle),
                windowStyle = $"0x{snapshot.Diagnostics.WindowStyle:X8}",
                extendedStyle = $"0x{snapshot.Diagnostics.ExtendedStyle:X8}",
                snapshot.Diagnostics.WindowBounds,
                snapshot.Diagnostics.IsClickThrough,
                snapshot.Diagnostics.IsInteractive,
                snapshot.Diagnostics.AttachmentMode,
            }),
        };

        Console.WriteLine(JsonSerializer.Serialize(report, JsonOptions));
    }

    private static bool TryReadValue(string[] args, ref int index, out string value)
    {
        if (index + 1 >= args.Length)
        {
            value = string.Empty;
            return false;
        }

        index++;
        value = args[index];
        return true;
    }

    private static int PrintArgumentError(string message)
    {
        Console.Error.WriteLine(message);
        Console.Error.WriteLine("使用 --help 查看可用参数。");
        return 2;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("DesktopZones 桌面浮层环境探测工具");
        Console.WriteLine();
        Console.WriteLine("用法:");
        Console.WriteLine("  DesktopZones.DesktopProbe [--json] [--smoke-layer [--smoke-interactive] [--seconds N]]");
        Console.WriteLine();
        Console.WriteLine("参数:");
        Console.WriteLine("  --json               以 JSON 输出探测结果");
        Console.WriteLine("  --smoke-layer        短暂显示鼠标穿透的测试浮层并输出窗口诊断");
        Console.WriteLine("  --smoke-interactive  额外验证编辑模式切换与恢复常态");
        Console.WriteLine("  --seconds N          烟雾测试持续时间，1 到 30 秒，默认 1 秒");
        Console.WriteLine("  --help, -h     显示帮助");
    }

    private static string FormatHandle(IntPtr handle)
    {
        return handle == IntPtr.Zero ? "0x0" : $"0x{handle.ToInt64():X}";
    }

    private static string FormatOptional(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? "无" : value;
    }

    private static string FormatOptionalRect(PixelRect? bounds)
    {
        return bounds is null
            ? "不可用"
            : $"({bounds.Value.X}, {bounds.Value.Y}) {bounds.Value.Width} x {bounds.Value.Height}";
    }

    private sealed record LayerDiagnosticSnapshot(
        string Stage,
        DesktopLayerWindowDiagnostics Diagnostics);

    private sealed class ProbeOptions
    {
        public bool ShowJson { get; set; }

        public bool SmokeLayer { get; set; }

        public bool TestInteractive { get; set; }

        public int Seconds { get; set; } = 1;
    }
}
