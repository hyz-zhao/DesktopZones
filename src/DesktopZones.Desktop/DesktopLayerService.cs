using System.Collections.ObjectModel;
using System.Windows.Threading;
using DesktopZones.Desktop.Interop;

namespace DesktopZones.Desktop;

/// <summary>
/// 管理每台显示器上的桌面浮层窗口，并轮询处理显示器变化与 Explorer 重启。
/// </summary>
public sealed class DesktopLayerService : IDisposable
{
    private static readonly TimeSpan DefaultReconcileInterval = TimeSpan.FromSeconds(1);

    private readonly Dispatcher _dispatcher;
    private readonly DesktopMonitorEnumerator _monitorEnumerator;
    private readonly DesktopHostLocator _hostLocator;
    private readonly DesktopLayerAttachmentPlanner _attachmentPlanner;
    private readonly DispatcherTimer _reconcileTimer;
    private readonly List<DesktopLayerWindow> _windows = [];
    private readonly ReadOnlyCollection<DesktopLayerWindow> _windowsView;

    private DesktopZoneVisual[] _zones = [];
    private IReadOnlyList<DesktopMonitorInfo> _monitors = Array.Empty<DesktopMonitorInfo>();
    private DesktopLayerAttachmentPlan? _attachmentPlan;
    private bool _isStarted;
    private bool _isInteractive;
    private bool _isReconciling;
    private bool _isDisposed;

    public DesktopLayerService(TimeSpan? reconcileInterval = null)
    {
        var interval = reconcileInterval ?? DefaultReconcileInterval;
        if (interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(reconcileInterval),
                "重算间隔必须大于零。");
        }

        _dispatcher = Dispatcher.CurrentDispatcher;
        _monitorEnumerator = new DesktopMonitorEnumerator();
        _hostLocator = new DesktopHostLocator();
        _attachmentPlanner = new DesktopLayerAttachmentPlanner();
        _windowsView = _windows.AsReadOnly();
        _reconcileTimer = new DispatcherTimer(
            interval,
            DispatcherPriority.Background,
            OnReconcileTimerTick,
            _dispatcher);
        _reconcileTimer.Stop();
    }

    public IReadOnlyList<DesktopLayerWindow> Windows => _windowsView;

    public bool IsStarted => _isStarted;

    public bool IsInteractive => _isInteractive;

    public bool IsAttached => _windows.Count > 0 && _windows.All(window => window.IsLoaded);

    public DesktopLayerAttachmentPlan? AttachmentPlan => _attachmentPlan;

    public string? LastError { get; private set; }

    public void Start(IEnumerable<DesktopZoneVisual> zones)
    {
        ArgumentNullException.ThrowIfNull(zones);
        EnsureUiThread();
        ThrowIfDisposed();

        if (_isStarted)
        {
            throw new InvalidOperationException("桌面浮层服务已经启动。");
        }

        _zones = zones.ToArray();
        _isStarted = true;
        _reconcileTimer.Start();
        TryReconcile();
    }

    public void UpdateZones(IEnumerable<DesktopZoneVisual> zones)
    {
        ArgumentNullException.ThrowIfNull(zones);
        EnsureUiThread();
        ThrowIfDisposed();

        _zones = zones.ToArray();
        foreach (var window in _windows)
        {
            window.UpdateZones(_zones);
        }
    }

    public void SetInteractive(bool interactive)
    {
        EnsureUiThread();
        ThrowIfDisposed();

        if (_isInteractive == interactive)
        {
            return;
        }

        var previousMode = _isInteractive;
        _isInteractive = interactive;

        try
        {
            foreach (var window in _windows)
            {
                window.SetInteractive(interactive);
            }
        }
        catch
        {
            _isInteractive = previousMode;
            foreach (var window in _windows)
            {
                try
                {
                    window.SetInteractive(previousMode);
                }
                catch (DesktopLayerException)
                {
                    // 保留原始异常；下一次重算会重建失效窗口。
                }
            }

            throw;
        }
    }

    public bool ReconcileNow()
    {
        EnsureUiThread();
        ThrowIfDisposed();

        if (!_isStarted)
        {
            throw new InvalidOperationException("桌面浮层服务尚未启动。");
        }

        return TryReconcile();
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        EnsureUiThread();
        _isDisposed = true;
        _isStarted = false;
        _reconcileTimer.Stop();
        CloseWindows();
        _monitors = Array.Empty<DesktopMonitorInfo>();
        _attachmentPlan = null;
    }

    private void OnReconcileTimerTick(object? sender, EventArgs e)
    {
        if (!_isStarted || _isDisposed || _isReconciling)
        {
            return;
        }

        TryReconcile();
    }

    private bool TryReconcile()
    {
        if (_isReconciling)
        {
            return false;
        }

        _isReconciling = true;
        try
        {
            var monitors = _monitorEnumerator.Enumerate();
            var desktopHost = _hostLocator.Locate();
            var attachmentPlan = _attachmentPlanner.CreatePlan(desktopHost);

            if (IsCurrentLayoutValid(monitors, attachmentPlan))
            {
                var layerHandles = _windows.Select(window => window.GetDiagnostics().WindowHandle).ToHashSet();
                foreach (var window in _windows)
                {
                    window.RefreshDesktopZOrder(layerHandles);
                }

                LastError = null;
                return true;
            }

            RebuildWindows(monitors, attachmentPlan);
            LastError = null;
            return true;
        }
        catch (DesktopLayerException exception)
        {
            LastError = exception.Message;
            CloseWindows();
            _monitors = Array.Empty<DesktopMonitorInfo>();
            _attachmentPlan = null;
            return false;
        }
        finally
        {
            _isReconciling = false;
        }
    }

    private bool IsCurrentLayoutValid(
        IReadOnlyList<DesktopMonitorInfo> monitors,
        DesktopLayerAttachmentPlan attachmentPlan)
    {
        if (_windows.Count != monitors.Count || _windows.Count == 0)
        {
            return false;
        }

        if (_attachmentPlan != attachmentPlan)
        {
            return false;
        }

        var shouldBeChildWindow = attachmentPlan.IsChildAttachment && !_isInteractive;

        for (var index = 0; index < monitors.Count; index++)
        {
            var window = _windows[index];
            if (!window.IsLoaded || window.Monitor != monitors[index])
            {
                return false;
            }

            var diagnostics = window.GetDiagnostics();
            if (diagnostics.WindowHandle == IntPtr.Zero
                || !NativeMethods.IsWindow(diagnostics.WindowHandle))
            {
                return false;
            }

            var isChildWindow = (diagnostics.WindowStyle & NativeMethods.WsChild) != 0;
            if (shouldBeChildWindow)
            {
                if (!isChildWindow || diagnostics.ParentHandle != attachmentPlan.ParentHandle)
                {
                    return false;
                }
            }
            else if (isChildWindow)
            {
                return false;
            }
        }

        return true;
    }

    private void RebuildWindows(
        IReadOnlyList<DesktopMonitorInfo> monitors,
        DesktopLayerAttachmentPlan attachmentPlan)
    {
        var newWindows = new List<DesktopLayerWindow>(monitors.Count);

        try
        {
            foreach (var monitor in monitors)
            {
                var window = new DesktopLayerWindow(monitor);
                newWindows.Add(window);
                window.UpdateZones(_zones);
                window.ShowOnDesktop(attachmentPlan, _isInteractive);
            }
        }
        catch
        {
            CloseWindows(newWindows);
            throw;
        }

        CloseWindows();
        _windows.AddRange(newWindows);
        _monitors = monitors;
        _attachmentPlan = attachmentPlan;
    }

    private void CloseWindows()
    {
        CloseWindows(_windows);
        _windows.Clear();
    }

    private static void CloseWindows(IEnumerable<DesktopLayerWindow> windows)
    {
        foreach (var window in windows)
        {
            if (window.IsLoaded)
            {
                window.Close();
            }
        }
    }

    private void EnsureUiThread()
    {
        if (!_dispatcher.CheckAccess())
        {
            throw new InvalidOperationException("桌面浮层服务只能在创建它的 UI 线程上使用。");
        }
    }

    private void ThrowIfDisposed()
    {
        if (_isDisposed)
        {
            throw new ObjectDisposedException(nameof(DesktopLayerService));
        }
    }
}
