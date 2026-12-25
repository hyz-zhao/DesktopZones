using System.Windows.Threading;
using DesktopZones.Core.Zones;
using DesktopZones.Desktop.Interop;

namespace DesktopZones.Desktop;

/// <summary>复用每区域一个的可交互收纳框；刷新归属时保留滚动位置，退出时统一清理。</summary>
public sealed class DesktopBoxService : IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _timer;
    private readonly DesktopFileIconProvider _icons = new();
    private readonly Dictionary<string, DesktopBoxWindow> _windows = new(StringComparer.Ordinal);
    private DesktopBoxDefinition[] _definitions = [];
    private bool _disposed;
    private bool _started;
    public IReadOnlyList<DesktopBoxWindow> Windows => _windows.Values.ToArray();
    public bool IsAttached => _windows.Count == _definitions.Count(definition => !definition.Zone.IsCollapsed)
        && _windows.Values.All(window => window.IsVisible);
    public bool IsInteracting => _windows.Values.Any(window => window.HasInteraction);
    public string? LastError { get; private set; }
    public event EventHandler<DesktopBoxBoundsChangedEventArgs>? BoundsCommitted;
    public event EventHandler<DesktopBoxFilesDroppedEventArgs>? FilesDropped;
    public event EventHandler<DesktopBoxItemPlacementEventArgs>? ItemPlacementRequested;
    public event Action<string, DesktopBoxEntry>? ItemInvoked;
    public event Action<string, DesktopBoxEntry>? ItemRemovalRequested;
    public event Action<string>? ManageRequested;

    public DesktopBoxService()
    {
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Reconcile(), _dispatcher);
        _timer.Stop();
    }

    public void Start(IEnumerable<DesktopBoxDefinition> definitions)
    {
        EnsureUsable();
        if (_started) throw new InvalidOperationException("桌面收纳框已经显示。");
        _started = true;
        UpdateBoxes(definitions);
        _timer.Start();
    }

    public void UpdateBoxes(IEnumerable<DesktopBoxDefinition> definitions)
    {
        EnsureUsable();
        ArgumentNullException.ThrowIfNull(definitions);
        var next = definitions.Where(definition => !definition.Zone.IsCollapsed).ToArray();
        if (next.Select(definition => definition.Zone.Id).Distinct(StringComparer.Ordinal).Count() != next.Length)
            throw new ArgumentException("桌面收纳框标识重复。", nameof(definitions));
        _definitions = next;
        var ids = next.Select(definition => definition.Zone.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in _windows.Keys.Where(id => !ids.Contains(id)).ToArray())
        {
            _windows[id].IsServiceClosing = true;
            _windows[id].Close();
            _windows.Remove(id);
        }

        foreach (var definition in next)
        {
            if (_windows.TryGetValue(definition.Zone.Id, out var window)) window.UpdateBox(definition);
        }
        Reconcile();
    }

    private void Reconcile()
    {
        if (_disposed || !_started) return;
        try
        {
            var host = new DesktopHostLocator().Locate();
            var monitors = new DesktopMonitorEnumerator().Enumerate();
            foreach (var definition in _definitions)
            {
                var monitor = monitors.FirstOrDefault(monitor => monitor.DeviceName == definition.Monitor.DeviceName);
                if (monitor is null)
                {
                    if (_windows.TryGetValue(definition.Zone.Id, out var unavailable)) unavailable.Hide();
                    continue;
                }
                var current = definition with { Monitor = monitor };
                if (!_windows.TryGetValue(definition.Zone.Id, out var window))
                {
                    window = new DesktopBoxWindow(current, _icons, FindBoxUnderPointer);
                    window.BoundsCommitted += (_, args) => BoundsCommitted?.Invoke(this, args);
                    window.FilesDropped += (_, args) => FilesDropped?.Invoke(this, args);
                    window.ItemPlacementRequested += (_, args) => ItemPlacementRequested?.Invoke(this, args);
                    window.ItemInvoked += (zoneId, entry) => ItemInvoked?.Invoke(zoneId, entry);
                    window.ItemRemovalRequested += (zoneId, entry) => ItemRemovalRequested?.Invoke(zoneId, entry);
                    window.ManageRequested += zoneId => ManageRequested?.Invoke(zoneId);
                    _windows.Add(definition.Zone.Id, window);
                }
                else if (window.Definition.Monitor != monitor) window.UpdateBox(current);
                window.ShowOnDesktop();
            }

            var handles = _windows.Values.Select(window => window.WindowHandle).ToHashSet();
            foreach (var window in _windows.Values.Where(window => window.IsVisible)) window.MaintainDesktopOrder(host.HostHandle, handles);
            LastError = null;
        }
        catch (Exception exception) when (exception is DesktopLayerException or System.ComponentModel.Win32Exception)
        {
            LastError = exception.Message;
            foreach (var window in _windows.Values) window.Hide();
        }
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
        _timer.Stop();
        foreach (var window in _windows.Values)
        {
            window.IsServiceClosing = true;
            window.Close();
        }
        _windows.Clear();
    }

    private void EnsureUsable()
    {
        if (!_dispatcher.CheckAccess()) throw new InvalidOperationException("桌面收纳框只能在 UI 线程操作。");
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
