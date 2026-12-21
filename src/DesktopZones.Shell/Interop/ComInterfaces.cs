using System.Runtime.InteropServices;

namespace DesktopZones.Shell.Interop;

// 以下 COM 接口均按 Windows SDK 头文件中的 vtable 顺序完整声明。
// 未调用的占位方法也必须保留，否则后续方法会落到错误的槽位。

[ComImport]
[Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellWindows
{
    // IDispatch
    [PreserveSig]
    int GetTypeInfoCount(out uint pctinfo);

    [PreserveSig]
    int GetTypeInfo(uint iTInfo, uint lcid, out IntPtr ppTInfo);

    [PreserveSig]
    int GetIDsOfNames(ref Guid riid, IntPtr rgszNames, uint cNames, uint lcid, IntPtr rgDispId);

    [PreserveSig]
    int Invoke(
        int dispIdMember,
        ref Guid riid,
        uint lcid,
        ushort wFlags,
        IntPtr pDispParams,
        IntPtr pVarResult,
        IntPtr pExcepInfo,
        IntPtr puArgErr);

    // IShellWindows
    [PreserveSig]
    int get_Count(out int count);

    [PreserveSig]
    int Item(IntPtr index, out IntPtr folder);

    [PreserveSig]
    int _NewEnum(out IntPtr ppunk);

    [PreserveSig]
    int Register(IntPtr pid, int hwnd, int swClass, out int plCookie);

    [PreserveSig]
    int RegisterPending(int lThreadId, IntPtr pvarloc, IntPtr pvarlocRoot, int swClass, out int plCookie);

    [PreserveSig]
    int Revoke(int lCookie);

    [PreserveSig]
    int OnNavigate(int lCookie, IntPtr pvarLoc);

    [PreserveSig]
    int OnActivated(int lCookie, short fActive);

    [PreserveSig]
    int FindWindowSW(
        IntPtr pvarLoc,
        IntPtr pvarLocRoot,
        int swClass,
        out int phwnd,
        int swfwOptions,
        out IntPtr ppdispOut);

    [PreserveSig]
    int OnCreated(int lCookie, IntPtr punk);

    [PreserveSig]
    int ProcessAttachDetach(short fAttach);
}

[ComImport]
[Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellServiceProvider
{
    [PreserveSig]
    int QueryService(ref Guid guidService, ref Guid riid, out IntPtr ppvObject);
}

[ComImport]
[Guid("000214E2-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellBrowser
{
    // IOleWindow
    [PreserveSig]
    int GetWindow(out IntPtr phwnd);

    [PreserveSig]
    int ContextSensitiveHelp([MarshalAs(UnmanagedType.Bool)] bool fEnterMode);

    // IShellBrowser
    [PreserveSig]
    int InsertMenusSB(IntPtr hmenuShared, IntPtr lpMenuWidths);

    [PreserveSig]
    int SetMenuSB(IntPtr hmenuShared, IntPtr holemenuRes, IntPtr hwndActiveObject);

    [PreserveSig]
    int RemoveMenusSB(IntPtr hmenuShared);

    [PreserveSig]
    int SetStatusTextSB([MarshalAs(UnmanagedType.LPWStr)] string? pszStatusText);

    [PreserveSig]
    int EnableModelessSB([MarshalAs(UnmanagedType.Bool)] bool fEnable);

    [PreserveSig]
    int TranslateAcceleratorSB(IntPtr pmsg, ushort wID);

    [PreserveSig]
    int BrowseObject(IntPtr pidl, uint wFlags);

    [PreserveSig]
    int GetViewStateStream(uint grfMode, out IntPtr ppStrm);

    [PreserveSig]
    int GetControlWindow(uint id, out IntPtr phwnd);

    [PreserveSig]
    int SendControlMsg(uint id, uint uMsg, IntPtr wParam, IntPtr lParam, out IntPtr pret);

    [PreserveSig]
    int QueryActiveShellView(out IntPtr ppshv);

    [PreserveSig]
    int OnViewWindowActive(IntPtr pshv);

    [PreserveSig]
    int SetToolbarItems(IntPtr lpButtons, uint nButtons, uint uFlags);
}

[ComImport]
[Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IFolderView
{
    [PreserveSig]
    int GetCurrentViewMode(out uint viewMode);

    [PreserveSig]
    int SetCurrentViewMode(uint viewMode);

    [PreserveSig]
    int GetFolder(ref Guid riid, out IntPtr ppv);

    [PreserveSig]
    int Item(int iItemIndex, out IntPtr ppidl);

    [PreserveSig]
    int ItemCount(uint uFlags, out int pcItems);

    [PreserveSig]
    int Items(uint uFlags, ref Guid riid, out IntPtr ppv);

    [PreserveSig]
    int GetSelectionMarkedItem(out int piItem);

    [PreserveSig]
    int GetFocusedItem(out int piItem);

    [PreserveSig]
    int GetItemPosition(IntPtr pidl, out NativePoint ppt);

    [PreserveSig]
    int GetSpacing(ref NativePoint ppt);

    [PreserveSig]
    int GetDefaultSpacing(out NativePoint ppt);

    [PreserveSig]
    int GetAutoArrange();

    [PreserveSig]
    int SelectItem(int iItem, uint dwFlags);

    [PreserveSig]
    int SelectAndPositionItems(
        uint cidl,
        [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] apidl,
        [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] NativePoint[]? apt,
        uint dwFlags);
}

// IFolderView2 在 C# 中平铺 IFolderView 的全部方法，确保 GetCurrentFolderFlags 的槽位准确。
[ComImport]
[Guid("1AF3A467-214F-4298-908E-06B03E0B39F9")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IFolderView2
{
    [PreserveSig]
    int GetCurrentViewMode(out uint viewMode);

    [PreserveSig]
    int SetCurrentViewMode(uint viewMode);

    [PreserveSig]
    int GetFolder(ref Guid riid, out IntPtr ppv);

    [PreserveSig]
    int Item(int iItemIndex, out IntPtr ppidl);

    [PreserveSig]
    int ItemCount(uint uFlags, out int pcItems);

    [PreserveSig]
    int Items(uint uFlags, ref Guid riid, out IntPtr ppv);

    [PreserveSig]
    int GetSelectionMarkedItem(out int piItem);

    [PreserveSig]
    int GetFocusedItem(out int piItem);

    [PreserveSig]
    int GetItemPosition(IntPtr pidl, out NativePoint ppt);

    [PreserveSig]
    int GetSpacing(ref NativePoint ppt);

    [PreserveSig]
    int GetDefaultSpacing(out NativePoint ppt);

    [PreserveSig]
    int GetAutoArrange();

    [PreserveSig]
    int SelectItem(int iItem, uint dwFlags);

    [PreserveSig]
    int SelectAndPositionItems(
        uint cidl,
        [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] apidl,
        [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] NativePoint[]? apt,
        uint dwFlags);

    // IFolderView2
    [PreserveSig]
    int SetGroupBy(IntPtr key, [MarshalAs(UnmanagedType.Bool)] bool fAscending);

    [PreserveSig]
    int GetGroupBy(IntPtr key, out int pfAscending);

    [PreserveSig]
    int SetViewProperty(IntPtr pidl, IntPtr propkey, IntPtr propvar);

    [PreserveSig]
    int GetViewProperty(IntPtr pidl, IntPtr propkey, IntPtr ppropvar);

    [PreserveSig]
    int SetTileViewProperties(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszPropList);

    [PreserveSig]
    int SetExtendedTileViewProperties(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszPropList);

    [PreserveSig]
    int SetText(int iType, [MarshalAs(UnmanagedType.LPWStr)] string pwszText);

    [PreserveSig]
    int SetCurrentFolderFlags(uint dwMask, uint dwFlags);

    [PreserveSig]
    int GetCurrentFolderFlags(out uint pdwFlags);
}

[ComImport]
[Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItem
{
    [PreserveSig]
    int BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);

    [PreserveSig]
    int GetParent(out IntPtr ppsi);

    [PreserveSig]
    int GetDisplayName(uint sigdnName, out IntPtr ppszName);

    [PreserveSig]
    int GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);

    [PreserveSig]
    int Compare(IShellItem psi, uint hint, out int piOrder);
}
