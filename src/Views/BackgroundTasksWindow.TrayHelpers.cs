using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml;
using IOPath = System.IO.Path;
using Microsoft.Win32;

namespace MacOSTahoe
{
    public partial class BackgroundTasksWindow : Window, IThemeRefreshable
    {
        private static string ReplaceGuidToken(string input, string guid, string value)
        {
            if (string.IsNullOrEmpty(input) || string.IsNullOrEmpty(value)) return input;
            if (input.IndexOf(guid, StringComparison.OrdinalIgnoreCase) < 0) return input;
            return Regex.Replace(input, Regex.Escape(guid), value.Replace("$", "$$"), RegexOptions.IgnoreCase);
        }

        public static string ResolveKnownFolder(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string progFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string sysX86 = Environment.GetFolderPath(Environment.SpecialFolder.SystemX86);
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roamingApp = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string userProf = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string commonApp = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);

            path = ReplaceGuidToken(path, "{6D809377-6AF0-444B-8957-A3773F02200E}", progFiles);
            path = ReplaceGuidToken(path, "{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", progFilesX86);
            path = ReplaceGuidToken(path, "{F38BF404-1D43-42F2-9305-67DE0B28FC23}", winDir);
            path = ReplaceGuidToken(path, "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}", sys32);
            path = ReplaceGuidToken(path, "{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}", sysX86);
            path = ReplaceGuidToken(path, "{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}", localApp);
            path = ReplaceGuidToken(path, "{3EB685DB-65F9-4CF6-A03A-E3EF65729F3D}", roamingApp);
            path = ReplaceGuidToken(path, "{5E6C858F-0E22-4760-9AFE-EA3317B67173}", userProf);
            path = ReplaceGuidToken(path, "{62AB5D82-FDC1-4DC3-A9DD-070D1D495D97}", commonApp);
            path = ReplaceGuidToken(path, "{A77F5D77-2E2B-44C3-A6A2-ABA601054A51}", programs);
            return Environment.ExpandEnvironmentVariables(path);
        }

        public static string ResolveWindowsAppsAumid(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return "";
            try
            {
                string marker = "\\WindowsApps\\";
                int idx = exePath.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) return "";

                int start = idx + marker.Length;
                if (start >= exePath.Length) return "";

                int nextSlash = exePath.IndexOfAny(new char[] { '\\', '/' }, start);
                string pkgFullName = nextSlash > start ? exePath.Substring(start, nextSlash - start) : exePath.Substring(start);
                if (string.IsNullOrEmpty(pkgFullName)) return "";

                int firstUnderscore = pkgFullName.IndexOf('_');
                int lastUnderscore = pkgFullName.LastIndexOf('_');
                if (firstUnderscore <= 0 || lastUnderscore <= firstUnderscore || lastUnderscore >= pkgFullName.Length - 1)
                {
                    return "";
                }
                string familyName = pkgFullName.Substring(0, firstUnderscore) + "_" + pkgFullName.Substring(lastUnderscore + 1);
                string pkgRoot = exePath.Substring(0, start) + pkgFullName;
                string manifestPath = IOPath.Combine(pkgRoot, "AppxManifest.xml");

                string appId = "App";
                if (File.Exists(manifestPath))
                {
                    XmlDocument doc = new XmlDocument();
                    doc.Load(manifestPath);
                    XmlNodeList apps = doc.GetElementsByTagName("Application");
                    if (apps != null && apps.Count > 0 && apps[0].Attributes != null)
                    {
                        XmlAttribute idAttr = apps[0].Attributes["Id"];
                        if (idAttr != null && !string.IsNullOrEmpty(idAttr.Value))
                        {
                            appId = idAttr.Value.Trim();
                        }
                    }
                }
                return familyName + "!" + appId;
            }
            catch
            {
                return "";
            }
        }

        public static bool IsUriProtocolRegistered(string scheme)
        {
            if (string.IsNullOrEmpty(scheme)) return false;
            try
            {
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(scheme + "\\shell\\open\\command"))
                {
                    return key != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public static string ResolvePackageAumidFromRegistry(string packageNamePrefix, string defaultAppId)
        {
            if (string.IsNullOrEmpty(packageNamePrefix)) return "";
            try
            {
                const string pkgBasePath = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
                using (RegistryKey root = Registry.CurrentUser.OpenSubKey(pkgBasePath))
                {
                    if (root == null) return "";
                    string[] subNames = root.GetSubKeyNames();
                    string bestFullName = "";
                    for (int i = 0; i < subNames.Length; i++)
                    {
                        string name = subNames[i];
                        if (!name.StartsWith(packageNamePrefix, StringComparison.OrdinalIgnoreCase)) continue;
                        if (string.Compare(name, bestFullName, StringComparison.OrdinalIgnoreCase) > 0)
                        {
                            bestFullName = name;
                        }
                    }
                    if (string.IsNullOrEmpty(bestFullName)) return "";

                    int firstUnderscore = bestFullName.IndexOf('_');
                    int lastUnderscore = bestFullName.LastIndexOf('_');
                    if (firstUnderscore <= 0 || lastUnderscore <= firstUnderscore || lastUnderscore >= bestFullName.Length - 1)
                    {
                        return "";
                    }
                    string familyName = bestFullName.Substring(0, firstUnderscore) + "_" + bestFullName.Substring(lastUnderscore + 1);
                    string appId = !string.IsNullOrEmpty(defaultAppId) ? defaultAppId : "App";

                    try
                    {
                        using (RegistryKey pkgKey = root.OpenSubKey(bestFullName))
                        {
                            string rootFolder = pkgKey != null ? (pkgKey.GetValue("PackageRootFolder") as string) : "";
                            if (!string.IsNullOrEmpty(rootFolder))
                            {
                                string aumid = ResolveWindowsAppsAumid(IOPath.Combine(rootFolder, "dummy.exe"));
                                if (!string.IsNullOrEmpty(aumid)) return aumid;
                            }
                        }
                    }
                    catch { }

                    return familyName + "!" + appId;
                }
            }
            catch
            {
                return "";
            }
        }

        private static DispatcherTimer _trayAutoHideTimer;
        private static DateTime _trayPeekStartedUtc = DateTime.MinValue;
        private static bool _trayPeekSawOverflow = false;
        private static int _trayPeekInactiveTicks = 0;
        private static int _trayPeekIdleAfterCloseTicks = 0;
        private static int _trayActivationDepth = 0;

        public static bool ShouldAutoHideNativeTrayPeek(
            double elapsedSec,
            bool sawOverflow,
            bool overflowOpen,
            bool menuOpen,
            bool cursorOnTaskbar,
            int inactiveTicks,
            int idleAfterCloseTicks)
        {
            if (elapsedSec < 1.2) return false;
            if (overflowOpen || menuOpen) return false;
            if (sawOverflow)
            {
                if (!cursorOnTaskbar && inactiveTicks >= 2) return true;
                if (idleAfterCloseTicks >= 6) return true;
                return false;
            }
            if (!cursorOnTaskbar && inactiveTicks >= 2) return true;
            if (elapsedSec >= 6.0) return true;
            return false;
        }

        private static bool IsTrayOverflowOpen()
        {
            try
            {
                IntPtr xamlOverflow = NativeMethods.FindWindow("TopLevelWindowForOverflowXamlIsland", null);
                if (xamlOverflow != IntPtr.Zero && NativeMethods.IsWindowVisible(xamlOverflow)) return true;

                IntPtr win10Overflow = NativeMethods.FindWindow("NotifyIconOverflowWindow", null);
                if (win10Overflow != IntPtr.Zero && NativeMethods.IsWindowVisible(win10Overflow)) return true;
            }
            catch { }
            return false;
        }

        private static bool IsTrayPopupMenuOpen()
        {
            try
            {
                IntPtr menuWnd = NativeMethods.FindWindow("#32768", null);
                if (menuWnd != IntPtr.Zero && NativeMethods.IsWindowVisible(menuWnd)) return true;

                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg != IntPtr.Zero)
                {
                    string cls = NativeMethods.GetClassNameSafe(fg);
                    if (cls == "#32768" ||
                        cls == "Xaml_WindowedPopupClass" ||
                        cls == "TopLevelWindowForOverflowXamlIsland" ||
                        cls == "NotifyIconOverflowWindow")
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool IsCursorOverNativeTaskbar()
        {
            try
            {
                NativeMethods.POINT pt;
                if (!NativeMethods.GetCursorPos(out pt)) return false;

                NativeMethods.RECT rc;
                IntPtr tray = NativeMethods.FindWindow("Shell_TrayWnd", null);
                if (tray != IntPtr.Zero && NativeMethods.IsWindowVisible(tray) &&
                    NativeMethods.GetWindowRect(tray, out rc) &&
                    pt.X >= rc.Left && pt.X <= rc.Right && pt.Y >= rc.Top && pt.Y <= rc.Bottom)
                {
                    return true;
                }

                IntPtr secTray = IntPtr.Zero;
                while ((secTray = NativeMethods.FindWindowEx(IntPtr.Zero, secTray, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
                {
                    if (NativeMethods.IsWindowVisible(secTray) &&
                        NativeMethods.GetWindowRect(secTray, out rc) &&
                        pt.X >= rc.Left && pt.X <= rc.Right && pt.Y >= rc.Top && pt.Y <= rc.Bottom)
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static void StopTrayAutoHideWatcher()
        {
            try
            {
                if (_trayAutoHideTimer != null)
                {
                    _trayAutoHideTimer.Stop();
                    _trayAutoHideTimer = null;
                }
            }
            catch { }
            _trayPeekStartedUtc = DateTime.MinValue;
            _trayPeekSawOverflow = false;
            _trayPeekInactiveTicks = 0;
            _trayPeekIdleAfterCloseTicks = 0;
        }

        private static void StartTrayAutoHideWatcher()
        {
            StopTrayAutoHideWatcher();
            _trayPeekStartedUtc = DateTime.UtcNow;

            Dispatcher disp = Application.Current != null ? Application.Current.Dispatcher : Dispatcher.CurrentDispatcher;
            _trayAutoHideTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, delegate
            {
                try
                {
                    if (ShellController.Instance == null ||
                        ShellController.Instance.Config == null ||
                        !ShellController.Instance.Config.HideWindowsTaskbar ||
                        !ShellController.Instance.TaskbarTemporarilyShown)
                    {
                        StopTrayAutoHideWatcher();
                        return;
                    }

                    bool overflowOpen = IsTrayOverflowOpen();
                    bool menuOpen = IsTrayPopupMenuOpen();
                    bool cursorOnTaskbar = IsCursorOverNativeTaskbar();

                    if (Interlocked.CompareExchange(ref _trayActivationDepth, 0, 0) > 0)
                    {
                        if (overflowOpen || menuOpen) _trayPeekSawOverflow = true;
                        _trayPeekInactiveTicks = 0;
                        _trayPeekIdleAfterCloseTicks = 0;
                        return;
                    }

                    if (overflowOpen || menuOpen)
                    {
                        _trayPeekSawOverflow = true;
                        _trayPeekInactiveTicks = 0;
                        _trayPeekIdleAfterCloseTicks = 0;
                        return;
                    }

                    _trayPeekIdleAfterCloseTicks++;
                    if (!cursorOnTaskbar)
                    {
                        _trayPeekInactiveTicks++;
                    }
                    else
                    {
                        _trayPeekInactiveTicks = 0;
                    }

                    double elapsedSec = (DateTime.UtcNow - _trayPeekStartedUtc).TotalSeconds;
                    if (ShouldAutoHideNativeTrayPeek(elapsedSec, _trayPeekSawOverflow, overflowOpen, menuOpen,
                        cursorOnTaskbar, _trayPeekInactiveTicks, _trayPeekIdleAfterCloseTicks))
                    {
                        StopTrayAutoHideWatcher();
                        ShellController.Instance.TaskbarTemporarilyShown = false;
                        NativeMethods.HideNativeTaskbars(true);
                        if (ShellController.Instance.TopBar != null)
                        {
                            ShellController.Instance.TopBar.EnforceWorkAreaPublic();
                        }
                    }
                }
                catch
                {
                    StopTrayAutoHideWatcher();
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.TaskbarTemporarilyShown = false;
                        if (ShellController.Instance.Config != null && ShellController.Instance.Config.HideWindowsTaskbar)
                        {
                            NativeMethods.HideNativeTaskbars(true);
                        }
                    }
                }
            }, disp);
            _trayAutoHideTimer.Start();
        }

        private static void OpenNativeTraySafely(string osdMessage, bool forceStartWatcher = false)
        {
            try
            {
                bool hideEnabled = (ShellController.Instance != null &&
                                    ShellController.Instance.Config != null &&
                                    ShellController.Instance.Config.HideWindowsTaskbar);
                bool alreadyShown = (ShellController.Instance != null && ShellController.Instance.TaskbarTemporarilyShown);
                bool shouldAutoHide = hideEnabled && (!alreadyShown || forceStartWatcher);

                if (hideEnabled && ShellController.Instance != null)
                {
                    ShellController.Instance.TaskbarTemporarilyShown = true;
                }
                Interlocked.Increment(ref _trayActivationDepth);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        NativeMethods.OpenNativeTrayOverflow();
                    }
                    finally
                    {
                        _trayPeekStartedUtc = DateTime.UtcNow;
                        Interlocked.Decrement(ref _trayActivationDepth);
                    }
                });
                if (!string.IsNullOrEmpty(osdMessage) && ShellController.Instance != null)
                {
                    ShellController.Instance.ShowOsd("apps", osdMessage, -1.0);
                }
                if (shouldAutoHide)
                {
                    StartTrayAutoHideWatcher();
                }
            }
            catch { }
        }

        public static bool ResolveSpecialLaunchTarget(string processName, string exePath, string packageAumid, out string launchCmd, out string launchArgs)
        {
            launchCmd = "";
            launchArgs = "";
            try
            {
                if (!string.IsNullOrEmpty(packageAumid))
                {
                    launchCmd = "explorer.exe";
                    launchArgs = "shell:AppsFolder\\" + packageAumid;
                    return true;
                }

                if (string.Equals(processName, "wallpaper32", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(processName, "wallpaper64", StringComparison.OrdinalIgnoreCase))
                {
                    string baseDir = !string.IsNullOrEmpty(exePath) ? IOPath.GetDirectoryName(exePath) : "";
                    if (!string.IsNullOrEmpty(baseDir))
                    {
                        string launcher = IOPath.Combine(baseDir, "launcher.exe");
                        if (File.Exists(launcher))
                        {
                            launchCmd = launcher;
                            return true;
                        }
                        string uiExe = IOPath.Combine(baseDir, IOPath.Combine("bin", "wallpaperui.exe"));
                        if (File.Exists(uiExe))
                        {
                            launchCmd = uiExe;
                            return true;
                        }
                    }
                    return false;
                }

                if (string.Equals(processName, "steam", StringComparison.OrdinalIgnoreCase))
                {
                    launchCmd = "steam://open/main";
                    return true;
                }

                if (string.Equals(processName, "EpicGamesLauncher", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsUriProtocolRegistered("com.epicgames.launcher"))
                    {
                        launchCmd = "com.epicgames.launcher://store";
                        return true;
                    }
                    return false;
                }

                if (string.Equals(processName, "Discord", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsUriProtocolRegistered("discord"))
                    {
                        launchCmd = "discord://-/channels/@me";
                        return true;
                    }
                    return false;
                }

                if (string.Equals(processName, "net-merge-tray", StringComparison.OrdinalIgnoreCase))
                {
                    launchCmd = "@tray-context";
                    launchArgs = "net-merge: выберите значок в системном трее";
                    return true;
                }

                if (string.Equals(processName, "sunshine", StringComparison.OrdinalIgnoreCase))
                {
                    int webPort = ResolveSunshineWebPort(exePath);
                    launchCmd = "https://localhost:" + webPort.ToString(CultureInfo.InvariantCulture);
                    return true;
                }

                if (string.Equals(processName, "nvcontainer", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(processName, "NVDisplay.Container", StringComparison.OrdinalIgnoreCase))
                {
                    string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                    string nvApp = IOPath.Combine(pf, "NVIDIA Corporation\\NVIDIA App\\CEF\\NVIDIA App.exe");
                    if (File.Exists(nvApp))
                    {
                        launchCmd = nvApp;
                        return true;
                    }

                    string nvAumid = ResolvePackageAumidFromRegistry("NVIDIACorp.NVIDIAControlPanel_", "NVIDIACorp.NVIDIAControlPanel");
                    if (!string.IsNullOrEmpty(nvAumid))
                    {
                        launchCmd = "explorer.exe";
                        launchArgs = "shell:AppsFolder\\" + nvAumid;
                        return true;
                    }

                    launchCmd = "nvcplui.exe";
                    return true;
                }

                if (string.Equals(processName, "MoNotificationUx", StringComparison.OrdinalIgnoreCase))
                {
                    launchCmd = "explorer.exe";
                    launchArgs = "ms-settings:windowsupdate";
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static int ResolveSunshineWebPort(string exePath)
        {
            int webPort = 47990;
            try
            {
                List<string> confPaths = new List<string>();
                if (!string.IsNullOrEmpty(exePath))
                {
                    string dir = IOPath.GetDirectoryName(exePath);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        confPaths.Add(IOPath.Combine(dir, IOPath.Combine("config", "sunshine.conf")));
                    }
                }
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                confPaths.Add(IOPath.Combine(pf, "Apollo\\config\\sunshine.conf"));
                confPaths.Add(IOPath.Combine(pf, "Sunshine\\config\\sunshine.conf"));

                for (int i = 0; i < confPaths.Count; i++)
                {
                    string cp = confPaths[i];
                    if (!File.Exists(cp)) continue;
                    string[] lines = File.ReadAllLines(cp);
                    for (int l = 0; l < lines.Length; l++)
                    {
                        string line = lines[l].Trim();
                        if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = line.Substring(0, eq).Trim();
                        if (string.Equals(key, "port", StringComparison.OrdinalIgnoreCase))
                        {
                            string val = line.Substring(eq + 1).Trim();
                            int basePort;
                            if (int.TryParse(val, out basePort) && basePort > 0 && basePort < 65535)
                            {
                                return basePort + 1;
                            }
                        }
                    }
                    break;
                }
            }
            catch { }
            return webPort;
        }

        private static string NormalizeTrayKey(string exeName)
        {
            if (string.IsNullOrEmpty(exeName)) return "";
            if (string.Equals(exeName, "nvcontainer", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(exeName, "NVDisplay.Container", StringComparison.OrdinalIgnoreCase))
            {
                return "nvidia-tray";
            }
            return exeName;
        }

        private static ImageSource ImageFromPngBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch { }
            return null;
        }

        private static ImageSource ExtractIconFromExe(string exePath)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
            try
            {
                using (System.Drawing.Icon ico = System.Drawing.Icon.ExtractAssociatedIcon(exePath))
                {
                    if (ico != null)
                    {
                        BitmapSource bs = Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        bs.Freeze();
                        return bs;
                    }
                }
            }
            catch { }
            return null;
        }

        private static string FormatFriendlyName(string exeName, string tip, string exePath)
        {
            if (string.Equals(exeName, "MSIAfterburner", StringComparison.OrdinalIgnoreCase)) return "MSI Afterburner";
            if (string.Equals(exeName, "wallpaper32", StringComparison.OrdinalIgnoreCase) || string.Equals(exeName, "wallpaper64", StringComparison.OrdinalIgnoreCase)) return "Wallpaper Engine";
            if (string.Equals(exeName, "DCv2", StringComparison.OrdinalIgnoreCase)) return "MSI Center";
            if (string.Equals(exeName, "sunshine", StringComparison.OrdinalIgnoreCase)) return "Sunshine (Game Stream)";
            if (string.Equals(exeName, "steam", StringComparison.OrdinalIgnoreCase)) return "Steam";
            if (string.Equals(exeName, "Discord", StringComparison.OrdinalIgnoreCase)) return "Discord";
            if (string.Equals(exeName, "iMe", StringComparison.OrdinalIgnoreCase)) return "Telegram (iMe)";
            if (string.Equals(exeName, "Telegram", StringComparison.OrdinalIgnoreCase)) return "Telegram Desktop";
            if (string.Equals(exeName, "AnyDesk", StringComparison.OrdinalIgnoreCase)) return "AnyDesk";
            if (string.Equals(exeName, "fixnet", StringComparison.OrdinalIgnoreCase)) return "Fixnet";
            if (string.Equals(exeName, "SCSKiller", StringComparison.OrdinalIgnoreCase)) return "SCSKiller";
            if (string.Equals(exeName, "nvcontainer", StringComparison.OrdinalIgnoreCase) || string.Equals(exeName, "NVDisplay.Container", StringComparison.OrdinalIgnoreCase)) return "Настройки NVIDIA";
            if (string.Equals(exeName, "vlc", StringComparison.OrdinalIgnoreCase)) return "VLC Media Player";
            if (string.Equals(exeName, "DSX", StringComparison.OrdinalIgnoreCase)) return "DualSenseX (DSX)";
            if (string.Equals(exeName, "EpicGamesLauncher", StringComparison.OrdinalIgnoreCase)) return "Epic Games Launcher";
            if (string.Equals(exeName, "deluge", StringComparison.OrdinalIgnoreCase)) return "Deluge Torrent";
            if (string.Equals(exeName, "Creative Cloud", StringComparison.OrdinalIgnoreCase)) return "Adobe Creative Cloud";

            if (!string.IsNullOrEmpty(tip) && tip.Length >= 2 && !tip.StartsWith("@") && !tip.Contains("\n") && !tip.Contains("\r") && !tip.Contains("?"))
            {
                int dashIdx = tip.IndexOf(" — ");
                if (dashIdx > 2) return tip.Substring(0, dashIdx).Trim();
                int hyphenIdx = tip.IndexOf(" - ");
                if (hyphenIdx > 2) return tip.Substring(0, hyphenIdx).Trim();
                return tip.Trim();
            }

            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                try
                {
                    FileVersionInfo vi = FileVersionInfo.GetVersionInfo(exePath);
                    if (!string.IsNullOrEmpty(vi.FileDescription) && !vi.FileDescription.Contains("?"))
                    {
                        return vi.FileDescription.Trim();
                    }
                }
                catch { }
            }

            return exeName;
        }

    }
}
