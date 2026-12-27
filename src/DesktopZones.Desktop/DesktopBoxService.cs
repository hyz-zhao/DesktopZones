using System.ComponentModel;
using System.Windows.Threading;
using DesktopZones.Core.Zones;
using DesktopZones.Desktop.Interop;

namespace DesktopZones.Desktop;

/// <summary>复用每区域一个的可交互收纳框；刷新归属时保留滚动位置，退出时统一清理。</summary>
public sealed class DesktopBoxService : IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _timer;
    private readonly Func<DesktopHostInfo?> _locateHost;
    private readonly Func<IReadOnlyList<DesktopMonitorInfo>> _readMonitors;
    private readonly DesktopFileIconProvider _icons = new();
    private readonly Dictionary<string, DesktopBoxWindow> _windows = new(StringComparer.Ordinal);
    private DesktopBoxDefinition[] _definitions = [];
    private IReadOnlyList<DesktopMonitorInfo> _monitors = [];
    private DesktopHostInfo? _host;
    private string? _environmentError;
    private bool _disposed;
    private bool _started;
    public IReadOnlyList<DesktopBoxWindow> Windows => _windows.Values.ToArray();
    public bool ShowRequested { get; private set; }
    public bool IsAttached => ShowRequested && DesktopAvailable && LastError is null && _windows.Count == _definitions.Length
        && _windows.Values.All(window => window.IsVisible);
    internal bool DesktopAvailable => _host is not null && _monitors.Count > 0;
    public bool IsInteracting => _windows.Values.Any(window => window.HasInteraction);
    public string? LastError { get; private set; }
    public event EventHandler<DesktopBoxBoundsChangedEventArgs>? BoundsCommitted;
    public event EventHandler<DesktopBoxFilesDroppedEventArgs>? FilesDropped;
    public event EventHandler<DesktopBoxItemPlacementEventArgs>? ItemPlacementRequested;
    public event Action<string, DesktopBoxEntry>? ItemInvoked;
    public event Action<string, DesktopBoxEntry>? ItemLocationRequested;
    public event Action<string, DesktopBoxEntry>? ItemRemovalRequested;
    public event Action<string>? ManageRequested;
    internal event Action<DesktopBoxEnvironmentChange>? EnvironmentChanged;

    public DesktopBoxService() : this(new DesktopHostLocator().TryLocate, new DesktopMonitorEnumerator().Enumerate) { }

    internal DesktopBoxService(Func<DesktopHostInfo?> locateHost, Func<IReadOnlyList<DesktopMonitorInfo>> readMonitors)
    {
        _locateHost = locateHost;
        _readMonitors = readMonitors;
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => RefreshEnvironment(), _dispatcher);
        _timer.Stop();
    }

    public void Start(IEnumerable<DesktopBoxDefinition> definitions, bool showBoxes = true)
    {
        EnsureUsable();
        if (_started) throw new InvalidOperationException("桌面收纳服务已经启动。");
        SetDefinitions(definitions);
        ShowRequested = showBoxes;
        _started = true;
        RefreshEnvironment();
        _timer.Start();
    }

    public void UpdateBoxes(IEnumerable<DesktopBoxDefinition> definitions)
    {
        EnsureUsable();
        SetDefinitions(definitions);
        if (_started) ReconcileWindows();
    }

    public void SetBoxesVisible(bool show)
    {
        EnsureUsable();
        if (!_started) throw new InvalidOperationException("桌面收纳服务尚未启动。");
        if (show == ShowRequested) return;
        ShowRequested = show;
        if (show) RefreshEnvironment();
        else ReconcileWindows();
    }

    private void SetDefinitions(IEnumerable<DesktopBoxDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var next = definitions.Where(definition => !definition.Zone.IsCollapsed).ToArray();
        if (next.Select(definition => definition.Zone.Id).Distinct(StringComparer.Ordinal).Count() != next.Length)
            throw new ArgumentException("桌面收纳框标识重复。", nameof(definitions));
        _definitions = next;
        var ids = next.Select(definition => definition.Zone.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in _windows.Keys.Where(id => !ids.Contains(id)).ToArray()) CloseWindow(id);
    }

    internal void RefreshEnvironment()
    {
        if (_disposed || !_started) return;
        var previousView = ViewIdentity(_host);
        var previousMonitors = _monitors;
        _environmentError = null;
        try
        {
            _monitors = _readMonitors().Where(monitor => !monitor.Bounds.IsEmpty && !monitor.WorkArea.IsEmpty)
                .OrderBy(monitor => monitor.DeviceName, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        catch (Exception exception) when (exception is DesktopLayerException or Win32Exception)
        {
            _monitors = [];
            _environmentError = exception.Message;
        }

        try { _host = _locateHost(); }
        catch (Exception exception) when (exception is DesktopLayerException or Win32Exception)
        {
            _host = null;
            _environmentError ??= exception.Message;
        }

        var monitorChanged = !previousMonitors.SequenceEqual(_monitors);
        var desktopChanged = previousView != ViewIdentity(_host);
        if (desktopChanged)
        {
            foreach (var window in _windows.Values) window.CancelDesktopInteraction();
        }
        ReconcileWindows();
        if (monitorChanged || desktopChanged)
            EnvironmentChanged?.Invoke(new DesktopBoxEnvironmentChange(_monitors, monitorChanged, desktopChanged, DesktopAvailable));
    }

    internal void ResumeDesktop()
    {
        EnsureUsable();
        foreach (var window in _windows.Values) window.CancelDesktopInteraction();
        RefreshEnvironment();
    }

    private static (IntPtr Host, IntPtr View, uint Process) ViewIdentity(DesktopHostInfo? host) => host is null
        ? default : (host.HostHandle, host.DefViewHandle, host.ViewProcessId);

    private void ReconcileWindows()
    {
        if (!ShowRequested)
        {
            foreach (var id in _windows.Keys.ToArray()) CloseWindow(id);
            LastError = null;
            return;
        }

        if (_host is not { } host || _monitors.Count == 0)
        {
            LastError = _environmentError ?? (_monitors.Count == 0 ? "正在等待可用的显示器。" : "正在等待 Windows Explorer 恢复桌面。");
            foreach (var window in _windows.Values) window.SuspendOnDesktop();
            return;
        }

        try
        {
            foreach (var placement in DesktopBoxPlacementPlanner.Plan(_definitions, _monitors))
            {
                var zoneId = placement.Definition.Zone.Id;
                if (!_windows.TryGetValue(zoneId, out var window))
                {
                    window = new DesktopBoxWindow(placement, _icons, FindBoxUnderPointer);
                    window.BoundsCommitted += OnWindowBoundsCommitted;
                    window.FilesDropped += (_, args) => FilesDropped?.Invoke(this, args);
                    window.ItemPlacementRequested += (_, args) => ItemPlacementRequested?.Invoke(this, args);
                    window.ItemInvoked += (zoneId, entry) => ItemInvoked?.Invoke(zoneId, entry);
                    window.ItemLocationRequested += (zoneId, entry) => ItemLocationRequested?.Invoke(zoneId, entry);
                    window.ItemRemovalRequested += (zoneId, entry) => ItemRemovalRequested?.Invoke(zoneId, entry);
                    window.ManageRequested += zoneId => ManageRequested?.Invoke(zoneId);
                    _windows.Add(zoneId, window);
                }
                else if (window.Placement != placement) window.UpdatePlacement(placement);
                window.ShowOnDesktop();
            }

            var handles = _windows.Values.Select(window => window.WindowHandle).ToHashSet();
            foreach (var window in _windows.Values.Where(window => window.IsVisible)) window.MaintainDesktopOrder(host.HostHandle, handles);
            LastError = null;
        }
        catch (Exception exception) when (exception is DesktopLayerException or Win32Exception or OverflowException)
        {
            LastError = exception.Message;
            foreach (var window in _windows.Values) window.SuspendOnDesktop();
        }
    }

    private void OnWindowBoundsCommitted(object? sender, DesktopBoxBoundsChangedEventArgs args)
    {
        if (sender is not DesktopBoxWindow window) return;
        var monitorAtDrop = window.Placement.Monitor;
        var viewAtDrop = ViewIdentity(_host);
        // 不用上一秒的拓扑写盘。拔屏恰好发生在松手瞬间也必须取消位置提交。
        RefreshEnvironment();
        if (!window.IsVisible || window.Placement.IsTemporary || window.Placement.Monitor != monitorAtDrop || ViewIdentity(_host) != viewAtDrop)
        {
            if (window.IsVisible)
            {
                window.UpdatePlacement(window.Placement);
                window.ShowFeedback("桌面环境发生变化，位置未保存", "保存的原位置没有改变。", error: true);
            }
            return;
        }
        BoundsCommitted?.Invoke(this, args);
    }

    private DesktopBoxWindow? FindBoxUnderPointer(NativePoint point)
    {
        var handle = NativeMethods.WindowFromPoint(point);
        return handle == IntPtr.Zero ? null : _windows.Values.FirstOrDefault(window => window.IsVisible && window.WindowHandle == handle);
    }

    public void ShowFeedback(string zoneId, string label, string detail, bool error = false)
    {
        EnsureUsable();
        if (_windows.TryGetValue(zoneId, out var window)) window.ShowFeedback(label, detail, error);
    }

    public void Dispose()
    {
        if (_disposed) return;
        EnsureUsable();
        _disposed = true;
        ShowRequested = false;
        _timer.Stop();
        foreach (var id in _windows.Keys.ToArray()) CloseWindow(id);
    }

    private void CloseWindow(string id)
    {
        var window = _windows[id];
        _windows.Remove(id);
        window.IsServiceClosing = true;
        window.Close();
    }

    private void EnsureUsable()
    {
        if (!_dispatcher.CheckAccess()) throw new InvalidOperationException("桌面收纳框只能在 UI 线程操作。");
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}

internal sealed record DesktopBoxEnvironmentChange(IReadOnlyList<DesktopMonitorInfo> Monitors, bool MonitorsChanged,
    bool DesktopChanged, bool DesktopAvailable);
