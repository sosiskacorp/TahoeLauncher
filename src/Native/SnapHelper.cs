using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace MacOSTahoe
{
    public static class SnapHelper
    {
        private static readonly object _tileLock = new object();
        private static readonly Dictionary<IntPtr, NativeMethods.RECT> _preTileBounds = new Dictionary<IntPtr, NativeMethods.RECT>();
        private static IntPtr ResolveTargetWindow(IntPtr targetHwnd)
        {
            if (targetHwnd != IntPtr.Zero && NativeMethods.IsWindow(targetHwnd)) return targetHwnd;
            if (ShellController.Instance != null)
            {
                IntPtr last = ShellController.Instance.LastExternalForegroundHwnd;
                if (last != IntPtr.Zero && NativeMethods.IsWindow(last)) return last;
            }
            return IntPtr.Zero;
        }

        private static void SendWinKeyChord(byte secondVk)
        {
            try
            {
                NativeMethods.SelfKey(0x5B, 0);
                NativeMethods.SelfKey(secondVk, 0);
                Thread.Sleep(40);
            }
            finally
            {
                NativeMethods.SelfKey(secondVk, NativeMethods.KEYEVENTF_KEYUP);
                NativeMethods.SelfKey(0x5B, NativeMethods.KEYEVENTF_KEYUP);
            }
        }

        private static void RevealWindowSafely(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || ShellController.Instance == null) return;
            try
            {
                Application app = Application.Current;
                if (app != null && app.Dispatcher != null && !app.Dispatcher.CheckAccess())
                {
                    if (!app.Dispatcher.HasShutdownStarted)
                    {
                        app.Dispatcher.Invoke(new Action(delegate
                        {
                            if (ShellController.Instance != null)
                            {
                                ShellController.Instance.RevealWindowForActivation(hwnd);
                            }
                        }));
                    }
                    return;
                }
                ShellController.Instance.RevealWindowForActivation(hwnd);
            }
            catch { }
        }

        // Trigger Windows 11 native Snap Layouts menu on target or foreground window
        public static void TriggerSnapLayouts(IntPtr targetHwnd = default(IntPtr))
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                IntPtr hwnd = ResolveTargetWindow(targetHwnd);
                if (hwnd != IntPtr.Zero)
                {
                    RevealWindowSafely(hwnd);
                    NativeMethods.ForceForegroundWindow(hwnd);
                    Thread.Sleep(100);
                }
                SendWinKeyChord(0x5A); // Win + Z
            });
        }

        // Snap target window to left half (triggers Windows native Snap Assist on the right)
        public static void SnapLeft(IntPtr targetHwnd = default(IntPtr))
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                IntPtr hwnd = ResolveTargetWindow(targetHwnd);
                if (hwnd != IntPtr.Zero)
                {
                    RevealWindowSafely(hwnd);
                    NativeMethods.ForceForegroundWindow(hwnd);
                    Thread.Sleep(100);
                }
                SendWinKeyChord(0x25); // Win + Left
            });
        }

        // Snap target window to right half (triggers Windows native Snap Assist on the left)
        public static void SnapRight(IntPtr targetHwnd = default(IntPtr))
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                IntPtr hwnd = ResolveTargetWindow(targetHwnd);
                if (hwnd != IntPtr.Zero)
                {
                    RevealWindowSafely(hwnd);
                    NativeMethods.ForceForegroundWindow(hwnd);
                    Thread.Sleep(100);
                }
                SendWinKeyChord(0x27); // Win + Right
            });
        }

        public static NativeMethods.RECT GetPrimaryWorkAreaPixels()
        {
            try
            {
                IntPtr primary = NativeMethods.MonitorFromPoint(
                    new NativeMethods.POINT { X = 0, Y = 0 },
                    NativeMethods.MONITOR_DEFAULTTOPRIMARY);
                if (primary != IntPtr.Zero)
                {
                    NativeMethods.MONITORINFO mi = new NativeMethods.MONITORINFO();
                    mi.cbSize = Marshal.SizeOf(mi);
                    if (NativeMethods.GetMonitorInfo(primary, ref mi))
                    {
                        return mi.rcWork;
                    }
                }
            }
            catch { }
            return NativeMethods.GetPrimaryMonitorRect();
        }

        // Snap two windows side by side 50/50 using physical work-area pixels
        public static void SnapTwoWindows(IntPtr leftHwnd, IntPtr rightHwnd)
        {
            try
            {
                NativeMethods.RECT work = GetPrimaryWorkAreaPixels();
                int totalW = Math.Max(400, work.Right - work.Left);
                int halfW = totalW / 2;
                int h = Math.Max(200, work.Bottom - work.Top);
                int top = work.Top;
                int leftX = work.Left;
                int rightX = leftX + halfW;

                if (leftHwnd != IntPtr.Zero && NativeMethods.IsWindow(leftHwnd))
                {
                    if (ShellController.Instance != null) ShellController.Instance.RevealWindowForActivation(leftHwnd);
                    if (NativeMethods.IsIconic(leftHwnd) || NativeMethods.IsZoomed(leftHwnd))
                        NativeMethods.ShowWindow(leftHwnd, NativeMethods.SW_RESTORE);
                    NativeMethods.MoveWindow(leftHwnd, leftX, top, halfW, h, true);
                    NativeMethods.ForceForegroundWindow(leftHwnd);
                }
                if (rightHwnd != IntPtr.Zero && NativeMethods.IsWindow(rightHwnd))
                {
                    if (ShellController.Instance != null) ShellController.Instance.RevealWindowForActivation(rightHwnd);
                    if (NativeMethods.IsIconic(rightHwnd) || NativeMethods.IsZoomed(rightHwnd))
                        NativeMethods.ShowWindow(rightHwnd, NativeMethods.SW_RESTORE);
                    NativeMethods.MoveWindow(rightHwnd, rightX, top, totalW - halfW, h, true);
                    NativeMethods.ForceForegroundWindow(rightHwnd);
                }
            }
            catch { }
        }

        // macOS Sequoia / Tahoe window tiling presets using physical primary work area
        public static void TileWindow(IntPtr targetHwnd, string preset)
        {
            try
            {
                Application app = Application.Current;
                Dispatcher disp = app != null ? app.Dispatcher : null;
                if (disp != null && !disp.HasShutdownStarted && !disp.CheckAccess())
                {
                    disp.BeginInvoke(new Action(delegate
                    {
                        TileWindowCore(targetHwnd, preset);
                    }));
                    return;
                }
                TileWindowCore(targetHwnd, preset);
            }
            catch { }
        }

        private static void TileWindowCore(IntPtr targetHwnd, string preset)
        {
            try
            {
                IntPtr hwnd = ResolveTargetWindow(targetHwnd);
                if (hwnd == IntPtr.Zero || NativeMethods.IsDesktopWindow(hwnd)) return;

                string p = string.IsNullOrEmpty(preset) ? "fill" : preset.Trim().ToLowerInvariant();

                if (ShellController.Instance != null)
                {
                    ShellController.Instance.RevealWindowForActivation(hwnd);
                }

                bool isIconic = NativeMethods.IsIconic(hwnd);
                bool isZoomed = NativeMethods.IsZoomed(hwnd);

                if (p != "restore")
                {
                    lock (_tileLock)
                    {
                        if (_preTileBounds.Count > 128)
                        {
                            List<IntPtr> dead = new List<IntPtr>();
                            foreach (KeyValuePair<IntPtr, NativeMethods.RECT> kv in _preTileBounds)
                            {
                                if (!NativeMethods.IsWindow(kv.Key)) dead.Add(kv.Key);
                            }
                            for (int i = 0; i < dead.Count; i++) _preTileBounds.Remove(dead[i]);
                        }
                        if (!_preTileBounds.ContainsKey(hwnd) && !isIconic && !isZoomed)
                        {
                            NativeMethods.RECT origRect;
                            if (NativeMethods.GetWindowRect(hwnd, out origRect) &&
                                origRect.Right > origRect.Left &&
                                origRect.Bottom > origRect.Top &&
                                origRect.Left > -20000)
                            {
                                _preTileBounds[hwnd] = origRect;
                            }
                        }
                    }
                }

                if (isIconic || isZoomed)
                {
                    NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
                }

                NativeMethods.RECT work = GetPrimaryWorkAreaPixels();
                int workW = Math.Max(400, work.Right - work.Left);
                int workH = Math.Max(200, work.Bottom - work.Top);
                int halfW = workW / 2;
                int halfH = workH / 2;

                int tx = work.Left;
                int ty = work.Top;
                int tw = workW;
                int th = workH;

                if (p == "left")
                {
                    tx = work.Left;
                    ty = work.Top;
                    tw = halfW;
                    th = workH;
                }
                else if (p == "right")
                {
                    tx = work.Left + halfW;
                    ty = work.Top;
                    tw = workW - halfW;
                    th = workH;
                }
                else if (p == "top")
                {
                    tx = work.Left;
                    ty = work.Top;
                    tw = workW;
                    th = halfH;
                }
                else if (p == "bottom")
                {
                    tx = work.Left;
                    ty = work.Top + halfH;
                    tw = workW;
                    th = workH - halfH;
                }
                else if (p == "top-left")
                {
                    tx = work.Left;
                    ty = work.Top;
                    tw = halfW;
                    th = halfH;
                }
                else if (p == "top-right")
                {
                    tx = work.Left + halfW;
                    ty = work.Top;
                    tw = workW - halfW;
                    th = halfH;
                }
                else if (p == "bottom-left")
                {
                    tx = work.Left;
                    ty = work.Top + halfH;
                    tw = halfW;
                    th = workH - halfH;
                }
                else if (p == "bottom-right")
                {
                    tx = work.Left + halfW;
                    ty = work.Top + halfH;
                    tw = workW - halfW;
                    th = workH - halfH;
                }
                else if (p == "center")
                {
                    tw = Math.Min(workW, Math.Max(640, (int)Math.Round(workW * 0.74)));
                    th = Math.Min(workH, Math.Max(420, (int)Math.Round(workH * 0.80)));
                    tx = work.Left + (workW - tw) / 2;
                    ty = work.Top + (workH - th) / 2;
                }
                else if (p == "fill")
                {
                    tx = work.Left;
                    ty = work.Top;
                    tw = workW;
                    th = workH;
                }
                else if (p == "restore")
                {
                    NativeMethods.RECT orig;
                    bool hasOrig = false;
                    lock (_tileLock)
                    {
                        if (_preTileBounds.TryGetValue(hwnd, out orig))
                        {
                            _preTileBounds.Remove(hwnd);
                            hasOrig = true;
                        }
                    }
                    if (hasOrig && orig.Right > orig.Left && orig.Bottom > orig.Top)
                    {
                        tx = orig.Left;
                        ty = orig.Top;
                        tw = orig.Right - orig.Left;
                        th = orig.Bottom - orig.Top;
                    }
                    else
                    {
                        tw = Math.Min(workW, Math.Max(640, (int)Math.Round(workW * 0.72)));
                        th = Math.Min(workH, Math.Max(420, (int)Math.Round(workH * 0.78)));
                        tx = work.Left + (workW - tw) / 2;
                        ty = work.Top + (workH - th) / 2;
                    }
                }
                else
                {
                    return;
                }

                NativeMethods.MoveWindow(hwnd, tx, ty, tw, th, true);
                NativeMethods.ForceForegroundWindow(hwnd);
            }
            catch { }
        }
    }
}
