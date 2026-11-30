using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MacOSTahoe
{
    internal static class NightShiftHelper
    {
        private const uint DisplayDeviceAttachedToDesktop = 0x00000001;
        private const double RedScale = 1.00;
        private const double GreenScale = 0.915;
        private const double BlueScale = 0.785;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceString;
            public uint StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAMP
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Red;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Green;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Blue;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateDC(string lpszDriver, string lpszDevice, string lpszOutput, IntPtr lpInitData);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool GetDeviceGammaRamp(IntPtr hdc, ref RAMP lpRamp);

        [DllImport("gdi32.dll")]
        private static extern bool SetDeviceGammaRamp(IntPtr hdc, ref RAMP lpRamp);

        private static readonly object _lock = new object();
        private static readonly Dictionary<string, RAMP> _baselineRamps =
            new Dictionary<string, RAMP>(StringComparer.OrdinalIgnoreCase);

        private static RAMP CreateIdentityRamp()
        {
            RAMP r = new RAMP();
            r.Red = new ushort[256];
            r.Green = new ushort[256];
            r.Blue = new ushort[256];
            for (int i = 0; i < 256; i++)
            {
                ushort v = (ushort)(i * 257);
                r.Red[i] = v;
                r.Green[i] = v;
                r.Blue[i] = v;
            }
            return r;
        }

        private static RAMP CloneRamp(RAMP src)
        {
            RAMP copy = new RAMP();
            copy.Red = new ushort[256];
            copy.Green = new ushort[256];
            copy.Blue = new ushort[256];
            if (src.Red != null) Array.Copy(src.Red, copy.Red, Math.Min(256, src.Red.Length));
            if (src.Green != null) Array.Copy(src.Green, copy.Green, Math.Min(256, src.Green.Length));
            if (src.Blue != null) Array.Copy(src.Blue, copy.Blue, Math.Min(256, src.Blue.Length));
            return copy;
        }

        public static void ComputeWarmRamp(
            ushort[] baseR, ushort[] baseG, ushort[] baseB,
            out ushort[] outR, out ushort[] outG, out ushort[] outB)
        {
            outR = new ushort[256];
            outG = new ushort[256];
            outB = new ushort[256];

            for (int i = 0; i < 256; i++)
            {
                if (i == 0)
                {
                    outR[0] = 0;
                    outG[0] = 0;
                    outB[0] = 0;
                    continue;
                }

                double rBase = (baseR != null && i < baseR.Length) ? (double)baseR[i] : (double)(i * 257);
                double gBase = (baseG != null && i < baseG.Length) ? (double)baseG[i] : (double)(i * 257);
                double bBase = (baseB != null && i < baseB.Length) ? (double)baseB[i] : (double)(i * 257);

                int rv = (int)Math.Round(rBase * RedScale);
                int gv = (int)Math.Round(gBase * GreenScale);
                int bv = (int)Math.Round(bBase * BlueScale);

                if (rv < 0) rv = 0;
                if (rv > 65535) rv = 65535;
                if (gv < 0) gv = 0;
                if (gv > 65535) gv = 65535;
                if (bv < 0) bv = 0;
                if (bv > 65535) bv = 65535;

                outR[i] = (ushort)rv;
                outG[i] = (ushort)gv;
                outB[i] = (ushort)bv;
            }
        }

        private static List<string> EnumerateAttachedDisplayNames()
        {
            List<string> list = new List<string>();
            try
            {
                uint idx = 0;
                while (idx < 32)
                {
                    DISPLAY_DEVICE dd = new DISPLAY_DEVICE();
                    dd.cb = Marshal.SizeOf(typeof(DISPLAY_DEVICE));
                    if (!EnumDisplayDevices(null, idx, ref dd, 0)) break;
                    idx++;

                    if ((dd.StateFlags & DisplayDeviceAttachedToDesktop) != 0 &&
                        !string.IsNullOrEmpty(dd.DeviceName))
                    {
                        list.Add(dd.DeviceName);
                    }
                }
            }
            catch { }
            return list;
        }

        public static bool ApplyToAllMonitors(bool enable)
        {
            if (!enable)
            {
                RestoreAllMonitors();
                return true;
            }

            List<string> monitors = EnumerateAttachedDisplayNames();
            if (monitors.Count == 0) return false;

            int applied = 0;
            lock (_lock)
            {
                for (int i = 0; i < monitors.Count; i++)
                {
                    string dev = monitors[i];
                    IntPtr hdc = IntPtr.Zero;
                    try
                    {
                        hdc = CreateDC("DISPLAY", dev, null, IntPtr.Zero);
                        if (hdc == IntPtr.Zero) continue;

                        RAMP baseline;
                        if (!_baselineRamps.TryGetValue(dev, out baseline))
                        {
                            RAMP current = CreateIdentityRamp();
                            if (!GetDeviceGammaRamp(hdc, ref current))
                            {
                                current = CreateIdentityRamp();
                            }
                            baseline = CloneRamp(current);
                            _baselineRamps[dev] = baseline;
                        }

                        ushort[] warmR;
                        ushort[] warmG;
                        ushort[] warmB;
                        ComputeWarmRamp(baseline.Red, baseline.Green, baseline.Blue, out warmR, out warmG, out warmB);

                        RAMP warm = new RAMP();
                        warm.Red = warmR;
                        warm.Green = warmG;
                        warm.Blue = warmB;

                        if (SetDeviceGammaRamp(hdc, ref warm))
                        {
                            applied++;
                        }
                    }
                    catch { }
                    finally
                    {
                        if (hdc != IntPtr.Zero)
                        {
                            try { DeleteDC(hdc); } catch { }
                        }
                    }
                }
            }

            return applied == monitors.Count && applied > 0;
        }

        public static void RestoreAllMonitors()
        {
            lock (_lock)
            {
                if (_baselineRamps.Count == 0) return;

                List<string> monitors = EnumerateAttachedDisplayNames();
                HashSet<string> allTargets = new HashSet<string>(monitors, StringComparer.OrdinalIgnoreCase);
                foreach (string k in _baselineRamps.Keys)
                {
                    if (!string.IsNullOrEmpty(k)) allTargets.Add(k);
                }

                foreach (string dev in allTargets)
                {
                    IntPtr hdc = IntPtr.Zero;
                    try
                    {
                        hdc = CreateDC("DISPLAY", dev, null, IntPtr.Zero);
                        if (hdc == IntPtr.Zero) continue;

                        RAMP baseline;
                        if (!_baselineRamps.TryGetValue(dev, out baseline))
                        {
                            baseline = CreateIdentityRamp();
                        }
                        SetDeviceGammaRamp(hdc, ref baseline);
                    }
                    catch { }
                    finally
                    {
                        if (hdc != IntPtr.Zero)
                        {
                            try { DeleteDC(hdc); } catch { }
                        }
                    }
                }

                _baselineRamps.Clear();
            }
        }
    }
}
