using System.Runtime.InteropServices;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;
using DesktopZones.Shell.Interop;

namespace DesktopZones.Shell;

/// <summary>
/// 一次桌面 Shell 视图会话，统一管理 COM 生命周期、只读扫描与显式位置写入。
/// </summary>
internal sealed class ShellDesktopViewSession : IDisposable
{
    private readonly ComApartmentScope _comScope;
    private IShellWindows? _shellWindows;
    private IShellServiceProvider? _serviceProvider;
    private IShellBrowser? _shellBrowser;
    private IFolderView? _folderView;
    private IFolderView2? _folderView2;
    private string? _folderView2Warning;
    private IntPtr _parentFolderPointer;
    private long _desktopWindowHandle;
    private bool _disposed;

    private ShellDesktopViewSession(ComApartmentScope comScope)
    {
        _comScope = comScope;
    }

    public static ShellDesktopViewSession Open()
    {
        var comScope = new ComApartmentScope();
        var session = new ShellDesktopViewSession(comScope);

        try
        {
            session.Initialize();
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    public DesktopSnapshot ReadSnapshot()
    {
        EnsureNotDisposed();

        var warnings = new List<string>();
        if (_comScope.Warning is not null)
        {
            warnings.Add(_comScope.Warning);
        }

        if (_folderView2Warning is not null)
        {
            warnings.Add(_folderView2Warning);
        }

        var folderView = _folderView
            ?? throw new InvalidOperationException("桌面 Shell 视图尚未初始化。");
        var viewState = ReadViewState(folderView, _folderView2, warnings);
        var itemCount = ReadItemCount(folderView);
        var icons = ReadIcons(folderView, itemCount, warnings);

        return new DesktopSnapshot(
            _desktopWindowHandle,
            itemCount,
            viewState.ViewMode,
            viewState.Spacing,
            viewState.DefaultSpacing,
            viewState.AutoArrange,
            viewState.FolderFlags,
            icons,
            warnings);
    }

    public DesktopIconVisibilityCapabilities ReadVisibilityCapabilities()
    {
        EnsureNotDisposed();
        var view = IntPtr.Zero;
        try
        {
            var browser = _shellBrowser ?? throw new InvalidOperationException("桌面 Shell 浏览器尚未初始化。");
            ThrowIfFailed(browser.QueryActiveShellView(out view), "IShellBrowser.QueryActiveShellView");
            if (view == IntPtr.Zero) throw new ShellDesktopException("IShellBrowser.QueryActiveShellView", ShellConstants.E_POINTER);

            uint? flags = _folderView2 is { } folderView && folderView.GetCurrentFolderFlags(out var value) == ShellConstants.S_OK ? value : null;
            return new DesktopIconVisibilityCapabilities(flags, QueryCapability(view, ShellGuids.IID_IShellFolderView),
                QueryCapability(view, ShellGuids.IID_IFolderFilterSite));
        }
        finally { ReleasePointer(ref view); }

        static int QueryCapability(IntPtr source, Guid id)
        {
            var result = Marshal.QueryInterface(source, ref id, out var capability);
            ReleasePointer(ref capability);
            return result;
        }
    }

    /// <summary>
    /// 仅通过 IFolderView.SelectAndPositionItems 调整 Shell 图标显示位置。
    /// 调用前会按当前视图重新获取 PIDL 并校验每个图标身份；任一失败时不会调用写入。
    /// </summary>
    public int SelectAndPositionItems(IReadOnlyList<DesktopIconMove> moves)
    {
        EnsureNotDisposed();
        ArgumentNullException.ThrowIfNull(moves);

        if (moves.Count == 0)
        {
            throw new ArgumentException("至少需要一个移动项。", nameof(moves));
        }

        var folderView = _folderView
            ?? throw new InvalidOperationException("桌面 Shell 视图尚未初始化。");
        var pidls = new IntPtr[moves.Count];

        try
        {
            for (var index = 0; index < moves.Count; index++)
            {
                var move = moves[index];
                var hresult = folderView.Item(move.SourceIndex, out var pidl);
                if (hresult < 0)
                {
                    throw new ShellPositioningException(
                        $"IFolderView.Item({move.SourceIndex})",
                        hresult,
                        writeAttempted: false);
                }

                if (pidl == IntPtr.Zero)
                {
                    throw new ShellPositioningException(
                        $"IFolderView.Item({move.SourceIndex}) 未返回 PIDL，已中止且未写入。",
                        writeAttempted: false);
                }

                pidls[index] = pidl;

                var currentIdentity = ResolvePidlIdentity(pidl, index);
                if (!string.Equals(currentIdentity, move.IconIdentity, StringComparison.Ordinal))
                {
                    throw new ShellPositioningException(
                        $"移动前身份校验失败：索引 {move.SourceIndex} 当前为 {currentIdentity}，"
                        + $"计划为 {move.IconIdentity}；已中止且未写入。",
                        writeAttempted: false);
                }
            }

            var points = new NativePoint[moves.Count];
            for (var index = 0; index < moves.Count; index++)
            {
                points[index] = new NativePoint
                {
                    X = moves[index].TargetPosition.X,
                    Y = moves[index].TargetPosition.Y,
                };
            }

            try
            {
                return folderView.SelectAndPositionItems(
                    (uint)pidls.Length,
                    pidls,
                    points,
                    ShellConstants.SVSI_POSITIONITEM | ShellConstants.SVSI_NOSTATECHANGE);
            }
            catch (Exception exception)
            {
                throw new ShellPositioningException(
                    "调用 IFolderView.SelectAndPositionItems 时发生异常。",
                    exception,
                    writeAttempted: true);
            }
        }
        finally
        {
            foreach (var pidl in pidls)
            {
                if (pidl != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(pidl);
                }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            ReleasePointer(ref _parentFolderPointer);
            ReleaseComObject(_folderView2);
            ReleaseComObject(_folderView);
            ReleaseComObject(_shellBrowser);
            ReleaseComObject(_serviceProvider);
            ReleaseComObject(_shellWindows);
            _folderView2 = null;
            _folderView = null;
            _shellBrowser = null;
            _serviceProvider = null;
            _shellWindows = null;
        }
        finally
        {
            _comScope.Dispose();
        }
    }

    private void Initialize()
    {
        var shellWindowsPointer = IntPtr.Zero;
        var dispatchPointer = IntPtr.Zero;
        var browserPointer = IntPtr.Zero;
        var shellViewPointer = IntPtr.Zero;
        var parentFolderPointer = IntPtr.Zero;

        try
        {
            var clsid = ShellGuids.CLSID_ShellWindows;
            var iid = ShellGuids.IID_IShellWindows;
            var hresult = ShellNativeMethods.CoCreateInstance(
                ref clsid,
                IntPtr.Zero,
                ShellConstants.CLSCTX_ALL,
                ref iid,
                out shellWindowsPointer);
            ThrowIfFailed(hresult, "创建 ShellWindows COM 对象");

            _shellWindows = GetInterfaceFromPointer<IShellWindows>(
                shellWindowsPointer,
                ShellGuids.IID_IShellWindows,
                "QueryInterface(IShellWindows)");
            ReleasePointer(ref shellWindowsPointer);

            var location = ShellNativeMethods.AllocateVariantInt32(ShellConstants.CSIDL_DESKTOP);
            var locationRoot = ShellNativeMethods.AllocateEmptyVariant();
            try
            {
                hresult = _shellWindows.FindWindowSW(
                    location,
                    locationRoot,
                    ShellConstants.SWC_DESKTOP,
                    out var desktopWindowHandle32,
                    ShellConstants.SWFO_NEEDDISPATCH,
                    out dispatchPointer);
                ThrowIfFailed(hresult, "IShellWindows.FindWindowSW(SWC_DESKTOP)");
                _desktopWindowHandle = (long)(uint)desktopWindowHandle32;
            }
            finally
            {
                Marshal.FreeCoTaskMem(location);
                Marshal.FreeCoTaskMem(locationRoot);
            }

            if (dispatchPointer == IntPtr.Zero)
            {
                throw new ShellDesktopException(
                    "IShellWindows.FindWindowSW(SWC_DESKTOP)",
                    ShellConstants.E_POINTER);
            }

            _serviceProvider = GetInterfaceFromPointer<IShellServiceProvider>(
                dispatchPointer,
                ShellGuids.IID_IServiceProvider,
                "QueryInterface(IServiceProvider)");
            ReleasePointer(ref dispatchPointer);

            var serviceId = ShellGuids.SID_STopLevelBrowser;
            var browserIid = ShellGuids.IID_IShellBrowser;
            hresult = _serviceProvider.QueryService(ref serviceId, ref browserIid, out browserPointer);
            ThrowIfFailed(hresult, "IServiceProvider.QueryService(SID_STopLevelBrowser)");
            if (browserPointer == IntPtr.Zero)
            {
                throw new ShellDesktopException(
                    "IServiceProvider.QueryService(SID_STopLevelBrowser)",
                    ShellConstants.E_POINTER);
            }

            _shellBrowser = GetInterfaceFromPointer<IShellBrowser>(
                browserPointer,
                ShellGuids.IID_IShellBrowser,
                "QueryInterface(IShellBrowser)");
            ReleasePointer(ref browserPointer);

            hresult = _shellBrowser.QueryActiveShellView(out shellViewPointer);
            ThrowIfFailed(hresult, "IShellBrowser.QueryActiveShellView");
            if (shellViewPointer == IntPtr.Zero)
            {
                throw new ShellDesktopException(
                    "IShellBrowser.QueryActiveShellView",
                    ShellConstants.E_POINTER);
            }

            _folderView = GetInterfaceFromPointer<IFolderView>(
                shellViewPointer,
                ShellGuids.IID_IFolderView,
                "QueryInterface(IFolderView)");
            _folderView2 = TryGetFolderView2(shellViewPointer, out _folderView2Warning);
            ReleasePointer(ref shellViewPointer);

            var shellFolderIid = ShellGuids.IID_IShellFolder;
            hresult = _folderView.GetFolder(ref shellFolderIid, out parentFolderPointer);
            ThrowIfFailed(hresult, "IFolderView.GetFolder(IShellFolder)");
            if (parentFolderPointer == IntPtr.Zero)
            {
                throw new ShellDesktopException(
                    "IFolderView.GetFolder(IShellFolder)",
                    ShellConstants.E_POINTER);
            }

            _parentFolderPointer = parentFolderPointer;
            parentFolderPointer = IntPtr.Zero;
        }
        finally
        {
            ReleasePointer(ref parentFolderPointer);
            ReleasePointer(ref shellViewPointer);
            ReleasePointer(ref browserPointer);
            ReleasePointer(ref dispatchPointer);
            ReleasePointer(ref shellWindowsPointer);
        }
    }

    private ViewState ReadViewState(
        IFolderView folderView,
        IFolderView2? folderView2,
        List<string> warnings)
    {
        uint? viewMode = null;
        var hresult = folderView.GetCurrentViewMode(out var currentViewMode);
        if (hresult >= 0)
        {
            viewMode = currentViewMode;
        }
        else
        {
            warnings.Add(ShellDesktopException.FormatHResultMessage(
                "IFolderView.GetCurrentViewMode",
                hresult));
        }

        PixelSize? defaultSpacing = null;
        var defaultPoint = default(NativePoint);
        hresult = folderView.GetDefaultSpacing(out defaultPoint);
        if (hresult >= 0)
        {
            defaultSpacing = new PixelSize(defaultPoint.X, defaultPoint.Y);
        }
        else
        {
            warnings.Add(ShellDesktopException.FormatHResultMessage(
                "IFolderView.GetDefaultSpacing",
                hresult));
        }

        PixelSize? spacing = null;
        var spacingPoint = defaultPoint;
        hresult = folderView.GetSpacing(ref spacingPoint);
        if (hresult >= 0)
        {
            spacing = new PixelSize(spacingPoint.X, spacingPoint.Y);
        }
        else
        {
            warnings.Add(ShellDesktopException.FormatHResultMessage(
                "IFolderView.GetSpacing",
                hresult));
        }

        bool? autoArrange = null;
        hresult = folderView.GetAutoArrange();
        if (hresult == ShellConstants.S_OK)
        {
            autoArrange = true;
        }
        else if (hresult == ShellConstants.S_FALSE)
        {
            autoArrange = false;
        }
        else if (hresult < 0)
        {
            warnings.Add(ShellDesktopException.FormatHResultMessage(
                "IFolderView.GetAutoArrange",
                hresult));
        }
        else
        {
            warnings.Add($"IFolderView.GetAutoArrange 返回未知状态（HRESULT 0x{unchecked((uint)hresult):X8}）。");
        }

        uint? folderFlags = null;
        if (folderView2 is not null)
        {
            hresult = folderView2.GetCurrentFolderFlags(out var currentFolderFlags);
            if (hresult >= 0)
            {
                folderFlags = currentFolderFlags;
            }
            else
            {
                warnings.Add(ShellDesktopException.FormatHResultMessage(
                    "IFolderView2.GetCurrentFolderFlags",
                    hresult));
            }
        }

        if (autoArrange is null && folderFlags is not null)
        {
            autoArrange = (folderFlags.Value & ShellConstants.FWF_AUTOARRANGE) != 0;
        }

        return new ViewState(viewMode, spacing, defaultSpacing, autoArrange, folderFlags);
    }

    private static int ReadItemCount(IFolderView folderView)
    {
        var hresult = folderView.ItemCount(ShellConstants.SVGIO_ALLVIEW, out var itemCount);
        ThrowIfFailed(hresult, "IFolderView.ItemCount(SVGIO_ALLVIEW)");
        return Math.Max(0, itemCount);
    }

    private IReadOnlyList<DesktopIcon> ReadIcons(
        IFolderView folderView,
        int itemCount,
        List<string> warnings)
    {
        var icons = new List<DesktopIcon>(itemCount);

        for (var index = 0; index < itemCount; index++)
        {
            var pidl = IntPtr.Zero;

            try
            {
                var hresult = folderView.Item(index, out pidl);
                if (hresult < 0)
                {
                    warnings.Add(ShellDesktopException.FormatHResultMessage(
                        $"IFolderView.Item({index})",
                        hresult));
                    continue;
                }

                if (pidl == IntPtr.Zero)
                {
                    warnings.Add($"IFolderView.Item({index}) 未返回 PIDL。");
                    continue;
                }

                bool positionAvailable;
                PixelPoint position;
                hresult = folderView.GetItemPosition(pidl, out var nativePosition);
                if (hresult >= 0)
                {
                    position = new PixelPoint(nativePosition.X, nativePosition.Y);
                    positionAvailable = true;
                }
                else
                {
                    warnings.Add(ShellDesktopException.FormatHResultMessage(
                        $"IFolderView.GetItemPosition({index})",
                        hresult));
                    position = new PixelPoint(0, 0);
                    positionAvailable = false;
                }

                var metadata = ReadIconMetadata(pidl, index, warnings);
                if (metadata is null)
                {
                    continue;
                }

                icons.Add(new DesktopIcon(
                    index,
                    metadata.DisplayName,
                    metadata.ParsingName,
                    metadata.FileSystemPath,
                    metadata.ItemId,
                    metadata.Kind,
                    position,
                    positionAvailable));
            }
            catch (Exception exception) when (exception is COMException or InvalidCastException)
            {
                warnings.Add($"读取桌面图标 #{index} 时发生异常：{exception.Message}");
            }
            finally
            {
                if (pidl != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(pidl);
                }
            }
        }

        return icons;
    }

    private IconMetadata? ReadIconMetadata(
        IntPtr pidl,
        int index,
        List<string>? warnings)
    {
        var shellItemPointer = IntPtr.Zero;
        IShellItem? shellItem = null;

        try
        {
            var shellItemIid = ShellGuids.IID_IShellItem;
            var hresult = ShellNativeMethods.SHCreateItemWithParent(
                IntPtr.Zero,
                _parentFolderPointer,
                pidl,
                ref shellItemIid,
                out shellItemPointer);
            if (hresult < 0)
            {
                warnings?.Add(ShellDesktopException.FormatHResultMessage(
                    $"SHCreateItemWithParent(#{index})",
                    hresult));
                return null;
            }

            if (shellItemPointer == IntPtr.Zero)
            {
                warnings?.Add($"SHCreateItemWithParent(#{index}) 未返回 IShellItem。");
                return null;
            }

            shellItem = (IShellItem)Marshal.GetObjectForIUnknown(shellItemPointer);

            var displayName = GetDisplayName(
                shellItem,
                ShellConstants.SIGDN_NORMALDISPLAY,
                $"IShellItem.GetDisplayName(NORMALDISPLAY, #{index})",
                warnings);
            var parsingName = GetDisplayName(
                shellItem,
                ShellConstants.SIGDN_DESKTOPABSOLUTEPARSING,
                $"IShellItem.GetDisplayName(DESKTOPABSOLUTEPARSING, #{index})",
                warnings);
            var fileSystemPath = GetDisplayName(
                shellItem,
                ShellConstants.SIGDN_FILESYSPATH,
                $"IShellItem.GetDisplayName(FILESYSPATH, #{index})",
                warnings: null);

            return new IconMetadata(
                string.IsNullOrWhiteSpace(displayName) ? $"项目 #{index}" : displayName,
                NormalizeOptional(parsingName),
                NormalizeOptional(fileSystemPath),
                GetItemIdHex(pidl),
                ClassifyIcon(fileSystemPath, parsingName));
        }
        catch (Exception exception) when (exception is COMException or InvalidCastException)
        {
            warnings?.Add($"读取桌面图标 #{index} 的 Shell 项信息时发生异常：{exception.Message}");
            return null;
        }
        finally
        {
            if (shellItemPointer != IntPtr.Zero)
            {
                Marshal.Release(shellItemPointer);
            }

            ReleaseComObject(shellItem);
        }
    }

    private string ResolvePidlIdentity(IntPtr pidl, int index)
    {
        var warnings = new List<string>();
        var metadata = ReadIconMetadata(pidl, index, warnings);

        if (metadata is null || warnings.Count > 0)
        {
            var detail = warnings.Count > 0 ? warnings[0] : "无法读取 Shell 项信息";
            throw new ShellPositioningException(
                $"移动前无法校验索引 {index} 的图标身份：{detail}；已中止且未写入。",
                writeAttempted: false);
        }

        var icon = new DesktopIcon(
            index,
            metadata.DisplayName,
            metadata.ParsingName,
            metadata.FileSystemPath,
            metadata.ItemId,
            metadata.Kind,
            default,
            PositionAvailable: true);

        return DesktopIconIdentityResolver.Resolve(icon);
    }

    private static string? GetDisplayName(
        IShellItem shellItem,
        uint sigdnName,
        string operation,
        List<string>? warnings)
    {
        var hresult = shellItem.GetDisplayName(sigdnName, out var namePointer);
        if (hresult < 0)
        {
            warnings?.Add(ShellDesktopException.FormatHResultMessage(operation, hresult));
            return null;
        }

        if (namePointer == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUni(namePointer);
        }
        finally
        {
            Marshal.FreeCoTaskMem(namePointer);
        }
    }

    private static string? GetItemIdHex(IntPtr pidl)
    {
        var size = ShellNativeMethods.ILGetSize(pidl);
        if (size == 0 || size > int.MaxValue)
        {
            return null;
        }

        var bytes = new byte[(int)size];
        Marshal.Copy(pidl, bytes, 0, bytes.Length);
        return Convert.ToHexString(bytes);
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static DesktopIconKind ClassifyIcon(string? fileSystemPath, string? parsingName)
    {
        if (!string.IsNullOrWhiteSpace(fileSystemPath))
        {
            var path = fileSystemPath.Trim();

            try
            {
                if (Directory.Exists(path))
                {
                    return DesktopIconKind.Folder;
                }

                var extension = Path.GetExtension(path);
                if (extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)
                    || extension.Equals(".url", StringComparison.OrdinalIgnoreCase))
                {
                    return DesktopIconKind.Shortcut;
                }

                if (File.Exists(path))
                {
                    return DesktopIconKind.File;
                }
            }
            catch (Exception exception) when (exception is ArgumentException
                or IOException
                or NotSupportedException
                or UnauthorizedAccessException)
            {
                // 路径无效或不可访问时继续按 Shell 解析名判断。
            }

            return parsingName?.StartsWith("::", StringComparison.Ordinal) == true
                ? DesktopIconKind.System
                : DesktopIconKind.Unknown;
        }

        return DesktopIconKind.System;
    }

    private static IFolderView2? TryGetFolderView2(
        IntPtr shellViewPointer,
        out string? warning)
    {
        warning = null;
        var folderView2Iid = ShellGuids.IID_IFolderView2;
        var hresult = Marshal.QueryInterface(
            shellViewPointer,
            ref folderView2Iid,
            out var folderView2Pointer);

        if (hresult < 0)
        {
            warning = $"IFolderView2 不可用，无法读取 Folder Flags（HRESULT 0x{unchecked((uint)hresult):X8}）。";
            return null;
        }

        if (folderView2Pointer == IntPtr.Zero)
        {
            warning = "IFolderView2 可用但未返回接口指针。";
            return null;
        }

        try
        {
            return (IFolderView2)Marshal.GetObjectForIUnknown(folderView2Pointer);
        }
        finally
        {
            ReleasePointer(ref folderView2Pointer);
        }
    }

    private static T GetInterfaceFromPointer<T>(IntPtr sourcePointer, Guid iid, string operation)
        where T : class
    {
        if (sourcePointer == IntPtr.Zero)
        {
            throw new ShellDesktopException(operation, ShellConstants.E_POINTER);
        }

        var requestedIid = iid;
        var hresult = Marshal.QueryInterface(sourcePointer, ref requestedIid, out var interfacePointer);
        ThrowIfFailed(hresult, operation);

        if (interfacePointer == IntPtr.Zero)
        {
            throw new ShellDesktopException(operation, ShellConstants.E_POINTER);
        }

        try
        {
            return (T)Marshal.GetObjectForIUnknown(interfacePointer);
        }
        finally
        {
            ReleasePointer(ref interfacePointer);
        }
    }

    private static void ThrowIfFailed(int hresult, string operation)
    {
        if (hresult < 0)
        {
            throw new ShellDesktopException(operation, hresult);
        }
    }

    private static void ReleasePointer(ref IntPtr pointer)
    {
        if (pointer == IntPtr.Zero)
        {
            return;
        }

        Marshal.Release(pointer);
        pointer = IntPtr.Zero;
    }

    private static void ReleaseComObject(object? comObject)
    {
        if (comObject is null || !Marshal.IsComObject(comObject))
        {
            return;
        }

        try
        {
            Marshal.FinalReleaseComObject(comObject);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            // 对象已释放时不再覆盖原始结果。
        }
    }

    private void EnsureNotDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(ShellDesktopViewSession));
        }
    }

    private readonly record struct ViewState(
        uint? ViewMode,
        PixelSize? Spacing,
        PixelSize? DefaultSpacing,
        bool? AutoArrange,
        uint? FolderFlags);

    private sealed record IconMetadata(
        string DisplayName,
        string? ParsingName,
        string? FileSystemPath,
        string? ItemId,
        DesktopIconKind Kind);

    private sealed class ComApartmentScope : IDisposable
    {
        private bool _shouldUninitialize;

        public ComApartmentScope()
        {
            var hresult = ShellNativeMethods.CoInitializeEx(
                IntPtr.Zero,
                ShellConstants.COINIT_APARTMENTTHREADED | ShellConstants.COINIT_DISABLE_OLE1DDE);

            if (hresult >= 0)
            {
                _shouldUninitialize = true;
                return;
            }

            if (hresult == ShellConstants.RPC_E_CHANGED_MODE)
            {
                Warning = "调用线程已使用其他 COM 线程模型初始化（RPC_E_CHANGED_MODE），Shell 扫描可能受限。";
                return;
            }

            ThrowIfFailed(hresult, "初始化 COM");
        }

        public string? Warning { get; }

        public void Dispose()
        {
            if (!_shouldUninitialize)
            {
                return;
            }

            ShellNativeMethods.CoUninitialize();
            _shouldUninitialize = false;
        }
    }
}
