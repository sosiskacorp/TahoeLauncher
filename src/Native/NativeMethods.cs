using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using IOPath = System.IO.Path;
using WpfPath = System.Windows.Shapes.Path;

[assembly: AssemblyTitle("Tahoe Liquid Glass Launcher & Shell for Windows 11")]
[assembly: AssemblyProduct("Tahoe Liquid Glass Launcher")]
[assembly: AssemblyDescription("Native GPU-accelerated Tahoe Liquid Glass Desktop Launcher, TopBar, Dock, Omni-Search & Widgets for Windows 10/11")]
[assembly: AssemblyVersion("26.4.0.0")]
[assembly: AssemblyFileVersion("26.4.0.0")]

namespace MacOSTahoe
{
    public static class NativeMethods
    {
        [DllImport("shcore.dll")]
        public static extern int SetProcessDpiAwareness(int value);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [StructLayout(LayoutKind.Sequential)]
        public struct CURSORINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hCursor;
            public POINT ptScreenPos;
        }

        public const int CURSOR_SHOWING = 0x00000001;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetCursorInfo(ref CURSORINFO pci);

        public static bool IsCursorHidden()
        {
            try
            {
                CURSORINFO ci = new CURSORINFO();
                ci.cbSize = Marshal.SizeOf(typeof(CURSORINFO));
                if (GetCursorInfo(ref ci))
                {
                    return (ci.flags & CURSOR_SHOWING) == 0;
                }
            }
            catch { }
            return false;
        }

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        public delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
            WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        public const uint EVENT_SYSTEM_MOVESIZESTART = 0x000A;
        public const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool AllowSetForegroundWindow(int dwProcessId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll")]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        public static extern void SwitchToThisWindow(IntPtr hWnd, bool fAltTab);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        public const uint GA_ROOT = 2;
        public const uint GA_ROOTOWNER = 3;

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetTokenInformation(IntPtr TokenHandle, int TokenInformationClass, out int TokenInformation, int TokenInformationLength, out int ReturnLength);

        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        public const uint TOKEN_QUERY = 0x0008;
        public const int TokenElevation = 20;

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam,
            StringBuilder lParam, uint flags, uint timeout, out IntPtr result);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam,
            IntPtr lParam, uint flags, uint timeout, out IntPtr result);

        private static readonly uint _selfPid = ResolveSelfPid();

        private static uint ResolveSelfPid()
        {
            try
            {
                using (Process p = Process.GetCurrentProcess())
                {
                    return (uint)p.Id;
                }
            }
            catch { return 0; }
        }

        /// <summary>
        /// Window caption safe against hung threads and cross-process UIPI blocks.
        /// For windows in other processes, Windows GetWindowText reads directly from the
        /// desktop heap without sending WM_GETTEXT, avoiding freezes and UIPI failures.
        /// </summary>
        public static string GetWindowTextSafe(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return "";
            try
            {
                StringBuilder sb = new StringBuilder(512);
                uint pid;
                GetWindowThreadProcessId(hWnd, out pid);
                if (pid != _selfPid)
                {
                    int len = GetWindowText(hWnd, sb, sb.Capacity);
                    return len > 0 ? sb.ToString() : "";
                }
                IntPtr result;
                // SMTO_ABORTIFHUNG (2) | SMTO_BLOCK (1)
                if (SendMessageTimeout(hWnd, 0x000D /* WM_GETTEXT */, (IntPtr)sb.Capacity, sb,
                                       0x0003, 40, out result) != IntPtr.Zero)
                {
                    return sb.ToString();
                }
                return GetWindowText(hWnd, sb, sb.Capacity) > 0 ? sb.ToString() : "";
            }
            catch { return ""; }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        public static string GetClassNameSafe(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return "";
            try
            {
                StringBuilder sb = new StringBuilder(128);
                int len = GetClassName(hWnd, sb, sb.Capacity);
                return len > 0 ? sb.ToString(0, len) : "";
            }
            catch
            {
                return "";
            }
        }

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern IntPtr GetKeyboardLayout(uint idThread);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        /// <summary>
        /// Tag stored in dwExtraInfo of every key the shell injects itself. The low-level keyboard
        /// hook ignores exactly these events, so its own hotkeys cannot loop, while keys injected
        /// by other tools (AutoHotkey, PowerToys, remote desktop, on-screen keyboard) still work.
        /// </summary>
        public static readonly UIntPtr SelfInjected = new UIntPtr(0x5441484FUL); // 'TAHO'

        /// <summary>Injects a key event that the shell's own keyboard hook will recognise and ignore.</summary>
        public static void SelfKey(byte bVk, uint dwFlags)
        {
            try { keybd_event(bVk, 0, dwFlags, SelfInjected); } catch { }
        }

        public const uint KEYEVENTF_KEYUP = 0x0002;

        private static readonly object _procNameLock = new object();
        private static readonly Dictionary<uint, ProcessNameEntry> _procNameCache = new Dictionary<uint, ProcessNameEntry>();

        private class ProcessNameEntry
        {
            public string Name;
            public DateTime Stamp;
        }

        /// <summary>
        /// Process name for a window's pid, cached for a few seconds. Used by the per-second
        /// foreground checks, where opening a Process handle every time would be wasteful and can
        /// throw for protected processes.
        /// </summary>
        public static string GetProcessNameSafe(uint pid)
        {
            if (pid == 0) return "";
            DateTime now = DateTime.UtcNow;

            lock (_procNameLock)
            {
                ProcessNameEntry cached;
                if (_procNameCache.TryGetValue(pid, out cached) && (now - cached.Stamp).TotalSeconds < 30.0)
                {
                    return cached.Name;
                }
            }

            string name = "";
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    name = p.ProcessName;
                }
            }
            catch { }

            lock (_procNameLock)
            {
                if (_procNameCache.Count > 256) _procNameCache.Clear();
                _procNameCache[pid] = new ProcessNameEntry { Name = name, Stamp = now };
            }
            return name;
        }

        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern bool LockWorkStation();

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        public static extern short GetKeyState(int nVirtKey);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, string pvParam, uint fWinIni);

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        public static extern bool SystemParametersInfoRect(uint uiAction, uint uiParam, ref RECT pvParam, uint fWinIni);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll")]
        public static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);

        [DllImport("shell32.dll")]
        public static extern uint SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint flags);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHDefExtractIconW(string pszIconFile, int iIndex, uint uFlags, out IntPtr phiconLarge, out IntPtr phiconSmall, uint nIconSize);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("shell32.dll")]
        public static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList ppv);

        public const uint SHGFI_ICON = 0x000000100;
        public const uint SHGFI_LARGEICON = 0x000000000;
        public const uint SHGFI_SMALLICON = 0x000000001;
        public const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
        public const uint SHGFI_SYSICONINDEX = 0x000004000;
        public const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;

        public const int SHIL_LARGE = 0x0;
        public const int SHIL_SMALL = 0x1;
        public const int SHIL_EXTRALARGE = 0x2;
        public const int SHIL_SYSSMALL = 0x3;
        public const int SHIL_JUMBO = 0x4;

        public const uint ILD_TRANSPARENT = 0x00000001;
        public const uint ILD_IMAGE = 0x00000020;

        public static readonly Guid IID_IImageList = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct IMAGEINFO
        {
            public IntPtr hbmImage;
            public IntPtr hbmMask;
            public int Unused1;
            public int Unused2;
            public RECT rcImage;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct IMAGELISTDRAWPARAMS
        {
            public int cbSize;
            public IntPtr himl;
            public int i;
            public IntPtr hdcDst;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public int xBitmap;
            public int yBitmap;
            public int rgbBk;
            public int rgbFg;
            public int fStyle;
            public int dwRop;
            public int fState;
            public int Frame;
            public int crEffect;
        }

        [ComImport]
        [Guid("46EB5926-582E-4017-9FDF-E8998DAA0950")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IImageList
        {
            [PreserveSig] int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);
            [PreserveSig] int ReplaceIcon(int i, IntPtr hicon, ref int pi);
            [PreserveSig] int SetOverlayImage(int iImage, int iOverlay);
            [PreserveSig] int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
            [PreserveSig] int AddMasked(IntPtr hbmImage, int crMask, ref int pi);
            [PreserveSig] int Draw(ref IMAGELISTDRAWPARAMS pimldp);
            [PreserveSig] int Remove(int i);
            [PreserveSig] int GetIcon(int i, uint flags, out IntPtr picon);
            [PreserveSig] int GetImageInfo(int i, out IMAGEINFO pImageInfo);
            [PreserveSig] int Copy(int iDst, [MarshalAs(UnmanagedType.IUnknown)] object punkSrc, int iSrc, uint uFlags);
            [PreserveSig] int Merge(int i1, [MarshalAs(UnmanagedType.IUnknown)] object punk2, int i2, int dx, int dy, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int Clone(ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetImageRect(int i, out RECT prc);
            [PreserveSig] int GetIconSize(out int cx, out int cy);
            [PreserveSig] int SetIconSize(int cx, int cy);
            [PreserveSig] int GetImageCount(out int pi);
            [PreserveSig] int SetImageCount(uint uNewCount);
            [PreserveSig] int SetBkColor(int clrBk, ref int pclr);
            [PreserveSig] int GetBkColor(ref int pclr);
            [PreserveSig] int BeginDrag(int iTrack, int dxHotspot, int dyHotspot);
            [PreserveSig] int EndDrag();
            [PreserveSig] int DragEnter(IntPtr hwndLock, int x, int y);
            [PreserveSig] int DragLeave(IntPtr hwndLock);
            [PreserveSig] int DragMove(int x, int y);
            [PreserveSig] int SetDragCursorImage([MarshalAs(UnmanagedType.IUnknown)] object punk, int iDrag, int dxHotspot, int dyHotspot);
            [PreserveSig] int DragShowNolock(bool fShow);
            [PreserveSig] int GetDragImage(ref POINT ppt, ref POINT pptHotspot, ref Guid riid, out IntPtr ppv);
            [PreserveSig] int GetItemFlags(int i, out uint dwFlags);
            [PreserveSig] int GetOverlayImage(int iOverlay, out int piIndex);
        }

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        [StructLayout(LayoutKind.Sequential)]
        public struct GUITHREADINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hwndActive;
            public IntPtr hwndFocus;
            public IntPtr hwndCapture;
            public IntPtr hwndMenuOwner;
            public IntPtr hwndMoveSize;
            public IntPtr hwndCaret;
            public RECT rcCaret;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);

        public static string GetFocusedControlClassName(IntPtr foregroundHwnd)
        {
            if (foregroundHwnd == IntPtr.Zero) return "";
            try
            {
                uint pid;
                uint tid = GetWindowThreadProcessId(foregroundHwnd, out pid);
                if (tid == 0) return "";
                GUITHREADINFO gti = new GUITHREADINFO();
                gti.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
                if (!GetGUIThreadInfo(tid, ref gti)) return "";
                if (gti.hwndFocus == IntPtr.Zero) return "";
                return GetClassNameSafe(gti.hwndFocus);
            }
            catch
            {
                return "";
            }
        }

        public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        [StructLayout(LayoutKind.Sequential)]
        public struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public POINT pt;
        }

        [DllImport("user32.dll")]
        public static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool TranslateMessage(ref MSG lpMsg);

        [DllImport("user32.dll")]
        public static extern IntPtr DispatchMessage(ref MSG lpMsg);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        public static extern int GetDeviceCaps(IntPtr hdc, int nIndex);

        [DllImport("powrprof.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

        public const uint MONITOR_DEFAULTTOPRIMARY = 1;
        public const uint MONITOR_DEFAULTTONEAREST = 2;

        /// <summary>Same values as QUERY_USER_NOTIFICATION_STATE in shellapi.h.</summary>
        public enum QUERY_USER_NOTIFICATION_STATE
        {
            QUNS_NOT_PRESENT = 1,
            QUNS_BUSY = 2,
            QUNS_RUNNING_D3D_FULL_SCREEN = 3,
            QUNS_PRESENTATION_MODE = 4,
            QUNS_ACCEPTS_NOTIFICATIONS = 5,
            QUNS_QUIET_TIME = 6,
            QUNS_APP = 7
        }

        [DllImport("shell32.dll")]
        public static extern int SHQueryUserNotificationState(out QUERY_USER_NOTIFICATION_STATE state);

        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        public class ShellLink
        {
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        public interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
            void Resolve(IntPtr hwnd, int fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [DllImport("user32.dll")]
        public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        public static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);

        [DllImport("dwmapi.dll")]
        public static extern int DwmUnregisterThumbnail(IntPtr thumb);

        [DllImport("dwmapi.dll")]
        public static extern int DwmUpdateThumbnailProperties(IntPtr hThumb, ref DWM_THUMBNAIL_PROPERTIES props);

        [DllImport("dwmapi.dll")]
        public static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out PSIZE size);

        public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWCP_ROUND = 2;

        public const uint DWM_TNP_RECTDESTINATION = 0x00000001;
        public const uint DWM_TNP_RECTSOURCE = 0x00000002;
        public const uint DWM_TNP_OPACITY = 0x00000004;
        public const uint DWM_TNP_VISIBLE = 0x00000008;
        public const uint DWM_TNP_SOURCECLIENTAREAONLY = 0x00000010;

        [StructLayout(LayoutKind.Sequential)]
        public struct PSIZE
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DWM_THUMBNAIL_PROPERTIES
        {
            public uint dwFlags;
            public RECT rcDestination;
            public RECT rcSource;
            public byte opacity;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fVisible;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fSourceClientAreaOnly;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);

        public const uint PW_RENDERFULLCONTENT = 0x00000002;

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight,
            IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);

        public const int SRCCOPY = 0x00CC0020;

        public const uint FO_MOVE = 1;
        public const uint FO_COPY = 2;
        public const uint FO_DELETE = 3;
        public const ushort FOF_RENAMEONCOLLISION = 0x0008;
        public const ushort FOF_NOCONFIRMATION = 0x0010;
        public const ushort FOF_ALLOWUNDO = 0x0040;
        public const ushort FOF_NOCONFIRMMKDIR = 0x0200;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCT64
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        private struct SHFILEOPSTRUCT32
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
        private static extern int SHFileOperation64(ref SHFILEOPSTRUCT64 lpFileOp);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
        private static extern int SHFileOperation32(ref SHFILEOPSTRUCT32 lpFileOp);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct APPBARDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uCallbackMessage;
            public uint uEdge;
            public RECT rc;
            public IntPtr lParam;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SHQUERYRBINFO
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct AccentPolicy
        {
            public int AccentState;
            public int AccentFlags;
            public uint GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WindowCompositionAttributeData
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        public const int GWL_STYLE = -16;
        public const int WS_CAPTION = 0x00C00000;
        public const int WS_THICKFRAME = 0x00040000;
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_EX_TRANSPARENT = 0x00000020;

        public const int SW_HIDE = 0;
        public const int SW_SHOWNORMAL = 1;
        public const int SW_SHOW = 5;
        public const int SW_SHOWNOACTIVATE = 4;
        public const int SW_SHOWMINIMIZED = 2;
        public const int SW_MINIMIZE = 6;
        public const int SW_SHOWMINNOACTIVE = 7;
        public const int SW_MAXIMIZE = 3;
        public const int SW_RESTORE = 9;

        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        public static readonly IntPtr HWND_TOP = new IntPtr(0);
        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_FRAMECHANGED = 0x0020;
        public const uint SWP_SHOWWINDOW = 0x0040;

        private static bool _elevChecked;
        private static bool _isSelfElevated;

        public static string GetProcessImagePathSafe(uint pid)
        {
            if (pid == 0) return "";
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return "";
            try
            {
                StringBuilder sb = new StringBuilder(1024);
                uint sz = (uint)sb.Capacity;
                if (QueryFullProcessImageName(h, 0, sb, ref sz))
                {
                    return sb.ToString();
                }
            }
            catch { }
            finally
            {
                try { CloseHandle(h); } catch { }
            }
            return "";
        }

        public static bool IsProcessElevated(uint pid)
        {
            if (pid == 0) return false;
            IntPtr hProc = IntPtr.Zero;
            IntPtr hTok = IntPtr.Zero;
            try
            {
                hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (hProc == IntPtr.Zero)
                {
                    int err = Marshal.GetLastWin32Error();
                    return err == 5 && !IsCurrentProcessElevated();
                }
                if (!OpenProcessToken(hProc, TOKEN_QUERY, out hTok))
                {
                    int err = Marshal.GetLastWin32Error();
                    return err == 5 && !IsCurrentProcessElevated();
                }
                int elev = 0;
                int ret = 0;
                if (GetTokenInformation(hTok, TokenElevation, out elev, sizeof(int), out ret))
                {
                    return elev != 0;
                }
            }
            catch { }
            finally
            {
                if (hTok != IntPtr.Zero)
                {
                    try { CloseHandle(hTok); } catch { }
                }
                if (hProc != IntPtr.Zero)
                {
                    try { CloseHandle(hProc); } catch { }
                }
            }
            return false;
        }

        public static bool IsCurrentProcessElevated()
        {
            if (!_elevChecked)
            {
                uint pid = _selfPid;
                if (pid == 0) pid = ResolveSelfPid();
                _isSelfElevated = (pid != 0) && IsProcessElevated(pid);
                _elevChecked = true;
            }
            return _isSelfElevated;
        }

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IExplorerServiceProvider
        {
            [PreserveSig]
            int QueryService(ref Guid guidService, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppvObject);
        }

        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IExplorerShellBrowser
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
            [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.Interface)] out IExplorerShellView ppshv);
        }

        [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IExplorerShellView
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

        [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface IExplorerShellWindows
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

        public static bool TryShellExecuteViaExplorer(string fileName, string arguments, string workingDirectory)
        {
            if (string.IsNullOrEmpty(fileName)) return false;
            object swObj = null;
            object dispDesktop = null;
            object browserObj = null;
            IExplorerShellView shellView = null;
            object folderViewObj = null;
            object shellApp = null;
            try
            {
                Type swType = Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"));
                if (swType == null) return false;
                swObj = Activator.CreateInstance(swType);
                IExplorerShellWindows sw = swObj as IExplorerShellWindows;
                if (sw == null) return false;

                object empty1 = Type.Missing;
                object empty2 = Type.Missing;
                int hwndDesktop = 0;
                dispDesktop = sw.FindWindowSW(ref empty1, ref empty2, 8 /* SWC_DESKTOP */, out hwndDesktop, 1 /* SWFO_NEEDDISPATCH */);
                if (dispDesktop == null) return false;

                IExplorerServiceProvider sp = dispDesktop as IExplorerServiceProvider;
                if (sp == null) return false;

                Guid sidTopLevel = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
                Guid iidShellBrowser = new Guid("000214E2-0000-0000-C000-000000000046");
                if (sp.QueryService(ref sidTopLevel, ref iidShellBrowser, out browserObj) != 0 || browserObj == null)
                {
                    return false;
                }

                IExplorerShellBrowser sb = browserObj as IExplorerShellBrowser;
                if (sb == null || sb.QueryActiveShellView(out shellView) != 0 || shellView == null)
                {
                    return false;
                }

                Guid iidDispatch = new Guid("00020400-0000-0000-C000-000000000046");
                if (shellView.GetItemObject(0 /* SVGIO_BACKGROUND */, ref iidDispatch, out folderViewObj) != 0 || folderViewObj == null)
                {
                    return false;
                }

                shellApp = folderViewObj.GetType().InvokeMember(
                    "Application", BindingFlags.GetProperty, null, folderViewObj, null);
                if (shellApp == null) return false;

                object[] invokeArgs = new object[]
                {
                    fileName,
                    arguments ?? "",
                    workingDirectory ?? "",
                    "open",
                    1
                };
                shellApp.GetType().InvokeMember(
                    "ShellExecute", BindingFlags.InvokeMethod, null, shellApp, invokeArgs);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (shellApp != null) { try { Marshal.ReleaseComObject(shellApp); } catch { } }
                if (folderViewObj != null) { try { Marshal.ReleaseComObject(folderViewObj); } catch { } }
                if (shellView != null) { try { Marshal.ReleaseComObject(shellView); } catch { } }
                if (browserObj != null) { try { Marshal.ReleaseComObject(browserObj); } catch { } }
                if (dispDesktop != null) { try { Marshal.ReleaseComObject(dispDesktop); } catch { } }
                if (swObj != null) { try { Marshal.ReleaseComObject(swObj); } catch { } }
            }
        }

        public static void ForceForegroundWindow(IntPtr hWnd)
        {
            TryForceForegroundWindow(hWnd);
        }

        public static bool TryForceForegroundWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || !IsWindow(hWnd)) return false;
            // Never resurrect a window the shell deliberately hid (another space, a hidden app).
            if (!IsWindowVisible(hWnd) && !IsIconic(hWnd)) return false;

            if (IsIconic(hWnd))
            {
                ShowWindowAsync(hWnd, SW_RESTORE);
                if (IsIconic(hWnd))
                {
                    IntPtr res;
                    SendMessageTimeout(hWnd, WM_SYSCOMMAND, new IntPtr(0xF120 /* SC_RESTORE */), IntPtr.Zero,
                        0x0002 /* SMTO_ABORTIFHUNG */, 120, out res);
                }
                if (IsIconic(hWnd))
                {
                    SwitchToThisWindow(hWnd, true);
                }
            }

            IntPtr fgWnd = GetForegroundWindow();
            if (fgWnd == hWnd && !IsIconic(hWnd)) return true;

            uint dummyPid = 0;
            uint targetPid = 0;
            uint fgThread = fgWnd != IntPtr.Zero ? GetWindowThreadProcessId(fgWnd, out dummyPid) : 0;
            uint targetThread = GetWindowThreadProcessId(hWnd, out targetPid);
            uint curThread = GetCurrentThreadId();
            bool attachedFg = false;
            bool attachedTarget = false;

            try
            {
                if (fgThread != 0 && fgThread != curThread)
                {
                    attachedFg = AttachThreadInput(curThread, fgThread, true);
                }
                if (targetThread != 0 && targetThread != curThread && targetThread != fgThread)
                {
                    attachedTarget = AttachThreadInput(curThread, targetThread, true);
                }

                BringWindowToTop(hWnd);
                SetForegroundWindow(hWnd);
                if (GetForegroundWindow() != hWnd || IsIconic(hWnd))
                {
                    SwitchToThisWindow(hWnd, true);
                }
            }
            catch { }
            finally
            {
                if (attachedTarget)
                {
                    try { AttachThreadInput(curThread, targetThread, false); } catch { }
                }
                if (attachedFg)
                {
                    try { AttachThreadInput(curThread, fgThread, false); } catch { }
                }
            }

            if (GetForegroundWindow() != hWnd || IsIconic(hWnd))
            {
                try
                {
                    if (IsIconic(hWnd))
                    {
                        ShowWindowAsync(hWnd, SW_RESTORE);
                    }
                    AllowSetForegroundWindow(targetPid != 0 ? (int)targetPid : -1);
                    SelfKey(0x12, 0);
                    SelfKey(0xFF, 0);
                    SelfKey(0xFF, KEYEVENTF_KEYUP);
                    SelfKey(0x12, KEYEVENTF_KEYUP);
                    BringWindowToTop(hWnd);
                    SetForegroundWindow(hWnd);
                    if (GetForegroundWindow() != hWnd || IsIconic(hWnd))
                    {
                        bool wasTopmost = (GetWindowLong(hWnd, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
                        if (!wasTopmost)
                        {
                            SetWindowPos(hWnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
                            SetWindowPos(hWnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
                            SetForegroundWindow(hWnd);
                        }
                        if (IsIconic(hWnd))
                        {
                            SwitchToThisWindow(hWnd, true);
                        }
                    }
                }
                catch { }
            }

            return !IsIconic(hWnd) && GetForegroundWindow() == hWnd;
        }

        public static bool TryMinimizeWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || !IsWindow(hWnd)) return false;
            if (IsIconic(hWnd) || !IsWindowVisible(hWnd)) return true;

            try
            {
                IntPtr res;
                SendMessageTimeout(hWnd, WM_SYSCOMMAND, new IntPtr(SC_MINIMIZE), IntPtr.Zero,
                    0x0002 /* SMTO_ABORTIFHUNG */, 150, out res);
            }
            catch { }
            if (!IsIconic(hWnd) && IsWindowVisible(hWnd))
            {
                try
                {
                    PostMessage(hWnd, WM_SYSCOMMAND, new IntPtr(SC_MINIMIZE), IntPtr.Zero);
                    ShowWindowAsync(hWnd, SW_MINIMIZE);
                }
                catch { }
            }
            return IsIconic(hWnd) || !IsWindowVisible(hWnd);
        }

        public static void ClearKeyboardModifiers()
        {
            try
            {
                SelfKey(0x12, KEYEVENTF_KEYUP); // Alt
                SelfKey(0xA4, KEYEVENTF_KEYUP); // LAlt
                SelfKey(0xA5, KEYEVENTF_KEYUP); // RAlt
                SelfKey(0x5B, KEYEVENTF_KEYUP); // LWin
                SelfKey(0x5C, KEYEVENTF_KEYUP); // RWin
                SelfKey(0x11, KEYEVENTF_KEYUP); // Ctrl
                SelfKey(0x10, KEYEVENTF_KEYUP); // Shift
            }
            catch { }
        }

        /// <summary>Releases only the Alt keys, leaving Ctrl/Shift/Win state alone.</summary>
        public static void ReleaseAltKeys()
        {
            try
            {
                SelfKey(0x12, KEYEVENTF_KEYUP);
                SelfKey(0xA4, KEYEVENTF_KEYUP);
                SelfKey(0xA5, KEYEVENTF_KEYUP);
            }
            catch { }
        }

        public const uint ABM_NEW = 0x00000000;
        public const uint ABM_REMOVE = 0x00000001;
        public const uint ABM_QUERYPOS = 0x00000002;
        public const uint ABM_SETPOS = 0x00000003;
        public const uint ABE_TOP = 1;

        public static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);
        public const uint WM_CLOSE = 0x0010;
        public const uint WM_COMMAND = 0x0111;
        public const uint WM_SYSCOMMAND = 0x0112;
        public const uint WM_INPUTLANGCHANGEREQUEST = 0x0050;
        public const int SC_MINIMIZE = 0xF020;
        public const int SC_MONITORPOWER = 0xF170;

        public static void EnableBlur(Window window, uint tintColor)
        {
            ApplyAccentPolicy(window, 3 /* ACCENT_ENABLE_BLURBEHIND */, 2, tintColor);
        }

        public static void EnableAcrylicBlur(Window window, uint abgrTint)
        {
            ApplyAccentPolicy(window, 4 /* ACCENT_ENABLE_ACRYLICBLURBEHIND */, 2, abgrTint);
        }

        public static void DisableBlur(Window window)
        {
            ApplyAccentPolicy(window, 0 /* ACCENT_DISABLED */, 0, 0);
        }

        private static void ApplyAccentPolicy(Window window, int accentState, int accentFlags, uint tintColor)
        {
            IntPtr ptr = IntPtr.Zero;
            try
            {
                if (window == null) return;
                WindowInteropHelper helper = new WindowInteropHelper(window);
                if (helper.Handle == IntPtr.Zero) return;
                AccentPolicy accent = new AccentPolicy();
                accent.AccentState = accentState;
                accent.AccentFlags = accentFlags;
                accent.GradientColor = tintColor;

                int size = Marshal.SizeOf(accent);
                ptr = Marshal.AllocHGlobal(size);
                Marshal.StructureToPtr(accent, ptr, false);

                WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                data.Attribute = 19; // WCA_ACCENT_POLICY
                data.SizeOfData = size;
                data.Data = ptr;

                SetWindowCompositionAttribute(helper.Handle, ref data);
            }
            catch { }
            finally
            {
                if (ptr != IntPtr.Zero)
                {
                    try { Marshal.FreeHGlobal(ptr); } catch { }
                }
            }
        }

        public static void MakeToolWindow(Window window, bool noActivate)
        {
            try
            {
                WindowInteropHelper helper = new WindowInteropHelper(window);
                if (helper.Handle == IntPtr.Zero) return;
                int exStyle = GetWindowLong(helper.Handle, GWL_EXSTYLE);
                exStyle |= WS_EX_TOOLWINDOW;
                if (noActivate) exStyle |= WS_EX_NOACTIVATE;
                SetWindowLong(helper.Handle, GWL_EXSTYLE, exStyle);
            }
            catch { }
        }

        public static void SendWindowToBottom(Window window)
        {
            try
            {
                WindowInteropHelper helper = new WindowInteropHelper(window);
                if (helper.Handle == IntPtr.Zero) return;
                SetWindowPos(helper.Handle, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
            catch { }
        }

        public static IntPtr GetShellDefView()
        {
            IntPtr progman = FindWindow("Progman", null);
            IntPtr defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (defView != IntPtr.Zero) return defView;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                IntPtr d = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (d != IntPtr.Zero)
                {
                    defView = d;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return defView;
        }

        public static bool AreDesktopIconsVisible()
        {
            IntPtr defView = GetShellDefView();
            if (defView == IntPtr.Zero) return false;
            IntPtr listView = FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
            if (listView == IntPtr.Zero) return false;
            return IsWindowVisible(listView);
        }

        public static void ToggleDesktopIcons()
        {
            IntPtr defView = GetShellDefView();
            if (defView != IntPtr.Zero)
            {
                PostMessage(defView, WM_COMMAND, (IntPtr)0x7402, IntPtr.Zero);
            }
        }

        public static void SetDesktopIconsVisible(bool visible)
        {
            try
            {
                IntPtr defView = GetShellDefView();
                if (defView == IntPtr.Zero) return;
                IntPtr listView = FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
                if (listView == IntPtr.Zero) return;
                bool currentlyVisible = IsWindowVisible(listView);
                if (currentlyVisible != visible)
                {
                    ShowWindow(listView, visible ? SW_SHOW : SW_HIDE);
                }
            }
            catch { }
        }

        public static void HideNativeTaskbars()
        {
            HideNativeTaskbars(false);
        }

        public static void ForceHideNativeTaskbars()
        {
            HideNativeTaskbars(true);
        }

        public static void HideNativeTaskbars(bool force)
        {
            try
            {
                bool fullscreenActive = ShellController.Instance != null && ShellController.Instance.IsFullscreenUiHidden;
                if (!force && !fullscreenActive && ShellController.Instance != null)
                {
                    if (ShellController.Instance.TaskbarTemporarilyShown)
                        return;
                    if (ShellController.Instance.Config != null && !ShellController.Instance.Config.HideWindowsTaskbar)
                        return;
                }

                IntPtr tray = FindWindow("Shell_TrayWnd", null);
                if (tray != IntPtr.Zero && IsWindowVisible(tray))
                {
                    ShowWindow(tray, SW_HIDE);
                }
                IntPtr secTray = IntPtr.Zero;
                while ((secTray = FindWindowEx(IntPtr.Zero, secTray, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
                {
                    if (IsWindowVisible(secTray))
                    {
                        ShowWindow(secTray, SW_HIDE);
                    }
                }
            }
            catch { }
        }

        public static void RestoreNativeTaskbars()
        {
            try
            {
                IntPtr tray = FindWindow("Shell_TrayWnd", null);
                if (tray != IntPtr.Zero)
                {
                    ShowWindow(tray, SW_SHOWNORMAL);
                }
                IntPtr secTray = IntPtr.Zero;
                while ((secTray = FindWindowEx(IntPtr.Zero, secTray, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
                {
                    ShowWindow(secTray, SW_SHOWNORMAL);
                }
            }
            catch { }
        }

        public static bool IsDesktopWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return false;
            try
            {
                string cls = GetClassNameSafe(hWnd);
                return cls == "Progman" || cls == "WorkerW" ||
                       cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd";
            }
            catch { return false; }
        }

        public static bool IsOnPrimaryMonitor(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return false;
            try
            {
                IntPtr primary = MonitorFromPoint(new POINT { X = 0, Y = 0 }, MONITOR_DEFAULTTOPRIMARY);
                IntPtr winMon = MonitorFromWindow(hWnd, MONITOR_DEFAULTTONEAREST);
                return primary != IntPtr.Zero && winMon == primary;
            }
            catch { return true; }
        }

        public static RECT GetPrimaryMonitorRect()
        {
            try
            {
                IntPtr primary = MonitorFromPoint(new POINT { X = 0, Y = 0 }, MONITOR_DEFAULTTOPRIMARY);
                if (primary != IntPtr.Zero)
                {
                    MONITORINFO mi = new MONITORINFO();
                    mi.cbSize = Marshal.SizeOf(mi);
                    if (GetMonitorInfo(primary, ref mi))
                    {
                        return mi.rcMonitor;
                    }
                }
            }
            catch { }
            int w = GetSystemMetrics(0);
            int h = GetSystemMetrics(1);
            if (w <= 0) w = 1920;
            if (h <= 0) h = 1080;
            return new RECT { Left = 0, Top = 0, Right = w, Bottom = h };
        }

        public static void GetPrimaryDpiScale(out double scaleX, out double scaleY)
        {
            scaleX = 1.0;
            scaleY = 1.0;
            IntPtr hdc = IntPtr.Zero;
            try
            {
                hdc = GetDC(IntPtr.Zero);
                if (hdc != IntPtr.Zero)
                {
                    int dpiX = GetDeviceCaps(hdc, 88); // LOGPIXELSX
                    int dpiY = GetDeviceCaps(hdc, 90); // LOGPIXELSY
                    if (dpiX > 0) scaleX = dpiX / 96.0;
                    if (dpiY > 0) scaleY = dpiY / 96.0;
                }
            }
            catch { }
            finally
            {
                if (hdc != IntPtr.Zero)
                {
                    try { ReleaseDC(IntPtr.Zero, hdc); } catch { }
                }
            }
        }

        public static double GetDpiScale(Window window)
        {
            try
            {
                if (window != null)
                {
                    PresentationSource src = PresentationSource.FromVisual(window);
                    if (src != null && src.CompositionTarget != null)
                    {
                        return src.CompositionTarget.TransformToDevice.M11;
                    }
                }
            }
            catch { }
            double sx, sy;
            GetPrimaryDpiScale(out sx, out sy);
            return sx;
        }

        /// <summary>
        /// True when the window covers its whole monitor. Games and borderless media players
        /// routinely hide themselves from the taskbar (WS_EX_TOOLWINDOW) or get a hidden owner
        /// window, so style flags alone cannot tell them apart from tray helpers; their size can.
        /// </summary>
        public static bool CoversWholeMonitor(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || IsDesktopWindow(hWnd)) return false;
            try
            {
                RECT rc;
                if (!GetWindowRect(hWnd, out rc)) return false;
                if (rc.Right - rc.Left < 200 || rc.Bottom - rc.Top < 200) return false;

                IntPtr mon = MonitorFromWindow(hWnd, MONITOR_DEFAULTTONEAREST);
                if (mon == IntPtr.Zero) return false;
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(mi);
                if (!GetMonitorInfo(mon, ref mi)) return false;

                // Allow a small tolerance: DWM can report a 1 px inset on some drivers.
                return rc.Left <= mi.rcMonitor.Left + 2 && rc.Top <= mi.rcMonitor.Top + 2 &&
                       rc.Right >= mi.rcMonitor.Right - 2 && rc.Bottom >= mi.rcMonitor.Bottom - 2;
            }
            catch { return false; }
        }

        /// <summary>
        /// True when the window fills the monitor work area (a maximised window, or a custom
        /// borderless window that was sized to the screen by the app itself, like several
        /// Electron messengers). Used for the "dock hides in fullscreen" rule.
        /// </summary>
        public static bool CoversMonitorWorkArea(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || IsDesktopWindow(hWnd)) return false;
            try
            {
                RECT rc;
                if (!GetWindowRect(hWnd, out rc)) return false;
                if (rc.Right - rc.Left < 200 || rc.Bottom - rc.Top < 200) return false;

                IntPtr mon = MonitorFromWindow(hWnd, MONITOR_DEFAULTTONEAREST);
                if (mon == IntPtr.Zero) return false;
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(mi);
                if (!GetMonitorInfo(mon, ref mi)) return false;

                // The title bar may sit a few pixels above the work area on maximised windows.
                return rc.Left <= mi.rcWork.Left + 8 && rc.Top <= mi.rcWork.Top + 8 &&
                       rc.Right >= mi.rcWork.Right - 8 && rc.Bottom >= mi.rcWork.Bottom - 8;
            }
            catch { return false; }
        }

        public static bool IsNativeTaskbarVisible()
        {
            try
            {
                IntPtr tray = FindWindow("Shell_TrayWnd", null);
                if (tray != IntPtr.Zero && IsWindowVisible(tray))
                {
                    return true;
                }
                IntPtr secTray = IntPtr.Zero;
                while ((secTray = FindWindowEx(IntPtr.Zero, secTray, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
                {
                    if (IsWindowVisible(secTray))
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static void ToggleNativeTaskbar()
        {
            try
            {
                if (IsNativeTaskbarVisible())
                {
                    HideNativeTaskbars(true);
                }
                else
                {
                    RestoreNativeTaskbars();
                }
            }
            catch { }
        }

        public static void OpenNativeTrayOverflow()
        {
            try
            {
                if (ShellController.Instance != null && ShellController.Instance.IsFullscreenUiHidden)
                {
                    return;
                }
                IntPtr tray = FindWindow("Shell_TrayWnd", null);
                if (tray != IntPtr.Zero)
                {
                    ShowWindow(tray, SW_SHOWNORMAL);
                    Thread.Sleep(60);
                    SelfKey(0x5B, 0);
                    SelfKey(0x42, 0);
                    SelfKey(0x42, KEYEVENTF_KEYUP);
                    SelfKey(0x5B, KEYEVENTF_KEYUP);
                    Thread.Sleep(120);
                    SelfKey(0x0D, 0);
                    SelfKey(0x0D, KEYEVENTF_KEYUP);
                }
            }
            catch { }
        }

        public static bool GetTrashItemCount(out long itemCount)
        {
            itemCount = 0;
            try
            {
                SHQUERYRBINFO rbInfo = new SHQUERYRBINFO();
                rbInfo.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
                int hr = SHQueryRecycleBin(null, ref rbInfo);
                if (hr == 0)
                {
                    itemCount = rbInfo.i64NumItems;
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static bool IsTrashNotEmpty()
        {
            long count;
            if (GetTrashItemCount(out count))
            {
                return count > 0;
            }
            return false;
        }

        public static void EmptyRecycleBin()
        {
            EmptyRecycleBinAsync();
        }

        public static void EmptyRecycleBinAsync()
        {
            try
            {
                Thread t = new Thread(delegate()
                {
                    try { SHEmptyRecycleBin(IntPtr.Zero, null, 0); } catch { }
                    try
                    {
                        Application app = Application.Current;
                        if (app != null && app.Dispatcher != null && !app.Dispatcher.HasShutdownStarted)
                        {
                            app.Dispatcher.BeginInvoke(new Action(delegate
                            {
                                if (ShellController.Instance != null)
                                {
                                    ShellController.Instance.RefreshTrashIcon();
                                }
                            }));
                        }
                    }
                    catch { }
                });
                t.IsBackground = true;
                t.SetApartmentState(ApartmentState.STA);
                t.Start();
            }
            catch { }
        }

        public static void TurnOffMonitor()
        {
            try
            {
                PostMessage(HWND_BROADCAST, WM_SYSCOMMAND, new IntPtr(SC_MONITORPOWER), new IntPtr(2));
            }
            catch { }
        }

        public static void TakeRegionScreenshot()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "ms-screenclip:";
                psi.UseShellExecute = true;
                using (Process p = Process.Start(psi)) { }
                return;
            }
            catch { }

            try
            {
                SelfKey(0x5B, 0);
                SelfKey(0x10, 0);
                SelfKey(0x53, 0);
                SelfKey(0x53, KEYEVENTF_KEYUP);
                SelfKey(0x10, KEYEVENTF_KEYUP);
                SelfKey(0x5B, KEYEVENTF_KEYUP);
            }
            catch { }
        }

        public static bool RunHiddenProcess(string fileName, string arguments, int timeoutMs, out string stdout, out int exitCode)
        {
            return RunHiddenProcess(fileName, arguments, timeoutMs, Encoding.UTF8, out stdout, out exitCode);
        }

        public static bool RunHiddenProcess(string fileName, string arguments, int timeoutMs, Encoding outputEncoding, out string stdout, out int exitCode)
        {
            stdout = "";
            exitCode = -1;
            Process p = null;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = outputEncoding ?? Encoding.UTF8,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                p = new Process { StartInfo = psi };
                StringBuilder outBuf = new StringBuilder();
                using (ManualResetEventSlim outDone = new ManualResetEventSlim(false))
                {
                    p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
                    {
                        if (e.Data == null)
                        {
                            try { outDone.Set(); } catch { }
                        }
                        else
                        {
                            lock (outBuf)
                            {
                                if (outBuf.Length > 0) outBuf.AppendLine();
                                outBuf.Append(e.Data);
                            }
                        }
                    };
                    p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.CancelOutputRead(); } catch { }
                        try { p.CancelErrorRead(); } catch { }
                        try { p.Kill(); } catch { }
                        try { p.WaitForExit(200); } catch { }
                        stdout = "";
                        return false;
                    }
                    p.WaitForExit();
                    outDone.Wait(500);
                    exitCode = p.ExitCode;
                }
                lock (outBuf)
                {
                    stdout = outBuf.ToString().Trim();
                }
                return true;
            }
            catch
            {
                stdout = "";
                return false;
            }
            finally
            {
                if (p != null)
                {
                    try { p.Dispose(); } catch { }
                }
            }
        }

        public static string SpaceHiddenStateFilePath
        {
            get
            {
                return IOPath.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "TahoeShell", "space-hidden.txt");
            }
        }

        public static void RestorePersistedSpaceWindows()
        {
            try
            {
                string path = SpaceHiddenStateFilePath;
                if (!File.Exists(path)) return;
                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    string[] parts = lines[i].Split(';');
                    if (parts.Length < 2) continue;
                    long raw;
                    uint pid;
                    if (!long.TryParse(parts[0], out raw) || !uint.TryParse(parts[1], out pid)) continue;
                    IntPtr h = new IntPtr(raw);
                    if (h == IntPtr.Zero || !IsWindow(h)) continue;
                    uint realPid;
                    GetWindowThreadProcessId(h, out realPid);
                    if (realPid != pid) continue;
                    bool iconic = parts.Length > 2 && parts[2] == "1";
                    ShowWindow(h, iconic ? SW_SHOWMINNOACTIVE : SW_SHOWNOACTIVATE);
                }
                File.Delete(path);
            }
            catch { }
        }

        /// <summary>
        /// Sets the primary monitor work area to the full monitor bounds without broadcasting
        /// synchronous WM_SETTINGCHANGE (flags = 0), so fullscreen/borderless games immediately
        /// fill the entire screen instead of being clamped below the hidden 28 px TopBar.
        /// </summary>
        public static void SetFullMonitorWorkAreaNonBlocking()
        {
            try
            {
                RECT fullRect = GetPrimaryMonitorRect();
                if (fullRect.Right <= fullRect.Left || fullRect.Bottom <= fullRect.Top) return;
                RECT curRect = new RECT();
                if (SystemParametersInfoRect(0x0030 /* SPI_GETWORKAREA */, 0, ref curRect, 0))
                {
                    if (curRect.Left == fullRect.Left && curRect.Top == fullRect.Top &&
                        curRect.Right == fullRect.Right && curRect.Bottom == fullRect.Bottom)
                    {
                        return;
                    }
                }
                SystemParametersInfoRect(0x002F /* SPI_SETWORKAREA */, 0, ref fullRect, 0);
            }
            catch { }
        }

        public static void RestoreWorkArea()
        {
            try
            {
                RECT fullRect = GetPrimaryMonitorRect();
                SystemParametersInfoRect(0x002F /* SPI_SETWORKAREA */, 0, ref fullRect, 3);
            }
            catch { }
        }

        private static int RunShellFileOperation(uint func, string[] paths, string destDir, ushort flags)
        {
            if (paths == null || paths.Length == 0) return -1;
            StringBuilder sb = new StringBuilder();
            int validCount = 0;
            for (int i = 0; i < paths.Length; i++)
            {
                string p = paths[i];
                if (string.IsNullOrEmpty(p)) continue;
                if (!File.Exists(p) && !Directory.Exists(p)) continue;
                sb.Append(p).Append('\0');
                validCount++;
            }
            if (validCount == 0) return -1;
            sb.Append('\0');
            string pFrom = sb.ToString();
            string pTo = string.IsNullOrEmpty(destDir) ? null : (destDir + "\0\0");

            if (IntPtr.Size == 8)
            {
                SHFILEOPSTRUCT64 op = new SHFILEOPSTRUCT64();
                op.hwnd = IntPtr.Zero;
                op.wFunc = func;
                op.pFrom = pFrom;
                op.pTo = pTo;
                op.fFlags = flags;
                int rc = SHFileOperation64(ref op);
                return (rc == 0 && !op.fAnyOperationsAborted) ? 0 : (rc != 0 ? rc : -2);
            }
            else
            {
                SHFILEOPSTRUCT32 op = new SHFILEOPSTRUCT32();
                op.hwnd = IntPtr.Zero;
                op.wFunc = func;
                op.pFrom = pFrom;
                op.pTo = pTo;
                op.fFlags = flags;
                int rc = SHFileOperation32(ref op);
                return (rc == 0 && !op.fAnyOperationsAborted) ? 0 : (rc != 0 ? rc : -2);
            }
        }

        public static bool MoveToRecycleBin(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return false;
            return MoveToRecycleBin(new string[] { fullPath });
        }

        public static bool MoveToRecycleBin(string[] paths)
        {
            try
            {
                return RunShellFileOperation(FO_DELETE, paths, null, (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMATION)) == 0;
            }
            catch { return false; }
        }

        public static bool ShellCopyOrMoveFiles(string[] paths, string destDir, bool copy)
        {
            if (string.IsNullOrEmpty(destDir) || !Directory.Exists(destDir)) return false;
            try
            {
                uint func = copy ? FO_COPY : FO_MOVE;
                ushort flags = (ushort)(FOF_ALLOWUNDO | FOF_RENAMEONCOLLISION | FOF_NOCONFIRMMKDIR);
                return RunShellFileOperation(func, paths, destDir, flags) == 0;
            }
            catch { return false; }
        }

        public static void ApplyRoundedCorners(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int pref = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            }
            catch { }
        }

        public static void RestoreAllNativeShell()
        {
            RestorePersistedSpaceWindows();
            SetDesktopIconsVisible(true);
            RestoreNativeTaskbars();
            RestoreWorkArea();
        }
    }

    // =========================================================================
    // PERSISTENT LAUNCHER CONFIGURATION MODEL (config.json)
    // =========================================================================
}
