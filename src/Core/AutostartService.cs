using System;
using System.Reflection;
using Microsoft.Win32;

namespace MacOSTahoe
{
    public static class AutostartService
    {
        private const string TaskName = "TahoeLauncherAdmin";
        private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string LegacyRunValue = "macOS_Tahoe_Apply";
        private const string RunValue = "TahoeLauncher";

        public static bool IsElevatedAutostartEnabled()
        {
            try
            {
                string stdout;
                int exitCode;
                return NativeMethods.RunHiddenProcess(
                    "schtasks.exe",
                    "/Query /TN \"" + TaskName + "\"",
                    3000,
                    out stdout,
                    out exitCode) && exitCode == 0;
            }
            catch { return false; }
        }

        public static bool SetElevatedAutostartEnabled(bool enable)
        {
            try
            {
                string stdout;
                int exitCode;
                if (enable)
                {
                    if (!NativeMethods.IsCurrentProcessElevated()) return false;
                    string exePath = Assembly.GetExecutingAssembly().Location;
                    string taskArgs = "/Create /TN \"" + TaskName + "\" /TR \"\\\"" + exePath + "\\\"\" /SC ONLOGON /RL HIGHEST /F";
                    if (!NativeMethods.RunHiddenProcess("schtasks.exe", taskArgs, 5000, out stdout, out exitCode) || exitCode != 0)
                    {
                        return false;
                    }
                    try
                    {
                        using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(RunSubKey, true))
                        {
                            if (rk != null)
                            {
                                rk.DeleteValue(LegacyRunValue, false);
                                rk.DeleteValue(RunValue, false);
                            }
                        }
                    }
                    catch { }
                    return true;
                }
                else
                {
                    NativeMethods.RunHiddenProcess("schtasks.exe", "/Delete /TN \"" + TaskName + "\" /F", 5000, out stdout, out exitCode);
                    return true;
                }
            }
            catch { return false; }
        }

        public static bool IsAutostartEnabled()
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(RunSubKey, false))
                {
                    if (rk != null)
                    {
                        object v = rk.GetValue(LegacyRunValue);
                        object v2 = rk.GetValue(RunValue);
                        if (v != null || v2 != null) return true;
                    }
                }
            }
            catch { }
            return IsElevatedAutostartEnabled();
        }

        public static void SetAutostartEnabled(bool enable)
        {
            if (enable && NativeMethods.IsCurrentProcessElevated())
            {
                if (SetElevatedAutostartEnabled(true)) return;
            }
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(RunSubKey, true))
                {
                    if (rk != null)
                    {
                        rk.DeleteValue(LegacyRunValue, false);
                        if (enable)
                        {
                            string exePath = Assembly.GetExecutingAssembly().Location;
                            rk.SetValue(RunValue, "\"" + exePath + "\"");
                        }
                        else
                        {
                            rk.DeleteValue(RunValue, false);
                        }
                    }
                }
            }
            catch { }
            if (!enable && NativeMethods.IsCurrentProcessElevated())
            {
                SetElevatedAutostartEnabled(false);
            }
        }
    }
}
