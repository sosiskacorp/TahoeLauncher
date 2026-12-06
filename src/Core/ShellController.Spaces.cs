using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using IOPath = System.IO.Path;
using WpfPath = System.Windows.Shapes.Path;

namespace MacOSTahoe
{
    public partial class ShellController
    {
        public void ToggleStageManager()
        {
            if (StageManager == null) StageManager = new StageManagerWindow();
            Config.EnableStageManager = !Config.EnableStageManager;
            SaveConfig();
            if (Config.EnableStageManager)
            {
                StageManager.StartPoll();
                StageManager.RefreshShelf();
                StageManager.Show();
                if (ActiveStageGroup != null && ActiveStageGroup.Windows.Count > 0 && Config.StageManagerAutoCenter)
                {
                    CenterWindowOnStage(ActiveStageGroup.Windows[0].Hwnd);
                }
            }
            else
            {
                StageManager.StopPoll();
                StageManager.Hide();
                RestoreAllStageWindows();
            }
            if (ControlCenter != null && ControlCenter.IsVisible)
            {
                ControlCenter.RefreshState();
            }
        }

        public void RestoreAllStageWindows()
        {
            try
            {
                IsStageDesktopRevealed = false;
                ActiveStageGroup = null;
                MergedStageWindows.Clear();

                // 1. Restore all windows specifically minimized by Stage Manager
                foreach (IntPtr h in _stageMinimizedWindows)
                {
                    if (h != IntPtr.Zero && NativeMethods.IsWindow(h) && NativeMethods.IsIconic(h))
                    {
                        NativeMethods.ShowWindow(h, NativeMethods.SW_RESTORE);
                    }
                }
                _stageMinimizedWindows.Clear();

                foreach (IntPtr h in _revealedStageWindows)
                {
                    if (h != IntPtr.Zero && NativeMethods.IsWindow(h) && NativeMethods.IsIconic(h))
                    {
                        NativeMethods.ShowWindow(h, NativeMethods.SW_RESTORE);
                    }
                }
                _revealedStageWindows.Clear();

                // 2. Restore original bounds for windows resized/centered by Stage Manager
                foreach (KeyValuePair<IntPtr, NativeMethods.RECT> kv in _stageOriginalBounds)
                {
                    IntPtr h = kv.Key;
                    NativeMethods.RECT r = kv.Value;
                    if (h != IntPtr.Zero && NativeMethods.IsWindow(h))
                    {
                        int w = r.Right - r.Left;
                        int hgt = r.Bottom - r.Top;
                        if (w > 100 && hgt > 100)
                        {
                            NativeMethods.MoveWindow(h, r.Left, r.Top, w, hgt, true);
                        }
                    }
                }
                _stageOriginalBounds.Clear();
            }
            catch { }
        }

        public List<StageGroup> RefreshStageGroups()
        {
            List<OpenWindowEntry> openWins = GetOpenApplicationWindows();
            List<StageGroup> groups = new List<StageGroup>();

            for (int i = MergedStageWindows.Count - 1; i >= 0; i--)
            {
                List<IntPtr> list = MergedStageWindows[i];
                for (int j = list.Count - 1; j >= 0; j--)
                {
                    if (!NativeMethods.IsWindow(list[j])) list.RemoveAt(j);
                }
                if (list.Count <= 1) MergedStageWindows.RemoveAt(i);
            }

            HashSet<IntPtr> processed = new HashSet<IntPtr>();

            for (int i = 0; i < MergedStageWindows.Count; i++)
            {
                List<IntPtr> list = MergedStageWindows[i];
                StageGroup g = new StageGroup();
                g.Id = "merged_" + i.ToString();
                for (int j = 0; j < openWins.Count; j++)
                {
                    if (list.Contains(openWins[j].Hwnd))
                    {
                        g.Windows.Add(openWins[j]);
                        processed.Add(openWins[j].Hwnd);
                    }
                }
                if (g.Windows.Count > 0)
                {
                    g.Title = g.Windows[0].AppTitle;
                    g.ProcessName = g.Windows[0].ProcessName;
                    g.Icon = g.Windows[0].Icon != null ? g.Windows[0].Icon : DefaultAppIcon;
                    groups.Add(g);
                }
            }

            if (Config.StageManagerGroupSameApp)
            {
                Dictionary<string, StageGroup> byApp = new Dictionary<string, StageGroup>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < openWins.Count; i++)
                {
                    OpenWindowEntry w = openWins[i];
                    if (processed.Contains(w.Hwnd)) continue;

                    string key = !string.IsNullOrEmpty(w.ProcessName) ? w.ProcessName : w.AppTitle;
                    StageGroup g;
                    if (!byApp.TryGetValue(key, out g))
                    {
                        g = new StageGroup();
                        g.Id = "app_" + key;
                        g.Title = w.AppTitle;
                        g.ProcessName = w.ProcessName;
                        g.Icon = w.Icon != null ? w.Icon : DefaultAppIcon;
                        byApp[key] = g;
                        groups.Add(g);
                    }
                    g.Windows.Add(w);
                    processed.Add(w.Hwnd);
                }
            }
            else
            {
                for (int i = 0; i < openWins.Count; i++)
                {
                    OpenWindowEntry w = openWins[i];
                    if (processed.Contains(w.Hwnd)) continue;

                    StageGroup g = new StageGroup();
                    g.Id = "win_" + w.Hwnd.ToString();
                    g.Title = w.AppTitle;
                    g.ProcessName = w.ProcessName;
                    g.Icon = w.Icon != null ? w.Icon : DefaultAppIcon;
                    g.Windows.Add(w);
                    groups.Add(g);
                    processed.Add(w.Hwnd);
                }
            }

            IntPtr fg = NativeMethods.GetForegroundWindow();
            ActiveStageGroup = null;
            for (int i = 0; i < groups.Count; i++)
            {
                if (groups[i].HasHwnd(fg))
                {
                    ActiveStageGroup = groups[i];
                    break;
                }
            }

            CurrentStageGroups = groups;
            return groups;
        }

        public void SwitchToStageGroup(StageGroup target)
        {
            if (target == null) return;
            IsStageDesktopRevealed = false;

            for (int i = 0; i < CurrentStageGroups.Count; i++)
            {
                StageGroup other = CurrentStageGroups[i];
                if (other != target)
                {
                    for (int j = 0; j < other.Windows.Count; j++)
                    {
                        IntPtr h = other.Windows[j].Hwnd;
                        if (!target.HasHwnd(h) && NativeMethods.IsWindow(h))
                        {
                            if (!NativeMethods.IsIconic(h))
                            {
                                NativeMethods.RECT r;
                                if (NativeMethods.GetWindowRect(h, out r) && !_stageOriginalBounds.ContainsKey(h))
                                {
                                    _stageOriginalBounds[h] = r;
                                }
                                _stageMinimizedWindows.Add(h);
                                NativeMethods.ShowWindow(h, NativeMethods.SW_SHOWMINIMIZED);
                            }
                        }
                    }
                }
            }

            for (int i = 0; i < target.Windows.Count; i++)
            {
                IntPtr h = target.Windows[i].Hwnd;
                if (NativeMethods.IsWindow(h))
                {
                    NativeMethods.ForceForegroundWindow(h);
                }
            }

            if (Config.StageManagerAutoCenter && target.Windows.Count == 1)
            {
                CenterWindowOnStage(target.Windows[0].Hwnd);
            }

            ActiveStageGroup = target;
            if (StageManager != null) StageManager.RefreshShelf();
        }

        public void AddGroupToActiveStage(StageGroup group)
        {
            if (group == null) return;
            IsStageDesktopRevealed = false;

            if (ActiveStageGroup == null || ActiveStageGroup.Windows.Count == 0)
            {
                SwitchToStageGroup(group);
                return;
            }

            List<IntPtr> merged = null;
            for (int i = 0; i < MergedStageWindows.Count; i++)
            {
                if (MergedStageWindows[i].Contains(ActiveStageGroup.Windows[0].Hwnd))
                {
                    merged = MergedStageWindows[i];
                    break;
                }
            }
            if (merged == null)
            {
                merged = new List<IntPtr>();
                for (int i = 0; i < ActiveStageGroup.Windows.Count; i++)
                {
                    merged.Add(ActiveStageGroup.Windows[i].Hwnd);
                }
                MergedStageWindows.Add(merged);
            }

            for (int i = 0; i < group.Windows.Count; i++)
            {
                IntPtr h = group.Windows[i].Hwnd;
                if (!merged.Contains(h)) merged.Add(h);
                if (NativeMethods.IsWindow(h))
                {
                    NativeMethods.ForceForegroundWindow(h);
                }
            }

            RefreshStageGroups();
            if (StageManager != null) StageManager.RefreshShelf();
        }

        public void CycleStageGroupWindows(StageGroup group)
        {
            if (group == null || group.Windows.Count <= 1) return;
            OpenWindowEntry first = group.Windows[0];
            group.Windows.RemoveAt(0);
            group.Windows.Add(first);

            IntPtr topHwnd = group.Windows[0].Hwnd;
            if (NativeMethods.IsWindow(topHwnd))
            {
                if (NativeMethods.IsIconic(topHwnd)) NativeMethods.ShowWindow(topHwnd, NativeMethods.SW_RESTORE);
                NativeMethods.SetForegroundWindow(topHwnd);
                NativeMethods.SwitchToThisWindow(topHwnd, false);
            }
            if (StageManager != null) StageManager.RefreshShelf();
        }

        public void HideActiveStageToDesktop()
        {
            if (ActiveStageGroup == null) return;
            IsStageDesktopRevealed = !IsStageDesktopRevealed;

            if (IsStageDesktopRevealed)
            {
                _revealedStageWindows.Clear();
                for (int i = 0; i < ActiveStageGroup.Windows.Count; i++)
                {
                    IntPtr h = ActiveStageGroup.Windows[i].Hwnd;
                    if (NativeMethods.IsWindow(h) && !NativeMethods.IsIconic(h))
                    {
                        _revealedStageWindows.Add(h);
                        NativeMethods.ShowWindow(h, NativeMethods.SW_SHOWMINIMIZED);
                    }
                }
            }
            else
            {
                for (int i = 0; i < ActiveStageGroup.Windows.Count; i++)
                {
                    IntPtr h = ActiveStageGroup.Windows[i].Hwnd;
                    if (NativeMethods.IsWindow(h))
                    {
                        NativeMethods.ShowWindow(h, NativeMethods.SW_RESTORE);
                        NativeMethods.SetForegroundWindow(h);
                    }
                }
                _revealedStageWindows.Clear();
            }
            if (StageManager != null) StageManager.RefreshShelf();
        }

        public void CenterWindowOnStage(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd) || !Config.EnableStageManager) return;
            if (!Config.StageManagerAutoCenter) return;
            if (NativeMethods.IsZoomed(hwnd)) return;

            NativeMethods.RECT work = SnapHelper.GetPrimaryWorkAreaPixels();
            double dpi = NativeMethods.GetDpiScale(TopBar);
            int topPx = (Config.ShowTopBar && TopBar != null && work.Top == 0) ? (int)Math.Round(32.0 * dpi) : 0;
            int dockPx = (Config.ShowDock && !Config.DockAutoHide && Dock != null) ? (int)Math.Round(76.0 * dpi) : 0;
            int leftShelfPx = (!Config.StageManagerAutoHide) ? (int)Math.Round(148.0 * dpi) : 0;

            int workW = Math.Max(400, work.Right - work.Left);
            int workH = Math.Max(300, work.Bottom - work.Top);
            int usableW = Math.Max(400, workW - leftShelfPx);
            int usableH = Math.Max(300, workH - topPx - dockPx);

            NativeMethods.RECT r;
            if (NativeMethods.GetWindowRect(hwnd, out r))
            {
                if (!_stageOriginalBounds.ContainsKey(hwnd))
                {
                    _stageOriginalBounds[hwnd] = r;
                }
                int currentW = r.Right - r.Left;
                int currentH = r.Bottom - r.Top;

                int targetW = Math.Min(currentW, (int)(usableW * 0.92));
                int targetH = Math.Min(currentH, (int)(usableH * 0.94));
                if (targetW < 400) targetW = (int)(usableW * 0.78);
                if (targetH < 300) targetH = (int)(usableH * 0.84);

                int targetX = work.Left + leftShelfPx + (usableW - targetW) / 2;
                int targetY = work.Top + topPx + (usableH - targetH) / 2;

                NativeMethods.MoveWindow(hwnd, targetX, targetY, targetW, targetH, true);
            }
        }


        public void StartSplitViewWithPicker(IntPtr firstHwnd, bool isLeft)
        {
            if (firstHwnd == IntPtr.Zero || !NativeMethods.IsWindow(firstHwnd))
            {
                firstHwnd = LastExternalForegroundHwnd;
            }
            if (firstHwnd == IntPtr.Zero || !NativeMethods.IsWindow(firstHwnd)) return;

            RevealWindowForActivation(firstHwnd);
            if (NativeMethods.IsIconic(firstHwnd) || NativeMethods.IsZoomed(firstHwnd))
                NativeMethods.ShowWindow(firstHwnd, NativeMethods.SW_RESTORE);

            NativeMethods.RECT work = SnapHelper.GetPrimaryWorkAreaPixels();
            int totalW = Math.Max(400, work.Right - work.Left);
            int halfW = totalW / 2;
            int h = Math.Max(200, work.Bottom - work.Top);
            int x = isLeft ? work.Left : (work.Left + halfW);
            int w = isLeft ? halfW : (totalW - halfW);
            NativeMethods.MoveWindow(firstHwnd, x, work.Top, w, h, true);
            NativeMethods.ForceForegroundWindow(firstHwnd);

            if (SplitViewPicker == null) SplitViewPicker = new SplitViewPickerWindow();
            SplitViewPicker.ShowPicker(firstHwnd, isLeft);
        }

        public void EnterSplitView(IntPtr leftHwnd, IntPtr rightHwnd, double ratio)
        {
            if (SplitViewPicker != null && SplitViewPicker.IsVisible) SplitViewPicker.Hide();
            if (BackgroundTasks != null && BackgroundTasks.IsVisible) BackgroundTasks.Hide();
            if (leftHwnd == IntPtr.Zero || rightHwnd == IntPtr.Zero || leftHwnd == rightHwnd) return;

            if (SplitViewDivider == null) SplitViewDivider = new SplitViewDividerWindow();
            SplitViewDivider.StartSplitView(leftHwnd, rightHwnd, ratio);
        }

        public void ExitSplitView()
        {
            if (SplitViewPicker != null && SplitViewPicker.IsVisible) SplitViewPicker.Hide();
            if (BackgroundTasks != null && BackgroundTasks.IsVisible) BackgroundTasks.Hide();
            if (SplitViewDivider != null)
            {
                SplitViewDivider.StopSplitView();
            }
        }

        public void SnapActiveWindow(bool left)
        {
            if (left) SnapHelper.SnapLeft();
            else SnapHelper.SnapRight();
        }

        public void CreateNewSpace()
        {
            if (Config.Spaces == null) Config.Spaces = new List<string>();
            if (Config.SpaceWallpapers == null) Config.SpaceWallpapers = new List<string>();
            Config.Spaces.Add("Рабочий стол " + (Config.Spaces.Count + 1));
            Config.SpaceWallpapers.Add("");
            SaveConfig();
            SwitchToSpace(Config.Spaces.Count - 1);
        }

        public void SwitchToSpace(int index)
        {
            if (index < 0) index = 0;
            int spaceCount = (Config.Spaces != null && Config.Spaces.Count > 0) ? Config.Spaces.Count : 1;
            if (index >= spaceCount) return;

            int previous = Config.CurrentSpaceIndex;
            if (previous < 0 || previous >= spaceCount) previous = 0;
            if (previous == index) return;

            Config.CurrentSpaceIndex = index;
            SaveConfig();

            ApplySpaceVisibility(index, previous);

            if (Config.SpaceWallpapers != null && index < Config.SpaceWallpapers.Count)
            {
                string wp = Config.SpaceWallpapers[index];
                if (!string.IsNullOrEmpty(wp) && File.Exists(wp)) ApplyWallpaperFile(wp);
            }

            ShowOsd("spaces", "Пространство " + (index + 1).ToString(CultureInfo.InvariantCulture), -1.0);
        }

        // ------------------------------------------------------------------ spaces
        // Windows' virtual desktops cannot be driven from an app on this build: the OS
        // ignores synthetic Win+Ctrl+Arrow (verified with the shell stopped as well), and the
        // undocumented IVirtualDesktopManagerInternal interface changes on every build.
        // Spaces are therefore implemented here: every top-level window belongs to exactly one
        // space, and switching a space hides the windows of the other spaces.

        private static bool IsSpaceManagedClass(string cls)
        {
            switch (cls)
            {
                case "Progman":
                case "WorkerW":
                case "Shell_TrayWnd":
                case "Shell_SecondaryTrayWnd":
                case "Windows.UI.Core.CoreWindow":
                case "ApplicationManager_DesktopShellWindow":
                case "MultitaskingViewFrame":
                case "XamlExplorerHostIslandWindow":
                case "ForegroundStaging":
                case "TaskListThumbnailWnd":
                case "TahoeOverlayHost":
                    return true;
            }
            return false;
        }

        /// <summary>Shows every window this shell hid for a space (used on shutdown).</summary>
        public void RestoreAllSpaceWindows()
        {
            List<IntPtr> handles = new List<IntPtr>(_hiddenBySpaceManager.Keys);
            for (int i = 0; i < handles.Count; i++)
            {
                IntPtr h = handles[i];
                HiddenSpaceWindow state = _hiddenBySpaceManager[h];
                if (h == IntPtr.Zero || !NativeMethods.IsWindow(h)) continue;
                uint pid;
                NativeMethods.GetWindowThreadProcessId(h, out pid);
                if (pid == state.Pid)
                {
                    NativeMethods.ShowWindow(h,
                        state.Iconic ? NativeMethods.SW_SHOWMINNOACTIVE : NativeMethods.SW_SHOWNOACTIVATE);
                }
            }
            _hiddenBySpaceManager.Clear();
            WindowSpaceMap.Clear();
            PersistHiddenSpaceWindows();
        }

        /// <summary>
        /// Window handles hidden by a space switch are written to disk so that a crash cannot
        /// leave the user's applications invisible: the next shell instance shows them again.
        /// </summary>
        private void PersistHiddenSpaceWindows()
        {
            try
            {
                string path = NativeMethods.SpaceHiddenStateFilePath;
                if (_hiddenBySpaceManager.Count == 0)
                {
                    if (File.Exists(path)) File.Delete(path);
                    return;
                }
                string dir = IOPath.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<IntPtr, HiddenSpaceWindow> kv in _hiddenBySpaceManager)
                {
                    sb.Append(kv.Key.ToInt64()).Append(';')
                      .Append(kv.Value.Pid).Append(';')
                      .Append(kv.Value.Iconic ? '1' : '0').Append('\n');
                }
                File.WriteAllText(path, sb.ToString());
            }
            catch { }
        }

        private void RestorePersistedHiddenWindows()
        {
            NativeMethods.RestorePersistedSpaceWindows();
        }

        /// <summary>True when the shell hid this window because it lives on another space.</summary>
        public bool IsWindowHiddenBySpaces(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            if (!NativeMethods.IsWindow(hwnd))
            {
                _hiddenBySpaceManager.Remove(hwnd);
                return false;
            }
            return _hiddenBySpaceManager.ContainsKey(hwnd);
        }

        /// <summary>
        /// Top-level windows of one process, in z-order, using the same inclusion rules as
        /// Alt+Tab. Used by Alt+` (Cmd+` on macOS) to cycle windows of the current app.
        /// </summary>
        public List<IntPtr> GetAppWindows(uint pid)
        {
            List<IntPtr> list = new List<IntPtr>();
            if (pid == 0) return list;

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!NativeMethods.IsWindowVisible(hWnd)) return true;

                int cloaked = 0;
                NativeMethods.DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int));
                if (cloaked != 0) return true;

                uint wpid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out wpid);
                if (wpid != pid) return true;

                int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                bool toolWindow = (exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0;
                bool ownedWindow = NativeMethods.GetWindow(hWnd, 4) != IntPtr.Zero;
                if ((toolWindow || ownedWindow) && !NativeMethods.CoversWholeMonitor(hWnd)) return true;

                string cls = NativeMethods.GetClassNameSafe(hWnd);
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                    cls == "Shell_SecondaryTrayWnd" || cls == "Windows.UI.Core.CoreWindow" ||
                    cls == "ApplicationFrameWindow" || cls == "CEF-OSC-WIDGET")
                    return true;

                list.Add(hWnd);
                return true;
            }, IntPtr.Zero);

            return list;
        }

        /// <summary>
        /// Cmd+` / Cmd+Shift+` equivalent: bring the next (or previous) window of the *current*
        /// application to the front. Different from Alt+Tab, which switches between apps.
        /// </summary>
        public void CycleWindowsOfCurrentApp(bool backward)
        {
            try
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero) return;

                uint pid;
                NativeMethods.GetWindowThreadProcessId(fg, out pid);
                if (pid == 0 || pid == SelfPid) return;

                string cls = NativeMethods.GetClassNameSafe(fg);
                // UWP frames and browser overlay surfaces do not expose sibling top-level
                // windows; there is nothing to cycle there.
                if (cls == "ApplicationFrameWindow" || cls == "Windows.UI.Core.CoreWindow" ||
                    cls == "CEF-OSC-WIDGET")
                    return;

                List<IntPtr> wins = GetAppWindows(pid);
                if (wins.Count < 2) return;

                int idx = wins.IndexOf(fg);
                int target;
                if (idx < 0) target = backward ? wins.Count - 1 : 0;
                else if (backward) target = (idx - 1 + wins.Count) % wins.Count;
                else target = (idx + 1) % wins.Count;

                IntPtr hwnd = wins[target];
                RevealWindowForActivation(hwnd);
                NativeMethods.ForceForegroundWindow(hwnd);
                NoteWindowActivated(pid, hwnd);
            }
            catch { }
        }

        /// <summary>
        /// Makes a window visible before it is activated: switches to its space when needed.
        /// Alt+Tab must be able to reach applications that live on another space.
        /// </summary>
        public void RevealWindowForActivation(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int space;
                if (WindowSpaceMap.TryGetValue(hwnd, out space) && space != Config.CurrentSpaceIndex)
                {
                    SwitchToSpace(space);
                }
                HiddenSpaceWindow state;
                if (_hiddenBySpaceManager.TryGetValue(hwnd, out state))
                {
                    _hiddenBySpaceManager.Remove(hwnd);
                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                    if (pid == state.Pid)
                    {
                        NativeMethods.ShowWindow(hwnd,
                            state.Iconic ? NativeMethods.SW_SHOWMINNOACTIVE : NativeMethods.SW_SHOWNOACTIVATE);
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// Hides the windows that do not belong to <paramref name="targetSpace"/> and brings back
        /// the ones that do. Windows seen for the first time are attributed to the space the user
        /// is leaving, i.e. the space they were opened on.
        /// </summary>
        public void ApplySpaceVisibility(int targetSpace, int previousSpace)
        {
            if (_spaceSwitchInProgress) return;
            _spaceSwitchInProgress = true;
            try
            {
                int selfPid = (int)SelfPid;

                NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    if (hWnd == IntPtr.Zero || !NativeMethods.IsWindow(hWnd)) return true;
                    if (NativeMethods.GetWindow(hWnd, 4) != IntPtr.Zero) return true; // owned popup

                    int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                    if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0) return true;

                    if (IsSpaceManagedClass(NativeMethods.GetClassNameSafe(hWnd))) return true;

                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                    if ((int)pid == selfPid) return true;

                    int cloaked = 0;
                    NativeMethods.DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int));
                    if (cloaked != 0) return true;

                    bool visible = NativeMethods.IsWindowVisible(hWnd);
                    int space;
                    bool known = WindowSpaceMap.TryGetValue(hWnd, out space);
                    if (!known)
                    {
                        // Invisible windows we never hid may be tray/minimised helpers; leave them.
                        if (!visible) return true;
                        space = previousSpace;
                        WindowSpaceMap[hWnd] = space;
                    }

                    int pinned = GetAppSpaceAssignment(NativeMethods.GetProcessNameSafe(pid));
                    if (pinned == -1)
                    {
                        space = targetSpace;
                        WindowSpaceMap[hWnd] = targetSpace;
                    }
                    else if (pinned >= 0 && pinned != space)
                    {
                        space = pinned;
                        WindowSpaceMap[hWnd] = space;
                    }

                    if (space == targetSpace)
                    {
                        HiddenSpaceWindow state;
                        if (_hiddenBySpaceManager.TryGetValue(hWnd, out state))
                        {
                            _hiddenBySpaceManager.Remove(hWnd);
                            if (state.Pid == pid)
                            {
                                NativeMethods.ShowWindow(hWnd,
                                    state.Iconic ? NativeMethods.SW_SHOWMINNOACTIVE : NativeMethods.SW_SHOWNOACTIVATE);
                            }
                        }
                    }
                    else if (visible && !_hiddenBySpaceManager.ContainsKey(hWnd))
                    {
                        _hiddenBySpaceManager[hWnd] = new HiddenSpaceWindow
                        {
                            Pid = pid,
                            Iconic = NativeMethods.IsIconic(hWnd)
                        };
                        NativeMethods.ShowWindow(hWnd, NativeMethods.SW_HIDE);
                    }
                    return true;
                }, IntPtr.Zero);

                if (WindowSpaceMap.Count > 64)
                {
                    List<IntPtr> dead = new List<IntPtr>();
                    foreach (IntPtr h in WindowSpaceMap.Keys)
                    {
                        if (!NativeMethods.IsWindow(h)) dead.Add(h);
                    }
                    for (int i = 0; i < dead.Count; i++) WindowSpaceMap.Remove(dead[i]);
                }
                if (_hiddenBySpaceManager.Count > 0)
                {
                    List<IntPtr> deadHidden = new List<IntPtr>();
                    foreach (IntPtr h in _hiddenBySpaceManager.Keys)
                    {
                        if (!NativeMethods.IsWindow(h)) deadHidden.Add(h);
                    }
                    for (int i = 0; i < deadHidden.Count; i++) _hiddenBySpaceManager.Remove(deadHidden[i]);
                }
            }
            catch { }
            finally
            {
                _spaceSwitchInProgress = false;
                PersistHiddenSpaceWindows();
            }
        }


        public void SetSpaceWallpaper(int spaceIndex, string wpPath)
        {
            if (Config.SpaceWallpapers == null) Config.SpaceWallpapers = new List<string>();
            while (Config.SpaceWallpapers.Count <= spaceIndex) Config.SpaceWallpapers.Add("");
            Config.SpaceWallpapers[spaceIndex] = wpPath;
            SaveConfig();
            if (spaceIndex == Config.CurrentSpaceIndex && File.Exists(wpPath)) ApplyWallpaperFile(wpPath);
        }

        public void MoveWindowToSpace(IntPtr hwnd, int targetSpaceIndex)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return;
            int spaceCount = (Config.Spaces != null && Config.Spaces.Count > 0) ? Config.Spaces.Count : 1;
            if (targetSpaceIndex < 0) targetSpaceIndex = 0;
            if (targetSpaceIndex >= spaceCount) return;

            WindowSpaceMap[hwnd] = targetSpaceIndex;
            if (Config.CurrentSpaceIndex != targetSpaceIndex)
            {
                SwitchToSpace(targetSpaceIndex);
            }
            else
            {
                ApplySpaceVisibility(Config.CurrentSpaceIndex, Config.CurrentSpaceIndex);
            }
            RevealWindowForActivation(hwnd);
            NativeMethods.ForceForegroundWindow(hwnd);
        }

        public void AssignAppToSpace(string appName, int spaceIndex)
        {
            if (string.IsNullOrEmpty(appName)) return;
            if (Config.AppSpaceAssignments == null)
                Config.AppSpaceAssignments = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Config.AppSpaceAssignments[appName] = spaceIndex;
            SaveConfig();
        }

        /// <summary>
        /// Returns -2 when no space assignment exists for the app, -1 for All Spaces,
        /// or a 0-based space index when pinned to a specific desktop space.
        /// </summary>
        public int GetAppSpaceAssignment(string appName)
        {
            if (string.IsNullOrEmpty(appName) || Config.AppSpaceAssignments == null) return -2;
            int s;
            if (Config.AppSpaceAssignments.TryGetValue(appName, out s)) return s;
            return -2;
        }

        public void ClearAppSpaceAssignment(string appName)
        {
            if (string.IsNullOrEmpty(appName) || Config.AppSpaceAssignments == null) return;
            Config.AppSpaceAssignments.Remove(appName);
            SaveConfig();
        }


        public void CloseSpace(int index)
        {
            if (Config.Spaces == null || Config.Spaces.Count <= 1 || index < 0 || index >= Config.Spaces.Count) return;

            int fallbackSpace = Math.Max(0, index - 1);
            List<IntPtr> keys = new List<IntPtr>(WindowSpaceMap.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                IntPtr h = keys[i];
                if (WindowSpaceMap[h] == index)
                {
                    WindowSpaceMap[h] = fallbackSpace;
                }
                else if (WindowSpaceMap[h] > index)
                {
                    WindowSpaceMap[h]--;
                }
            }

            if (Config.AppSpaceAssignments != null)
            {
                List<string> appKeys = new List<string>(Config.AppSpaceAssignments.Keys);
                for (int i = 0; i < appKeys.Count; i++)
                {
                    string k = appKeys[i];
                    int s = Config.AppSpaceAssignments[k];
                    if (s == index) Config.AppSpaceAssignments[k] = fallbackSpace;
                    else if (s > index) Config.AppSpaceAssignments[k] = s - 1;
                }
            }

            Config.Spaces.RemoveAt(index);
            if (Config.SpaceWallpapers != null && index < Config.SpaceWallpapers.Count)
            {
                Config.SpaceWallpapers.RemoveAt(index);
            }
            if (Config.CurrentSpaceIndex >= Config.Spaces.Count)
                Config.CurrentSpaceIndex = Config.Spaces.Count - 1;
            SaveConfig();

            SwitchToSpace(Config.CurrentSpaceIndex);
            // Windows of the removed space fell back to another index: refresh visibility even
            // when the current space index itself did not change.
            ApplySpaceVisibility(Config.CurrentSpaceIndex, Config.CurrentSpaceIndex);
        }

    }
}
