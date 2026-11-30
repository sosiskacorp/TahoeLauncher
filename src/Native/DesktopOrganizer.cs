using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using IOPath = System.IO.Path;

namespace MacOSTahoe
{
    public class DesktopFileEntry
    {
        public string Name { get; set; }
        public string FullPath { get; set; }
        public string Category { get; set; }
        public long SizeBytes { get; set; }
        public DateTime ModifiedUtc { get; set; }
        public bool IsFolder { get; set; }
        public bool IsSystemItem { get; set; }

        public DesktopFileEntry()
        {
            Name = "";
            FullPath = "";
            Category = "";
        }
    }

    public static class DesktopOrganizer
    {
        // =====================================================================
        // COM INTEROP & SHELL P/INVOKE
        // =====================================================================

        private static readonly Guid CLSID_ShellWindows = new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
        private static readonly Guid SID_STopLevelBrowser = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
        private static readonly Guid IID_IShellBrowser = new Guid("000214E2-0000-0000-C000-000000000046");
        private static readonly Guid IID_IShellFolder = new Guid("000214E6-0000-0000-C000-000000000046");

        private const int SWC_DESKTOP = 8;
        private const int SWFO_NEEDDISPATCH = 1;

        private const uint FWF_AUTOARRANGE = 0x00000001;
        private const uint FWF_SNAPTOGRID = 0x00000004;

        private const uint SVGIO_ALLVIEW = 0x00000002;
        private const uint SVSI_SELECT = 0x00000001;

        private const uint SHGDN_NORMAL = 0x0000;
        private const uint SHGDN_INFOLDER = 0x0001;
        private const uint SHGDN_FORPARSING = 0x8000;

        private const uint SFGAO_STREAM = 0x00400000;
        private const uint SFGAO_FOLDER = 0x20000000;
        private const uint SFGAO_FILESYSTEM = 0x40000000;

        private const int STRRET_BYTES = 272;

        [DllImport("shell32.dll")]
        private static extern void ILFree(IntPtr pidl);

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int StrRetToBuf(IntPtr pstr, IntPtr pidl, StringBuilder pszBuf, uint cchBuf);

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int StrCmpLogicalW(string psz1, string psz2);

        [ComImport]
        [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IServiceProvider
        {
            [PreserveSig]
            int QueryService(ref Guid guidService, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppvObject);
        }

        [ComImport]
        [Guid("000214E2-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellBrowser
        {
            [PreserveSig] int GetWindow(out IntPtr phwnd);
            [PreserveSig] int ContextSensitiveHelp(bool fEnterMode);
            [PreserveSig] int InsertMenusSB(IntPtr hmenuShared, IntPtr lpMenuWidths);
            [PreserveSig] int SetMenuSB(IntPtr hmenuShared, IntPtr holemenuRes, IntPtr hwndActiveObject);
            [PreserveSig] int RemoveMenusSB(IntPtr hmenuShared);
            [PreserveSig] int SetStatusTextSB([MarshalAs(UnmanagedType.LPWStr)] string pszStatusText);
            [PreserveSig] int EnableModelessSB(bool fEnable);
            [PreserveSig] int TranslateAcceleratorSB(IntPtr lpmsg, ushort wID);
            [PreserveSig] int BrowseObject(IntPtr pidl, uint wFlags);
            [PreserveSig] int GetViewStateStream(uint grfMode, out IntPtr ppStrm);
            [PreserveSig] int GetControlWindow(uint id, out IntPtr lphwnd);
            [PreserveSig] int SendControlMsg(uint id, uint uMsg, IntPtr wParam, IntPtr lParam, out IntPtr pret);
            [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.Interface)] out IShellView ppshv);
        }

        [ComImport]
        [Guid("000214E3-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellView
        {
            [PreserveSig] int GetWindow(out IntPtr phwnd);
            [PreserveSig] int ContextSensitiveHelp(bool fEnterMode);
            [PreserveSig] int TranslateAccelerator(IntPtr lpmsg);
            [PreserveSig] int EnableModeless(bool fEnable);
            [PreserveSig] int UIActivate(uint uState);
            [PreserveSig] int Refresh();
            [PreserveSig] int CreateViewWindow(IntPtr psvPrevious, IntPtr pfs, IntPtr psb, IntPtr prcView, out IntPtr phWnd);
            [PreserveSig] int DestroyViewWindow();
            [PreserveSig] int GetCurrentInfo(IntPtr pfs);
            [PreserveSig] int AddPropertySheetPages(uint dwReserved, IntPtr pfn, IntPtr lparam);
            [PreserveSig] int SaveViewState();
            [PreserveSig] int SelectItem(IntPtr pidlItem, uint uFlags);
            [PreserveSig] int GetItemObject(uint uItem, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        }

        [ComImport]
        [Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
        [InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface IShellWindows
        {
            int Count { get; }
            [return: MarshalAs(UnmanagedType.IDispatch)] object Item(object index);
            [return: MarshalAs(UnmanagedType.IUnknown)] object _NewEnum();
            void Register([MarshalAs(UnmanagedType.IDispatch)] object pid, int hwnd, int swClass, out int plCookie);
            void RegisterPending(int lThreadId, ref object pvarloc, ref object pvarlocRoot, int swClass, out int plCookie);
            void Revoke(int lCookie);
            void OnNavigate(int lCookie, ref object pvarloc);
            void OnActivated(int lCookie, bool fActive);
            [return: MarshalAs(UnmanagedType.IDispatch)] object FindWindowSW(ref object pvarloc, ref object pvarlocRoot, int swClass, out int pHWND, int swfwOptions);
        }

        [ComImport]
        [Guid("1af3a467-214f-4298-908e-06b03e0b39f9")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFolderView2
        {
            // IFolderView (14 methods)
            [PreserveSig] int GetCurrentViewMode(out uint pViewMode);
            [PreserveSig] int SetCurrentViewMode(uint ViewMode);
            [PreserveSig] int GetFolder(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
            [PreserveSig] int Item(int iItemIndex, out IntPtr ppidl);
            [PreserveSig] int ItemCount(uint uFlags, out int pcItems);
            [PreserveSig] int Items(uint uFlags, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
            [PreserveSig] int GetSelectionMarkedItem(out int piItem);
            [PreserveSig] int GetFocusedItem(out int piItem);
            [PreserveSig] int GetItemPosition(IntPtr pidl, out NativeMethods.POINT ppt);
            [PreserveSig] int GetSpacing(ref NativeMethods.POINT ppt);
            [PreserveSig] int GetDefaultSpacing(out NativeMethods.POINT ppt);
            [PreserveSig] int GetAutoArrange();
            [PreserveSig] int SelectItem(int iItem, uint dwFlags);
            [PreserveSig] int SelectAndPositionItems(
                uint cidl,
                [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] apidl,
                [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] NativeMethods.POINT[] apt,
                uint dwFlags);

            // IFolderView2 (25 methods)
            [PreserveSig] int SetGroupBy(IntPtr key, [MarshalAs(UnmanagedType.Bool)] bool fAscending);
            [PreserveSig] int GetGroupBy(IntPtr pkey, out int pfAscending);
            [PreserveSig] int SetViewProperty(IntPtr pidl, IntPtr propkey, IntPtr propvar);
            [PreserveSig] int GetViewProperty(IntPtr pidl, IntPtr propkey, IntPtr ppropvar);
            [PreserveSig] int SetTileViewProperties(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszPropList);
            [PreserveSig] int SetExtendedTileViewProperties(IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszPropList);
            [PreserveSig] int SetText(int iType, [MarshalAs(UnmanagedType.LPWStr)] string pwszText);
            [PreserveSig] int SetCurrentFolderFlags(uint dwMask, uint dwFlags);
            [PreserveSig] int GetCurrentFolderFlags(out uint pdwFlags);
            [PreserveSig] int GetSortColumnCount(out int pcColumns);
            [PreserveSig] int SetSortColumns(IntPtr rgSortColumns, int cColumns);
            [PreserveSig] int GetSortColumns(IntPtr rgSortColumns, int cColumns);
            [PreserveSig] int GetItem(int iItem, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
            [PreserveSig] int GetVisibleItem(int iStart, [MarshalAs(UnmanagedType.Bool)] bool fPrevious, out int piItem);
            [PreserveSig] int GetSelectedItem(int iStart, out int piItem);
            [PreserveSig] int GetSelection([MarshalAs(UnmanagedType.Bool)] bool fNoneImpliesFolder, [MarshalAs(UnmanagedType.IUnknown)] out object ppsia);
            [PreserveSig] int GetSelectionState(IntPtr pidl, out uint pdwFlags);
            [PreserveSig] int InvokeVerbOnSelection([MarshalAs(UnmanagedType.LPStr)] string pszVerb);
            [PreserveSig] int SetViewModeAndIconSize(int uViewMode, int iImageSize);
            [PreserveSig] int GetViewModeAndIconSize(out int puViewMode, out int piImageSize);
            [PreserveSig] int SetGroupSubsetCount(uint cVisibleRows);
            [PreserveSig] int GetGroupSubsetCount(out uint pcVisibleRows);
            [PreserveSig] int SetRedraw([MarshalAs(UnmanagedType.Bool)] bool fRedrawOn);
            [PreserveSig] int IsMoveInSameFolder();
            [PreserveSig] int DoRename();
        }

        [ComImport]
        [Guid("000214E6-0000-0000-C000-000000000046")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellFolder
        {
            [PreserveSig] int ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName, ref uint pchEaten, out IntPtr ppidl, ref uint pdwAttributes);
            [PreserveSig] int EnumObjects(IntPtr hwnd, uint grfFlags, out IntPtr ppenumIDList);
            [PreserveSig] int BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
            [PreserveSig] int CreateViewObject(IntPtr hwndOwner, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetAttributesOf(uint cidl, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] apidl, ref uint rgfInOut);
            [PreserveSig] int GetUIObjectOf(IntPtr hwndOwner, uint cidl, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] IntPtr[] apidl, ref Guid riid, ref uint rgfReserved, out IntPtr ppv);
            [PreserveSig] int GetDisplayNameOf(IntPtr pidl, uint uFlags, IntPtr pName);
            [PreserveSig] int SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszName, uint uFlags, out IntPtr ppidlOut);
        }

        // =====================================================================
        // CATEGORY & CLASSIFICATION
        // =====================================================================

        private static readonly HashSet<string> _appExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".msi", ".msix", ".appx", ".appxbundle", ".bat", ".cmd",
            ".ps1", ".vbs", ".wsf", ".scr", ".com", ".jar", ".msc", ".cpl",
            ".gadget", ".appref-ms", ".application", ".url", ".website"
        };

        private static readonly HashSet<string> _imageExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".ico", ".svg",
            ".tif", ".tiff", ".heic", ".heif", ".raw", ".cr2", ".nef", ".arw",
            ".psd", ".ai", ".avif", ".dds", ".tga"
        };

        private static readonly HashSet<string> _docExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".rtf", ".md", ".markdown", ".doc", ".docx", ".odt",
            ".xls", ".xlsx", ".ods", ".csv", ".tsv", ".ppt", ".pptx", ".odp",
            ".pages", ".numbers", ".key", ".epub", ".fb2", ".djvu",
            ".json", ".xml", ".yaml", ".yml", ".ini", ".cfg", ".conf", ".log",
            ".html", ".htm", ".css", ".js", ".ts", ".jsx", ".tsx",
            ".cs", ".cpp", ".c", ".h", ".hpp", ".py", ".java", ".go", ".rs",
            ".sql", ".tex", ".one", ".xps"
        };

        private static readonly HashSet<string> _archiveExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".xz",
            ".zst", ".iso", ".img", ".cab", ".dmg", ".pkg"
        };

        private static readonly HashSet<string> _mediaExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp3", ".wav", ".flac", ".aac", ".ogg", ".opus", ".wma", ".m4a",
            ".aiff", ".alac", ".mid", ".midi",
            ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm", ".m4v",
            ".mpg", ".mpeg", ".3gp", ".m2ts"
        };

        public static string ClassifyKind(string name, string fullPath, bool isFolder, bool isSystem)
        {
            if (isSystem) return "Системные";
            if (!string.IsNullOrEmpty(fullPath) && fullPath.StartsWith("::{", StringComparison.Ordinal))
            {
                return "Системные";
            }
            if (isFolder) return "Папки";

            string pathForExt = !string.IsNullOrEmpty(fullPath) ? fullPath : (name ?? "");
            string ext = "";
            try { ext = IOPath.GetExtension(pathForExt); } catch { ext = ""; }
            if (string.IsNullOrEmpty(ext) && !string.IsNullOrEmpty(name))
            {
                try { ext = IOPath.GetExtension(name); } catch { ext = ""; }
            }
            if (ext == null) ext = "";

            if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase))
            {
                return ClassifyShortcut(fullPath);
            }

            return ClassifyExtension(ext);
        }

        private static string ClassifyShortcut(string lnkPath)
        {
            string target = TryResolveShortcutTarget(lnkPath);
            if (string.IsNullOrEmpty(target))
            {
                return "Приложения";
            }
            try
            {
                if (Directory.Exists(target))
                {
                    return "Папки";
                }
            }
            catch { }

            string targetExt = "";
            try { targetExt = IOPath.GetExtension(target); } catch { targetExt = ""; }
            if (string.IsNullOrEmpty(targetExt)) return "Приложения";

            string cat = ClassifyExtension(targetExt);
            return cat == "Прочее" ? "Приложения" : cat;
        }

        private static string ClassifyExtension(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return "Прочее";
            if (_appExts.Contains(ext)) return "Приложения";
            if (_imageExts.Contains(ext)) return "Изображения";
            if (string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase)) return "PDF";
            if (_docExts.Contains(ext)) return "Документы";
            if (_archiveExts.Contains(ext)) return "Архивы";
            if (_mediaExts.Contains(ext)) return "Медиа";
            return "Прочее";
        }

        private static string TryResolveShortcutTarget(string lnkPath)
        {
            if (string.IsNullOrEmpty(lnkPath) || !File.Exists(lnkPath)) return "";
            NativeMethods.ShellLink link = null;
            try
            {
                link = new NativeMethods.ShellLink();
                IPersistFile pf = link as IPersistFile;
                if (pf == null) return "";
                pf.Load(lnkPath, 0);
                NativeMethods.IShellLinkW sl = link as NativeMethods.IShellLinkW;
                if (sl == null) return "";
                StringBuilder sb = new StringBuilder(520);
                sl.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                return sb.ToString();
            }
            catch
            {
                return "";
            }
            finally
            {
                if (link != null)
                {
                    try { Marshal.ReleaseComObject(link); } catch { }
                }
            }
        }

        private static int GetKindRank(string category)
        {
            if (category == "Системные") return 0;
            if (category == "Папки") return 1;
            if (category == "Приложения") return 2;
            if (category == "Изображения") return 3;
            if (category == "Документы") return 4;
            if (category == "PDF") return 5;
            if (category == "Архивы") return 6;
            if (category == "Медиа") return 7;
            return 8;
        }

        public static int CompareNamesLogical(string a, string b)
        {
            return StrCmpLogicalW(a ?? "", b ?? "");
        }

        // =====================================================================
        // DESKTOP SHELL VIEW HELPERS
        // =====================================================================

        private sealed class DesktopViewSession : IDisposable
        {
            public object SwObj;
            public object DispDesktop;
            public object BrowserObj;
            public IShellView ShellView;
            public IFolderView2 FolderView;
            public object FolderObj;
            public IShellFolder ShellFolder;
            public IntPtr DefViewHwnd;
            public IntPtr ListViewHwnd;

            public void Dispose()
            {
                if (FolderObj != null) { try { Marshal.ReleaseComObject(FolderObj); } catch { } FolderObj = null; }
                ShellFolder = null;
                FolderView = null;
                if (ShellView != null) { try { Marshal.ReleaseComObject(ShellView); } catch { } ShellView = null; }
                if (BrowserObj != null) { try { Marshal.ReleaseComObject(BrowserObj); } catch { } BrowserObj = null; }
                if (DispDesktop != null) { try { Marshal.ReleaseComObject(DispDesktop); } catch { } DispDesktop = null; }
                if (SwObj != null) { try { Marshal.ReleaseComObject(SwObj); } catch { } SwObj = null; }
            }
        }

        private static DesktopViewSession OpenDesktopViewSession()
        {
            DesktopViewSession s = new DesktopViewSession();
            try
            {
                Type swType = Type.GetTypeFromCLSID(CLSID_ShellWindows);
                if (swType == null) { s.Dispose(); return null; }
                s.SwObj = Activator.CreateInstance(swType);
                IShellWindows sw = s.SwObj as IShellWindows;
                if (sw == null) { s.Dispose(); return null; }

                object empty1 = Type.Missing;
                object empty2 = Type.Missing;
                int hwndDesktop = 0;
                s.DispDesktop = sw.FindWindowSW(ref empty1, ref empty2, SWC_DESKTOP, out hwndDesktop, SWFO_NEEDDISPATCH);
                IServiceProvider sp = s.DispDesktop as IServiceProvider;
                if (sp == null) { s.Dispose(); return null; }

                Guid sid = SID_STopLevelBrowser;
                Guid iidSb = IID_IShellBrowser;
                if (sp.QueryService(ref sid, ref iidSb, out s.BrowserObj) != 0 || s.BrowserObj == null)
                {
                    s.Dispose();
                    return null;
                }

                IShellBrowser sb = s.BrowserObj as IShellBrowser;
                if (sb == null || sb.QueryActiveShellView(out s.ShellView) != 0 || s.ShellView == null)
                {
                    s.Dispose();
                    return null;
                }

                s.FolderView = s.ShellView as IFolderView2;
                if (s.FolderView == null)
                {
                    s.Dispose();
                    return null;
                }

                Guid iidSf = IID_IShellFolder;
                if (s.FolderView.GetFolder(ref iidSf, out s.FolderObj) != 0 || s.FolderObj == null)
                {
                    s.Dispose();
                    return null;
                }

                s.ShellFolder = s.FolderObj as IShellFolder;
                if (s.ShellFolder == null)
                {
                    s.Dispose();
                    return null;
                }

                try
                {
                    s.ShellView.GetWindow(out s.DefViewHwnd);
                    if (s.DefViewHwnd != IntPtr.Zero)
                    {
                        s.ListViewHwnd = NativeMethods.FindWindowEx(s.DefViewHwnd, IntPtr.Zero, "SysListView32", null);
                    }
                }
                catch { }

                return s;
            }
            catch
            {
                s.Dispose();
                return null;
            }
        }

        private static string GetShellItemName(IShellFolder shellFolder, IntPtr pidl, uint uFlags, IntPtr pStrRet)
        {
            if (shellFolder == null || pidl == IntPtr.Zero || pStrRet == IntPtr.Zero) return "";
            for (int offset = 0; offset < STRRET_BYTES; offset += 8)
            {
                Marshal.WriteInt64(pStrRet, offset, 0L);
            }
            int hr = shellFolder.GetDisplayNameOf(pidl, uFlags, pStrRet);
            if (hr != 0) return "";
            StringBuilder sb = new StringBuilder(520);
            int hrBuf = StrRetToBuf(pStrRet, pidl, sb, (uint)sb.Capacity);
            return hrBuf == 0 ? sb.ToString() : "";
        }

        private sealed class DesktopIconWorkItem
        {
            public IntPtr Pidl;
            public DesktopFileEntry Entry;
            public NativeMethods.POINT CurrentPos;
            public int VisualOrderIndex;
        }

        private sealed class DesktopGridGeometry
        {
            public int WorkLeft;
            public int WorkTop;
            public int WorkRight;
            public int WorkBottom;
            public int CellW;
            public int CellH;
            public int Cols;
            public int RowsPerCol;
        }

        private static DesktopGridGeometry ComputeDesktopGridGeometry(DesktopViewSession session)
        {
            NativeMethods.RECT mon = NativeMethods.GetPrimaryMonitorRect();
            double dpiX, dpiY;
            NativeMethods.GetPrimaryDpiScale(out dpiX, out dpiY);
            if (dpiX <= 0.0) dpiX = 1.0;
            if (dpiY <= 0.0) dpiY = 1.0;

            NativeMethods.RECT lvRect = new NativeMethods.RECT();
            if (session.ListViewHwnd != IntPtr.Zero)
            {
                NativeMethods.GetWindowRect(session.ListViewHwnd, out lvRect);
            }

            NativeMethods.POINT sp = new NativeMethods.POINT();
            if (session.FolderView.GetSpacing(ref sp) != 0 || sp.X <= 0 || sp.Y <= 0)
            {
                NativeMethods.POINT defSp;
                if (session.FolderView.GetDefaultSpacing(out defSp) == 0 && defSp.X > 0 && defSp.Y > 0)
                {
                    sp = defSp;
                }
            }

            int cellW = Math.Max(84, sp.X);
            int cellH = Math.Max(96, sp.Y);

            int padX = (int)Math.Round(14.0 * dpiX);
            int topSafe = (int)Math.Round(36.0 * dpiY);
            int botSafe = (int)Math.Round(92.0 * dpiY);

            int workLeft = (mon.Left - lvRect.Left) + padX;
            int workTop = (mon.Top - lvRect.Top) + topSafe;
            int workRight = (mon.Right - lvRect.Left) - padX;
            int workBottom = (mon.Bottom - lvRect.Top) - botSafe;

            int workW = Math.Max(cellW, workRight - workLeft);
            int workH = Math.Max(cellH, workBottom - workTop);

            DesktopGridGeometry g = new DesktopGridGeometry();
            g.WorkLeft = workLeft;
            g.WorkTop = workTop;
            g.WorkRight = workRight;
            g.WorkBottom = workBottom;
            g.CellW = cellW;
            g.CellH = cellH;
            g.Cols = Math.Max(1, workW / cellW);
            g.RowsPerCol = Math.Max(1, workH / cellH);
            return g;
        }

        private static NativeMethods.POINT CellToPoint(DesktopGridGeometry g, int col, int row, bool rightToLeft)
        {
            int wrappedCol = col % g.Cols;
            int page = col / g.Cols;
            int x = rightToLeft
                ? (g.WorkRight - (wrappedCol + 1) * g.CellW)
                : (g.WorkLeft + wrappedCol * g.CellW);
            int y = g.WorkTop + row * g.CellH;

            if (page > 0)
            {
                int offset = (page % 4) * 8;
                x += rightToLeft ? -offset : offset;
                y += offset;
            }

            NativeMethods.POINT pt;
            pt.X = x;
            pt.Y = y;
            return pt;
        }

        private static List<DesktopIconWorkItem> CollectDesktopViewItems(DesktopViewSession session, List<IntPtr> ownedPidls)
        {
            List<DesktopIconWorkItem> list = new List<DesktopIconWorkItem>();
            int count = 0;
            if (session.FolderView.ItemCount(SVGIO_ALLVIEW, out count) != 0 || count <= 0)
            {
                return list;
            }

            IntPtr pStrRet = Marshal.AllocCoTaskMem(STRRET_BYTES);
            try
            {
                IntPtr[] onePidl = new IntPtr[1];
                for (int i = 0; i < count; i++)
                {
                    IntPtr pidl;
                    if (session.FolderView.Item(i, out pidl) != 0 || pidl == IntPtr.Zero) continue;
                    ownedPidls.Add(pidl);

                    string parsingName = GetShellItemName(session.ShellFolder, pidl, SHGDN_FORPARSING, pStrRet);
                    string displayName = GetShellItemName(session.ShellFolder, pidl, SHGDN_INFOLDER, pStrRet);
                    if (string.IsNullOrEmpty(displayName))
                    {
                        displayName = GetShellItemName(session.ShellFolder, pidl, SHGDN_NORMAL, pStrRet);
                    }
                    if (string.IsNullOrEmpty(displayName) && !string.IsNullOrEmpty(parsingName))
                    {
                        try { displayName = IOPath.GetFileName(parsingName); } catch { }
                    }

                    uint attrs = SFGAO_FOLDER | SFGAO_FILESYSTEM | SFGAO_STREAM;
                    onePidl[0] = pidl;
                    session.ShellFolder.GetAttributesOf(1, onePidl, ref attrs);

                    bool isVirtual = string.IsNullOrEmpty(parsingName) || parsingName.StartsWith("::{", StringComparison.Ordinal);
                    bool isSystem = isVirtual || ((attrs & SFGAO_FILESYSTEM) == 0);
                    bool isFolder = !isVirtual && ((attrs & SFGAO_FOLDER) != 0) && ((attrs & SFGAO_STREAM) == 0);

                    long sizeBytes = 0;
                    DateTime modifiedUtc = DateTime.MinValue;
                    if (!isVirtual)
                    {
                        try
                        {
                            if (Directory.Exists(parsingName))
                            {
                                isFolder = true;
                                DirectoryInfo di = new DirectoryInfo(parsingName);
                                modifiedUtc = di.LastWriteTimeUtc;
                            }
                            else if (File.Exists(parsingName))
                            {
                                isFolder = false;
                                FileInfo fi = new FileInfo(parsingName);
                                sizeBytes = fi.Length;
                                modifiedUtc = fi.LastWriteTimeUtc;
                            }
                        }
                        catch { }
                    }

                    DesktopFileEntry entry = new DesktopFileEntry();
                    entry.Name = displayName ?? "";
                    entry.FullPath = parsingName ?? "";
                    entry.IsFolder = isFolder;
                    entry.IsSystemItem = isSystem;
                    entry.SizeBytes = sizeBytes;
                    entry.ModifiedUtc = modifiedUtc;
                    entry.Category = ClassifyKind(entry.Name, entry.FullPath, entry.IsFolder, entry.IsSystemItem);

                    NativeMethods.POINT pos;
                    if (session.FolderView.GetItemPosition(pidl, out pos) != 0)
                    {
                        pos.X = 0;
                        pos.Y = 0;
                    }

                    DesktopIconWorkItem workItem = new DesktopIconWorkItem();
                    workItem.Pidl = pidl;
                    workItem.Entry = entry;
                    workItem.CurrentPos = pos;
                    workItem.VisualOrderIndex = i;
                    list.Add(workItem);
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(pStrRet);
            }
            return list;
        }

        private static void ClearAutoArrangeAndGridSnap(IFolderView2 fv2)
        {
            try
            {
                uint flags = 0;
                fv2.GetCurrentFolderFlags(out flags);
                uint clearMask = FWF_AUTOARRANGE | FWF_SNAPTOGRID;
                if ((flags & clearMask) != 0 || fv2.GetAutoArrange() == 0)
                {
                    fv2.SetCurrentFolderFlags(clearMask, 0);
                }
            }
            catch { }
        }

        private static void FreePidls(List<IntPtr> pidls)
        {
            if (pidls == null) return;
            for (int i = 0; i < pidls.Count; i++)
            {
                if (pidls[i] != IntPtr.Zero)
                {
                    try { ILFree(pidls[i]); } catch { }
                }
            }
            pidls.Clear();
        }

        // =====================================================================
        // PUBLIC DESKTOP ICON SORTING, CLEANUP & SELECTION
        // =====================================================================

        public static void SortDesktopIcons(string sortMode, bool rightToLeft, bool ascending)
        {
            string mode = string.IsNullOrEmpty(sortMode) ? "Kind" : sortMode.Trim();
            List<IntPtr> ownedPidls = new List<IntPtr>();
            DesktopViewSession session = OpenDesktopViewSession();
            if (session == null) return;

            try
            {
                ClearAutoArrangeAndGridSnap(session.FolderView);

                List<DesktopIconWorkItem> items = CollectDesktopViewItems(session, ownedPidls);
                if (items.Count == 0) return;

                items.Sort(delegate(DesktopIconWorkItem a, DesktopIconWorkItem b)
                {
                    int cmp = CompareEntries(a.Entry, b.Entry, mode, ascending);
                    if (cmp != 0) return cmp;
                    return a.VisualOrderIndex.CompareTo(b.VisualOrderIndex);
                });

                DesktopGridGeometry g = ComputeDesktopGridGeometry(session);
                IntPtr[] pidls = new IntPtr[items.Count];
                NativeMethods.POINT[] pts = new NativeMethods.POINT[items.Count];

                for (int i = 0; i < items.Count; i++)
                {
                    int col = i / g.RowsPerCol;
                    int row = i % g.RowsPerCol;
                    pidls[i] = items[i].Pidl;
                    pts[i] = CellToPoint(g, col, row, rightToLeft);
                }

                session.FolderView.SelectAndPositionItems((uint)items.Count, pidls, pts, 0);
            }
            catch { }
            finally
            {
                FreePidls(ownedPidls);
                session.Dispose();
            }
        }

        private static int CompareEntries(DesktopFileEntry a, DesktopFileEntry b, string mode, bool ascending)
        {
            int cmp = 0;
            if (string.Equals(mode, "Name", StringComparison.OrdinalIgnoreCase))
            {
                cmp = StrCmpLogicalW(a.Name ?? "", b.Name ?? "");
                if (!ascending) cmp = -cmp;
                return cmp;
            }
            if (string.Equals(mode, "DateModified", StringComparison.OrdinalIgnoreCase))
            {
                cmp = b.ModifiedUtc.CompareTo(a.ModifiedUtc);
                if (!ascending) cmp = -cmp;
                if (cmp != 0) return cmp;
                return StrCmpLogicalW(a.Name ?? "", b.Name ?? "");
            }
            if (string.Equals(mode, "Size", StringComparison.OrdinalIgnoreCase))
            {
                cmp = b.SizeBytes.CompareTo(a.SizeBytes);
                if (!ascending) cmp = -cmp;
                if (cmp != 0) return cmp;
                return StrCmpLogicalW(a.Name ?? "", b.Name ?? "");
            }

            // Default: "Kind" (Системные -> Папки -> Приложения -> rest)
            int rankA = GetKindRank(a.Category);
            int rankB = GetKindRank(b.Category);
            cmp = rankA.CompareTo(rankB);
            if (!ascending) cmp = -cmp;
            if (cmp != 0) return cmp;

            int nameCmp = StrCmpLogicalW(a.Name ?? "", b.Name ?? "");
            return ascending ? nameCmp : -nameCmp;
        }

        public static void CleanUpDesktopGrid(bool rightToLeft)
        {
            List<IntPtr> ownedPidls = new List<IntPtr>();
            DesktopViewSession session = OpenDesktopViewSession();
            if (session == null) return;

            try
            {
                ClearAutoArrangeAndGridSnap(session.FolderView);

                List<DesktopIconWorkItem> items = CollectDesktopViewItems(session, ownedPidls);
                if (items.Count == 0) return;

                DesktopGridGeometry g = ComputeDesktopGridGeometry(session);

                items.Sort(delegate(DesktopIconWorkItem a, DesktopIconWorkItem b)
                {
                    int colCmp = rightToLeft
                        ? b.CurrentPos.X.CompareTo(a.CurrentPos.X)
                        : a.CurrentPos.X.CompareTo(b.CurrentPos.X);
                    if (colCmp != 0) return colCmp;
                    int rowCmp = a.CurrentPos.Y.CompareTo(b.CurrentPos.Y);
                    if (rowCmp != 0) return rowCmp;
                    return a.VisualOrderIndex.CompareTo(b.VisualOrderIndex);
                });

                bool[,] occupied = new bool[g.Cols, g.RowsPerCol];
                IntPtr[] pidls = new IntPtr[items.Count];
                NativeMethods.POINT[] pts = new NativeMethods.POINT[items.Count];
                int overflowIdx = 0;

                for (int i = 0; i < items.Count; i++)
                {
                    DesktopIconWorkItem item = items[i];
                    int targetCol;
                    if (rightToLeft)
                    {
                        double rawCol = (double)(g.WorkRight - g.CellW - item.CurrentPos.X) / g.CellW;
                        targetCol = (int)Math.Round(rawCol);
                    }
                    else
                    {
                        double rawCol = (double)(item.CurrentPos.X - g.WorkLeft) / g.CellW;
                        targetCol = (int)Math.Round(rawCol);
                    }
                    if (targetCol < 0) targetCol = 0;
                    if (targetCol >= g.Cols) targetCol = g.Cols - 1;

                    int targetRow = (int)Math.Round((double)(item.CurrentPos.Y - g.WorkTop) / g.CellH);
                    if (targetRow < 0) targetRow = 0;
                    if (targetRow >= g.RowsPerCol) targetRow = g.RowsPerCol - 1;

                    int bestCol = -1;
                    int bestRow = -1;
                    if (!occupied[targetCol, targetRow])
                    {
                        bestCol = targetCol;
                        bestRow = targetRow;
                    }
                    else
                    {
                        int bestDist = int.MaxValue;
                        for (int c = 0; c < g.Cols; c++)
                        {
                            for (int r = 0; r < g.RowsPerCol; r++)
                            {
                                if (occupied[c, r]) continue;
                                int dc = c - targetCol;
                                int dr = r - targetRow;
                                int dist = dc * dc + dr * dr;
                                if (dist < bestDist)
                                {
                                    bestDist = dist;
                                    bestCol = c;
                                    bestRow = r;
                                }
                            }
                        }
                    }

                    pidls[i] = item.Pidl;
                    if (bestCol >= 0 && bestRow >= 0)
                    {
                        occupied[bestCol, bestRow] = true;
                        pts[i] = CellToPoint(g, bestCol, bestRow, rightToLeft);
                    }
                    else
                    {
                        int totalCap = g.Cols * g.RowsPerCol;
                        int linearIdx = totalCap + overflowIdx;
                        overflowIdx++;
                        pts[i] = CellToPoint(g, linearIdx / g.RowsPerCol, linearIdx % g.RowsPerCol, rightToLeft);
                    }
                }

                session.FolderView.SelectAndPositionItems((uint)items.Count, pidls, pts, 0);
            }
            catch { }
            finally
            {
                FreePidls(ownedPidls);
                session.Dispose();
            }
        }

        public static string GetSelectedDesktopFilePath()
        {
            DesktopViewSession session = OpenDesktopViewSession();
            if (session == null) return "";

            IntPtr pidl = IntPtr.Zero;
            IntPtr pStrRet = IntPtr.Zero;
            try
            {
                int idx = -1;
                bool verifiedSelected = false;

                if (session.FolderView.GetSelectedItem(-1, out idx) == 0 && idx >= 0)
                {
                    if (session.FolderView.Item(idx, out pidl) == 0 && pidl != IntPtr.Zero)
                    {
                        verifiedSelected = true;
                    }
                }

                if (!verifiedSelected)
                {
                    if (pidl != IntPtr.Zero) { ILFree(pidl); pidl = IntPtr.Zero; }
                    int focIdx = -1;
                    if (session.FolderView.GetFocusedItem(out focIdx) == 0 && focIdx >= 0)
                    {
                        if (session.FolderView.Item(focIdx, out pidl) == 0 && pidl != IntPtr.Zero)
                        {
                            uint selState = 0;
                            if (session.FolderView.GetSelectionState(pidl, out selState) == 0 && (selState & SVSI_SELECT) != 0)
                            {
                                verifiedSelected = true;
                            }
                        }
                    }
                }

                if (!verifiedSelected)
                {
                    if (pidl != IntPtr.Zero) { ILFree(pidl); pidl = IntPtr.Zero; }
                    int markIdx = -1;
                    if (session.FolderView.GetSelectionMarkedItem(out markIdx) == 0 && markIdx >= 0)
                    {
                        if (session.FolderView.Item(markIdx, out pidl) == 0 && pidl != IntPtr.Zero)
                        {
                            uint selState = 0;
                            if (session.FolderView.GetSelectionState(pidl, out selState) == 0 && (selState & SVSI_SELECT) != 0)
                            {
                                verifiedSelected = true;
                            }
                        }
                    }
                }

                if (!verifiedSelected || pidl == IntPtr.Zero) return "";

                pStrRet = Marshal.AllocCoTaskMem(STRRET_BYTES);
                string parsing = GetShellItemName(session.ShellFolder, pidl, SHGDN_FORPARSING, pStrRet);
                if (string.IsNullOrEmpty(parsing) || parsing.StartsWith("::{", StringComparison.Ordinal))
                {
                    return "";
                }
                if (File.Exists(parsing) || Directory.Exists(parsing))
                {
                    return parsing;
                }
                return "";
            }
            catch
            {
                return "";
            }
            finally
            {
                if (pStrRet != IntPtr.Zero) Marshal.FreeCoTaskMem(pStrRet);
                if (pidl != IntPtr.Zero) { try { ILFree(pidl); } catch { } }
                session.Dispose();
            }
        }

        // =====================================================================
        // FILESYSTEM DESKTOP ENUMERATION & WATCHERS
        // =====================================================================

        public static List<DesktopFileEntry> GetDesktopEntries()
        {
            List<DesktopFileEntry> result = new List<DesktopFileEntry>();
            List<string> roots = GetDesktopDirectoryPaths();
            HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int r = 0; r < roots.Count; r++)
            {
                string dir = roots[r];
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;

                try
                {
                    string[] subDirs = Directory.GetDirectories(dir);
                    for (int i = 0; i < subDirs.Length; i++)
                    {
                        TryAddDesktopDirectory(subDirs[i], seenPaths, result);
                    }
                }
                catch { }

                try
                {
                    string[] files = Directory.GetFiles(dir);
                    for (int i = 0; i < files.Length; i++)
                    {
                        TryAddDesktopFile(files[i], seenPaths, result);
                    }
                }
                catch { }
            }

            result.Sort(delegate(DesktopFileEntry a, DesktopFileEntry b)
            {
                return StrCmpLogicalW(a.Name ?? "", b.Name ?? "");
            });
            return result;
        }

        private static List<string> GetDesktopDirectoryPaths()
        {
            List<string> dirs = new List<string>(2);
            HashSet<string> dedup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (!string.IsNullOrEmpty(userDesktop) && dedup.Add(userDesktop))
                {
                    dirs.Add(userDesktop);
                }
            }
            catch { }
            try
            {
                string commonDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
                if (!string.IsNullOrEmpty(commonDesktop) && dedup.Add(commonDesktop))
                {
                    dirs.Add(commonDesktop);
                }
            }
            catch { }
            return dirs;
        }

        private static bool ShouldSkipAttributes(FileAttributes attrs)
        {
            return ((attrs & FileAttributes.Hidden) != 0) && ((attrs & FileAttributes.System) != 0);
        }

        private static void TryAddDesktopDirectory(string fullPath, HashSet<string> seenPaths, List<DesktopFileEntry> result)
        {
            try
            {
                if (string.IsNullOrEmpty(fullPath) || !seenPaths.Add(fullPath)) return;
                DirectoryInfo di = new DirectoryInfo(fullPath);
                if (!di.Exists) return;
                if (ShouldSkipAttributes(di.Attributes)) return;

                DesktopFileEntry entry = new DesktopFileEntry();
                entry.Name = di.Name;
                entry.FullPath = di.FullName;
                entry.IsFolder = true;
                entry.IsSystemItem = false;
                entry.SizeBytes = 0L;
                entry.ModifiedUtc = di.LastWriteTimeUtc;
                entry.Category = ClassifyKind(entry.Name, entry.FullPath, true, false);
                result.Add(entry);
            }
            catch { }
        }

        private static void TryAddDesktopFile(string fullPath, HashSet<string> seenPaths, List<DesktopFileEntry> result)
        {
            try
            {
                if (string.IsNullOrEmpty(fullPath) || !seenPaths.Add(fullPath)) return;
                FileInfo fi = new FileInfo(fullPath);
                if (!fi.Exists) return;

                string name = fi.Name ?? "";
                if (string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "thumbs.db", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
                if (ShouldSkipAttributes(fi.Attributes)) return;

                DesktopFileEntry entry = new DesktopFileEntry();
                entry.Name = name;
                entry.FullPath = fi.FullName;
                entry.IsFolder = false;
                entry.IsSystemItem = false;
                entry.SizeBytes = fi.Length;
                entry.ModifiedUtc = fi.LastWriteTimeUtc;
                entry.Category = ClassifyKind(entry.Name, entry.FullPath, false, false);
                result.Add(entry);
            }
            catch { }
        }

        private static readonly object _watcherLock = new object();
        private static readonly List<FileSystemWatcher> _watchers = new List<FileSystemWatcher>();
        private static readonly List<Action> _watcherCallbacks = new List<Action>();
        private static DispatcherTimer _debounceTimer;
        private static Dispatcher _watcherDispatcher;

        public static void AddDesktopWatcherListener(Action onChanged)
        {
            if (onChanged == null) return;

            Dispatcher disp = Application.Current != null ? Application.Current.Dispatcher : Dispatcher.CurrentDispatcher;
            if (disp == null || disp.HasShutdownStarted) return;

            lock (_watcherLock)
            {
                if (!_watcherCallbacks.Contains(onChanged))
                {
                    _watcherCallbacks.Add(onChanged);
                }

                if (_watchers.Count == 0 || _debounceTimer == null)
                {
                    StartWatchersLocked(disp);
                }
            }
        }

        public static void RemoveDesktopWatcherListener(Action onChanged)
        {
            if (onChanged == null) return;
            bool shouldStop = false;
            lock (_watcherLock)
            {
                _watcherCallbacks.Remove(onChanged);
                if (_watcherCallbacks.Count == 0)
                {
                    shouldStop = true;
                }
            }
            if (shouldStop)
            {
                StopDesktopWatchers();
            }
        }

        public static int GetWatcherListenerCount()
        {
            lock (_watcherLock)
            {
                return _watcherCallbacks.Count;
            }
        }

        public static void StartDesktopWatchers(Action onChanged)
        {
            AddDesktopWatcherListener(onChanged);
        }

        private static void StartWatchersLocked(Dispatcher disp)
        {
            _watcherDispatcher = disp;
            if (_debounceTimer == null)
            {
                _debounceTimer = new DispatcherTimer(DispatcherPriority.Background, disp);
                _debounceTimer.Interval = TimeSpan.FromMilliseconds(700);
                _debounceTimer.Tick += OnWatcherDebounceTick;
            }

            if (_watchers.Count > 0) return;

            List<string> roots = GetDesktopDirectoryPaths();
            for (int i = 0; i < roots.Count; i++)
            {
                string dir = roots[i];
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                try
                {
                    FileSystemWatcher fsw = new FileSystemWatcher(dir);
                    fsw.IncludeSubdirectories = false;
                    fsw.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size;
                    fsw.Created += OnDesktopFsChanged;
                    fsw.Deleted += OnDesktopFsChanged;
                    fsw.Changed += OnDesktopFsChanged;
                    fsw.Renamed += OnDesktopFsRenamed;
                    fsw.EnableRaisingEvents = true;
                    _watchers.Add(fsw);
                }
                catch { }
            }
        }

        public static void StopDesktopWatchers()
        {
            lock (_watcherLock)
            {
                _watcherCallbacks.Clear();
                _watcherDispatcher = null;
                if (_debounceTimer != null)
                {
                    try
                    {
                        _debounceTimer.Stop();
                        _debounceTimer.Tick -= OnWatcherDebounceTick;
                    }
                    catch { }
                    _debounceTimer = null;
                }
                for (int i = 0; i < _watchers.Count; i++)
                {
                    try
                    {
                        _watchers[i].EnableRaisingEvents = false;
                        _watchers[i].Dispose();
                    }
                    catch { }
                }
                _watchers.Clear();
            }
        }

        private static void OnWatcherDebounceTick(object sender, EventArgs e)
        {
            List<Action> cbs = null;
            lock (_watcherLock)
            {
                if (_debounceTimer != null) _debounceTimer.Stop();
                if (_watcherCallbacks.Count > 0)
                {
                    cbs = new List<Action>(_watcherCallbacks);
                }
            }
            if (cbs != null)
            {
                for (int i = 0; i < cbs.Count; i++)
                {
                    try { cbs[i](); } catch { }
                }
            }
        }

        private static void OnDesktopFsChanged(object sender, FileSystemEventArgs e)
        {
            if (e != null && string.Equals(e.Name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) return;
            ScheduleWatcherRefresh();
        }

        private static void OnDesktopFsRenamed(object sender, RenamedEventArgs e)
        {
            if (e != null &&
                string.Equals(e.Name, "desktop.ini", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.OldName, "desktop.ini", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            ScheduleWatcherRefresh();
        }

        private static void ScheduleWatcherRefresh()
        {
            Dispatcher disp;
            lock (_watcherLock)
            {
                disp = _watcherDispatcher;
            }
            if (disp == null || disp.HasShutdownStarted) return;
            try
            {
                disp.BeginInvoke(new Action(delegate
                {
                    lock (_watcherLock)
                    {
                        if (_debounceTimer != null)
                        {
                            _debounceTimer.Stop();
                            _debounceTimer.Start();
                        }
                    }
                }));
            }
            catch { }
        }
    }
}
