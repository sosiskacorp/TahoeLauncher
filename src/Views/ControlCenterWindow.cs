using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using WpfPath = System.Windows.Shapes.Path;

namespace MacOSTahoe
{
    public class ControlCenterWindow : Window, IThemeRefreshable
    {
        private static readonly Brush _dotInactiveDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(52, 255, 255, 255));
        private static readonly Brush _dotInactiveLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(30, 18, 24, 38));
        private static readonly Brush _coverBgDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(44, 255, 255, 255));
        private static readonly Brush _coverBgLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(26, 18, 24, 38));
        private static readonly Brush _mediaChipHoverDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(72, 255, 255, 255));
        private static readonly Brush _mediaChipHoverLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(44, 18, 24, 38));
        private static readonly Brush _pillSliderTrackDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(52, 255, 255, 255));
        private static readonly Brush _pillSliderTrackLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(46, 16, 22, 38));
        private static readonly Brush _pillSliderRimDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(62, 255, 255, 255));
        private static readonly Brush _pillSliderRimLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(52, 20, 26, 42));
        private static readonly Brush _focusCircleActiveBrush = LiquidGlassTheme.CreateFrozenLinearBrush(new Point(0, 0), new Point(1, 1), new GradientStop(Color.FromRgb(162, 125, 255), 0.0), new GradientStop(Color.FromRgb(94, 92, 230), 1.0));
        private static readonly Brush _focusTileActiveDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(56, 114, 92, 238));
        private static readonly Brush _focusTileActiveLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(46, 110, 88, 232));
        private static readonly Brush _focusTileHoverDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(78, 130, 108, 250));
        private static readonly Brush _focusTileHoverLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(66, 110, 88, 232));
        private static readonly Brush _focusBorderActiveDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(148, 165, 145, 255));
        private static readonly Brush _focusBorderActiveLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(148, 110, 86, 224));
        private static readonly Brush _focusBadgeBgDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(205, 114, 92, 238));
        private static readonly Brush _focusBadgeBgLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(225, 102, 78, 222));
        private static readonly Brush _nightShiftActiveBrush = LiquidGlassTheme.CreateFrozenLinearBrush(new Point(0, 0), new Point(1, 1), new GradientStop(Color.FromRgb(255, 184, 72), 0.0), new GradientStop(Color.FromRgb(255, 138, 0), 1.0));
        private static readonly Brush _nightShiftHoverBrush = LiquidGlassTheme.CreateFrozenLinearBrush(new Point(0, 0), new Point(1, 1), new GradientStop(Color.FromRgb(255, 198, 96), 0.0), new GradientStop(Color.FromRgb(255, 152, 20), 1.0));

        private Border _card;
        private Grid _cardInner;
        private Border _sheenOverlay;
        private TranslateTransform _translateTransform;
        private ScaleTransform _scaleTransform;
        private bool _isClosing = false;

        // Inner glass panels for adaptive theme refresh
        private readonly List<Border> _glassContainers = new List<Border>();
        private readonly List<TextBlock> _primaryLabels = new List<TextBlock>();
        private readonly List<TextBlock> _secondaryLabels = new List<TextBlock>();
        private readonly List<TextBlock> _mutedLabels = new List<TextBlock>();

        // Connectivity rows
        private Border _connWifiDot;
        private TextBlock _connWifiSub;
        private string _connWifiIconName = "wifi";
        private bool _connWifiActive = false;

        private Border _connBtDot;
        private TextBlock _connBtSub;
        private bool _connBtActive = false;

        private Border _connSettingsDot;

        // Action tiles
        private Border _darkModeTile;
        private Border _darkModeDot;
        private TextBlock _darkModeSub;

        private Border _iconsTile;
        private Border _iconsDot;
        private TextBlock _iconsSub;

        private Border _widgetsTile;
        private Border _widgetsDot;
        private TextBlock _widgetsSub;

        private Border _dockHideTile;
        private Border _dockHideDot;
        private TextBlock _dockHideSub;

        private Border _stageManagerTile;
        private Border _stageManagerDot;
        private TextBlock _stageManagerSub;

        private Border _screenshotTile;
        private Border _screenshotDot;

        private Border _bgTasksTile;
        private Border _bgTasksDot;
        private Border _bgTasksChevronHost;

        private Border _focusTile;
        private Border _focusDot;
        private TextBlock _focusSub;
        private Border _focusBadge;
        private TextBlock _focusBadgeText;
        private bool _focusActive = false;

        private Border _stacksTile;
        private Border _stacksDot;
        private TextBlock _stacksSub;
        private bool _stacksActive = false;

        private Border _clipboardTile;
        private Border _clipboardDot;
        private TextBlock _clipboardSub;

        private DispatcherTimer _iconsRefreshTimer;

        // Liquid Glass pill sliders (Brightness + Night Shift + Master Volume)
        private Border _brightnessPill;
        private Action<double> _setBrightnessVisual;
        private TextBlock _brightnessValueText;
        private bool _suppressBrightnessChange = false;

        private Border _dispDivider;
        private Border _nightShiftPill;
        private Border _nightShiftIconHost;
        private TextBlock _nightShiftPillText;
        private Border _batteryRowCard;
        private TextBlock _batteryRowTitle;
        private TextBlock _batteryRowSub;
        private bool _nightShiftActive = false;

        private Border _volumePill;
        private Action<double> _setVolumeVisual;
        private TextBlock _volumeValueText;
        private Border _volumeMuteBadge;
        private bool _suppressVolumeChange = false;

        // Now Playing Miniplayer Elements
        private Border _ccMediaCard;
        private Border _ccMediaGlow;
        private Border _coverBorder;
        private Border _ccMediaSourceIconHost;
        private TextBlock _ccMediaSource;
        private SessionSwitcherBadge _ccSessionSwitcher;
        private MiniEqualizerBars _ccEqBars;
        private TextBlock _ccMediaStatus;
        private Image _ccCoverImage;
        private Border _ccCoverFallback;
        private TextBlock _ccTrackTitle;
        private TextBlock _ccTrackArtist;
        private InteractiveMediaScrubber _ccScrubber;
        private Border _ccRewind10Chip;
        private Border _ccPrevChip;
        private Border _ccPlayPauseChip;
        private Border _ccNextChip;
        private Border _ccForward10Chip;
        private bool _ccLastPlayingState = false;
        private Color _ccLastAccentColor = Colors.Transparent;
        private bool _ccLastCustomAccent = false;
        private bool _ccLastGlowDark = true;
        private Brush _ccAccentBrush = null;

        public ControlCenterWindow()
        {
            Title = "Пункт управления";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Width = 356;
            SizeToContent = SizeToContent.Height;
            MaxHeight = SystemParameters.WorkArea.Height - 35;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            BuildUI();

            SourceInitialized += delegate
            {
                NativeMethods.MakeToolWindow(this, false);
            };

            Closing += delegate(object s, CancelEventArgs e)
            {
                if (ShellController.Instance != null && !ShellController.Instance.IsCleanShutdown)
                {
                    e.Cancel = true;
                    HideAnimated();
                }
            };

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    HideAnimated();
                }
            };

            Deactivated += delegate(object s, EventArgs e)
            {
                if (!_isClosing && IsVisible && (_ccScrubber == null || !_ccScrubber.IsDragging)) HideAnimated();
            };

            IsVisibleChanged += delegate(object s, DependencyPropertyChangedEventArgs e)
            {
                if (IsVisible) NowPlayingManager.Instance.Acquire();
                else
                {
                    if (_ccEqBars != null) _ccEqBars.ForceStop();
                    NowPlayingManager.Instance.Release();
                }
            };

            NowPlayingManager.Instance.MediaUpdated += delegate
            {
                if (!Dispatcher.HasShutdownStarted)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (IsVisible) UpdateMiniplayerUI();
                    }));
                }
            };

            NetworkHelper.WifiStateChanged += OnNetworkUpdated;
            NetworkHelper.StatusUpdated += OnNetworkUpdated;

            BluetoothHelper.StateChanged += delegate
            {
                if (!Dispatcher.HasShutdownStarted)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (IsVisible) RefreshState();
                    }));
                }
            };
        }

        private void OnNetworkUpdated()
        {
            if (!Dispatcher.HasShutdownStarted)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (IsVisible) RefreshState();
                }));
            }
        }

        private void BuildUI()
        {
            _glassContainers.Clear();
            _primaryLabels.Clear();
            _secondaryLabels.Clear();
            _mutedLabels.Clear();

            _translateTransform = new TranslateTransform(0.0, 0.0);
            _scaleTransform = new ScaleTransform(1.0, 1.0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(_scaleTransform);
            tg.Children.Add(_translateTransform);

            _card = new Border
            {
                Margin = new Thickness(12),
                CornerRadius = new CornerRadius(24),
                Background = LiquidGlassTheme.CreateCardGlassBrush(true),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Effect = LiquidGlassTheme.CreateSoftShadow(28.0, 8.0, 0.55),
                RenderTransformOrigin = new Point(0.5, 0.0),
                RenderTransform = tg
            };

            _cardInner = new Grid();
            _cardInner.SizeChanged += delegate
            {
                double w = _cardInner.ActualWidth;
                double h = _cardInner.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), 23.0, 23.0);
                    if (clip.CanFreeze) clip.Freeze();
                    _cardInner.Clip = clip;
                }
            };

            _sheenOverlay = new Border
            {
                Height = 36.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            _cardInner.Children.Add(_sheenOverlay);

            ScrollViewer scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Background = Brushes.Transparent,
                PanningMode = PanningMode.VerticalOnly,
                Padding = new Thickness(12)
            };

            StackPanel root = new StackPanel();

            // 1. TOP ROW: Connectivity Card + Right Column (Dark Mode & Desktop Icons)
            Grid topGrid = new Grid();
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border connCard = CreateGlassTile();
            connCard.Padding = new Thickness(8, 8, 8, 8);
            StackPanel connStack = new StackPanel();

            Border wifiRow = CreateConnRow("Сеть", "Проверка...", "wifi", out _connWifiSub, out _connWifiDot, delegate
            {
                HideAnimated(delegate
                {
                    if (ShellController.Instance != null) ShellController.Instance.ToggleNetworkMenu();
                });
            });
            connStack.Children.Add(wifiRow);

            Border btRow = CreateConnRow("Bluetooth", "Вкл.", "bluetooth", out _connBtSub, out _connBtDot, delegate
            {
                if (!BluetoothHelper.HasBluetoothRadio) return;
                BluetoothHelper.ToggleBluetooth();
                RefreshState();
            });
            btRow.MouseRightButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ShellController.RunProcess("explorer.exe", "ms-settings:bluetooth");
            };
            connStack.Children.Add(btRow);

            TextBlock dummySub;
            Border launcherRow = CreateConnRow("Лаунчер", "Параметры", "settings", out dummySub, out _connSettingsDot, delegate
            {
                HideAnimated(delegate
                {
                    if (ShellController.Instance != null) ShellController.Instance.ShowLauncherSettings();
                });
            });
            connStack.Children.Add(launcherRow);

            connCard.Child = connStack;
            Grid.SetColumn(connCard, 0);
            topGrid.Children.Add(connCard);

            StackPanel rightCol = new StackPanel();
            _darkModeTile = CreateActionTile("Оформление", "Тёмная тема", "moon", out _darkModeSub, out _darkModeDot, delegate
            {
                if (ShellController.Instance != null) ShellController.Instance.ToggleDarkMode();
                RefreshState();
            });
            _darkModeTile.Margin = new Thickness(0, 0, 0, 8);
            rightCol.Children.Add(_darkModeTile);

            _iconsTile = CreateActionTile("Значки стола", "Показаны", "eye", out _iconsSub, out _iconsDot, delegate
            {
                NativeMethods.ToggleDesktopIcons();
                RefreshState();
                if (_iconsRefreshTimer == null)
                {
                    _iconsRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                    _iconsRefreshTimer.Tick += delegate
                    {
                        _iconsRefreshTimer.Stop();
                        if (IsVisible) RefreshState();
                    };
                }
                _iconsRefreshTimer.Stop();
                _iconsRefreshTimer.Start();
            });
            rightCol.Children.Add(_iconsTile);

            Grid.SetColumn(rightCol, 2);
            topGrid.Children.Add(rightCol);
            root.Children.Add(topGrid);

            // 2. ROW 2: Widgets + Dock Mode
            Grid midGrid = new Grid { Margin = new Thickness(0, 7, 0, 0) };
            midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _widgetsTile = CreateActionTile("Виджеты", "Включены", "widgets", out _widgetsSub, out _widgetsDot, delegate
            {
                if (ShellController.Instance != null) ShellController.Instance.ToggleDesktopWidgets();
                RefreshState();
            });
            Grid.SetColumn(_widgetsTile, 0);
            midGrid.Children.Add(_widgetsTile);

            _dockHideTile = CreateActionTile("Режим Dock", "Автоскрытие", "dock", out _dockHideSub, out _dockHideDot, delegate
            {
                if (ShellController.Instance != null) ShellController.Instance.ToggleDockAutoHide();
                RefreshState();
            });
            Grid.SetColumn(_dockHideTile, 2);
            midGrid.Children.Add(_dockHideTile);
            root.Children.Add(midGrid);

            // 3. ROW 3: Stage Manager + Quick Screenshot
            Grid toolsGrid = new Grid { Margin = new Thickness(0, 7, 0, 0) };
            toolsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            toolsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            toolsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _stageManagerTile = CreateActionTile("Постановщик", "Выключен", "stage", out _stageManagerSub, out _stageManagerDot, delegate
            {
                if (ShellController.Instance != null) ShellController.Instance.ToggleStageManager();
                RefreshState();
            });
            Grid.SetColumn(_stageManagerTile, 0);
            toolsGrid.Children.Add(_stageManagerTile);

            TextBlock ssSub;
            _screenshotTile = CreateActionTile("Снимок экрана", "Выбор области", "screenshot", out ssSub, out _screenshotDot, delegate
            {
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.LaunchScreenshotTool();
                }
            });
            Grid.SetColumn(_screenshotTile, 2);
            toolsGrid.Children.Add(_screenshotTile);
            root.Children.Add(toolsGrid);

            // 3b. ROW 4: Focus (Do Not Disturb) toggle tile
            _focusTile = new Border
            {
                Margin = new Thickness(0, 7, 0, 0),
                Padding = new Thickness(10, 7, 10, 7),
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };

            Grid focusGrid = new Grid();
            focusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            focusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            focusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _focusDot = CreateIconCircle("moon", 13.5, false);
            _focusDot.Margin = new Thickness(0, 0, 9, 0);
            _focusDot.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_focusDot, 0);
            focusGrid.Children.Add(_focusDot);

            StackPanel focusTextCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock focusTitle = new TextBlock
            {
                Text = "Фокус",
                FontSize = 11.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            };
            _primaryLabels.Add(focusTitle);
            _focusSub = new TextBlock
            {
                Text = "Не беспокоить выключен",
                FontSize = 9.8,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                Margin = new Thickness(0, 1, 0, 0)
            };
            _secondaryLabels.Add(_focusSub);
            focusTextCol.Children.Add(focusTitle);
            focusTextCol.Children.Add(_focusSub);
            Grid.SetColumn(focusTextCol, 1);
            focusGrid.Children.Add(focusTextCol);

            _focusBadgeText = new TextBlock
            {
                Text = "Выкл",
                FontSize = 10.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.SecondaryTextBrush
            };
            _focusBadge = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 2, 8, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Background = LiquidGlassTheme.IsDarkMode ? _dotInactiveDark : _dotInactiveLight,
                Child = _focusBadgeText
            };
            Grid.SetColumn(_focusBadge, 2);
            focusGrid.Children.Add(_focusBadge);

            _focusTile.Child = focusGrid;
            _focusTile.MouseEnter += delegate
            {
                bool d = LiquidGlassTheme.IsDarkMode;
                if (_focusActive)
                {
                    _focusTile.Background = d ? _focusTileHoverDark : _focusTileHoverLight;
                }
                else
                {
                    _focusTile.Background = LiquidGlassTheme.CreateHoverPillBrush();
                }
            };
            _focusTile.MouseLeave += delegate
            {
                bool d = LiquidGlassTheme.IsDarkMode;
                if (_focusActive)
                {
                    _focusTile.Background = d ? _focusTileActiveDark : _focusTileActiveLight;
                }
                else
                {
                    _focusTile.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                }
            };
            _focusTile.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (ShellController.Instance != null) ShellController.Instance.ToggleFocusMode();
                RefreshState();
            };
            root.Children.Add(_focusTile);

            // 3c. ROW 5: Desktop Stacks + Clipboard History compact tiles
            Grid tahoeQuickGrid = new Grid { Margin = new Thickness(0, 7, 0, 0) };
            tahoeQuickGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tahoeQuickGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            tahoeQuickGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _stacksTile = CreateActionTile("Стопки", "Выключены", "folder", out _stacksSub, out _stacksDot, delegate
            {
                if (ShellController.Instance != null) ShellController.Instance.ToggleDesktopStacks();
                RefreshState();
            });
            Grid.SetColumn(_stacksTile, 0);
            tahoeQuickGrid.Children.Add(_stacksTile);

            _clipboardTile = CreateActionTile("Буфер обмена", "История", "note", out _clipboardSub, out _clipboardDot, delegate
            {
                HideAnimated(delegate
                {
                    if (ShellController.Instance != null) ShellController.Instance.ToggleClipboardHistory();
                });
            });
            Grid.SetColumn(_clipboardTile, 2);
            tahoeQuickGrid.Children.Add(_clipboardTile);
            root.Children.Add(tahoeQuickGrid);

            // 4. BACKGROUND TASKS ROW
            _bgTasksTile = CreateGlassTile();
            _bgTasksTile.Margin = new Thickness(0, 7, 0, 0);
            _bgTasksTile.Padding = new Thickness(10, 7, 10, 7);
            _bgTasksTile.Cursor = Cursors.Hand;

            Grid bgGrid = new Grid();
            bgGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bgGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bgGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _bgTasksDot = CreateIconCircle("apps", 14.0, false);
            _bgTasksDot.Margin = new Thickness(0, 0, 9, 0);
            Grid.SetColumn(_bgTasksDot, 0);
            bgGrid.Children.Add(_bgTasksDot);

            StackPanel bgTextCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock bgTitle = new TextBlock
            {
                Text = "Фоновые задачи и трей",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            };
            _primaryLabels.Add(bgTitle);
            TextBlock bgSub = new TextBlock
            {
                Text = "Системные значки и процессы (Win+B)",
                FontSize = 10,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                Margin = new Thickness(0, 1, 0, 0)
            };
            _secondaryLabels.Add(bgSub);
            bgTextCol.Children.Add(bgTitle);
            bgTextCol.Children.Add(bgSub);
            Grid.SetColumn(bgTextCol, 1);
            bgGrid.Children.Add(bgTextCol);

            _bgTasksChevronHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Child = LiquidGlassTheme.CreateSfIcon("chevron-right", 13.0, LiquidGlassTheme.MutedTextBrush)
            };
            Grid.SetColumn(_bgTasksChevronHost, 2);
            bgGrid.Children.Add(_bgTasksChevronHost);

            _bgTasksTile.Child = bgGrid;
            AttachTileHover(_bgTasksTile);
            _bgTasksTile.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                HideAnimated(delegate
                {
                    if (ShellController.Instance != null) ShellController.Instance.ToggleBackgroundTasks();
                });
            };
            root.Children.Add(_bgTasksTile);

            // Battery & Power status card (auto-hidden on desktop PCs without a battery)
            _batteryRowCard = CreateGlassTile();
            _batteryRowCard.Margin = new Thickness(0, 7, 0, 0);
            _batteryRowCard.Padding = new Thickness(12, 8, 12, 8);
            _batteryRowCard.Visibility = Visibility.Collapsed;
            _batteryRowCard.Cursor = Cursors.Hand;
            StackPanel batCol = new StackPanel();
            _batteryRowTitle = new TextBlock
            {
                Text = "Батарея",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            };
            _primaryLabels.Add(_batteryRowTitle);
            _batteryRowSub = new TextBlock
            {
                Text = "",
                FontSize = 10.5,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                Margin = new Thickness(0, 1, 0, 0)
            };
            _secondaryLabels.Add(_batteryRowSub);
            batCol.Children.Add(_batteryRowTitle);
            batCol.Children.Add(_batteryRowSub);
            _batteryRowCard.Child = batCol;
            _batteryRowCard.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                HideAnimated(delegate { ShellController.RunProcess("explorer.exe", "ms-settings:batterysaver"); });
            };
            root.Children.Add(_batteryRowCard);

            // 5. DISPLAY BRIGHTNESS + NIGHT SHIFT LIQUID GLASS CARD
            Border dispCard = CreateGlassTile();
            dispCard.Margin = new Thickness(0, 7, 0, 0);
            dispCard.Padding = new Thickness(12, 9, 12, 10);
            StackPanel dispStack = new StackPanel();

            Grid dispHeader = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            dispHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dispHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock dispTitle = new TextBlock
            {
                Text = "Дисплей",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            };
            _primaryLabels.Add(dispTitle);
            Grid.SetColumn(dispTitle, 0);
            dispHeader.Children.Add(dispTitle);

            _brightnessValueText = new TextBlock
            {
                Text = "100%",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.SecondaryTextBrush
            };
            _secondaryLabels.Add(_brightnessValueText);
            Grid.SetColumn(_brightnessValueText, 1);
            dispHeader.Children.Add(_brightnessValueText);
            dispStack.Children.Add(dispHeader);

            _brightnessPill = LiquidGlassTheme.CreateMacPillSlider(1.0, "sun", delegate(double v01)
            {
                if (_suppressBrightnessChange) return;
                double minPct = BrightnessHelper.HasHardwareSupport ? 5.0 : 25.0;
                double pct = Math.Round(minPct + v01 * (100.0 - minPct));
                if (_brightnessValueText != null)
                {
                    _brightnessValueText.Text = pct.ToString(CultureInfo.InvariantCulture) + "%";
                }
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SetBrightnessOverlay(pct);
                }
            }, out _setBrightnessVisual);
            dispStack.Children.Add(_brightnessPill);

            _dispDivider = new Border
            {
                Height = 1,
                Background = LiquidGlassTheme.DividerBrush,
                Margin = new Thickness(0, 8, 0, 7)
            };
            dispStack.Children.Add(_dispDivider);

            Grid nightHeader = new Grid { Margin = new Thickness(0) };
            nightHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            nightHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock nightTitle = new TextBlock
            {
                Text = "Ночной свет",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            _primaryLabels.Add(nightTitle);
            Grid.SetColumn(nightTitle, 0);
            nightHeader.Children.Add(nightTitle);

            _nightShiftIconHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0),
                Child = LiquidGlassTheme.CreateSfIcon("moon", 11.5, LiquidGlassTheme.SecondaryTextBrush)
            };
            _nightShiftPillText = new TextBlock
            {
                Text = "Выкл",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel nightPillContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            nightPillContent.Children.Add(_nightShiftIconHost);
            nightPillContent.Children.Add(_nightShiftPillText);

            _nightShiftPill = new Border
            {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(8, 3, 9, 3),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Включить или выключить Ночной свет",
                Child = nightPillContent
            };
            _nightShiftPill.MouseEnter += delegate
            {
                _nightShiftPill.Background = _nightShiftActive
                    ? _nightShiftHoverBrush
                    : LiquidGlassTheme.CreateHoverPillBrush();
            };
            _nightShiftPill.MouseLeave += delegate
            {
                _nightShiftPill.Background = _nightShiftActive
                    ? _nightShiftActiveBrush
                    : LiquidGlassTheme.CreateGlassTileBrush(false);
            };
            _nightShiftPill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (ShellController.Instance != null) ShellController.Instance.ToggleNightShift();
                RefreshState();
            };
            Grid.SetColumn(_nightShiftPill, 1);
            nightHeader.Children.Add(_nightShiftPill);
            dispStack.Children.Add(nightHeader);

            dispCard.Child = dispStack;
            root.Children.Add(dispCard);

            // 6. MASTER VOLUME LIQUID GLASS PILL SLIDER (synced with AudioHelper)
            Border volCard = CreateGlassTile();
            volCard.Margin = new Thickness(0, 7, 0, 0);
            volCard.Padding = new Thickness(12, 9, 12, 10);
            StackPanel volStack = new StackPanel();

            Grid volHeader = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            volHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            volHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock volTitle = new TextBlock
            {
                Text = "Звук",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            _primaryLabels.Add(volTitle);
            Grid.SetColumn(volTitle, 0);
            volHeader.Children.Add(volTitle);

            _volumeValueText = new TextBlock
            {
                Text = "75%",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.SecondaryTextBrush
            };
            _secondaryLabels.Add(_volumeValueText);

            _volumeMuteBadge = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 1, 6, 1),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = "Нажмите для выключения/включения звука",
                Child = _volumeValueText
            };
            _volumeMuteBadge.MouseEnter += delegate { _volumeMuteBadge.Background = LiquidGlassTheme.CreateHoverPillBrush(); };
            _volumeMuteBadge.MouseLeave += delegate { _volumeMuteBadge.Background = Brushes.Transparent; };
            _volumeMuteBadge.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                AudioHelper.ToggleMute();
                RefreshVolumeState();
            };
            Grid.SetColumn(_volumeMuteBadge, 1);
            volHeader.Children.Add(_volumeMuteBadge);
            volStack.Children.Add(volHeader);

            _volumePill = LiquidGlassTheme.CreateMacPillSlider(0.75, "volume", delegate(double v01)
            {
                if (_suppressVolumeChange) return;
                int pct = Math.Max(0, Math.Min(100, (int)Math.Round(v01 * 100.0)));
                if (_volumeValueText != null)
                {
                    _volumeValueText.Text = pct.ToString(CultureInfo.InvariantCulture) + "%";
                }
                AudioHelper.SetMasterVolume(pct);
            }, out _setVolumeVisual);
            volStack.Children.Add(_volumePill);
            volCard.Child = volStack;
            root.Children.Add(volCard);

            // 7. UPGRADED NOW PLAYING LIQUID GLASS CARD
            _ccMediaCard = CreateGlassTile();
            _ccMediaCard.Margin = new Thickness(0, 7, 0, 0);
            _ccMediaCard.Padding = new Thickness(0);

            Grid mediaCardHost = new Grid();
            mediaCardHost.SizeChanged += delegate
            {
                double w = mediaCardHost.ActualWidth;
                double h = mediaCardHost.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), 13.0, 13.0);
                    if (clip.CanFreeze) clip.Freeze();
                    mediaCardHost.Clip = clip;
                }
            };

            _ccMediaGlow = new Border
            {
                Height = 96.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = MediaUiBrushes.CreateAmbientGlowBrush(NowPlayingManager.DefaultAccentColor, false, LiquidGlassTheme.IsDarkMode),
                IsHitTestVisible = false
            };
            mediaCardHost.Children.Add(_ccMediaGlow);

            StackPanel mediaStack = new StackPanel { Margin = new Thickness(12, 10, 12, 10) };

            Grid mediaHeader = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            mediaHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            mediaHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mediaHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel sourceInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _ccMediaSourceIconHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0),
                Child = LiquidGlassTheme.CreateSfIcon("music", 12.0, LiquidGlassTheme.AccentBlueBrush)
            };
            sourceInner.Children.Add(_ccMediaSourceIconHost);

            _ccMediaSource = new TextBlock
            {
                Text = "Яндекс Музыка",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = LiquidGlassTheme.AccentBlueBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            sourceInner.Children.Add(_ccMediaSource);

            Border sourceBtn = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(3, 1, 5, 1),
                Margin = new Thickness(-3, 0, 0, 0),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = "Открыть окно плеера",
                Child = sourceInner
            };
            sourceBtn.MouseEnter += delegate { sourceBtn.Background = LiquidGlassTheme.CreateHoverPillBrush(); };
            sourceBtn.MouseLeave += delegate { sourceBtn.Background = Brushes.Transparent; };
            sourceBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                NowPlayingManager.Instance.ActivateSourceApp();
                HideAnimated();
            };
            Grid.SetColumn(sourceBtn, 0);
            mediaHeader.Children.Add(sourceBtn);

            _ccSessionSwitcher = new SessionSwitcherBadge
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(6, 0, 6, 0)
            };
            Grid.SetColumn(_ccSessionSwitcher, 1);
            mediaHeader.Children.Add(_ccSessionSwitcher);

            StackPanel mediaStatusCluster = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _ccEqBars = new MiniEqualizerBars(11.0, 2.2, 1.6, LiquidGlassTheme.AccentBlueBrush);
            _ccEqBars.Margin = new Thickness(0, 0, 5, 0);
            _ccMediaStatus = new TextBlock
            {
                Text = "Пауза",
                FontSize = 10,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            _mutedLabels.Add(_ccMediaStatus);
            mediaStatusCluster.Children.Add(_ccEqBars);
            mediaStatusCluster.Children.Add(_ccMediaStatus);
            Grid.SetColumn(mediaStatusCluster, 2);
            mediaHeader.Children.Add(mediaStatusCluster);
            mediaStack.Children.Add(mediaHeader);

            Grid trackRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            trackRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            trackRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _coverBorder = new Border
            {
                Width = 46,
                Height = 46,
                CornerRadius = new CornerRadius(10),
                Background = _coverBgDark,
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                Cursor = Cursors.Hand,
                ToolTip = "Открыть окно плеера"
            };
            _coverBorder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                NowPlayingManager.Instance.ActivateSourceApp();
                HideAnimated();
            };
            Grid coverGrid = new Grid();
            coverGrid.SizeChanged += delegate
            {
                double w = coverGrid.ActualWidth;
                double h = coverGrid.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), 9.0, 9.0);
                    if (clip.CanFreeze) clip.Freeze();
                    coverGrid.Clip = clip;
                }
            };
            _ccCoverFallback = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = LiquidGlassTheme.CreateSfIcon("music", 20.0, LiquidGlassTheme.AccentBlueBrush)
            };
            _ccCoverImage = new Image
            {
                Stretch = Stretch.UniformToFill,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            coverGrid.Children.Add(_ccCoverFallback);
            coverGrid.Children.Add(_ccCoverImage);
            _coverBorder.Child = coverGrid;
            Grid.SetColumn(_coverBorder, 0);
            trackRow.Children.Add(_coverBorder);

            StackPanel trackInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            _ccTrackTitle = new TextBlock
            {
                Text = "Музыка не играет",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _primaryLabels.Add(_ccTrackTitle);
            _ccTrackArtist = new TextBlock
            {
                Text = "Запустите Яндекс Музыку",
                FontSize = 11,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0)
            };
            _secondaryLabels.Add(_ccTrackArtist);
            trackInfo.Children.Add(_ccTrackTitle);
            trackInfo.Children.Add(_ccTrackArtist);
            Grid.SetColumn(trackInfo, 1);
            trackRow.Children.Add(trackInfo);
            mediaStack.Children.Add(trackRow);

            // Interactive scrubber timeline with clickable -MM:SS toggle
            _ccScrubber = new InteractiveMediaScrubber
            {
                Margin = new Thickness(0, 0, 0, 9)
            };
            mediaStack.Children.Add(_ccScrubber);

            // Playback controls row with -10s / Prev / Play-Pause / Next / +10s
            StackPanel controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            _ccRewind10Chip = CreateMediaIconChip("rewind-10", 26.0, false, delegate { NowPlayingManager.Instance.SeekRelative(-10.0); });
            _ccRewind10Chip.ToolTip = "Назад на 10 сек";
            _ccRewind10Chip.Margin = new Thickness(0, 0, 8, 0);
            _ccRewind10Chip.Visibility = Visibility.Collapsed;
            controls.Children.Add(_ccRewind10Chip);

            _ccPrevChip = CreateMediaIconChip("prev", 30.0, false, delegate { NowPlayingManager.Instance.PreviousTrack(); });
            controls.Children.Add(_ccPrevChip);

            _ccPlayPauseChip = CreateMediaIconChip("play", 34.0, true, delegate { NowPlayingManager.Instance.PlayPause(); });
            _ccPlayPauseChip.Margin = new Thickness(12, 0, 12, 0);
            controls.Children.Add(_ccPlayPauseChip);

            _ccNextChip = CreateMediaIconChip("next", 30.0, false, delegate { NowPlayingManager.Instance.NextTrack(); });
            controls.Children.Add(_ccNextChip);

            _ccForward10Chip = CreateMediaIconChip("forward-10", 26.0, false, delegate { NowPlayingManager.Instance.SeekRelative(10.0); });
            _ccForward10Chip.ToolTip = "Вперёд на 10 сек";
            _ccForward10Chip.Margin = new Thickness(8, 0, 0, 0);
            _ccForward10Chip.Visibility = Visibility.Collapsed;
            controls.Children.Add(_ccForward10Chip);

            mediaStack.Children.Add(controls);

            mediaCardHost.Children.Add(mediaStack);
            _ccMediaCard.Child = mediaCardHost;
            root.Children.Add(_ccMediaCard);

            scroll.Content = root;
            _cardInner.Children.Add(scroll);
            _card.Child = _cardInner;
            Content = _card;
        }

        private Border CreateGlassTile()
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1)
            };
            _glassContainers.Add(b);
            return b;
        }

        private void AttachTileHover(Border tile)
        {
            tile.MouseEnter += delegate
            {
                tile.Background = LiquidGlassTheme.CreateHoverPillBrush();
            };
            tile.MouseLeave += delegate
            {
                tile.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            };
        }

        private Border CreateIconCircle(string sfIcon, double iconSize, bool active)
        {
            Border dot = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = active
                    ? (Brush)LiquidGlassTheme.CreateAccentGradientBrush()
                    : (LiquidGlassTheme.IsDarkMode ? _dotInactiveDark : _dotInactiveLight)
            };
            dot.Child = LiquidGlassTheme.CreateSfIcon(sfIcon, iconSize, active ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush);
            return dot;
        }

        private static void UpdateIconCircle(Border dot, string sfIcon, double iconSize, bool active)
        {
            if (dot == null) return;
            dot.Background = active
                ? (Brush)LiquidGlassTheme.CreateAccentGradientBrush()
                : (LiquidGlassTheme.IsDarkMode ? _dotInactiveDark : _dotInactiveLight);
            dot.Child = LiquidGlassTheme.CreateSfIcon(sfIcon, iconSize, active ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush);
        }

        private Border CreateConnRow(string title, string sub, string sfIcon, out TextBlock subBlock, out Border dotBlock, Action onClick)
        {
            Border row = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(4, 4, 4, 4),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };

            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal };
            dotBlock = CreateIconCircle(sfIcon, 13.5, true);
            dotBlock.Margin = new Thickness(0, 0, 8, 0);
            sp.Children.Add(dotBlock);

            StackPanel labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock titleTb = new TextBlock
            {
                Text = title,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            };
            _primaryLabels.Add(titleTb);
            labels.Children.Add(titleTb);

            subBlock = new TextBlock
            {
                Text = sub,
                FontSize = 9.8,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 104.0
            };
            _secondaryLabels.Add(subBlock);
            labels.Children.Add(subBlock);
            sp.Children.Add(labels);

            row.Child = sp;
            row.MouseEnter += delegate { row.Background = LiquidGlassTheme.CreateHoverPillBrush(); };
            row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
            row.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return row;
        }

        private Border CreateActionTile(string title, string sub, string sfIcon, out TextBlock subBlock, out Border dotBlock, Action onClick)
        {
            Border tile = CreateGlassTile();
            tile.Padding = new Thickness(9, 8, 9, 8);
            tile.Cursor = Cursors.Hand;

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            dotBlock = CreateIconCircle(sfIcon, 13.5, false);
            dotBlock.Margin = new Thickness(0, 0, 8, 0);
            dotBlock.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(dotBlock, 0);
            g.Children.Add(dotBlock);

            StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock titleTb = new TextBlock
            {
                Text = title,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _primaryLabels.Add(titleTb);
            sp.Children.Add(titleTb);

            subBlock = new TextBlock
            {
                Text = sub,
                FontSize = 9.8,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0)
            };
            _secondaryLabels.Add(subBlock);
            sp.Children.Add(subBlock);
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);

            tile.Child = g;
            AttachTileHover(tile);
            tile.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return tile;
        }

        private Border CreateMediaIconChip(string sfIcon, double diameter, bool accent, Action onClick)
        {
            Border chip = new Border
            {
                Width = diameter,
                Height = diameter,
                CornerRadius = new CornerRadius(diameter / 2.0),
                Background = accent
                    ? (Brush)LiquidGlassTheme.CreateAccentGradientBrush()
                    : (LiquidGlassTheme.IsDarkMode ? _dotInactiveDark : _dotInactiveLight),
                Cursor = Cursors.Hand
            };
            chip.Child = LiquidGlassTheme.CreateSfIcon(sfIcon, accent ? 14.5 : 13.0, accent ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush);
            chip.MouseEnter += delegate
            {
                if (!accent)
                {
                    chip.Background = LiquidGlassTheme.IsDarkMode ? _mediaChipHoverDark : _mediaChipHoverLight;
                }
            };
            chip.MouseLeave += delegate
            {
                if (!accent)
                {
                    chip.Background = LiquidGlassTheme.IsDarkMode ? _dotInactiveDark : _dotInactiveLight;
                }
            };
            chip.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return chip;
        }

        private static void ApplyPillSliderTheme(Border pill, bool dark)
        {
            if (pill == null) return;
            pill.Background = dark ? _pillSliderTrackDark : _pillSliderTrackLight;
            Grid inner = pill.Child as Grid;
            if (inner != null && inner.Children.Count > 0)
            {
                Border rim = inner.Children[inner.Children.Count - 1] as Border;
                if (rim != null)
                {
                    rim.BorderBrush = dark ? _pillSliderRimDark : _pillSliderRimLight;
                }
            }
        }

        private void ApplyFocusVisuals(bool dark)
        {
            if (_focusTile != null)
            {
                _focusTile.Background = _focusActive
                    ? (dark ? _focusTileActiveDark : _focusTileActiveLight)
                    : LiquidGlassTheme.CreateGlassTileBrush(false);
                _focusTile.BorderBrush = _focusActive
                    ? (dark ? _focusBorderActiveDark : _focusBorderActiveLight)
                    : LiquidGlassTheme.DividerBrush;
            }
            if (_focusDot != null)
            {
                _focusDot.Background = _focusActive
                    ? _focusCircleActiveBrush
                    : (dark ? _dotInactiveDark : _dotInactiveLight);
                _focusDot.Child = LiquidGlassTheme.CreateSfIcon("moon", 13.5, _focusActive ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush);
            }
            if (_focusSub != null)
            {
                _focusSub.Text = _focusActive ? "Не беспокоить включён" : "Не беспокоить выключен";
            }
            if (_focusBadge != null)
            {
                _focusBadge.Background = _focusActive
                    ? (dark ? _focusBadgeBgDark : _focusBadgeBgLight)
                    : (dark ? _dotInactiveDark : _dotInactiveLight);
            }
            if (_focusBadgeText != null)
            {
                _focusBadgeText.Text = _focusActive ? "Вкл" : "Выкл";
                _focusBadgeText.Foreground = _focusActive ? Brushes.White : LiquidGlassTheme.SecondaryTextBrush;
            }
        }

        private void ApplyNightShiftPillVisuals()
        {
            if (_nightShiftPill != null)
            {
                _nightShiftPill.Background = _nightShiftActive
                    ? _nightShiftActiveBrush
                    : LiquidGlassTheme.CreateGlassTileBrush(false);
                _nightShiftPill.BorderBrush = _nightShiftActive
                    ? Brushes.Transparent
                    : LiquidGlassTheme.DividerBrush;
            }
            if (_nightShiftIconHost != null)
            {
                _nightShiftIconHost.Child = LiquidGlassTheme.CreateSfIcon(
                    _nightShiftActive ? "sun" : "moon",
                    11.5,
                    _nightShiftActive ? Brushes.White : LiquidGlassTheme.SecondaryTextBrush);
            }
            if (_nightShiftPillText != null)
            {
                _nightShiftPillText.Text = _nightShiftActive ? "Вкл" : "Выкл";
                _nightShiftPillText.Foreground = _nightShiftActive ? Brushes.White : LiquidGlassTheme.SecondaryTextBrush;
            }
        }

        public void ApplyThemeVisuals()
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            _card.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
            _card.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            _sheenOverlay.Background = LiquidGlassTheme.CreateTopSheenBrush();
            ApplyPillSliderTheme(_brightnessPill, dark);
            ApplyPillSliderTheme(_volumePill, dark);

            Brush tileBg = LiquidGlassTheme.CreateGlassTileBrush(false);
            Brush divider = LiquidGlassTheme.DividerBrush;
            for (int i = 0; i < _glassContainers.Count; i++)
            {
                _glassContainers[i].Background = tileBg;
                _glassContainers[i].BorderBrush = divider;
            }
            if (_dispDivider != null)
            {
                _dispDivider.Background = divider;
            }

            Brush primary = LiquidGlassTheme.PrimaryTextBrush;
            for (int i = 0; i < _primaryLabels.Count; i++)
            {
                _primaryLabels[i].Foreground = primary;
            }

            Brush secondary = LiquidGlassTheme.SecondaryTextBrush;
            for (int i = 0; i < _secondaryLabels.Count; i++)
            {
                _secondaryLabels[i].Foreground = secondary;
            }

            Brush muted = LiquidGlassTheme.MutedTextBrush;
            for (int i = 0; i < _mutedLabels.Count; i++)
            {
                _mutedLabels[i].Foreground = muted;
            }

            ApplyFocusVisuals(dark);
            ApplyNightShiftPillVisuals();

            if (_coverBorder != null)
            {
                _coverBorder.Background = dark ? _coverBgDark : _coverBgLight;
                _coverBorder.BorderBrush = divider;
            }
            if (_ccScrubber != null) _ccScrubber.ApplyThemeVisuals();
            if (_ccSessionSwitcher != null) _ccSessionSwitcher.ApplyThemeVisuals();
            if (_bgTasksChevronHost != null)
            {
                _bgTasksChevronHost.Child = LiquidGlassTheme.CreateSfIcon("chevron-right", 13.0, muted);
            }
            UpdateIconCircle(_connSettingsDot, "settings", 13.5, false);
            UpdateIconCircle(_screenshotDot, "screenshot", 13.5, true);
            UpdateIconCircle(_bgTasksDot, "apps", 14.0, false);
            UpdateIconCircle(_stacksDot, "folder", 13.5, _stacksActive);
            UpdateIconCircle(_clipboardDot, "note", 13.5, false);

            if (_ccRewind10Chip != null)
            {
                _ccRewind10Chip.Background = dark ? _dotInactiveDark : _dotInactiveLight;
                _ccRewind10Chip.Child = LiquidGlassTheme.CreateSfIcon("rewind-10", 12.5, primary);
            }
            if (_ccPrevChip != null)
            {
                _ccPrevChip.Background = dark ? _dotInactiveDark : _dotInactiveLight;
                _ccPrevChip.Child = LiquidGlassTheme.CreateSfIcon("prev", 13.0, primary);
            }
            if (_ccNextChip != null)
            {
                _ccNextChip.Background = dark ? _dotInactiveDark : _dotInactiveLight;
                _ccNextChip.Child = LiquidGlassTheme.CreateSfIcon("next", 13.0, primary);
            }
            if (_ccForward10Chip != null)
            {
                _ccForward10Chip.Background = dark ? _dotInactiveDark : _dotInactiveLight;
                _ccForward10Chip.Child = LiquidGlassTheme.CreateSfIcon("forward-10", 12.5, primary);
            }
            _ccLastAccentColor = Colors.Transparent;
            UpdateMiniplayerUI();
        }

        public void ShowAnimated()
        {
            _isClosing = false;
            NetworkHelper.RefreshStatusAsync();
            RefreshState();
            Left = SystemParameters.PrimaryScreenWidth - Width - 12;
            Top = (ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.ShowTopBar) ? 34 : 12;
            if (_scaleTransform != null)
            {
                _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _scaleTransform.ScaleX = 0.94;
                _scaleTransform.ScaleY = 0.94;
            }
            if (_translateTransform != null)
            {
                _translateTransform.BeginAnimation(TranslateTransform.YProperty, null);
                _translateTransform.Y = -14.0;
            }
            _card.Opacity = 0.0;
            Show();
            Activate();

            AnimationHelper.SpringSlideDownIn(_card, _translateTransform, _scaleTransform, -14.0, 240);
        }

        public void HideAnimated(Action onCompleted = null)
        {
            if (_isClosing || !IsVisible)
            {
                if (!IsVisible && onCompleted != null) onCompleted();
                return;
            }
            _isClosing = true;
            if (_ccEqBars != null) _ccEqBars.ForceStop();
            AnimationHelper.SlideUpAndFadeOut(_card, _translateTransform, -12.0, 130, delegate
            {
                Hide();
                _isClosing = false;
                if (onCompleted != null) onCompleted();
            });
        }

        private void UpdateMiniplayerUI()
        {
            NowPlayingInfo info = NowPlayingManager.Instance.CurrentInfo;
            if (info == null) return;

            bool dark = LiquidGlassTheme.IsDarkMode;
            if (_ccAccentBrush == null || _ccLastAccentColor != info.AccentColor || _ccLastCustomAccent != info.HasCustomAccent || _ccLastGlowDark != dark)
            {
                _ccLastAccentColor = info.AccentColor;
                _ccLastCustomAccent = info.HasCustomAccent;
                _ccLastGlowDark = dark;
                _ccAccentBrush = MediaUiBrushes.CreateDynamicAccentGradient(info.AccentColor, info.HasCustomAccent);
                if (_ccMediaGlow != null)
                {
                    _ccMediaGlow.Background = MediaUiBrushes.CreateAmbientGlowBrush(info.AccentColor, info.HasCustomAccent, dark);
                }
                if (_ccPlayPauseChip != null) _ccPlayPauseChip.Background = _ccAccentBrush;
                if (_ccEqBars != null) _ccEqBars.SetAccentBrush(_ccAccentBrush);
                if (_ccMediaSourceIconHost != null) _ccMediaSourceIconHost.Child = LiquidGlassTheme.CreateSfIcon("music", 12.0, _ccAccentBrush);
                if (_ccMediaSource != null) _ccMediaSource.Foreground = _ccAccentBrush;
            }

            if (_ccMediaSource != null) _ccMediaSource.Text = info.SourceApp;
            if (_ccSessionSwitcher != null) _ccSessionSwitcher.Update(info);
            if (_ccTrackTitle != null) _ccTrackTitle.Text = info.Title;
            if (_ccTrackArtist != null) _ccTrackArtist.Text = info.Artist;

            bool playing = info.HasActiveMedia && info.IsPlaying;
            if (_ccEqBars != null)
            {
                _ccEqBars.Visibility = info.HasActiveMedia ? Visibility.Visible : Visibility.Collapsed;
                _ccEqBars.SetPlaying(playing && IsVisible);
            }
            if (_ccMediaStatus != null)
            {
                _ccMediaStatus.Text = info.HasActiveMedia
                    ? (info.IsLiveStream ? "Прямой эфир" : (info.IsPlaying ? "Сейчас играет" : "Пауза"))
                    : "Ожидание";
            }

            if (_ccPlayPauseChip != null && (_ccPlayPauseChip.Child == null || _ccLastPlayingState != playing))
            {
                _ccLastPlayingState = playing;
                _ccPlayPauseChip.Child = LiquidGlassTheme.CreateSfIcon(playing ? "pause" : "play", 14.5, Brushes.White);
            }

            if (_ccRewind10Chip != null) _ccRewind10Chip.Visibility = info.CanSeek ? Visibility.Visible : Visibility.Collapsed;
            if (_ccForward10Chip != null) _ccForward10Chip.Visibility = info.CanSeek ? Visibility.Visible : Visibility.Collapsed;

            if (info.CoverImage != null)
            {
                _ccCoverImage.Source = info.CoverImage;
                _ccCoverImage.Visibility = Visibility.Visible;
                _ccCoverFallback.Visibility = Visibility.Collapsed;
            }
            else
            {
                _ccCoverImage.Source = null;
                _ccCoverImage.Visibility = Visibility.Collapsed;
                _ccCoverFallback.Visibility = Visibility.Visible;
            }

            if (_ccScrubber != null) _ccScrubber.Update(info);
        }

        private void RefreshVolumeState()
        {
            try
            {
                bool isMuted;
                int vol = AudioHelper.GetMasterVolume(out isMuted);
                double val01 = isMuted ? 0.0 : (vol / 100.0);
                if (_setVolumeVisual != null)
                {
                    _suppressVolumeChange = true;
                    try { _setVolumeVisual(val01); }
                    finally { _suppressVolumeChange = false; }
                }
                if (_volumeValueText != null)
                {
                    _volumeValueText.Text = isMuted ? "Без звука" : (vol.ToString(CultureInfo.InvariantCulture) + "%");
                }
            }
            catch { }
        }

        public void RefreshState()
        {
            ApplyThemeVisuals();

            bool dark = LiquidGlassTheme.IsDarkMode;
            _darkModeSub.Text = dark ? "Тёмная тема" : "Светлая тема";
            UpdateIconCircle(_darkModeDot, dark ? "moon" : "sun", 13.5, dark);

            bool iconsVis = NativeMethods.AreDesktopIconsVisible();
            _iconsSub.Text = iconsVis ? "Показаны" : "Скрыты";
            UpdateIconCircle(_iconsDot, "eye", 13.5, iconsVis);

            bool widgetsVis = ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.ShowDesktopWidgets;
            _widgetsSub.Text = widgetsVis ? "Показаны" : "Скрыты";
            UpdateIconCircle(_widgetsDot, "widgets", 13.5, widgetsVis);

            bool autoHide = ShellController.Instance != null && ShellController.Instance.DockAutoHide;
            _dockHideSub.Text = autoHide ? "Автоскрытие" : "Всегда виден";
            UpdateIconCircle(_dockHideDot, "dock", 13.5, autoHide);

            bool stageActive = ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.EnableStageManager;
            if (_stageManagerSub != null)
            {
                _stageManagerSub.Text = stageActive ? "Включён" : "Выключен";
                UpdateIconCircle(_stageManagerDot, "stage", 13.5, stageActive);
            }

            _focusActive = ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.FocusModeEnabled;
            ApplyFocusVisuals(dark);

            _stacksActive = ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.EnableDesktopStacks;
            if (_stacksSub != null)
            {
                _stacksSub.Text = _stacksActive ? "Включены" : "Выключены";
            }
            UpdateIconCircle(_stacksDot, "folder", 13.5, _stacksActive);

            int cbCount = 0;
            try
            {
                if (ShellController.Instance != null)
                {
                    List<ClipboardHistoryItem> cbItems = ShellController.Instance.GetClipboardHistorySnapshot();
                    if (cbItems != null) cbCount = cbItems.Count;
                }
            }
            catch { }
            if (_clipboardSub != null)
            {
                _clipboardSub.Text = cbCount > 0 ? ("Записей: " + cbCount.ToString(CultureInfo.InvariantCulture)) : "История";
            }
            UpdateIconCircle(_clipboardDot, "note", 13.5, false);

            _nightShiftActive = ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.NightShiftEnabled;
            ApplyNightShiftPillVisuals();

            if (_batteryRowCard != null)
            {
                PowerSnapshot bat = PowerHelper.GetStatus();
                if (bat.HasBattery)
                {
                    _batteryRowCard.Visibility = Visibility.Visible;
                    _batteryRowTitle.Text = string.Format("Батарея: {0}%", bat.Percent);
                    string rem = PowerHelper.FormatRemainingTime(bat.RemainingMinutes);
                    string status = bat.IsCharging ? "Заряжается от сети" : (bat.IsOnAc ? "Питание от сети" : "Работа от батареи");
                    if (!string.IsNullOrEmpty(rem)) status += " • " + rem;
                    if (bat.IsBatterySaver) status += " • Экономия";
                    _batteryRowSub.Text = status;
                }
                else
                {
                    _batteryRowCard.Visibility = Visibility.Collapsed;
                }
            }

            if (_setBrightnessVisual != null && ShellController.Instance != null)
            {
                double b = Math.Max(25.0, Math.Min(100.0, ShellController.Instance.SimulatedBrightness));
                double b01 = (b - 25.0) / 75.0;
                _suppressBrightnessChange = true;
                try { _setBrightnessVisual(b01); }
                finally { _suppressBrightnessChange = false; }
                if (_brightnessValueText != null)
                {
                    _brightnessValueText.Text = ((int)Math.Round(b)).ToString(CultureInfo.InvariantCulture) + "%";
                }
            }

            RefreshVolumeState();

            NetworkStatusInfo net = NetworkHelper.CachedStatus ?? new NetworkStatusInfo();
            string nextNetIcon = (net.IsConnected && net.Kind == NetworkKind.Ethernet) ? "ethernet" : "wifi";
            bool nextNetActive = net.IsConnected || (NetworkHelper.HasWifiRadio && NetworkHelper.IsWifiEnabled);
            if (_connWifiSub != null)
            {
                if (net.IsConnected)
                {
                    if (net.Kind == NetworkKind.WiFi)
                    {
                        _connWifiSub.Text = !string.IsNullOrEmpty(net.Ssid) ? net.Ssid : "Wi-Fi";
                    }
                    else if (net.Kind == NetworkKind.Ethernet)
                    {
                        _connWifiSub.Text = "Ethernet";
                    }
                    else
                    {
                        _connWifiSub.Text = net.InterfaceName;
                    }
                }
                else
                {
                    _connWifiSub.Text = (NetworkHelper.HasWifiRadio && !NetworkHelper.IsWifiEnabled) ? "Выкл." : "Отключено";
                }
            }
            if (_connWifiDot != null)
            {
                _connWifiIconName = nextNetIcon;
                _connWifiActive = nextNetActive;
                UpdateIconCircle(_connWifiDot, _connWifiIconName, 13.5, _connWifiActive);
            }

            bool btActive = BluetoothHelper.HasBluetoothRadio && BluetoothHelper.IsBluetoothEnabled;
            if (_connBtSub != null)
            {
                _connBtSub.Text = !BluetoothHelper.HasBluetoothRadio
                    ? "Нет модуля"
                    : (BluetoothHelper.IsBluetoothEnabled ? "Вкл." : "Выкл.");
            }
            if (_connBtDot != null)
            {
                _connBtActive = btActive;
                UpdateIconCircle(_connBtDot, "bluetooth", 13.5, _connBtActive);
            }

            UpdateMiniplayerUI();
        }
    }
}
