using System;
using System.Runtime.InteropServices;

namespace MacOSTahoe
{
    public sealed class PowerSnapshot
    {
        public bool HasBattery;
        public bool IsOnAc;
        public bool IsCharging;
        public bool IsBatterySaver;
        public int Percent;
        public int RemainingMinutes;
    }

    public static class PowerHelper
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

        public static PowerSnapshot GetStatus()
        {
            PowerSnapshot snap = new PowerSnapshot
            {
                HasBattery = false,
                IsOnAc = true,
                IsCharging = false,
                IsBatterySaver = false,
                Percent = 100,
                RemainingMinutes = -1
            };

            try
            {
                SYSTEM_POWER_STATUS s;
                if (!GetSystemPowerStatus(out s)) return snap;

                bool noBat = (s.BatteryFlag & 128) != 0 || s.BatteryLifePercent == 255;
                snap.HasBattery = !noBat;
                snap.IsOnAc = (s.ACLineStatus == 1);
                snap.IsCharging = !noBat && ((s.BatteryFlag & 8) != 0 || (snap.IsOnAc && s.BatteryLifePercent < 100));
                snap.IsBatterySaver = (s.SystemStatusFlag & 1) != 0;
                snap.Percent = noBat ? 100 : Math.Max(0, Math.Min(100, (int)s.BatteryLifePercent));
                snap.RemainingMinutes = (!noBat && !snap.IsOnAc && s.BatteryLifeTime > 0)
                    ? (s.BatteryLifeTime / 60)
                    : -1;
            }
            catch { }

            return snap;
        }

        public static string FormatRemainingTime(int minutes)
        {
            if (minutes <= 0) return "";
            int h = minutes / 60;
            int m = minutes % 60;
            if (h > 0) return string.Format("{0} ч {1} мин", h, m);
            return string.Format("{0} мин", m);
        }
    }
}
