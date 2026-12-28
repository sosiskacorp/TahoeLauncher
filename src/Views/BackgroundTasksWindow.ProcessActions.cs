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
        public void RefreshProcessList()
        {
            RefreshTasks();
        }

        public void RefreshTasks()
        {
            UpdateTaskbarToggleText();
            _itemsListPanel.Children.Clear();

            int curSession = 0;
            using (Process self = Process.GetCurrentProcess())
            {
                curSession = self.SessionId;
            }
            Dictionary<string, List<Process>> runningMap = new Dictionary<string, List<Process>>(StringComparer.OrdinalIgnoreCase);

            Process[] allProcs = Process.GetProcesses();
            for (int i = 0; i < allProcs.Length; i++)
            {
                Process p = allProcs[i];
                try
                {
                    if (p.SessionId != curSession) { p.Dispose(); continue; }
                    string pn = p.ProcessName;
                    if (string.IsNullOrEmpty(pn)) { p.Dispose(); continue; }

                    List<Process> pList;
                    if (!runningMap.TryGetValue(pn, out pList))
                    {
                        pList = new List<Process>();
                        runningMap[pn] = pList;
                    }
                    pList.Add(p);
                }
                catch
                {
                    p.Dispose();
                }
            }

            Dictionary<string, BackgroundAppItem> trayApps = new Dictionary<string, BackgroundAppItem>(StringComparer.OrdinalIgnoreCase);

            try
            {
                // 1. Scan real Windows NotifyIconSettings registry
                try
                {
                    using (RegistryKey root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
                    {
                        if (root != null)
                        {
                            string[] subKeys = root.GetSubKeyNames();
                            for (int k = 0; k < subKeys.Length; k++)
                            {
                                using (RegistryKey sk = root.OpenSubKey(subKeys[k]))
                                {
                                    if (sk == null) continue;
                                    string rawPath = (sk.GetValue("ExecutablePath") as string) ?? "";
                                    string tip = (sk.GetValue("InitialTooltip") as string) ?? "";
                                    byte[] iconBytes = sk.GetValue("IconSnapshot") as byte[];

                                    string resolved = ResolveKnownFolder(rawPath);
                                    string exeName = IOPath.GetFileNameWithoutExtension(resolved);
                                    if (string.IsNullOrEmpty(exeName)) continue;

                                    if (string.Equals(exeName, "explorer", StringComparison.OrdinalIgnoreCase) ||
                                        string.Equals(exeName, "MacOSTahoe", StringComparison.OrdinalIgnoreCase) ||
                                        string.Equals(exeName, "Taskmgr", StringComparison.OrdinalIgnoreCase) ||
                                        string.Equals(exeName, "Antigravity", StringComparison.OrdinalIgnoreCase))
                                    {
                                        continue;
                                    }

                                    List<Process> procs;
                                    string trayKey = NormalizeTrayKey(exeName);
                                    BackgroundAppItem existingTray;
                                    if (trayApps.TryGetValue(trayKey, out existingTray))
                                    {
                                        if (string.IsNullOrEmpty(existingTray.TrayTooltip) && !string.IsNullOrEmpty(tip))
                                        {
                                            existingTray.TrayTooltip = tip;
                                            existingTray.DisplayName = FormatFriendlyName(exeName, tip, existingTray.ExePath);
                                        }
                                        if (existingTray.Icon == null && iconBytes != null)
                                        {
                                            existingTray.Icon = ImageFromPngBytes(iconBytes);
                                        }
                                        continue;
                                    }

                                    if (runningMap.TryGetValue(exeName, out procs) && procs.Count > 0)
                                    {
                                        long mem = 0;
                                        int mainPid = procs[0].Id;
                                        List<int> pids = new List<int>(procs.Count);
                                        string liveExePath = File.Exists(resolved) ? resolved : "";
                                        for (int pIdx = 0; pIdx < procs.Count; pIdx++)
                                        {
                                            try
                                            {
                                                pids.Add(procs[pIdx].Id);
                                                mem += procs[pIdx].WorkingSet64 / (1024 * 1024);
                                                if (procs[pIdx].MainWindowHandle != IntPtr.Zero)
                                                {
                                                    mainPid = procs[pIdx].Id;
                                                }
                                                if (string.IsNullOrEmpty(liveExePath))
                                                {
                                                    string safeExe = NativeMethods.GetProcessImagePathSafe((uint)procs[pIdx].Id);
                                                    if (!string.IsNullOrEmpty(safeExe) && File.Exists(safeExe))
                                                    {
                                                        liveExePath = safeExe;
                                                    }
                                                }
                                            }
                                            catch { }
                                        }

                                        string finalExePath = !string.IsNullOrEmpty(liveExePath) ? liveExePath : resolved;
                                        IntPtr bestHwnd = FindBestLiveAppWindow(exeName, pids);
                                        if (bestHwnd != IntPtr.Zero)
                                        {
                                            uint wPid = 0;
                                            NativeMethods.GetWindowThreadProcessId(bestHwnd, out wPid);
                                            if (wPid != 0) mainPid = (int)wPid;
                                        }

                                        ImageSource icon = ImageFromPngBytes(iconBytes);
                                        if (icon == null) icon = ExtractIconFromExe(finalExePath);
                                        if (icon == null && ShellController.Instance != null)
                                        {
                                            icon = ShellController.Instance.ResolveDynamicIcon(exeName, (uint)mainPid);
                                        }

                                        string friendlyName = FormatFriendlyName(exeName, tip, finalExePath);

                                        trayApps[trayKey] = new BackgroundAppItem
                                        {
                                            Pid = mainPid,
                                            Pids = pids,
                                            ProcessName = exeName,
                                            DisplayName = friendlyName,
                                            TrayTooltip = tip,
                                            ExePath = finalExePath,
                                            PackageAumid = ResolveWindowsAppsAumid(finalExePath),
                                            MemoryMb = mem,
                                            Icon = icon,
                                            Hwnd = bestHwnd,
                                            HasVisibleWindow = (bestHwnd != IntPtr.Zero),
                                            IsMinimized = (bestHwnd != IntPtr.Zero && NativeMethods.IsIconic(bestHwnd))
                                        };
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }

                // 2. Also check for active background user utilities
                string[] knownTrayUtilities = new string[] {
                    "MSIAfterburner", "sunshine", "wallpaper32", "wallpaper64", "DCv2",
                    "Fixnet", "AnyDesk", "steam", "Discord", "Telegram", "iMe", "DSX", "vlc",
                    "EpicGamesLauncher", "deluge", "qbittorrent", "Spotify", "RazerSynapse",
                    "LogiOptionsPlus", "Voicemeeter", "ShareX", "Lightshot", "PowerToys"
                };

                for (int u = 0; u < knownTrayUtilities.Length; u++)
                {
                    string utilName = knownTrayUtilities[u];
                    string trayKey = NormalizeTrayKey(utilName);
                    if (trayApps.ContainsKey(trayKey)) continue;

                    List<Process> procs;
                    if (runningMap.TryGetValue(utilName, out procs) && procs.Count > 0)
                    {
                        long mem = 0;
                        int mainPid = procs[0].Id;
                        List<int> pids = new List<int>(procs.Count);
                        string exePath = "";
                        for (int pIdx = 0; pIdx < procs.Count; pIdx++)
                        {
                            try
                            {
                                pids.Add(procs[pIdx].Id);
                                mem += procs[pIdx].WorkingSet64 / (1024 * 1024);
                                if (procs[pIdx].MainWindowHandle != IntPtr.Zero)
                                {
                                    mainPid = procs[pIdx].Id;
                                }
                                if (string.IsNullOrEmpty(exePath))
                                {
                                    exePath = NativeMethods.GetProcessImagePathSafe((uint)procs[pIdx].Id);
                                }
                            }
                            catch { }
                        }

                        IntPtr bestHwnd = FindBestLiveAppWindow(utilName, pids);
                        if (bestHwnd != IntPtr.Zero)
                        {
                            uint wPid = 0;
                            NativeMethods.GetWindowThreadProcessId(bestHwnd, out wPid);
                            if (wPid != 0) mainPid = (int)wPid;
                        }

                        ImageSource icon = ExtractIconFromExe(exePath);
                        if (icon == null && ShellController.Instance != null)
                        {
                            icon = ShellController.Instance.ResolveDynamicIcon(utilName, (uint)mainPid);
                        }

                        string friendly = FormatFriendlyName(utilName, "", exePath);
                        trayApps[trayKey] = new BackgroundAppItem
                        {
                            Pid = mainPid,
                            Pids = pids,
                            ProcessName = utilName,
                            DisplayName = friendly,
                            ExePath = exePath,
                            PackageAumid = ResolveWindowsAppsAumid(exePath),
                            MemoryMb = mem,
                            Icon = icon,
                            Hwnd = bestHwnd,
                            HasVisibleWindow = (bestHwnd != IntPtr.Zero),
                            IsMinimized = (bestHwnd != IntPtr.Zero && NativeMethods.IsIconic(bestHwnd))
                        };
                    }
                }

                List<BackgroundAppItem> list = new List<BackgroundAppItem>(trayApps.Values);
                list.Sort(delegate(BackgroundAppItem a, BackgroundAppItem b)
                {
                    return b.MemoryMb.CompareTo(a.MemoryMb);
                });

                _lastAppsList = list;
                RenderAppsList(list);
            }
            finally
            {
                foreach (List<Process> pList in runningMap.Values)
                {
                    for (int pi = 0; pi < pList.Count; pi++)
                    {
                        try { if (pList[pi] != null) pList[pi].Dispose(); } catch { }
                    }
                }
                runningMap.Clear();
            }
        }


        private static IntPtr FindBestLiveAppWindow(string processName, List<int> pids)
        {
            if (!string.IsNullOrEmpty(processName))
            {
                IntPtr h = ShellController.FindProcessWindow(processName);
                if (h != IntPtr.Zero) return h;

                if (string.Equals(processName, "wallpaper32", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(processName, "wallpaper64", StringComparison.OrdinalIgnoreCase))
                {
                    h = ShellController.FindProcessWindow("wallpaperui");
                    if (h != IntPtr.Zero) return h;
                }
                else if (string.Equals(processName, "nvcontainer", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(processName, "NVDisplay.Container", StringComparison.OrdinalIgnoreCase))
                {
                    h = ShellController.FindProcessWindow("NVIDIA App");
                    if (h != IntPtr.Zero) return h;
                    h = ShellController.FindProcessWindow("nvcplui");
                    if (h != IntPtr.Zero) return h;
                }
                else if (string.Equals(processName, "steam", StringComparison.OrdinalIgnoreCase))
                {
                    h = ShellController.FindProcessWindow("steamwebhelper");
                    if (h != IntPtr.Zero) return h;
                }
            }

            if (pids == null || pids.Count == 0) return IntPtr.Zero;

            HashSet<uint> pidSet = new HashSet<uint>();
            for (int i = 0; i < pids.Count; i++)
            {
                if (pids[i] > 0) pidSet.Add((uint)pids[i]);
            }
            if (pidSet.Count == 0) return IntPtr.Zero;

            IntPtr foundTitled = IntPtr.Zero;
            IntPtr foundUntitled = IntPtr.Zero;
            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lp)
            {
                if (hWnd == IntPtr.Zero || !NativeMethods.IsWindow(hWnd)) return true;
                bool hiddenBySpace = ShellController.Instance != null && ShellController.Instance.IsWindowHiddenBySpaces(hWnd);
                if (!NativeMethods.IsWindowVisible(hWnd) && !hiddenBySpace) return true;

                if (!hiddenBySpace)
                {
                    int cloaked = 0;
                    NativeMethods.DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int));
                    if (cloaked != 0) return true;
                }

                bool coversMon = NativeMethods.CoversWholeMonitor(hWnd);
                if (NativeMethods.GetWindow(hWnd, 4) != IntPtr.Zero && !coversMon) return true;

                int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                if (((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0 ||
                     (exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0) && !coversMon)
                {
                    return true;
                }

                bool isIconic = NativeMethods.IsIconic(hWnd);
                if (!isIconic && !hiddenBySpace && !coversMon)
                {
                    NativeMethods.RECT rc;
                    if (NativeMethods.GetWindowRect(hWnd, out rc))
                    {
                        if (rc.Right - rc.Left < 40 || rc.Bottom - rc.Top < 40) return true;
                    }
                }

                uint pid = 0;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                if (pid == 0) return true;

                string clsName = NativeMethods.GetClassNameSafe(hWnd);
                if (clsName == "CEF-OSC-WIDGET") return true;

                uint hostedPid = ShellController.ResolveHostedAppPid(hWnd, pid, clsName);
                if (!pidSet.Contains(pid) && !pidSet.Contains(hostedPid)) return true;

                string rawTitle = NativeMethods.GetWindowTextSafe(hWnd);
                if (ShellController.IsIgnoredChromiumHelperWindow(clsName, rawTitle, coversMon)) return true;

                if (!string.IsNullOrEmpty(rawTitle))
                {
                    foundTitled = hWnd;
                    return false;
                }
                if (foundUntitled == IntPtr.Zero) foundUntitled = hWnd;
                return true;
            }, IntPtr.Zero);

            return foundTitled != IntPtr.Zero ? foundTitled : foundUntitled;
        }

        private static string ResolveLiveExePath(BackgroundAppItem app)
        {
            if (app == null) return "";
            if (!string.IsNullOrEmpty(app.ExePath) && File.Exists(app.ExePath))
            {
                return app.ExePath;
            }
            if (app.Pids != null)
            {
                for (int i = 0; i < app.Pids.Count; i++)
                {
                    if (app.Pids[i] <= 0) continue;
                    string path = NativeMethods.GetProcessImagePathSafe((uint)app.Pids[i]);
                    if (!string.IsNullOrEmpty(path) && File.Exists(path)) return path;
                }
            }
            if (app.Pid > 0)
            {
                string p = NativeMethods.GetProcessImagePathSafe((uint)app.Pid);
                if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
            }
            return app.ExePath ?? "";
        }

        private void ActivateResolvedWindow(BackgroundAppItem app, IntPtr target)
        {
            if (ShellController.Instance != null)
            {
                ShellController.Instance.RevealWindowForActivation(target);
            }
            bool activated = NativeMethods.TryForceForegroundWindow(target);
            uint pid = 0;
            NativeMethods.GetWindowThreadProcessId(target, out pid);
            if (pid != 0)
            {
                pid = ShellController.ResolveHostedAppPid(target, pid, NativeMethods.GetClassNameSafe(target));
                if (!activated && !NativeMethods.IsCurrentProcessElevated() &&
                    pid != 0 && NativeMethods.IsProcessElevated(pid))
                {
                    if (ShellController.Instance != null)
                    {
                        string label = !string.IsNullOrEmpty(app.DisplayName) ? app.DisplayName : "Приложение";
                        ShellController.Instance.ShowOsd("shield", label + ": окно от админа — перезапустите Tahoe от админа", -1.0);
                    }
                }
                if (ShellController.Instance != null && pid != 0 && pid != ShellController.Instance.SelfPid)
                {
                    ShellController.Instance.NoteWindowActivated(pid, target);
                }
            }
        }

        private static bool IsChromiumOrQtTrayApp(string processName)
        {
            if (string.IsNullOrEmpty(processName)) return false;
            return string.Equals(processName, "chrome", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "msedge", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "brave", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "opera", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "firefox", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "Discord", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "Spotify", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "iMe", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "Telegram", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "YandexMusic", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "Яндекс Музыка", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "steam", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "EpicGamesLauncher", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "Code", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "RobloxPlayerBeta", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsAnyPidElevated(List<int> pids, int mainPid)
        {
            try
            {
                if (pids != null)
                {
                    for (int i = 0; i < pids.Count; i++)
                    {
                        if (pids[i] > 0 && NativeMethods.IsProcessElevated((uint)pids[i])) return true;
                    }
                }
                if (mainPid > 0 && NativeMethods.IsProcessElevated((uint)mainPid)) return true;
            }
            catch { }
            return false;
        }

        private static IntPtr FindStrictHiddenAppFrameWindow(List<int> pids)
        {
            if (pids == null || pids.Count == 0) return IntPtr.Zero;
            HashSet<uint> pidSet = new HashSet<uint>();
            for (int i = 0; i < pids.Count; i++)
            {
                if (pids[i] > 0) pidSet.Add((uint)pids[i]);
            }
            if (pidSet.Count == 0) return IntPtr.Zero;

            const int WS_SYSMENU = 0x00080000;
            const int WS_MINIMIZEBOX = 0x00020000;
            IntPtr found = IntPtr.Zero;
            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lp)
            {
                if (hWnd == IntPtr.Zero || !NativeMethods.IsWindow(hWnd)) return true;
                if (NativeMethods.GetWindow(hWnd, 4) != IntPtr.Zero) return true;

                int cloaked = 0;
                NativeMethods.DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int));
                if (cloaked != 0) return true;

                int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0 ||
                    (exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0)
                {
                    return true;
                }

                int style = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_STYLE);
                bool hasFrameBits = ((style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION) ||
                                    ((style & WS_SYSMENU) != 0) ||
                                    ((style & WS_MINIMIZEBOX) != 0);
                if (!hasFrameBits) return true;

                uint pid = 0;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                if (pid == 0 || !pidSet.Contains(pid)) return true;

                string clsName = NativeMethods.GetClassNameSafe(hWnd);
                if (clsName.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase) ||
                    clsName == "IME" || clsName == "MSCTFIME UI" ||
                    clsName.IndexOf("GDI+", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    clsName == "CEF-OSC-WIDGET" || clsName == "ApplicationFrameWindow" ||
                    clsName == "tooltips_class32" ||
                    clsName.IndexOf("ToolSaveBits", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                string title = NativeMethods.GetWindowTextSafe(hWnd);
                if (string.IsNullOrEmpty(title) ||
                    string.Equals(title.Trim(), "Hidden Window", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (!NativeMethods.IsIconic(hWnd))
                {
                    NativeMethods.RECT rc;
                    if (NativeMethods.GetWindowRect(hWnd, out rc))
                    {
                        if (rc.Right - rc.Left < 240 || rc.Bottom - rc.Top < 160) return true;
                    }
                }

                found = hWnd;
                return false;
            }, IntPtr.Zero);
            return found;
        }

        public static string DescribeRestoreAction(BackgroundAppItem app)
        {
            if (app == null) return "NONE";

            IntPtr target = FindBestLiveAppWindow(app.ProcessName, app.Pids);
            if (target != IntPtr.Zero)
            {
                return "WINDOW:" + target.ToInt64().ToString(CultureInfo.InvariantCulture);
            }

            string liveExePath = ResolveLiveExePath(app);
            string aumid = !string.IsNullOrEmpty(app.PackageAumid) ? app.PackageAumid : ResolveWindowsAppsAumid(liveExePath);
            string specialCmd;
            string specialArgs;
            if (ResolveSpecialLaunchTarget(app.ProcessName, liveExePath, aumid, out specialCmd, out specialArgs))
            {
                if (string.Equals(specialCmd, "@tray-context", StringComparison.OrdinalIgnoreCase))
                {
                    return "TRAY_CONTEXT:" + (!string.IsNullOrEmpty(app.TrayTooltip) ? app.TrayTooltip : app.DisplayName);
                }
                if (string.Equals(specialCmd, "@native-tray", StringComparison.OrdinalIgnoreCase))
                {
                    return "TRAY_OVERFLOW:" + specialArgs;
                }
                return "SPECIAL:" + specialCmd + (string.IsNullOrEmpty(specialArgs) ? "" : (" " + specialArgs));
            }

            if (!IsChromiumOrQtTrayApp(app.ProcessName))
            {
                if (!NativeMethods.IsCurrentProcessElevated() &&
                    IsAnyPidElevated(app.Pids, app.Pid) &&
                    string.Equals(app.ProcessName, "MSIAfterburner", StringComparison.OrdinalIgnoreCase))
                {
                    return "TRAY_INVOKE:ELEVATED_MSI_AFTERBURNER";
                }

                IntPtr hiddenFrame = FindStrictHiddenAppFrameWindow(app.Pids);
                if (hiddenFrame != IntPtr.Zero)
                {
                    return "HIDDEN_FRAME:" + hiddenFrame.ToInt64().ToString(CultureInfo.InvariantCulture);
                }
            }

            if (!string.IsNullOrEmpty(liveExePath) && File.Exists(liveExePath))
            {
                if (string.Equals(app.ProcessName, "MSIAfterburner", StringComparison.OrdinalIgnoreCase) &&
                    !NativeMethods.IsCurrentProcessElevated())
                {
                    return "TRAY_INVOKE:ELEVATED_MSI_AFTERBURNER";
                }
                return "EXE:" + liveExePath;
            }

            return "TRAY_OVERFLOW:" + app.DisplayName;
        }

        private void ActivateViaTrayOrFallback(BackgroundAppItem app, bool contextMenu, string fallbackOsdMessage)
        {
            if (app == null)
            {
                OpenNativeTraySafely(fallbackOsdMessage);
                return;
            }

            List<int> pidsCopy = app.Pids != null ? new List<int>(app.Pids) : new List<int>();
            string procName = app.ProcessName ?? "";
            string dispName = app.DisplayName ?? "";
            string tip = app.TrayTooltip ?? "";
            Dispatcher uiDisp = Dispatcher;

            ThreadPool.QueueUserWorkItem(delegate
            {
                // 1. Direct zero-taskbar trigger (e.g. fyne.io/systray SystrayClass apps like net-merge)
                if (TrayIconHelper.TryTriggerDirectTrayIcon(pidsCopy, procName, contextMenu))
                {
                    return;
                }

                // 2. Fallback to UIA + temporary native tray activation for arbitrary tray apps
                bool prepared = false;
                if (uiDisp != null && !uiDisp.HasShutdownStarted)
                {
                    try
                    {
                        uiDisp.Invoke(new Action(delegate
                        {
                            bool hideEnabled = (ShellController.Instance != null &&
                                                ShellController.Instance.Config != null &&
                                                ShellController.Instance.Config.HideWindowsTaskbar);
                            bool alreadyShown = (ShellController.Instance != null && ShellController.Instance.TaskbarTemporarilyShown);
                            bool shouldAutoHide = hideEnabled && !alreadyShown;

                            if (hideEnabled && ShellController.Instance != null)
                            {
                                ShellController.Instance.TaskbarTemporarilyShown = true;
                            }
                            Interlocked.Increment(ref _trayActivationDepth);
                            if (shouldAutoHide)
                            {
                                StartTrayAutoHideWatcher();
                            }
                            prepared = true;
                        }));
                    }
                    catch { }
                }

                if (!prepared)
                {
                    Interlocked.Increment(ref _trayActivationDepth);
                }

                bool ok = false;
                try
                {
                    ok = TrayIconHelper.TryActivateTrayIcon(procName, dispName, tip, contextMenu);
                }
                catch
                {
                    ok = false;
                }
                finally
                {
                    _trayPeekStartedUtc = DateTime.UtcNow;
                    if (Interlocked.Decrement(ref _trayActivationDepth) < 0)
                    {
                        Interlocked.Exchange(ref _trayActivationDepth, 0);
                    }
                }

                if (!ok && uiDisp != null && !uiDisp.HasShutdownStarted)
                {
                    try
                    {
                        uiDisp.BeginInvoke(new Action(delegate
                        {
                            OpenNativeTraySafely(fallbackOsdMessage, true);
                        }));
                    }
                    catch { }
                }
            });
        }

        private void RestoreBackgroundApp(BackgroundAppItem app)
        {
            if (app == null) return;
            TrayIconHelper.PreGrantForegroundForDirectTray(app.Pids, app.ProcessName);
            _isClosing = false;
            Hide();
            try
            {
                // Tier 1: live visible or space-hidden window across all matching process PIDs / companion UI
                IntPtr target = FindBestLiveAppWindow(app.ProcessName, app.Pids);
                if (target != IntPtr.Zero)
                {
                    ActivateResolvedWindow(app, target);
                    return;
                }

                // Tier 2: special tray-only / daemon / URI / split-UI / MSIX launch targets
                string liveExePath = ResolveLiveExePath(app);
                string aumid = !string.IsNullOrEmpty(app.PackageAumid) ? app.PackageAumid : ResolveWindowsAppsAumid(liveExePath);
                string specialCmd;
                string specialArgs;
                if (ResolveSpecialLaunchTarget(app.ProcessName, liveExePath, aumid, out specialCmd, out specialArgs))
                {
                    if (string.Equals(specialCmd, "@tray-context", StringComparison.OrdinalIgnoreCase))
                    {
                        ActivateViaTrayOrFallback(app, true, specialArgs);
                    }
                    else if (string.Equals(specialCmd, "@native-tray", StringComparison.OrdinalIgnoreCase))
                    {
                        ActivateViaTrayOrFallback(app, false, specialArgs);
                    }
                    else
                    {
                        ShellController.RunProcess(specialCmd, specialArgs);
                    }
                    return;
                }

                // Tier 3: strict hidden framed UI window (non-Chromium/Qt tray apps like DSX / Afterburner / AnyDesk)
                if (!IsChromiumOrQtTrayApp(app.ProcessName))
                {
                    if (!NativeMethods.IsCurrentProcessElevated() &&
                        IsAnyPidElevated(app.Pids, app.Pid) &&
                        string.Equals(app.ProcessName, "MSIAfterburner", StringComparison.OrdinalIgnoreCase))
                    {
                        ActivateViaTrayOrFallback(app, false, "MSI Afterburner (от админа): откройте в трее или перезапустите Tahoe от админа");
                        return;
                    }

                    IntPtr hiddenFrame = FindStrictHiddenAppFrameWindow(app.Pids);
                    if (hiddenFrame != IntPtr.Zero)
                    {
                        int swCmd = NativeMethods.IsIconic(hiddenFrame) ? NativeMethods.SW_RESTORE : NativeMethods.SW_SHOW;
                        NativeMethods.ShowWindowAsync(hiddenFrame, swCmd);
                        ActivateResolvedWindow(app, hiddenFrame);
                        if (NativeMethods.IsWindowVisible(hiddenFrame))
                        {
                            return;
                        }
                    }
                }

                // Tier 4: re-launch single-instance GUI executable so it pops its own tray window
                if (!string.IsNullOrEmpty(liveExePath) && File.Exists(liveExePath))
                {
                    if (string.Equals(app.ProcessName, "MSIAfterburner", StringComparison.OrdinalIgnoreCase) &&
                        !NativeMethods.IsCurrentProcessElevated())
                    {
                        ActivateViaTrayOrFallback(app, false, "MSI Afterburner (от админа): откройте в трее или перезапустите Tahoe от админа");
                        return;
                    }
                    ShellController.RunProcess(liveExePath, "");
                    return;
                }

                // Tier 5: fallback via direct UIA tray activation or Windows tray overflow
                ActivateViaTrayOrFallback(app, false, (!string.IsNullOrEmpty(app.DisplayName) ? app.DisplayName : "Программа") + ": выберите значок в системном трее");
            }
            catch { }
        }

        private void KillBackgroundApp(BackgroundAppItem app)
        {
            if (app == null) return;
            int killed = 0;
            bool accessDenied = false;
            try
            {
                if (!string.IsNullOrEmpty(app.ProcessName))
                {
                    Process[] procs = Process.GetProcessesByName(app.ProcessName);
                    for (int i = 0; i < procs.Length; i++)
                    {
                        try
                        {
                            procs[i].Kill();
                            killed++;
                        }
                        catch (Win32Exception)
                        {
                            accessDenied = true;
                        }
                        catch (UnauthorizedAccessException)
                        {
                            accessDenied = true;
                        }
                        catch { }
                        finally { try { procs[i].Dispose(); } catch { } }
                    }
                }
                else
                {
                    using (Process p = Process.GetProcessById(app.Pid))
                    {
                        p.Kill();
                        killed++;
                    }
                }
            }
            catch (Win32Exception)
            {
                accessDenied = true;
            }
            catch (UnauthorizedAccessException)
            {
                accessDenied = true;
            }
            catch { }

            if (killed == 0 && accessDenied && !NativeMethods.IsCurrentProcessElevated() && ShellController.Instance != null)
            {
                string label = !string.IsNullOrEmpty(app.DisplayName) ? app.DisplayName : "процесс";
                ShellController.Instance.ShowOsd("shield", "Нет прав для завершения " + label + " — запустите Tahoe от админа", -1.0);
            }

            DispatcherTimer delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            delay.Tick += delegate
            {
                delay.Stop();
                if (IsVisible) RefreshTasks();
            };
            delay.Start();
        }
    }
}
