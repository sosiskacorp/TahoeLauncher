using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace MacOSTahoe
{
    /// <summary>
    /// Keeps ordinary windows below the menu bar while they are dragged or resized.
    ///
    /// Windows lets a window be dragged until its title bar is off-screen, which puts it above
    /// the menu bar and makes the bar look broken. A foreign window cannot be subclassed from
    /// here, so an out-of-context WinEvent hook watches the start/end of a move and a short
    /// timer pins the top edge to the monitor work area for as long as the drag lasts. The
    /// timer also has a watchdog in case the end event never arrives.
    /// </summary>
    public static class WindowMoveConstraint
    {
        private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(16);
        private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(10);

        private static NativeMethods.WinEventDelegate _proc; // held so the GC keeps the thunk alive
        private static IntPtr _hook = IntPtr.Zero;
        private static DispatcherTimer _timer;
        private static IntPtr _moved;
        private static DateTime _deadline = DateTime.MinValue;
        private static int _lastLeft;
        private static int _lastTop;
        private static int _lastWidth;
        private static int _lastHeight;

        public static void Install(Dispatcher dispatcher)
        {
            if (_hook != IntPtr.Zero || dispatcher == null) return;
            try
            {
                _proc = new NativeMethods.WinEventDelegate(OnWinEvent);
                _timer = new DispatcherTimer(TickInterval, DispatcherPriority.Input, OnTick, dispatcher);
                _timer.Stop();

                _hook = NativeMethods.SetWinEventHook(
                    NativeMethods.EVENT_SYSTEM_MOVESIZESTART,
                    NativeMethods.EVENT_SYSTEM_MOVESIZEEND,
                    IntPtr.Zero,
                    _proc,
                    0,
                    0,
                    NativeMethods.WINEVENT_OUTOFCONTEXT);
            }
            catch
            {
                _hook = IntPtr.Zero;
            }
        }

        public static void Uninstall()
        {
            try
            {
                if (_hook != IntPtr.Zero)
                {
                    NativeMethods.UnhookWinEvent(_hook);
                    _hook = IntPtr.Zero;
                }
                if (_timer != null)
                {
                    _timer.Stop();
                    _timer = null;
                }
            }
            catch { }
            _moved = IntPtr.Zero;
        }

        private static void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd,
            int idObject, int idChild, uint thread, uint time)
        {
            try
            {
                if (idObject != 0 || idChild != 0) return; // only the window itself, not scrollbars

                if (ev == NativeMethods.EVENT_SYSTEM_MOVESIZESTART)
                {
                    _moved = IsEligible(hwnd) ? hwnd : IntPtr.Zero;
                    if (_moved == IntPtr.Zero || _timer == null) return;

                    NativeMethods.RECT rc;
                    if (NativeMethods.GetWindowRect(_moved, out rc))
                    {
                        _lastLeft = rc.Left;
                        _lastTop = rc.Top;
                        _lastWidth = rc.Right - rc.Left;
                        _lastHeight = rc.Bottom - rc.Top;
                    }
                    _deadline = DateTime.UtcNow + IdleTimeout;
                    _timer.Start();
                }
                else if (ev == NativeMethods.EVENT_SYSTEM_MOVESIZEEND)
                {
                    if (hwnd == _moved)
                    {
                        ClampOnce();
                        StopTimer();
                    }
                }
            }
            catch { }
        }

        private static bool IsEligible(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return false;
            if (NativeMethods.IsZoomed(hwnd)) return false; // already filling the work area

            ShellController shell = ShellController.Instance;
            if (shell != null)
            {
                uint pid;
                NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                if (pid == shell.SelfPid) return false; // never fight with our own windows
            }

            // Owned popups move with their owner and must not be fought over.
            if (NativeMethods.GetWindow(hwnd, 4) != IntPtr.Zero) return false;

            int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
            if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0) return false;

            return true;
        }

        private static void OnTick(object sender, EventArgs e)
        {
            IntPtr h = _moved;
            if (h == IntPtr.Zero || !NativeMethods.IsWindow(h) || NativeMethods.IsZoomed(h))
            {
                StopTimer();
                return;
            }

            NativeMethods.RECT rc;
            if (!NativeMethods.GetWindowRect(h, out rc))
            {
                StopTimer();
                return;
            }

            int curW = rc.Right - rc.Left;
            int curH = rc.Bottom - rc.Top;
            bool isTopResize = curH != _lastHeight && rc.Top != _lastTop;
            bool movedNow = rc.Left != _lastLeft || rc.Top != _lastTop || curW != _lastWidth || curH != _lastHeight;
            _lastLeft = rc.Left;
            _lastTop = rc.Top;
            _lastWidth = curW;
            _lastHeight = curH;

            // Keep watching while the window keeps moving or the button stays down: a drag can
            // easily outlast the initial window, and a paused drag must still be constrained.
            bool buttonDown = (NativeMethods.GetAsyncKeyState(0x01) & 0x8000) != 0;
            if (movedNow || buttonDown) _deadline = DateTime.UtcNow + IdleTimeout;

            Clamp(h, rc, isTopResize);

            if (!movedNow && !buttonDown && DateTime.UtcNow > _deadline) StopTimer();
        }

        private static void ClampOnce()
        {
            IntPtr h = _moved;
            if (_moved == IntPtr.Zero || !NativeMethods.IsWindow(h) || NativeMethods.IsZoomed(h)) return;

            NativeMethods.RECT rc;
            if (NativeMethods.GetWindowRect(h, out rc))
            {
                bool isTopResize = (rc.Bottom - rc.Top) != _lastHeight && rc.Top != _lastTop;
                Clamp(h, rc, isTopResize);
            }
        }

        private static void Clamp(IntPtr h, NativeMethods.RECT rc, bool isTopResize)
        {
            ShellController shell = ShellController.Instance;
            if (shell != null && shell.IsFullscreenUiHidden) return;
            if (shell != null && shell.Config != null && !shell.Config.ShowTopBar) return;

            IntPtr mon = NativeMethods.MonitorFromWindow(h, NativeMethods.MONITOR_DEFAULTTONEAREST);
            NativeMethods.MONITORINFO mi = new NativeMethods.MONITORINFO();
            mi.cbSize = Marshal.SizeOf(mi);
            if (mon == IntPtr.Zero || !NativeMethods.GetMonitorInfo(mon, ref mi)) return;

            // Only constrain monitors that actually reserve space at the top (primary monitor TopBar).
            if (mi.rcWork.Top <= mi.rcMonitor.Top) return;

            int minTop = mi.rcWork.Top;
            if (rc.Top >= minTop) return;

            if (isTopResize && rc.Bottom > minTop + 120)
            {
                int w = rc.Right - rc.Left;
                int newH = rc.Bottom - minTop;
                NativeMethods.SetWindowPos(h, IntPtr.Zero, rc.Left, minTop, w, newH,
                    NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
            }
            else
            {
                NativeMethods.SetWindowPos(h, IntPtr.Zero, rc.Left, minTop, 0, 0,
                    NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
            }
        }

        private static void StopTimer()
        {
            if (_timer != null) _timer.Stop();
            _moved = IntPtr.Zero;
            _deadline = DateTime.MinValue;
        }
    }
}
