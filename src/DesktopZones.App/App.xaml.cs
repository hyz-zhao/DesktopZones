using System.Threading;
using System.Windows;
using DesktopZones.Desktop;

namespace DesktopZones.App;

public partial class App : Application
{
    private Mutex? _instanceMutex;
    private bool _ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        DesktopDpiAwareness.TryEnablePerMonitorV2();
        base.OnStartup(e);
        var smoke = e.Args.Contains("--smoke-test") || e.Args.Contains("--smoke-read-only") || e.Args.Contains("--smoke-boxes");
        if (!smoke)
        {
            _instanceMutex = new Mutex(true, @"Local\DesktopZones.Preview.0.1", out _ownsMutex);
            if (!_ownsMutex)
            {
                MessageBox.Show("DesktopZones 测试版已经在运行，请查看任务栏中的窗口。", "DesktopZones");
                Shutdown();
                return;
            }
        }

        MainWindow = new MainWindow(e.Args.Contains("--demo") || e.Args.Contains("--smoke-test") || e.Args.Contains("--smoke-boxes"), smoke);
        MainWindow.Show();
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
