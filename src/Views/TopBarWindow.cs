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
    public class TopBarWindow : Window
    {
        private TextBlock _activeAppText;
        private TextBlock _clockText;
        private Border _networkBtn;
        private Border _networkIconHost;
        private NetworkKind _lastNetworkKind = NetworkKind.Disconnected;
        private int _networkPollCounter = 0;
        private Border _soundBtn;
        private Border _soundIconHost;
        private string _lastSoundIconState = "";
        private int _soundPollCounter = 0;
        private Border _spaceBtn;
        private TextBlock _spaceText;
        private string _lastSpaceLabel = "";
        private Border _nowPlayingBtn;
        private Border _nowPlayingThumbBorder;
        private Image _nowPlayingThumbImage;
        private MiniEqualizerBars _nowPlayingEqBars;
        private Border _nowPlayingIconHost;
        private TextBlock _nowPlayingTitle;
        private Color _lastNowPlayingAccent = Colors.Transparent;
        private bool _lastNowPlayingCustomAccent = false;
        private TextBlock _langText;
        private TextBlock _cpuMemText;
        private Border _focusIndicator;
        private Border _focusIconHost;
        private Popup _activeMenuPopup;
        private Border _activeMenuButton;
        private FrameworkElement _lastMenuClosedTarget;
        private DateTime _lastMenuClosedAt = DateTime.MinValue;
        private readonly List<MenuButtonEntry> _leftMenuEntries = new List<MenuButtonEntry>();
        private HwndSource _hwndSource;
        private bool _appBarRegistered = false;
        private uint _appBarCallbackMsg = 0;
        private uint _taskbarCreatedMsg = 0;
        private DispatcherTimer _pollTimer;
        private DispatcherTimer _hotCornerTimer;
        private static readonly CultureInfo RuCulture = new CultureInfo("ru-RU");
        private uint _selfPid = 0;
        private KeyboardHookHost _kbHook;
        private bool _winKeyDown = false;
        private bool _otherKeyWhileWin = false;
        private volatile bool _appSwitcherPending = false;
        private volatile bool _swallowNextTabUp = false;

        private sealed class MenuButtonEntry
        {
            public Border Button;
            public Func<List<FrameworkElement>> Builder;
        }

        private static readonly Brush _barBottomRimBrush = FreezeBrush(Color.FromArgb(62, 255, 255, 255));
        private static readonly Brush _barTopSheenBrush = FreezeLinearBrush(
            new Point(0, 0), new Point(0, 1),
            Color.FromArgb(26, 255, 255, 255),
            Color.FromArgb(0, 255, 255, 255));
        private static readonly Brush _barHoverBrush = FreezeBrush(Color.FromArgb(46, 255, 255, 255));
        private static readonly Brush _barActivePillBrush = FreezeBrush(Color.FromArgb(68, 255, 255, 255));
        private static readonly Brush _statusPillBrush = FreezeBrush(Color.FromArgb(30, 255, 255, 255));
        private static readonly Brush _statusPillHoverBrush = FreezeBrush(Color.FromArgb(56, 255, 255, 255));
        private static readonly Brush _statusPillBorderBrush = FreezeBrush(Color.FromArgb(44, 255, 255, 255));
        private static readonly Brush _barTextSoftBrush = FreezeBrush(Color.FromArgb(240, 255, 255, 255));
        private static readonly Brush _barTextSecondaryBrush = FreezeBrush(Color.FromArgb(222, 245, 245, 247));
        private static readonly Brush _langBorderBrush = FreezeBrush(Color.FromArgb(140, 255, 255, 255));
        private static readonly Brush _dimmedWhiteBrush = FreezeBrush(Color.FromArgb(120, 255, 255, 255));
        private static readonly Brush _menuShortcutHoverBrush = FreezeBrush(Color.FromArgb(228, 255, 255, 255));
        private static readonly Brush _focusPillBrush = FreezeBrush(Color.FromArgb(95, 118, 92, 238));
        private static readonly Brush _focusPillHoverBrush = FreezeBrush(Color.FromArgb(140, 130, 108, 250));
        private static readonly Brush _focusPillBorderBrush = FreezeBrush(Color.FromArgb(135, 180, 162, 255));
        private static readonly Geometry _appleLogoGeom = FreezeGeometry(Geometry.Parse("M 11.1,5.2 C 10.4,5.2 9.4,5.8 8.9,5.8 C 8.4,5.8 7.5,5.2 6.6,5.2 C 5.1,5.2 3.5,6.4 3.5,8.9 C 3.5,11.6 5.6,14.8 7.0,14.8 C 7.7,14.8 8.1,14.3 9.0,14.3 C 9.9,14.3 10.2,14.8 11.0,14.8 C 12.4,14.8 13.7,12.5 14.1,11.3 C 12.3,10.5 12.0,7.7 13.9,6.6 C 13.2,5.6 12.1,5.2 11.1,5.2 Z M 10.6,2.2 C 9.6,2.3 8.5,3.2 8.7,4.6 C 9.8,4.7 10.9,3.8 10.6,2.2 Z"));

        private static Brush FreezeBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        private static Brush FreezeLinearBrush(Point start, Point end, Color c0, Color c1)
        {
            LinearGradientBrush b = new LinearGradientBrush(c0, c1, start, end);
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        private static Geometry FreezeGeometry(Geometry g)
        {
            if (g != null && g.CanFreeze) g.Freeze();
            return g;
        }

        public bool HasOpenMenu
        {
            get { return _activeMenuPopup != null && _activeMenuPopup.IsOpen; }
        }

        private void OnNetworkStatusChanged()
        {
            try
            {
                if (!Dispatcher.HasShutdownStarted)
                {
                    Dispatcher.BeginInvoke(new Action(delegate { UpdateNetworkIcon(); }));
                }
            }
            catch { }
        }

        private void OnMediaUpdated()
        {
            try
            {
                if (!Dispatcher.HasShutdownStarted)
                {
                    Dispatcher.BeginInvoke(new Action(delegate { UpdateNowPlayingPill(); }));
                }
            }
            catch { }
        }

        public TopBarWindow()
        {
            Title = "Tahoe Menu Bar";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Left = 0;
            Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = 28;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            BuildUI();

            NetworkHelper.StatusUpdated += OnNetworkStatusChanged;
            NetworkHelper.WifiStateChanged += OnNetworkStatusChanged;
            NowPlayingManager.Instance.MediaUpdated += OnMediaUpdated;

            SourceInitialized += OnSourceInitialized;
            Closed += OnClosed;

            try
            {
                using (Process self = Process.GetCurrentProcess()) _selfPid = (uint)self.Id;
            }
            catch { }

            _pollTimer = new DispatcherTimer();
            _pollTimer.Interval = TimeSpan.FromMilliseconds(1000); // 1.0s instead of 200ms
            _pollTimer.Tick += OnPollTick;
            _pollTimer.Start();
            // Deliberately no OnPollTick() here: the window is not shown yet, the controller
            // has not finished assembling the shell and the fullscreen state would be acted
            // on before the bar exists (which left the shell with no chrome at all).

            _suspendedForFullscreen = (ShellController.Instance != null && ShellController.Instance.IsFullscreenUiHidden);

            Loaded += delegate
            {
                EverLoaded = true;
            };

            IsVisibleChanged += delegate
            {
                if (IsVisible && _suspendedForFullscreen && !_edgeRevealed)
                {
                    CloseActiveMenuPopup();
                    if (!Dispatcher.HasShutdownStarted)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (_suspendedForFullscreen && !_edgeRevealed && (IsVisible || Visibility == Visibility.Visible))
                            {
                                CloseActiveMenuPopup();
                                try { Hide(); } catch { }
                            }
                        }), DispatcherPriority.Send);
                    }
                }
            };

            // Cheap 150 ms timer just for screen corners: keeps corner response snappy
            // without paying for the full 1 s status-bar refresh. While suspended for
            // fullscreen, also re-hides the Windows native taskbar if Explorer popped it back up.
            _hotCornerTimer = new DispatcherTimer();
            _hotCornerTimer.Interval = TimeSpan.FromMilliseconds(150);
            _hotCornerTimer.Tick += delegate
            {
                if (_suspendedForFullscreen)
                {
                    ForceHideNativeTaskbarsForFullscreen();
                    if (!_edgeRevealed && (IsVisible || Visibility == Visibility.Visible))
                    {
                        CloseActiveMenuPopup();
                        try { Hide(); } catch { }
                    }
                    return;
                }
                if (ShellController.Instance == null) return;
                NativeMethods.POINT hp;
                if (NativeMethods.GetCursorPos(out hp))
                {
                    ShellController.Instance.CheckHotCorners(hp.X, hp.Y);
                }
            };
            _hotCornerTimer.Start();
        }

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

                            // Hotkey: Win + Shift + A -> Launcher Settings Hub
                            if (vkCode == 0x41) // 'A'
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

                                    if (isAltDown && !isCtrlDown)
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
                                                StringBuilder sbCls = new StringBuilder(64);
                                                NativeMethods.GetClassName(fg, sbCls, sbCls.Capacity);
                                                string cls = sbCls.ToString();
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
                            if (vkCode == 0x56) // 'V'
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
                            if (vkCode == 0x53) // 'S'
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
                            if (vkCode == 0x4F) // 'O'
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
                            if (vkCode == 0x42)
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
                                if (isAltDown && isWinDown && !isCtrlDown)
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
                            if (vkCode == 0x72)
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
                            if (vkCode == 0x26)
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
                            if (vkCode == 0x28)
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

        private void CloseActiveMenuPopup()
        {
            try
            {
                Popup oldPopup = _activeMenuPopup;
                Border oldBtn = _activeMenuButton;
                _activeMenuPopup = null;
                _activeMenuButton = null;
                if (oldBtn != null) oldBtn.Background = Brushes.Transparent;
                if (oldPopup != null && oldPopup.IsOpen)
                {
                    oldPopup.IsOpen = false;
                }
            }
            catch { }
        }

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
                NativeMethods.UnregisterHotKey(helper.Handle, 9001);
                NativeMethods.UnregisterHotKey(helper.Handle, 9002);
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

        private void OnClosed(object sender, EventArgs e)
        {
            try
            {
                NetworkHelper.StatusUpdated -= OnNetworkStatusChanged;
                NetworkHelper.WifiStateChanged -= OnNetworkStatusChanged;
                NowPlayingManager.Instance.MediaUpdated -= OnMediaUpdated;
                if (_nowPlayingEqBars != null) _nowPlayingEqBars.ForceStop();
                if (_pollTimer != null) _pollTimer.Stop();
                if (_hotCornerTimer != null) _hotCornerTimer.Stop();
                if (_hwndSource != null)
                {
                    _hwndSource.RemoveHook(WndProc);
                    _hwndSource = null;
                }
            }
            catch { }
            UnregisterAndRestoreWorkArea();
            if (ShellController.Instance == null ||
                (ShellController.Instance.IsCleanShutdown && !ShellController.Instance.IsRestarting))
            {
                NativeMethods.RestoreNativeTaskbars();
            }
        }

        private void BuildUI()
        {
            _leftMenuEntries.Clear();

            Border barBorder = new Border();
            barBorder.Background = LiquidGlassTheme.CreateGlassBrush(184, 206);
            barBorder.BorderBrush = _barBottomRimBrush;
            barBorder.BorderThickness = new Thickness(0, 0, 0, 1);

            Grid barShell = new Grid();
            Border topSheen = new Border
            {
                Height = 10,
                VerticalAlignment = VerticalAlignment.Top,
                Background = _barTopSheenBrush,
                IsHitTestVisible = false
            };
            barShell.Children.Add(topSheen);

            Grid rootGrid = new Grid();
            rootGrid.Margin = new Thickness(8, 0, 10, 0);
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel leftStack = new StackPanel();
            leftStack.Orientation = Orientation.Horizontal;
            leftStack.VerticalAlignment = VerticalAlignment.Center;

            Border sysMenuBtn = CreateLeftMenuButton(CreateAppleLogoPath(), BuildSystemMenuItems);
            sysMenuBtn.Padding = new Thickness(9, 3, 9, 3);
            leftStack.Children.Add(sysMenuBtn);

            _activeAppText = new TextBlock();
            _activeAppText.Text = "Рабочий стол";
            _activeAppText.FontWeight = FontWeights.Bold;
            _activeAppText.FontSize = 13;
            _activeAppText.Foreground = Brushes.White;
            _activeAppText.VerticalAlignment = VerticalAlignment.Center;
            Border appBtn = CreateLeftMenuButton(_activeAppText, BuildActiveAppMenuItems);
            leftStack.Children.Add(appBtn);

            leftStack.Children.Add(CreateTextMenuButton("Файл", BuildFileMenuItems));
            leftStack.Children.Add(CreateTextMenuButton("Правка", BuildEditMenuItems));
            leftStack.Children.Add(CreateTextMenuButton("Вид", BuildViewMenuItems));
            leftStack.Children.Add(CreateTextMenuButton("Переход", BuildGoMenuItems));
            leftStack.Children.Add(CreateTextMenuButton("Окно", BuildWindowMenuItems));
            leftStack.Children.Add(CreateTextMenuButton("Справка", BuildHelpMenuItems));

            Grid.SetColumn(leftStack, 0);
            rootGrid.Children.Add(leftStack);

            StackPanel rightStack = new StackPanel();
            rightStack.Orientation = Orientation.Horizontal;
            rightStack.VerticalAlignment = VerticalAlignment.Center;

            // Compact Now Playing pill (event-driven WinRT SMTC, opens Liquid Glass mini-player popover)
            StackPanel npInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _nowPlayingThumbBorder = new Border
            {
                Width = 15,
                Height = 15,
                CornerRadius = new CornerRadius(3.5),
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            RectangleGeometry thumbClip = new RectangleGeometry(new Rect(0.0, 0.0, 15.0, 15.0), 3.5, 3.5);
            if (thumbClip.CanFreeze) thumbClip.Freeze();
            _nowPlayingThumbBorder.Clip = thumbClip;
            _nowPlayingThumbImage = new Image
            {
                Stretch = Stretch.UniformToFill,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _nowPlayingThumbBorder.Child = _nowPlayingThumbImage;
            npInner.Children.Add(_nowPlayingThumbBorder);

            _nowPlayingEqBars = new MiniEqualizerBars(10.5, 2.0, 1.4, LiquidGlassTheme.AccentBlueBrush);
            _nowPlayingEqBars.Margin = new Thickness(0, 0, 5, 0);
            _nowPlayingEqBars.Visibility = Visibility.Collapsed;
            npInner.Children.Add(_nowPlayingEqBars);

            _nowPlayingIconHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0),
                Child = LiquidGlassTheme.CreateSfIcon("music", 12.0, LiquidGlassTheme.AccentBlueBrush)
            };
            npInner.Children.Add(_nowPlayingIconHost);
            _nowPlayingTitle = new TextBlock
            {
                Text = "",
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = _barTextSoftBrush,
                MaxWidth = 165.0,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            npInner.Children.Add(_nowPlayingTitle);

            _nowPlayingBtn = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 2, 8, 2),
                Margin = new Thickness(1, 2, 4, 2),
                Background = _statusPillBrush,
                BorderBrush = _statusPillBorderBrush,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed,
                Child = npInner
            };
            _nowPlayingBtn.MouseEnter += delegate { _nowPlayingBtn.Background = _statusPillHoverBrush; };
            _nowPlayingBtn.MouseLeave += delegate { _nowPlayingBtn.Background = _statusPillBrush; };
            _nowPlayingBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                double anchorCenterX = -1.0;
                try
                {
                    Point ptPx = _nowPlayingBtn.PointToScreen(new Point(_nowPlayingBtn.ActualWidth / 2.0, 0.0));
                    double dpi = NativeMethods.GetDpiScale(this);
                    if (dpi <= 0.0) dpi = 1.0;
                    anchorCenterX = ptPx.X / dpi;
                }
                catch { }
                if (ShellController.Instance != null) ShellController.Instance.ToggleNowPlayingPopover(anchorCenterX);
            };
            _nowPlayingBtn.MouseDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Right)
                {
                    e.Handled = true;
                    NowPlayingManager.Instance.PlayPause();
                }
            };
            rightStack.Children.Add(_nowPlayingBtn);

            _cpuMemText = new TextBlock();
            _cpuMemText.Text = "ОЗУ 42%";
            _cpuMemText.FontSize = 11.5;
            _cpuMemText.FontWeight = FontWeights.Medium;
            _cpuMemText.Foreground = _barTextSecondaryBrush;
            _cpuMemText.VerticalAlignment = VerticalAlignment.Center;
            Border sysBtn = CreateBarButton(_cpuMemText, delegate(object s, MouseButtonEventArgs e)
            {
                ShellController.RunProcess("taskmgr.exe", "");
            });
            sysBtn.ToolTip = "Открыть Диспетчер задач";
            rightStack.Children.Add(sysBtn);

            // Compact Space indicator pill (e.g., "1/2")
            StackPanel spaceInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            spaceInner.Children.Add(LiquidGlassTheme.CreateSfIcon("spaces", 12.5, _barTextSoftBrush));
            _spaceText = new TextBlock
            {
                Text = "1/1",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            spaceInner.Children.Add(_spaceText);

            _spaceBtn = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(2, 2, 2, 2),
                Background = _statusPillBrush,
                BorderBrush = _statusPillBorderBrush,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = "Пространства (клик — Mission Control, колёсико — переключение)",
                Child = spaceInner
            };
            _spaceBtn.MouseEnter += delegate { _spaceBtn.Background = _statusPillHoverBrush; };
            _spaceBtn.MouseLeave += delegate { _spaceBtn.Background = _statusPillBrush; };
            _spaceBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (ShellController.Instance != null) ShellController.Instance.ToggleWindowSwitcher();
            };
            _spaceBtn.MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                e.Handled = true;
                if (ShellController.Instance != null && ShellController.Instance.Config != null)
                {
                    int count = (ShellController.Instance.Config.Spaces != null && ShellController.Instance.Config.Spaces.Count > 0)
                        ? ShellController.Instance.Config.Spaces.Count
                        : 1;
                    int cur = ShellController.Instance.Config.CurrentSpaceIndex;
                    if (cur < 0 || cur >= count) cur = 0;
                    int next = (e.Delta > 0) ? (cur + 1) : (cur - 1);
                    if (next < 0) next = 0;
                    if (next >= count) next = count - 1;
                    if (next != cur)
                    {
                        ShellController.Instance.SwitchToSpace(next);
                    }
                    UpdateSpaceIndicator();
                }
            };
            rightStack.Children.Add(_spaceBtn);

            Border langBadge = new Border();
            langBadge.BorderBrush = _langBorderBrush;
            langBadge.BorderThickness = new Thickness(1);
            langBadge.CornerRadius = new CornerRadius(3.5);
            langBadge.Padding = new Thickness(4, 0.5, 4, 0.5);
            langBadge.VerticalAlignment = VerticalAlignment.Center;
            _langText = new TextBlock();
            _langText.Text = "RU";
            _langText.FontSize = 10.5;
            _langText.FontWeight = FontWeights.Bold;
            _langText.Foreground = Brushes.White;
            langBadge.Child = _langText;

            Border langBtn = CreateBarButton(langBadge, delegate(object s, MouseButtonEventArgs e)
            {
                SwitchKeyboardLayout();
            });
            langBtn.ToolTip = "Переключить раскладку клавиатуры";
            rightStack.Children.Add(langBtn);

            _networkIconHost = new Border { VerticalAlignment = VerticalAlignment.Center };
            _networkBtn = CreateBarButton(_networkIconHost, delegate(object s, MouseButtonEventArgs e)
            {
                if (ShellController.Instance != null) ShellController.Instance.ToggleNetworkMenu();
            });
            _networkBtn.ToolTip = "Сеть и Интернет";
            UpdateNetworkIcon();
            rightStack.Children.Add(_networkBtn);

            _soundIconHost = new Border { VerticalAlignment = VerticalAlignment.Center };
            _soundBtn = CreateBarButton(_soundIconHost, delegate(object s, MouseButtonEventArgs e)
            {
                if (ShellController.Instance != null) ShellController.Instance.ToggleSoundMenu();
            });
            _soundBtn.ToolTip = "Звук и аудиоустройства (колёсико — громкость)";
            _soundBtn.MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                e.Handled = true;
                if (ShellController.Instance != null)
                {
                    double delta = (e.Delta > 0) ? 0.05 : -0.05;
                    ShellController.Instance.AdjustVolumeByDelta(delta);
                    UpdateSoundIcon();
                }
            };
            UpdateSoundIcon();
            rightStack.Children.Add(_soundBtn);

            Border bgTasksBtn = CreateBarButton(LiquidGlassTheme.CreateSfIcon("chevron-up", 14.0, Brushes.White),
                delegate(object s, MouseButtonEventArgs e)
                {
                    if (ShellController.Instance != null) ShellController.Instance.ToggleBackgroundTasks();
                });
            bgTasksBtn.ToolTip = "Фоновые задачи и трей (Win+B)";
            rightStack.Children.Add(bgTasksBtn);

            Border searchBtn = CreateBarButton(LiquidGlassTheme.CreateSfIcon("search", 14.0, Brushes.White),
                delegate(object s, MouseButtonEventArgs e)
                {
                    if (ShellController.Instance != null) ShellController.Instance.ToggleSpotlight();
                });
            searchBtn.ToolTip = "Быстрый поиск (Alt+Пробел)";
            rightStack.Children.Add(searchBtn);

            _focusIconHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Child = LiquidGlassTheme.CreateSfIcon("moon", 12.0, Brushes.White)
            };
            StackPanel focusInner = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            focusInner.Children.Add(_focusIconHost);
            focusInner.Children.Add(new TextBlock
            {
                Text = "Фокус",
                FontSize = 11.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            _focusIndicator = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(2, 2, 2, 2),
                Background = _focusPillBrush,
                BorderBrush = _focusPillBorderBrush,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = "Фокус: Не беспокоить (клик — выключить)",
                Visibility = Visibility.Collapsed,
                Child = focusInner
            };
            _focusIndicator.MouseEnter += delegate { _focusIndicator.Background = _focusPillHoverBrush; };
            _focusIndicator.MouseLeave += delegate { _focusIndicator.Background = _focusPillBrush; };
            _focusIndicator.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (ShellController.Instance != null) ShellController.Instance.ToggleFocusMode();
            };
            rightStack.Children.Add(_focusIndicator);

            Border ccBtn = CreateBarButton(CreateControlCenterIcon(),
                delegate(object s, MouseButtonEventArgs e)
                {
                    if (ShellController.Instance != null) ShellController.Instance.ToggleControlCenter();
                });
            ccBtn.ToolTip = "Пункт управления";
            rightStack.Children.Add(ccBtn);

            _clockText = new TextBlock();
            _clockText.Text = "Вс, 8 нояб.  15:00";
            _clockText.FontSize = 12.5;
            _clockText.FontWeight = FontWeights.Medium;
            _clockText.Foreground = Brushes.White;
            _clockText.VerticalAlignment = VerticalAlignment.Center;
            Border clockBtn = CreateBarButton(_clockText, delegate(object s, MouseButtonEventArgs e)
            {
                if (ShellController.Instance != null) ShellController.Instance.ToggleCalendarPopup();
            });
            clockBtn.Padding = new Thickness(8, 3, 6, 3);
            clockBtn.ToolTip = "Календарь";
            rightStack.Children.Add(clockBtn);

            Grid.SetColumn(rightStack, 2);
            rootGrid.Children.Add(rightStack);

            barShell.Children.Add(rootGrid);
            barBorder.Child = barShell;
            Content = barBorder;

            UpdateSpaceIndicator();
            UpdateNowPlayingPill();
            UpdateFocusIndicator();
        }

        private UIElement CreateAppleLogoPath()
        {
            WpfPath p = new WpfPath();
            p.Data = _appleLogoGeom;
            p.Fill = Brushes.White;
            p.Stretch = Stretch.Uniform;
            p.Width = 13;
            p.Height = 15;
            p.VerticalAlignment = VerticalAlignment.Center;
            return p;
        }

        private UIElement CreateControlCenterIcon()
        {
            Canvas c = new Canvas();
            c.Width = 16;
            c.Height = 14;
            c.VerticalAlignment = VerticalAlignment.Center;

            Rectangle r1 = new Rectangle { Width = 15, Height = 5.5, RadiusX = 2.75, RadiusY = 2.75, Stroke = Brushes.White, StrokeThickness = 1.2 };
            Canvas.SetLeft(r1, 0.5);
            Canvas.SetTop(r1, 1);
            Ellipse e1 = new Ellipse { Width = 4.5, Height = 4.5, Fill = Brushes.White };
            Canvas.SetLeft(e1, 10.2);
            Canvas.SetTop(e1, 1.5);

            Rectangle r2 = new Rectangle { Width = 15, Height = 5.5, RadiusX = 2.75, RadiusY = 2.75, Stroke = Brushes.White, StrokeThickness = 1.2 };
            Canvas.SetLeft(r2, 0.5);
            Canvas.SetTop(r2, 7.8);
            Ellipse e2 = new Ellipse { Width = 4.5, Height = 4.5, Fill = Brushes.White };
            Canvas.SetLeft(e2, 1.3);
            Canvas.SetTop(e2, 8.3);

            c.Children.Add(r1);
            c.Children.Add(e1);
            c.Children.Add(r2);
            c.Children.Add(e2);
            return c;
        }

        private Border CreateLeftMenuButton(UIElement child, Func<List<FrameworkElement>> menuBuilder)
        {
            Border b = CreateBarButton(child, delegate(object s, MouseButtonEventArgs e)
            {
                ShowMenuDropdown((FrameworkElement)s, menuBuilder(), false);
            });
            _leftMenuEntries.Add(new MenuButtonEntry { Button = b, Builder = menuBuilder });

            b.MouseEnter += delegate
            {
                if (_activeMenuPopup != null && _activeMenuPopup.IsOpen && !ReferenceEquals(_activeMenuButton, b))
                {
                    ShowMenuDropdown(b, menuBuilder(), true);
                }
            };
            return b;
        }

        private Border CreateTextMenuButton(string text, Func<List<FrameworkElement>> menuBuilder)
        {
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontSize = 13;
            tb.FontWeight = FontWeights.Medium;
            tb.Foreground = _barTextSoftBrush;
            tb.VerticalAlignment = VerticalAlignment.Center;
            return CreateLeftMenuButton(tb, menuBuilder);
        }

        private Border CreateBarButton(UIElement child, MouseButtonEventHandler onClick)
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(6);
            b.Padding = new Thickness(7, 3, 7, 3);
            b.Margin = new Thickness(1, 2, 1, 2);
            b.Background = Brushes.Transparent;
            b.Cursor = Cursors.Arrow;
            b.Child = child;

            b.MouseEnter += delegate(object s, MouseEventArgs e)
            {
                if (ReferenceEquals(_activeMenuButton, b) && _activeMenuPopup != null && _activeMenuPopup.IsOpen)
                {
                    b.Background = _barActivePillBrush;
                }
                else
                {
                    b.Background = _barHoverBrush;
                }
            };
            b.MouseLeave += delegate(object s, MouseEventArgs e)
            {
                if (ReferenceEquals(_activeMenuButton, b) && _activeMenuPopup != null && _activeMenuPopup.IsOpen)
                {
                    b.Background = _barActivePillBrush;
                }
                else
                {
                    b.Background = Brushes.Transparent;
                }
            };
            b.MouseLeftButtonDown += onClick;
            return b;
        }

        private void CheckMenuScrubAtScreenPoint(int screenX, int screenY)
        {
            for (int i = 0; i < _leftMenuEntries.Count; i++)
            {
                MenuButtonEntry entry = _leftMenuEntries[i];
                if (entry.Button == null || !entry.Button.IsVisible) continue;
                if (ReferenceEquals(entry.Button, _activeMenuButton)) continue;
                try
                {
                    Point topLeft = entry.Button.PointToScreen(new Point(0.0, 0.0));
                    Point bottomRight = entry.Button.PointToScreen(new Point(entry.Button.ActualWidth, entry.Button.ActualHeight));
                    if (screenX >= topLeft.X && screenX <= bottomRight.X &&
                        screenY >= topLeft.Y && screenY <= bottomRight.Y)
                    {
                        ShowMenuDropdown(entry.Button, entry.Builder(), true);
                        return;
                    }
                }
                catch { }
            }
        }

        private void ShowMenuDropdown(FrameworkElement anchor, List<FrameworkElement> items, bool isScrub)
        {
            if (_suspendedForFullscreen && !_edgeRevealed)
            {
                CloseActiveMenuPopup();
                return;
            }

            Border anchorBtn = anchor as Border;

            if (_activeMenuPopup != null && _activeMenuPopup.IsOpen)
            {
                FrameworkElement prevTarget = _activeMenuPopup.PlacementTarget as FrameworkElement;
                if (isScrub && ReferenceEquals(prevTarget, anchor)) return;

                Popup oldPopup = _activeMenuPopup;
                Border oldBtn = _activeMenuButton;
                _activeMenuPopup = null;
                _activeMenuButton = null;
                if (oldBtn != null) oldBtn.Background = Brushes.Transparent;
                oldPopup.IsOpen = false;

                if (!isScrub && ReferenceEquals(prevTarget, anchor))
                {
                    return;
                }
            }

            if (isScrub)
            {
                _lastMenuClosedTarget = null;
            }
            else if (anchor != null && anchor == _lastMenuClosedTarget &&
                     (DateTime.UtcNow - _lastMenuClosedAt).TotalMilliseconds < 220.0)
            {
                _lastMenuClosedTarget = null;
                return;
            }

            Popup popup = new Popup();
            popup.AllowsTransparency = true;
            popup.PlacementTarget = anchor;
            popup.Placement = PlacementMode.Bottom;
            popup.VerticalOffset = 3;
            popup.StaysOpen = false;
            popup.PopupAnimation = PopupAnimation.Fade;

            Border outer = new Border();
            outer.Margin = new Thickness(10, 4, 10, 14);
            outer.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
            outer.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            outer.BorderThickness = new Thickness(1);
            outer.CornerRadius = new CornerRadius(12);
            outer.MinWidth = 248;
            outer.Effect = LiquidGlassTheme.CreateSoftShadow(22.0, 6.0, 0.55);

            Grid outerInner = new Grid();
            outerInner.SizeChanged += delegate
            {
                double w = outerInner.ActualWidth;
                double h = outerInner.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), 11.0, 11.0);
                    if (clip.CanFreeze) clip.Freeze();
                    outerInner.Clip = clip;
                }
            };

            Border menuSheen = new Border
            {
                Height = 24.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            outerInner.Children.Add(menuSheen);

            StackPanel stack = new StackPanel { Margin = new Thickness(5) };
            foreach (FrameworkElement el in items)
            {
                stack.Children.Add(el);
            }
            outerInner.Children.Add(stack);
            outer.Child = outerInner;
            popup.Child = outer;

            UIElement attachedPopupRoot = null;
            MouseEventHandler scrubMoveHandler = null;

            popup.Opened += delegate
            {
                try
                {
                    HwndSource popupSource = PresentationSource.FromVisual(outer) as HwndSource;
                    UIElement popupRoot = popupSource != null ? (popupSource.RootVisual as UIElement) : null;
                    if (popupRoot != null)
                    {
                        attachedPopupRoot = popupRoot;
                        scrubMoveHandler = delegate(object ms, MouseEventArgs me)
                        {
                            if (!ReferenceEquals(_activeMenuPopup, popup) || !popup.IsOpen) return;
                            NativeMethods.POINT pt;
                            if (!NativeMethods.GetCursorPos(out pt)) return;
                            CheckMenuScrubAtScreenPoint(pt.X, pt.Y);
                        };
                        popupRoot.AddHandler(UIElement.PreviewMouseMoveEvent, scrubMoveHandler, true);
                    }
                }
                catch { }
            };

            popup.Closed += delegate
            {
                if (attachedPopupRoot != null && scrubMoveHandler != null)
                {
                    try { attachedPopupRoot.RemoveHandler(UIElement.PreviewMouseMoveEvent, scrubMoveHandler); } catch { }
                    attachedPopupRoot = null;
                    scrubMoveHandler = null;
                }
                _lastMenuClosedTarget = anchor;
                _lastMenuClosedAt = DateTime.UtcNow;
                if (ReferenceEquals(_activeMenuButton, anchorBtn) && anchorBtn != null)
                {
                    anchorBtn.Background = anchorBtn.IsMouseOver ? _barHoverBrush : Brushes.Transparent;
                }
                if (ReferenceEquals(_activeMenuPopup, popup))
                {
                    _activeMenuPopup = null;
                    _activeMenuButton = null;
                }
            };

            _activeMenuPopup = popup;
            _activeMenuButton = anchorBtn;
            if (anchorBtn != null) anchorBtn.Background = _barActivePillBrush;
            popup.IsOpen = true;
        }

        private static void TintSfIcon(UIElement iconElem, Brush brush)
        {
            Viewbox vb = iconElem as Viewbox;
            if (vb == null) return;
            Canvas canvas = vb.Child as Canvas;
            if (canvas == null) return;
            for (int i = 0; i < canvas.Children.Count; i++)
            {
                WpfPath p = canvas.Children[i] as WpfPath;
                if (p == null) continue;
                if (p.Fill != null) p.Fill = brush;
                if (p.Stroke != null) p.Stroke = brush;
            }
        }

        private FrameworkElement CreateDropdownItem(string label, string shortcut, Action action)
        {
            return CreateDropdownItem(label, shortcut, action, null);
        }

        private FrameworkElement CreateDropdownItem(string label, string shortcut, Action action, string sfIcon)
        {
            Border itemBorder = new Border();
            itemBorder.CornerRadius = new CornerRadius(6);
            itemBorder.Padding = new Thickness(8, 5, 10, 5);
            itemBorder.Background = Brushes.Transparent;

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Brush normalIconBrush = LiquidGlassTheme.SecondaryTextBrush;
            Brush normalTextBrush = LiquidGlassTheme.PrimaryTextBrush;
            Brush normalShortcutBrush = LiquidGlassTheme.MutedTextBrush;

            UIElement iconElem = null;
            if (!string.IsNullOrEmpty(sfIcon))
            {
                iconElem = LiquidGlassTheme.CreateSfIcon(sfIcon, 13.5, normalIconBrush);
                FrameworkElement iconFe = iconElem as FrameworkElement;
                if (iconFe != null)
                {
                    iconFe.VerticalAlignment = VerticalAlignment.Center;
                    iconFe.HorizontalAlignment = HorizontalAlignment.Center;
                }
                Grid.SetColumn(iconElem, 0);
                g.Children.Add(iconElem);
            }

            TextBlock lbl = new TextBlock
            {
                Text = label,
                FontSize = 13,
                Foreground = normalTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 1);
            g.Children.Add(lbl);

            TextBlock sc = null;
            if (!string.IsNullOrEmpty(shortcut))
            {
                sc = new TextBlock
                {
                    Text = shortcut,
                    FontSize = 11.5,
                    Foreground = normalShortcutBrush,
                    Margin = new Thickness(18, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(sc, 2);
                g.Children.Add(sc);
            }

            itemBorder.Child = g;

            itemBorder.MouseEnter += delegate(object s, MouseEventArgs e)
            {
                itemBorder.Background = LiquidGlassTheme.AccentBlueBrush;
                lbl.Foreground = Brushes.White;
                if (sc != null) sc.Foreground = _menuShortcutHoverBrush;
                if (iconElem != null) TintSfIcon(iconElem, Brushes.White);
            };
            itemBorder.MouseLeave += delegate(object s, MouseEventArgs e)
            {
                itemBorder.Background = Brushes.Transparent;
                lbl.Foreground = normalTextBrush;
                if (sc != null) sc.Foreground = normalShortcutBrush;
                if (iconElem != null) TintSfIcon(iconElem, normalIconBrush);
            };
            itemBorder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (_activeMenuPopup != null) _activeMenuPopup.IsOpen = false;
                if (action != null) action();
            };
            return itemBorder;
        }

        private FrameworkElement CreateDropdownSeparator()
        {
            Border sep = new Border();
            sep.Height = 1;
            sep.Background = LiquidGlassTheme.DividerBrush;
            sep.Margin = new Thickness(8, 4, 8, 4);
            return sep;
        }

        private List<FrameworkElement> BuildSystemMenuItems()
        {
            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("О системе", "", delegate() { ShellController.Instance.ShowAboutSystem(); }, "info"));
            list.Add(CreateDropdownItem("Настройки лаунчера...", "Win+Shift+A", delegate() { ShellController.Instance.ShowLauncherSettings(); }, "settings"));
            if (!NativeMethods.IsCurrentProcessElevated())
            {
                list.Add(CreateDropdownItem("Перезапустить от администратора", "", delegate()
                {
                    if (ShellController.Instance != null) ShellController.Instance.RestartAsAdministrator();
                }, "shield"));
            }
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Параметры Windows...", "Win+I", delegate() { ShellController.RunProcess("explorer.exe", "ms-settings:"); }, "settings"));
            list.Add(CreateDropdownItem("Microsoft Store...", "", delegate() { ShellController.RunProcess("explorer.exe", "ms-windows-store:"); }, "apps"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Mission Control (все окна)", "F3", delegate() { ShellController.Instance.ToggleWindowSwitcher(); }, "spaces"));
            list.Add(CreateDropdownItem("Постановщик (Stage Manager)", "", delegate() { ShellController.Instance.ToggleStageManager(); }, "stage"));
            list.Add(CreateDropdownItem("Фоновые задачи и трей...", "Win+B", delegate() { ShellController.Instance.ToggleBackgroundTasks(); }, "chevron-up"));
            list.Add(CreateDropdownItem("Диспетчер задач...", "Ctrl+Shift+Esc", delegate() { ShellController.RunProcess("taskmgr.exe", ""); }, "cpu"));
            list.Add(CreateDropdownItem("Закрыть активное окно", "Alt+F4", delegate()
            {
                IntPtr h = ShellController.Instance.LastExternalForegroundHwnd;
                if (h != IntPtr.Zero) NativeMethods.PostMessage(h, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }, "close"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Спящий режим", "", delegate()
            {
                NativeMethods.SetSuspendState(false, false, false);
            }, "sleep"));
            list.Add(CreateDropdownItem("Перезагрузка...", "", delegate()
            {
                if (MessageBox.Show(this, "Перезагрузить компьютер сейчас?", "Перезагрузка",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    ShellController.Instance.IsCleanShutdown = true;
                    NativeMethods.RestoreAllNativeShell();
                    ShellController.RunProcess("shutdown.exe", "/r /t 0");
                }
            }, "restart"));
            list.Add(CreateDropdownItem("Выключение...", "", delegate()
            {
                if (MessageBox.Show(this, "Выключить компьютер сейчас?", "Выключение",
                        MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    ShellController.Instance.IsCleanShutdown = true;
                    NativeMethods.RestoreAllNativeShell();
                    ShellController.RunProcess("shutdown.exe", "/s /t 0");
                }
            }, "power"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Заблокировать экран", "Win+L", delegate() { NativeMethods.LockWorkStation(); }, "lock"));
            list.Add(CreateDropdownItem("Выход из лаунчера", "", delegate() { ShellController.Instance.ShutdownAndRestoreWindows(); }, "power"));
            return list;
        }

        private List<FrameworkElement> BuildActiveAppMenuItems()
        {
            string app = (ShellController.Instance != null && !string.IsNullOrEmpty(ShellController.Instance.ActiveAppName))
                ? ShellController.Instance.ActiveAppName
                : "Рабочий стол";
            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("Настройки лаунчера...", "Win+Shift+A", delegate() { if (ShellController.Instance != null) ShellController.Instance.ShowLauncherSettings(); }, "settings"));
            list.Add(CreateDropdownItem("О системе", "", delegate() { if (ShellController.Instance != null) ShellController.Instance.ShowAboutSystem(); }, "info"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Свернуть «" + app + "»", "", delegate()
            {
                IntPtr h = ShellController.Instance != null ? ShellController.Instance.LastExternalForegroundHwnd : IntPtr.Zero;
                if (h != IntPtr.Zero) NativeMethods.TryMinimizeWindow(h);
            }, "minimize"));
            list.Add(CreateDropdownItem("Все приложения", "Win", delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleLaunchpad(); }, "apps"));
            list.Add(CreateDropdownItem("Обзор окон", "", delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleWindowSwitcher(); }, "spaces"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Закрыть «" + app + "»", "Alt+F4", delegate()
            {
                IntPtr h = ShellController.Instance != null ? ShellController.Instance.LastExternalForegroundHwnd : IntPtr.Zero;
                if (h != IntPtr.Zero) NativeMethods.PostMessage(h, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }, "close"));
            return list;
        }

        private List<FrameworkElement> BuildFileMenuItems()
        {
            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("Новое окно Проводника", "Win+E", delegate() { ShellController.RunProcess("explorer.exe", ""); }, "folder"));
            list.Add(CreateDropdownItem("Открыть Терминал", "", delegate() { ShellController.RunProcess("wt.exe", ""); }, "terminal"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Папка «Рабочий стол»", "", delegate()
            {
                ShellController.RunProcess("explorer.exe", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            }, "desktop"));
            list.Add(CreateDropdownItem("Скриншот области...", "Win+Shift+S", delegate()
            {
                ShellController.Instance.LaunchScreenshotTool();
            }, "screenshot"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Очистить Корзину...", "", delegate()
            {
                NativeMethods.EmptyRecycleBinAsync();
            }, "trash"));
            list.Add(CreateDropdownItem("Закрыть окно", "Alt+F4", delegate()
            {
                IntPtr h = ShellController.Instance.LastExternalForegroundHwnd;
                if (h != IntPtr.Zero) NativeMethods.PostMessage(h, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }, "close"));
            return list;
        }

        private void SendShortcutToLastWindow(byte vkWithCtrl)
        {
            IntPtr h = ShellController.Instance.LastExternalForegroundHwnd;
            if (h != IntPtr.Zero) NativeMethods.SetForegroundWindow(h);
            Thread.Sleep(40);
            NativeMethods.SelfKey(0x11, 0);
            NativeMethods.SelfKey(vkWithCtrl, 0);
            NativeMethods.SelfKey(vkWithCtrl, 2);
            NativeMethods.SelfKey(0x11, 2);
        }

        private List<FrameworkElement> BuildEditMenuItems()
        {
            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("Отменить", "Ctrl+Z", delegate() { SendShortcutToLastWindow(0x5A); }, "chevron-left"));
            list.Add(CreateDropdownItem("Повторить", "Ctrl+Y", delegate() { SendShortcutToLastWindow(0x59); }, "chevron-right"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Вырезать", "Ctrl+X", delegate() { SendShortcutToLastWindow(0x58); }, "minus"));
            list.Add(CreateDropdownItem("Копировать", "Ctrl+C", delegate() { SendShortcutToLastWindow(0x43); }, "note"));
            list.Add(CreateDropdownItem("Вставить", "Ctrl+V", delegate() { SendShortcutToLastWindow(0x56); }, "plus"));
            list.Add(CreateDropdownItem("Выделить всё", "Ctrl+A", delegate() { SendShortcutToLastWindow(0x41); }, "check"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("История буфера обмена", "Ctrl+Alt+V", delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleClipboardHistory(); }, "note"));
            return list;
        }

        private List<FrameworkElement> BuildViewMenuItems()
        {
            bool isDark = LiquidGlassTheme.IsDarkMode;
            bool showWidgets = ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.ShowDesktopWidgets;
            bool dockAutoHide = ShellController.Instance != null && ShellController.Instance.DockAutoHide;
            bool desktopStacks = ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.EnableDesktopStacks;

            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("Все приложения", "Win", delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleLaunchpad(); }, "apps"));
            list.Add(CreateDropdownItem("Быстрый поиск", "Alt+Пробел", delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleSpotlight(); }, "search"));
            list.Add(CreateDropdownItem("Обзор активных окон", "", delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleWindowSwitcher(); }, "spaces"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem(
                isDark ? "Переключить на Светлую тему" : "Переключить на Тёмную тему",
                "",
                delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleDarkMode(); },
                isDark ? "sun" : "moon"));
            list.Add(CreateDropdownItem(
                showWidgets ? "Скрыть виджеты рабочего стола" : "Показать виджеты рабочего стола",
                "",
                delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleDesktopWidgets(); }, "widgets"));
            list.Add(CreateDropdownItem(
                NativeMethods.AreDesktopIconsVisible() ? "Скрыть значки рабочего стола" : "Показать значки рабочего стола",
                "",
                delegate() { NativeMethods.ToggleDesktopIcons(); }, "eye"));
            list.Add(CreateDropdownItem(
                dockAutoHide ? "Закрепить Dock (всегда виден)" : "Скрывать Dock в полноэкранных окнах",
                "",
                delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleDockAutoHide(); }, "dock"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem(
                "Использовать стопки рабочего стола",
                "Ctrl+Alt+S",
                delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleDesktopStacks(); },
                desktopStacks ? "check" : "desktop"));
            list.Add(CreateDropdownItem("Сортировать рабочий стол: по типу", "Ctrl+Alt+O", delegate() { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("Kind"); }, "desktop"));
            list.Add(CreateDropdownItem("Сортировать рабочий стол: по имени", "", delegate() { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("Name"); }, "desktop"));
            list.Add(CreateDropdownItem("Сортировать рабочий стол: по дате изменения", "", delegate() { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("DateModified"); }, "desktop"));
            list.Add(CreateDropdownItem("Сортировать рабочий стол: по размеру", "", delegate() { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("Size"); }, "desktop"));
            list.Add(CreateDropdownItem("Упорядочить значки по сетке (Clean Up)", "", delegate() { if (ShellController.Instance != null) ShellController.Instance.CleanUpDesktop(); }, "refresh"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Настройки лаунчера...", "Win+Shift+A", delegate() { if (ShellController.Instance != null) ShellController.Instance.ShowLauncherSettings(); }, "settings"));
            return list;
        }

        private List<FrameworkElement> BuildGoMenuItems()
        {
            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("Рабочий стол", "", delegate()
            {
                ShellController.RunProcess("explorer.exe", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            }, "desktop"));
            list.Add(CreateDropdownItem("Загрузки", "", delegate()
            {
                string dl = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                ShellController.RunProcess("explorer.exe", dl);
            }, "folder"));
            list.Add(CreateDropdownItem("Документы", "", delegate()
            {
                ShellController.RunProcess("explorer.exe", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            }, "note"));
            list.Add(CreateDropdownItem("Папка пользователя", "", delegate()
            {
                ShellController.RunProcess("explorer.exe", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            }, "folder"));
            list.Add(CreateDropdownItem("Этот компьютер", "", delegate()
            {
                ShellController.RunProcess("explorer.exe", "shell:MyComputerFolder");
            }, "disk"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Корзина", "", delegate()
            {
                ShellController.RunProcess("explorer.exe", "shell:RecycleBinFolder");
            }, "trash"));
            return list;
        }

        private List<FrameworkElement> BuildWindowMenuItems()
        {
            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("Mission Control (все окна)", "F3", delegate() { ShellController.Instance.ToggleWindowSwitcher(); }, "spaces"));
            list.Add(CreateDropdownItem("Постановщик (Stage Manager)", "", delegate() { ShellController.Instance.ToggleStageManager(); }, "stage"));
            list.Add(CreateDropdownItem("Фоновые задачи и трей...", "Win+B", delegate() { ShellController.Instance.ToggleBackgroundTasks(); }, "chevron-up"));
            list.Add(CreateDropdownItem("Переключатель программ...", "Alt+Tab", delegate() { ShellController.Instance.ShowAppSwitcher(false); }, "windows"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Макеты привязки (Win + Z)...", "Win+Z", delegate() { SnapHelper.TriggerSnapLayouts(); }, "windows"));
            list.Add(CreateDropdownItem("Привязать окно слева (Snap Left)", "Win+←", delegate() { SnapHelper.SnapLeft(); }, "chevron-left"));
            list.Add(CreateDropdownItem("Привязать окно справа (Snap Right)", "Win+→", delegate() { SnapHelper.SnapRight(); }, "chevron-right"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Разместить: Левая половина", "", delegate() { SnapHelper.TileWindow(IntPtr.Zero, "left"); }, "chevron-left"));
            list.Add(CreateDropdownItem("Разместить: Правая половина", "", delegate() { SnapHelper.TileWindow(IntPtr.Zero, "right"); }, "chevron-right"));
            list.Add(CreateDropdownItem("Разместить: Верхняя половина", "", delegate() { SnapHelper.TileWindow(IntPtr.Zero, "top"); }, "chevron-up"));
            list.Add(CreateDropdownItem("Разместить: Нижняя половина", "", delegate() { SnapHelper.TileWindow(IntPtr.Zero, "bottom"); }, "chevron-down"));
            list.Add(CreateDropdownItem("Разместить: По центру", "", delegate() { SnapHelper.TileWindow(IntPtr.Zero, "center"); }, "windows"));
            list.Add(CreateDropdownItem("Разместить: На весь экран (Fill)", "", delegate() { SnapHelper.TileWindow(IntPtr.Zero, "fill"); }, "maximize"));
            list.Add(CreateDropdownItem("Восстановить размер", "", delegate() { SnapHelper.TileWindow(IntPtr.Zero, "restore"); }, "minimize"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Свернуть окно", "", delegate()
            {
                IntPtr h = ShellController.Instance.LastExternalForegroundHwnd;
                if (h != IntPtr.Zero) NativeMethods.TryMinimizeWindow(h);
            }, "minimize"));
            list.Add(CreateDropdownItem("Развернуть / Восстановить", "", delegate()
            {
                IntPtr h = ShellController.Instance.LastExternalForegroundHwnd;
                if (h != IntPtr.Zero)
                {
                    if (NativeMethods.IsZoomed(h))
                        NativeMethods.ShowWindow(h, NativeMethods.SW_RESTORE);
                    else
                        NativeMethods.ShowWindow(h, NativeMethods.SW_MAXIMIZE);
                }
            }, "maximize"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Пункт управления", "", delegate() { ShellController.Instance.ToggleControlCenter(); }, "settings"));
            list.Add(CreateDropdownItem("Календарь", "", delegate() { ShellController.Instance.ToggleCalendarPopup(); }, "calendar"));
            return list;
        }

        private List<FrameworkElement> BuildHelpMenuItems()
        {
            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("Командная палитра и поиск...", "Alt+Пробел", delegate() { ShellController.Instance.ToggleSpotlight(); }, "search"));
            list.Add(CreateDropdownItem("Настройки лаунчера...", "Win+Shift+A", delegate() { ShellController.Instance.ShowLauncherSettings(); }, "settings"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("О системе", "", delegate() { ShellController.Instance.ShowAboutSystem(); }, "info"));
            return list;
        }

        private static string ResolveLangCode(IntPtr hkl)
        {
            int langId = (int)(hkl.ToInt64() & 0xFFFF);
            string langCode = "EN";
            if (langId == 0x0419) langCode = "RU";
            else if (langId == 0x0409 || langId == 0x0809) langCode = "EN";
            else if (langId > 0)
            {
                try
                {
                    CultureInfo ci = CultureInfo.GetCultureInfo(langId);
                    if (!string.IsNullOrEmpty(ci.TwoLetterISOLanguageName))
                    {
                        langCode = ci.TwoLetterISOLanguageName.ToUpperInvariant();
                    }
                }
                catch { }
            }
            return langCode;
        }

        private void ShowLayoutOsdForWindow(IntPtr targetHwnd, uint fallbackTid)
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            uint tid = fallbackTid;
            if (fg != IntPtr.Zero && NativeMethods.IsWindow(fg))
            {
                uint pid;
                tid = NativeMethods.GetWindowThreadProcessId(fg, out pid);
            }
            else if (targetHwnd != IntPtr.Zero && NativeMethods.IsWindow(targetHwnd))
            {
                uint pid;
                tid = NativeMethods.GetWindowThreadProcessId(targetHwnd, out pid);
            }
            IntPtr hkl = NativeMethods.GetKeyboardLayout(tid);
            string langCode = ResolveLangCode(hkl);
            if (!Dispatcher.HasShutdownStarted)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_langText != null) _langText.Text = langCode;
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.ShowOsd("command", langCode, -1.0);
                    }
                }));
            }
        }

        private void SwitchKeyboardLayout()
        {
            IntPtr h = ShellController.Instance.LastExternalForegroundHwnd;
            if (h == IntPtr.Zero || !NativeMethods.IsWindow(h)) h = NativeMethods.GetForegroundWindow();

            bool useWinSpaceFallback = (h == IntPtr.Zero || NativeMethods.IsDesktopWindow(h));
            if (!useWinSpaceFallback)
            {
                StringBuilder cls = new StringBuilder(96);
                NativeMethods.GetClassName(h, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "ApplicationFrameWindow" || c == "Windows.UI.Core.CoreWindow")
                {
                    useWinSpaceFallback = true;
                }
            }

            if (h != IntPtr.Zero && !useWinSpaceFallback)
            {
                uint pid;
                uint tidBefore = NativeMethods.GetWindowThreadProcessId(h, out pid);
                IntPtr before = NativeMethods.GetKeyboardLayout(tidBefore);
                NativeMethods.PostMessage(h, NativeMethods.WM_INPUTLANGCHANGEREQUEST, (IntPtr)2, IntPtr.Zero);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Thread.Sleep(70);
                    IntPtr after = NativeMethods.GetKeyboardLayout(tidBefore);
                    if (after == before)
                    {
                        SendWinSpaceLayoutSwitch();
                        Thread.Sleep(70);
                    }
                    ShowLayoutOsdForWindow(h, tidBefore);
                });
            }
            else
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    SendWinSpaceLayoutSwitch();
                    Thread.Sleep(70);
                    ShowLayoutOsdForWindow(h, 0);
                });
            }
        }

        private static void SendWinSpaceLayoutSwitch()
        {
            try
            {
                NativeMethods.SelfKey(0x5B, 0);
                NativeMethods.SelfKey(0x20, 0);
                Thread.Sleep(40);
            }
            finally
            {
                NativeMethods.SelfKey(0x20, NativeMethods.KEYEVENTF_KEYUP);
                NativeMethods.SelfKey(0x5B, NativeMethods.KEYEVENTF_KEYUP);
            }
        }

        private void UpdateNetworkIcon()
        {
            NetworkStatusInfo info = NetworkHelper.CachedStatus;
            if (info == null) return;
            if (info.Kind != _lastNetworkKind || _networkIconHost.Child == null)
            {
                _lastNetworkKind = info.Kind;
                if (_networkIconHost != null)
                {
                    if (info.Kind == NetworkKind.Ethernet)
                    {
                        _networkIconHost.Child = LiquidGlassTheme.CreateSfIcon("ethernet", 15.0, Brushes.White);
                    }
                    else if (info.Kind == NetworkKind.WiFi)
                    {
                        _networkIconHost.Child = LiquidGlassTheme.CreateSfIcon("wifi", 15.0, Brushes.White);
                    }
                    else
                    {
                        _networkIconHost.Child = LiquidGlassTheme.CreateSfIcon("wifi", 15.0, _dimmedWhiteBrush);
                    }
                }
            }
            if (_networkBtn != null)
            {
                _networkBtn.ToolTip = info.ConnectionTitle;
            }
        }

        private void UpdateSoundIcon()
        {
            if (_soundIconHost == null) return;
            try
            {
                bool isMuted;
                int vol = AudioHelper.GetMasterVolume(out isMuted);
                string iconState;
                if (isMuted || vol <= 0) iconState = "volume-mute";
                else if (vol <= 35) iconState = "volume-low";
                else iconState = "volume";

                if (!string.Equals(iconState, _lastSoundIconState, StringComparison.Ordinal) || _soundIconHost.Child == null)
                {
                    _lastSoundIconState = iconState;
                    _soundIconHost.Child = LiquidGlassTheme.CreateSfIcon(iconState, 15.0, (iconState == "volume-mute") ? _dimmedWhiteBrush : Brushes.White);
                }
                if (_soundBtn != null)
                {
                    _soundBtn.ToolTip = isMuted
                        ? "Звук выключен (колёсико — громкость)"
                        : string.Format("Громкость {0}% (колёсико — регулировка)", vol);
                }
            }
            catch { }
        }

        public void UpdateFocusIndicator()
        {
            if (_focusIndicator == null) return;
            bool enabled = ShellController.Instance != null &&
                           ShellController.Instance.Config != null &&
                           ShellController.Instance.Config.FocusModeEnabled;
            _focusIndicator.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        }

        public void ApplyThemeVisuals()
        {
            UpdateFocusIndicator();
            UpdateSpaceIndicator();
            UpdateNowPlayingPill();
        }

        public void UpdateSpaceIndicator()
        {
            if (_spaceText == null || _spaceBtn == null) return;
            try
            {
                if (ShellController.Instance == null || ShellController.Instance.Config == null) return;
                List<string> spaces = ShellController.Instance.Config.Spaces;
                int total = (spaces != null && spaces.Count > 0) ? spaces.Count : 1;
                int cur = ShellController.Instance.Config.CurrentSpaceIndex;
                if (cur < 0) cur = 0;
                if (cur >= total) cur = total - 1;
                string label = (cur + 1).ToString(CultureInfo.InvariantCulture) + "/" + total.ToString(CultureInfo.InvariantCulture);
                if (!string.Equals(label, _lastSpaceLabel, StringComparison.Ordinal))
                {
                    _lastSpaceLabel = label;
                    _spaceText.Text = label;
                }
            }
            catch { }
        }

        private void UpdateNowPlayingPill()
        {
            if (_nowPlayingBtn == null || _nowPlayingTitle == null) return;
            try
            {
                NowPlayingInfo info = NowPlayingManager.Instance.CurrentInfo;
                if (info != null && info.HasActiveMedia && !string.IsNullOrEmpty(info.Title))
                {
                    _nowPlayingTitle.Text = info.Title;

                    if (info.CoverImage != null)
                    {
                        _nowPlayingThumbImage.Source = info.CoverImage;
                        _nowPlayingThumbBorder.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        _nowPlayingThumbImage.Source = null;
                        _nowPlayingThumbBorder.Visibility = Visibility.Collapsed;
                    }

                    if (_lastNowPlayingAccent != info.AccentColor || _lastNowPlayingCustomAccent != info.HasCustomAccent)
                    {
                        _lastNowPlayingAccent = info.AccentColor;
                        _lastNowPlayingCustomAccent = info.HasCustomAccent;
                        _nowPlayingEqBars.SetAccentBrush(MediaUiBrushes.CreateDynamicAccentGradient(info.AccentColor, info.HasCustomAccent));
                    }

                    bool activeVis = IsVisible && !_suspendedForFullscreen;
                    if (info.IsPlaying)
                    {
                        _nowPlayingEqBars.Visibility = Visibility.Visible;
                        _nowPlayingEqBars.SetPlaying(activeVis);
                        _nowPlayingIconHost.Visibility = Visibility.Collapsed;
                    }
                    else
                    {
                        _nowPlayingEqBars.ForceStop();
                        _nowPlayingEqBars.Visibility = Visibility.Collapsed;
                        _nowPlayingIconHost.Child = LiquidGlassTheme.CreateSfIcon("music", 12.0, _dimmedWhiteBrush);
                        _nowPlayingIconHost.Visibility = Visibility.Visible;
                    }

                    string stateLabel = info.IsLiveStream ? "Прямой эфир" : (info.IsPlaying ? "Играет" : "Пауза");
                    _nowPlayingBtn.ToolTip = string.Format("{0} — {1} ({2}, {3})\nЛКМ: Мини-плеер • ПКМ/СКМ: Пуск/Пауза",
                        info.Title, info.Artist, info.SourceApp, stateLabel);
                    _nowPlayingBtn.Visibility = Visibility.Visible;
                }
                else
                {
                    _nowPlayingEqBars.ForceStop();
                    _nowPlayingEqBars.Visibility = Visibility.Collapsed;
                    _nowPlayingThumbImage.Source = null;
                    _nowPlayingThumbBorder.Visibility = Visibility.Collapsed;
                    _nowPlayingBtn.Visibility = Visibility.Collapsed;
                }
            }
            catch { }
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            if (ShellController.Instance != null)
            {
                ShellController.Instance.SyncFullscreenUi();
            }

            if (_suspendedForFullscreen)
            {
                ForceHideNativeTaskbarsForFullscreen();
                NativeMethods.SetFullMonitorWorkAreaNonBlocking();
                if (!_edgeRevealed)
                {
                    if (HasOpenMenu) CloseActiveMenuPopup();
                    if (IsVisible || Visibility == Visibility.Visible)
                    {
                        try { Hide(); } catch { }
                    }
                }
            }

            _networkPollCounter++;
            if (_networkPollCounter % 8 == 0)
            {
                NetworkHelper.RefreshStatusAsync();
                UpdateNetworkIcon();
            }

            _soundPollCounter++;
            if (_soundPollCounter % 2 == 0)
            {
                UpdateSoundIcon();
            }
            UpdateSpaceIndicator();
            UpdateFocusIndicator();

            if (!_suspendedForFullscreen && ShellController.Instance != null && ShellController.Instance.Config != null)
            {
                bool wantHideTaskbar = ShellController.Instance.Config.HideWindowsTaskbar &&
                                       !ShellController.Instance.TaskbarTemporarilyShown;
                if (wantHideTaskbar && NativeMethods.IsNativeTaskbarVisible())
                {
                    NativeMethods.HideNativeTaskbars();
                    EnforceWorkArea();
                }
                else if (_appBarRegistered && ShellController.Instance.Config.ShowTopBar &&
                         (SystemParameters.WorkArea.Top < 26 ||
                          (wantHideTaskbar && SystemParameters.WorkArea.Bottom < SystemParameters.PrimaryScreenHeight - 2)))
                {
                    EnforceWorkArea();
                }
            }

            DateTime now = DateTime.Now;
            string dayName = now.ToString("ddd", RuCulture);
            if (dayName.Length > 0) dayName = char.ToUpper(dayName[0]) + dayName.Substring(1);
            string monthName = now.ToString("MMM", RuCulture).TrimEnd('.');
            _clockText.Text = string.Format("{0}, {1} {2}.  {3:HH:mm}", dayName, now.Day, monthName, now);

            NativeMethods.MEMORYSTATUSEX mem = new NativeMethods.MEMORYSTATUSEX();
            mem.dwLength = (uint)Marshal.SizeOf(mem);
            if (NativeMethods.GlobalMemoryStatusEx(ref mem))
            {
                _cpuMemText.Text = string.Format("ОЗУ {0}%", mem.dwMemoryLoad);
            }

            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                uint pid;
                uint tid = NativeMethods.GetWindowThreadProcessId(fg, out pid);
                IntPtr hkl = NativeMethods.GetKeyboardLayout(tid);
                _langText.Text = ResolveLangCode(hkl);

                if (pid != _selfPid && _selfPid != 0)
                {
                    StringBuilder fgCls = new StringBuilder(128);
                    NativeMethods.GetClassName(fg, fgCls, fgCls.Capacity);
                    string clsName = fgCls.ToString();
                    if (clsName != "Shell_TrayWnd" && clsName != "Shell_SecondaryTrayWnd" && clsName != "CEF-OSC-WIDGET")
                    {
                        string appName = ResolveFriendlyAppName(fg, pid);
                        if (ShellController.Instance != null)
                        {
                            ShellController.Instance.LastExternalForegroundHwnd = fg;
                            ShellController.Instance.ActiveAppName = appName;
                        }
                        _activeAppText.Text = appName;
                    }
                }
            }
        }

        private static readonly Dictionary<uint, CachedAppNameEntry> _appNameCache = new Dictionary<uint, CachedAppNameEntry>();
        private class CachedAppNameEntry
        {
            public string Name;
            public DateTime Time;
        }

        private string ResolveFriendlyAppName(IntPtr hwnd, uint pid)
        {
            try
            {
                StringBuilder cls = new StringBuilder(128);
                NativeMethods.GetClassName(hwnd, cls, cls.Capacity);
                string clsName = cls.ToString();
                if (clsName == "Progman" || clsName == "WorkerW" || clsName == "Shell_TrayWnd" || clsName == "Shell_SecondaryTrayWnd")
                {
                    return "Рабочий стол";
                }
                if (clsName == "CabinetWClass" || clsName == "ExploreWClass")
                {
                    return "Проводник";
                }

                pid = ShellController.ResolveHostedAppPid(hwnd, pid, clsName);

                CachedAppNameEntry cached;
                if (_appNameCache.TryGetValue(pid, out cached))
                {
                    if ((DateTime.Now - cached.Time).TotalSeconds < 15.0) return cached.Name;
                }

                string pn = NativeMethods.GetProcessNameSafe(pid);
                if (string.IsNullOrEmpty(pn)) return "Приложение";

                string friendly = pn;
                if (string.Equals(pn, "explorer", StringComparison.OrdinalIgnoreCase)) friendly = "Проводник";
                else if (string.Equals(pn, "chrome", StringComparison.OrdinalIgnoreCase)) friendly = "Chrome";
                else if (string.Equals(pn, "Antigravity", StringComparison.OrdinalIgnoreCase)) friendly = "Antigravity";
                else if (string.Equals(pn, "OpenCode", StringComparison.OrdinalIgnoreCase)) friendly = "OpenCode";
                else if (string.Equals(pn, "iMe", StringComparison.OrdinalIgnoreCase) || string.Equals(pn, "Telegram", StringComparison.OrdinalIgnoreCase)) friendly = "iMe";
                else if (pn.IndexOf("Яндекс", StringComparison.OrdinalIgnoreCase) >= 0) friendly = "Яндекс Музыка";
                else if (pn.IndexOf("steam", StringComparison.OrdinalIgnoreCase) >= 0) friendly = "Steam";
                else if (string.Equals(pn, "WindowsTerminal", StringComparison.OrdinalIgnoreCase) || string.Equals(pn, "powershell", StringComparison.OrdinalIgnoreCase)) friendly = "Терминал";
                else if (string.Equals(pn, "SystemSettings", StringComparison.OrdinalIgnoreCase)) friendly = "Параметры";
                else if (string.Equals(pn, "CalculatorApp", StringComparison.OrdinalIgnoreCase) || string.Equals(pn, "calc", StringComparison.OrdinalIgnoreCase)) friendly = "Калькулятор";
                else if (string.Equals(pn, "Microsoft.Photos", StringComparison.OrdinalIgnoreCase)) friendly = "Фотографии";
                else if (string.Equals(pn, "Notepad", StringComparison.OrdinalIgnoreCase)) friendly = "Блокнот";
                else if (string.Equals(pn, "mspaint", StringComparison.OrdinalIgnoreCase)) friendly = "Paint";
                else if (string.Equals(pn, "ScreenSketch", StringComparison.OrdinalIgnoreCase)) friendly = "Ножницы";
                else if (string.Equals(pn, "Taskmgr", StringComparison.OrdinalIgnoreCase)) friendly = "Диспетчер задач";
                else if (string.Equals(pn, "Code", StringComparison.OrdinalIgnoreCase)) friendly = "VS Code";

                _appNameCache[pid] = new CachedAppNameEntry { Name = friendly, Time = DateTime.Now };
                if (_appNameCache.Count > 256) _appNameCache.Clear();
                return friendly;
            }
            catch
            {
                return "Рабочий стол";
            }
        }
    }
    // =========================================================================
    // 2. DOCK WINDOW (120+ FPS Deterministic Wave Physics, Pin/Unpin/Reorder)
    // =========================================================================
}
