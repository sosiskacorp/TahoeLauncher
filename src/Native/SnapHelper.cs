using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace MacOSTahoe
{
    public static class SnapHelper
    {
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

        // Trigger Windows 11 native Snap Layouts menu on target or foreground window
        public static void TriggerSnapLayouts(IntPtr targetHwnd = default(IntPtr))
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                IntPtr hwnd = ResolveTargetWindow(targetHwnd);
                if (hwnd != IntPtr.Zero)
                {
                    if (ShellController.Instance != null) ShellController.Instance.RevealWindowForActivation(hwnd);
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
                    if (ShellController.Instance != null) ShellController.Instance.RevealWindowForActivation(hwnd);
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
                    if (ShellController.Instance != null) ShellController.Instance.RevealWindowForActivation(hwnd);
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
    }
}
