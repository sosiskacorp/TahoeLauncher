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
    public partial class DockWindow : Window, IThemeRefreshable
    {
        private sealed class DockItemAnimState
        {
            public double HoverLift;
            public double PressScale = 1.0;
            public double TargetPressScale = 1.0;
            public double PressVelocity;
            public bool IsPressed;
            public double PressDownTime = -100.0;
            public bool LaunchFullBounce = true;
            public double LastSeenBounceStart = -100.0;
        }

        // Frozen shared brushes, geometries & effects (0-allocation reuse)
        private static readonly Brush _shelfAmbientBackingBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(40, 6, 8, 14));
        private static readonly LinearGradientBrush _innerTopRimBrush = CreateFrozenHorizontalHighlightBrush();
        private static readonly Brush _separatorBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(64, 255, 255, 255));
        private static readonly Brush _runningDotBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(245, 255, 255, 255));
        private static readonly DropShadowEffect _shelfAmbientShadowEffect = LiquidGlassTheme.CreateSoftShadow(36.0, 12.0, 0.54);
        private static readonly DropShadowEffect _shelfContactShadowEffect = LiquidGlassTheme.CreateSoftShadow(14.0, 3.0, 0.36);
        private static readonly DropShadowEffect _iconShadowEffect = LiquidGlassTheme.CreateSoftShadow(10.0, 4.0, 0.42);
        private static readonly DropShadowEffect _dotGlowEffect = LiquidGlassTheme.CreateFrozenGlow(Colors.White, 6.0, 0.90);

        private static readonly Brush _tooltipPointerFillBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(244, 16, 18, 26));
        private static readonly Brush _tooltipPointerStrokeBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(62, 255, 255, 255));
        private static readonly Geometry _tooltipPointerFillGeom = FreezeGeometry(Geometry.Parse("M 0.5,0 L 13.5,0 L 7,6.5 Z"));
        private static readonly Geometry _tooltipPointerStrokeGeom = FreezeGeometry(Geometry.Parse("M 0.5,0 L 7,6.5 L 13.5,0"));
        private static readonly DropShadowEffect _tooltipShadowEffect = LiquidGlassTheme.CreateSoftShadow(14.0, 4.0, 0.48);

        private static readonly Brush _menuSeparatorBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(44, 255, 255, 255));
        private static readonly Brush _menuIconBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(236, 240, 244, 255));
        private static readonly Brush _menuMutedTextBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(162, 220, 224, 236));
        private static readonly Brush _menuDangerHoverBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(222, 255, 69, 58));
        private static readonly Brush _menuDangerIconBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(245, 255, 105, 97));
        private static readonly DropShadowEffect _menuShadowEffect = LiquidGlassTheme.CreateSoftShadow(24.0, 8.0, 0.56);

        private Grid _outerRoot;
        private Border _glassShelfShadow;
        private Border _glassShelf;
        private Border _glassShelfSheen;
        private StackPanel _itemsPanel;

        private StackPanel _tooltipContainer;
        private Border _tooltipPill;
        private TextBlock _tooltipText;
        private Grid _tooltipPointerHost;
        private TranslateTransform _tooltipTransform;
        private TranslateTransform _tooltipPointerTransform;
        private string _lastTooltipText = "";
        private double _tooltipCurrentX = 0.0;
        private double _tooltipCurrentY = 0.0;
        private double _tooltipOpacity = 0.0;
        private bool _tooltipHasPos = false;

        private TranslateTransform _dockSlideTransform;
        private Popup _dockContextMenuPopup;

        private Stopwatch _stopwatch = Stopwatch.StartNew();
        private double _lastFrameTime = 0.0;
        private double _currentSlideY = 0.0;
        private double _targetSlideY = 0.0;
        private bool _activeWindowIsMaximized = false;
        private bool _dockRevealedByMouse = false;
        private bool _isRenderingActive = false;
        private uint _selfPid = 0;
        private DispatcherTimer _windowScanTimer;
        private DispatcherTimer _hoverPollTimer;
        private bool _fullscreenHidden;
        private bool _screenshotUiActive;
        private bool _edgeRevealedInFullscreen;
        private int _edgeHits;
        private IntPtr _lastPollFgHwnd = IntPtr.Zero;
        private bool _lastFgFullscreenCandidate = false;
        private int _scanCount = 0;
        private bool _lastDarkMode = true;

        public bool FullscreenHidden
        {
            get { return _fullscreenHidden; }
        }

        public bool FullscreenEdgeRevealed
        {
            get { return _edgeRevealedInFullscreen; }
        }

        public bool HasOpenContextMenu
        {
            get { return _dockContextMenuPopup != null && _dockContextMenuPopup.IsOpen; }
        }

        private bool IsBlockedByFullscreen()
        {
            if (_fullscreenHidden && !_edgeRevealedInFullscreen) return true;
            if (ShellController.Instance != null && ShellController.Instance.IsFullscreenUiHidden && !_edgeRevealedInFullscreen)
            {
                return true;
            }
            return false;
        }

        private void HideTooltipImmediately()
        {
            _tooltipOpacity = 0.0;
            _tooltipHasPos = false;
            if (_tooltipContainer != null)
            {
                _tooltipContainer.Opacity = 0.0;
                if (_tooltipContainer.Visibility != Visibility.Hidden)
                {
                    _tooltipContainer.Visibility = Visibility.Hidden;
                }
            }
            if (_tooltipPill != null && _tooltipPill.Visibility != Visibility.Hidden)
            {
                _tooltipPill.Visibility = Visibility.Hidden;
            }
        }

        private readonly Dictionary<DockAppItem, DockItemAnimState> _animStates =
            new Dictionary<DockAppItem, DockItemAnimState>();

        private static Geometry FreezeGeometry(Geometry g)
        {
            if (g != null && g.CanFreeze) g.Freeze();
            return g;
        }

        private static LinearGradientBrush CreateFrozenHorizontalHighlightBrush()
        {
            return LiquidGlassTheme.CreateFrozenLinearBrush(
                new Point(0, 0), new Point(1, 0),
                new GradientStop(Color.FromArgb(16, 255, 255, 255), 0.0),
                new GradientStop(Color.FromArgb(132, 255, 255, 255), 0.5),
                new GradientStop(Color.FromArgb(16, 255, 255, 255), 1.0));
        }

        public void EnsureRenderingActive()
        {
            if (IsBlockedByFullscreen())
            {
                StopRendering();
                return;
            }
            if (!IsVisible) return;
            if (!_isRenderingActive)
            {
                _isRenderingActive = true;
                _lastFrameTime = ElapsedSeconds;
                CompositionTarget.Rendering += OnRenderFrame;
            }
        }

        public void StopRendering()
        {
            if (_isRenderingActive)
            {
                _isRenderingActive = false;
                CompositionTarget.Rendering -= OnRenderFrame;
            }
        }

        private const double ItemMarginX = 3.5;

        public double ElapsedSeconds
        {
            get { return _stopwatch.Elapsed.TotalSeconds; }
        }

        private double BaseIconSize
        {
            get { return (ShellController.Instance != null && ShellController.Instance.Config != null) ? ShellController.Instance.Config.DockIconSize : 50.0; }
        }

        private double MaxIconZoom
        {
            get { return (ShellController.Instance != null && ShellController.Instance.Config != null) ? ShellController.Instance.Config.DockZoomRange : 26.0; }
        }

        public DockWindow()
        {
            Title = "Tahoe Dock";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Background = null;
            FontFamily = LiquidGlassTheme.UiFont;

            Width = Math.Min(1800, SystemParameters.PrimaryScreenWidth);
            Height = 180;
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2.0;
            Top = SystemParameters.PrimaryScreenHeight - Height;

            BuildUI();
            InitDockDragAndDrop();

            try
            {
                using (Process selfProc = Process.GetCurrentProcess())
                {
                    _selfPid = (uint)selfProc.Id;
                }
            }
            catch { }

            SourceInitialized += delegate(object s, EventArgs e)
            {
                NativeMethods.MakeToolWindow(this, true);
            };

            _fullscreenHidden = (ShellController.Instance != null && ShellController.Instance.IsFullscreenUiHidden);

            Loaded += delegate { EverLoaded = true; };
            Closed += OnClosed;
            MouseEnter += delegate
            {
                if (!IsBlockedByFullscreen()) EnsureRenderingActive();
            };
            MouseMove += delegate
            {
                if (!IsBlockedByFullscreen()) EnsureRenderingActive();
            };
            IsVisibleChanged += delegate
            {
                if (IsVisible)
                {
                    if (IsBlockedByFullscreen())
                    {
                        CloseDockContextMenu();
                        HideTooltipImmediately();
                        _dockRevealedByMouse = false;
                        _edgeHits = 0;
                        StopRendering();
                        if (!Dispatcher.HasShutdownStarted)
                        {
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                if (IsBlockedByFullscreen() && (IsVisible || Visibility == Visibility.Visible))
                                {
                                    try { Hide(); } catch { }
                                }
                            }), DispatcherPriority.Send);
                        }
                    }
                    else
                    {
                        EnsureRenderingActive();
                    }
                }
                else
                {
                    HideTooltipImmediately();
                    StopRendering();
                }
            };

            if (!IsBlockedByFullscreen()) EnsureRenderingActive();

            _windowScanTimer = new DispatcherTimer();
            _windowScanTimer.Interval = TimeSpan.FromMilliseconds(1500);
            _windowScanTimer.Tick += OnScanRunningWindows;
            _windowScanTimer.Start();
            // Defer the first scan: enumerating every top-level window sends WM_GETTEXT to
            // other processes and can block for seconds on a busy one. Doing that inside the
            // constructor froze the whole shell before the desktop was even drawn.
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!IsBlockedByFullscreen()) OnScanRunningWindows(null, EventArgs.Empty);
            }), DispatcherPriority.Background);

            // Cheap cursor poll: once the shelf is translated off-screen the window has no
            // hit-testable background, so MouseEnter/MouseMove never fire and the dock could
            // stay hidden until the shell restarted.
            _hoverPollTimer = new DispatcherTimer();
            _hoverPollTimer.Interval = TimeSpan.FromMilliseconds(40);
            _hoverPollTimer.Tick += OnHoverPollTick;
            _hoverPollTimer.Start();
        }

        /// <summary>True once the window has been shown at least once; used by the watchdog.</summary>
        public bool EverLoaded { get; private set; }

        private void OnClosed(object sender, EventArgs e)
        {
            try
            {
                if (_windowScanTimer != null) _windowScanTimer.Stop();
                if (_hoverPollTimer != null) _hoverPollTimer.Stop();
                CloseDockContextMenu();
                HideTooltipImmediately();
                HideDockHoverPreview();
                StopRendering();
            }
            catch { }
        }

        public void UpdateDimensionsForScreen()
        {
            try
            {
                Width = Math.Min(1800, SystemParameters.PrimaryScreenWidth);
                Height = 180;
                Left = (SystemParameters.PrimaryScreenWidth - Width) / 2.0;
                Top = SystemParameters.PrimaryScreenHeight - Height;
                if (!IsBlockedByFullscreen() && IsVisible)
                {
                    EnsureRenderingActive();
                }
            }
            catch { }
        }

        public void SyncAutoHideState()
        {
            _dockRevealedByMouse = false;
            if (!IsBlockedByFullscreen() && IsVisible)
            {
                EnsureRenderingActive();
            }
        }

        private ScreenInfo _activeMonitor;
        private IntPtr _pendingSwitchMonitor = IntPtr.Zero;
        private DateTime _pendingSwitchStartUtc = DateTime.MinValue;

        public void UpdateDimensionsForMonitor(ScreenInfo mon)
        {
            if (mon == null) mon = ScreenHelper.GetPrimaryMonitor();
            _activeMonitor = mon;
            try
            {
                Width = Math.Min(1800, mon.BoundsDip.Width);
                Height = 180;
                Left = mon.BoundsDip.Left + (mon.BoundsDip.Width - Width) / 2.0;
                Top = mon.BoundsDip.Bottom - Height;
                if (!IsBlockedByFullscreen() && IsVisible)
                {
                    EnsureRenderingActive();
                }
            }
            catch { }
        }

        private bool IsWindowOnActiveDockMonitor(IntPtr hwnd)
        {
            if (_activeMonitor == null || _activeMonitor.HMonitor == IntPtr.Zero)
                return NativeMethods.IsOnPrimaryMonitor(hwnd);
            IntPtr hMon = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
            return hMon == _activeMonitor.HMonitor;
        }

        private void UpdateMaximizedStateImmediate()
        {
            try
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero)
                {
                    _activeWindowIsMaximized = false;
                    return;
                }
                string c = NativeMethods.GetClassNameSafe(fg);
                if (c == "Progman" || c == "WorkerW")
                {
                    _activeWindowIsMaximized = false;
                    return;
                }
                uint fgPid = 0;
                NativeMethods.GetWindowThreadProcessId(fg, out fgPid);
                if (c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" ||
                    (fgPid != 0 && (fgPid == _selfPid || ShellController.IsShellOverlayProcess(fgPid))))
                {
                    return;
                }
                _activeWindowIsMaximized = IsWindowOnActiveDockMonitor(fg) &&
                    (NativeMethods.IsZoomed(fg) || NativeMethods.CoversMonitorWorkArea(fg) || NativeMethods.CoversWholeMonitor(fg));
            }
            catch { }
        }

        /// <summary>Hides the dock completely while a fullscreen app is in the foreground.</summary>
        public void SetFullscreenHidden(bool hidden)
        {
            if (hidden)
            {
                _fullscreenHidden = true;
                _edgeRevealedInFullscreen = false;
                _dockRevealedByMouse = false;
                _edgeHits = 0;
                _lastFgFullscreenCandidate = true;
                CloseDockContextMenu();
                HideTooltipImmediately();
                HideDockHoverPreview();
                StopRendering();
                _currentSlideY = _targetSlideY;
                if (IsVisible || Visibility == Visibility.Visible)
                {
                    try { Hide(); } catch { }
                }
                return;
            }

            if (!_fullscreenHidden) return;
            _fullscreenHidden = false;
            _edgeRevealedInFullscreen = false;
            _dockRevealedByMouse = false;
            _edgeHits = 0;
            _lastFgFullscreenCandidate = false;
            _lastPollFgHwnd = IntPtr.Zero;

            UpdateMaximizedStateImmediate();

            bool showDock = ShellController.Instance == null || ShellController.Instance.Config == null || ShellController.Instance.Config.ShowDock;
            if (showDock)
            {
                if (ShellController.Instance != null && ShellController.Instance.DockAutoHide && _activeWindowIsMaximized)
                {
                    _targetSlideY = BaseIconSize + 38.0;
                    _currentSlideY = _targetSlideY;
                    if (_dockSlideTransform != null) _dockSlideTransform.Y = _currentSlideY;
                }
                else
                {
                    _targetSlideY = 0.0;
                    _currentSlideY = 0.0;
                    if (_dockSlideTransform != null) _dockSlideTransform.Y = 0.0;
                }
                if (!IsVisible)
                {
                    try { Show(); } catch { }
                }
                EnsureRenderingActive();
                if (!Dispatcher.HasShutdownStarted)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (!IsBlockedByFullscreen()) OnScanRunningWindows(null, EventArgs.Empty);
                    }), DispatcherPriority.Background);
                }
            }
            else
            {
                StopRendering();
                if (IsVisible || Visibility == Visibility.Visible)
                {
                    try { Hide(); } catch { }
                }
            }
        }

        /// <summary>
        /// Shows the dock while a fullscreen app owns the screen (cursor at the bottom edge),
        /// without leaving the fullscreen state: the next SyncFullscreenUi must still treat the
        /// dock as hidden unless the pointer comes back.
        /// </summary>
        public void SetFullscreenEdgeRevealed(bool revealed)
        {
            if (!_fullscreenHidden)
            {
                if (!revealed) _edgeRevealedInFullscreen = false;
                return;
            }
            if (revealed)
            {
                bool showDock = ShellController.Instance == null || ShellController.Instance.Config == null || ShellController.Instance.Config.ShowDock;
                if (!showDock)
                {
                    _edgeRevealedInFullscreen = false;
                    return;
                }
                if (_edgeRevealedInFullscreen && IsVisible) return;
                _edgeRevealedInFullscreen = true;
                _targetSlideY = 0.0;
                _currentSlideY = 0.0;
                if (_dockSlideTransform != null) _dockSlideTransform.Y = 0.0;
                if (!IsVisible)
                {
                    try { Show(); } catch { }
                }
                EnsureRenderingActive();
            }
            else
            {
                _edgeRevealedInFullscreen = false;
                _dockRevealedByMouse = false;
                _edgeHits = 0;
                CloseDockContextMenu();
                HideTooltipImmediately();
                HideDockHoverPreview();
                StopRendering();
                if (IsVisible || Visibility == Visibility.Visible)
                {
                    try { Hide(); } catch { }
                }
            }
        }

        private void OnHoverPollTick(object sender, EventArgs e)
        {
            if (IsBlockedByFullscreen())
            {
                CloseDockContextMenu();
                HideTooltipImmediately();
                _dockRevealedByMouse = false;
                _edgeHits = 0;
                StopRendering();
                if (IsVisible || Visibility == Visibility.Visible)
                {
                    try { Hide(); } catch { }
                }
                return;
            }
            if (_fullscreenHidden || ShellController.Instance == null) return;

            // Win+Shift+S: the region picker owns the screen. Never slide the dock up over it,
            // and drop a reveal that was already in progress. Coming back is driven by the
            // same transition, so the dock returns as soon as the picker is gone.
            bool screenshotUi = ShellController.IsScreenshotUiActive();
            if (screenshotUi != _screenshotUiActive)
            {
                _screenshotUiActive = screenshotUi;
                _dockRevealedByMouse = false;
                EnsureRenderingActive();
            }
            if (screenshotUi) return;

            // Fast path for the "hide in fullscreen" rule: check the active window without
            // waiting for the 1.5 s scan (which enumerates every top-level window). Without
            // this the dock lingered for over a second after a window was maximised.
            IntPtr fgNow = NativeMethods.GetForegroundWindow();
            if (fgNow != IntPtr.Zero)
            {
                uint fgNowPid;
                NativeMethods.GetWindowThreadProcessId(fgNow, out fgNowPid);
                if (NativeMethods.IsDesktopWindow(fgNow))
                {
                    _lastPollFgHwnd = fgNow;
                    _lastFgFullscreenCandidate = false;
                    if (_activeWindowIsMaximized)
                    {
                        _activeWindowIsMaximized = false;
                        EnsureRenderingActive();
                    }
                }
                else if (fgNowPid != 0 && fgNowPid != _selfPid && !ShellController.IsShellOverlayProcess(fgNowPid))
                {
                    bool onDockMon = IsWindowOnActiveDockMonitor(fgNow);
                    bool isZoomed = onDockMon && NativeMethods.IsZoomed(fgNow);
                    bool coversWhole = onDockMon && NativeMethods.CoversWholeMonitor(fgNow);
                    bool coversWork = onDockMon && (coversWhole || NativeMethods.CoversMonitorWorkArea(fgNow));
                    bool fsCandidate = coversWhole || (coversWork && !isZoomed);

                    if (fsCandidate && (!_lastFgFullscreenCandidate || fgNow != _lastPollFgHwnd))
                    {
                        _lastPollFgHwnd = fgNow;
                        _lastFgFullscreenCandidate = true;
                        ShellController.Instance.SyncFullscreenUi();
                        if (IsBlockedByFullscreen() || _fullscreenHidden) return;
                    }
                    else
                    {
                        _lastPollFgHwnd = fgNow;
                        _lastFgFullscreenCandidate = fsCandidate;
                    }

                    bool maximizedNow = isZoomed || coversWork;
                    if (maximizedNow != _activeWindowIsMaximized)
                    {
                        _activeWindowIsMaximized = maximizedNow;
                        EnsureRenderingActive();
                    }
                }
            }

            if (NativeMethods.IsCursorHidden())
            {
                _edgeHits = 0;
                if (_dockRevealedByMouse)
                {
                    _dockRevealedByMouse = false;
                    EnsureRenderingActive();
                }
                return;
            }

            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;

            if (_activeMonitor == null) _activeMonitor = ScreenHelper.GetPrimaryMonitor();

            // Multi-monitor Dock follow: dwell at bottom 4px of another monitor for >= 250ms
            if (ShellController.Instance != null && ShellController.Instance.Config != null &&
                ShellController.Instance.Config.DockFollowsCursorMonitor && !_isReorderingDockItem && !_isExternalDragOver)
            {
                ScreenInfo cursorMon = ScreenHelper.GetMonitorFromPoint(pt.X, pt.Y);
                if (cursorMon != null && cursorMon.HMonitor != _activeMonitor.HMonitor &&
                    pt.Y >= cursorMon.BoundsPx.Bottom - 4)
                {
                    if (_pendingSwitchMonitor != cursorMon.HMonitor)
                    {
                        _pendingSwitchMonitor = cursorMon.HMonitor;
                        _pendingSwitchStartUtc = DateTime.UtcNow;
                    }
                    else if ((DateTime.UtcNow - _pendingSwitchStartUtc).TotalMilliseconds >= 250.0)
                    {
                        _pendingSwitchMonitor = IntPtr.Zero;
                        HideDockHoverPreview();
                        UpdateDimensionsForMonitor(cursorMon);
                        _dockRevealedByMouse = true;
                        _targetSlideY = 0.0;
                        _currentSlideY = 0.0;
                        if (_dockSlideTransform != null) _dockSlideTransform.Y = 0.0;
                        EnsureRenderingActive();
                        return;
                    }
                }
                else
                {
                    _pendingSwitchMonitor = IntPtr.Zero;
                }
            }

            PresentationSource src = PresentationSource.FromVisual(this);
            double dpiX = 1.0;
            double dpiY = 1.0;
            if (src != null && src.CompositionTarget != null)
            {
                dpiX = src.CompositionTarget.TransformToDevice.M11;
                dpiY = src.CompositionTarget.TransformToDevice.M22;
            }

            double cursorX = pt.X / dpiX;
            double cursorY = pt.Y / dpiY;
            double monLeft = _activeMonitor.BoundsDip.Left;
            double screenW = _activeMonitor.BoundsDip.Width;
            double monBottom = _activeMonitor.BoundsDip.Bottom;

            double rowWidth = 0.0;
            List<DockAppItem> items = ShellController.Instance.DockItems;
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    rowWidth += items[i].IsSeparator ? 15.0 : (BaseIconSize + ItemMarginX * 2.0);
                }
            }
            double rowLeft = monLeft + (screenW - rowWidth) / 2.0;
            bool withinRow = (cursorX >= rowLeft - 45.0) && (cursorX <= rowLeft + rowWidth + 45.0);

            bool atBottomEdge = cursorY >= monBottom - 8.0 && cursorY <= monBottom + 4.0;
            if (atBottomEdge && withinRow)
            {
                if (_edgeHits < 3) _edgeHits++;
                if (_edgeHits >= 2 && (!_dockRevealedByMouse || _targetSlideY > 0.0))
                {
                    bool wasHidden = _targetSlideY > 0.0 || _currentSlideY > 0.5;
                    _dockRevealedByMouse = true;
                    // Snap instead of animating when the dock was parked off-screen: the shelf
                    // must already be in place when the pointer arrives on an icon, otherwise
                    // the button press lands on empty window space and is lost.
                    if (wasHidden)
                    {
                        _targetSlideY = 0.0;
                        _currentSlideY = 0.0;
                        if (_dockSlideTransform != null) _dockSlideTransform.Y = 0.0;
                    }
                    EnsureRenderingActive();
                }
            }
            else
            {
                // Requiring two polls at the edge keeps a fast pass over the bottom of the
                // screen from flashing the dock up.
                _edgeHits = 0;
                if (_dockRevealedByMouse && !(withinRow && cursorY >= monBottom - (BaseIconSize + 70.0)))
                {
                    _dockRevealedByMouse = false;
                    EnsureRenderingActive();
                }
            }
        }

        private void BuildUI()
        {
            _lastDarkMode = LiquidGlassTheme.IsDarkMode;

            _outerRoot = new Grid();
            _outerRoot.Background = null;
            _outerRoot.ClipToBounds = false;
            _dockSlideTransform = new TranslateTransform(0, 0);
            _outerRoot.RenderTransform = _dockSlideTransform;

            double shelfRadius = Math.Max(16.0, Math.Round(BaseIconSize * 0.36));

            // Layer 1: Wide soft ambient glass shadow beneath the floating shelf
            _glassShelfShadow = new Border();
            _glassShelfShadow.Height = BaseIconSize + 14;
            _glassShelfShadow.Width = 300.0;
            _glassShelfShadow.HorizontalAlignment = HorizontalAlignment.Center;
            _glassShelfShadow.VerticalAlignment = VerticalAlignment.Bottom;
            _glassShelfShadow.Margin = new Thickness(0, 0, 0, 8);
            _glassShelfShadow.CornerRadius = new CornerRadius(shelfRadius);
            _glassShelfShadow.Background = _shelfAmbientBackingBrush;
            _glassShelfShadow.Effect = _shelfAmbientShadowEffect;
            _glassShelfShadow.IsHitTestVisible = false;
            _outerRoot.Children.Add(_glassShelfShadow);

            // Layer 2: Multi-stop refractive Tahoe Liquid Glass shelf + wallpaper vibrancy + 2-layer hairline rim
            _glassShelf = new Border();
            _glassShelf.Height = BaseIconSize + 14;
            _glassShelf.Width = 300.0;
            _glassShelf.HorizontalAlignment = HorizontalAlignment.Center;
            _glassShelf.VerticalAlignment = VerticalAlignment.Bottom;
            _glassShelf.Margin = new Thickness(0, 0, 0, 8);
            _glassShelf.CornerRadius = new CornerRadius(shelfRadius);
            _glassShelf.Background = LiquidGlassTheme.CreateGlassBrush(172, 206);
            _glassShelf.BorderBrush = LiquidGlassTheme.CreateOuterHairlineBorderBrush();
            _glassShelf.BorderThickness = new Thickness(1.0);
            _glassShelf.Effect = _shelfContactShadowEffect;
            _glassShelf.IsHitTestVisible = false;

            Grid shelfInner = new Grid();
            shelfInner.IsHitTestVisible = false;

            _glassShelfSheen = new Border();
            _glassShelfSheen.Height = 22.0;
            _glassShelfSheen.VerticalAlignment = VerticalAlignment.Top;
            _glassShelfSheen.CornerRadius = new CornerRadius(shelfRadius - 1.0, shelfRadius - 1.0, 6, 6);
            _glassShelfSheen.Background = LiquidGlassTheme.CreateTopSheenBrush();
            _glassShelfSheen.IsHitTestVisible = false;
            shelfInner.Children.Add(_glassShelfSheen);

            Border innerTopHighlight = LiquidGlassTheme.CreateInnerRimOverlay(new CornerRadius(shelfRadius));
            shelfInner.Children.Add(innerTopHighlight);

            _glassShelf.Child = shelfInner;
            _outerRoot.Children.Add(_glassShelf);

            _itemsPanel = new StackPanel();
            _itemsPanel.Orientation = Orientation.Horizontal;
            _itemsPanel.HorizontalAlignment = HorizontalAlignment.Center;
            _itemsPanel.VerticalAlignment = VerticalAlignment.Bottom;
            _itemsPanel.Margin = new Thickness(0, 0, 0, 14);
            _itemsPanel.ClipToBounds = false;
            _itemsPanel.Background = Brushes.Transparent;
            _itemsPanel.AllowDrop = true;

            RebuildDockVisuals();
            _outerRoot.Children.Add(_itemsPanel);

            // Floating macOS Tahoe tooltip bubble with downward pointer triangle
            _tooltipContainer = new StackPanel();
            _tooltipContainer.Orientation = Orientation.Vertical;
            _tooltipContainer.HorizontalAlignment = HorizontalAlignment.Left;
            _tooltipContainer.VerticalAlignment = VerticalAlignment.Bottom;
            _tooltipContainer.Visibility = Visibility.Hidden;
            _tooltipContainer.Opacity = 0.0;
            _tooltipContainer.IsHitTestVisible = false;
            _tooltipContainer.Effect = _tooltipShadowEffect;
            _tooltipTransform = new TranslateTransform(0, 0);
            _tooltipContainer.RenderTransform = _tooltipTransform;

            _tooltipPill = new Border();
            _tooltipPill.HorizontalAlignment = HorizontalAlignment.Center;
            _tooltipPill.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
            _tooltipPill.BorderBrush = LiquidGlassTheme.CreateOuterHairlineBorderBrush();
            _tooltipPill.BorderThickness = new Thickness(1);
            _tooltipPill.CornerRadius = new CornerRadius(7);
            _tooltipPill.Padding = new Thickness(10, 3.5, 10, 3.5);

            _tooltipText = new TextBlock();
            _tooltipText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            _tooltipText.FontSize = 12.0;
            _tooltipText.FontWeight = FontWeights.SemiBold;
            _tooltipPill.Child = _tooltipText;
            _tooltipContainer.Children.Add(_tooltipPill);

            _tooltipPointerHost = new Grid();
            _tooltipPointerHost.Width = 14.0;
            _tooltipPointerHost.Height = 7.0;
            _tooltipPointerHost.HorizontalAlignment = HorizontalAlignment.Center;
            _tooltipPointerHost.Margin = new Thickness(0, -1, 0, 0);
            _tooltipPointerTransform = new TranslateTransform(0, 0);
            _tooltipPointerHost.RenderTransform = _tooltipPointerTransform;

            WpfPath pointerFill = new WpfPath
            {
                Data = _tooltipPointerFillGeom,
                Fill = _tooltipPointerFillBrush,
                SnapsToDevicePixels = false
            };
            WpfPath pointerStroke = new WpfPath
            {
                Data = _tooltipPointerStrokeGeom,
                Stroke = _tooltipPointerStrokeBrush,
                StrokeThickness = 1.0,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                SnapsToDevicePixels = false
            };
            _tooltipPointerHost.Children.Add(pointerFill);
            _tooltipPointerHost.Children.Add(pointerStroke);
            _tooltipContainer.Children.Add(_tooltipPointerHost);

            _outerRoot.Children.Add(_tooltipContainer);

            Content = _outerRoot;
        }

        public void ApplyThemeVisuals()
        {
            ApplyDockThemeVisuals();
        }

        private void ApplyDockThemeVisuals()
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            double shelfRadius = Math.Max(16.0, Math.Round(BaseIconSize * 0.36));
            if (_glassShelfShadow != null)
            {
                _glassShelfShadow.CornerRadius = new CornerRadius(shelfRadius);
            }
            if (_glassShelf != null)
            {
                _glassShelf.CornerRadius = new CornerRadius(shelfRadius);
                _glassShelf.Background = WallpaperVibrancyHelper.CreateBackdropBrushForElement(_glassShelf, dark, 0.90);
                _glassShelf.BorderBrush = LiquidGlassTheme.CreateOuterHairlineBorderBrush();
            }
            if (_glassShelfSheen != null)
            {
                _glassShelfSheen.CornerRadius = new CornerRadius(shelfRadius - 1.0, shelfRadius - 1.0, 6, 6);
                _glassShelfSheen.Background = LiquidGlassTheme.CreateTopSheenBrush();
            }
            if (_tooltipPill != null)
            {
                _tooltipPill.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
                _tooltipPill.BorderBrush = LiquidGlassTheme.CreateOuterHairlineBorderBrush();
            }
            if (_tooltipText != null)
            {
                _tooltipText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            }
            Brush dotBrush = dark
                ? LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(232, 255, 255, 255))
                : LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(204, 30, 32, 40));
            Brush sepBrush = dark
                ? LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(62, 255, 255, 255))
                : LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(46, 0, 0, 0));
            if (ShellController.Instance != null && ShellController.Instance.DockItems != null)
            {
                for (int i = 0; i < ShellController.Instance.DockItems.Count; i++)
                {
                    DockAppItem it = ShellController.Instance.DockItems[i];
                    if (it.IsSeparator && it.RootContainer != null)
                    {
                        Border sepB = it.RootContainer as Border;
                        if (sepB != null) sepB.Background = sepBrush;
                    }
                    else if (it.RunningDot != null)
                    {
                        it.RunningDot.Background = dotBrush;
                    }
                }
            }
        }

        private DockItemAnimState GetOrCreateAnimState(DockAppItem item)
        {
            DockItemAnimState state;
            if (!_animStates.TryGetValue(item, out state))
            {
                state = new DockItemAnimState();
                state.LastSeenBounceStart = item.BounceStartTime;
                _animStates[item] = state;
            }
            return state;
        }

        public void RebuildDockVisuals()
        {
            if (_itemsPanel == null) return;
            _itemsPanel.Children.Clear();
            _animStates.Clear();

            double initialRowW = 0.0;
            if (ShellController.Instance != null && ShellController.Instance.DockItems != null)
            {
                foreach (DockAppItem item in ShellController.Instance.DockItems)
                {
                    initialRowW += item.IsSeparator ? 15.0 : (BaseIconSize + ItemMarginX * 2.0);
                }
            }
            double shelfW = Math.Max(200.0, initialRowW + 24.0);
            double shelfH = BaseIconSize + 14;
            double shelfRadius = Math.Max(16.0, Math.Round(BaseIconSize * 0.36));
            if (_glassShelfShadow != null)
            {
                _glassShelfShadow.Height = shelfH;
                _glassShelfShadow.Width = shelfW;
                _glassShelfShadow.CornerRadius = new CornerRadius(shelfRadius);
            }
            if (_glassShelf != null)
            {
                _glassShelf.Height = shelfH;
                _glassShelf.Width = shelfW;
                _glassShelf.CornerRadius = new CornerRadius(shelfRadius);
            }

            if (ShellController.Instance != null && ShellController.Instance.DockItems != null)
            {
                foreach (DockAppItem item in ShellController.Instance.DockItems)
                {
                    _itemsPanel.Children.Add(CreateDockItemElement(item));
                }
            }
            ApplyDockThemeVisuals();
            OnScanRunningWindows(null, EventArgs.Empty);
        }

        private FrameworkElement CreateDockItemElement(DockAppItem item)
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            if (item.IsSeparator)
            {
                Border sep = new Border();
                sep.Width = 1;
                sep.Height = Math.Max(24.0, Math.Round(BaseIconSize * 0.66));
                sep.VerticalAlignment = VerticalAlignment.Center;
                sep.Margin = new Thickness(6, 0, 6, 0);
                sep.Background = dark
                    ? LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(62, 255, 255, 255))
                    : LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(46, 0, 0, 0));
                item.RootContainer = sep;
                return sep;
            }

            Border container = new Border();
            container.Background = Brushes.Transparent;
            container.Margin = new Thickness(ItemMarginX, 0, ItemMarginX, 0);
            container.VerticalAlignment = VerticalAlignment.Bottom;
            container.Cursor = Cursors.Arrow;
            container.ClipToBounds = false;

            Grid wrapper = new Grid();
            wrapper.Width = BaseIconSize;
            wrapper.Height = BaseIconSize;
            wrapper.VerticalAlignment = VerticalAlignment.Bottom;
            wrapper.ClipToBounds = false;

            Image img = new Image();
            img.Source = (item.CustomImageSource != null)
                ? item.CustomImageSource
                : (ShellController.Instance != null ? ShellController.Instance.GetIcon(item.IconFile) : null);
            img.Stretch = Stretch.Uniform;
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            img.Effect = _iconShadowEffect;

            TransformGroup tg = new TransformGroup();
            ScaleTransform st = new ScaleTransform(1.0, 1.0);
            TranslateTransform tt = new TranslateTransform(0.0, 0.0);
            tg.Children.Add(st);
            tg.Children.Add(tt);
            img.RenderTransformOrigin = new Point(0.5, 1.0);
            img.RenderTransform = tg;
            item.IconScaleTransform = st;
            item.IconTranslateTransform = tt;

            wrapper.Children.Add(img);

            Border dot = new Border();
            dot.Width = 4.0;
            dot.Height = 4.0;
            dot.CornerRadius = new CornerRadius(2.0);
            dot.Background = dark
                ? LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(232, 255, 255, 255))
                : LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(204, 30, 32, 40));
            dot.HorizontalAlignment = HorizontalAlignment.Center;
            dot.VerticalAlignment = VerticalAlignment.Bottom;
            dot.Margin = new Thickness(0, 0, 0, -5.0);
            dot.Visibility = item.IsRunning ? Visibility.Visible : Visibility.Hidden;
            dot.Effect = dark ? _dotGlowEffect : null;
            wrapper.Children.Add(dot);

            container.Child = wrapper;

            item.RootContainer = container;
            item.IconWrapper = wrapper;
            item.IconImage = img;
            item.RunningDot = dot;
            item.CurrentSize = BaseIconSize;
            item.TargetSize = BaseIconSize;
            GetOrCreateAnimState(item);

            container.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (IsBlockedByFullscreen()) return;
                e.Handled = true;
                if (_dockContextMenuPopup != null && _dockContextMenuPopup.IsOpen)
                {
                    _dockContextMenuPopup.IsOpen = false;
                }
                DockItemAnimState anim = GetOrCreateAnimState(item);
                anim.IsPressed = true;
                anim.PressDownTime = ElapsedSeconds;
                anim.TargetPressScale = 0.90;
                BeginDockDragCandidate(item);
                container.CaptureMouse();
                EnsureRenderingActive();
            };

            AttachItemDragHandlers(container, item);

            container.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                DockItemAnimState anim = GetOrCreateAnimState(item);
                bool wasPressed = anim.IsPressed;
                double pressAge = ElapsedSeconds - anim.PressDownTime;
                anim.IsPressed = false;
                anim.PressDownTime = -100.0;
                anim.TargetPressScale = 1.0;
                if (container.IsMouseCaptured) container.ReleaseMouseCapture();
                if (CompleteDockDragIfActive(item))
                {
                    EnsureRenderingActive();
                    return;
                }
                if (IsBlockedByFullscreen()) return;

                if (wasPressed || (pressAge >= 0.0 && pressAge <= 0.65))
                {
                    Point p = e.GetPosition(container);
                    double w = container.ActualWidth > 0 ? container.ActualWidth : BaseIconSize;
                    double h = container.ActualHeight > 0 ? container.ActualHeight : BaseIconSize;
                    if (p.X >= -18.0 && p.X <= w + 18.0 && p.Y >= -36.0 && p.Y <= h + 24.0)
                    {
                        bool wasAlreadyActive = item.IsRunning || item.IsAppsLauncher || item.IsWindowSwitcher ||
                                                item.IsTrash || item.IsDesktopFolder || item.IsDownloadsFolder;
                        anim.LaunchFullBounce = !wasAlreadyActive;
                        if (ShellController.Instance != null)
                        {
                            if (item.IsDesktopFolder || item.IsDownloadsFolder)
                            {
                                ShellController.Instance.ShowDockFolderPopup(item, container);
                            }
                            else
                            {
                                ShellController.Instance.LaunchOrFocusDockItem(item);
                            }
                        }
                        anim.LastSeenBounceStart = item.BounceStartTime;
                        anim.PressVelocity += 1.4;
                    }
                }
                EnsureRenderingActive();
            };

            container.LostMouseCapture += delegate
            {
                DockItemAnimState anim = GetOrCreateAnimState(item);
                if (anim.IsPressed)
                {
                    anim.IsPressed = false;
                    anim.TargetPressScale = 1.0;
                    ResetDockDragState();
                    if (!IsBlockedByFullscreen()) EnsureRenderingActive();
                }
            };

            container.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                DockItemAnimState anim = GetOrCreateAnimState(item);
                anim.IsPressed = false;
                anim.PressDownTime = -100.0;
                anim.TargetPressScale = 1.0;
                if (container.IsMouseCaptured) container.ReleaseMouseCapture();
                if (IsBlockedByFullscreen()) return;
                ShowDockContextMenu(item);
                EnsureRenderingActive();
            };

            return container;
        }

        private List<OpenWindowEntry> GetWindowsForDockItem(DockAppItem item)
        {
            List<OpenWindowEntry> matched = new List<OpenWindowEntry>();
            if (item == null || item.IsSeparator || item.IsTrash || item.IsAppsLauncher ||
                item.IsWindowSwitcher || item.IsDesktopFolder || item.IsDownloadsFolder)
            {
                return matched;
            }
            if (ShellController.Instance == null) return matched;

            List<OpenWindowEntry> allWins = ShellController.Instance.GetOpenApplicationWindows();
            if (item.IsExplorer)
            {
                for (int i = 0; i < allWins.Count; i++)
                {
                    OpenWindowEntry w = allWins[i];
                    if (string.Equals(w.AppTitle, "Проводник", StringComparison.OrdinalIgnoreCase))
                    {
                        matched.Add(w);
                    }
                    else if (w.Hwnd != IntPtr.Zero && NativeMethods.IsWindow(w.Hwnd))
                    {
                        string c = NativeMethods.GetClassNameSafe(w.Hwnd);
                        if (c == "CabinetWClass" || c == "ExploreWClass")
                        {
                            matched.Add(w);
                        }
                    }
                }
                return matched;
            }

            HashSet<string> procSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (item.ProcessNames != null)
            {
                for (int i = 0; i < item.ProcessNames.Length; i++)
                {
                    if (!string.IsNullOrEmpty(item.ProcessNames[i]))
                    {
                        procSet.Add(item.ProcessNames[i]);
                    }
                }
            }
            if (procSet.Count == 0 && !string.IsNullOrEmpty(item.LaunchCommand) && !item.LaunchCommand.StartsWith("@", StringComparison.Ordinal))
            {
                try
                {
                    string baseName = IOPath.GetFileNameWithoutExtension(item.LaunchCommand);
                    if (!string.IsNullOrEmpty(baseName)) procSet.Add(baseName);
                }
                catch { }
            }

            for (int i = 0; i < allWins.Count; i++)
            {
                OpenWindowEntry w = allWins[i];
                bool isMatch = (item.ActiveHwnd != IntPtr.Zero && w.Hwnd == item.ActiveHwnd) ||
                               (!string.IsNullOrEmpty(w.ProcessName) && procSet.Contains(w.ProcessName));
                if (isMatch)
                {
                    matched.Add(w);
                }
            }
            return matched;
        }

        private static string FormatCountNoun(long count, string one, string few, string many)
        {
            long abs = count < 0 ? -count : count;
            long mod100 = abs % 100;
            long mod10 = abs % 10;
            string noun;
            if (mod100 >= 11 && mod100 <= 14) noun = many;
            else if (mod10 == 1) noun = one;
            else if (mod10 >= 2 && mod10 <= 4) noun = few;
            else noun = many;
            return count.ToString(CultureInfo.InvariantCulture) + " " + noun;
        }

        private void ScheduleDelayedRescan(int delayMs)
        {
            DispatcherTimer t = new DispatcherTimer();
            t.Interval = TimeSpan.FromMilliseconds(delayMs);
            t.Tick += delegate
            {
                t.Stop();
                OnScanRunningWindows(null, EventArgs.Empty);
            };
            t.Start();
        }

    }
}
