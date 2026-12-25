using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;
using DesktopZones.Desktop;
using DesktopZones.Infrastructure.Configuration;
using DesktopZones.Shell;

namespace DesktopZones.App;

public partial class MainWindow : Window
{
    private static readonly uint[] Palette = [0xFF69A9F5, 0xFF64D8B0, 0xFFB09AF1, 0xFFF0B775];
    private readonly bool _demo;
    private readonly bool _smoke;
    private readonly string _configPath;
    private readonly ZoneConfigurationStore _store = new();
    private readonly Stack<UndoEntry> _undo = new();
    private DesktopZoneWorkspace _workspace = new();
    private IReadOnlyList<DesktopMonitorInfo> _monitors = [];
    private DesktopSnapshot _snapshot = new(0, 0, 1, new PixelSize(96, 100), null, null, null, [], []);
    private DesktopZoneLayoutPlan? _plan;
    private bool _initializationStarted;
    private bool _ready;
    private bool _refreshing;
    private bool _dirty;
    private bool _loadFailed;
    private bool _closed;

    public MainWindow(bool demo = false, bool smoke = false)
    {
        _demo = demo;
        _smoke = smoke;
        _configPath = smoke
            ? Path.Combine(AppContext.BaseDirectory, "smoke-output", SmokeConfigFileName())
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DesktopZones", demo ? "demo-zones.json" : "zones.json");
        InitializeComponent();
    }

    private DesktopZone? SelectedZone => (ZoneList.SelectedItem as ZoneRow)?.Zone;
    private DesktopMonitorInfo? SelectedMonitor => PreviewMonitor.SelectedItem as DesktopMonitorInfo;

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (_initializationStarted) return;
        _initializationStarted = true;
        IsEnabled = false;
        try
        {
            _monitors = new DesktopMonitorEnumerator().Enumerate();
            if (_monitors.Count == 0)
            {
                throw new InvalidOperationException("没有可用的显示器。");
            }

            PreviewMonitor.ItemsSource = _monitors;
            ZoneMonitor.ItemsSource = _monitors;
            PreviewMonitor.SelectedItem = _monitors.FirstOrDefault(monitor => monitor.IsPrimary) ?? _monitors[0];
            if (File.Exists(_configPath) && !_smoke)
            {
                try
                {
                    _workspace = _store.Load(_configPath, out var needsCompactLayout);
                    if (needsCompactLayout)
                    {
                        CompactBoxes();
                        _dirty = true;
                    }
                }
                catch (Exception exception) when (IsExpected(exception))
                {
                    _loadFailed = true;
                    MessageBox.Show(this, $"{exception.Message}\n\n为保护原配置，本次会话禁止保存。\n请备份或修复配置后重启。\n{_configPath}", "配置加载失败");
                }
            }
            else
            {
                CreateInitialZones();
                _dirty = true;
            }

            var snapshot = _demo ? CreateDemoSnapshot() : await ReadSnapshotAsync();
            if (_closed)
            {
                return;
            }
            _snapshot = snapshot;
            _coordinates = _demo ? default : DesktopIconCoordinateReader.Read();

            if (_demo && (!File.Exists(_configPath) || _smoke))
            {
                for (var index = 0; index < _snapshot.Icons.Count; index++)
                {
                    _workspace.AssignIcon(_workspace.Zones[index % _workspace.Zones.Count].Id,
                        DesktopIconIdentityResolver.Resolve(_snapshot.Icons[index]));
                }
            }

            SetStatus(_demo
                ? "演示数据模式：图标为模拟样本，配置与真实桌面模式隔离。"
                : "已扫描桌面。分配图标后直接显示在小收纳框中，内容可滚动，双击打开。");
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            SetStatus($"读取桌面失败：{exception.Message}。可点击重新扫描；也可以用 --demo 启动演示。", true);
        }
        finally
        {
            if (!_closed)
            {
                _ready = true;
                IsEnabled = true;
                RefreshAll();
            }
        }

        if (_closed) return;
        if (_smoke)
        {
            await RunSmokeTestAsync();
        }
        else
        {
            if (!_loadFailed && _monitors.Count > 0 && _workspace.Zones.Count > 0)
            {
                Guard(ToggleBoxes);
            }
            StartTray();
            if (!_demo)
            {
                StartDesktopWatch([
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                ], ReadSnapshotAsync);
            }
        }
    }

    private void CreateInitialZones()
    {
        var monitor = SelectedMonitor!;
        _workspace.CreateZone("work", "工作与学习", monitor.DeviceName, DesktopBoxGeometry.DefaultBounds(monitor, 0),
            new DesktopZoneStyle(accentColorArgb: Palette[0]));
        _workspace.CreateZone("daily", "常用与灵感", monitor.DeviceName, DesktopBoxGeometry.DefaultBounds(monitor, 1),
            new DesktopZoneStyle(accentColorArgb: Palette[1]));
    }

    private static Task<DesktopSnapshot> ReadSnapshotAsync()
    {
        // Shell COM 对象在专用 STA 线程创建、使用和释放，不跨线程传递。
        var completion = new TaskCompletionSource<DesktopSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                completion.SetResult(new ShellDesktopSnapshotReader().Read());
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        })
        { IsBackground = true, Name = "DesktopZones read-only Shell scan" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (!IsEnabled || _closed) return;
        IsEnabled = false;
        SetStatus("正在只读扫描桌面图标…");
        try
        {
            var revision = _desktopChangeRevision;
            var monitors = new DesktopMonitorEnumerator().Enumerate();
            var snapshot = _demo ? CreateDemoSnapshot() : await ReadSnapshotAsync();
            if (_closed)
            {
                return;
            }
            if (revision != _desktopChangeRevision)
            {
                ScheduleDesktopRefresh(DesktopChangeDelay);
                SetStatus("扫描期间桌面又有变化，稍后会自动刷新。");
                return;
            }

            var selectedMonitorId = SelectedMonitor?.DeviceName;
            _monitors = monitors;
            ApplyObservedSnapshot(snapshot);
            _coordinates = _demo ? default : DesktopIconCoordinateReader.Read();
            _refreshing = true;
            PreviewMonitor.ItemsSource = monitors;
            ZoneMonitor.ItemsSource = monitors;
            PreviewMonitor.SelectedItem = monitors.FirstOrDefault(monitor => monitor.DeviceName == selectedMonitorId)
                ?? monitors.FirstOrDefault(monitor => monitor.IsPrimary) ?? monitors.FirstOrDefault();
            _refreshing = false;
            // 不因暂时扫描缺失就删除持久化归属；缺失图标由布局诊断提示。
            RefreshAll(SelectedZone?.Id);
            SetStatus($"已读取 {_snapshot.Icons.Count} 个{(_demo ? "演示" : "桌面")}图标。保留所有已有归属，不自动移动图标。");
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            SetStatus($"扫描失败，保留上次结果：{exception.Message}", true);
        }
        finally
        {
            IsEnabled = true;
            _desktopWatcher?.EnsureWatching();
        }
    }

    private void RefreshAll(string? selectedId = null, bool reloadEditor = true)
    {
        if (!_ready)
        {
            return;
        }

        selectedId ??= SelectedZone?.Id;
        _refreshing = true;
        var rows = _workspace.Zones.Select(zone => new ZoneRow(zone,
            zone.Title + (zone.IsLocked ? "  · 锁定" : ""),
            $"{zone.IconIdentities.Count} 个图标 · {zone.MonitorId}")).ToArray();
        ZoneList.ItemsSource = rows;
        ZoneList.SelectedItem = rows.FirstOrDefault(row => row.Zone.Id == selectedId) ?? rows.FirstOrDefault();
        _refreshing = false;
        if (reloadEditor) LoadEditor();
        else LoadZoneContents(SelectedZone);
        RefreshIconRows(preserveSelection: !reloadEditor);
        RefreshPlan();
        UpdateTitle();
        if (_boxes is not null)
        {
            try
            {
                _boxes.UpdateBoxes(CreateBoxes());
            }
            catch (Exception exception) when (IsExpected(exception))
            {
                SetStatus($"收纳框更新失败：{exception.Message}", true);
            }
        }
    }

    private void RefreshPlan()
    {
        try
        {
            _plan = DesktopZoneApplicationPlanner.CreateLayout(_snapshot,
                _monitors.Select(monitor => new DesktopZoneMonitor(monitor.DeviceName, monitor.Bounds, monitor.WorkArea, monitor.IsPrimary)).ToArray(),
                _workspace, _coordinates);
            var definitions = CreateBoxes();
            var text = new List<string> { $"{definitions.Length} 个小收纳框 · {definitions.Sum(box => box.Items.Count)} 个入口 · 内容可滚动，不受首屏容量限制。" };
            text.AddRange(definitions.Select(box => $"{box.Zone.Title}：{box.Items.Count} 项，拖标题移动，拖右下角缩放。"));
            text.AddRange(definitions.SelectMany(box => box.Items.Where(entry => entry.Problem is not null)
                .Select(entry => $"{box.Zone.Title}：{entry.Problem}")));
            text.Add("框内是同一文件的打开入口；原桌面图标保留。无需点击原生排版。");
            text.AddRange(_snapshot.Warnings.Select(warning => "扫描警告：" + warning));
            // 原生图标仍在原处，避免让重叠区域在预览里看起来像可直接应用的安全布局。
            var visible = _plan.Zones.Where(zone => zone.ZoneBounds is not null).ToArray();
            for (var left = 0; left < visible.Length; left++)
            {
                for (var right = left + 1; right < visible.Length; right++)
                {
                    if (visible[left].ZoneBounds!.Value.IntersectsWith(visible[right].ZoneBounds!.Value))
                    {
                        text.Add($"区域重叠：{_workspace.GetZone(visible[left].ZoneId).Title} / {_workspace.GetZone(visible[right].ZoneId).Title}，请调整位置。");
                    }
                }
            }

            DiagnosticsText.Text = string.Join(Environment.NewLine, text);
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            _plan = null;
            DiagnosticsText.Text = "无法计算布局：" + exception.Message;
        }

        DrawPreview();
    }

    private void RefreshIconRows(bool preserveSelection = false)
    {
        if (!_ready)
        {
            return;
        }

        var counts = _snapshot.Icons.GroupBy(DesktopIconIdentityResolver.Resolve)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        var search = SearchBox.Text.Trim();
        var rows = _snapshot.Icons.Select(icon =>
        {
            var identity = DesktopIconIdentityResolver.Resolve(icon);
            var ownerId = _workspace.FindZoneIdForIcon(identity);
            return new IconRow(identity, icon.DisplayName, DesktopIconLabels.Kind(icon.Kind),
                counts[identity] > 1 ? "身份重复，跳过" : ownerId is null ? "未分组" : _workspace.GetZone(ownerId).Title,
                ownerId, counts[identity] == 1);
        }).Where(row => row.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
            && (OnlyUngrouped.IsChecked != true || row.ZoneId is null)).ToArray();
        var selected = preserveSelection ? IconGrid.SelectedItems.OfType<IconRow>().Where(row => row.IsUnique)
            .Select(row => row.Identity).ToHashSet(StringComparer.Ordinal) : null;
        IconGrid.ItemsSource = rows;
        if (selected is not null)
        {
            foreach (var row in rows.Where(row => row.IsUnique && selected.Contains(row.Identity))) IconGrid.SelectedItems.Add(row);
        }
        SummaryText.Text = $"{(_demo ? "演示数据" : "桌面扫描")} · {_snapshot.Icons.Count} 个图标 · {_workspace.Zones.Count} 个区域";
    }

    private void LoadEditor()
    {
        var zone = SelectedZone;
        LoadZoneContents(zone);
        EditorPanel.IsEnabled = zone is not null;
        if (zone is null)
        {
            ZoneTitle.Text = "";
            return;
        }

        ZoneTitle.Text = zone.Title;
        ZoneMonitor.SelectedItem = _monitors.FirstOrDefault(monitor => monitor.DeviceName == zone.MonitorId);
        ZoneX.Text = Percent(zone.Bounds.X);
        ZoneY.Text = Percent(zone.Bounds.Y);
        ZoneWidth.Text = Percent(zone.Bounds.Width);
        ZoneHeight.Text = Percent(zone.Bounds.Height);
        DirectionBox.SelectedIndex = (int)zone.Layout.Direction;
        SortBox.SelectedIndex = (int)zone.Layout.SortMode;
        ColorBox.SelectedIndex = Array.IndexOf(Palette, zone.Style.AccentColorArgb);
        LockBox.IsChecked = zone.IsLocked;
    }

    private void Apply_Click(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var zone = RequireZone();
        var monitor = ZoneMonitor.SelectedItem as DesktopMonitorInfo
            ?? throw new InvalidOperationException("请选择一个可用的显示器。");
        var bounds = new NormalizedRect(ReadPercent(ZoneX), ReadPercent(ZoneY), ReadPercent(ZoneWidth), ReadPercent(ZoneHeight));
        if (bounds.X < 0 || bounds.Y < 0 || bounds.Width < 0.03 || bounds.Height < 0.03
            || bounds.X + bounds.Width > 1.000001 || bounds.Y + bounds.Height > 1.000001)
        {
            throw new ArgumentException("区域需位于显示器内：位置不小于 0%，宽高不小于 3%，位置加尺寸不超过 100%。");
        }

        if (zone.IsLocked && (!NearlyEqual(bounds, zone.Bounds) || monitor.DeviceName != zone.MonitorId))
        {
            throw new InvalidOperationException("区域已锁定。请先取消勾选锁定并更新设置，再修改位置或大小。");
        }
        bounds = DesktopBoxGeometry.ToNormalized(DesktopBoxGeometry.ClampToWorkArea(bounds.ToPixelRect(monitor.Bounds), monitor), monitor);

        var color = ColorBox.SelectedIndex >= 0 ? Palette[ColorBox.SelectedIndex] : zone.Style.AccentColorArgb;
        var style = new DesktopZoneStyle(zone.Style.Theme, color, zone.Style.BackgroundOpacity,
            zone.Style.BorderOpacity, zone.Style.CornerRadius, zone.Style.BorderThickness, zone.Style.TitleBarHeight);
        var replacement = new DesktopZone(zone.Id, ZoneTitle.Text, monitor.DeviceName, bounds, style,
            new DesktopZoneLayoutOptions((DesktopZoneLayoutDirection)DirectionBox.SelectedIndex,
                (DesktopZoneSortMode)SortBox.SelectedIndex, zone.Layout.Padding), zone.IconIdentities, LockBox.IsChecked == true, zone.IsCollapsed);
        Change(() => ReplaceZone(replacement), zone.Id);
        SetStatus("收纳框设置已更新；超过框高的内容可以滚动。保存配置后，下次启动恢复。");
    });

    private void NewZone_Click(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var monitor = SelectedMonitor ?? throw new InvalidOperationException("没有可用的显示器。");
        var id = Guid.NewGuid().ToString("N");
        Change(() => _workspace.CreateZone(id, $"新区域 {_workspace.Zones.Count + 1}", monitor.DeviceName,
            DesktopBoxGeometry.DefaultBounds(monitor, _workspace.Zones.Count),
            new DesktopZoneStyle(accentColorArgb: Palette[_workspace.Zones.Count % Palette.Length])), id);
        SetStatus("已新建区域。可在预览中拖动或在右侧输入位置和尺寸。");
    });

    private void Delete_Click(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var zone = RequireZone();
        if (zone.IsLocked)
        {
            throw new InvalidOperationException("请先解除区域锁定。");
        }

        if (MessageBox.Show(this, $"删除区域“{zone.Title}”？\n其中图标仅变为未分组，不会删除文件。", "删除区域",
            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            Change(() => _workspace.DeleteZone(zone.Id));
            SetStatus("区域已删除，其中图标已解除归属。可撤销。");
        }
    });

    private void Assign_Click(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var zone = RequireZone();
        var rows = RequireSelectedIcons();
        if (rows.Any(row => !row.IsUnique))
        {
            throw new InvalidOperationException("选择中有身份重复的图标，无法安全分配。请取消选择这些图标。");
        }

        Change(() =>
        {
            foreach (var row in rows)
            {
                _workspace.AssignIcon(zone.Id, row.Identity);
            }
        }, zone.Id);
        SetStatus($"已将 {rows.Length} 个入口加入“{zone.Title}”。在桌面收纳框中滚动浏览、双击打开；原文件位置保持不变。");
    });

    private void Unassign_Click(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var rows = RequireSelectedIcons();
        Change(() =>
        {
            foreach (var row in rows)
            {
                _workspace.UnassignIcon(row.Identity);
            }
        });
        SetStatus($"已解除 {rows.Length} 个图标的区域归属。");
    });

    private void Up_Click(object sender, RoutedEventArgs e) => Guard(() => ReorderSelected(-1));
    private void Down_Click(object sender, RoutedEventArgs e) => Guard(() => ReorderSelected(1));

    private void ReorderSelected(int direction)
    {
        var zone = RequireZone();
        var rows = RequireSelectedIcons();
        if (rows.Length != 1 || rows[0].ZoneId != zone.Id)
        {
            throw new InvalidOperationException("请只选择一个属于当前区域的图标。");
        }

        if (MoveIconByStep(zone, rows[0].Identity, direction))
            IconGrid.SelectedItem = ((IEnumerable<IconRow>)IconGrid.ItemsSource).FirstOrDefault(row => row.Identity == rows[0].Identity);
    }

    private void Change(Action action, string? selectedId = null)
    {
        var before = _workspace.Zones.ToArray();
        try
        {
            action();
        }
        catch
        {
            _workspace = new DesktopZoneWorkspace(before);
            throw;
        }

        _undo.Push(new UndoEntry(before, AutoSaved: false));
        _dirty = true;
        RefreshAll(selectedId);
    }

    private void ReplaceZone(DesktopZone replacement)
    {
        _workspace = new DesktopZoneWorkspace(_workspace.Zones.Select(zone => zone.Id == replacement.Id ? replacement : zone));
    }

    private void Undo_Click(object sender, RoutedEventArgs e) => Guard(() =>
    {
        CancelDrag();
        if (!_undo.TryPeek(out var edit))
        {
            return;
        }

        var previous = new DesktopZoneWorkspace(edit.Zones);
        if (edit.AutoSaved) WriteConfiguration(previous);
        _undo.Pop();
        _workspace = previous;
        _dirty = !edit.AutoSaved;
        RefreshAll();
        SetStatus(edit.AutoSaved ? "已撤销并保存。原桌面图标和文件不变。" : "已撤销区域编辑。点击「保存配置」可保留这次撤销。");
    });

    private void Save_Click(object sender, RoutedEventArgs e) => Guard(SaveConfiguration);

    private void SaveConfiguration()
    {
        WriteConfiguration(_workspace);
        _dirty = false;
        UpdateTitle();
        SetStatus("收纳框和图标归属已保存，重新打开会恢复小框；原桌面图标位置保持不变。");
    }

    private void WriteConfiguration(DesktopZoneWorkspace workspace)
    {
        if (_loadFailed)
        {
            throw new InvalidOperationException("原配置加载失败，为保护原文件，本次禁止覆盖保存。");
        }

        _store.Save(_configPath, workspace);
    }

    private void Layer_Click(object sender, RoutedEventArgs e) => Guard(ToggleBoxes);

    private void ToggleBoxes()
    {
        if (_boxes is not null)
        {
            StopLayer();
            SetStatus("已隐藏桌面收纳框，配置和文件均保留。");
            return;
        }

        var service = new DesktopBoxService();
        try
        {
            service.BoundsCommitted += Box_BoundsCommitted;
            service.FilesDropped += Box_FilesDropped;
            service.ItemPlacementRequested += Box_ItemPlacementRequested;
            service.ItemInvoked += Box_ItemInvoked;
            service.ItemRemovalRequested += Box_ItemRemovalRequested;
            service.ManageRequested += ShowManager;
            service.Start(CreateBoxes());
            if (!service.IsAttached)
            {
                throw new InvalidOperationException(service.LastError ?? "未能挂载桌面浮层。");
            }

            _boxes = service;
            LayerButton.Content = "隐藏桌面收纳框";
            SetStatus("桌面收纳框已显示：可拖入桌面图标、跨框移动；在手动顺序下也可框内排序。");
        }
        catch
        {
            service.Dispose();
            throw;
        }
    }

    private DesktopZoneVisual[] CreateVisuals()
    {
        return _workspace.Zones.Where(zone => !zone.IsCollapsed)
            .Select(zone => (Zone: zone, Monitor: _monitors.FirstOrDefault(monitor => monitor.DeviceName == zone.MonitorId)))
            .Where(item => item.Monitor is not null)
            .Select(item => new DesktopZoneVisual(item.Zone.Id, item.Zone.Title,
                item.Zone.Bounds.ToPixelRect(item.Monitor!.Bounds), AccentColor(item.Zone),
                item.Zone.Style.BackgroundOpacity, item.Zone.Style.BorderOpacity, item.Zone.Style.CornerRadius)).ToArray();
    }

    private void StopLayer()
    {
        _boxes?.Dispose();
        _boxes = null;
        LayerButton.Content = "显示桌面收纳框";
    }

    private void ZoneList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || _refreshing)
        {
            return;
        }

        LoadEditor();
        var zone = SelectedZone;
        var monitor = _monitors.FirstOrDefault(item => item.DeviceName == zone?.MonitorId);
        if (monitor is not null)
        {
            PreviewMonitor.SelectedItem = monitor;
        }

        DrawPreview();
    }

    private void PreviewMonitor_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ready && !_refreshing)
        {
            DrawPreview();
        }
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e) => RefreshIconRows();
    private void Filter_Changed(object sender, RoutedEventArgs e) => RefreshIconRows();

    private void UpdateTitle()
    {
        Title = $"DesktopZones · {(_demo ? "演示数据" : "桌面收纳测试版")} 0.5.0{(_dirty ? " · 未保存" : "")}";
        ConfigPathText.Text = (_loadFailed ? "配置异常，已禁止覆盖保存 | " : "配置：") + _configPath;
        UndoButton.IsEnabled = _undo.Count > 0;
        SaveButton.IsEnabled = !_loadFailed;
        ApplyDesktopButton.IsEnabled = !_demo && !_smoke && !_loadFailed;
        RestoreDesktopButton.IsEnabled = !_demo && !_smoke && File.Exists(RecoveryPath);
        RestoreDesktopButton.Visibility = File.Exists(RecoveryPath) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (Application.Current is App { IsEndingSession: true }) return;
        if (_desktopBusy)
        {
            e.Cancel = true;
            SetStatus("正在保存和校验图标位置，请等待操作完成后关闭。");
            return;
        }

        CancelDrag();
        if (_tray is not null && !_exitRequested)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        if (!_dirty || _smoke || _loadFailed)
        {
            return;
        }

        var choice = MessageBox.Show(this, "区域配置尚未保存。是否保存后退出？\n（右侧尚未点击“更新”的输入不在保存范围内。）", "退出测试版",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (choice == MessageBoxResult.Cancel)
        {
            e.Cancel = true;
        }
        else if (choice == MessageBoxResult.Yes)
        {
            try
            {
                SaveConfiguration();
            }
            catch (Exception exception) when (IsExpected(exception))
            {
                SetStatus("保存失败，未退出：" + exception.Message, true);
                e.Cancel = true;
            }
        }
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _closed = true;
        StopDesktopWatch();
        _tray?.Dispose();
        _tray = null;
        StopLayer();
    }

    private void Guard(Action action)
    {
        if (!_ready)
        {
            return;
        }

        try
        {
            action();
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            SetStatus(exception.Message, true);
        }
    }

    private static bool IsExpected(Exception exception) => exception is ArgumentException or InvalidOperationException
        or IOException or InvalidDataException or UnauthorizedAccessException or Win32Exception or DesktopZoneException or DesktopZoneLayoutException
        or DesktopLayerException or ShellDesktopException or DesktopIconMovePlanException
        or System.Runtime.InteropServices.COMException or OverflowException;

    private void SetStatus(string message, bool error = false)
    {
        StatusText.Text = message;
        StatusText.Foreground = new SolidColorBrush(error ? Color.FromRgb(175, 65, 45) : Color.FromRgb(41, 89, 78));
    }

    private DesktopZone RequireZone() => SelectedZone ?? throw new InvalidOperationException("请先选择一个区域。");

    private IconRow[] RequireSelectedIcons()
    {
        var rows = IconGrid.SelectedItems.Cast<IconRow>().ToArray();
        return rows.Length > 0 ? rows : throw new InvalidOperationException("请在下方列表选择图标（Ctrl / Shift 可多选）。");
    }

    private static bool NearlyEqual(NormalizedRect left, NormalizedRect right) =>
        Math.Abs(left.X - right.X) < 0.000001 && Math.Abs(left.Y - right.Y) < 0.000001
        && Math.Abs(left.Width - right.Width) < 0.000001 && Math.Abs(left.Height - right.Height) < 0.000001;
    private static string Percent(double value) => (value * 100).ToString("0.####", CultureInfo.CurrentCulture);

    private static double ReadPercent(TextBox input)
    {
        if (!double.TryParse(input.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value) || !double.IsFinite(value))
        {
            throw new ArgumentException("请输入有效的百分比数字。");
        }

        return value / 100;
    }

    private static Color AccentColor(DesktopZone zone) => Color.FromRgb(
        (byte)(zone.Style.AccentColorArgb >> 16), (byte)(zone.Style.AccentColorArgb >> 8), (byte)zone.Style.AccentColorArgb);

    private static DesktopSnapshot CreateDemoSnapshot()
    {
        string[] names = ["项目资料", "需求文档", "开发工具", "设计素材", "会议笔记", "浏览器", "灵感收藏", "待办清单", "音乐", "截图", "本周计划", "阅读列表"];
        var icons = names.Select((name, index) => new DesktopIcon(index, name, $"demo:item-{index}", null, null,
            index % 3 == 0 ? DesktopIconKind.Folder : DesktopIconKind.Shortcut, new PixelPoint(20 + index * 80, 100))).ToArray();
        return new DesktopSnapshot(0, icons.Length, 1, new PixelSize(96, 100), new PixelSize(96, 100), false, 0, icons, []);
    }

    private sealed record ZoneRow(DesktopZone Zone, string Title, string Detail);
    private sealed record IconRow(string Identity, string Name, string Kind, string Zone, string? ZoneId, bool IsUnique);
    private sealed record UndoEntry(DesktopZone[] Zones, bool AutoSaved);
}
