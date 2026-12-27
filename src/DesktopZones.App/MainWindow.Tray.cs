using System.Windows;

namespace DesktopZones.App;

public partial class MainWindow
{
    private DesktopTrayIcon? _tray;
    private bool _exitRequested;

    private void StartTray()
    {
        try
        {
            _tray = new DesktopTrayIcon(() => ShowManager(), ToggleBoxesFromTray,
                () => Dispatcher.InvokeAsync(RequestExit), () => (IsEnabled && _ready && !_desktopBusy && !_layoutDialogOpen && _iconPicker is null, BoxesRequested));
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            SetStatus("无法显示托盘图标；关闭管理窗口将退出。" + exception.Message, true);
        }
    }

    private void ShowManager(string? zoneId = null)
    {
        if (_closed || _layoutDialogOpen) return;
        if (_iconPicker is { IsVisible: true })
        {
            _iconPicker.Activate();
            return;
        }
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (zoneId is not null) RefreshAll(zoneId);
    }

    private void ToggleBoxesFromTray()
    {
        if (!IsEnabled || !_ready || _desktopBusy || _layoutDialogOpen || _iconPicker is not null) return;
        try
        {
            ToggleBoxes();
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            ShowManager();
            SetStatus(exception.Message, true);
        }
    }

    private void RequestExit()
    {
        if (_exitRequested || _closed || _layoutDialogOpen) return;
        if (_iconPicker is not null)
        {
            _iconPicker.Activate();
            return;
        }
        if (_desktopBusy || (_dirty && !_smoke && !_loadFailed)) ShowManager();
        if (_desktopBusy)
        {
            SetStatus("正在校验图标位置，请等待操作完成后退出。");
            return;
        }
        _exitRequested = true;
        try
        {
            Close();
        }
        finally
        {
            // 取消退出或保存失败时，下次关闭依然只隐藏窗口。
            _exitRequested = false;
        }
    }
}
