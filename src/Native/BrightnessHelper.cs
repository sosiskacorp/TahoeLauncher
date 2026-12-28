using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;

namespace MacOSTahoe
{
    public static class BrightnessHelper
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct PHYSICAL_MONITOR
        {
            public IntPtr hPhysicalMonitor;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szPhysicalMonitorDescription;
        }

        [DllImport("dxva2.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, out uint pdwNumberOfPhysicalMonitors);

        [DllImport("dxva2.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hMonitor, uint dwPhysicalMonitorArraySize, [Out] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

        [DllImport("dxva2.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyPhysicalMonitors(uint dwPhysicalMonitorArraySize, PHYSICAL_MONITOR[] pPhysicalMonitorArray);

        [DllImport("dxva2.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorBrightness(IntPtr hMonitor, out uint pdwMinimumBrightness, out uint pdwCurrentBrightness, out uint pdwMaximumBrightness);

        [DllImport("dxva2.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetMonitorBrightness(IntPtr hMonitor, uint dwNewBrightness);

        private static readonly object _workerLock = new object();
        private static bool _initialized = false;
        private static bool _hasWmi = false;
        private static bool _hasDdc = false;
        private static int _pendingPercent = -1;
        private static bool _workerRunning = false;
        private static Action<bool> _lastFallbackCallback = null;

        public static bool HasHardwareSupport
        {
            get { return _hasWmi || _hasDdc; }
        }

        public static void InitializeAsync(Action<int, bool> onReady)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                int current = ProbeCurrentBrightness();
                _initialized = true;
                if (onReady != null)
                {
                    try { onReady(current, HasHardwareSupport); } catch { }
                }
            });
        }

        public static int ProbeCurrentBrightness()
        {
            int wmiVal = TryGetWmiBrightness();
            if (wmiVal >= 0)
            {
                _hasWmi = true;
                return wmiVal;
            }
            int ddcVal = TryGetDdcBrightness();
            if (ddcVal >= 0)
            {
                _hasDdc = true;
                return ddcVal;
            }
            return -1;
        }

        public static void SetBrightnessAsync(int percent, Action<bool> onComplete)
        {
            if (percent < 0) percent = 0;
            if (percent > 100) percent = 100;

            lock (_workerLock)
            {
                _pendingPercent = percent;
                _lastFallbackCallback = onComplete;
                if (_workerRunning) return;
                _workerRunning = true;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                while (true)
                {
                    int target;
                    Action<bool> cb;
                    lock (_workerLock)
                    {
                        if (_pendingPercent < 0)
                        {
                            _workerRunning = false;
                            return;
                        }
                        target = _pendingPercent;
                        cb = _lastFallbackCallback;
                        _pendingPercent = -1;
                    }

                    if (!_initialized)
                    {
                        ProbeCurrentBrightness();
                        _initialized = true;
                    }

                    bool applied = false;
                    if (_hasWmi)
                    {
                        if (TrySetWmiBrightness((byte)target)) applied = true;
                    }
                    if (TrySetDdcBrightnessAllMonitors(target))
                    {
                        _hasDdc = true;
                        applied = true;
                    }

                    if (cb != null)
                    {
                        try { cb(applied); } catch { }
                    }
                }
            });
        }

        private static int TryGetWmiBrightness()
        {
            try
            {
                ManagementScope scope = new ManagementScope(@"root\wmi");
                SelectQuery query = new SelectQuery("WmiMonitorBrightness");
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(scope, query))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        try
                        {
                            object cur = obj["CurrentBrightness"];
                            if (cur != null)
                            {
                                return Convert.ToInt32(cur);
                            }
                        }
                        finally
                        {
                            obj.Dispose();
                        }
                    }
                }
            }
            catch { }
            return -1;
        }

        private static bool TrySetWmiBrightness(byte brightness)
        {
            bool any = false;
            try
            {
                ManagementScope scope = new ManagementScope(@"root\wmi");
                SelectQuery query = new SelectQuery("WmiMonitorBrightnessMethods");
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(scope, query))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        try
                        {
                            obj.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, brightness });
                            any = true;
                        }
                        catch { }
                        finally
                        {
                            obj.Dispose();
                        }
                    }
                }
            }
            catch { }
            return any;
        }

        private static int TryGetDdcBrightness()
        {
            try
            {
                List<ScreenInfo> mons = ScreenHelper.GetAllMonitors();
                for (int i = 0; i < mons.Count; i++)
                {
                    IntPtr hMon = mons[i].HMonitor;
                    if (hMon == IntPtr.Zero) continue;
                    uint count;
                    if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out count) || count == 0) continue;
                    PHYSICAL_MONITOR[] arr = new PHYSICAL_MONITOR[count];
                    try
                    {
                        if (!GetPhysicalMonitorsFromHMONITOR(hMon, count, arr)) continue;
                        for (int j = 0; j < arr.Length; j++)
                        {
                            uint minB, curB, maxB;
                            if (GetMonitorBrightness(arr[j].hPhysicalMonitor, out minB, out curB, out maxB) && maxB > minB)
                            {
                                return (int)Math.Round(((double)(curB - minB) / (double)(maxB - minB)) * 100.0);
                            }
                        }
                    }
                    finally
                    {
                        try { DestroyPhysicalMonitors(count, arr); } catch { }
                    }
                }
            }
            catch { }
            return -1;
        }

        private static bool TrySetDdcBrightnessAllMonitors(int percent)
        {
            bool anyApplied = false;
            try
            {
                List<ScreenInfo> mons = ScreenHelper.GetAllMonitors();
                for (int i = 0; i < mons.Count; i++)
                {
                    IntPtr hMon = mons[i].HMonitor;
                    if (hMon == IntPtr.Zero) continue;
                    uint count;
                    if (!GetNumberOfPhysicalMonitorsFromHMONITOR(hMon, out count) || count == 0) continue;
                    PHYSICAL_MONITOR[] arr = new PHYSICAL_MONITOR[count];
                    try
                    {
                        if (!GetPhysicalMonitorsFromHMONITOR(hMon, count, arr)) continue;
                        for (int j = 0; j < arr.Length; j++)
                        {
                            uint minB, curB, maxB;
                            if (GetMonitorBrightness(arr[j].hPhysicalMonitor, out minB, out curB, out maxB) && maxB > minB)
                            {
                                uint target = minB + (uint)Math.Round((percent / 100.0) * (maxB - minB));
                                if (target < minB) target = minB;
                                if (target > maxB) target = maxB;
                                if (SetMonitorBrightness(arr[j].hPhysicalMonitor, target))
                                {
                                    anyApplied = true;
                                }
                            }
                        }
                    }
                    finally
                    {
                        try { DestroyPhysicalMonitors(count, arr); } catch { }
                    }
                }
            }
            catch { }
            return anyApplied;
        }
    }
}
