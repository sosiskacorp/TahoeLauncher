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
    public class DockWindow : Window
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
        private static readonly Brush _shelfAmbientBackingBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(40, 6, 8, 14)));
        private static readonly LinearGradientBrush _innerTopRimBrush = CreateFrozenHorizontalHighlightBrush();
        private static readonly Brush _separatorBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(64, 255, 255, 255)));
        private static readonly Brush _runningDotBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(245, 255, 255, 255)));
        private static readonly DropShadowEffect _shelfAmbientShadowEffect = LiquidGlassTheme.CreateSoftShadow(36.0, 12.0, 0.54);
        private static readonly DropShadowEffect _shelfContactShadowEffect = LiquidGlassTheme.CreateSoftShadow(14.0, 3.0, 0.36);
        private static readonly DropShadowEffect _iconShadowEffect = LiquidGlassTheme.CreateSoftShadow(10.0, 4.0, 0.42);
        private static readonly DropShadowEffect _dotGlowEffect = CreateFrozenGlowShadow(6.0, 0.90, Colors.White);

        private static readonly Brush _tooltipPointerFillBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(244, 16, 18, 26)));
        private static readonly Brush _tooltipPointerStrokeBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(62, 255, 255, 255)));
        private static readonly Geometry _tooltipPointerFillGeom = FreezeGeometry(Geometry.Parse("M 0.5,0 L 13.5,0 L 7,6.5 Z"));
        private static readonly Geometry _tooltipPointerStrokeGeom = FreezeGeometry(Geometry.Parse("M 0.5,0 L 7,6.5 L 13.5,0"));
        private static readonly DropShadowEffect _tooltipShadowEffect = LiquidGlassTheme.CreateSoftShadow(14.0, 4.0, 0.48);

        private static readonly Brush _menuSeparatorBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(44, 255, 255, 255)));
        private static readonly Brush _menuIconBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(236, 240, 244, 255)));
        private static readonly Brush _menuMutedTextBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(162, 220, 224, 236)));
        private static readonly Brush _menuDangerHoverBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(222, 255, 69, 58)));
        private static readonly Brush _menuDangerIconBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(245, 255, 105, 97)));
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

        private void CloseDockContextMenu()
        {
            try
            {
                Popup p = _dockContextMenuPopup;
                _dockContextMenuPopup = null;
                if (p != null && p.IsOpen)
                {
                    p.IsOpen = false;
                }
            }
            catch { }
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

        private static Brush FreezeBrush(Brush b)
        {
            if (b != null && b.CanFreeze) b.Freeze();
            return b;
        }

        private static Geometry FreezeGeometry(Geometry g)
        {
            if (g != null && g.CanFreeze) g.Freeze();
            return g;
        }

        private static LinearGradientBrush CreateFrozenHorizontalHighlightBrush()
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0, 0);
            b.EndPoint = new Point(1, 0);
            b.GradientStops.Add(new GradientStop(Color.FromArgb(16, 255, 255, 255), 0.0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(132, 255, 255, 255), 0.5));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(16, 255, 255, 255), 1.0));
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        private static DropShadowEffect CreateFrozenGlowShadow(double blur, double opacity, Color color)
        {
            DropShadowEffect e = new DropShadowEffect
            {
                BlurRadius = blur,
                ShadowDepth = 0,
                Opacity = opacity,
                Color = color
            };
            if (e.CanFreeze) e.Freeze();
            return e;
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

        private static readonly Dictionary<uint, CachedProcEntry> _procNameCache = new Dictionary<uint, CachedProcEntry>();
        private class CachedProcEntry
        {
            public string Name;
            public double Timestamp;
        }

        private string GetFastProcessName(uint pid, double now)
        {
            CachedProcEntry entry;
            if (_procNameCache.TryGetValue(pid, out entry))
            {
                if (now - entry.Timestamp < 15.0) return entry.Name;
            }

            string name = "";
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    name = p.ProcessName;
                }
            }
            catch { }

            if (_procNameCache.Count > 512) _procNameCache.Clear();
            _procNameCache[pid] = new CachedProcEntry { Name = name, Timestamp = now };
            return name;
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
                StringBuilder fgCls = new StringBuilder(128);
                NativeMethods.GetClassName(fg, fgCls, fgCls.Capacity);
                string c = fgCls.ToString();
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
                _activeWindowIsMaximized = NativeMethods.IsOnPrimaryMonitor(fg) &&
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
                    bool onPrimary = NativeMethods.IsOnPrimaryMonitor(fgNow);
                    bool isZoomed = onPrimary && NativeMethods.IsZoomed(fgNow);
                    bool coversWhole = onPrimary && NativeMethods.CoversWholeMonitor(fgNow);
                    bool coversWork = onPrimary && (coversWhole || NativeMethods.CoversMonitorWorkArea(fgNow));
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
            double screenW = SystemParameters.PrimaryScreenWidth;
            double screenH = SystemParameters.PrimaryScreenHeight;

            double rowWidth = 0.0;
            List<DockAppItem> items = ShellController.Instance.DockItems;
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    rowWidth += items[i].IsSeparator ? 15.0 : (BaseIconSize + ItemMarginX * 2.0);
                }
            }
            double rowLeft = (screenW - rowWidth) / 2.0;
            bool withinRow = (cursorX >= rowLeft - 45.0) && (cursorX <= rowLeft + rowWidth + 45.0);

            bool atBottomEdge = cursorY >= screenH - 8.0;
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
                if (_dockRevealedByMouse && !(withinRow && cursorY >= screenH - (BaseIconSize + 70.0)))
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

            // Layer 1: Wide soft ambient glass shadow beneath the floating shelf
            _glassShelfShadow = new Border();
            _glassShelfShadow.Height = BaseIconSize + 14;
            _glassShelfShadow.Width = 300.0;
            _glassShelfShadow.HorizontalAlignment = HorizontalAlignment.Center;
            _glassShelfShadow.VerticalAlignment = VerticalAlignment.Bottom;
            _glassShelfShadow.Margin = new Thickness(0, 0, 0, 8);
            _glassShelfShadow.CornerRadius = new CornerRadius(22);
            _glassShelfShadow.Background = _shelfAmbientBackingBrush;
            _glassShelfShadow.Effect = _shelfAmbientShadowEffect;
            _glassShelfShadow.IsHitTestVisible = false;
            _outerRoot.Children.Add(_glassShelfShadow);

            // Layer 2: Multi-stop refractive Tahoe Liquid Glass shelf + inner top 1px specular sheen
            _glassShelf = new Border();
            _glassShelf.Height = BaseIconSize + 14;
            _glassShelf.Width = 300.0;
            _glassShelf.HorizontalAlignment = HorizontalAlignment.Center;
            _glassShelf.VerticalAlignment = VerticalAlignment.Bottom;
            _glassShelf.Margin = new Thickness(0, 0, 0, 8);
            _glassShelf.CornerRadius = new CornerRadius(22);
            _glassShelf.Background = LiquidGlassTheme.CreateGlassBrush(172, 206);
            _glassShelf.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            _glassShelf.BorderThickness = new Thickness(1.0);
            _glassShelf.Effect = _shelfContactShadowEffect;
            _glassShelf.IsHitTestVisible = false;

            Grid shelfInner = new Grid();
            shelfInner.IsHitTestVisible = false;

            _glassShelfSheen = new Border();
            _glassShelfSheen.Height = 24.0;
            _glassShelfSheen.VerticalAlignment = VerticalAlignment.Top;
            _glassShelfSheen.CornerRadius = new CornerRadius(21, 21, 6, 6);
            _glassShelfSheen.Background = LiquidGlassTheme.CreateTopSheenBrush();
            _glassShelfSheen.IsHitTestVisible = false;
            shelfInner.Children.Add(_glassShelfSheen);

            Border innerTopHighlight = new Border();
            innerTopHighlight.CornerRadius = new CornerRadius(21);
            innerTopHighlight.BorderBrush = _innerTopRimBrush;
            innerTopHighlight.BorderThickness = new Thickness(0, 1, 0, 0);
            innerTopHighlight.IsHitTestVisible = false;
            shelfInner.Children.Add(innerTopHighlight);

            _glassShelf.Child = shelfInner;
            _outerRoot.Children.Add(_glassShelf);

            _itemsPanel = new StackPanel();
            _itemsPanel.Orientation = Orientation.Horizontal;
            _itemsPanel.HorizontalAlignment = HorizontalAlignment.Center;
            _itemsPanel.VerticalAlignment = VerticalAlignment.Bottom;
            _itemsPanel.Margin = new Thickness(0, 0, 0, 14);
            _itemsPanel.ClipToBounds = false;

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
            _tooltipPill.Background = LiquidGlassTheme.CreateGlassBrush(232, 246);
            _tooltipPill.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            _tooltipPill.BorderThickness = new Thickness(1);
            _tooltipPill.CornerRadius = new CornerRadius(9);
            _tooltipPill.Padding = new Thickness(12, 5, 12, 5);

            _tooltipText = new TextBlock();
            _tooltipText.Foreground = Brushes.White;
            _tooltipText.FontSize = 12.5;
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
            if (_glassShelf != null)
            {
                _glassShelf.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            }
            if (_glassShelfSheen != null)
            {
                _glassShelfSheen.Background = LiquidGlassTheme.CreateTopSheenBrush();
            }
            if (_tooltipPill != null)
            {
                _tooltipPill.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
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
            if (_glassShelfShadow != null)
            {
                _glassShelfShadow.Height = shelfH;
                _glassShelfShadow.Width = shelfW;
            }
            if (_glassShelf != null)
            {
                _glassShelf.Height = shelfH;
                _glassShelf.Width = shelfW;
            }

            if (ShellController.Instance != null && ShellController.Instance.DockItems != null)
            {
                foreach (DockAppItem item in ShellController.Instance.DockItems)
                {
                    _itemsPanel.Children.Add(CreateDockItemElement(item));
                }
            }
            OnScanRunningWindows(null, EventArgs.Empty);
        }

        private FrameworkElement CreateDockItemElement(DockAppItem item)
        {
            if (item.IsSeparator)
            {
                Border sep = new Border();
                sep.Width = 1;
                sep.Height = Math.Max(28, BaseIconSize - 12);
                sep.VerticalAlignment = VerticalAlignment.Bottom;
                sep.Margin = new Thickness(7, 0, 7, 6);
                sep.Background = _separatorBrush;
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
            dot.Width = 4.5;
            dot.Height = 4.5;
            dot.CornerRadius = new CornerRadius(2.5);
            dot.Background = _runningDotBrush;
            dot.HorizontalAlignment = HorizontalAlignment.Center;
            dot.VerticalAlignment = VerticalAlignment.Bottom;
            dot.Margin = new Thickness(0, 0, 0, -6);
            dot.Visibility = item.IsRunning ? Visibility.Visible : Visibility.Hidden;
            dot.Effect = _dotGlowEffect;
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
                container.CaptureMouse();
                EnsureRenderingActive();
            };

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
                        StringBuilder cls = new StringBuilder(64);
                        NativeMethods.GetClassName(w.Hwnd, cls, cls.Capacity);
                        string c = cls.ToString();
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

        private void ShowDockContextMenu(DockAppItem item)
        {
            if (item == null || item.IsSeparator || IsBlockedByFullscreen()) return;
            CloseDockContextMenu();

            Popup popup = new Popup();
            popup.AllowsTransparency = true;
            popup.PlacementTarget = item.RootContainer;
            popup.Placement = PlacementMode.Top;
            popup.VerticalOffset = -12;
            popup.StaysOpen = false;
            popup.PopupAnimation = PopupAnimation.None;

            ScaleTransform menuScale = new ScaleTransform(1.0, 1.0);
            Border outer = new Border
            {
                Margin = new Thickness(14),
                Background = LiquidGlassTheme.CreateGlassBrush(234, 248),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                MinWidth = 236,
                MaxWidth = 310,
                Opacity = 0.0,
                RenderTransformOrigin = new Point(0.5, 1.0),
                RenderTransform = menuScale,
                Effect = _menuShadowEffect
            };

            Grid innerGrid = new Grid();
            Border topSheen = new Border
            {
                Height = 22.0,
                VerticalAlignment = VerticalAlignment.Top,
                CornerRadius = new CornerRadius(13, 13, 0, 0),
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            innerGrid.Children.Add(topSheen);

            StackPanel stack = new StackPanel
            {
                Margin = new Thickness(5)
            };

            List<OpenWindowEntry> appWindows = GetWindowsForDockItem(item);
            long trashCount = 0;
            bool trashQueried = item.IsTrash && NativeMethods.GetTrashItemCount(out trashCount);

            // Header section
            string subtitle;
            if (item.IsTrash)
            {
                subtitle = (trashQueried && trashCount > 0)
                    ? FormatCountNoun(trashCount, "объект в корзине", "объекта в корзине", "объектов в корзине")
                    : "Корзина пуста";
            }
            else if (item.IsAppsLauncher)
            {
                subtitle = "Лаунчер приложений";
            }
            else if (item.IsWindowSwitcher)
            {
                subtitle = "Обзор окон и рабочих столов";
            }
            else if (appWindows.Count > 0)
            {
                subtitle = FormatCountNoun(appWindows.Count, "открытое окно", "открытых окна", "открытых окон");
            }
            else
            {
                subtitle = "Не запущено";
            }
            stack.Children.Add(CreateDockMenuHeader(item.Name, subtitle));

            // List open windows of this app
            if (appWindows.Count > 0)
            {
                stack.Children.Add(CreateDockSeparator());
                IntPtr fgHwnd = NativeMethods.GetForegroundWindow();
                int winCap = Math.Min(appWindows.Count, 8);
                for (int i = 0; i < winCap; i++)
                {
                    OpenWindowEntry winEntry = appWindows[i];
                    bool isForeground = (winEntry.Hwnd == fgHwnd);
                    string sfName = isForeground ? "check" : (winEntry.IsMinimized ? "minimize" : "windows");
                    string title = string.IsNullOrEmpty(winEntry.WindowTitle) ? item.Name : winEntry.WindowTitle;
                    stack.Children.Add(CreateDockMenuRow(sfName, title, false, delegate
                    {
                        popup.IsOpen = false;
                        if (winEntry.Hwnd != IntPtr.Zero && NativeMethods.IsWindow(winEntry.Hwnd))
                        {
                            if (ShellController.Instance != null)
                            {
                                ShellController.Instance.RevealWindowForActivation(winEntry.Hwnd);
                            }
                            NativeMethods.ForceForegroundWindow(winEntry.Hwnd);
                            if (ShellController.Instance != null)
                            {
                                ShellController.Instance.NoteWindowActivated(winEntry.Pid, winEntry.Hwnd);
                            }
                        }
                    }));
                }
            }

            stack.Children.Add(CreateDockSeparator());

            // Primary actions
            if (item.IsTrash)
            {
                stack.Children.Add(CreateDockMenuRow("folder", "Открыть Корзину", false, delegate
                {
                    popup.IsOpen = false;
                    if (ShellController.Instance != null) ShellController.Instance.LaunchOrFocusDockItem(item);
                }));
                string emptyLabel = (trashQueried && trashCount > 0)
                    ? ("Очистить корзину (" + trashCount.ToString(CultureInfo.InvariantCulture) + ")")
                    : "Очистить корзину";
                stack.Children.Add(CreateDockMenuRow("trash", emptyLabel, true, delegate
                {
                    popup.IsOpen = false;
                    NativeMethods.EmptyRecycleBinAsync();
                }));
            }
            else if (item.IsAppsLauncher || item.IsWindowSwitcher)
            {
                string openIcon = item.IsAppsLauncher ? "apps" : "windows";
                stack.Children.Add(CreateDockMenuRow(openIcon, "Открыть «" + item.Name + "»", false, delegate
                {
                    popup.IsOpen = false;
                    if (ShellController.Instance != null) ShellController.Instance.LaunchOrFocusDockItem(item);
                }));
            }
            else if (item.IsDesktopFolder || item.IsDownloadsFolder)
            {
                stack.Children.Add(CreateDockMenuRow("folder", "Показать содержимое", false, delegate
                {
                    popup.IsOpen = false;
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.ShowDockFolderPopup(item, item.RootContainer as FrameworkElement);
                    }
                }));
                stack.Children.Add(CreateDockMenuRow("desktop", "Открыть в Проводнике", false, delegate
                {
                    popup.IsOpen = false;
                    ShellController.RunProcess(item.LaunchCommand, item.LaunchArgs);
                }));
            }
            else
            {
                bool targetElevated = false;
                if (!NativeMethods.IsCurrentProcessElevated())
                {
                    uint elevPid = 0;
                    if (appWindows.Count > 0)
                    {
                        elevPid = appWindows[0].Pid;
                    }
                    else
                    {
                        IntPtr checkHwnd = ShellController.Instance != null ? ShellController.Instance.ResolveDockItemWindow(item) : item.ActiveHwnd;
                        if (checkHwnd != IntPtr.Zero && NativeMethods.IsWindow(checkHwnd))
                        {
                            NativeMethods.GetWindowThreadProcessId(checkHwnd, out elevPid);
                        }
                    }
                    if (elevPid != 0 && NativeMethods.IsProcessElevated(elevPid))
                    {
                        targetElevated = true;
                    }
                }
                if (targetElevated)
                {
                    stack.Children.Add(CreateDockMenuRow("shield", "Перезапустить Tahoe от админа", false, delegate
                    {
                        popup.IsOpen = false;
                        if (ShellController.Instance != null) ShellController.Instance.RestartAsAdministrator();
                    }));
                }

                if (appWindows.Count == 0 || item.IsDesktopFolder)
                {
                    string openIcon = item.IsDesktopFolder ? "folder" : "play";
                    stack.Children.Add(CreateDockMenuRow(openIcon, "Открыть «" + item.Name + "»", false, delegate
                    {
                        popup.IsOpen = false;
                        if (ShellController.Instance != null) ShellController.Instance.LaunchOrFocusDockItem(item);
                    }));
                }

                stack.Children.Add(CreateDockMenuRow("windows", "Показать все окна", false, delegate
                {
                    popup.IsOpen = false;
                    if (ShellController.Instance != null) ShellController.Instance.ToggleAppExpose();
                }));

                stack.Children.Add(CreateDockMenuRow("plus", "Новое окно", false, delegate
                {
                    popup.IsOpen = false;
                    ShellController.RunProcess(item.LaunchCommand, item.LaunchArgs);
                    ScheduleDelayedRescan(550);
                }));

                if (!item.IsDesktopFolder && !item.IsExplorer)
                {
                    stack.Children.Add(CreateDockMenuRow("shield", "Запустить от имени администратора", false, delegate
                    {
                        popup.IsOpen = false;
                        ShellController.RunProcessEx(item.LaunchCommand, item.LaunchArgs, true);
                    }));
                }

                if (!string.IsNullOrEmpty(item.LaunchCommand) && item.LaunchCommand.IndexOf('\\') >= 0 && File.Exists(item.LaunchCommand))
                {
                    stack.Children.Add(CreateDockMenuRow("folder", "Открыть расположение файла", false, delegate
                    {
                        popup.IsOpen = false;
                        ShellController.OpenFileLocation(item.LaunchCommand);
                    }));
                }
            }

            // Pin / Unpin / Reorder
            if (item.IsDynamic)
            {
                stack.Children.Add(CreateDockSeparator());
                stack.Children.Add(CreateDockMenuRow("pin", "Закрепить в Dock", false, delegate
                {
                    popup.IsOpen = false;
                    string exePath = item.LaunchCommand;
                    try
                    {
                        if (item.ActiveHwnd != IntPtr.Zero)
                        {
                            uint pid;
                            NativeMethods.GetWindowThreadProcessId(item.ActiveHwnd, out pid);
                            StringBuilder clsSb = new StringBuilder(96);
                            NativeMethods.GetClassName(item.ActiveHwnd, clsSb, clsSb.Capacity);
                            pid = ShellController.ResolveHostedAppPid(item.ActiveHwnd, pid, clsSb.ToString());
                            string safePath = NativeMethods.GetProcessImagePathSafe(pid);
                            if (!string.IsNullOrEmpty(safePath))
                            {
                                exePath = safePath;
                            }
                        }
                    }
                    catch { }
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.PinAppToDock(item.Name, exePath, "");
                    }
                }));
            }
            else if (item.IsPinned && !item.IsExplorer && !item.IsAppsLauncher && !item.IsTrash && !item.IsDesktopFolder && !item.IsDownloadsFolder)
            {
                stack.Children.Add(CreateDockSeparator());
                stack.Children.Add(CreateDockMenuRow("chevron-left", "Переместить влево", false, delegate
                {
                    popup.IsOpen = false;
                    if (ShellController.Instance != null) ShellController.Instance.MovePinnedDockItem(item.Id, -1);
                }));
                stack.Children.Add(CreateDockMenuRow("chevron-right", "Переместить вправо", false, delegate
                {
                    popup.IsOpen = false;
                    if (ShellController.Instance != null) ShellController.Instance.MovePinnedDockItem(item.Id, 1);
                }));
                stack.Children.Add(CreateDockMenuRow("minus", "Убрать из Dock", false, delegate
                {
                    popup.IsOpen = false;
                    if (ShellController.Instance != null) ShellController.Instance.UnpinAppFromDock(item.Id);
                }));
            }

            // Spaces assignment
            if (!item.IsSeparator && !item.IsTrash && !item.IsAppsLauncher && !item.IsWindowSwitcher && ShellController.Instance != null)
            {
                string spaceKey = item.Name;
                if (item.ProcessNames != null && item.ProcessNames.Length > 0 && !string.IsNullOrEmpty(item.ProcessNames[0]))
                {
                    spaceKey = item.ProcessNames[0];
                }
                else if (item.ActiveHwnd != IntPtr.Zero && NativeMethods.IsWindow(item.ActiveHwnd))
                {
                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(item.ActiveHwnd, out pid);
                    string pn = NativeMethods.GetProcessNameSafe(pid);
                    if (!string.IsNullOrEmpty(pn)) spaceKey = pn;
                }

                int curSpace = ShellController.Instance.Config.CurrentSpaceIndex;
                int assignedSpace = ShellController.Instance.GetAppSpaceAssignment(spaceKey);
                stack.Children.Add(CreateDockSeparator());
                stack.Children.Add(CreateDockMenuRow(
                    assignedSpace == curSpace ? "check" : "desktop",
                    "Назначить на: Рабочий стол " + (curSpace + 1).ToString(CultureInfo.InvariantCulture),
                    false,
                    delegate
                    {
                        popup.IsOpen = false;
                        ShellController.Instance.AssignAppToSpace(spaceKey, curSpace);
                    }));
                stack.Children.Add(CreateDockMenuRow(
                    assignedSpace == -1 ? "check" : "spaces",
                    "Назначить на: Все рабочие столы",
                    false,
                    delegate
                    {
                        popup.IsOpen = false;
                        ShellController.Instance.AssignAppToSpace(spaceKey, -1);
                    }));
                if (assignedSpace != -2)
                {
                    stack.Children.Add(CreateDockMenuRow("minus", "Назначить на: Нет (по умолчанию)", false, delegate
                    {
                        popup.IsOpen = false;
                        ShellController.Instance.ClearAppSpaceAssignment(spaceKey);
                    }));
                }
            }

            // Running app controls: Скрыть / Показать & Завершить
            if (!item.IsTrash && !item.IsAppsLauncher && !item.IsWindowSwitcher && !item.IsDesktopFolder && !item.IsDownloadsFolder &&
                (appWindows.Count > 0 || item.ActiveHwnd != IntPtr.Zero))
            {
                bool anyVisible = false;
                for (int i = 0; i < appWindows.Count; i++)
                {
                    if (!appWindows[i].IsMinimized)
                    {
                        anyVisible = true;
                        break;
                    }
                }
                if (appWindows.Count == 0 && item.ActiveHwnd != IntPtr.Zero && NativeMethods.IsWindow(item.ActiveHwnd))
                {
                    anyVisible = !NativeMethods.IsIconic(item.ActiveHwnd);
                }

                stack.Children.Add(CreateDockSeparator());
                if (anyVisible || appWindows.Count == 0)
                {
                    stack.Children.Add(CreateDockMenuRow("eye", "Скрыть", false, delegate
                    {
                        popup.IsOpen = false;
                        if (appWindows.Count > 0)
                        {
                            for (int i = 0; i < appWindows.Count; i++)
                            {
                                IntPtr hwnd = appWindows[i].Hwnd;
                                if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
                                {
                                    NativeMethods.TryMinimizeWindow(hwnd);
                                }
                            }
                        }
                        else
                        {
                            IntPtr h = ShellController.Instance != null ? ShellController.Instance.ResolveDockItemWindow(item) : item.ActiveHwnd;
                            if (h != IntPtr.Zero && NativeMethods.IsWindow(h))
                            {
                                NativeMethods.TryMinimizeWindow(h);
                            }
                        }
                        ScheduleDelayedRescan(250);
                    }));
                }
                else
                {
                    stack.Children.Add(CreateDockMenuRow("eye", "Показать", false, delegate
                    {
                        popup.IsOpen = false;
                        OpenWindowEntry first = appWindows[0];
                        if (first.Hwnd != IntPtr.Zero && NativeMethods.IsWindow(first.Hwnd))
                        {
                            if (ShellController.Instance != null) ShellController.Instance.RevealWindowForActivation(first.Hwnd);
                            NativeMethods.ForceForegroundWindow(first.Hwnd);
                            if (ShellController.Instance != null) ShellController.Instance.NoteWindowActivated(first.Pid, first.Hwnd);
                        }
                    }));
                }

                stack.Children.Add(CreateDockMenuRow("power", "Завершить", true, delegate
                {
                    popup.IsOpen = false;
                    if (appWindows.Count > 0)
                    {
                        for (int i = 0; i < appWindows.Count; i++)
                        {
                            IntPtr hwnd = appWindows[i].Hwnd;
                            if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
                            {
                                NativeMethods.PostMessage(hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                            }
                        }
                    }
                    else
                    {
                        IntPtr h = ShellController.Instance != null ? ShellController.Instance.ResolveDockItemWindow(item) : item.ActiveHwnd;
                        if (h != IntPtr.Zero && NativeMethods.IsWindow(h))
                        {
                            NativeMethods.PostMessage(h, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                        }
                    }
                    ScheduleDelayedRescan(350);
                }));
            }

            stack.Children.Add(CreateDockSeparator());
            stack.Children.Add(CreateDockMenuRow("settings", "Настройки Dock и лаунчера...", false, delegate
            {
                popup.IsOpen = false;
                if (ShellController.Instance != null) ShellController.Instance.ShowLauncherSettings();
            }));

            innerGrid.Children.Add(stack);
            outer.Child = innerGrid;
            popup.Child = outer;
            _dockContextMenuPopup = popup;
            popup.IsOpen = true;
            AnimationHelper.SpringPopIn(outer, menuScale, 0.92, 180, null);
        }

        private FrameworkElement CreateDockMenuHeader(string title, string subtitle)
        {
            StackPanel sp = new StackPanel
            {
                Margin = new Thickness(10, 5, 10, 4)
            };
            sp.Children.Add(new TextBlock
            {
                Text = title ?? "",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (!string.IsNullOrEmpty(subtitle))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = subtitle,
                    FontSize = 11.0,
                    Foreground = _menuMutedTextBrush,
                    Margin = new Thickness(0, 1, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            return sp;
        }

        private FrameworkElement CreateDockSeparator()
        {
            return new Border
            {
                Height = 1,
                Background = _menuSeparatorBrush,
                Margin = new Thickness(8, 4, 8, 4)
            };
        }

        private FrameworkElement CreateDockMenuRow(string sfIconName, string text, bool isDestructive, Action onClick)
        {
            Border row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 6, 10, 6),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };

            StackPanel content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            Brush defaultIconBrush = isDestructive ? _menuDangerIconBrush : _menuIconBrush;
            UIElement iconElem = LiquidGlassTheme.CreateSfIcon(sfIconName, 14.0, defaultIconBrush);
            FrameworkElement iconFe = iconElem as FrameworkElement;
            if (iconFe != null)
            {
                iconFe.Margin = new Thickness(0, 0, 9, 0);
                iconFe.VerticalAlignment = VerticalAlignment.Center;
            }
            content.Children.Add(iconElem);

            TextBlock label = new TextBlock
            {
                Text = text ?? "",
                FontSize = 12.8,
                FontWeight = FontWeights.Medium,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 235.0
            };
            content.Children.Add(label);

            row.Child = content;
            row.MouseEnter += delegate
            {
                row.Background = isDestructive ? _menuDangerHoverBrush : LiquidGlassTheme.AccentBlueBrush;
            };
            row.MouseLeave += delegate
            {
                row.Background = Brushes.Transparent;
            };
            row.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return row;
        }

        private static bool EvaluateBounce(double elapsed, bool fullBounce, out double offsetY, out double squashX, out double squashY)
        {
            if (elapsed < 0.0)
            {
                offsetY = 0.0;
                squashX = 1.0;
                squashY = 1.0;
                return false;
            }

            if (fullBounce)
            {
                if (elapsed >= 1.15)
                {
                    offsetY = 0.0;
                    squashX = 1.0;
                    squashY = 1.0;
                    return false;
                }
                if (elapsed < 0.06)
                {
                    double u = elapsed / 0.06;
                    double s = Math.Sin(Math.PI * u);
                    offsetY = 0.0;
                    squashX = 1.0 + 0.09 * s;
                    squashY = 1.0 - 0.10 * s;
                }
                else if (elapsed < 0.50)
                {
                    double u = (elapsed - 0.06) / 0.44;
                    offsetY = 26.0 * 4.0 * u * (1.0 - u);
                    double velFactor = Math.Abs(1.0 - 2.0 * u);
                    squashX = 1.0 - 0.045 * velFactor;
                    squashY = 1.0 + 0.055 * velFactor;
                }
                else if (elapsed < 0.60)
                {
                    double u = (elapsed - 0.50) / 0.10;
                    double s = Math.Sin(Math.PI * u);
                    offsetY = 0.0;
                    squashX = 1.0 + 0.095 * s;
                    squashY = 1.0 - 0.105 * s;
                }
                else if (elapsed < 0.94)
                {
                    double u = (elapsed - 0.60) / 0.34;
                    offsetY = 11.0 * 4.0 * u * (1.0 - u);
                    double velFactor = Math.Abs(1.0 - 2.0 * u);
                    squashX = 1.0 - 0.025 * velFactor;
                    squashY = 1.0 + 0.030 * velFactor;
                }
                else if (elapsed < 1.04)
                {
                    double u = (elapsed - 0.94) / 0.10;
                    double s = Math.Sin(Math.PI * u);
                    offsetY = 0.0;
                    squashX = 1.0 + 0.040 * s;
                    squashY = 1.0 - 0.045 * s;
                }
                else
                {
                    offsetY = 0.0;
                    squashX = 1.0;
                    squashY = 1.0;
                }
                return true;
            }
            else
            {
                if (elapsed >= 0.68)
                {
                    offsetY = 0.0;
                    squashX = 1.0;
                    squashY = 1.0;
                    return false;
                }
                if (elapsed < 0.05)
                {
                    double u = elapsed / 0.05;
                    double s = Math.Sin(Math.PI * u);
                    offsetY = 0.0;
                    squashX = 1.0 + 0.06 * s;
                    squashY = 1.0 - 0.07 * s;
                }
                else if (elapsed < 0.43)
                {
                    double u = (elapsed - 0.05) / 0.38;
                    offsetY = 14.0 * 4.0 * u * (1.0 - u);
                    double velFactor = Math.Abs(1.0 - 2.0 * u);
                    squashX = 1.0 - 0.030 * velFactor;
                    squashY = 1.0 + 0.035 * velFactor;
                }
                else if (elapsed < 0.52)
                {
                    double u = (elapsed - 0.43) / 0.09;
                    double s = Math.Sin(Math.PI * u);
                    offsetY = 0.0;
                    squashX = 1.0 + 0.050 * s;
                    squashY = 1.0 - 0.055 * s;
                }
                else
                {
                    offsetY = 0.0;
                    squashX = 1.0;
                    squashY = 1.0;
                }
                return true;
            }
        }

        private static void StepPressSpring(DockItemAnimState anim, double dt)
        {
            double stiffness = anim.IsPressed ? 540.0 : 380.0;
            double damping = anim.IsPressed ? 38.0 : 22.0;

            double remaining = Math.Min(dt, 0.05);
            while (remaining > 0.0)
            {
                double h = remaining > 0.008 ? 0.008 : remaining;
                double disp = anim.PressScale - anim.TargetPressScale;
                double accel = (-stiffness * disp) - (damping * anim.PressVelocity);
                anim.PressVelocity += accel * h;
                anim.PressScale += anim.PressVelocity * h;
                remaining -= h;
            }

            if (anim.PressScale < 0.80) anim.PressScale = 0.80;
            else if (anim.PressScale > 1.12) anim.PressScale = 1.12;

            if (!anim.IsPressed &&
                Math.Abs(anim.PressScale - 1.0) < 0.002 &&
                Math.Abs(anim.PressVelocity) < 0.015)
            {
                anim.PressScale = 1.0;
                anim.PressVelocity = 0.0;
            }
        }

        private void OnRenderFrame(object sender, EventArgs e)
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

            if (ShellController.Instance == null || ShellController.Instance.DockItems == null)
            {
                StopRendering();
                return;
            }

            double now = ElapsedSeconds;
            double dt = now - _lastFrameTime;
            if (dt <= 0.0 || dt > 0.1) dt = 0.016;
            _lastFrameTime = now;

            NativeMethods.POINT pt;
            NativeMethods.GetCursorPos(out pt);

            PresentationSource src = PresentationSource.FromVisual(this);
            double dpiX = 1.0;
            double dpiY = 1.0;
            if (src != null && src.CompositionTarget != null)
            {
                dpiX = src.CompositionTarget.TransformToDevice.M11;
                dpiY = src.CompositionTarget.TransformToDevice.M22;
            }

            double cursorScreenX = pt.X / dpiX;
            double cursorScreenY = pt.Y / dpiY;

            double screenW = SystemParameters.PrimaryScreenWidth;
            double screenH = SystemParameters.PrimaryScreenHeight;

            double baseSize = BaseIconSize;
            double maxZoom = MaxIconZoom;

            double unmagnifiedRowWidth = 0.0;
            List<DockAppItem> items = ShellController.Instance.DockItems;
            for (int i = 0; i < items.Count; i++)
            {
                unmagnifiedRowWidth += items[i].IsSeparator ? 15.0 : (baseSize + ItemMarginX * 2.0);
            }
            double rowStartLeft = (screenW - unmagnifiedRowWidth) / 2.0;

            bool cursorWithinHorizontalBounds = (cursorScreenX >= rowStartLeft - 45.0) &&
                                                (cursorScreenX <= rowStartLeft + unmagnifiedRowWidth + 45.0);

            bool screenshotUi = ShellController.IsScreenshotUiActive();
            if (screenshotUi || NativeMethods.IsCursorHidden())
            {
                // The snipping overlay or cursor-hidden game must stay clean: no reveal, slide away.
                _dockRevealedByMouse = false;
            }
            else if (!_fullscreenHidden)
            {
                if (cursorScreenY < screenH - 120.0 || !cursorWithinHorizontalBounds)
                {
                    _dockRevealedByMouse = false;
                }
            }

            bool popupOpen = (_dockContextMenuPopup != null && _dockContextMenuPopup.IsOpen);
            bool anyPressed = false;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].IsSeparator) continue;
                DockItemAnimState pressAnim;
                if (_animStates.TryGetValue(items[i], out pressAnim) && pressAnim.IsPressed)
                {
                    anyPressed = true;
                    break;
                }
            }

            if (screenshotUi ||
                (!_fullscreenHidden && ShellController.Instance.DockAutoHide && _activeWindowIsMaximized && !_dockRevealedByMouse && !popupOpen && !anyPressed))
            {
                _targetSlideY = baseSize + 38.0;
            }
            else
            {
                _targetSlideY = 0.0;
            }

            double slideLerp = 1.0 - Math.Exp(-16.0 * dt);
            _currentSlideY += (_targetSlideY - _currentSlideY) * slideLerp;
            _dockSlideTransform.Y = _currentSlideY;

            bool dockActiveHover = !screenshotUi &&
                                   (_currentSlideY < 35.0) &&
                                   cursorWithinHorizontalBounds &&
                                   (cursorScreenY >= screenH - (baseSize + 48.0)) &&
                                   (cursorScreenY <= screenH);

            DockAppItem hoveredClosest = null;
            double closestDist = 9999.0;

            double zoomRadius = Math.Max(130.0, baseSize * 2.65);
            double totalShelfWidth = 24.0;
            double sizeLerp = 1.0 - Math.Exp(-24.0 * dt);
            double curBaseX = rowStartLeft;
            bool anyBounceActive = false;

            for (int i = 0; i < items.Count; i++)
            {
                DockAppItem item = items[i];
                if (item.IsSeparator)
                {
                    curBaseX += 15.0;
                    totalShelfWidth += 15.0;
                    continue;
                }

                DockItemAnimState anim = GetOrCreateAnimState(item);
                if (item.BounceStartTime != anim.LastSeenBounceStart)
                {
                    anim.LastSeenBounceStart = item.BounceStartTime;
                }

                double slotWidth = baseSize + ItemMarginX * 2.0;
                double baseCenterX = curBaseX + (slotWidth / 2.0);
                curBaseX += slotWidth;

                double dx = Math.Abs(cursorScreenX - baseCenterX);

                if (dockActiveHover && dx < zoomRadius)
                {
                    double norm = dx / zoomRadius;
                    double wave = (1.0 + Math.Cos(Math.PI * norm)) * 0.5;
                    wave = wave * wave;
                    item.TargetSize = baseSize + maxZoom * wave;
                    item.TargetLift = 10.0 * wave;

                    if (dx < closestDist && dx < Math.Max(32.0, slotWidth * 0.55))
                    {
                        closestDist = dx;
                        hoveredClosest = item;
                    }
                }
                else
                {
                    item.TargetSize = baseSize;
                    item.TargetLift = 0.0;
                }

                double bounceOffset;
                double squashX;
                double squashY;
                double bounceElapsed = now - item.BounceStartTime;
                if (EvaluateBounce(bounceElapsed, anim.LaunchFullBounce, out bounceOffset, out squashX, out squashY))
                {
                    anyBounceActive = true;
                }

                StepPressSpring(anim, dt);

                item.CurrentSize += (item.TargetSize - item.CurrentSize) * sizeLerp;
                if (!dockActiveHover && Math.Abs(item.CurrentSize - baseSize) < 0.08)
                {
                    item.CurrentSize = baseSize;
                }

                anim.HoverLift += (item.TargetLift - anim.HoverLift) * sizeLerp;
                if (!dockActiveHover && Math.Abs(anim.HoverLift) < 0.08)
                {
                    anim.HoverLift = 0.0;
                }

                item.CurrentLift = anim.HoverLift + bounceOffset;

                if (item.IconWrapper != null)
                {
                    item.IconWrapper.Width = item.CurrentSize;
                    item.IconWrapper.Height = item.CurrentSize;
                }
                if (item.IconScaleTransform != null)
                {
                    item.IconScaleTransform.ScaleX = anim.PressScale * squashX;
                    item.IconScaleTransform.ScaleY = anim.PressScale * squashY;
                }
                if (item.IconTranslateTransform != null)
                {
                    item.IconTranslateTransform.Y = -item.CurrentLift;
                }

                totalShelfWidth += item.CurrentSize + (ItemMarginX * 2.0);
            }

            double shelfW = Math.Max(200.0, totalShelfWidth);
            double shelfH = baseSize + 14;
            if (double.IsNaN(_glassShelf.Width) || Math.Abs(_glassShelf.Width - shelfW) > 0.35)
            {
                _glassShelf.Width = shelfW;
                if (_glassShelfShadow != null) _glassShelfShadow.Width = shelfW;
            }
            if (_glassShelf.Height != shelfH)
            {
                _glassShelf.Height = shelfH;
                if (_glassShelfShadow != null) _glassShelfShadow.Height = shelfH;
            }

            // Smoothly gliding & fading tooltip bubble with downward pointer
            if (hoveredClosest != null && hoveredClosest.RootContainer != null && dockActiveHover && !popupOpen)
            {
                if (_tooltipContainer.Visibility != Visibility.Visible)
                {
                    _tooltipContainer.Visibility = Visibility.Visible;
                }
                if (_tooltipPill != null && _tooltipPill.Visibility != Visibility.Visible)
                {
                    _tooltipPill.Visibility = Visibility.Visible;
                }

                string tipTitle = hoveredClosest.Name ?? "";
                if (!string.Equals(_lastTooltipText, tipTitle, StringComparison.Ordinal))
                {
                    _lastTooltipText = tipTitle;
                    _tooltipText.Text = tipTitle;
                    _tooltipContainer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    _tooltipContainer.UpdateLayout();
                }
                else if (_tooltipContainer.DesiredSize.Width <= 0)
                {
                    _tooltipContainer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                }

                double tipW = _tooltipContainer.ActualWidth > 0 ? _tooltipContainer.ActualWidth : _tooltipContainer.DesiredSize.Width;
                double iconW = hoveredClosest.RootContainer.ActualWidth > 0 ? hoveredClosest.RootContainer.ActualWidth : hoveredClosest.CurrentSize;
                Point centerPt = hoveredClosest.RootContainer.TranslatePoint(new Point(iconW / 2.0, 0), _outerRoot);

                double desiredLeft = centerPt.X - (tipW / 2.0);
                double winW = ActualWidth > 0 ? ActualWidth : Width;
                double maxLeft = Math.Max(8.0, winW - tipW - 8.0);
                double clampedLeft = desiredLeft;
                if (clampedLeft < 8.0) clampedLeft = 8.0;
                else if (clampedLeft > maxLeft) clampedLeft = maxLeft;

                double pillBottom = 14.0 + hoveredClosest.CurrentSize + hoveredClosest.CurrentLift + 6.0;
                double targetY = -pillBottom;

                if (!_tooltipHasPos || _tooltipOpacity < 0.02)
                {
                    _tooltipCurrentX = clampedLeft;
                    _tooltipCurrentY = targetY + 5.0;
                    _tooltipHasPos = true;
                }
                else
                {
                    double tipLerp = 1.0 - Math.Exp(-24.0 * dt);
                    _tooltipCurrentX += (clampedLeft - _tooltipCurrentX) * tipLerp;
                    _tooltipCurrentY += (targetY - _tooltipCurrentY) * tipLerp;
                }

                double fadeInLerp = 1.0 - Math.Exp(-24.0 * dt);
                _tooltipOpacity += (1.0 - _tooltipOpacity) * fadeInLerp;
                if (_tooltipOpacity > 0.995) _tooltipOpacity = 1.0;

                _tooltipContainer.Opacity = _tooltipOpacity;
                _tooltipTransform.X = _tooltipCurrentX;
                _tooltipTransform.Y = _tooltipCurrentY;

                // Keep pointer aimed at the hovered icon when bubble is clamped near screen edge
                double pointerShift = desiredLeft - clampedLeft;
                double maxPointerShift = Math.Max(0.0, (tipW / 2.0) - 14.0);
                if (pointerShift < -maxPointerShift) pointerShift = -maxPointerShift;
                else if (pointerShift > maxPointerShift) pointerShift = maxPointerShift;
                _tooltipPointerTransform.X = pointerShift;
            }
            else if (_tooltipOpacity > 0.0)
            {
                double fadeOutLerp = 1.0 - Math.Exp(-20.0 * dt);
                _tooltipOpacity += (0.0 - _tooltipOpacity) * fadeOutLerp;
                _tooltipCurrentY += 4.0 * fadeOutLerp;
                _tooltipTransform.Y = _tooltipCurrentY;

                if (_tooltipOpacity <= 0.01)
                {
                    HideTooltipImmediately();
                }
                else
                {
                    _tooltipContainer.Opacity = _tooltipOpacity;
                }
            }

            // Idle check: if mouse is outside dock and all springs/bounces/tooltips settled, STOP rendering loop for 0% idle CPU
            bool anyActive = dockActiveHover || (Math.Abs(_currentSlideY - _targetSlideY) > 0.4);
            bool anyItemMoving = anyBounceActive || (_tooltipOpacity > 0.01);
            if (!anyItemMoving)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    DockAppItem it = items[i];
                    if (it.IsSeparator) continue;
                    DockItemAnimState anim = GetOrCreateAnimState(it);
                    if (Math.Abs(it.CurrentSize - baseSize) > 0.15 ||
                        Math.Abs(it.CurrentLift) > 0.15 ||
                        Math.Abs(anim.HoverLift) > 0.10 ||
                        anim.IsPressed ||
                        Math.Abs(anim.PressScale - 1.0) > 0.002 ||
                        Math.Abs(anim.PressVelocity) > 0.015)
                    {
                        anyItemMoving = true;
                        break;
                    }
                }
            }

            if (!anyActive && !anyItemMoving && !popupOpen)
            {
                _currentSlideY = _targetSlideY;
                _dockSlideTransform.Y = _currentSlideY;
                double idleShelfW = Math.Max(200.0, unmagnifiedRowWidth + 24.0);
                if (double.IsNaN(_glassShelf.Width) || Math.Abs(_glassShelf.Width - idleShelfW) > 0.5)
                {
                    _glassShelf.Width = idleShelfW;
                    if (_glassShelfShadow != null) _glassShelfShadow.Width = idleShelfW;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    DockAppItem it = items[i];
                    it.CurrentSize = baseSize;
                    it.CurrentLift = 0.0;
                    if (it.IsSeparator) continue;

                    DockItemAnimState anim = GetOrCreateAnimState(it);
                    anim.HoverLift = 0.0;
                    anim.PressScale = 1.0;
                    anim.TargetPressScale = 1.0;
                    anim.PressVelocity = 0.0;
                    anim.IsPressed = false;

                    if (it.IconWrapper != null)
                    {
                        it.IconWrapper.Width = baseSize;
                        it.IconWrapper.Height = baseSize;
                    }
                    if (it.IconScaleTransform != null)
                    {
                        it.IconScaleTransform.ScaleX = 1.0;
                        it.IconScaleTransform.ScaleY = 1.0;
                    }
                    if (it.IconTranslateTransform != null)
                    {
                        it.IconTranslateTransform.Y = 0.0;
                    }
                }
                HideTooltipImmediately();
                StopRendering();
            }
        }

        private void OnScanRunningWindows(object sender, EventArgs e)
        {
            try
            {
                if (ShellController.Instance == null) return;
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

                bool darkNow = LiquidGlassTheme.IsDarkMode;
                if (darkNow != _lastDarkMode)
                {
                    _lastDarkMode = darkNow;
                    ApplyDockThemeVisuals();
                }

                _scanCount++;
                if (_scanCount == 1 || (_scanCount % 2) == 0)
                {
                    ShellController.Instance.RefreshTrashIcon();
                }

                double now = ElapsedSeconds;
                Dictionary<string, IntPtr> procWindows = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, uint> procPids = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> procTitles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, int> procScores = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                IntPtr explorerFolderHwnd = IntPtr.Zero;
                uint selfPid = _selfPid;

                IntPtr fg = NativeMethods.GetForegroundWindow();
                bool fgMaximized = false;
                if (fg != IntPtr.Zero)
                {
                    StringBuilder fgCls = new StringBuilder(128);
                    NativeMethods.GetClassName(fg, fgCls, fgCls.Capacity);
                    string c = fgCls.ToString();
                    uint fgPid = 0;
                    NativeMethods.GetWindowThreadProcessId(fg, out fgPid);

                    if (c == "Progman" || c == "WorkerW")
                    {
                        fgMaximized = false;
                    }
                    else
                    {
                        bool unusable = (c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") ||
                                        (fgPid != 0 && (fgPid == selfPid || ShellController.IsShellOverlayProcess(fgPid)));

                        // Keep the previous verdict for shell surfaces (Start, Search, the snipping
                        // overlay): otherwise the dock pops up over a maximized window and vanishes
                        // again as soon as the overlay closes.
                        fgMaximized = unusable ? _activeWindowIsMaximized
                            : (NativeMethods.IsOnPrimaryMonitor(fg) &&
                               (NativeMethods.IsZoomed(fg) || NativeMethods.CoversMonitorWorkArea(fg) || NativeMethods.CoversWholeMonitor(fg)));
                    }
                }
                if (fgMaximized != _activeWindowIsMaximized)
                {
                    _activeWindowIsMaximized = fgMaximized;
                    // The slide animation only runs while a render frame is scheduled. Without
                    // this the dock stayed on screen after a window became maximised while the
                    // pointer was elsewhere (no mouse move, no hover poll change).
                    if (!IsBlockedByFullscreen() && IsVisible)
                    {
                        EnsureRenderingActive();
                    }
                }

                NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    bool hiddenBySpaces = ShellController.Instance != null && ShellController.Instance.IsWindowHiddenBySpaces(hWnd);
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
                    // Same rule as Alt+Tab: tool/noactivate/owned windows stay hidden unless they really
                    // fill the monitor (games, borderless video players).
                    if ((toolWindow || noActivate || ownedWindow) && !coversMon) return true;

                    if (!NativeMethods.IsIconic(hWnd) && !coversMon)
                    {
                        NativeMethods.RECT wrc;
                        if (NativeMethods.GetWindowRect(hWnd, out wrc))
                        {
                            if (wrc.Right - wrc.Left < 40 || wrc.Bottom - wrc.Top < 40) return true;
                        }
                    }

                    string rawTitle = NativeMethods.GetWindowTextSafe(hWnd);

                    StringBuilder sbClass = new StringBuilder(128);
                    NativeMethods.GetClassName(hWnd, sbClass, sbClass.Capacity);
                    string cls = sbClass.ToString();
                    if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" ||
                        cls == "Windows.UI.Core.CoreWindow" || cls == "CEF-OSC-WIDGET")
                        return true;

                    if (ShellController.IsIgnoredChromiumHelperWindow(cls, rawTitle, coversMon))
                        return true;

                    if (cls == "CabinetWClass" || cls == "ExploreWClass")
                    {
                        if (explorerFolderHwnd == IntPtr.Zero)
                            explorerFolderHwnd = hWnd;
                        return true;
                    }

                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                    if (pid == selfPid) return true;
                    pid = ShellController.ResolveHostedAppPid(hWnd, pid, cls);
                    if (pid == selfPid) return true;

                    string pn = GetFastProcessName(pid, now);
                    if (string.IsNullOrEmpty(pn)) return true;
                    string winTitle = string.IsNullOrEmpty(rawTitle) ? pn : rawTitle;

                    if (string.Equals(pn, "seelen-ui", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "TextInputHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "SearchHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "ShellExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                    int score = (string.IsNullOrEmpty(rawTitle) ? 4 : 0) +
                                (hiddenBySpaces ? 2 : 0) +
                                (NativeMethods.IsIconic(hWnd) ? 1 : 0);
                    int prevScore;
                    if (!procWindows.ContainsKey(pn) || (procScores.TryGetValue(pn, out prevScore) && score < prevScore))
                    {
                        procWindows[pn] = hWnd;
                        procPids[pn] = pid;
                        procTitles[pn] = winTitle;
                        procScores[pn] = score;
                    }
                    return true;
                }, IntPtr.Zero);

                HashSet<string> claimedProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                List<DockAppItem> items = ShellController.Instance.DockItems;

                for (int i = 0; i < items.Count; i++)
                {
                    DockAppItem item = items[i];
                    if (item.IsSeparator || item.IsDynamic) continue;
                    if (item.IsTrash)
                    {
                        if (item.IconImage != null && !string.IsNullOrEmpty(item.IconFile))
                        {
                            BitmapImage expected = ShellController.Instance.GetIcon(item.IconFile);
                            if (expected != null && !object.ReferenceEquals(item.IconImage.Source, expected))
                            {
                                item.IconImage.Source = expected;
                            }
                        }
                        continue;
                    }
                    if (item.IsExplorer)
                    {
                        item.ActiveHwnd = explorerFolderHwnd;
                        item.IsRunning = (explorerFolderHwnd != IntPtr.Zero);
                        if (item.RunningDot != null)
                        {
                            item.RunningDot.Visibility = item.IsRunning ? Visibility.Visible : Visibility.Hidden;
                        }
                        claimedProcs.Add("explorer");
                        continue;
                    }

                    IntPtr matchedHwnd = IntPtr.Zero;
                    if (item.ProcessNames != null)
                    {
                        foreach (string pn in item.ProcessNames)
                        {
                            claimedProcs.Add(pn);
                            if (matchedHwnd == IntPtr.Zero && procWindows.TryGetValue(pn, out matchedHwnd))
                            {
                            }
                        }
                    }
                    item.ActiveHwnd = matchedHwnd;
                    item.IsRunning = (matchedHwnd != IntPtr.Zero);
                    if (item.RunningDot != null)
                    {
                        item.RunningDot.Visibility = item.IsRunning ? Visibility.Visible : Visibility.Hidden;
                    }
                }

                for (int i = items.Count - 1; i >= 0; i--)
                {
                    DockAppItem dyn = items[i];
                    if (!dyn.IsDynamic) continue;
                    string dynProc = dyn.ProcessNames[0];
                    IntPtr latestHwnd;
                    if (procWindows.TryGetValue(dynProc, out latestHwnd))
                    {
                        dyn.ActiveHwnd = latestHwnd;
                        claimedProcs.Add(dynProc);
                    }
                    else
                    {
                        _animStates.Remove(dyn);
                        _itemsPanel.Children.Remove(dyn.RootContainer);
                        items.RemoveAt(i);
                    }
                }

                int sepIndex = -1;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].IsSeparator)
                    {
                        sepIndex = i;
                        break;
                    }
                }
                if (sepIndex < 0) sepIndex = items.Count;

                foreach (KeyValuePair<string, IntPtr> kv in procWindows)
                {
                    string pn = kv.Key;
                    if (claimedProcs.Contains(pn)) continue;
                    if (items.Count >= 20) break;

                    uint pid = procPids[pn];
                    DockAppItem dynItem = new DockAppItem
                    {
                        Id = "dyn_" + pn,
                        Name = pn,
                        IconFile = ShellController.MapProcessToKnownIcon(pn) ?? "finder.png",
                        CustomImageSource = ShellController.Instance.ResolveDynamicIcon(pn, pid),
                        LaunchCommand = pn,
                        LaunchArgs = "",
                        ProcessNames = new string[] { pn },
                        IsPinned = false,
                        IsDynamic = true,
                        IsRunning = true,
                        ActiveHwnd = kv.Value
                    };

                    FrameworkElement elem = CreateDockItemElement(dynItem);
                    items.Insert(sepIndex, dynItem);
                    _itemsPanel.Children.Insert(sepIndex, elem);
                    sepIndex++;
                }
            }
            catch { }
        }
    }

    // =========================================================================
    // 3. DESKTOP WIDGETS LAYER (Настольные виджеты рабочего стола)
    // =========================================================================
}
