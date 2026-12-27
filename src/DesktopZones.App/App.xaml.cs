using System.Threading;
using System.Windows;
using DesktopZones.Desktop;

namespace DesktopZones.App;

public partial class App : Application
{
    private Mutex? _instanceMutex;
    private bool _ownsMutex;
    internal bool IsEndingSession { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        DesktopDpiAwareness.TryEnablePerMonitorV2();
        base.OnStartup(e);
        var smoke = e.Args.Any(arg => arg is "--smoke-test" or "--smoke-read-only" or "--smoke-boxes" or "--smoke-resident"
            or "--smoke-refresh" or "--smoke-recovery" or "--smoke-layout-transfer");
        var demo = e.Args.Contains("--demo") || (smoke && !e.Args.Contains("--smoke-read-only"));
        if (!smoke)
        {
            _instanceMutex = new Mutex(true, @"Local\DesktopZones.Preview.0.1", out _ownsMutex);
            if (!_ownsMutex)
            {
                MessageBox.Show("DesktopZones 已经在运行。请查看任务栏中的管理窗口，或右下角通知区域（可能在 ^ 菜单中）。", "DesktopZones");
                Shutdown();
                return;
            }
        }

        MainWindow = new MainWindow(demo, smoke);
        MainWindow.Show();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        IsEndingSession = !e.Cancel;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_ownsMutex)
        {
            _instanceMutex?.ReleaseMutex();
        }

        _instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
