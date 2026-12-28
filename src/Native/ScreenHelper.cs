using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;

namespace MacOSTahoe
{
    public sealed class ScreenInfo
    {
        public IntPtr HMonitor;
        public bool IsPrimary;
        public NativeMethods.RECT BoundsPx;
        public NativeMethods.RECT WorkAreaPx;
        public double DpiScaleX;
        public double DpiScaleY;
        public Rect BoundsDip;
        public Rect WorkAreaDip;
    }

    public static class ScreenHelper
    {
        private const int MDT_EFFECTIVE_DPI = 0;

        private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref NativeMethods.RECT lprcMonitor, IntPtr dwData);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        public static List<ScreenInfo> GetAllMonitors()
        {
            List<ScreenInfo> list = new List<ScreenInfo>();
            double primaryDpiX, primaryDpiY;
            NativeMethods.GetPrimaryDpiScale(out primaryDpiX, out primaryDpiY);
            if (primaryDpiX <= 0.1) primaryDpiX = 1.0;
            if (primaryDpiY <= 0.1) primaryDpiY = 1.0;

            MonitorEnumProc cb = delegate(IntPtr hMon, IntPtr hdc, ref NativeMethods.RECT rc, IntPtr data)
            {
                ScreenInfo info = BuildScreenInfo(hMon, primaryDpiX, primaryDpiY);
                if (info != null) list.Add(info);
                return true;
            };

            try
            {
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, cb, IntPtr.Zero);
            }
            catch { }
            GC.KeepAlive(cb);

            if (list.Count == 0)
            {
                list.Add(CreateFallbackPrimary(primaryDpiX, primaryDpiY));
            }
            return list;
        }

        public static ScreenInfo GetPrimaryMonitor()
        {
            double primaryDpiX, primaryDpiY;
            NativeMethods.GetPrimaryDpiScale(out primaryDpiX, out primaryDpiY);
            if (primaryDpiX <= 0.1) primaryDpiX = 1.0;
            if (primaryDpiY <= 0.1) primaryDpiY = 1.0;

            IntPtr hMon = NativeMethods.MonitorFromPoint(new NativeMethods.POINT { X = 0, Y = 0 }, NativeMethods.MONITOR_DEFAULTTOPRIMARY);
            ScreenInfo info = BuildScreenInfo(hMon, primaryDpiX, primaryDpiY);
            return info != null ? info : CreateFallbackPrimary(primaryDpiX, primaryDpiY);
        }

        public static List<ScreenInfo> GetSecondaryMonitors()
        {
            List<ScreenInfo> all = GetAllMonitors();
            List<ScreenInfo> sec = new List<ScreenInfo>();
            for (int i = 0; i < all.Count; i++)
            {
                if (!all[i].IsPrimary) sec.Add(all[i]);
            }
            return sec;
        }

        public static ScreenInfo GetMonitorFromPoint(int px, int py)
        {
            double primaryDpiX, primaryDpiY;
            NativeMethods.GetPrimaryDpiScale(out primaryDpiX, out primaryDpiY);
            if (primaryDpiX <= 0.1) primaryDpiX = 1.0;
            if (primaryDpiY <= 0.1) primaryDpiY = 1.0;

            IntPtr hMon = NativeMethods.MonitorFromPoint(new NativeMethods.POINT { X = px, Y = py }, NativeMethods.MONITOR_DEFAULTTONEAREST);
            ScreenInfo info = BuildScreenInfo(hMon, primaryDpiX, primaryDpiY);
            return info != null ? info : GetPrimaryMonitor();
        }

        public static ScreenInfo GetMonitorFromCursor()
        {
            NativeMethods.POINT pt;
            if (NativeMethods.GetCursorPos(out pt))
            {
                return GetMonitorFromPoint(pt.X, pt.Y);
            }
            return GetPrimaryMonitor();
        }

        public static ScreenInfo GetMonitorFromWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return GetPrimaryMonitor();
            double primaryDpiX, primaryDpiY;
            NativeMethods.GetPrimaryDpiScale(out primaryDpiX, out primaryDpiY);
            if (primaryDpiX <= 0.1) primaryDpiX = 1.0;
            if (primaryDpiY <= 0.1) primaryDpiY = 1.0;

            IntPtr hMon = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
            ScreenInfo info = BuildScreenInfo(hMon, primaryDpiX, primaryDpiY);
            return info != null ? info : GetPrimaryMonitor();
        }

        public static ScreenInfo GetMonitorFromDipRect(Rect dipRect)
        {
            if (dipRect.IsEmpty) return GetActiveMonitor();
            double primaryDpiX, primaryDpiY;
            NativeMethods.GetPrimaryDpiScale(out primaryDpiX, out primaryDpiY);
            if (primaryDpiX <= 0.1) primaryDpiX = 1.0;
            if (primaryDpiY <= 0.1) primaryDpiY = 1.0;

            int cx = (int)Math.Round((dipRect.Left + dipRect.Width / 2.0) * primaryDpiX);
            int cy = (int)Math.Round((dipRect.Top + dipRect.Height / 2.0) * primaryDpiY);
            return GetMonitorFromPoint(cx, cy);
        }

        public static ScreenInfo GetActiveMonitor()
        {
            return GetMonitorFromCursor();
        }

        public static bool IsMonitorCoveredByFullscreen(IntPtr hMonitor)
        {
            if (hMonitor == IntPtr.Zero) return false;
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero || !NativeMethods.IsWindowVisible(fg) || NativeMethods.IsIconic(fg)) return false;

            IntPtr fgMon = NativeMethods.MonitorFromWindow(fg, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (fgMon != hMonitor) return false;

            uint fgPid = 0;
            NativeMethods.GetWindowThreadProcessId(fg, out fgPid);
            if (ShellController.Instance != null && fgPid == ShellController.Instance.SelfPid) return false;
            if (ShellController.IsShellOverlayProcess(fgPid)) return false;

            string cls = NativeMethods.GetClassNameSafe(fg);
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd")
                return false;

            NativeMethods.MONITORINFO mi = new NativeMethods.MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFO));
            if (!NativeMethods.GetMonitorInfo(hMonitor, ref mi)) return false;

            NativeMethods.RECT r;
            if (!NativeMethods.GetWindowRect(fg, out r)) return false;
            return r.Left <= mi.rcMonitor.Left + 2 &&
                   r.Top <= mi.rcMonitor.Top + 2 &&
                   r.Right >= mi.rcMonitor.Right - 2 &&
                   r.Bottom >= mi.rcMonitor.Bottom - 2;
        }

        private static ScreenInfo BuildScreenInfo(IntPtr hMon, double primaryDpiX, double primaryDpiY)
        {
            if (hMon == IntPtr.Zero) return null;
            NativeMethods.MONITORINFO mi = new NativeMethods.MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFO));
            if (!NativeMethods.GetMonitorInfo(hMon, ref mi)) return null;

            double monDpiX = primaryDpiX;
            double monDpiY = primaryDpiY;
            try
            {
                uint dx, dy;
                if (GetDpiForMonitor(hMon, MDT_EFFECTIVE_DPI, out dx, out dy) == 0 && dx >= 72 && dy >= 72)
                {
                    monDpiX = dx / 96.0;
                    monDpiY = dy / 96.0;
                }
            }
            catch { }

            ScreenInfo info = new ScreenInfo();
            info.HMonitor = hMon;
            info.IsPrimary = (mi.dwFlags & 1 /* MONITORINFOF_PRIMARY */) != 0;
            info.BoundsPx = mi.rcMonitor;
            info.WorkAreaPx = mi.rcWork;
            info.DpiScaleX = monDpiX;
            info.DpiScaleY = monDpiY;
            info.BoundsDip = new Rect(
                mi.rcMonitor.Left / primaryDpiX,
                mi.rcMonitor.Top / primaryDpiY,
                Math.Max(1.0, (mi.rcMonitor.Right - mi.rcMonitor.Left) / primaryDpiX),
                Math.Max(1.0, (mi.rcMonitor.Bottom - mi.rcMonitor.Top) / primaryDpiY));
            info.WorkAreaDip = new Rect(
                mi.rcWork.Left / primaryDpiX,
                mi.rcWork.Top / primaryDpiY,
                Math.Max(1.0, (mi.rcWork.Right - mi.rcWork.Left) / primaryDpiX),
                Math.Max(1.0, (mi.rcWork.Bottom - mi.rcWork.Top) / primaryDpiY));
            return info;
        }

        private static ScreenInfo CreateFallbackPrimary(double primaryDpiX, double primaryDpiY)
        {
            double w = SystemParameters.PrimaryScreenWidth;
            double h = SystemParameters.PrimaryScreenHeight;
            Rect wa = SystemParameters.WorkArea;
            return new ScreenInfo
            {
                HMonitor = IntPtr.Zero,
                IsPrimary = true,
                BoundsPx = new NativeMethods.RECT { Left = 0, Top = 0, Right = (int)Math.Round(w * primaryDpiX), Bottom = (int)Math.Round(h * primaryDpiY) },
                WorkAreaPx = new NativeMethods.RECT { Left = (int)Math.Round(wa.Left * primaryDpiX), Top = (int)Math.Round(wa.Top * primaryDpiY), Right = (int)Math.Round(wa.Right * primaryDpiX), Bottom = (int)Math.Round(wa.Bottom * primaryDpiY) },
                DpiScaleX = primaryDpiX,
                DpiScaleY = primaryDpiY,
                BoundsDip = new Rect(0, 0, w, h),
                WorkAreaDip = wa
            };
        }
    }
}
