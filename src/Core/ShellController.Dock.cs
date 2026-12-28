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
        public void ResetDockToDefaults()
        {
            PopulateDefaultDockConfig();
            SaveConfig();
            RebuildDockItemsFromConfig();
        }

        public void RebuildDockItemsFromConfig()
        {
            DockItems.Clear();
            for (int i = 0; i < Config.PinnedDockItems.Count; i++)
            {
                DockItemConfig cfg = Config.PinnedDockItems[i];
                ImageSource customSrc = null;
                if (!cfg.IsSeparator && !string.IsNullOrEmpty(cfg.LaunchCommand) && cfg.LaunchCommand.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(cfg.IconFile) || cfg.IconFile == "finder.png")
                    {
                        string known = MapProcessToKnownIcon(IOPath.GetFileNameWithoutExtension(cfg.LaunchCommand));
                        if (known != null) cfg.IconFile = known;
                        else if (File.Exists(cfg.LaunchCommand)) customSrc = ExtractHighResIcon(cfg.LaunchCommand, 0);
                    }
                }
                DockItems.Add(new DockAppItem
                {
                    Id = cfg.Id ?? ("pin_" + i.ToString()),
                    Name = cfg.Name ?? "Приложение",
                    IconFile = cfg.IconFile ?? "finder.png",
                    CustomImageSource = customSrc,
                    LaunchCommand = cfg.LaunchCommand ?? "",
                    LaunchArgs = cfg.LaunchArgs ?? "",
                    ProcessNames = cfg.ProcessNames ?? new string[0],
                    IsPinned = true,
                    IsSeparator = cfg.IsSeparator,
                    IsTrash = cfg.IsTrash,
                    IsAppsLauncher = cfg.IsAppsLauncher,
                    IsDesktopFolder = cfg.IsDesktopFolder,
                    IsDownloadsFolder = cfg.IsDownloadsFolder,
                    IsExplorer = cfg.IsExplorer,
                    IsWindowSwitcher = cfg.IsWindowSwitcher,
                    CurrentSize = Config.DockIconSize,
                    TargetSize = Config.DockIconSize
                });
            }
            RefreshTrashIcon();
            if (Dock != null)
            {
                Dock.RebuildDockVisuals();
            }
        }

        public void RefreshTrashIcon()
        {
            try
            {
                if (DockItems == null) return;
                string targetTrashIcon = NativeMethods.IsTrashNotEmpty() ? "trash-full.png" : "trash.png";
                for (int i = 0; i < DockItems.Count; i++)
                {
                    DockAppItem item = DockItems[i];
                    if (item == null || !item.IsTrash) continue;
                    bool iconChanged = !string.Equals(item.IconFile, targetTrashIcon, StringComparison.OrdinalIgnoreCase);
                    bool needsSource = (item.IconImage != null && item.IconImage.Source == null);
                    if (iconChanged || needsSource)
                    {
                        item.IconFile = targetTrashIcon;
                        if (item.IconImage != null)
                        {
                            Image img = item.IconImage;
                            BitmapImage bmp = GetIcon(targetTrashIcon);
                            if (img.Dispatcher != null && !img.Dispatcher.CheckAccess())
                            {
                                img.Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    img.Source = bmp;
                                }));
                            }
                            else
                            {
                                img.Source = bmp;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        public bool IsAppPinnedInDock(string cmdOrTitle)
        {
            if (string.IsNullOrEmpty(cmdOrTitle)) return false;
            string exeName = IOPath.GetFileNameWithoutExtension(cmdOrTitle);
            bool isExplorerCmd = string.Equals(exeName, "explorer", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < Config.PinnedDockItems.Count; i++)
            {
                DockItemConfig c = Config.PinnedDockItems[i];
                if (c.IsSeparator) continue;
                if (string.Equals(c.Name, cmdOrTitle, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (isExplorerCmd && !c.IsExplorer)
                {
                    // Do not treat pinned folders (explorer.exe <path>) as matching bare explorer.exe
                    continue;
                }
                if (string.Equals(c.LaunchCommand, cmdOrTitle, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(exeName) && string.Equals(IOPath.GetFileNameWithoutExtension(c.LaunchCommand ?? ""), exeName, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }
            return false;
        }

        public bool IsFolderPinnedInDock(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath)) return false;
            string norm = folderPath.TrimEnd('\\', '/');
            for (int i = 0; i < Config.PinnedDockItems.Count; i++)
            {
                DockItemConfig c = Config.PinnedDockItems[i];
                if (c.IsSeparator || c.IsExplorer) continue;
                if (string.Equals(IOPath.GetFileNameWithoutExtension(c.LaunchCommand ?? ""), "explorer", StringComparison.OrdinalIgnoreCase))
                {
                    string existing = (c.LaunchArgs ?? "").Trim().Trim('"').TrimEnd('\\', '/');
                    if (string.Equals(existing, norm, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            return false;
        }

        public void PinAppToDock(string title, string cmd, string args)
        {
            PinAppToDock(title, cmd, args, null, -1);
        }

        public void PinAppToDock(string title, string cmd, string args, string iconFile, int insertIndex)
        {
            if (IsAppPinnedInDock(cmd) || IsAppPinnedInDock(title)) return;
            string exeBase = IOPath.GetFileNameWithoutExtension(cmd ?? title);
            string knownIcon = !string.IsNullOrEmpty(iconFile) ? iconFile : (MapProcessToKnownIcon(exeBase) ?? "finder.png");

            int sepIdx = Config.PinnedDockItems.Count;
            for (int i = 0; i < Config.PinnedDockItems.Count; i++)
            {
                if (Config.PinnedDockItems[i].IsSeparator)
                {
                    sepIdx = i;
                    break;
                }
            }

            int minIdx = (Config.PinnedDockItems.Count > 0 && Config.PinnedDockItems[0].IsExplorer) ? 1 : 0;
            int targetIdx = (insertIndex >= minIdx && insertIndex <= sepIdx) ? insertIndex : sepIdx;

            Config.PinnedDockItems.Insert(targetIdx, new DockItemConfig
            {
                Id = "pin_" + Guid.NewGuid().ToString("N").Substring(0, 6),
                Name = title,
                IconFile = knownIcon,
                LaunchCommand = cmd,
                LaunchArgs = args ?? "",
                ProcessNames = !string.IsNullOrEmpty(exeBase) ? new string[] { exeBase } : new string[0]
            });

            SaveConfig();
            RebuildDockItemsFromConfig();
        }

        public void PinFolderToDock(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath)) return;
            if (IsFolderPinnedInDock(folderPath)) return;

            string norm = folderPath.TrimEnd('\\', '/');
            string folderName = IOPath.GetFileName(norm);
            if (string.IsNullOrEmpty(folderName)) folderName = norm;

            int insertIdx = Config.PinnedDockItems.Count;
            for (int i = 0; i < Config.PinnedDockItems.Count; i++)
            {
                if (Config.PinnedDockItems[i].IsTrash)
                {
                    insertIdx = i;
                    break;
                }
            }

            Config.PinnedDockItems.Insert(insertIdx, new DockItemConfig
            {
                Id = "dir_" + Guid.NewGuid().ToString("N").Substring(0, 6),
                Name = folderName,
                IconFile = "folder.png",
                LaunchCommand = "explorer.exe",
                LaunchArgs = norm,
                ProcessNames = new string[0]
            });

            SaveConfig();
            RebuildDockItemsFromConfig();
        }

        public void UnpinAppFromDock(string cmdOrIdOrTitle)
        {
            if (string.IsNullOrEmpty(cmdOrIdOrTitle)) return;
            bool removed = false;
            for (int i = Config.PinnedDockItems.Count - 1; i >= 0; i--)
            {
                DockItemConfig c = Config.PinnedDockItems[i];
                if (c.IsSeparator || c.IsExplorer || c.IsAppsLauncher || c.IsTrash || c.IsDesktopFolder || c.IsDownloadsFolder) continue;
                if (!string.IsNullOrEmpty(c.Id) && string.Equals(c.Id, cmdOrIdOrTitle, StringComparison.OrdinalIgnoreCase))
                {
                    Config.PinnedDockItems.RemoveAt(i);
                    removed = true;
                    break;
                }
            }
            if (!removed)
            {
                for (int i = Config.PinnedDockItems.Count - 1; i >= 0; i--)
                {
                    DockItemConfig c = Config.PinnedDockItems[i];
                    if (c.IsSeparator || c.IsExplorer || c.IsAppsLauncher || c.IsTrash || c.IsDesktopFolder || c.IsDownloadsFolder) continue;
                    if (string.Equals(c.Name, cmdOrIdOrTitle, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrEmpty(c.LaunchCommand) &&
                         string.Equals(c.LaunchCommand, cmdOrIdOrTitle, StringComparison.OrdinalIgnoreCase)))
                    {
                        Config.PinnedDockItems.RemoveAt(i);
                        break;
                    }
                }
            }
            SaveConfig();
            RebuildDockItemsFromConfig();
        }

        public void MovePinnedDockItem(string id, int delta)
        {
            int idx = FindPinnedDockIndex(id);
            if (idx < 0) return;
            MovePinnedDockItemToIndex(id, idx + delta);
        }

        public void MovePinnedDockItemToIndex(string id, int targetIdx)
        {
            int idx = FindPinnedDockIndex(id);
            if (idx < 0) return;
            int sepIdx = Config.PinnedDockItems.Count;
            for (int i = 0; i < Config.PinnedDockItems.Count; i++)
            {
                if (Config.PinnedDockItems[i].IsSeparator)
                {
                    sepIdx = i;
                    break;
                }
            }
            int minIdx = (Config.PinnedDockItems.Count > 0 && Config.PinnedDockItems[0].IsExplorer) ? 1 : 0;
            int maxIdx = Math.Max(minIdx, sepIdx - 1);
            if (targetIdx < minIdx) targetIdx = minIdx;
            if (targetIdx > maxIdx) targetIdx = maxIdx;
            if (targetIdx == idx) return;

            DockItemConfig item = Config.PinnedDockItems[idx];
            Config.PinnedDockItems.RemoveAt(idx);
            Config.PinnedDockItems.Insert(targetIdx, item);
            SaveConfig();
            RebuildDockItemsFromConfig();
        }

        private int FindPinnedDockIndex(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < Config.PinnedDockItems.Count; i++)
            {
                if (string.Equals(Config.PinnedDockItems[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }


        public void ShowDockFolderPopup(DockAppItem item, FrameworkElement anchor)
        {
            if (item == null) return;

            string folderPath = "";
            if (item.IsDesktopFolder)
            {
                folderPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            }
            else if (item.IsDownloadsFolder)
            {
                folderPath = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            }
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
            {
                if (!string.IsNullOrEmpty(item.LaunchArgs) && Directory.Exists(item.LaunchArgs))
                {
                    folderPath = item.LaunchArgs;
                }
            }

            string itemId = item.Id ?? "";
            if (DockFolderPopup != null && DockFolderPopup.IsVisible &&
                string.Equals(_lastDockPopupId, itemId, StringComparison.OrdinalIgnoreCase))
            {
                DockFolderPopup.HideAnimated();
                return;
            }

            Rect anchorRect = Rect.Empty;
            if (anchor != null && anchor.IsLoaded)
            {
                try
                {
                    Point tlPx = anchor.PointToScreen(new Point(0.0, 0.0));
                    double aw = anchor.ActualWidth > 0.0 ? anchor.ActualWidth : 50.0;
                    double ah = anchor.ActualHeight > 0.0 ? anchor.ActualHeight : 50.0;
                    PresentationSource src = PresentationSource.FromVisual(anchor);
                    double dpiX = 1.0;
                    double dpiY = 1.0;
                    if (src != null && src.CompositionTarget != null)
                    {
                        dpiX = src.CompositionTarget.TransformToDevice.M11;
                        dpiY = src.CompositionTarget.TransformToDevice.M22;
                    }
                    else
                    {
                        NativeMethods.GetPrimaryDpiScale(out dpiX, out dpiY);
                    }
                    if (dpiX <= 0.1 || double.IsNaN(dpiX)) dpiX = 1.0;
                    if (dpiY <= 0.1 || double.IsNaN(dpiY)) dpiY = 1.0;
                    anchorRect = new Rect(tlPx.X / dpiX, tlPx.Y / dpiY, aw, ah);
                }
                catch
                {
                    anchorRect = Rect.Empty;
                }
            }

            if (DockFolderPopup == null) DockFolderPopup = new DockFolderPopup();
            CloseAllPopups();
            _lastDockPopupId = itemId;
            string title = !string.IsNullOrEmpty(item.Name) ? item.Name : "Папка";
            DockFolderPopup.ShowForFolder(title, folderPath, anchorRect);
        }

        /// <summary>
        /// True for shell and system surfaces that are drawn fullscreen but are not applications:
        /// the snipping overlay, Start, Search, the IME window, the lock screen. They must never
        /// make the shell think a fullscreen app is running, otherwise taking a screenshot would
        /// remove the menu bar reservation and resize every window mid-capture.
        /// </summary>
        public static bool IsShellOverlayProcess(uint pid)
        {
            string pn = NativeMethods.GetProcessNameSafe(pid);
            if (string.IsNullOrEmpty(pn)) return false;
            return pn.Equals("ScreenClippingHost", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("SnippingTool", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("SnippingToolOverlay", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("ScreenSketch", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("TextInputHost", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("ShellExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("SearchHost", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("LockApp", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// True while the Snipping Tool (Win+Shift+S) region picker owns the screen. The dock
        /// must not slide up over the picker or steal clicks from the selection area.
        /// </summary>
        public static bool IsScreenshotUiActive()
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            uint pid;
            NativeMethods.GetWindowThreadProcessId(fg, out pid);
            if (pid == 0) return false;
            string pn = NativeMethods.GetProcessNameSafe(pid);
            if (string.IsNullOrEmpty(pn)) return false;
            bool clippingProcess =
                pn.Equals("ScreenClippingHost", StringComparison.OrdinalIgnoreCase) ||
                pn.Equals("SnippingTool", StringComparison.OrdinalIgnoreCase) ||
                pn.Equals("SnippingToolOverlay", StringComparison.OrdinalIgnoreCase) ||
                pn.Equals("ScreenSketch", StringComparison.OrdinalIgnoreCase);
            if (!clippingProcess) return false;

            // Only the fullscreen region picker counts. The Snipping Tool editor is a normal
            // window: blocking the dock while the user edits a capture was pure annoyance.
            return NativeMethods.CoversWholeMonitor(fg);
        }

        /// <summary>
        /// Records the app the user is looking at, so Alt+Tab can order and preselect apps by
        /// real usage instead of guessing from the window z-order.
        /// </summary>
        public void NoteAppUsed(uint pid)
        {
            if (pid == 0) return;
            lock (_appRecency)
            {
                _appRecency.Remove(pid);
                _appRecency.Insert(0, pid);
                if (_appRecency.Count > 48) _appRecency.RemoveRange(40, _appRecency.Count - 40);
            }
        }

        /// <summary>
        /// Immediately updates per-PID window history and external foreground tracking alongside
        /// MRU recency when the shell explicitly activates a window (e.g. via Alt+Tab or Cmd+`).
        /// </summary>
        public void NoteWindowActivated(uint pid, IntPtr hwnd)
        {
            if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
            {
                if (pid != 0) _lastWindowByPid[pid] = hwnd;
                if (pid != 0 && pid != SelfPid) LastExternalForegroundHwnd = hwnd;
            }
            NoteAppUsed(pid);
        }

        /// <summary>0 for the app in use, larger for older apps, int.MaxValue when unknown.</summary>
        public int GetAppRecencyRank(uint pid)
        {
            lock (_appRecency)
            {
                int i = _appRecency.IndexOf(pid);
                return i < 0 ? int.MaxValue : i;
            }
        }

        /// <summary>
        /// A UWP application draws inside an ApplicationFrameWindow that belongs to
        /// ApplicationFrameHost.exe. The app the user thinks of (Settings, Photos, ...) is the
        /// hosted CoreWindow, so resolve its pid for Alt+Tab ordering, icons and names.
        /// </summary>
        public static uint ResolveHostedAppPid(IntPtr hWnd, uint pid, string cls)
        {
            if (!string.Equals(cls, "ApplicationFrameWindow", StringComparison.OrdinalIgnoreCase)) return pid;
            try
            {
                IntPtr child = NativeMethods.FindWindowEx(hWnd, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
                if (child != IntPtr.Zero)
                {
                    uint cpid;
                    NativeMethods.GetWindowThreadProcessId(child, out cpid);
                    if (cpid != 0)
                    {
                        lock (_hostedAppPidCache)
                        {
                            if (_hostedAppPidCache.Count > 128) _hostedAppPidCache.Clear();
                            _hostedAppPidCache[hWnd] = cpid;
                        }
                        return cpid;
                    }
                }
                lock (_hostedAppPidCache)
                {
                    uint cachedPid;
                    if (_hostedAppPidCache.TryGetValue(hWnd, out cachedPid) && cachedPid != 0)
                    {
                        return cachedPid;
                    }
                }
            }
            catch { }
            return pid;
        }

        /// <summary>
        /// All visible (or space-managed) top-level application windows in Z-order.
        /// Used by Mission Control and Stage Manager so multi-window apps appear properly.
        /// </summary>
        public List<OpenWindowEntry> GetOpenApplicationWindows()
        {
            List<OpenWindowEntry> result = new List<OpenWindowEntry>();
            uint selfPid = SelfPid;

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                bool hiddenBySpaces = IsWindowHiddenBySpaces(hWnd);
                if (!NativeMethods.IsWindowVisible(hWnd) && !hiddenBySpaces) return true;

                if (!hiddenBySpaces)
                {
                    int cloaked = 0;
                    NativeMethods.DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int));
                    if (cloaked != 0) return true;
                }

                int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                bool toolWindow = (exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0;
                bool noActivate = (exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0;
                bool ownedWindow = NativeMethods.GetWindow(hWnd, 4) != IntPtr.Zero;
                bool coversMon = NativeMethods.CoversWholeMonitor(hWnd);
                if ((toolWindow || noActivate || ownedWindow) && !coversMon) return true;

                if (!NativeMethods.IsIconic(hWnd) && !coversMon)
                {
                    NativeMethods.RECT rc;
                    if (NativeMethods.GetWindowRect(hWnd, out rc))
                    {
                        if (rc.Right - rc.Left < 40 || rc.Bottom - rc.Top < 40) return true;
                    }
                }

                uint pid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                if (pid == 0 || pid == selfPid) return true;
                if (IsShellOverlayProcess(pid)) return true;

                string cls = NativeMethods.GetClassNameSafe(hWnd);
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" ||
                    cls == "Windows.UI.Core.CoreWindow" || cls == "CEF-OSC-WIDGET")
                    return true;

                pid = ResolveHostedAppPid(hWnd, pid, cls);
                if (pid == selfPid) return true;

                try
                {
                    string pn = NativeMethods.GetProcessNameSafe(pid);
                    if (string.IsNullOrEmpty(pn)) return true;
                    if (string.Equals(pn, "seelen-ui", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "TextInputHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "SearchHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "ShellExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    bool isAppFrameHost = string.Equals(pn, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase);
                    string rawTitle = NativeMethods.GetWindowTextSafe(hWnd);
                    if (IsIgnoredChromiumHelperWindow(cls, rawTitle, coversMon))
                    {
                        return true;
                    }
                    string winTitle = rawTitle;
                    if (isAppFrameHost &&
                        (!string.Equals(cls, "ApplicationFrameWindow", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(winTitle)))
                    {
                        return true;
                    }
                    if (string.IsNullOrEmpty(winTitle)) winTitle = pn;

                    bool isExplorerWindow = (cls == "CabinetWClass" || cls == "ExploreWClass");
                    ImageSource icon = isExplorerWindow ? GetIcon("finder.png") : ResolveDynamicIcon(pn, pid);

                    result.Add(new OpenWindowEntry
                    {
                        Hwnd = hWnd,
                        Pid = pid,
                        ProcessName = pn,
                        AppTitle = isExplorerWindow ? "Проводник" : (isAppFrameHost ? winTitle : pn),
                        WindowTitle = winTitle,
                        IsMinimized = NativeMethods.IsIconic(hWnd),
                        Icon = icon
                    });
                }
                catch { }
                return true;
            }, IntPtr.Zero);

            return result;
        }

        /// <summary>
        /// One entry per running application PID, selecting the best active/most-recent window.
        /// Used by the Cmd+Tab / Alt+Tab App Switcher.
        /// </summary>
        public List<OpenWindowEntry> GetOpenAppsForSwitcher()
        {
            return GetOpenAppsForSwitcher(GetOpenApplicationWindows());
        }

        public List<OpenWindowEntry> GetOpenAppsForSwitcher(List<OpenWindowEntry> all)
        {
            if (all == null) all = GetOpenApplicationWindows();
            List<string> order = new List<string>();
            Dictionary<string, OpenWindowEntry> byKey = new Dictionary<string, OpenWindowEntry>(StringComparer.Ordinal);
            Dictionary<string, int> scores = new Dictionary<string, int>(StringComparer.Ordinal);
            int currentSpace = Config.CurrentSpaceIndex;

            for (int i = 0; i < all.Count; i++)
            {
                OpenWindowEntry entry = all[i];
                bool hiddenBySpaces = IsWindowHiddenBySpaces(entry.Hwnd);
                int score = hiddenBySpaces ? 2 : 0;
                if (entry.IsMinimized) score += 1;
                int space;
                if (!hiddenBySpaces && WindowSpaceMap.TryGetValue(entry.Hwnd, out space) && space != currentSpace)
                {
                    score += 1;
                }

                IntPtr lastForPid;
                bool isLastWindow = _lastWindowByPid.TryGetValue(entry.Pid, out lastForPid) && lastForPid == entry.Hwnd;
                score = score * 2 + (isLastWindow ? 0 : 1);

                string groupKey = string.Equals(entry.ProcessName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)
                    ? ("uwp:" + entry.Hwnd.ToInt64().ToString(CultureInfo.InvariantCulture))
                    : ("pid:" + entry.Pid.ToString(CultureInfo.InvariantCulture));

                int existingScore;
                if (!byKey.ContainsKey(groupKey))
                {
                    order.Add(groupKey);
                    byKey[groupKey] = entry;
                    scores[groupKey] = score;
                }
                else if (scores.TryGetValue(groupKey, out existingScore) && score < existingScore)
                {
                    byKey[groupKey] = entry;
                    scores[groupKey] = score;
                }
            }

            List<OpenWindowEntry> result = new List<OpenWindowEntry>(order.Count);
            for (int i = 0; i < order.Count; i++) result.Add(byKey[order[i]]);
            return result;
        }

        public static bool IsIgnoredChromiumHelperWindow(string cls, string rawTitle, bool coversMon)
        {
            return !coversMon &&
                   string.IsNullOrEmpty(rawTitle) &&
                   string.Equals(cls, "Chrome_WidgetWin_0", StringComparison.OrdinalIgnoreCase);
        }

        private IntPtr GetEffectiveForegroundWindow()
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                uint pid = 0;
                NativeMethods.GetWindowThreadProcessId(fg, out pid);
                if (pid == SelfPid &&
                    LastExternalForegroundHwnd != IntPtr.Zero &&
                    NativeMethods.IsWindow(LastExternalForegroundHwnd) &&
                    NativeMethods.IsWindowVisible(LastExternalForegroundHwnd) &&
                    !NativeMethods.IsIconic(LastExternalForegroundHwnd))
                {
                    return LastExternalForegroundHwnd;
                }
            }
            return fg;
        }

        // Rapid repeat clicks on the same dock icon (double-click habit) must not undo the
        // previous click, and a slow-starting app must not be launched twice.
        private IntPtr _dockLastClickHwnd = IntPtr.Zero;
        private DateTime _dockLastClickAt = DateTime.MinValue;
        private readonly Dictionary<string, DateTime> _dockLastLaunchAt =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        public void LaunchOrFocusDockItem(DockAppItem item)
        {
            if (item == null || item.IsSeparator) return;

            if (Dock != null)
            {
                item.BounceStartTime = Dock.ElapsedSeconds;
            }

            if (item.IsAppsLauncher || string.Equals(item.LaunchCommand, "@launchpad", StringComparison.OrdinalIgnoreCase))
            {
                ToggleLaunchpad();
                return;
            }

            if (item.IsWindowSwitcher || string.Equals(item.LaunchCommand, "@windows", StringComparison.OrdinalIgnoreCase))
            {
                ToggleWindowSwitcher();
                return;
            }

            if (item.IsTrash || item.IsDesktopFolder || item.IsDownloadsFolder)
            {
                RunProcess(item.LaunchCommand, item.LaunchArgs);
                return;
            }

            // Resolve the window at click time instead of trusting item.ActiveHwnd: the dock
            // refreshes it every 1.5 s, so the cached handle can point at a window that is
            // minimised, hidden on another space or already closed, or at an untitled helper.
            IntPtr rawFg = NativeMethods.GetForegroundWindow();
            bool ownPopupFocused = false;
            if (rawFg != IntPtr.Zero)
            {
                uint rawFgPid = 0;
                NativeMethods.GetWindowThreadProcessId(rawFg, out rawFgPid);
                ownPopupFocused = (rawFgPid == SelfPid);
            }

            IntPtr target = ResolveDockItemWindow(item);
            if (target != IntPtr.Zero)
            {
                item.ActiveHwnd = target;
                if (ownPopupFocused)
                {
                    CloseAllPopups();
                    _dockLastClickHwnd = target;
                    _dockLastClickAt = DateTime.Now;
                    ActivateDockTargetWindow(item, target);
                    return;
                }

                IntPtr effectiveFg = GetEffectiveForegroundWindow();
                IntPtr fgRootOwner = (effectiveFg != IntPtr.Zero)
                    ? NativeMethods.GetAncestor(effectiveFg, NativeMethods.GA_ROOTOWNER)
                    : IntPtr.Zero;
                bool isTargetForeground = (effectiveFg == target) ||
                                          (fgRootOwner != IntPtr.Zero && fgRootOwner == target);
                bool repeatClick = _dockLastClickHwnd == target &&
                                   (DateTime.Now - _dockLastClickAt).TotalMilliseconds <= 400.0;

                if (isTargetForeground && !NativeMethods.IsIconic(target))
                {
                    if (repeatClick)
                    {
                        _dockLastClickAt = DateTime.MinValue;
                    }
                    else
                    {
                        _dockLastClickHwnd = IntPtr.Zero;
                        _dockLastClickAt = DateTime.MinValue;
                        bool minimized = NativeMethods.TryMinimizeWindow(target);
                        if (!minimized && effectiveFg != IntPtr.Zero && effectiveFg != target && fgRootOwner == target)
                        {
                            minimized = NativeMethods.TryMinimizeWindow(effectiveFg);
                        }
                        if (!minimized && !NativeMethods.IsCurrentProcessElevated())
                        {
                            uint mpid = 0;
                            NativeMethods.GetWindowThreadProcessId(target, out mpid);
                            if (mpid != 0)
                            {
                                mpid = ResolveHostedAppPid(target, mpid, NativeMethods.GetClassNameSafe(target));
                                if (mpid != 0 && NativeMethods.IsProcessElevated(mpid))
                                {
                                    string label = !string.IsNullOrEmpty(item.Name) ? item.Name : "Приложение";
                                    ShowOsd("shield", label + ": окно от админа — перезапустите Tahoe от админа", -1.0);
                                }
                            }
                        }
                    }
                }
                else
                {
                    _dockLastClickHwnd = target;
                    _dockLastClickAt = DateTime.Now;
                    ActivateDockTargetWindow(item, target);
                }
                return;
            }

            // Fallback: check if application is already running and find its window
            if (item.ProcessNames != null && item.ProcessNames.Length > 0)
            {
                for (int p = 0; p < item.ProcessNames.Length; p++)
                {
                    IntPtr foundWnd = FindProcessWindow(item.ProcessNames[p]);
                    if (foundWnd != IntPtr.Zero)
                    {
                        item.ActiveHwnd = foundWnd;
                        ActivateDockTargetWindow(item, foundWnd);
                        return;
                    }
                }
            }

            item.ActiveHwnd = IntPtr.Zero;
            item.IsRunning = false;

            // Slow starters (Electron) take seconds to show a window; a repeated click must not
            // start a second copy of the app.
            string launchKey = item.Id ?? item.LaunchCommand;
            DateTime lastLaunch;
            if (!string.IsNullOrEmpty(launchKey) &&
                _dockLastLaunchAt.TryGetValue(launchKey, out lastLaunch) &&
                (DateTime.Now - lastLaunch).TotalSeconds < 2.0)
            {
                return;
            }
            if (!string.IsNullOrEmpty(launchKey)) _dockLastLaunchAt[launchKey] = DateTime.Now;
            if (item.ProcessNames != null)
            {
                for (int p = 0; p < item.ProcessNames.Length; p++)
                {
                    if (string.Equals(item.ProcessNames[p], "steam", StringComparison.OrdinalIgnoreCase))
                    {
                        Process[] st = Process.GetProcessesByName("steam");
                        bool steamAlive = st != null && st.Length > 0;
                        if (st != null)
                        {
                            for (int si = 0; si < st.Length; si++) { try { st[si].Dispose(); } catch { } }
                        }
                        if (steamAlive)
                        {
                            RunProcess("steam://open/main", "");
                            return;
                        }
                    }
                }
            }
            RunProcess(item.LaunchCommand, item.LaunchArgs);
        }

        private void ActivateDockTargetWindow(DockAppItem item, IntPtr target)
        {
            RevealWindowForActivation(target);
            bool activated = NativeMethods.TryForceForegroundWindow(target);
            uint tpid = 0;
            NativeMethods.GetWindowThreadProcessId(target, out tpid);
            if (tpid != 0)
            {
                tpid = ResolveHostedAppPid(target, tpid, NativeMethods.GetClassNameSafe(target));
                if (!activated && !NativeMethods.IsCurrentProcessElevated() &&
                    tpid != 0 && NativeMethods.IsProcessElevated(tpid))
                {
                    string label = (item != null && !string.IsNullOrEmpty(item.Name)) ? item.Name : "Приложение";
                    ShowOsd("shield", label + ": окно от админа — перезапустите Tahoe от админа", -1.0);
                }
                if (tpid != 0 && tpid != SelfPid)
                {
                    NoteWindowActivated(tpid, target);
                }
            }
        }

        private bool TryInspectDockCandidate(IntPtr hWnd, DockAppItem item, out uint resolvedPid, out bool isSpaceHidden, out bool isIconic, out bool hasTitle)
        {
            resolvedPid = 0;
            isSpaceHidden = false;
            isIconic = false;
            hasTitle = false;

            if (hWnd == IntPtr.Zero || !NativeMethods.IsWindow(hWnd)) return false;

            isSpaceHidden = IsWindowHiddenBySpaces(hWnd);
            bool visible = NativeMethods.IsWindowVisible(hWnd);
            isIconic = NativeMethods.IsIconic(hWnd);
            // Never return invisible background/helper windows (e.g. Chrome background service/IME).
            if (!visible && !isSpaceHidden) return false;

            if (!isSpaceHidden)
            {
                int cloaked = 0;
                NativeMethods.DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int));
                if (cloaked != 0) return false;
            }

            bool coversMon = NativeMethods.CoversWholeMonitor(hWnd);
            if (NativeMethods.GetWindow(hWnd, 4) != IntPtr.Zero && !coversMon) return false;

            int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
            if (((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0 ||
                 (exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0) && !coversMon)
            {
                return false;
            }

            if (!isIconic && !isSpaceHidden && !coversMon)
            {
                NativeMethods.RECT rc;
                if (NativeMethods.GetWindowRect(hWnd, out rc))
                {
                    if (rc.Right - rc.Left < 40 || rc.Bottom - rc.Top < 40) return false;
                }
            }

            string c = NativeMethods.GetClassNameSafe(hWnd);
            if (IsSpaceManagedClass(c) || c == "CEF-OSC-WIDGET") return false;
            if (item != null && item.IsExplorer && c != "CabinetWClass" && c != "ExploreWClass") return false;

            uint pid;
            NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
            if (pid == 0 || pid == SelfPid) return false;
            pid = ResolveHostedAppPid(hWnd, pid, c);
            if (pid == 0 || pid == SelfPid) return false;

            if (item != null && !item.IsExplorer && item.ProcessNames != null && item.ProcessNames.Length > 0)
            {
                string pn = NativeMethods.GetProcessNameSafe(pid);
                if (string.IsNullOrEmpty(pn)) return false;
                bool match = false;
                for (int i = 0; i < item.ProcessNames.Length; i++)
                {
                    if (string.Equals(pn, item.ProcessNames[i], StringComparison.OrdinalIgnoreCase))
                    {
                        match = true;
                        break;
                    }
                }
                if (!match) return false;
            }

            string rawTitle = NativeMethods.GetWindowTextSafe(hWnd);
            if (IsIgnoredChromiumHelperWindow(c, rawTitle, coversMon)) return false;

            hasTitle = !string.IsNullOrEmpty(rawTitle);
            resolvedPid = pid;
            return true;
        }

        /// <summary>
        /// Finds the window a dock icon should activate, right now. Prefers titled visible
        /// windows (and the most recently used window for the process), then minimised or
        /// space-hidden ones, never invisible background/helper windows.
        /// </summary>
        public IntPtr ResolveDockItemWindow(DockAppItem item)
        {
            if (item == null) return IntPtr.Zero;

            IntPtr effectiveFg = GetEffectiveForegroundWindow();
            if (effectiveFg != IntPtr.Zero)
            {
                uint fgPid;
                bool fgSpaceHidden;
                bool fgIconic;
                bool fgHasTitle;
                if (TryInspectDockCandidate(effectiveFg, item, out fgPid, out fgSpaceHidden, out fgIconic, out fgHasTitle))
                {
                    return effectiveFg;
                }
                IntPtr rootOwner = NativeMethods.GetAncestor(effectiveFg, NativeMethods.GA_ROOTOWNER);
                if (rootOwner != IntPtr.Zero && rootOwner != effectiveFg &&
                    TryInspectDockCandidate(rootOwner, item, out fgPid, out fgSpaceHidden, out fgIconic, out fgHasTitle))
                {
                    return rootOwner;
                }
            }

            uint cachedPid;
            bool cachedSpaceHidden;
            bool cachedIconic;
            bool cachedHasTitle;
            IntPtr cached = item.ActiveHwnd;
            if (cached != IntPtr.Zero &&
                TryInspectDockCandidate(cached, item, out cachedPid, out cachedSpaceHidden, out cachedIconic, out cachedHasTitle) &&
                cachedHasTitle && !cachedSpaceHidden && !cachedIconic)
            {
                IntPtr mruForPid;
                if (!_lastWindowByPid.TryGetValue(cachedPid, out mruForPid) || mruForPid == cached || !NativeMethods.IsWindow(mruForPid))
                {
                    return cached;
                }
            }

            string[] names = item.ProcessNames;
            if (!item.IsExplorer && (names == null || names.Length == 0)) return IntPtr.Zero;

            IntPtr bestHwnd = IntPtr.Zero;
            int bestScore = int.MaxValue;

            try
            {
                NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    uint pid;
                    bool isSpaceHidden;
                    bool isIconic;
                    bool hasTitle;
                    if (!TryInspectDockCandidate(hWnd, item, out pid, out isSpaceHidden, out isIconic, out hasTitle))
                    {
                        return true;
                    }

                    int rank;
                    if (hasTitle)
                    {
                        if (!isSpaceHidden && !isIconic) rank = 0;
                        else if (isIconic && !isSpaceHidden) rank = 1;
                        else rank = 2;
                    }
                    else
                    {
                        if (!isSpaceHidden && !isIconic) rank = 3;
                        else if (isIconic && !isSpaceHidden) rank = 4;
                        else rank = 5;
                    }

                    IntPtr lastForPid;
                    bool isLastWindow = _lastWindowByPid.TryGetValue(pid, out lastForPid) && lastForPid == hWnd;
                    int score = rank * 2 + (isLastWindow ? 0 : 1);

                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestHwnd = hWnd;
                        if (score == 0) return false;
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }

            return bestHwnd;
        }

        public static void RunProcess(string cmd, string args)
        {
            RunProcessEx(cmd, args, false);
        }

        public static IntPtr FindProcessWindow(string processName)
        {
            if (string.IsNullOrEmpty(processName)) return IntPtr.Zero;
            IntPtr foundTitled = IntPtr.Zero;
            IntPtr foundUntitled = IntPtr.Zero;
            uint selfPid = Instance != null ? Instance.SelfPid : 0;
            try
            {
                NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lp)
                {
                    if (hWnd == IntPtr.Zero || !NativeMethods.IsWindow(hWnd)) return true;
                    bool hiddenBySpace = Instance != null && Instance.IsWindowHiddenBySpaces(hWnd);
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
                    bool toolWindow = (exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0;
                    bool noActivate = (exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0;
                    if ((toolWindow || noActivate) && !coversMon) return true;

                    bool isIconic = NativeMethods.IsIconic(hWnd);
                    if (!isIconic && !hiddenBySpace && !coversMon)
                    {
                        NativeMethods.RECT rc;
                        if (NativeMethods.GetWindowRect(hWnd, out rc))
                        {
                            if (rc.Right - rc.Left < 40 || rc.Bottom - rc.Top < 40) return true;
                        }
                    }

                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                    if (pid == 0 || (selfPid != 0 && pid == selfPid)) return true;

                    string clsName = NativeMethods.GetClassNameSafe(hWnd);
                    if (IsSpaceManagedClass(clsName) || clsName == "CEF-OSC-WIDGET") return true;

                    pid = ResolveHostedAppPid(hWnd, pid, clsName);
                    if (pid == 0 || (selfPid != 0 && pid == selfPid)) return true;

                    string pn = NativeMethods.GetProcessNameSafe(pid);
                    if (string.IsNullOrEmpty(pn) || !string.Equals(pn, processName, StringComparison.OrdinalIgnoreCase)) return true;

                    string rawTitle = NativeMethods.GetWindowTextSafe(hWnd);
                    if (IsIgnoredChromiumHelperWindow(clsName, rawTitle, coversMon)) return true;

                    if (!string.IsNullOrEmpty(rawTitle))
                    {
                        foundTitled = hWnd;
                        return false;
                    }
                    if (foundUntitled == IntPtr.Zero) foundUntitled = hWnd;
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return foundTitled != IntPtr.Zero ? foundTitled : foundUntitled;
        }

        public static void RunProcessEx(string cmd, string args, bool asAdmin)
        {
            try
            {
                if (string.IsNullOrEmpty(cmd)) return;
                if (string.Equals(cmd, "@launchpad", StringComparison.OrdinalIgnoreCase))
                {
                    if (Instance != null) Instance.ToggleLaunchpad();
                    return;
                }
                if (string.Equals(cmd, "@windows", StringComparison.OrdinalIgnoreCase))
                {
                    if (Instance != null) Instance.ToggleWindowSwitcher();
                    return;
                }
                if (string.Equals(cmd, "@settings", StringComparison.OrdinalIgnoreCase))
                {
                    if (Instance != null) Instance.ShowLauncherSettings();
                    return;
                }

                if (cmd.IndexOf('\\') >= 0 && !File.Exists(cmd) && Instance != null)
                {
                    string exeName = IOPath.GetFileName(cmd);
                    for (int i = 0; i < Instance.InstalledApps.Count; i++)
                    {
                        AppCatalogEntry entry = Instance.InstalledApps[i];
                        if (string.Equals(IOPath.GetFileName(entry.Cmd), exeName, StringComparison.OrdinalIgnoreCase))
                        {
                            cmd = entry.Cmd;
                            if (string.IsNullOrEmpty(args)) args = entry.Args;
                            break;
                        }
                    }
                }
                string workDir = "";
                bool fileExists = File.Exists(cmd);
                if (fileExists)
                {
                    workDir = IOPath.GetDirectoryName(cmd) ?? "";
                }
                if (!asAdmin && NativeMethods.IsCurrentProcessElevated())
                {
                    if (NativeMethods.TryShellExecuteViaExplorer(cmd, args, workDir))
                    {
                        return;
                    }
                }
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = cmd;
                if (!string.IsNullOrEmpty(args)) psi.Arguments = args;
                if (!string.IsNullOrEmpty(workDir)) psi.WorkingDirectory = workDir;
                psi.UseShellExecute = true;
                if (asAdmin) psi.Verb = "runas";
                try
                {
                    using (Process p = Process.Start(psi)) { }
                }
                catch
                {
                    if (!asAdmin && fileExists)
                    {
                        ProcessStartInfo directPsi = new ProcessStartInfo();
                        directPsi.FileName = cmd;
                        if (!string.IsNullOrEmpty(args)) directPsi.Arguments = args;
                        if (!string.IsNullOrEmpty(workDir)) directPsi.WorkingDirectory = workDir;
                        directPsi.UseShellExecute = false;
                        using (Process p = Process.Start(directPsi)) { }
                    }
                }
            }
            catch { }
        }

        public static void OpenFileLocation(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (File.Exists(path))
                {
                    RunProcess("explorer.exe", "/select,\"" + path + "\"");
                }
                else if (Directory.Exists(path))
                {
                    RunProcess("explorer.exe", "\"" + path + "\"");
                }
            }
            catch { }
        }
    }
}
