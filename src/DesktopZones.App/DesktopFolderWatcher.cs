using System.IO;
using System.Windows.Threading;
using DesktopZones.Core.Zones;

namespace DesktopZones.App;

/// <summary>只监听个人／公共桌面的直接子项。扫描和归属更新由 UI 线程调度。</summary>
internal sealed class DesktopFolderWatcher(Dispatcher dispatcher, IEnumerable<string> directories, Action<DesktopPathRename?, bool> notify) : IDisposable
{
    private readonly string[] _directories = directories.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public void EnsureWatching()
    {
        foreach (var path in _directories)
        {
            if (_watchers.ContainsKey(path) || !Directory.Exists(path)) continue;
            FileSystemWatcher? watcher = null;
            try
            {
                var attached = new FileSystemWatcher(path) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
                watcher = attached;
                attached.Created += (_, _) => Signal(attached);
                attached.Deleted += (_, _) => Signal(attached);
                attached.Renamed += (_, args) => Signal(attached, args.OldName is null || args.Name is null
                    ? null : new DesktopPathRename(args.OldFullPath, args.FullPath));
                attached.Error += (_, _) => Signal(attached, missedEvents: true);
                attached.EnableRaisingEvents = true;
                _watchers.Add(path, attached);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // 系统桌面可能暂时不可达；手动扫描和其他仍可访问的目录不受影响。
                watcher?.Dispose();
            }
        }
    }

    private void Signal(FileSystemWatcher watcher, DesktopPathRename? rename = null, bool missedEvents = false)
    {
        var path = watcher.Path;
        dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (_disposed || !_watchers.TryGetValue(path, out var current) || current != watcher) return;
            if (missedEvents)
            {
                _watchers.Remove(path);
                watcher.Dispose();
            }
            notify(rename, missedEvents);
        });
    }

    public void Dispose()
    {
        _disposed = true;
        ClearWatchers();
    }

    public void Reconnect()
    {
        if (_disposed) return;
        ClearWatchers();
        EnsureWatching();
    }

    private void ClearWatchers()
    {
        foreach (var watcher in _watchers.Values) watcher.Dispose();
        _watchers.Clear();
    }
}
