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
        private TextBlock _activeAppText;
        private TextBlock _clockText;
        private Border _barBorder;
        private Border _topSheen;
        private WpfPath _sysLogoPath;
        private Border _sysMemBtn;
        private Border _langBadge;
        private Border _bgTasksIconHost;
        private Border _searchIconHost;
        private Canvas _ccIconCanvas;
        private Border _batteryBody;
        private Border _batteryCap;
        private TextBlock _focusText;
        private int _lastBackdropState = -1; // -1 unset, 0..3 packed (frosted<<1 | dark)
        private bool _currentUseDarkFg = false;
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
        private Border _batteryBtn;
        private Border _batteryFill;
        private TextBlock _batteryText;
        private TextBlock _batteryBolt;
        private int _powerPollCounter = 0;
        private bool _lowBatteryNotified = false;
        private StackPanel _appMenusStack;
        private IntPtr _lastGlobalMenuHwnd = IntPtr.Zero;
        private bool _showingGlobalAppMenu = false;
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

        private static readonly Brush _barBottomRimBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(46, 255, 255, 255));
        private static readonly Brush _barBottomRimLightBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(30, 0, 0, 0));
        private static readonly Brush _barTopSheenBrush = LiquidGlassTheme.CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(24, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));
        private static readonly Brush _barTopSheenLightBrush = LiquidGlassTheme.CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(62, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0));
        private static readonly Brush _barFrostedDarkTint = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(48, 22, 24, 32));
        private static readonly Brush _barFrostedLightTint = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(72, 245, 247, 252));
        private static readonly Brush _barDesktopDarkScrim = LiquidGlassTheme.CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(52, 0, 0, 0), 0.0),
            new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0));
        private static readonly Brush _barDesktopLightScrim = LiquidGlassTheme.CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(118, 244, 246, 252), 0.0),
            new GradientStop(Color.FromArgb(48, 244, 246, 252), 1.0));
        private static readonly Brush _barHoverBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(46, 255, 255, 255));
        private static readonly Brush _barHoverLightBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(26, 0, 0, 0));
        private static readonly Brush _barActivePillBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(68, 255, 255, 255));
        private static readonly Brush _barActivePillLightBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(42, 0, 0, 0));
        private static readonly Brush _statusPillBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(30, 255, 255, 255));
        private static readonly Brush _statusPillLightBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(20, 0, 0, 0));
        private static readonly Brush _statusPillHoverBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(56, 255, 255, 255));
        private static readonly Brush _statusPillHoverLightBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(36, 0, 0, 0));
        private static readonly Brush _statusPillBorderBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(44, 255, 255, 255));
        private static readonly Brush _statusPillBorderLightBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(28, 0, 0, 0));
        private static readonly Brush _barTextSoftBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(242, 255, 255, 255));
        private static readonly Brush _barTextDarkPrimaryBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(24, 26, 32));
        private static readonly Brush _barTextDarkSoftBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(215, 24, 26, 32));
        private static readonly Brush _barTextSecondaryBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(222, 245, 245, 247));
        private static readonly Brush _barTextDarkSecondaryBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(190, 24, 26, 32));
        private static readonly Brush _langBorderBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(145, 255, 255, 255));
        private static readonly Brush _langBorderLightBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(128, 24, 26, 32));
        private static readonly Brush _dimmedWhiteBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(120, 255, 255, 255));
        private static readonly Brush _dimmedDarkBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(110, 24, 26, 32));
        private static readonly Brush _menuShortcutHoverBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(228, 255, 255, 255));
        private static readonly DropShadowEffect _barTextDesktopShadow = LiquidGlassTheme.CreateSoftShadow(6.0, 1.0, 0.42);
        private static readonly Brush _focusPillBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(95, 118, 92, 238));
        private static readonly Brush _focusPillHoverBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(140, 130, 108, 250));
        private static readonly Brush _focusPillBorderBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(135, 180, 162, 255));
        private static readonly Geometry _appleLogoGeom = FreezeGeometry(Geometry.Parse("M 11.1,5.2 C 10.4,5.2 9.4,5.8 8.9,5.8 C 8.4,5.8 7.5,5.2 6.6,5.2 C 5.1,5.2 3.5,6.4 3.5,8.9 C 3.5,11.6 5.6,14.8 7.0,14.8 C 7.7,14.8 8.1,14.3 9.0,14.3 C 9.9,14.3 10.2,14.8 11.0,14.8 C 12.4,14.8 13.7,12.5 14.1,11.3 C 12.3,10.5 12.0,7.7 13.9,6.6 C 13.2,5.6 12.1,5.2 11.1,5.2 Z M 10.6,2.2 C 9.6,2.3 8.5,3.2 8.7,4.6 C 9.8,4.7 10.9,3.8 10.6,2.2 Z"));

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
            ReloadHotkeys();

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

            _barBorder = new Border();
            _barBorder.Background = _barFrostedDarkTint;
            _barBorder.BorderBrush = _barBottomRimBrush;
            _barBorder.BorderThickness = new Thickness(0, 0, 0, 1);

            Grid barShell = new Grid();
            _topSheen = new Border
            {
                Height = 10,
                VerticalAlignment = VerticalAlignment.Top,
                Background = _barTopSheenBrush,
                IsHitTestVisible = false
            };
            barShell.Children.Add(_topSheen);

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
            sysMenuBtn.ToolTip = "Системное меню";
            leftStack.Children.Add(sysMenuBtn);

            _activeAppText = new TextBlock();
            _activeAppText.Text = "Рабочий стол";
            _activeAppText.FontWeight = FontWeights.Bold;
            _activeAppText.FontSize = 13;
            _activeAppText.Foreground = Brushes.White;
            _activeAppText.VerticalAlignment = VerticalAlignment.Center;
            Border appBtn = CreateLeftMenuButton(_activeAppText, BuildActiveAppMenuItems);
            leftStack.Children.Add(appBtn);

            _appMenusStack = new StackPanel();
            _appMenusStack.Orientation = Orientation.Horizontal;
            _appMenusStack.VerticalAlignment = VerticalAlignment.Center;
            RebuildStaticAppMenus();
            leftStack.Children.Add(_appMenusStack);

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
            _nowPlayingBtn.MouseEnter += delegate { _nowPlayingBtn.Background = _currentUseDarkFg ? _statusPillHoverLightBrush : _statusPillHoverBrush; };
            _nowPlayingBtn.MouseLeave += delegate { _nowPlayingBtn.Background = _currentUseDarkFg ? _statusPillLightBrush : _statusPillBrush; };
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
            _sysMemBtn = CreateBarButton(_cpuMemText, delegate(object s, MouseButtonEventArgs e)
            {
                ShellController.RunProcess("taskmgr.exe", "");
            });
            _sysMemBtn.ToolTip = "Открыть Диспетчер задач";
            bool showMem = ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.ShowTopBarMemory;
            _sysMemBtn.Visibility = showMem ? Visibility.Visible : Visibility.Collapsed;
            rightStack.Children.Add(_sysMemBtn);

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
            _spaceBtn.MouseEnter += delegate { _spaceBtn.Background = _currentUseDarkFg ? _statusPillHoverLightBrush : _statusPillHoverBrush; };
            _spaceBtn.MouseLeave += delegate { _spaceBtn.Background = _currentUseDarkFg ? _statusPillLightBrush : _statusPillBrush; };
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

            _langBadge = new Border();
            _langBadge.BorderBrush = _langBorderBrush;
            _langBadge.BorderThickness = new Thickness(1);
            _langBadge.CornerRadius = new CornerRadius(3.5);
            _langBadge.Padding = new Thickness(4, 0.5, 4, 0.5);
            _langBadge.VerticalAlignment = VerticalAlignment.Center;
            _langText = new TextBlock();
            _langText.Text = "RU";
            _langText.FontSize = 10.5;
            _langText.FontWeight = FontWeights.Bold;
            _langText.Foreground = Brushes.White;
            _langBadge.Child = _langText;

            Border langBtn = CreateBarButton(_langBadge, delegate(object s, MouseButtonEventArgs e)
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

            _bgTasksIconHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Child = LiquidGlassTheme.CreateSfIcon("chevron-up", 14.0, Brushes.White)
            };
            Border bgTasksBtn = CreateBarButton(_bgTasksIconHost,
                delegate(object s, MouseButtonEventArgs e)
                {
                    if (ShellController.Instance != null) ShellController.Instance.ToggleBackgroundTasks();
                });
            bgTasksBtn.ToolTip = "Фоновые задачи и трей";
            rightStack.Children.Add(bgTasksBtn);

            _searchIconHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Child = LiquidGlassTheme.CreateSfIcon("search", 14.0, Brushes.White)
            };
            Border searchBtn = CreateBarButton(_searchIconHost,
                delegate(object s, MouseButtonEventArgs e)
                {
                    if (ShellController.Instance != null) ShellController.Instance.ToggleSpotlight();
                });
            searchBtn.ToolTip = "Поиск";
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
            _focusText = new TextBlock
            {
                Text = "Фокус",
                FontSize = 11.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            focusInner.Children.Add(_focusText);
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

            _batteryText = new TextBlock
            {
                Text = "100%",
                FontSize = 11.0,
                FontWeight = FontWeights.Medium,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid batteryGlyph = new Grid { Width = 22, Height = 11, VerticalAlignment = VerticalAlignment.Center };
            _batteryBody = new Border
            {
                Width = 20,
                Height = 11,
                CornerRadius = new CornerRadius(2.5),
                BorderBrush = _langBorderBrush,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(1.2)
            };
            _batteryFill = new Border
            {
                CornerRadius = new CornerRadius(1.2),
                Background = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 14
            };
            _batteryBody.Child = _batteryFill;
            batteryGlyph.Children.Add(_batteryBody);
            _batteryCap = new Border
            {
                Width = 1.6,
                Height = 4.5,
                CornerRadius = new CornerRadius(0, 1, 1, 0),
                Background = _langBorderBrush,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            batteryGlyph.Children.Add(_batteryCap);
            _batteryBolt = new TextBlock
            {
                Text = "\u26A1",
                FontSize = 8.0,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(-2, -1, 0, 0)
            };
            batteryGlyph.Children.Add(_batteryBolt);

            StackPanel batteryInner = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            batteryInner.Children.Add(_batteryText);
            batteryInner.Children.Add(batteryGlyph);
            _batteryBtn = CreateBarButton(batteryInner, delegate(object s, MouseButtonEventArgs e)
            {
                ShellController.RunProcess("explorer.exe", "ms-settings:batterysaver");
            });
            _batteryBtn.Visibility = Visibility.Collapsed;
            UpdateBatteryIndicator();
            rightStack.Children.Add(_batteryBtn);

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
            _barBorder.Child = barShell;
            Content = _barBorder;

            UpdateSpaceIndicator();
            UpdateNowPlayingPill();
            UpdateFocusIndicator();
            ApplyThemeVisuals();
        }

        private UIElement CreateAppleLogoPath()
        {
            _sysLogoPath = new WpfPath();
            _sysLogoPath.Data = _appleLogoGeom;
            _sysLogoPath.Fill = Brushes.White;
            _sysLogoPath.Stretch = Stretch.Uniform;
            _sysLogoPath.Width = 13;
            _sysLogoPath.Height = 15;
            _sysLogoPath.VerticalAlignment = VerticalAlignment.Center;
            return _sysLogoPath;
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
            _ccIconCanvas = c;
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
            tb.Foreground = _currentUseDarkFg ? _barTextDarkSoftBrush : _barTextSoftBrush;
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
                    b.Background = _currentUseDarkFg ? _barActivePillLightBrush : _barActivePillBrush;
                }
                else
                {
                    b.Background = _currentUseDarkFg ? _barHoverLightBrush : _barHoverBrush;
                }
            };
            b.MouseLeave += delegate(object s, MouseEventArgs e)
            {
                if (ReferenceEquals(_activeMenuButton, b) && _activeMenuPopup != null && _activeMenuPopup.IsOpen)
                {
                    b.Background = _currentUseDarkFg ? _barActivePillLightBrush : _barActivePillBrush;
                }
                else
                {
                    b.Background = Brushes.Transparent;
                }
            };
            b.MouseLeftButtonDown += onClick;
            return b;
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
                string c = NativeMethods.GetClassNameSafe(h);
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
            Brush primaryFg = _currentUseDarkFg ? _barTextDarkPrimaryBrush : Brushes.White;
            Brush dimmedFg = _currentUseDarkFg ? _dimmedDarkBrush : _dimmedWhiteBrush;
            if (info.Kind != _lastNetworkKind || (_networkIconHost != null && _networkIconHost.Child == null))
            {
                _lastNetworkKind = info.Kind;
                if (_networkIconHost != null)
                {
                    if (info.Kind == NetworkKind.Ethernet)
                    {
                        _networkIconHost.Child = LiquidGlassTheme.CreateSfIcon("ethernet", 15.0, primaryFg);
                    }
                    else if (info.Kind == NetworkKind.WiFi)
                    {
                        _networkIconHost.Child = LiquidGlassTheme.CreateSfIcon("wifi", 15.0, primaryFg);
                    }
                    else
                    {
                        _networkIconHost.Child = LiquidGlassTheme.CreateSfIcon("wifi", 15.0, dimmedFg);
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

                Brush primaryFg = _currentUseDarkFg ? _barTextDarkPrimaryBrush : Brushes.White;
                Brush dimmedFg = _currentUseDarkFg ? _dimmedDarkBrush : _dimmedWhiteBrush;
                if (!string.Equals(iconState, _lastSoundIconState, StringComparison.Ordinal) || _soundIconHost.Child == null)
                {
                    _lastSoundIconState = iconState;
                    _soundIconHost.Child = LiquidGlassTheme.CreateSfIcon(iconState, 15.0, (iconState == "volume-mute") ? dimmedFg : primaryFg);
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

        private bool IsForegroundTouchingTopBar()
        {
            try
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero || NativeMethods.IsDesktopWindow(fg)) return false;
                uint pid;
                NativeMethods.GetWindowThreadProcessId(fg, out pid);
                if (pid == _selfPid && _selfPid != 0) return false;
                string cls = NativeMethods.GetClassNameSafe(fg);
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" || cls == "CEF-OSC-WIDGET")
                {
                    return false;
                }
                if (NativeMethods.IsZoomed(fg)) return true;
                NativeMethods.RECT rc;
                if (NativeMethods.GetWindowRect(fg, out rc))
                {
                    return rc.Top <= 42 && (rc.Right - rc.Left) > 300 && (rc.Bottom - rc.Top) > 200;
                }
            }
            catch { }
            return false;
        }

        private void UpdateTopBarBackdrop(bool force)
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            bool transparentPref = (ShellController.Instance == null || ShellController.Instance.Config == null)
                ? true
                : ShellController.Instance.Config.TransparentDesktopTopBar;
            bool frosted = !transparentPref || HasOpenMenu || IsForegroundTouchingTopBar();
            int stateKey = (frosted ? 2 : 0) | (dark ? 1 : 0);

            if (!force && stateKey == _lastBackdropState) return;
            _lastBackdropState = stateKey;

            bool useDarkFg = !dark;
            _currentUseDarkFg = useDarkFg;

            if (_barBorder != null)
            {
                if (frosted)
                {
                    NativeMethods.EnableAcrylicBlur(this, dark ? 0xB81C1E26u : 0xCCEFF1F5u);
                    _barBorder.Background = dark ? _barFrostedDarkTint : _barFrostedLightTint;
                    _barBorder.BorderBrush = dark ? _barBottomRimBrush : _barBottomRimLightBrush;
                    _barBorder.BorderThickness = new Thickness(0, 0, 0, 1);
                }
                else
                {
                    NativeMethods.DisableBlur(this);
                    _barBorder.Background = dark ? _barDesktopDarkScrim : _barDesktopLightScrim;
                    _barBorder.BorderBrush = Brushes.Transparent;
                    _barBorder.BorderThickness = new Thickness(0);
                }
            }

            if (_topSheen != null)
            {
                _topSheen.Background = dark ? _barTopSheenBrush : _barTopSheenLightBrush;
                _topSheen.Visibility = frosted ? Visibility.Visible : Visibility.Collapsed;
            }

            Brush primaryFg = useDarkFg ? _barTextDarkPrimaryBrush : Brushes.White;
            Brush softFg = useDarkFg ? _barTextDarkSoftBrush : _barTextSoftBrush;
            Brush secFg = useDarkFg ? _barTextDarkSecondaryBrush : _barTextSecondaryBrush;
            Brush borderFg = useDarkFg ? _langBorderLightBrush : _langBorderBrush;
            Effect textShadow = (!frosted && dark) ? _barTextDesktopShadow : null;

            if (_sysLogoPath != null)
            {
                _sysLogoPath.Fill = primaryFg;
                _sysLogoPath.Effect = textShadow;
            }
            if (_activeAppText != null)
            {
                _activeAppText.Foreground = primaryFg;
                _activeAppText.Effect = textShadow;
            }
            if (_clockText != null)
            {
                _clockText.Foreground = primaryFg;
                _clockText.Effect = textShadow;
            }
            if (_cpuMemText != null)
            {
                _cpuMemText.Foreground = secFg;
                _cpuMemText.Effect = textShadow;
            }
            if (_langText != null) _langText.Foreground = primaryFg;
            if (_langBadge != null) _langBadge.BorderBrush = borderFg;
            if (_spaceText != null) _spaceText.Foreground = primaryFg;
            if (_spaceBtn != null)
            {
                _spaceBtn.Background = useDarkFg ? _statusPillLightBrush : _statusPillBrush;
                _spaceBtn.BorderBrush = useDarkFg ? _statusPillBorderLightBrush : _statusPillBorderBrush;
            }
            if (_nowPlayingBtn != null)
            {
                _nowPlayingBtn.Background = useDarkFg ? _statusPillLightBrush : _statusPillBrush;
                _nowPlayingBtn.BorderBrush = useDarkFg ? _statusPillBorderLightBrush : _statusPillBorderBrush;
            }
            if (_nowPlayingTitle != null) _nowPlayingTitle.Foreground = softFg;
            if (_batteryText != null) _batteryText.Foreground = primaryFg;
            if (_batteryBody != null) _batteryBody.BorderBrush = borderFg;
            if (_batteryCap != null) _batteryCap.Background = borderFg;
            if (_batteryBolt != null) _batteryBolt.Foreground = primaryFg;
            if (_bgTasksIconHost != null) _bgTasksIconHost.Child = LiquidGlassTheme.CreateSfIcon("chevron-up", 14.0, primaryFg);
            if (_searchIconHost != null) _searchIconHost.Child = LiquidGlassTheme.CreateSfIcon("search", 14.0, primaryFg);

            if (_ccIconCanvas != null)
            {
                for (int i = 0; i < _ccIconCanvas.Children.Count; i++)
                {
                    Rectangle r = _ccIconCanvas.Children[i] as Rectangle;
                    if (r != null) r.Stroke = primaryFg;
                    Ellipse el = _ccIconCanvas.Children[i] as Ellipse;
                    if (el != null) el.Fill = primaryFg;
                }
            }

            if (_appMenusStack != null)
            {
                for (int i = 0; i < _appMenusStack.Children.Count; i++)
                {
                    Border mb = _appMenusStack.Children[i] as Border;
                    if (mb != null)
                    {
                        TextBlock tb = mb.Child as TextBlock;
                        if (tb != null)
                        {
                            tb.Foreground = softFg;
                            tb.Effect = textShadow;
                        }
                    }
                }
            }

            _lastNetworkKind = (NetworkKind)(-1);
            _lastSoundIconState = "";
            UpdateNetworkIcon();
            UpdateSoundIcon();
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
            if (_sysMemBtn != null)
            {
                bool showMem = ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.ShowTopBarMemory;
                _sysMemBtn.Visibility = showMem ? Visibility.Visible : Visibility.Collapsed;
            }
            UpdateSpaceIndicator();
            UpdateFocusIndicator();
            UpdateNowPlayingPill();
            UpdateTopBarBackdrop(true);
        }

        public void UpdateSpaceIndicator()
        {
            if (_spaceText == null || _spaceBtn == null) return;
            try
            {
                if (ShellController.Instance == null || ShellController.Instance.Config == null) return;
                bool showPill = ShellController.Instance.Config.ShowTopBarSpacePill;
                _spaceBtn.Visibility = showPill ? Visibility.Visible : Visibility.Collapsed;
                if (!showPill) return;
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
            _powerPollCounter++;
            if (_powerPollCounter % 10 == 0)
            {
                UpdateBatteryIndicator();
            }
            UpdateSpaceIndicator();
            UpdateFocusIndicator();
            UpdateTopBarBackdrop(false);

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
                    string clsName = NativeMethods.GetClassNameSafe(fg);
                    if (clsName != "Shell_TrayWnd" && clsName != "Shell_SecondaryTrayWnd" && clsName != "CEF-OSC-WIDGET")
                    {
                        string appName = ResolveFriendlyAppName(fg, pid);
                        if (ShellController.Instance != null)
                        {
                            ShellController.Instance.LastExternalForegroundHwnd = fg;
                            ShellController.Instance.ActiveAppName = appName;
                        }
                        _activeAppText.Text = appName;
                        SyncGlobalAppMenus(fg);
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

        private void UpdateBatteryIndicator()
        {
            if (_batteryBtn == null) return;
            PowerSnapshot p = PowerHelper.GetStatus();
            if (!p.HasBattery)
            {
                _batteryBtn.Visibility = Visibility.Collapsed;
                return;
            }
            _batteryBtn.Visibility = Visibility.Visible;
            if (_batteryText != null)
            {
                _batteryText.Text = p.Percent.ToString(CultureInfo.InvariantCulture) + "%";
            }
            if (_batteryFill != null)
            {
                double maxFill = 15.6;
                _batteryFill.Width = Math.Max(1.5, maxFill * (p.Percent / 100.0));
                if (p.IsCharging)
                    _batteryFill.Background = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(48, 209, 88));
                else if (p.Percent <= 20)
                    _batteryFill.Background = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(255, 69, 58));
                else if (p.IsBatterySaver)
                    _batteryFill.Background = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(255, 214, 10));
                else
                    _batteryFill.Background = _currentUseDarkFg ? _barTextDarkPrimaryBrush : Brushes.White;
            }
            if (_batteryBolt != null)
            {
                _batteryBolt.Visibility = p.IsCharging ? Visibility.Visible : Visibility.Collapsed;
            }
            string rem = PowerHelper.FormatRemainingTime(p.RemainingMinutes);
            string tip = p.IsCharging
                ? string.Format("Зарядка ({0}%)", p.Percent)
                : (!string.IsNullOrEmpty(rem)
                    ? string.Format("Батарея: {0}% • Осталось {1}", p.Percent, rem)
                    : string.Format("Батарея: {0}%", p.Percent));
            _batteryBtn.ToolTip = tip;

            if (!p.IsOnAc && p.Percent <= 15 && !_lowBatteryNotified)
            {
                _lowBatteryNotified = true;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.ShowNotification(
                        "Низкий заряд батареи",
                        string.Format("Осталось {0}%. Подключите зарядное устройство.", p.Percent),
                        "Питание",
                        "bolt",
                        delegate { ShellController.RunProcess("explorer.exe", "ms-settings:batterysaver"); },
                        true);
                }
            }
            else if (p.IsOnAc || p.Percent >= 25)
            {
                _lowBatteryNotified = false;
            }
        }

        private string ResolveFriendlyAppName(IntPtr hwnd, uint pid)
        {
            try
            {
                string clsName = NativeMethods.GetClassNameSafe(hwnd);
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

                if (_appNameCache.Count > 256) _appNameCache.Clear();
                _appNameCache[pid] = new CachedAppNameEntry { Name = friendly, Time = DateTime.Now };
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
