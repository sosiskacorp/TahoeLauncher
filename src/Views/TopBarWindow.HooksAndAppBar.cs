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
    public partial class TopBarWindow : Window, IThemeRefreshable
    {
        private void OnSourceInitialized(object sender, EventArgs e)
        {
            NativeMethods.HideNativeTaskbars();
            NativeMethods.MakeToolWindow(this, true);
            NativeMethods.EnableBlur(this, 0x9916161E);
            RegisterAppBar();
            if (!_suspendedForFullscreen &&
                (ShellController.Instance == null || !ShellController.Instance.IsFullscreenUiHidden))
            {
                EnforceWorkArea();
            }
            else
            {
                ForceHideNativeTaskbarsForFullscreen();
            }

            WindowInteropHelper helper = new WindowInteropHelper(this);
            _hwndSource = HwndSource.FromHwnd(helper.Handle);
            if (_hwndSource != null) _hwndSource.AddHook(WndProc);

            _kbHook = new KeyboardHookHost(KeyboardHookCallback);
            _kbHook.Start();
        }

        private static bool IsPhysicalWinDown()
        {
            return ((NativeMethods.GetAsyncKeyState(0x5B) & 0x8000) != 0) ||
                   ((NativeMethods.GetAsyncKeyState(0x5C) & 0x8000) != 0);
        }

        private static bool IsPhysicalAltDown()
        {
            return ((NativeMethods.GetAsyncKeyState(0x12) & 0x8000) != 0) ||
                   ((NativeMethods.GetAsyncKeyState(0xA4) & 0x8000) != 0) ||
                   ((NativeMethods.GetAsyncKeyState(0xA5) & 0x8000) != 0);
        }

        /// <summary>Runs on the dedicated hook thread; returns true to swallow the key.</summary>
        private sealed class HotkeyRule
        {
            public string ActionId;
            public int VkCode;
            public bool Ctrl;
            public bool Alt;
            public bool Shift;
            public bool Win;
        }

        private volatile HotkeyRule[] _compiledHotkeys = new HotkeyRule[0];
        private volatile bool _hotkeysInitialized = false;
        public static volatile bool SuppressCustomHotkeys = false;

        public void ReloadHotkeys()
        {
            Dictionary<string, HotkeyBinding> map = (ShellController.Instance != null &&
                                                     ShellController.Instance.Config != null &&
                                                     ShellController.Instance.Config.Hotkeys != null)
                ? ShellController.Instance.Config.Hotkeys
                : LauncherConfig.CreateDefaultHotkeys();

            List<HotkeyRule> rules = new List<HotkeyRule>();
            foreach (KeyValuePair<string, HotkeyBinding> kvp in map)
            {
                HotkeyBinding hb = kvp.Value;
                if (hb == null || !hb.Enabled || hb.VkCode <= 0) continue;
                // Hard safety guard: never allow intercepting Win+Space (OS input language switch).
                if (hb.VkCode == 0x20 && hb.Win) continue;
                rules.Add(new HotkeyRule
                {
                    ActionId = kvp.Key,
                    VkCode = hb.VkCode,
                    Ctrl = hb.Ctrl,
                    Alt = hb.Alt,
                    Shift = hb.Shift,
                    Win = hb.Win
                });
            }
            _compiledHotkeys = rules.ToArray();
            _hotkeysInitialized = true;
        }

        public static string GetHotkeyDisplayString(string actionId)
        {
            if (string.IsNullOrEmpty(actionId)) return "";
            if (ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.Hotkeys != null)
            {
                HotkeyBinding hb;
                if (ShellController.Instance.Config.Hotkeys.TryGetValue(actionId, out hb) && hb != null)
                {
                    return hb.Enabled ? hb.ToDisplayString() : "";
                }
            }
            return "";
        }

        private bool TryDispatchCustomHotkey(int vkCode, int msg, int flags)
        {
            if (SuppressCustomHotkeys) return false;
            HotkeyRule[] rules = _compiledHotkeys;
            if (rules == null || rules.Length == 0) return false;

            bool isWinDown = IsPhysicalWinDown();
            if (vkCode == 0x20 && isWinDown) return false; // Win+Space is strictly reserved for Windows

            bool altFlag = (msg == 0x0104) || ((flags & 0x20) != 0);
            bool isAltDown = altFlag || IsPhysicalAltDown();
            bool isCtrlDown = ((NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0) ||
                              ((NativeMethods.GetAsyncKeyState(0xA2) & 0x8000) != 0) ||
                              ((NativeMethods.GetAsyncKeyState(0xA3) & 0x8000) != 0);
            bool isShiftDown = ((NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0) ||
                               ((NativeMethods.GetAsyncKeyState(0xA0) & 0x8000) != 0) ||
                               ((NativeMethods.GetAsyncKeyState(0xA1) & 0x8000) != 0);

            for (int i = 0; i < rules.Length; i++)
            {
                HotkeyRule r = rules[i];
                if (r.VkCode != vkCode) continue;
                if (r.Ctrl != isCtrlDown || r.Alt != isAltDown || r.Shift != isShiftDown || r.Win != isWinDown) continue;
                if (string.Equals(r.ActionId, "MissionControl", StringComparison.OrdinalIgnoreCase) &&
                    ShellController.Instance != null && ShellController.Instance.IsFullscreenUiHidden)
                {
                    continue;
                }

                if (r.Win) _otherKeyWhileWin = true;
                string actId = r.ActionId;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    ShellController sc = ShellController.Instance;
                    if (sc == null) return;
                    if (string.Equals(actId, "Spotlight", StringComparison.OrdinalIgnoreCase))
                    {
                        NativeMethods.ClearKeyboardModifiers();
                        sc.ToggleSpotlight();
                    }
                    else if (string.Equals(actId, "MissionControl", StringComparison.OrdinalIgnoreCase)) sc.ToggleWindowSwitcher();
                    else if (string.Equals(actId, "AppExpose", StringComparison.OrdinalIgnoreCase)) sc.ToggleAppExpose();
                    else if (string.Equals(actId, "LauncherSettings", StringComparison.OrdinalIgnoreCase)) sc.ShowLauncherSettings();
                    else if (string.Equals(actId, "ClipboardHistory", StringComparison.OrdinalIgnoreCase)) sc.ToggleClipboardHistory();
                    else if (string.Equals(actId, "DesktopStacks", StringComparison.OrdinalIgnoreCase)) sc.ToggleDesktopStacks();
                    else if (string.Equals(actId, "SortDesktop", StringComparison.OrdinalIgnoreCase))
                    {
                        string sortMode = (sc.Config != null && !string.IsNullOrEmpty(sc.Config.DesktopSortMode)) ? sc.Config.DesktopSortMode : "Kind";
                        sc.SortDesktop(sortMode);
                    }
                    else if (string.Equals(actId, "BackgroundTasks", StringComparison.OrdinalIgnoreCase)) sc.ToggleBackgroundTasks();
                    else if (string.Equals(actId, "DockAutoHide", StringComparison.OrdinalIgnoreCase)) sc.ToggleDockAutoHide();
                    else if (string.Equals(actId, "ControlCenter", StringComparison.OrdinalIgnoreCase)) sc.ToggleControlCenter();
                    else if (string.Equals(actId, "FocusMode", StringComparison.OrdinalIgnoreCase)) sc.ToggleFocusMode();
                }));
                return true;
            }
            return false;
        }

        private bool KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && ShellController.Instance != null)
            {
                int msg = wParam.ToInt32();
                int vkCode = Marshal.ReadInt32(lParam);
                int flags = Marshal.ReadInt32(lParam, 8);
                bool injected = (flags & 0x10) != 0;
                // Ignore only the keys this shell injected itself (tagged in dwExtraInfo); input
                // from AutoHotkey, PowerToys, RDP or on-screen keyboards must keep working.
                long extraInfo = Marshal.ReadIntPtr(lParam, 16).ToInt64();
                bool ownInjection = injected && extraInfo != 0 &&
                                    extraInfo == (long)NativeMethods.SelfInjected.ToUInt64();

                if (!ownInjection)
                {
                    bool isWinKey = (vkCode == 0x5B || vkCode == 0x5C);
                    bool isKeyDown = (msg == 0x0100 || msg == 0x0104);
                    bool isKeyUp = (msg == 0x0101 || msg == 0x0105);

                    if (isWinKey)
                    {
                        if (isKeyDown)
                        {
                            bool thisWinAlreadyDown = (NativeMethods.GetAsyncKeyState(vkCode) & 0x8000) != 0;
                            if (!_winKeyDown || !thisWinAlreadyDown)
                            {
                                _winKeyDown = true;
                                _otherKeyWhileWin = false;
                            }
                        }
                        else if (isKeyUp)
                        {
                            bool soloTap = (_winKeyDown && !_otherKeyWhileWin);
                            _winKeyDown = false;
                            _otherKeyWhileWin = false;
                            if (soloTap &&
                                ShellController.Instance.Config.InterceptWinKey &&
                                !ShellController.Instance.IsFullscreenUiHidden)
                            {
                                NativeMethods.SelfKey(0xFF, 0);
                                NativeMethods.SelfKey(0xFF, 2);
                                Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    ShellController.Instance.ToggleLaunchpad();
                                }));
                            }
                        }
                    }
                    else
                    {
                        if (_winKeyDown && !IsPhysicalWinDown())
                        {
                            // Win KEYUP was swallowed by a privileged/system surface (e.g. Win+Tab Task View,
                            // Win+L, Win+Shift+S, UAC). Reconcile immediately with kernel key state.
                            _winKeyDown = false;
                            _otherKeyWhileWin = false;
                        }

                        if (isKeyUp)
                        {
                            if (_winKeyDown)
                            {
                                _otherKeyWhileWin = true;
                            }

                            if (vkCode == 0x09)
                            {
                                bool isAltDown = ((flags & 0x20) != 0) || IsPhysicalAltDown();
                                if (_swallowNextTabUp || _appSwitcherPending || isAltDown || AppSwitcherWindow.Active)
                                {
                                    _swallowNextTabUp = false;
                                    return true;
                                }
                            }

                            if (vkCode == 0x12 || vkCode == 0xA4 || vkCode == 0xA5)
                            {
                                // Only commit when an Alt+Tab session is pending or active. Let the
                                // physical Alt key-up pass through cleanly instead of injecting
                                // synthetic Alt/Ctrl/Shift releases that break rapid follow-up chords.
                                if (_appSwitcherPending || AppSwitcherWindow.Active)
                                {
                                    _appSwitcherPending = false;
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.CommitAppSwitcher();
                                    }));
                                }
                            }
                        }
                        else if (isKeyDown)
                        {
                            if (_winKeyDown)
                            {
                                _otherKeyWhileWin = true;
                            }

                            if ((_appSwitcherPending || _swallowNextTabUp) && !AppSwitcherWindow.Active)
                            {
                                bool altContextDown = (msg == 0x0104) || ((flags & 0x20) != 0) || IsPhysicalAltDown();
                                if (!altContextDown)
                                {
                                    _appSwitcherPending = false;
                                    if (vkCode != 0x09) _swallowNextTabUp = false;
                                }
                            }

                            // Customizable hotkeys (lock-free compiled snapshot)
                            if (!AppSwitcherWindow.Active && TryDispatchCustomHotkey(vkCode, msg, flags))
                            {
                                return true;
                            }

                            // Hotkey: Win + Shift + A -> Launcher Settings Hub
                            if (vkCode == 0x41) // 'A'
                            {
                                // Handled by customizable hotkeys when initialized
                                if (!_hotkeysInitialized)
                                {
                                    bool isWinDown = IsPhysicalWinDown();
                                    bool isShiftDown = ((NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA0) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA1) & 0x8000) != 0);

                                    if (isWinDown && isShiftDown)
                                    {
                                        _otherKeyWhileWin = true;
                                        Dispatcher.BeginInvoke(new Action(delegate
                                        {
                                            ShellController.Instance.ShowLauncherSettings();
                                        }));
                                        return true;
                                    }
                                }
                            }

                            // Hotkey: Alt + Space -> Quick Spotlight Search; Space -> Quick Look
                            if (vkCode == 0x20) // Space
                            {
                                bool isWinDown = IsPhysicalWinDown();
                                if (isWinDown)
                                {
                                    // Win + Space is Windows language switching: NEVER intercept, let it pass to Windows!
                                    _otherKeyWhileWin = true;
                                }
                                else
                                {
                                    // Must actually have Alt pressed down (WM_SYSKEYDOWN 0x0104 or LLKHF_ALTDOWN 0x20)
                                    bool altFlag = (msg == 0x0104) || ((flags & 0x20) != 0);
                                    bool isAltDown = altFlag && (((NativeMethods.GetAsyncKeyState(0x12) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA4) & 0x8000) != 0));
                                    bool isCtrlDown = ((NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA2) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA3) & 0x8000) != 0);
                                    bool anyAlt = altFlag || IsPhysicalAltDown();
                                    bool anyShift = ((NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA0) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA1) & 0x8000) != 0);

                                    if (isAltDown && !isCtrlDown && !_hotkeysInitialized)
                                    {
                                        Dispatcher.BeginInvoke(new Action(delegate
                                        {
                                            NativeMethods.ClearKeyboardModifiers();
                                            ShellController.Instance.ToggleSpotlight();
                                        }));
                                        return true;
                                    }
                                    if (!anyAlt && !isCtrlDown && !anyShift)
                                    {
                                        bool qlActive = QuickLookWindow.Active;
                                        bool canOpenQl = (!qlActive &&
                                            ShellController.Instance != null &&
                                            !ShellController.Instance.IsFullscreenUiHidden &&
                                            ShellController.Instance.Config != null &&
                                            ShellController.Instance.Config.EnableQuickLookSpace);
                                        if (qlActive || canOpenQl)
                                        {
                                            IntPtr fg = NativeMethods.GetForegroundWindow();
                                            if (fg != IntPtr.Zero)
                                            {
                                                if (qlActive && ShellController.Instance != null && fg == ShellController.Instance.QuickLookHwnd)
                                                {
                                                    Dispatcher.BeginInvoke(new Action(delegate
                                                    {
                                                        if (ShellController.Instance != null && ShellController.Instance.QuickLook != null)
                                                        {
                                                            ShellController.Instance.QuickLook.HideAnimated();
                                                        }
                                                    }));
                                                    return true;
                                                }
                                                string cls = NativeMethods.GetClassNameSafe(fg);
                                                if (cls == "Progman" || cls == "WorkerW" || cls == "CabinetWClass" || cls == "ExploreWClass")
                                                {
                                                    string focusCls = NativeMethods.GetFocusedControlClassName(fg);
                                                    if (focusCls == "SysListView32" || focusCls == "DirectUIHWND")
                                                    {
                                                        if (qlActive)
                                                        {
                                                            Dispatcher.BeginInvoke(new Action(delegate
                                                            {
                                                                if (ShellController.Instance != null && ShellController.Instance.QuickLook != null)
                                                                {
                                                                    ShellController.Instance.QuickLook.HideAnimated();
                                                                }
                                                            }));
                                                            return true;
                                                        }
                                                        Dispatcher.BeginInvoke(new Action(delegate
                                                        {
                                                            if (ShellController.Instance != null)
                                                            {
                                                                ShellController.Instance.TriggerQuickLookFromActiveSurface();
                                                            }
                                                        }));
                                                    }
                                                }
                                            }
                                        }
                                    }
                                }
                            }

                            // Hotkey: Ctrl + Alt + V -> Clipboard History
                            if (!_hotkeysInitialized && vkCode == 0x56) // 'V'
                            {
                                bool isCtrlDown = ((NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA2) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA3) & 0x8000) != 0);
                                bool isAltDown = IsPhysicalAltDown();
                                bool isShiftDown = ((NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA0) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA1) & 0x8000) != 0);
                                bool isWinDown = IsPhysicalWinDown();
                                if (isCtrlDown && isAltDown && !isShiftDown && !isWinDown)
                                {
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.ToggleClipboardHistory();
                                    }));
                                    return true;
                                }
                            }

                            // Hotkey: Ctrl + Alt + S -> Toggle Desktop Stacks
                            if (!_hotkeysInitialized && vkCode == 0x53) // 'S'
                            {
                                bool isCtrlDown = ((NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA2) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA3) & 0x8000) != 0);
                                bool isAltDown = IsPhysicalAltDown();
                                bool isShiftDown = ((NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA0) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA1) & 0x8000) != 0);
                                bool isWinDown = IsPhysicalWinDown();
                                if (isCtrlDown && isAltDown && !isShiftDown && !isWinDown)
                                {
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.ToggleDesktopStacks();
                                    }));
                                    return true;
                                }
                            }

                            // Hotkey: Ctrl + Alt + O -> Sort Desktop Icons
                            if (!_hotkeysInitialized && vkCode == 0x4F) // 'O'
                            {
                                bool isCtrlDown = ((NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA2) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA3) & 0x8000) != 0);
                                bool isAltDown = IsPhysicalAltDown();
                                bool isShiftDown = ((NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA0) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA1) & 0x8000) != 0);
                                bool isWinDown = IsPhysicalWinDown();
                                if (isCtrlDown && isAltDown && !isShiftDown && !isWinDown)
                                {
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        string sortMode = (ShellController.Instance.Config != null && !string.IsNullOrEmpty(ShellController.Instance.Config.DesktopSortMode))
                                            ? ShellController.Instance.Config.DesktopSortMode
                                            : "Kind";
                                        ShellController.Instance.SortDesktop(sortMode);
                                    }));
                                    return true;
                                }
                            }

                            // Hotkey: Win + B -> Background Tasks & System Tray
                            if (!_hotkeysInitialized && vkCode == 0x42)
                            {
                                bool isWinDown = IsPhysicalWinDown();
                                if (isWinDown)
                                {
                                    _otherKeyWhileWin = true;
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.ToggleBackgroundTasks();
                                    }));
                                    return true;
                                }
                            }

                            // Hotkey: Win + Ctrl + D -> Create new Space
                            //         Win + Alt + D -> Toggle Dock auto-hide
                            if (vkCode == 0x44) // 'D'
                            {
                                bool isAltDown = IsPhysicalAltDown();
                                bool isCtrlDown = ((NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA2) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA3) & 0x8000) != 0);
                                bool isShiftDown = ((NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA0) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA1) & 0x8000) != 0);
                                bool isWinDown = IsPhysicalWinDown();
                                if (isWinDown && isCtrlDown && !isAltDown && !isShiftDown)
                                {
                                    _otherKeyWhileWin = true;
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.CreateNewSpace();
                                    }));
                                    return true;
                                }
                                if (!_hotkeysInitialized && isAltDown && isWinDown && !isCtrlDown)
                                {
                                    _otherKeyWhileWin = true;
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.ToggleDockAutoHide();
                                    }));
                                    return true;
                                }
                            }

                            // Hotkey: Win + Ctrl + F4 -> Close current Space
                            if (vkCode == 0x73) // F4
                            {
                                bool isCtrlDown = ((NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA2) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA3) & 0x8000) != 0);
                                bool isAltDown = IsPhysicalAltDown();
                                bool isWinDown = IsPhysicalWinDown();
                                if (isWinDown && isCtrlDown && !isAltDown)
                                {
                                    _otherKeyWhileWin = true;
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.CloseSpace(ShellController.Instance.Config.CurrentSpaceIndex);
                                    }));
                                    return true;
                                }
                            }

                            // Hotkey: Unmodified F3 -> Mission Control (disabled inside fullscreen apps)
                            if (!_hotkeysInitialized && vkCode == 0x72)
                            {
                                bool isCtrlDown = ((NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA2) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA3) & 0x8000) != 0);
                                bool isAltDown = IsPhysicalAltDown();
                                bool isShiftDown = ((NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA0) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA1) & 0x8000) != 0);
                                bool isWinDown = IsPhysicalWinDown();
                                if (!isCtrlDown && !isAltDown && !isShiftDown && !isWinDown && !ShellController.Instance.IsFullscreenUiHidden)
                                {
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.ToggleWindowSwitcher();
                                    }));
                                    return true;
                                }
                            }

                            // Hotkey: Ctrl + Alt + Up -> Mission Control
                            if (!_hotkeysInitialized && vkCode == 0x26)
                            {
                                bool isCtrlDown = ((NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA2) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA3) & 0x8000) != 0);
                                bool isAltDown = IsPhysicalAltDown();
                                bool isShiftDown = ((NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA0) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA1) & 0x8000) != 0);
                                bool isWinDown = IsPhysicalWinDown();
                                if (isCtrlDown && isAltDown && !isShiftDown && !isWinDown)
                                {
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.ToggleWindowSwitcher();
                                    }));
                                    return true;
                                }
                            }

                            // Hotkey: Ctrl + Alt + Down -> App Exposé
                            if (!_hotkeysInitialized && vkCode == 0x28)
                            {
                                bool isCtrlDown = ((NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA2) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA3) & 0x8000) != 0);
                                bool isAltDown = IsPhysicalAltDown();
                                bool isShiftDown = ((NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA0) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA1) & 0x8000) != 0);
                                bool isWinDown = IsPhysicalWinDown();
                                if (isCtrlDown && isAltDown && !isShiftDown && !isWinDown)
                                {
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.ToggleAppExpose();
                                    }));
                                    return true;
                                }
                            }

                            // Hotkey: Win + Ctrl + Left/Right or Ctrl + Alt + Left/Right -> Switch Spaces
                            if (vkCode == 0x25 || vkCode == 0x27)
                            {
                                bool isCtrlDown = ((NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA2) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA3) & 0x8000) != 0);
                                bool isAltDown = IsPhysicalAltDown();
                                bool isShiftDown = ((NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA0) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA1) & 0x8000) != 0);
                                bool isWinDown = IsPhysicalWinDown();
                                bool winCtrlCombo = isCtrlDown && isWinDown && !isAltDown && !isShiftDown;
                                bool ctrlAltCombo = isCtrlDown && isAltDown && !isWinDown && !isShiftDown;
                                if (winCtrlCombo || ctrlAltCombo)
                                {
                                    if (isWinDown) _otherKeyWhileWin = true;
                                    int diff = (vkCode == 0x27) ? 1 : -1;
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        LauncherConfig cfg = ShellController.Instance.Config;
                                        int current = cfg.CurrentSpaceIndex < 0 ? 0 : cfg.CurrentSpaceIndex;
                                        int target = current + diff;
                                        if (target < 0) return;
                                        ShellController.Instance.SwitchToSpace(target);
                                    }));
                                    return true;
                                }
                            }

                            // Hotkey: Alt + Tab -> macOS Command+Tab App Switcher HUD
                            if (vkCode == 0x09)
                            {
                                bool isAltDown = (msg == 0x0104) || ((flags & 0x20) != 0) || IsPhysicalAltDown();
                                if (isAltDown)
                                {
                                    bool isWinDown = IsPhysicalWinDown();
                                    if (!isWinDown)
                                    {
                                        bool isShiftDown = ((NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA0) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA1) & 0x8000) != 0);
                                        _appSwitcherPending = true;
                                        _swallowNextTabUp = true;
                                        Dispatcher.BeginInvoke(new Action(delegate
                                        {
                                            ShellController.Instance.ShowAppSwitcher(isShiftDown, true);
                                        }));
                                        return true;
                                    }
                                    KeyboardHookHost.TraceAsync("Alt+Tab passed through because Win down (msg=0x" + msg.ToString("X") + " flags=0x" + flags.ToString("X") + ")");
                                }
                            }

                            // Hotkey: Alt + ` (Ё) -> cycle the windows of the current app.
                            // While the Cmd+Tab panel is open the same key steps backwards,
                            // exactly like macOS.
                            if (vkCode == 0xC0)
                            {
                                bool isAltDown = (msg == 0x0104) || ((flags & 0x20) != 0) || IsPhysicalAltDown();
                                bool isCtrlDown = ((NativeMethods.GetAsyncKeyState(0x11) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA2) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA3) & 0x8000) != 0);
                                bool isWinDown = IsPhysicalWinDown();
                                if (isAltDown && !isCtrlDown && !isWinDown)
                                {
                                    bool isShiftDown = ((NativeMethods.GetAsyncKeyState(0x10) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA0) & 0x8000) != 0) || ((NativeMethods.GetAsyncKeyState(0xA1) & 0x8000) != 0);
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        if (AppSwitcherWindow.Active) ShellController.Instance.ShowAppSwitcher(true, true);
                                        else ShellController.Instance.CycleWindowsOfCurrentApp(isShiftDown);
                                    }));
                                    return true;
                                }
                            }

                            // When App Switcher HUD is open: arrows step, Enter confirms, Q quits, H hides, Esc cancels
                            if (AppSwitcherWindow.Active)
                            {
                                if (vkCode == 0x25) // Left arrow -> step back
                                {
                                    bool holdAlt = _appSwitcherPending;
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.ShowAppSwitcher(true, holdAlt);
                                    }));
                                    return true;
                                }
                                if (vkCode == 0x27) // Right arrow -> step forward
                                {
                                    bool holdAlt = _appSwitcherPending;
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.ShowAppSwitcher(false, holdAlt);
                                    }));
                                    return true;
                                }
                                if (vkCode == 0x0D) // Enter -> commit
                                {
                                    _appSwitcherPending = false;
                                    _swallowNextTabUp = false;
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.CommitAppSwitcher();
                                    }));
                                    return true;
                                }
                                if (vkCode == 0x51) // 'Q'
                                {
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.AppSwitcherQuit();
                                    }));
                                    return true;
                                }
                                if (vkCode == 0x48) // 'H'
                                {
                                    _appSwitcherPending = false;
                                    _swallowNextTabUp = false;
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.AppSwitcherHide();
                                    }));
                                    return true;
                                }
                                if (vkCode == 0x1B) // Esc
                                {
                                    _appSwitcherPending = false;
                                    _swallowNextTabUp = false;
                                    Dispatcher.BeginInvoke(new Action(delegate
                                    {
                                        ShellController.Instance.CancelAppSwitcher();
                                    }));
                                    return true;
                                }
                            }
                        }
                    }
                }
            }
            return false;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_taskbarCreatedMsg != 0 && (uint)msg == _taskbarCreatedMsg)
            {
                _appBarRegistered = false;
                if (_suspendedForFullscreen ||
                    (ShellController.Instance != null && ShellController.Instance.IsFullscreenUiHidden))
                {
                    ForceHideNativeTaskbarsForFullscreen();
                    NativeMethods.SetFullMonitorWorkAreaNonBlocking();
                }
                else
                {
                    EnforceWorkArea();
                }
                return IntPtr.Zero;
            }
            if (_appBarCallbackMsg != 0 && (uint)msg == _appBarCallbackMsg)
            {
                int notifyCode = wParam.ToInt32();
                if (notifyCode == 1) // ABN_POSCHANGED
                {
                    if (_suspendedForFullscreen ||
                        (ShellController.Instance != null && ShellController.Instance.IsFullscreenUiHidden))
                    {
                        ForceHideNativeTaskbarsForFullscreen();
                        NativeMethods.SetFullMonitorWorkAreaNonBlocking();
                    }
                    else
                    {
                        EnforceWorkArea();
                    }
                }
                else if (notifyCode == 2) // ABN_FULLSCREENAPP
                {
                    if (!Dispatcher.HasShutdownStarted)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (ShellController.Instance != null)
                            {
                                ShellController.Instance.SyncFullscreenUi();
                            }
                        }));
                    }
                }
            }
            return IntPtr.Zero;
        }

        public void UpdateDimensionsForScreen()
        {
            try
            {
                Left = 0;
                Top = 0;
                Width = SystemParameters.PrimaryScreenWidth;
                Height = 28;
                WindowInteropHelper helper = new WindowInteropHelper(this);
                if (helper.Handle != IntPtr.Zero)
                {
                    if (_suspendedForFullscreen ||
                        (ShellController.Instance != null && ShellController.Instance.IsFullscreenUiHidden))
                    {
                        _needsAppBarResyncAfterFullscreen = true;
                        ForceHideNativeTaskbarsForFullscreen();
                        NativeMethods.SetFullMonitorWorkAreaNonBlocking();
                        if (!_edgeRevealed && (IsVisible || Visibility == Visibility.Visible))
                        {
                            CloseActiveMenuPopup();
                            Hide();
                        }
                    }
                    else
                    {
                        if (_appBarRegistered) SetAppBarPosition(helper);
                        EnforceWorkArea();
                    }
                }
            }
            catch { }
        }

        private void RegisterAppBar()
        {
            try
            {
                WindowInteropHelper helper = new WindowInteropHelper(this);
                if (helper.Handle == IntPtr.Zero) return;
                if (_appBarCallbackMsg == 0)
                {
                    _appBarCallbackMsg = NativeMethods.RegisterWindowMessage("TahoeAppBarCallbackMsg");
                }
                if (_taskbarCreatedMsg == 0)
                {
                    _taskbarCreatedMsg = NativeMethods.RegisterWindowMessage("TaskbarCreated");
                }
                NativeMethods.APPBARDATA abd = new NativeMethods.APPBARDATA();
                abd.cbSize = Marshal.SizeOf(abd);
                abd.hWnd = helper.Handle;
                abd.uCallbackMessage = _appBarCallbackMsg;
                uint regRes = NativeMethods.SHAppBarMessage(NativeMethods.ABM_NEW, ref abd);
                _appBarRegistered = (regRes != 0);

                // Reserve the strip once, at registration time. Doing this on every work-area
                // refresh meant a synchronous Explorer round-trip from the UI thread.
                SetAppBarPosition(helper);
            }
            catch { }
        }

        /// <summary>Tells Explorer which screen edge the bar reserves (one call per registration).</summary>
        private void SetAppBarPosition(WindowInteropHelper helper)
        {
            try
            {
                if (!_appBarRegistered || helper.Handle == IntPtr.Zero) return;
                PresentationSource source = PresentationSource.FromVisual(this);
                double dpiScale = 1.0;
                if (source != null && source.CompositionTarget != null)
                {
                    dpiScale = source.CompositionTarget.TransformToDevice.M11;
                }
                int pixelWidth = (int)Math.Round(SystemParameters.PrimaryScreenWidth * dpiScale);
                bool showBar = ShellController.Instance == null || ShellController.Instance.Config.ShowTopBar;
                int barPixelHeight = showBar ? (int)Math.Round(28 * dpiScale) : 0;

                NativeMethods.APPBARDATA abd = new NativeMethods.APPBARDATA();
                abd.cbSize = Marshal.SizeOf(abd);
                abd.hWnd = helper.Handle;
                abd.uEdge = NativeMethods.ABE_TOP;
                abd.rc.Left = 0;
                abd.rc.Top = 0;
                abd.rc.Right = pixelWidth;
                abd.rc.Bottom = barPixelHeight;
                NativeMethods.SHAppBarMessage(NativeMethods.ABM_QUERYPOS, ref abd);
                abd.rc.Left = 0;
                abd.rc.Top = 0;
                abd.rc.Right = pixelWidth;
                abd.rc.Bottom = barPixelHeight;
                NativeMethods.SHAppBarMessage(NativeMethods.ABM_SETPOS, ref abd);
            }
            catch { }
        }

        public void EnforceWorkAreaPublic()
        {
            EnforceWorkArea();
        }

        private bool _enforcingWorkArea;

        private void EnforceWorkArea()
        {
            if (_suspendedForFullscreen) return;
            if (ShellController.Instance != null && ShellController.Instance.IsFullscreenUiHidden) return;
            // The appbar callback can re-enter this from Explorer's ABN_POSCHANGED while the
            // first call is still running; recursion here used to be the start of a deadlock.
            if (_enforcingWorkArea) return;
            _enforcingWorkArea = true;
            try
            {
                NativeMethods.HideNativeTaskbars();
                WindowInteropHelper helper = new WindowInteropHelper(this);
                if (helper.Handle == IntPtr.Zero) return;

                PresentationSource source = PresentationSource.FromVisual(this);
                double dpiScale = 1.0;
                if (source != null && source.CompositionTarget != null)
                {
                    dpiScale = source.CompositionTarget.TransformToDevice.M11;
                }
                int pixelWidth = (int)Math.Round(SystemParameters.PrimaryScreenWidth * dpiScale);
                int screenPixelHeight = (int)Math.Round(SystemParameters.PrimaryScreenHeight * dpiScale);
                bool showBar = ShellController.Instance == null || ShellController.Instance.Config.ShowTopBar;
                int barPixelHeight = showBar ? (int)Math.Round(28 * dpiScale) : 0;

                if (!_appBarRegistered) RegisterAppBar();

                NativeMethods.RECT workRect = new NativeMethods.RECT();
                workRect.Left = 0;
                workRect.Top = barPixelHeight;
                workRect.Right = pixelWidth;
                workRect.Bottom = screenPixelHeight;

                bool taskbarVisibleBySetting = ShellController.Instance != null &&
                    (ShellController.Instance.TaskbarTemporarilyShown ||
                     (ShellController.Instance.Config != null && !ShellController.Instance.Config.HideWindowsTaskbar));
                if (taskbarVisibleBySetting)
                {
                    IntPtr trayHwnd = NativeMethods.FindWindow("Shell_TrayWnd", null);
                    NativeMethods.RECT trayRc;
                    if (trayHwnd != IntPtr.Zero &&
                        NativeMethods.IsWindowVisible(trayHwnd) &&
                        NativeMethods.GetWindowRect(trayHwnd, out trayRc) &&
                        trayRc.Top > barPixelHeight + 200 &&
                        trayRc.Bottom >= screenPixelHeight - 4)
                    {
                        workRect.Bottom = Math.Min(workRect.Bottom, trayRc.Top);
                    }
                }
                NativeMethods.RECT curRect = new NativeMethods.RECT();
                if (NativeMethods.SystemParametersInfoRect(0x0030, 0, ref curRect, 0))
                {
                    if (curRect.Top != workRect.Top || curRect.Bottom != workRect.Bottom || curRect.Left != workRect.Left || curRect.Right != workRect.Right)
                    {
                        // Flags 0: apply the work area without broadcasting WM_SETTINGCHANGE,
                        // which is synchronous and can stall on a busy application.
                        NativeMethods.SystemParametersInfoRect(0x002F, 0, ref workRect, 0);
                    }
                }
                else
                {
                    NativeMethods.SystemParametersInfoRect(0x002F, 0, ref workRect, 0);
                }
                NativeMethods.HideNativeTaskbars();
            }
            catch { }
            finally
            {
                _enforcingWorkArea = false;
            }
        }

        private bool _suspendedForFullscreen;
        private bool _edgeRevealed;
        private bool _needsAppBarResyncAfterFullscreen;

        /// <summary>True once the window has been shown at least once; the watchdog uses it to
        /// tell "not shown yet" apart from "was shown and lost its HWND".</summary>
        public bool EverLoaded { get; private set; }


        private static void ForceHideNativeTaskbarsForFullscreen()
        {
            try
            {
                NativeMethods.HideNativeTaskbars(true);
            }
            catch { }
        }

        /// <summary>
        /// Gets the bar out of the way of a fullscreen app: closes any open dropdown menu,
        /// hides the menu bar, ensures the Windows native taskbar stays hidden, and restores
        /// the work area to the full monitor non-blockingly (flags = 0) so borderless games
        /// do not sit below an empty 28 px gap.
        /// </summary>
        public void SuspendForFullscreen()
        {
            _suspendedForFullscreen = true;
            _edgeRevealed = false;
            try
            {
                if (_nowPlayingEqBars != null) _nowPlayingEqBars.ForceStop();
                CloseActiveMenuPopup();
                if (IsVisible || Visibility == Visibility.Visible)
                {
                    Hide();
                }
                ForceHideNativeTaskbarsForFullscreen();
                NativeMethods.SetFullMonitorWorkAreaNonBlocking();
            }
            catch { }
        }

        public void ResumeFromFullscreen()
        {
            if (!_suspendedForFullscreen) return;
            _suspendedForFullscreen = false;
            _edgeRevealed = false;
            try
            {
                bool showBar = ShellController.Instance == null || ShellController.Instance.Config == null || ShellController.Instance.Config.ShowTopBar;
                if (showBar)
                {
                    if (!IsVisible) Show();
                }
                else
                {
                    CloseActiveMenuPopup();
                    if (IsVisible) Hide();
                }

                if (_needsAppBarResyncAfterFullscreen)
                {
                    _needsAppBarResyncAfterFullscreen = false;
                    WindowInteropHelper helper = new WindowInteropHelper(this);
                    if (_appBarRegistered && helper.Handle != IntPtr.Zero)
                    {
                        SetAppBarPosition(helper);
                    }
                }
                EnforceWorkArea();
                UpdateNowPlayingPill();
            }
            catch { }
        }

        /// <summary>
        /// Reveals or hides the menu bar while a fullscreen app is in front. macOS does this
        /// when the pointer touches the top edge; the bar stays "suspended" either way, so the
        /// fullscreen poll keeps ownership of the state.
        /// </summary>
        public void SetFullscreenEdgeRevealed(bool revealed)
        {
            if (!_suspendedForFullscreen)
            {
                if (!revealed) _edgeRevealed = false;
                return;
            }
            try
            {
                if (revealed)
                {
                    bool showBar = ShellController.Instance == null || ShellController.Instance.Config == null || ShellController.Instance.Config.ShowTopBar;
                    if (!showBar)
                    {
                        _edgeRevealed = false;
                        return;
                    }
                    _edgeRevealed = true;
                    if (!IsVisible) Show();
                    UpdateNowPlayingPill();
                }
                else
                {
                    _edgeRevealed = false;
                    if (_nowPlayingEqBars != null) _nowPlayingEqBars.ForceStop();
                    CloseActiveMenuPopup();
                    if (IsVisible || Visibility == Visibility.Visible) Hide();
                }
            }
            catch { }
        }

        public bool SuspendedForFullscreen
        {
            get { return _suspendedForFullscreen; }
        }

        public bool FullscreenEdgeRevealed
        {
            get { return _edgeRevealed; }
        }

        public void UnregisterAndRestoreWorkArea()
        {
            try
            {
                _suspendedForFullscreen = false;
                _edgeRevealed = false;
                CloseActiveMenuPopup();
                if (_kbHook != null)
                {
                    _kbHook.Dispose();
                    _kbHook = null;
                }
                WindowInteropHelper helper = new WindowInteropHelper(this);
                if (_appBarRegistered)
                {
                    NativeMethods.APPBARDATA abd = new NativeMethods.APPBARDATA();
                    abd.cbSize = Marshal.SizeOf(abd);
                    abd.hWnd = helper.Handle;
                    NativeMethods.SHAppBarMessage(NativeMethods.ABM_REMOVE, ref abd);
                    _appBarRegistered = false;
                }
            }
            catch { }
        }

    }
}
