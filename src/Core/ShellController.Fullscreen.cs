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
        // -------------------------------------------------------------- fullscreen
        private static readonly HashSet<string> _nonGameFullscreenProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Browsers
            "chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi",
            "browser", "waterfox", "librewolf", "arc", "zen", "floorp", "thorium", "chromium",
            // Media players / viewers
            "vlc", "mpv", "mpc-hc", "mpc-hc64", "mpc-be", "mpc-be64",
            "potplayermini", "potplayermini64", "wmplayer", "microsoft.media.player",
            "video.ui", "photos", "photosapp", "irfanview", "i_view64", "xnviewmp",
            "nomacs", "imageglass", "kodi", "plex", "stremio", "jellyfinmediaplayer",
            // Productivity / IDEs / Terminals / Remote Desktop / Comms / Launchers
            "explorer", "antigravity", "code", "code - insiders", "cursor", "windsurf",
            "opencode", "devenv", "rider64", "idea64", "pycharm64", "webstorm64", "clion64",
            "windowsterminal", "powershell", "pwsh", "cmd", "alacritty", "wezterm-gui", "kitty",
            "powerpnt", "winword", "excel", "acrobat", "acrord32", "sumatrapdf", "foxitpdfreader",
            "notion", "obsidian", "figma", "photoshop", "premiere", "afterfx", "blender", "obs64",
            "mstsc", "anydesk", "teamviewer", "parsec", "rustdesk", "moonlight",
            "ime", "telegram", "discord", "slack", "teams", "zoom",
            "spotify", "яндекс музыка",
            "steam", "epicgameslauncher", "battlenet", "eadesktop", "upc", "galaxyclient"
        };

        private static readonly HashSet<string> _gameWindowClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "UnrealWindow", "LaunchUnrealUWindowsClient", "UnityWndClass", "SDL_app", "GLFW30",
            "CryENGINE", "grcWindow", "RiotWindowClass", "WINDOWSCLIENT", "LWJGL",
            "Godot_Engine", "Valve001", "Source2", "Direct3DWindowClass", "Frostbite",
            "CreationEngine", "REEngine", "Snowdrop", "idTech", "Anvil"
        };

        private static readonly string[] _gameExeMarkers = new string[]
        {
            "-win64-shipping", "-win32-shipping", "_shipping", "-shipping",
            "_dx11", "_dx12", "_vulkan", "minecraft", "robloxplayerbeta"
        };

        private static readonly string[] _gamePathMarkers = new string[]
        {
            @"\steamapps\", @"\epic games\", @"\riot games\", @"\battle.net\",
            @"\ubisoft", @"\ea games\", @"\origin games\", @"\gog galaxy\", @"\gog games\",
            @"\xboxgames\", @"\games\", @"\game\", @"\binaries\win64\", @"\binaries\win32\",
            @"\wargaming", @"\hoyoverse", @"\mihoyo", @"\rockstar games\", @"\bethesda",
            @"\activision", @"\blizzard", @"\minecraft", @"\roblox", @"\itch\",
            @"\scskiller\", @"\gameloop", @"\bluestacks", @"\ldplayer"
        };

        private static readonly string[] _gameRuntimeEntries = new string[]
        {
            "UnityPlayer.dll", "GameAssembly.dll", "steam_api64.dll", "steam_api.dll",
            "EOSSDK-Win64-Shipping.dll", "EOSSDK-Win32-Shipping.dll",
            "nvngx_dlss.dll", "nvngx_dlssg.dll", "bink2w64.dll",
            "fmod.dll", "fmodstudio.dll", "fmod64.dll", "dstorage.dll",
            "OpenVR_api.dll", "PhysX3_x64.dll", "PhysX_64.dll", "sl.interposer.dll",
            "EasyAntiCheat", "BattlEye"
        };

        private static bool IsKnownNonGameFullscreenProcess(string procName)
        {
            if (string.IsNullOrEmpty(procName)) return false;
            string clean = procName.Trim();
            if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                clean = clean.Substring(0, clean.Length - 4);
            }
            return _nonGameFullscreenProcs.Contains(clean);
        }

        private static bool HasGameRuntimeMarkers(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return false;
            try
            {
                string dir = IOPath.GetDirectoryName(exePath);
                string parentDir = !string.IsNullOrEmpty(dir) ? IOPath.GetDirectoryName(dir) : null;
                string[] dirs = new string[] { dir, parentDir };
                for (int d = 0; d < dirs.Length; d++)
                {
                    string checkDir = dirs[d];
                    if (string.IsNullOrEmpty(checkDir)) continue;
                    for (int i = 0; i < _gameRuntimeEntries.Length; i++)
                    {
                        string candidate = IOPath.Combine(checkDir, _gameRuntimeEntries[i]);
                        if (File.Exists(candidate) || Directory.Exists(candidate))
                        {
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        private bool IsGameWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return false;
            try
            {
                string cls = NativeMethods.GetClassNameSafe(hwnd);
                if (IsSpaceManagedClass(cls)) return false;

                uint pid = 0;
                NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0 || pid == SelfPid) return false;
                pid = ResolveHostedAppPid(hwnd, pid, cls);
                if (pid == 0 || pid == SelfPid) return false;

                bool cached;
                if (_gameProcessCache.TryGetValue(pid, out cached))
                {
                    return cached;
                }

                string pn = NativeMethods.GetProcessNameSafe(pid);
                if (IsKnownNonGameFullscreenProcess(pn))
                {
                    if (_gameProcessCache.Count > 256) _gameProcessCache.Clear();
                    _gameProcessCache[pid] = false;
                    return false;
                }

                bool detectedGame = !string.IsNullOrEmpty(cls) && _gameWindowClasses.Contains(cls);

                if (!detectedGame && !string.IsNullOrEmpty(pn))
                {
                    string lowerPn = pn.ToLowerInvariant();
                    for (int i = 0; i < _gameExeMarkers.Length; i++)
                    {
                        if (lowerPn.IndexOf(_gameExeMarkers[i], StringComparison.Ordinal) >= 0)
                        {
                            detectedGame = true;
                            break;
                        }
                    }
                }

                string exePath = "";
                if (!detectedGame)
                {
                    exePath = NativeMethods.GetProcessImagePathSafe(pid);
                    if (!string.IsNullOrEmpty(exePath))
                    {
                        string lowerPath = exePath.ToLowerInvariant();
                        for (int i = 0; i < _gamePathMarkers.Length; i++)
                        {
                            if (lowerPath.IndexOf(_gamePathMarkers[i], StringComparison.Ordinal) >= 0)
                            {
                                detectedGame = true;
                                break;
                            }
                        }
                        if (!detectedGame && HasGameRuntimeMarkers(exePath))
                        {
                            detectedGame = true;
                        }
                    }
                }

                // Only true when matched by game window class, exe/path marker, or runtime DLLs.
                // Never treat arbitrary unlisted apps as games (fixes Alt+Tab fullscreen lockout).
                bool isGame = detectedGame;
                if (_gameProcessCache.Count > 256) _gameProcessCache.Clear();
                _gameProcessCache[pid] = isGame;
                return isGame;
            }
            catch
            {
                return false;
            }
        }

        private bool ShouldSuppressFullscreenEdgeReveal()
        {
            try
            {
                NativeMethods.QUERY_USER_NOTIFICATION_STATE quns;
                if (NativeMethods.SHQueryUserNotificationState(out quns) == 0 &&
                    quns == NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN)
                {
                    return true;
                }

                if (NativeMethods.IsCursorHidden())
                {
                    return true;
                }

                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg != IntPtr.Zero)
                {
                    uint pid = 0;
                    NativeMethods.GetWindowThreadProcessId(fg, out pid);
                    if (pid == SelfPid)
                    {
                        IntPtr prev = LastExternalForegroundHwnd;
                        if (prev != IntPtr.Zero && NativeMethods.IsWindow(prev) &&
                            NativeMethods.IsWindowVisible(prev) && !NativeMethods.IsIconic(prev))
                        {
                            fg = prev;
                        }
                        else
                        {
                            fg = IntPtr.Zero;
                        }
                    }
                }
                if (fg != IntPtr.Zero)
                {
                    return IsGameWindow(fg);
                }
                if (_activeFullscreenHwnd != IntPtr.Zero && NativeMethods.IsWindow(_activeFullscreenHwnd) &&
                    IsGameWindow(_activeFullscreenHwnd))
                {
                    return true;
                }
            }
            catch { }
            return false;
        }

        private bool IsActiveFullscreenGameStillCoveringPrimary()
        {
            IntPtr prev = _activeFullscreenHwnd;
            if (prev == IntPtr.Zero || !NativeMethods.IsWindow(prev)) return false;
            if (!NativeMethods.IsWindowVisible(prev) || NativeMethods.IsIconic(prev)) return false;
            return NativeMethods.IsOnPrimaryMonitor(prev) && NativeMethods.CoversWholeMonitor(prev);
        }

        /// <summary>
        /// True when the foreground window is a real fullscreen app (borderless, F11, UWP, or
        /// Direct3D exclusive), not a normal maximised window and not one of the shell's own or
        /// diagnostic/overlay windows.
        /// </summary>
        public bool IsFullscreenAppActive()
        {
            try
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;

                uint pid;
                NativeMethods.GetWindowThreadProcessId(fg, out pid);

                // Our own popups (app switcher, menus) sit on top but must not end fullscreen
                // mode; judge by the last real foreground window instead.
                if (pid == SelfPid)
                {
                    IntPtr prev = LastExternalForegroundHwnd;
                    if (prev == IntPtr.Zero || !NativeMethods.IsWindow(prev) ||
                        !NativeMethods.IsWindowVisible(prev) || NativeMethods.IsIconic(prev)) return false;
                    fg = prev;
                    NativeMethods.GetWindowThreadProcessId(fg, out pid);
                }

                if ((int)pid == (int)SelfPid) return false;
                if (!NativeMethods.IsWindowVisible(fg) || NativeMethods.IsIconic(fg)) return false;

                string cls = NativeMethods.GetClassNameSafe(fg);
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                    cls == "Shell_SecondaryTrayWnd" || cls == "XamlExplorerHostIslandWindow" ||
                    cls == "MultitaskingViewFrame" || cls == "ForegroundStaging")
                {
                    return false;
                }

                // Shell surfaces (snipping overlay, Start, Search, IME) cover the screen without
                // being apps; treating them as fullscreen apps made the UI vanish mid-screenshot.
                // However, if a primary-monitor fullscreen game is already active, keep it hidden.
                if (IsShellOverlayProcess(pid) || IsScreenshotUiActive())
                {
                    return _fullscreenUiHidden && IsActiveFullscreenGameStillCoveringPrimary();
                }

                if (!NativeMethods.IsOnPrimaryMonitor(fg))
                {
                    return _fullscreenUiHidden && IsActiveFullscreenGameStillCoveringPrimary();
                }

                // Direct3D/Vulkan exclusive fullscreen (QUNS_RUNNING_D3D_FULL_SCREEN ONLY;
                // do NOT trigger on QUNS_BUSY which has false positives on desktop/Steam/UWP).
                NativeMethods.QUERY_USER_NOTIFICATION_STATE quns;
                if (NativeMethods.SHQueryUserNotificationState(out quns) == 0 &&
                    quns == NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN)
                {
                    _activeFullscreenHwnd = fg;
                    return true;
                }

                int style = NativeMethods.GetWindowLong(fg, NativeMethods.GWL_STYLE);
                bool hasCaption = (style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION;
                bool hasThickFrame = (style & NativeMethods.WS_THICKFRAME) != 0;
                bool isZoomed = NativeMethods.IsZoomed(fg);

                NativeMethods.RECT rc;
                if (!NativeMethods.GetWindowRect(fg, out rc)) return false;

                NativeMethods.RECT visRc = rc;
                NativeMethods.RECT dwmRc;
                if (NativeMethods.DwmGetWindowAttribute(
                        fg, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out dwmRc,
                        Marshal.SizeOf(typeof(NativeMethods.RECT))) == 0 &&
                    dwmRc.Right > dwmRc.Left && dwmRc.Bottom > dwmRc.Top)
                {
                    visRc = dwmRc;
                }

                IntPtr mon = NativeMethods.MonitorFromWindow(fg, NativeMethods.MONITOR_DEFAULTTONEAREST);
                NativeMethods.MONITORINFO mi = new NativeMethods.MONITORINFO();
                mi.cbSize = Marshal.SizeOf(mi);
                if (mon == IntPtr.Zero || !NativeMethods.GetMonitorInfo(mon, ref mi)) return false;

                // Covers the whole monitor (with 2 px DWM/DPI rounding tolerance): borderless,
                // F11 browser/video, UWP, or exclusive fullscreen. Checked before the owner test
                // because games commonly use a hidden owner window to stay off the taskbar.
                bool coversMonitor =
                    (rc.Left <= mi.rcMonitor.Left + 2 && rc.Top <= mi.rcMonitor.Top + 2 &&
                     rc.Right >= mi.rcMonitor.Right - 2 && rc.Bottom >= mi.rcMonitor.Bottom - 2) ||
                    (visRc.Left <= mi.rcMonitor.Left + 2 && visRc.Top <= mi.rcMonitor.Top + 2 &&
                     visRc.Right >= mi.rcMonitor.Right - 2 && visRc.Bottom >= mi.rcMonitor.Bottom - 2);
                if (coversMonitor)
                {
                    // Guard: if we switched away from a fullscreen game to a different normal
                    // maximized captioned app while rcWork temporarily matched rcMonitor, exit fullscreen.
                    if (_fullscreenUiHidden && isZoomed && hasCaption && fg != _activeFullscreenHwnd && !IsGameWindow(fg))
                    {
                        return false;
                    }
                    _activeFullscreenHwnd = fg;
                    return true;
                }

                // Normal maximized desktop windows (including custom-chrome Chromium/Electron apps
                // with WS_THICKFRAME) should keep TopBar visible.
                if (isZoomed && (hasCaption || hasThickFrame))
                {
                    return false;
                }

                // Owned windows are dialogs/popups; they never count as fullscreen apps.
                if (NativeMethods.GetWindow(fg, 4) != IntPtr.Zero) return false;

                // A captionless fullscreen app (borderless / F11 / YouTube / VLC / Unreal Engine)
                // clamped or shifted to the work area while our top bar reserved 28 px.
                bool coversWork =
                    (rc.Left <= mi.rcWork.Left + 2 && rc.Top <= mi.rcWork.Top + 2 &&
                     rc.Right >= mi.rcWork.Right - 2 && rc.Bottom >= mi.rcWork.Bottom - 2) ||
                    (visRc.Left <= mi.rcWork.Left + 2 && visRc.Top <= mi.rcWork.Top + 2 &&
                     visRc.Right >= mi.rcWork.Right - 2 && visRc.Bottom >= mi.rcWork.Bottom - 2);
                if (!hasCaption && (!isZoomed || !hasThickFrame) && coversWork)
                {
                    _activeFullscreenHwnd = fg;
                    return true;
                }

                // Fallback for non-zoomed borderless windows without thick frame filling work area.
                if (!hasThickFrame && !isZoomed && coversWork)
                {
                    _activeFullscreenHwnd = fg;
                    return true;
                }

                return false;
            }
            catch
            {
                return false;
            }
        }

        private void ExpandClampedFullscreenWindow()
        {
            try
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero) return;

                uint pid;
                NativeMethods.GetWindowThreadProcessId(fg, out pid);
                if (pid == SelfPid)
                {
                    IntPtr prev = LastExternalForegroundHwnd;
                    if (prev == IntPtr.Zero || !NativeMethods.IsWindow(prev) ||
                        !NativeMethods.IsWindowVisible(prev) || NativeMethods.IsIconic(prev)) return;
                    fg = prev;
                    NativeMethods.GetWindowThreadProcessId(fg, out pid);
                }

                if ((int)pid == (int)SelfPid) return;
                if (!NativeMethods.IsWindowVisible(fg) || NativeMethods.IsIconic(fg)) return;

                string cls = NativeMethods.GetClassNameSafe(fg);
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                    cls == "Shell_SecondaryTrayWnd" || cls == "XamlExplorerHostIslandWindow" ||
                    cls == "MultitaskingViewFrame" || cls == "ForegroundStaging")
                {
                    return;
                }
                if (IsShellOverlayProcess(pid) || IsScreenshotUiActive()) return;
                if (!NativeMethods.IsOnPrimaryMonitor(fg)) return;

                IntPtr mon = NativeMethods.MonitorFromWindow(fg, NativeMethods.MONITOR_DEFAULTTONEAREST);
                NativeMethods.MONITORINFO mi = new NativeMethods.MONITORINFO();
                mi.cbSize = Marshal.SizeOf(mi);
                if (mon == IntPtr.Zero || !NativeMethods.GetMonitorInfo(mon, ref mi)) return;

                NativeMethods.RECT rc;
                if (!NativeMethods.GetWindowRect(fg, out rc)) return;

                // Already fits the full monitor cleanly (not shifted down or missing the top strip).
                if (rc.Left <= mi.rcMonitor.Left + 1 && rc.Top <= mi.rcMonitor.Top + 1 &&
                    rc.Right >= mi.rcMonitor.Right - 1 && rc.Bottom >= mi.rcMonitor.Bottom - 1 &&
                    rc.Bottom <= mi.rcMonitor.Bottom + 4)
                {
                    return;
                }

                int style = NativeMethods.GetWindowLong(fg, NativeMethods.GWL_STYLE);
                bool hasCaption = (style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION;
                bool hasThickFrame = (style & NativeMethods.WS_THICKFRAME) != 0;
                bool needsBoundsAdjust = (rc.Top > mi.rcMonitor.Top + 1 || rc.Bottom < mi.rcMonitor.Bottom - 1 ||
                                          rc.Left > mi.rcMonitor.Left + 1 || rc.Right < mi.rcMonitor.Right - 1);
                if (!needsBoundsAdjust) return;
                if (hasCaption && hasThickFrame && fg != _activeFullscreenHwnd) return;

                if (fg != _expandedFullscreenHwnd)
                {
                    _expandedFullscreenHwnd = fg;
                    _expandFullscreenAttempts = 0;
                }
                if (_expandFullscreenAttempts >= 4) return;
                _expandFullscreenAttempts++;

                NativeMethods.SetFullMonitorWorkAreaNonBlocking();

                int monW = mi.rcMonitor.Right - mi.rcMonitor.Left;
                int monH = mi.rcMonitor.Bottom - mi.rcMonitor.Top;
                NativeMethods.SetWindowPos(fg, IntPtr.Zero, mi.rcMonitor.Left, mi.rcMonitor.Top, monW, monH,
                    NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);

                NativeMethods.RECT afterRc;
                if (NativeMethods.GetWindowRect(fg, out afterRc))
                {
                    bool stillClamped = (afterRc.Top > mi.rcMonitor.Top + 2 || afterRc.Bottom < mi.rcMonitor.Bottom - 2);
                    if (stillClamped && NativeMethods.IsZoomed(fg))
                    {
                        NativeMethods.ShowWindow(fg, NativeMethods.SW_SHOWNORMAL);
                        NativeMethods.SetWindowPos(fg, IntPtr.Zero, mi.rcMonitor.Left, mi.rcMonitor.Top, monW, monH,
                            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);
                    }
                    else if (stillClamped)
                    {
                        NativeMethods.MoveWindow(fg, mi.rcMonitor.Left, mi.rcMonitor.Top, monW, monH, true);
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// Hides the top bar, native taskbar, dock, widgets, and Stage Manager while a fullscreen
        /// app is in the foreground and brings them back afterwards. Driven both by foreground
        /// WinEvents and a fast 250 ms poll (catching in-place F11 / YouTube / video fullscreen).
        /// </summary>
        public void SyncFullscreenUi()
        {
            if (!_shellReady) return;
            bool fullscreen = IsFullscreenAppActive();
            if (fullscreen == _fullscreenUiHidden)
            {
                if (_fullscreenUiHidden)
                {
                    // Re-enforce hiding the native Windows taskbar if Explorer resurrected it
                    // during a fullscreen game/video, keep work area full, expand any clamped game
                    // window, and keep widgets/Stage Manager/SplitViewDivider hidden.
                    NativeMethods.HideNativeTaskbars(true);
                    NativeMethods.SetFullMonitorWorkAreaNonBlocking();
                    ExpandClampedFullscreenWindow();
                    if (ShouldSuppressFullscreenEdgeReveal())
                    {
                        _fsBarEdgeDwell = 0;
                        _fsDockEdgeDwell = 0;
                        _fsBarArmed = false;
                        _fsDockArmed = false;
                        SetFullscreenEdgeReveal(false, false);
                    }
                    try
                    {
                        if (DesktopWidgets != null && DesktopWidgets.IsVisible) DesktopWidgets.Hide();
                        if (DesktopStacks != null && DesktopStacks.IsVisible) DesktopStacks.Hide();
                        if (QuickLook != null && QuickLook.IsVisible) QuickLook.HideAnimated();
                        if (ClipboardHistory != null && ClipboardHistory.IsVisible) ClipboardHistory.HideAnimated();
                        if (DockFolderPopup != null && DockFolderPopup.IsVisible) DockFolderPopup.HideAnimated();
                        if (NowPlayingPopover != null && NowPlayingPopover.IsVisible) NowPlayingPopover.HideAnimated();
                        if (StageManager != null && StageManager.IsVisible) StageManager.Hide();
                        if (SplitViewDivider != null && SplitViewDivider.IsVisible) SplitViewDivider.Hide();
                    }
                    catch { }
                }
                return;
            }

            if (fullscreen)
            {
                _fullscreenUiHidden = true;
                BackgroundTasksWindow.StopTrayAutoHideWatcher();
                TaskbarTemporarilyShown = false;
                CloseAllPopups();
                try
                {
                    if (Dock != null) Dock.SetFullscreenHidden(true);
                    if (TopBar != null) TopBar.SuspendForFullscreen();
                    if (DesktopWidgets != null && DesktopWidgets.IsVisible) DesktopWidgets.Hide();
                    if (DesktopStacks != null && DesktopStacks.IsVisible) DesktopStacks.Hide();
                    if (StageManager != null && StageManager.IsVisible) StageManager.Hide();
                    if (SplitViewDivider != null && SplitViewDivider.IsVisible) SplitViewDivider.Hide();
                    NativeMethods.HideNativeTaskbars(true);
                    NativeMethods.SetFullMonitorWorkAreaNonBlocking();
                    ExpandClampedFullscreenWindow();
                }
                catch { }
                StartFullscreenEdgeTimer();
            }
            else
            {
                StopFullscreenEdgeTimer();
                _fullscreenUiHidden = false;
                _activeFullscreenHwnd = IntPtr.Zero;
                _expandedFullscreenHwnd = IntPtr.Zero;
                _expandFullscreenAttempts = 0;
                try
                {
                    if (TopBar != null) TopBar.ResumeFromFullscreen();
                    if (Dock != null) Dock.SetFullscreenHidden(false);
                }
                catch { }
                ApplyModuleVisibility();
                try
                {
                    DesktopOrganizer.StartDesktopWatchers(OnDesktopFilesystemChanged);
                }
                catch { }
                try
                {
                    if (Config != null && Config.EnableStageManager && StageManager != null && !StageManager.IsVisible)
                    {
                        StageManager.RefreshShelf();
                        StageManager.Show();
                    }
                }
                catch { }
                try
                {
                    if (SplitViewDivider != null && !SplitViewDivider.IsVisible &&
                        SplitViewDivider.LeftHwnd != IntPtr.Zero && SplitViewDivider.RightHwnd != IntPtr.Zero &&
                        NativeMethods.IsWindow(SplitViewDivider.LeftHwnd) && NativeMethods.IsWindow(SplitViewDivider.RightHwnd))
                    {
                        SplitViewDivider.Show();
                    }
                }
                catch { }
            }
        }

        // ------------------------------------------------- fullscreen edge reveal
        /// <summary>
        /// A fullscreen app hides the menu bar and the Dock, but macOS brings them back when the
        /// pointer rests against the top or bottom edge of the screen (~360 ms dwell prevents
        /// accidental triggers during games or video scrubber interaction).
        /// </summary>
        private void StartFullscreenEdgeTimer()
        {
            if (_fsEdgeTimer != null) return;
            try
            {
                // Arm an edge only if the pointer is not already parked on it. Otherwise a
                // cursor left at the bottom of the screen before the app went fullscreen would
                // reveal the dock immediately and it would look like the dock never hid.
                NativeMethods.POINT pt = new NativeMethods.POINT();
                NativeMethods.RECT mon = NativeMethods.GetPrimaryMonitorRect();
                bool haveCursor = (mon.Bottom > mon.Top) && NativeMethods.GetCursorPos(out pt);
                _fsBarArmed = haveCursor && pt.Y > mon.Top + 60;
                _fsDockArmed = haveCursor && pt.Y < mon.Bottom - 190;
                _fsBarRevealed = false;
                _fsDockRevealed = false;
                _fsBarEdgeDwell = 0;
                _fsDockEdgeDwell = 0;

                Dispatcher ui = Application.Current != null ? Application.Current.Dispatcher : Dispatcher.CurrentDispatcher;
                _fsEdgeTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(120), DispatcherPriority.Background, OnFullscreenEdgeTick, ui);
            }
            catch { _fsEdgeTimer = null; }
        }

        private void StopFullscreenEdgeTimer()
        {
            if (_fsEdgeTimer != null)
            {
                _fsEdgeTimer.Stop();
                _fsEdgeTimer = null;
            }
            SetFullscreenEdgeReveal(false, false);
            _fsBarArmed = false;
            _fsDockArmed = false;
            _fsBarEdgeDwell = 0;
            _fsDockEdgeDwell = 0;
        }

        private void SetFullscreenEdgeReveal(bool bar, bool dock)
        {
            if (bar != _fsBarRevealed)
            {
                _fsBarRevealed = bar;
                try { if (TopBar != null) TopBar.SetFullscreenEdgeRevealed(bar); }
                catch { }
            }
            if (dock != _fsDockRevealed)
            {
                _fsDockRevealed = dock;
                try { if (Dock != null) Dock.SetFullscreenEdgeRevealed(dock); }
                catch { }
            }
        }

        private void OnFullscreenEdgeTick(object sender, EventArgs e)
        {
            if (!_fullscreenUiHidden)
            {
                StopFullscreenEdgeTimer();
                return;
            }

            // Never interrupt fullscreen games (exclusive, borderless, or hidden-cursor)
            // with top/bottom edge-reveal chrome.
            if (ShouldSuppressFullscreenEdgeReveal())
            {
                _fsBarEdgeDwell = 0;
                _fsDockEdgeDwell = 0;
                _fsBarArmed = false;
                _fsDockArmed = false;
                SetFullscreenEdgeReveal(false, false);
                return;
            }

            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;
            NativeMethods.RECT mon = NativeMethods.GetPrimaryMonitorRect();
            if (mon.Bottom <= mon.Top || mon.Right <= mon.Left) return;

            bool onPrimaryX = pt.X >= mon.Left && pt.X <= mon.Right;

            // Re-arm an edge once the pointer has left its zone, so the next approach works.
            if (!_fsBarArmed && pt.Y > mon.Top + 60) _fsBarArmed = true;
            if (!_fsDockArmed && pt.Y < mon.Bottom - 190) _fsDockArmed = true;

            bool menuOpen = TopBar != null && TopBar.HasOpenMenu;
            bool wantBar;
            if (menuOpen)
            {
                wantBar = true;
            }
            else if (_fsBarRevealed)
            {
                wantBar = onPrimaryX && pt.Y <= mon.Top + 60;
                if (!wantBar) _fsBarEdgeDwell = 0;
            }
            else if (onPrimaryX && _fsBarArmed && pt.Y <= mon.Top + 1)
            {
                _fsBarEdgeDwell++;
                wantBar = (_fsBarEdgeDwell >= 3); // ~360 ms dwell
            }
            else
            {
                _fsBarEdgeDwell = 0;
                wantBar = false;
            }

            bool dockMenuOpen = Dock != null && Dock.HasOpenContextMenu;
            bool wantDock;
            if (dockMenuOpen)
            {
                wantDock = true;
            }
            else if (_fsDockRevealed)
            {
                wantDock = onPrimaryX && pt.Y >= mon.Bottom - 190;
                if (!wantDock) _fsDockEdgeDwell = 0;
            }
            else if (onPrimaryX && _fsDockArmed && pt.Y >= mon.Bottom - 1)
            {
                _fsDockEdgeDwell++;
                wantDock = (_fsDockEdgeDwell >= 3); // ~360 ms dwell
            }
            else
            {
                _fsDockEdgeDwell = 0;
                wantDock = false;
            }

            // The Alt+Tab panel is a separate window; do not fight it for the edges.
            if (AppSwitcher != null && AppSwitcher.IsVisible)
            {
                wantBar = false;
                wantDock = false;
                _fsBarEdgeDwell = 0;
                _fsDockEdgeDwell = 0;
            }

            SetFullscreenEdgeReveal(wantBar, wantDock);
        }

        public bool IsFullscreenUiHidden
        {
            get { return _fullscreenUiHidden; }
        }

    }
}
