using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace MacOSTahoe
{
    public class LauncherSettingsWindow : Window, IThemeRefreshable
    {
        private static readonly Brush _badgeBlueBrush = LiquidGlassTheme.CreateFrozenLinearBrush(new Point(0, 0), new Point(0, 1), new GradientStop(Color.FromRgb(56, 168, 255), 0.0), new GradientStop(Color.FromRgb(10, 132, 255), 1.0));
        private static readonly Brush _badgePurpleBrush = LiquidGlassTheme.CreateFrozenLinearBrush(new Point(0, 0), new Point(0, 1), new GradientStop(Color.FromRgb(210, 114, 255), 0.0), new GradientStop(Color.FromRgb(175, 82, 222), 1.0));
        private static readonly Brush _badgeGreenBrush = LiquidGlassTheme.CreateFrozenLinearBrush(new Point(0, 0), new Point(0, 1), new GradientStop(Color.FromRgb(64, 224, 108), 0.0), new GradientStop(Color.FromRgb(40, 205, 65), 1.0));
        private static readonly Brush _badgeOrangeBrush = LiquidGlassTheme.CreateFrozenLinearBrush(new Point(0, 0), new Point(0, 1), new GradientStop(Color.FromRgb(255, 179, 64), 0.0), new GradientStop(Color.FromRgb(255, 149, 0), 1.0));
        private static readonly Brush _badgeGrayBrush = LiquidGlassTheme.CreateFrozenLinearBrush(new Point(0, 0), new Point(0, 1), new GradientStop(Color.FromRgb(162, 162, 170), 0.0), new GradientStop(Color.FromRgb(120, 120, 128), 1.0));

        private static readonly Brush _sidebarBgDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(52, 0, 0, 0));
        private static readonly Brush _sidebarBgLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(24, 18, 28, 48));

        private static readonly Brush _dangerFillSoft = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(32, 255, 69, 58));
        private static readonly Brush _dangerRimSoft = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(95, 255, 69, 58));
        private static readonly Brush _wpOverlayScrim = LiquidGlassTheme.CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(0, 12, 14, 20), 0.0),
            new GradientStop(Color.FromArgb(208, 12, 14, 20), 1.0));

        private static readonly Dictionary<string, BitmapImage> _wallpaperThumbCache =
            new Dictionary<string, BitmapImage>(StringComparer.OrdinalIgnoreCase);

        private Border _outer;
        private Grid _clippedRoot;
        private Border _topSheen;
        private Border _sidebar;
        private TextBlock _sidebarTitle;
        private TextBlock _sidebarSubtitle;
        private TextBox _sidebarSearchBox;
        private string _sidebarFilterText = "";
        private StackPanel _navStack;
        private Border _contentHost;

        private ScaleTransform _scaleTransform;
        private int _activeTab = 0;
        private bool _isHiding = false;
        private int _hideGen = 0;
        private DispatcherTimer _dockSliderDebounceTimer;
        private bool _pendingRebuildDock = false;

        public LauncherSettingsWindow()
        {
            Title = "Настройки Tahoe Launcher";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Width = 820;
            Height = Math.Min(600, Math.Max(420, SystemParameters.WorkArea.Height - 40));
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            BuildUI();

            IsVisibleChanged += delegate(object s, DependencyPropertyChangedEventArgs e)
            {
                if (e.NewValue is bool && (bool)e.NewValue)
                {
                    if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                    _hideGen++;
                    _isHiding = false;
                    Height = Math.Min(600, Math.Max(420, SystemParameters.WorkArea.Height - 40));
                    if (_outer != null && _scaleTransform != null)
                    {
                        _outer.BeginAnimation(UIElement.OpacityProperty, null);
                        _outer.Opacity = 0.0;
                        AnimationHelper.SpringPopIn(_outer, _scaleTransform, 0.90, 240, null);
                    }
                }
            };

            Closing += delegate(object s, CancelEventArgs e)
            {
                if (_dockSliderDebounceTimer != null && _dockSliderDebounceTimer.IsEnabled)
                {
                    _dockSliderDebounceTimer.Stop();
                    CommitDockSliderChanges();
                }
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
        }

        public void HideAnimated()
        {
            if (_isHiding || !IsVisible) return;
            _isHiding = true;
            if (_dockSliderDebounceTimer != null && _dockSliderDebounceTimer.IsEnabled)
            {
                _dockSliderDebounceTimer.Stop();
                CommitDockSliderChanges();
            }
            if (_outer != null && _scaleTransform != null)
            {
                int myGen = ++_hideGen;
                AnimationHelper.ScaleAndFadeOut(_outer, _scaleTransform, 0.94, 140, delegate
                {
                    if (myGen != _hideGen) return;
                    Hide();
                    _isHiding = false;
                    if (_outer != null) _outer.Opacity = 0.0;
                });
            }
            else
            {
                Hide();
                _isHiding = false;
            }
        }

        private void ScheduleDockSliderSave(bool rebuildDock)
        {
            if (rebuildDock) _pendingRebuildDock = true;
            if (_dockSliderDebounceTimer == null)
            {
                _dockSliderDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
                _dockSliderDebounceTimer.Tick += delegate
                {
                    _dockSliderDebounceTimer.Stop();
                    CommitDockSliderChanges();
                };
            }
            _dockSliderDebounceTimer.Stop();
            _dockSliderDebounceTimer.Start();
        }

        private void CommitDockSliderChanges()
        {
            if (ShellController.Instance == null) return;
            ShellController.Instance.SaveConfig();
            if (_pendingRebuildDock)
            {
                _pendingRebuildDock = false;
                if (ShellController.Instance.Dock != null)
                {
                    ShellController.Instance.Dock.RebuildDockVisuals();
                }
            }
        }

        private void BuildUI()
        {
            const double cardRadius = 24.0;
            _scaleTransform = new ScaleTransform(1.0, 1.0);

            _outer = new Border
            {
                Margin = new Thickness(18),
                CornerRadius = new CornerRadius(cardRadius),
                Background = LiquidGlassTheme.CreateCardGlassBrush(true),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Effect = LiquidGlassTheme.CreateSoftShadow(32.0, 10.0, 0.60),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _scaleTransform,
                Opacity = 0.0
            };

            _clippedRoot = new Grid();
            _clippedRoot.SizeChanged += delegate
            {
                double w = _clippedRoot.ActualWidth;
                double h = _clippedRoot.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), cardRadius - 1.0, cardRadius - 1.0);
                    if (clip.CanFreeze) clip.Freeze();
                    _clippedRoot.Clip = clip;
                }
            };

            Grid mainGrid = new Grid();
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(232) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left Sidebar
            _sidebar = new Border
            {
                Background = LiquidGlassTheme.IsDarkMode ? _sidebarBgDark : _sidebarBgLight,
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(14, 16, 14, 16)
            };
            _sidebar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            StackPanel sideStack = new StackPanel();

            StackPanel traffic = LiquidGlassTheme.CreateTrafficLights(
                delegate { HideAnimated(); },
                delegate { WindowState = WindowState.Minimized; },
                null);
            traffic.Margin = new Thickness(4, 2, 0, 18);
            sideStack.Children.Add(traffic);

            _sidebarTitle = new TextBlock
            {
                Text = "Настройки",
                FontSize = 19,
                FontWeight = FontWeights.Bold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                Margin = new Thickness(6, 0, 0, 2)
            };
            sideStack.Children.Add(_sidebarTitle);

            _sidebarSubtitle = new TextBlock
            {
                Text = "Tahoe Liquid Glass v26.4",
                FontSize = 11.5,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                Margin = new Thickness(6, 0, 0, 12)
            };
            sideStack.Children.Add(_sidebarSubtitle);

            // Real-time sidebar search filter box
            Border searchWrap = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid searchGrid = new Grid();
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            UIElement sIcon = LiquidGlassTheme.CreateSfIcon("search", 12.0, LiquidGlassTheme.MutedTextBrush);
            FrameworkElement sIconFe = sIcon as FrameworkElement;
            if (sIconFe != null)
            {
                sIconFe.Margin = new Thickness(0, 0, 6, 0);
                sIconFe.VerticalAlignment = VerticalAlignment.Center;
            }
            Grid.SetColumn(sIcon, 0);
            searchGrid.Children.Add(sIcon);

            TextBlock searchPlaceholder = new TextBlock
            {
                Text = "Поиск",
                FontSize = 12.0,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            Grid.SetColumn(searchPlaceholder, 1);
            searchGrid.Children.Add(searchPlaceholder);

            _sidebarSearchBox = new TextBox
            {
                FontSize = 12.0,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                CaretBrush = LiquidGlassTheme.AccentBlueBrush,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _sidebarSearchBox.TextChanged += delegate
            {
                _sidebarFilterText = (_sidebarSearchBox.Text ?? "").Trim();
                searchPlaceholder.Visibility = string.IsNullOrEmpty(_sidebarFilterText) ? Visibility.Visible : Visibility.Collapsed;
                RefreshSidebarFilter();
            };
            Grid.SetColumn(_sidebarSearchBox, 1);
            searchGrid.Children.Add(_sidebarSearchBox);
            searchWrap.Child = searchGrid;
            sideStack.Children.Add(searchWrap);

            _navStack = new StackPanel();
            sideStack.Children.Add(_navStack);
            _sidebar.Child = sideStack;
            Grid.SetColumn(_sidebar, 0);
            mainGrid.Children.Add(_sidebar);

            // Right Content Area
            _contentHost = new Border
            {
                Padding = new Thickness(22, 18, 20, 18)
            };
            Grid.SetColumn(_contentHost, 1);
            mainGrid.Children.Add(_contentHost);

            _clippedRoot.Children.Add(mainGrid);

            _topSheen = new Border
            {
                Height = 36.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            _clippedRoot.Children.Add(_topSheen);

            _outer.Child = _clippedRoot;
            Content = _outer;

            SwitchTab(0);
        }

        public void ApplyThemeVisuals()
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            if (_outer != null)
            {
                _outer.Background = WallpaperVibrancyHelper.CreateBackdropBrushForElement(_outer, dark, 0.94);
                _outer.BorderBrush = LiquidGlassTheme.CreateOuterHairlineBorderBrush();
            }
            if (_sidebarSearchBox != null)
            {
                _sidebarSearchBox.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            }
            if (_topSheen != null)
            {
                _topSheen.Background = LiquidGlassTheme.CreateTopSheenBrush();
            }
            if (_sidebar != null)
            {
                _sidebar.Background = dark ? _sidebarBgDark : _sidebarBgLight;
                _sidebar.BorderBrush = LiquidGlassTheme.DividerBrush;
            }
            if (_sidebarTitle != null) _sidebarTitle.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_sidebarSubtitle != null) _sidebarSubtitle.Foreground = LiquidGlassTheme.MutedTextBrush;
            if (_navStack != null && _contentHost != null)
            {
                SwitchTab(_activeTab);
            }
        }

        public void RefreshAllTabs()
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            ApplyThemeVisuals();
        }

        private static Border CreateSettingsIconBadge(string sfIconName, Brush bgBrush, double boxSize, double iconSize)
        {
            Border badge = new Border
            {
                Width = boxSize,
                Height = boxSize,
                CornerRadius = new CornerRadius(Math.Round(boxSize * 0.28)),
                Background = bgBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.Child = LiquidGlassTheme.CreateSfIcon(sfIconName, iconSize, Brushes.White);
            return badge;
        }

        private void RefreshSidebarFilter()
        {
            if (_navStack == null) return;
            string q = (_sidebarFilterText ?? "").Trim().ToLowerInvariant();
            string[] tabKeywords = new string[]
            {
                "оболочка вид тема верхняя панель озу стол виджеты обои прозрачн символы hud",
                "dock панель значки размер зум автоскрытие форма сглажива",
                "каталог программы избранное скрытые",
                "хоткеи клавиши система автозапуск трей"
            };
            int firstVisible = -1;
            for (int i = 0; i < _navStack.Children.Count && i < tabKeywords.Length; i++)
            {
                UIElement child = _navStack.Children[i];
                bool match = string.IsNullOrEmpty(q) || tabKeywords[i].IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                child.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                if (match && firstVisible < 0) firstVisible = i;
            }
            if (!string.IsNullOrEmpty(q) && firstVisible >= 0 && firstVisible != _activeTab)
            {
                _activeTab = firstVisible;
                if (_activeTab == 0) _contentHost.Child = BuildAppearanceTab();
                else if (_activeTab == 1) _contentHost.Child = BuildDockManagerTab();
                else if (_activeTab == 2) _contentHost.Child = BuildCatalogTab();
                else _contentHost.Child = BuildSystemTab();
            }
        }

        public void SwitchTab(int tabIdx)
        {
            if (tabIdx < 0) tabIdx = 0;
            if (tabIdx > 3) tabIdx = 3;
            _activeTab = tabIdx;
            _navStack.Children.Clear();

            string[] tabTitles = new string[]
            {
                "Оболочка и вид",
                "Панель Dock",
                "Каталог программ",
                "Хоткеи и система"
            };
            string[] tabIcons = new string[]
            {
                "palette",
                "dock",
                "apps",
                "command"
            };
            Brush[] tabBadges = new Brush[]
            {
                _badgeBlueBrush,
                _badgePurpleBrush,
                _badgeGreenBrush,
                _badgeOrangeBrush
            };

            for (int i = 0; i < tabTitles.Length; i++)
            {
                int idx = i;
                bool active = (i == _activeTab);
                Border navItem = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Background = active ? LiquidGlassTheme.AccentBlueBrush : Brushes.Transparent,
                    Padding = new Thickness(9, 7, 10, 7),
                    Margin = new Thickness(0, 2, 0, 2),
                    Cursor = Cursors.Hand
                };

                StackPanel row = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Border iconBadge = CreateSettingsIconBadge(tabIcons[i], tabBadges[i], 24.0, 13.0);
                iconBadge.Margin = new Thickness(0, 0, 10, 0);
                row.Children.Add(iconBadge);

                TextBlock label = new TextBlock
                {
                    Text = tabTitles[i],
                    FontSize = 13,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium,
                    Foreground = active ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush,
                    VerticalAlignment = VerticalAlignment.Center
                };
                row.Children.Add(label);
                navItem.Child = row;

                if (!active)
                {
                    navItem.MouseEnter += delegate { navItem.Background = LiquidGlassTheme.CreateHoverPillBrush(); };
                    navItem.MouseLeave += delegate { navItem.Background = Brushes.Transparent; };
                }

                navItem.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    SwitchTab(idx);
                };
                _navStack.Children.Add(navItem);
            }

            if (_activeTab == 0) _contentHost.Child = BuildAppearanceTab();
            else if (_activeTab == 1) _contentHost.Child = BuildDockManagerTab();
            else if (_activeTab == 2) _contentHost.Child = BuildCatalogTab();
            else _contentHost.Child = BuildSystemTab();
        }

        private UIElement BuildAppearanceTab()
        {
            LauncherConfig cfg = (ShellController.Instance != null && ShellController.Instance.Config != null)
                ? ShellController.Instance.Config
                : new LauncherConfig();
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0) };
            StackPanel sp = new StackPanel();

            sp.Children.Add(CreateSectionHeader("Модули оболочки и рабочего стола", "desktop", _badgeBlueBrush));
            sp.Children.Add(CreateToggleRow("Верхняя строка меню (Top Bar)", "Глобальное меню, индикатор раскладки, ОЗУ и часы", cfg.ShowTopBar, delegate(bool v)
            {
                cfg.ShowTopBar = v;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SaveConfig();
                    ShellController.Instance.ApplyModuleVisibility();
                }
            }));
            sp.Children.Add(CreateToggleRow("Нижняя панель Dock", "Интерактивный Dock с физикой волны 120+ Гц", cfg.ShowDock, delegate(bool v)
            {
                cfg.ShowDock = v;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SaveConfig();
                    ShellController.Instance.ApplyModuleVisibility();
                }
            }));
            sp.Children.Add(CreateToggleRow("Виджеты рабочего стола", "Виджеты времени, телеметрии ПК, избранного и заметок", cfg.ShowDesktopWidgets, delegate(bool v)
            {
                cfg.ShowDesktopWidgets = v;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SaveConfig();
                    ShellController.Instance.ApplyModuleVisibility();
                }
            }));
            sp.Children.Add(CreateToggleRow("Скрывать панель задач Windows 11", "Убирает стандартный таскбар для чистого вида", cfg.HideWindowsTaskbar, delegate(bool v)
            {
                cfg.HideWindowsTaskbar = v;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.TaskbarTemporarilyShown = false;
                    ShellController.Instance.SaveConfig();
                    ShellController.Instance.ApplyModuleVisibility();
                }
            }));
            sp.Children.Add(CreateToggleRow("Открывать «Приложения» по клавише Win", "Одиночное нажатие Win открывает лаунчер (Win+E/R/S работают штатно)", cfg.InterceptWinKey, delegate(bool v)
            {
                cfg.InterceptWinKey = v;
                if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
            }));
            bool autostartEnabled = (ShellController.Instance != null) && ShellController.Instance.IsAutostartEnabled();
            sp.Children.Add(CreateToggleRow("Автозапуск вместе с Windows", "Автоматически запускать Tahoe Launcher при входе в систему", autostartEnabled, delegate(bool v)
            {
                if (ShellController.Instance != null) ShellController.Instance.SetAutostartEnabled(v);
            }));
            sp.Children.Add(CreateToggleRow("Верхняя строка на доп. мониторах", "Отображать компактный Top Bar на подключённых вторых дисплеях", cfg.ShowSecondaryTopBars, delegate(bool v)
            {
                cfg.ShowSecondaryTopBars = v;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SaveConfig();
                    ShellController.Instance.SyncSecondaryTopBars();
                }
            }));
            sp.Children.Add(CreateToggleRow("Dock следует за курсором", "Переносить Dock на монитор при удержании курсора у нижнего края", cfg.DockFollowsCursorMonitor, delegate(bool v)
            {
                cfg.DockFollowsCursorMonitor = v;
                if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
            }));
            sp.Children.Add(CreateToggleRow("Глобальное меню приложений (Win32)", "Показывать меню активного окна прямо в Top Bar (с откатом на меню Tahoe)", cfg.EnableGlobalAppMenu, delegate(bool v)
            {
                cfg.EnableGlobalAppMenu = v;
                if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
            }));
            sp.Children.Add(CreateToggleRow("Баннеры уведомлений Liquid Glass", "Показывать карточки уведомлений (скрываются в режиме «Фокус»)", cfg.EnableNotificationBanners, delegate(bool v)
            {
                cfg.EnableNotificationBanners = v;
                if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
            }));
            Border testNotifBtn = CreateSmallButton("bell", "Тест уведомления", delegate
            {
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.ShowNotification(
                        "Tahoe Liquid Glass",
                        "Баннеры уведомлений работают корректно!",
                        "Система",
                        "bell",
                        null,
                        false);
                }
            }, false);
            testNotifBtn.HorizontalAlignment = HorizontalAlignment.Left;
            testNotifBtn.Margin = new Thickness(0, 2, 0, 8);
            sp.Children.Add(testNotifBtn);

            sp.Children.Add(CreateSectionHeader("Постановщик (Stage Manager)", "stage", _badgePurpleBrush));
            sp.Children.Add(CreateToggleRow("Включить Постановщик (Stage Manager)", "Упорядочивает открытые окна, удерживая активное по центру, а остальные слева", cfg.EnableStageManager, delegate(bool v)
            {
                if (ShellController.Instance != null && ShellController.Instance.Config != null)
                {
                    if (ShellController.Instance.Config.EnableStageManager != v)
                    {
                        ShellController.Instance.ToggleStageManager();
                    }
                }
                else
                {
                    cfg.EnableStageManager = v;
                }
            }));
            sp.Children.Add(CreateToggleRow("Скрывать боковую панель миниатюр", "Панель появляется только при подведении курсора к левому краю экрана", cfg.StageManagerAutoHide, delegate(bool v)
            {
                cfg.StageManagerAutoHide = v;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SaveConfig();
                    if (ShellController.Instance.StageManager != null) ShellController.Instance.StageManager.ApplyAutoHideSetting();
                }
            }));
            sp.Children.Add(CreateToggleRow("Группировать окна одного приложения", "Собирает несколько окон одной программы в аккуратную стопку", cfg.StageManagerGroupSameApp, delegate(bool v)
            {
                cfg.StageManagerGroupSameApp = v;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SaveConfig();
                    if (ShellController.Instance.StageManager != null) ShellController.Instance.StageManager.RefreshShelf();
                }
            }));
            sp.Children.Add(CreateToggleRow("Центрировать активное окно", "Автоматически размещает рабочее приложение по центру экрана", cfg.StageManagerAutoCenter, delegate(bool v)
            {
                cfg.StageManagerAutoCenter = v;
                if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
            }));

            sp.Children.Add(CreateSectionHeader("Рабочий стол и стопки", "desktop", _badgeGreenBrush));
            sp.Children.Add(CreateToggleRow("Сортировать значки справа налево", "Размещает значки колонками от правого края экрана влево", cfg.DesktopSortRightToLeft, delegate(bool v)
            {
                cfg.DesktopSortRightToLeft = v;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SaveConfig();
                    if (!cfg.EnableDesktopStacks)
                    {
                        ShellController.Instance.SortDesktop(cfg.DesktopSortMode);
                    }
                }
            }));
            sp.Children.Add(CreateToggleRow("Автосортировка рабочего стола", "Автоматически сортирует значки при изменении файлов на Рабочем столе", cfg.DesktopAutoSort, delegate(bool v)
            {
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SetDesktopAutoSort(v);
                }
                else
                {
                    cfg.DesktopAutoSort = v;
                }
            }));
            sp.Children.Add(CreateToggleRow("Стопки рабочего стола (Stacks)", "Группирует значки рабочего стола в интерактивные стопки по типу или дате", cfg.EnableDesktopStacks, delegate(bool v)
            {
                if (ShellController.Instance != null && ShellController.Instance.Config != null)
                {
                    if (ShellController.Instance.Config.EnableDesktopStacks != v)
                    {
                        ShellController.Instance.ToggleDesktopStacks();
                    }
                }
                else
                {
                    cfg.EnableDesktopStacks = v;
                }
            }));

            Border desktopActionsRow = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 3, 0, 3)
            };
            StackPanel desktopActionsStack = new StackPanel();
            desktopActionsStack.Children.Add(new TextBlock
            {
                Text = "Быстрая сортировка и выравнивание рабочего стола",
                FontSize = 12.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                Margin = new Thickness(0, 0, 0, 7)
            });
            WrapPanel desktopSortButtons = new WrapPanel();
            string[] sortBtnLabels = new string[] { "По типу", "По имени", "По дате", "По размеру" };
            string[] sortBtnModes = new string[] { "Kind", "Name", "DateModified", "Size" };
            string[] sortBtnIcons = new string[] { "desktop", "desktop", "clock", "desktop" };
            for (int i = 0; i < sortBtnLabels.Length; i++)
            {
                string capMode = sortBtnModes[i];
                Border sBtn = CreateSmallButton(sortBtnIcons[i], sortBtnLabels[i], delegate
                {
                    if (ShellController.Instance != null) ShellController.Instance.SortDesktop(capMode);
                }, false);
                sBtn.Margin = new Thickness(0, 0, 6, 4);
                desktopSortButtons.Children.Add(sBtn);
            }
            Border cleanUpBtn = CreateSmallButton("refresh", "Выровнять сетку", delegate
            {
                if (ShellController.Instance != null) ShellController.Instance.CleanUpDesktop();
            }, false);
            cleanUpBtn.Margin = new Thickness(0, 0, 0, 4);
            desktopSortButtons.Children.Add(cleanUpBtn);
            desktopActionsStack.Children.Add(desktopSortButtons);
            desktopActionsRow.Child = desktopActionsStack;
            sp.Children.Add(desktopActionsRow);

            sp.Children.Add(CreateSectionHeader("Дополнительные функции Tahoe", "star", _badgePurpleBrush));
            sp.Children.Add(CreateToggleRow("Прозрачная верхняя панель на рабочем столе", "Кристально чистый вид над обоями и размытие при открытых окнах", cfg.TransparentDesktopTopBar, delegate(bool v)
            {
                cfg.TransparentDesktopTopBar = v;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SaveConfig();
                    if (ShellController.Instance.TopBar != null) ShellController.Instance.TopBar.ApplyThemeVisuals();
                }
            }));
            sp.Children.Add(CreateToggleRow("Показывать индикатор ОЗУ в верхней панели", "Минималистичный режим скрывает лишние бейджи справа", cfg.ShowTopBarMemory, delegate(bool v)
            {
                cfg.ShowTopBarMemory = v;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SaveConfig();
                    if (ShellController.Instance.TopBar != null) ShellController.Instance.TopBar.ApplyThemeVisuals();
                }
            }));
            sp.Children.Add(CreateToggleRow("Показывать номер рабочего стола в панели", "Отображает компактную капсулу текущего пространства", cfg.ShowTopBarSpacePill, delegate(bool v)
            {
                cfg.ShowTopBarSpacePill = v;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SaveConfig();
                    if (ShellController.Instance.TopBar != null) ShellController.Instance.TopBar.ApplyThemeVisuals();
                }
            }));
            sp.Children.Add(CreateToggleRow("Компактные символы клавиш (⌘ ⌥ ⌃ ⇧)", "Использовать пиктограммы вместо длинных названий в меню", cfg.UseCompactKeySymbols, delegate(bool v)
            {
                cfg.UseCompactKeySymbols = v;
                if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
            }));
            sp.Children.Add(CreateToggleRow("Компактный HUD громкости и яркости в правом углу", "Отображать индикатор под верхней панелью вместо центра экрана", cfg.CompactTopRightOsd, delegate(bool v)
            {
                cfg.CompactTopRightOsd = v;
                if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
            }));
            sp.Children.Add(CreateToggleRow("Сглаживать сторонние значки Dock в единую форму", "Выравнивает классические иконки приложений на скруглённую плитку", cfg.NormalizeWin32DockIcons, delegate(bool v)
            {
                cfg.NormalizeWin32DockIcons = v;
                if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
            }));
            sp.Children.Add(CreateToggleRow("Приглушать виджеты при активных окнах", "Автоматически снижает яркость виджетов, когда открыты другие приложения", cfg.WidgetMonochromeWhenInactive, delegate(bool v)
            {
                cfg.WidgetMonochromeWhenInactive = v;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SaveConfig();
                    if (ShellController.Instance.DesktopWidgets != null) ShellController.Instance.DesktopWidgets.ApplyThemeVisuals();
                }
            }));
            sp.Children.Add(CreateToggleRow("Быстрый просмотр по Пробелу (Quick Look)", "Предпросмотр выделенного файла на Рабочем столе или в Проводнике по клавише Space", cfg.EnableQuickLookSpace, delegate(bool v)
            {
                cfg.EnableQuickLookSpace = v;
                if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
            }));
            sp.Children.Add(CreateToggleRow("История буфера обмена (Ctrl+Alt+V)", "Сохраняет скопированные тексты, изображения и списки файлов", cfg.EnableClipboardHistory, delegate(bool v)
            {
                cfg.EnableClipboardHistory = v;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SaveConfig();
                    if (ShellController.Instance.ClipboardHistory != null)
                    {
                        if (v) ShellController.Instance.ClipboardHistory.StartListening();
                        else ShellController.Instance.ClipboardHistory.StopListening();
                    }
                }
            }));
            sp.Children.Add(CreateToggleRow("Ночной свет (Night Shift)", "Мягкий тёплый оттенок экрана для работы в тёмное время суток", cfg.NightShiftEnabled, delegate(bool v)
            {
                if (ShellController.Instance != null && ShellController.Instance.Config != null)
                {
                    if (ShellController.Instance.Config.NightShiftEnabled != v)
                    {
                        ShellController.Instance.ToggleNightShift();
                    }
                }
                else
                {
                    cfg.NightShiftEnabled = v;
                }
            }));
            sp.Children.Add(CreateToggleRow("Фокус (Не беспокоить)", "Отображает активный статус «Не беспокоить» в строке меню", cfg.FocusModeEnabled, delegate(bool v)
            {
                if (ShellController.Instance != null && ShellController.Instance.Config != null)
                {
                    if (ShellController.Instance.Config.FocusModeEnabled != v)
                    {
                        ShellController.Instance.ToggleFocusMode();
                    }
                }
                else
                {
                    cfg.FocusModeEnabled = v;
                }
            }));

            sp.Children.Add(CreateSectionHeader("Горячие углы экрана (Hot Corners)", "spaces", _badgeOrangeBrush));
            sp.Children.Add(CreateToggleRow("Включить горячие углы", "Запускает выбранное действие при подведении курсора к углу экрана", cfg.EnableHotCorners, delegate(bool v)
            {
                cfg.EnableHotCorners = v;
                if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
            }));
            sp.Children.Add(CreateHotCornerRow("Верхний левый угол", cfg.HotCornerTopLeft, delegate(string v)
            {
                cfg.HotCornerTopLeft = v;
                if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
            }));
            sp.Children.Add(CreateHotCornerRow("Верхний правый угол", cfg.HotCornerTopRight, delegate(string v)
            {
                cfg.HotCornerTopRight = v;
                if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
            }));
            sp.Children.Add(CreateHotCornerRow("Нижний левый угол", cfg.HotCornerBottomLeft, delegate(string v)
            {
                cfg.HotCornerBottomLeft = v;
                if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
            }));
            sp.Children.Add(CreateHotCornerRow("Нижний правый угол", cfg.HotCornerBottomRight, delegate(string v)
            {
                cfg.HotCornerBottomRight = v;
                if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
            }));

            sp.Children.Add(CreateSectionHeader("Размеры и анимация Dock", "dock", _badgeGrayBrush));
            sp.Children.Add(CreateSliderRow("Базовый размер иконок Dock", "dock", 38, 68, cfg.DockIconSize, "px", delegate(double v)
            {
                cfg.DockIconSize = Math.Round(v);
                ScheduleDockSliderSave(true);
            }));
            sp.Children.Add(CreateSliderRow("Сила увеличения при наведении (Zoom)", "maximize", 0, 36, cfg.DockZoomRange, "px", delegate(double v)
            {
                cfg.DockZoomRange = Math.Round(v);
                ScheduleDockSliderSave(false);
            }));

            sp.Children.Add(CreateSectionHeader("Обои рабочего стола 6K", "palette", _badgeGreenBrush));
            sp.Children.Add(BuildWallpaperGallery());

            sv.Content = sp;
            return sv;
        }

        private UIElement BuildWallpaperGallery()
        {
            StackPanel container = new StackPanel();
            WrapPanel wpWrap = new WrapPanel { Margin = new Thickness(0, 4, 0, 6) };

            string activeWallpaper = GetActiveWallpaperPath();
            List<Border> allRings = new List<Border>();
            List<Border> allChecks = new List<Border>();

            string wallpapersDir = (ShellController.Instance != null && !string.IsNullOrEmpty(ShellController.Instance.WallpapersDir))
                ? ShellController.Instance.WallpapersDir
                : IOPath.Combine(AppDomain.CurrentDomain.BaseDirectory, "wallpapers");

            if (!string.IsNullOrEmpty(wallpapersDir) && Directory.Exists(wallpapersDir))
            {
                string[] allDirFiles = Directory.GetFiles(wallpapersDir);
                List<string> imgList = new List<string>();
                for (int fi = 0; fi < allDirFiles.Length; fi++)
                {
                    string ext = IOPath.GetExtension(allDirFiles[fi]);
                    if (string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase))
                    {
                        imgList.Add(allDirFiles[fi]);
                    }
                }
                string[] files = imgList.ToArray();
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < files.Length; i++)
                {
                    string f = files[i];
                    string rawName = IOPath.GetFileNameWithoutExtension(f);
                    string displayName = FormatWallpaperName(rawName);
                    bool isSelected = !string.IsNullOrEmpty(activeWallpaper) &&
                                      (string.Equals(activeWallpaper, f, StringComparison.OrdinalIgnoreCase) ||
                                       string.Equals(IOPath.GetFileName(activeWallpaper), IOPath.GetFileName(f), StringComparison.OrdinalIgnoreCase));

                    ScaleTransform cardScale = new ScaleTransform(1.0, 1.0);
                    TranslateTransform cardLift = new TranslateTransform(0.0, 0.0);
                    TransformGroup cardTransform = new TransformGroup();
                    cardTransform.Children.Add(cardScale);
                    cardTransform.Children.Add(cardLift);

                    Border selectionRing = new Border
                    {
                        Width = 152,
                        Height = 112,
                        Margin = new Thickness(0, 0, 10, 10),
                        CornerRadius = new CornerRadius(15),
                        Padding = new Thickness(2.5),
                        BorderThickness = new Thickness(2.5),
                        BorderBrush = isSelected ? LiquidGlassTheme.AccentBlueBrush : Brushes.Transparent,
                        Cursor = Cursors.Hand,
                        ToolTip = displayName,
                        RenderTransformOrigin = new Point(0.5, 0.5),
                        RenderTransform = cardTransform
                    };

                    Border innerCard = new Border
                    {
                        CornerRadius = new CornerRadius(11.5),
                        Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                        BorderBrush = LiquidGlassTheme.DividerBrush,
                        BorderThickness = new Thickness(1)
                    };

                    Grid cardGrid = new Grid();
                    cardGrid.SizeChanged += delegate
                    {
                        double w = cardGrid.ActualWidth;
                        double h = cardGrid.ActualHeight;
                        if (w > 0.0 && h > 0.0)
                        {
                            RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), 11.0, 11.0);
                            if (clip.CanFreeze) clip.Freeze();
                            cardGrid.Clip = clip;
                        }
                    };

                    BitmapImage thumb = LoadWallpaperThumbnail(f);
                    if (thumb != null)
                    {
                        Image img = new Image
                        {
                            Source = thumb,
                            Stretch = Stretch.UniformToFill
                        };
                        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                        cardGrid.Children.Add(img);
                    }

                    Border bottomScrim = new Border
                    {
                        Height = 42,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Background = _wpOverlayScrim,
                        IsHitTestVisible = false
                    };
                    cardGrid.Children.Add(bottomScrim);

                    Grid footerRow = new Grid
                    {
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(8, 0, 8, 7)
                    };
                    footerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    footerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    TextBlock titleTxt = new TextBlock
                    {
                        Text = displayName,
                        FontSize = 11.0,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Brushes.White,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(titleTxt, 0);
                    footerRow.Children.Add(titleTxt);

                    Border checkCircle = new Border
                    {
                        Width = 18,
                        Height = 18,
                        CornerRadius = new CornerRadius(9),
                        Background = LiquidGlassTheme.AccentBlueBrush,
                        Visibility = isSelected ? Visibility.Visible : Visibility.Collapsed,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(4, 0, 0, 0)
                    };
                    checkCircle.Child = LiquidGlassTheme.CreateSfIcon("check", 10.5, Brushes.White);
                    Grid.SetColumn(checkCircle, 1);
                    footerRow.Children.Add(checkCircle);

                    cardGrid.Children.Add(footerRow);
                    innerCard.Child = cardGrid;
                    selectionRing.Child = innerCard;

                    allRings.Add(selectionRing);
                    allChecks.Add(checkCircle);

                    int capIndex = allRings.Count - 1;
                    string capFile = f;

                    selectionRing.MouseEnter += delegate
                    {
                        AnimationHelper.AnimateScale(cardScale, 1.035, 160);
                        DoubleAnimation liftAnim = new DoubleAnimation
                        {
                            To = -2.0,
                            Duration = TimeSpan.FromMilliseconds(160),
                            EasingFunction = AnimationHelper.SpringEaseOut
                        };
                        cardLift.BeginAnimation(TranslateTransform.YProperty, liftAnim);
                    };
                    selectionRing.MouseLeave += delegate
                    {
                        AnimationHelper.AnimateScale(cardScale, 1.0, 160);
                        DoubleAnimation dropAnim = new DoubleAnimation
                        {
                            To = 0.0,
                            Duration = TimeSpan.FromMilliseconds(160),
                            EasingFunction = AnimationHelper.DefaultEaseOut
                        };
                        cardLift.BeginAnimation(TranslateTransform.YProperty, dropAnim);
                    };
                    selectionRing.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        for (int r = 0; r < allRings.Count; r++)
                        {
                            allRings[r].BorderBrush = (r == capIndex) ? LiquidGlassTheme.AccentBlueBrush : Brushes.Transparent;
                            allChecks[r].Visibility = (r == capIndex) ? Visibility.Visible : Visibility.Collapsed;
                        }
                        if (ShellController.Instance != null) ShellController.Instance.ApplyWallpaperFile(capFile);
                    };

                    wpWrap.Children.Add(selectionRing);
                }
            }
            container.Children.Add(wpWrap);

            Border customWpBtn = CreateSmallButton("folder", "Выбрать свой файл...", delegate
            {
                OpenFileDialog ofd = new OpenFileDialog
                {
                    Title = "Выберите изображение для обоев",
                    Filter = "Изображения (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp"
                };
                if (ofd.ShowDialog(this) == true)
                {
                    for (int r = 0; r < allRings.Count; r++)
                    {
                        allRings[r].BorderBrush = Brushes.Transparent;
                        allChecks[r].Visibility = Visibility.Collapsed;
                    }
                    if (ShellController.Instance != null) ShellController.Instance.ApplyWallpaperFile(ofd.FileName);
                }
            }, false);
            customWpBtn.HorizontalAlignment = HorizontalAlignment.Left;
            customWpBtn.Margin = new Thickness(0, 2, 0, 8);
            container.Children.Add(customWpBtn);

            return container;
        }

        private static string GetActiveWallpaperPath()
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", false))
                {
                    if (rk != null)
                    {
                        object v = rk.GetValue("WallPaper");
                        if (v != null) return v.ToString();
                    }
                }
            }
            catch { }
            return "";
        }

        private static string FormatWallpaperName(string rawName)
        {
            if (string.IsNullOrEmpty(rawName)) return "Обои";
            if (rawName.IndexOf("Tahoe-Dark", StringComparison.OrdinalIgnoreCase) >= 0) return "Tahoe Тёмные";
            if (rawName.IndexOf("Tahoe-Light", StringComparison.OrdinalIgnoreCase) >= 0) return "Tahoe Светлые";
            if (rawName.IndexOf("Sequoia-Dark", StringComparison.OrdinalIgnoreCase) >= 0) return "Sequoia Тёмные";
            if (rawName.IndexOf("Sequoia-Light", StringComparison.OrdinalIgnoreCase) >= 0) return "Sequoia Светлые";
            if (rawName.IndexOf("Sonoma-Dark", StringComparison.OrdinalIgnoreCase) >= 0) return "Sonoma Тёмные";
            if (rawName.IndexOf("Sonoma-Light", StringComparison.OrdinalIgnoreCase) >= 0) return "Sonoma Светлые";
            return rawName.Replace("-", " ");
        }

        private static BitmapImage LoadWallpaperThumbnail(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return null;
            BitmapImage cached;
            if (_wallpaperThumbCache.TryGetValue(filePath, out cached)) return cached;

            try
            {
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(filePath, UriKind.Absolute);
                bmp.DecodePixelWidth = 240;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                if (bmp.CanFreeze) bmp.Freeze();
                _wallpaperThumbCache[filePath] = bmp;
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private UIElement BuildDockManagerTab()
        {
            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            UIElement header = CreateSectionHeader("Закреплённые приложения в Dock", "dock", _badgePurpleBrush);
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 4, 0, 10), Padding = new Thickness(0, 0, 4, 0) };
            StackPanel listStack = new StackPanel();

            List<DockItemConfig> items = (ShellController.Instance != null &&
                                          ShellController.Instance.Config != null &&
                                          ShellController.Instance.Config.PinnedDockItems != null)
                ? ShellController.Instance.Config.PinnedDockItems
                : new List<DockItemConfig>();
            for (int i = 0; i < items.Count; i++)
            {
                DockItemConfig item = items[i];
                if (item.IsSeparator) continue;

                Border row = new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                    BorderBrush = LiquidGlassTheme.DividerBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(0, 3, 0, 3)
                };

                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                info.Children.Add(new TextBlock
                {
                    Text = item.Name,
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = LiquidGlassTheme.PrimaryTextBrush
                });
                info.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrEmpty(item.LaunchCommand) ? "Системный элемент" : item.LaunchCommand,
                    FontSize = 10.5,
                    Foreground = LiquidGlassTheme.MutedTextBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                Grid.SetColumn(info, 0);
                g.Children.Add(info);

                StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (!item.IsExplorer && !item.IsAppsLauncher && !item.IsTrash && !item.IsDesktopFolder && !item.IsDownloadsFolder)
                {
                    string capId = item.Id;
                    btns.Children.Add(CreateSmallButton("chevron-up", null, delegate
                    {
                        if (ShellController.Instance != null) ShellController.Instance.MovePinnedDockItem(capId, -1);
                        SwitchTab(1);
                    }, false));
                    Border downBtn = CreateSmallButton("chevron-down", null, delegate
                    {
                        if (ShellController.Instance != null) ShellController.Instance.MovePinnedDockItem(capId, 1);
                        SwitchTab(1);
                    }, false);
                    downBtn.Margin = new Thickness(4, 0, 6, 0);
                    btns.Children.Add(downBtn);

                    btns.Children.Add(CreateSmallButton("trash", "Удалить", delegate
                    {
                        if (ShellController.Instance != null) ShellController.Instance.UnpinAppFromDock(capId);
                        SwitchTab(1);
                    }, true));
                }
                else
                {
                    Border sysPill = new Border
                    {
                        CornerRadius = new CornerRadius(7),
                        Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                        BorderBrush = LiquidGlassTheme.DividerBrush,
                        BorderThickness = new Thickness(1),
                        Padding = new Thickness(8, 3, 8, 3),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    sysPill.Child = new TextBlock
                    {
                        Text = "Системный",
                        FontSize = 10.5,
                        Foreground = LiquidGlassTheme.MutedTextBrush
                    };
                    btns.Children.Add(sysPill);
                }

                Grid.SetColumn(btns, 1);
                g.Children.Add(btns);
                row.Child = g;
                listStack.Children.Add(row);
            }

            sv.Content = listStack;
            Grid.SetRow(sv, 1);
            root.Children.Add(sv);

            StackPanel bottomBar = new StackPanel { Orientation = Orientation.Horizontal };
            bottomBar.Children.Add(CreateSmallButton("plus", "Добавить .exe в Dock...", delegate
            {
                OpenFileDialog ofd = new OpenFileDialog
                {
                    Title = "Выберите программу (.exe) для закрепления в Dock",
                    Filter = "Программы (*.exe)|*.exe"
                };
                if (ofd.ShowDialog(this) == true)
                {
                    string title = IOPath.GetFileNameWithoutExtension(ofd.FileName);
                    if (ShellController.Instance != null) ShellController.Instance.PinAppToDock(title, ofd.FileName, "");
                    SwitchTab(1);
                }
            }, false));

            Border resetBtn = CreateSmallButton("refresh", "Сбросить Dock по умолчанию", delegate
            {
                if (ShellController.Instance != null) ShellController.Instance.ResetDockToDefaults();
                SwitchTab(1);
            }, false);
            resetBtn.Margin = new Thickness(10, 0, 0, 0);
            bottomBar.Children.Add(resetBtn);

            Grid.SetRow(bottomBar, 2);
            root.Children.Add(bottomBar);
            return root;
        }

        private UIElement BuildCatalogTab()
        {
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0) };
            StackPanel sp = new StackPanel();
            int installedCount = (ShellController.Instance != null && ShellController.Instance.InstalledApps != null)
                ? ShellController.Instance.InstalledApps.Count
                : 0;
            sp.Children.Add(CreateSectionHeader(string.Format("Каталог приложений ({0} найдено)", installedCount), "apps", _badgeGreenBrush));

            TextBlock desc = new TextBlock
            {
                Text = "Лаунчер автоматически отслеживает установку и удаление программ в меню «Пуск» и на Рабочем столе в реальном времени. Вы также можете добавить свою портативную программу или вернуть скрытые приложения.",
                FontSize = 12,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 14)
            };
            sp.Children.Add(desc);

            StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            actions.Children.Add(CreateSmallButton("plus", "Добавить портативную программу (.exe)...", delegate
            {
                OpenFileDialog ofd = new OpenFileDialog
                {
                    Title = "Добавить приложение в каталог лаунчера",
                    Filter = "Программы (*.exe)|*.exe"
                };
                if (ofd.ShowDialog(this) == true)
                {
                    string title = IOPath.GetFileNameWithoutExtension(ofd.FileName);
                    if (ShellController.Instance != null && ShellController.Instance.Config != null)
                    {
                        ShellController.Instance.Config.CustomApps.Add(new CustomAppConfig
                        {
                            Title = title,
                            Cmd = ofd.FileName,
                            Args = "",
                            Category = "Программы"
                        });
                        ShellController.Instance.SaveConfig();
                        ShellController.Instance.RefreshInstalledApps();
                    }
                    SwitchTab(2);
                }
            }, false));

            Border rescanBtn = CreateSmallButton("refresh", "Пересканировать сейчас", delegate
            {
                if (ShellController.Instance != null) ShellController.Instance.RefreshInstalledApps();
                SwitchTab(2);
            }, false);
            rescanBtn.Margin = new Thickness(10, 0, 0, 0);
            actions.Children.Add(rescanBtn);
            sp.Children.Add(actions);

            List<CustomAppConfig> customApps = (ShellController.Instance != null &&
                                                ShellController.Instance.Config != null &&
                                                ShellController.Instance.Config.CustomApps != null)
                ? ShellController.Instance.Config.CustomApps
                : new List<CustomAppConfig>();
            sp.Children.Add(CreateSectionHeader("Пользовательские программы (" + customApps.Count + ")", "folder", _badgeBlueBrush));
            if (customApps.Count == 0)
            {
                sp.Children.Add(new TextBlock
                {
                    Text = "Нет вручную добавленных программ.",
                    FontSize = 12,
                    Foreground = LiquidGlassTheme.MutedTextBrush,
                    Margin = new Thickness(0, 0, 0, 10)
                });
            }
            else
            {
                for (int i = 0; i < customApps.Count; i++)
                {
                    CustomAppConfig ca = customApps[i];
                    Border crow = new Border
                    {
                        CornerRadius = new CornerRadius(11),
                        Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                        BorderBrush = LiquidGlassTheme.DividerBrush,
                        BorderThickness = new Thickness(1),
                        Padding = new Thickness(11, 8, 11, 8),
                        Margin = new Thickness(0, 3, 0, 3)
                    };
                    Grid cg = new Grid();
                    cg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    cg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    StackPanel cinfo = new StackPanel();
                    cinfo.Children.Add(new TextBlock { Text = ca.Title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = LiquidGlassTheme.PrimaryTextBrush });
                    cinfo.Children.Add(new TextBlock { Text = ca.Cmd, FontSize = 10.5, Foreground = LiquidGlassTheme.MutedTextBrush, TextTrimming = TextTrimming.CharacterEllipsis });
                    Grid.SetColumn(cinfo, 0);
                    cg.Children.Add(cinfo);

                    Border delBtn = CreateSmallButton("close", "Удалить", delegate
                    {
                        if (ShellController.Instance != null && ShellController.Instance.Config != null)
                        {
                            ShellController.Instance.Config.CustomApps.Remove(ca);
                            ShellController.Instance.SaveConfig();
                            ShellController.Instance.RefreshInstalledApps();
                        }
                        SwitchTab(2);
                    }, true);
                    Grid.SetColumn(delBtn, 1);
                    cg.Children.Add(delBtn);

                    crow.Child = cg;
                    sp.Children.Add(crow);
                }
            }

            List<string> hiddenApps = (ShellController.Instance != null &&
                                       ShellController.Instance.Config != null &&
                                       ShellController.Instance.Config.HiddenApps != null)
                ? ShellController.Instance.Config.HiddenApps
                : new List<string>();
            sp.Children.Add(CreateSectionHeader("Скрытые приложения (" + hiddenApps.Count + ")", "eye", _badgeGrayBrush));
            if (hiddenApps.Count == 0)
            {
                sp.Children.Add(new TextBlock
                {
                    Text = "Нет скрытых приложений. Чтобы скрыть приложение, нажмите по нему правой кнопкой мыши в меню «Приложения».",
                    FontSize = 12,
                    Foreground = LiquidGlassTheme.MutedTextBrush,
                    TextWrapping = TextWrapping.Wrap
                });
            }
            else
            {
                WrapPanel hiddenWrap = new WrapPanel();
                for (int i = 0; i < hiddenApps.Count; i++)
                {
                    string hName = hiddenApps[i];
                    Border chip = CreateSmallButton("eye", "Вернуть «" + hName + "»", delegate
                    {
                        if (ShellController.Instance != null && ShellController.Instance.Config != null)
                        {
                            ShellController.Instance.Config.HiddenApps.Remove(hName);
                            ShellController.Instance.SaveConfig();
                            ShellController.Instance.RefreshInstalledApps();
                        }
                        SwitchTab(2);
                    }, false);
                    chip.Margin = new Thickness(0, 0, 6, 6);
                    hiddenWrap.Children.Add(chip);
                }
                sp.Children.Add(hiddenWrap);
            }

            sv.Content = sp;
            return sv;
        }

        private UIElement BuildSystemTab()
        {
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 4, 0) };
            StackPanel sp = new StackPanel();
            sp.Children.Add(CreateSectionHeader("Горячие клавиши Tahoe Launcher (клик — переназначить)", "command", _badgeOrangeBrush));

            string[,] customActions = new string[,]
            {
                { "Spotlight",        "Командная палитра, поиск, калькулятор и валюты" },
                { "MissionControl",   "Открыть Mission Control (все окна и пространства)" },
                { "AppExpose",        "App Exposé (окна, сгруппированные по приложениям)" },
                { "LauncherSettings", "Открыть окно «Настройки лаунчера»" },
                { "ClipboardHistory", "Открыть историю буфера обмена" },
                { "DesktopStacks",    "Включить или выключить стопки рабочего стола" },
                { "SortDesktop",      "Сортировать значки рабочего стола" },
                { "BackgroundTasks",  "Фоновые задачи и системный трей" },
                { "DockAutoHide",     "Переключить автоскрытие Dock" },
                { "ControlCenter",    "Открыть Пункт управления" },
                { "FocusMode",        "Переключить режим «Фокус: Не беспокоить»" }
            };
            for (int i = 0; i < customActions.GetLength(0); i++)
            {
                sp.Children.Add(CreateEditableHotkeyRow(customActions[i, 0], customActions[i, 1]));
            }

            Border resetHkBtn = CreateSmallButton("settings", "Сбросить хоткеи по умолчанию", delegate
            {
                if (ShellController.Instance != null && ShellController.Instance.Config != null)
                {
                    ShellController.Instance.Config.Hotkeys = LauncherConfig.CreateDefaultHotkeys();
                    ShellController.Instance.SaveConfig();
                    if (ShellController.Instance.TopBar != null) ShellController.Instance.TopBar.ReloadHotkeys();
                }
                SwitchTab(3);
            }, false);
            resetHkBtn.HorizontalAlignment = HorizontalAlignment.Left;
            resetHkBtn.Margin = new Thickness(0, 6, 0, 10);
            sp.Children.Add(resetHkBtn);

            sp.Children.Add(CreateShortcutRow("Win (одиночное нажатие)", "Открыть / закрыть полноэкранное меню «Приложения»"));
            sp.Children.Add(CreateShortcutRow("Win + Ctrl + ← / →", "Переключение рабочих столов (Spaces) (или Ctrl + Alt + ←/→)"));
            sp.Children.Add(CreateShortcutRow("Win + Ctrl + D / F4", "Создать / закрыть рабочий стол (Space)"));
            sp.Children.Add(CreateShortcutRow("Alt + Tab  /  Alt + ~", "Переключение приложений (Cmd+Tab) и окон текущего приложения"));
            sp.Children.Add(CreateShortcutRow("Space (Пробел)", "Быстрый просмотр (Quick Look) на Рабочем столе или в Проводнике"));
            sp.Children.Add(CreateShortcutRow("ПКМ по иконке в Dock / Лаунчере", "Закрепить, открепить, запуск от Администратора, папка файла"));

            sp.Children.Add(CreateSectionHeader("Управление процессом и конфигурацией", "settings", _badgeGrayBrush));
            StackPanel sysBtns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 16) };
            sysBtns.Children.Add(CreateSmallButton("note", "Открыть config.json", delegate
            {
                if (ShellController.Instance != null) ShellController.OpenFileLocation(ShellController.Instance.ConfigPath);
            }, false));

            Border openDirBtn = CreateSmallButton("folder", "Папка лаунчера", delegate
            {
                if (ShellController.Instance != null) ShellController.RunProcess("explorer.exe", ShellController.Instance.BaseDir);
            }, false);
            openDirBtn.Margin = new Thickness(8, 0, 0, 0);
            sysBtns.Children.Add(openDirBtn);
            sp.Children.Add(sysBtns);

            bool selfElevated = NativeMethods.IsCurrentProcessElevated();
            sp.Children.Add(CreateSectionHeader("Права администратора", "shield", selfElevated ? _badgeGreenBrush : _badgeOrangeBrush));
            Border adminCard = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 2, 0, 10)
            };
            StackPanel adminStack = new StackPanel();
            adminStack.Children.Add(new TextBlock
            {
                Text = selfElevated ? "Режим администратора активен" : "Обычный режим (ограничение UIPI Windows)",
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            });
            adminStack.Children.Add(new TextBlock
            {
                Text = selfElevated
                    ? "Tahoe управляет окнами любых программ (включая AG, Диспетчер задач и утилиты от админа), а обычные приложения по-прежнему запускаются через Explorer без прав администратора."
                    : "Windows блокирует восстановление свёрнутых окон программ, запущенных от администратора (AG, Диспетчер задач, MSI Afterburner). Перезапустите лаунчер с правами администратора для полного управления.",
                FontSize = 11.5,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                Margin = new Thickness(0, 3, 0, 10),
                TextWrapping = TextWrapping.Wrap
            });
            if (!selfElevated)
            {
                Border elevateBtn = CreateSmallButton("shield", "Перезапустить от имени администратора", delegate
                {
                    if (ShellController.Instance != null) ShellController.Instance.RestartAsAdministrator();
                }, false);
                elevateBtn.HorizontalAlignment = HorizontalAlignment.Left;
                adminStack.Children.Add(elevateBtn);
            }
            else
            {
                bool elevTask = (ShellController.Instance != null) && ShellController.Instance.IsElevatedAutostartEnabled();
                adminStack.Children.Add(CreateToggleRow(
                    "Автозапуск от администратора (без UAC)",
                    "Создаёт задачу в Планировщике Windows (/RL HIGHEST) для старта с правами администратора без запроса UAC",
                    elevTask,
                    delegate(bool v)
                    {
                        if (ShellController.Instance != null)
                        {
                            ShellController.Instance.SetElevatedAutostartEnabled(v);
                        }
                    }));
            }
            adminCard.Child = adminStack;
            sp.Children.Add(adminCard);

            Border exitCard = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = _dangerFillSoft,
                BorderBrush = _dangerRimSoft,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 6, 0, 0)
            };
            StackPanel exitStack = new StackPanel();
            exitStack.Children.Add(new TextBlock
            {
                Text = "Выход из Tahoe Launcher",
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            });
            exitStack.Children.Add(new TextBlock
            {
                Text = "Завершает работу оболочки и мгновенно возвращает стандартную панель задач Windows 11.",
                FontSize = 11.5,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                Margin = new Thickness(0, 3, 0, 10),
                TextWrapping = TextWrapping.Wrap
            });
            Border quitBtn = CreateSmallButton("power", "Выключить лаунчер и вернуть панель Windows", delegate
            {
                if (ShellController.Instance != null) ShellController.Instance.ShutdownAndRestoreWindows();
            }, true);
            quitBtn.HorizontalAlignment = HorizontalAlignment.Left;
            exitStack.Children.Add(quitBtn);
            exitCard.Child = exitStack;
            sp.Children.Add(exitCard);

            sv.Content = sp;
            return sv;
        }

        private FrameworkElement CreateHotCornerRow(string title, string currentVal, Action<string> onChanged)
        {
            Border row = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 3, 0, 3)
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            g.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            });

            ComboBox combo = new ComboBox
            {
                Width = 175,
                FontSize = 12,
                Foreground = Brushes.Black,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };
            string[] options = new string[]
            {
                "Выкл",
                "Mission Control",
                "Пункт управления",
                "Приложения",
                "Поиск",
                "Рабочий стол"
            };
            int selectedIdx = 0;
            for (int i = 0; i < options.Length; i++)
            {
                combo.Items.Add(new ComboBoxItem { Content = options[i], Foreground = Brushes.Black });
                if (!string.IsNullOrEmpty(currentVal) &&
                    string.Equals(options[i], currentVal, StringComparison.OrdinalIgnoreCase))
                {
                    selectedIdx = i;
                }
            }
            combo.SelectedIndex = selectedIdx;
            combo.SelectionChanged += delegate
            {
                ComboBoxItem sel = combo.SelectedItem as ComboBoxItem;
                if (sel != null && onChanged != null)
                {
                    onChanged(sel.Content != null ? sel.Content.ToString() : "Выкл");
                }
            };
            Grid.SetColumn(combo, 1);
            g.Children.Add(combo);

            row.Child = g;
            return row;
        }

        private UIElement CreateSectionHeader(string text, string sfIconName, Brush badgeBrush)
        {
            StackPanel row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 8)
            };
            Border badge = CreateSettingsIconBadge(sfIconName, badgeBrush, 20.0, 11.0);
            badge.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(badge);

            row.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 14.0,
                FontWeight = FontWeights.Bold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            return row;
        }

        private FrameworkElement CreateToggleRow(string title, string sub, bool initial, Action<bool> onChanged)
        {
            Border row = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 3, 0, 3)
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            texts.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            });
            texts.Children.Add(new TextBlock
            {
                Text = sub,
                FontSize = 11,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 1, 0, 0)
            });
            Grid.SetColumn(texts, 0);
            g.Children.Add(texts);

            Border macToggle = LiquidGlassTheme.CreateMacToggle(initial, onChanged);
            Grid.SetColumn(macToggle, 1);
            g.Children.Add(macToggle);

            row.Child = g;
            return row;
        }

        private FrameworkElement CreateSliderRow(string title, string sfIcon, double min, double max, double val, string unit, Action<double> onChanged)
        {
            Border row = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 3, 0, 3)
            };

            StackPanel sp = new StackPanel();
            Grid top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            top.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            });

            Border valuePill = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = LiquidGlassTheme.CreateGlassTileBrush(true),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 3, 9, 3),
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock valText = new TextBlock
            {
                Text = string.Format("{0:0} {1}", val, unit),
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            };
            valuePill.Child = valText;
            Grid.SetColumn(valuePill, 1);
            top.Children.Add(valuePill);
            sp.Children.Add(top);

            double range = Math.Max(1.0, max - min);
            double norm = Math.Max(0.0, Math.Min(1.0, (val - min) / range));
            Action<double> setVisualSlider;
            Border pillSlider = LiquidGlassTheme.CreateMacPillSlider(norm, sfIcon, delegate(double v01)
            {
                double actual = Math.Round(min + v01 * range);
                valText.Text = string.Format("{0:0} {1}", actual, unit);
                if (onChanged != null) onChanged(actual);
            }, out setVisualSlider);
            sp.Children.Add(pillSlider);

            row.Child = sp;
            return row;
        }

        private FrameworkElement CreateEditableHotkeyRow(string actionId, string desc)
        {
            LauncherConfig cfg = (ShellController.Instance != null && ShellController.Instance.Config != null)
                ? ShellController.Instance.Config
                : new LauncherConfig();
            if (cfg.Hotkeys == null) cfg.Hotkeys = LauncherConfig.CreateDefaultHotkeys();

            HotkeyBinding hb;
            if (!cfg.Hotkeys.TryGetValue(actionId, out hb) || hb == null)
            {
                hb = new HotkeyBinding(0, false, false, false, false, false);
                cfg.Hotkeys[actionId] = hb;
            }

            Grid row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(175) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            bool recording = false;
            TextBlock keyLbl = new TextBlock
            {
                Text = hb.ToDisplayString(),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Border pill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 10, 0),
                Cursor = Cursors.Hand,
                Focusable = true,
                Child = keyLbl
            };

            KeyEventHandler keyHandler = null;
            keyHandler = delegate(object s, KeyEventArgs e)
            {
                if (!recording) return;
                Key k = (e.Key == Key.System) ? e.SystemKey : e.Key;
                if (k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt ||
                    k == Key.LeftShift || k == Key.RightShift || k == Key.LWin || k == Key.RWin)
                {
                    return;
                }
                e.Handled = true;
                recording = false;
                TopBarWindow.SuppressCustomHotkeys = false;
                pill.PreviewKeyDown -= keyHandler;
                pill.BorderBrush = LiquidGlassTheme.DividerBrush;

                if (k == Key.Escape)
                {
                    keyLbl.Text = hb.ToDisplayString();
                    return;
                }
                if (k == Key.Back || k == Key.Delete)
                {
                    hb.Enabled = false;
                    keyLbl.Text = hb.ToDisplayString();
                }
                else
                {
                    int vk = KeyInterop.VirtualKeyFromKey(k);
                    bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                    bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
                    bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                    bool win = (Keyboard.Modifiers & ModifierKeys.Windows) != 0;
                    if (vk == 0x20 && win)
                    {
                        keyLbl.Text = hb.ToDisplayString();
                        return;
                    }
                    hb.VkCode = vk;
                    hb.Ctrl = ctrl;
                    hb.Alt = alt;
                    hb.Shift = shift;
                    hb.Win = win;
                    hb.Enabled = true;
                    keyLbl.Text = hb.ToDisplayString();
                }
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SaveConfig();
                    if (ShellController.Instance.TopBar != null) ShellController.Instance.TopBar.ReloadHotkeys();
                }
            };

            pill.LostKeyboardFocus += delegate
            {
                if (!recording) return;
                recording = false;
                TopBarWindow.SuppressCustomHotkeys = false;
                pill.PreviewKeyDown -= keyHandler;
                pill.BorderBrush = LiquidGlassTheme.DividerBrush;
                keyLbl.Text = hb.ToDisplayString();
            };

            pill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (recording) return;
                recording = true;
                TopBarWindow.SuppressCustomHotkeys = true;
                keyLbl.Text = "Нажмите клавиши...";
                pill.BorderBrush = LiquidGlassTheme.AccentBlueBrush;
                pill.PreviewKeyDown += keyHandler;
                Keyboard.Focus(pill);
            };

            TextBlock descLbl = new TextBlock
            {
                Text = desc,
                FontSize = 12,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(pill, 0);
            Grid.SetColumn(descLbl, 1);
            row.Children.Add(pill);
            row.Children.Add(descLbl);
            return row;
        }

        private FrameworkElement CreateShortcutRow(string key, string desc)
        {
            Border row = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 7, 12, 7),
                Margin = new Thickness(0, 2.5, 0, 2.5)
            };
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(222) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border keyCap = new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 3, 8, 3),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            keyCap.Child = new TextBlock
            {
                Text = key,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.AccentBlueBrush
            };
            Grid.SetColumn(keyCap, 0);
            g.Children.Add(keyCap);

            TextBlock d = new TextBlock
            {
                Text = desc,
                FontSize = 12,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(d, 1);
            g.Children.Add(d);

            row.Child = g;
            return row;
        }

        private Border CreateSmallButton(string sfIconName, string text, Action onClick, bool destructive)
        {
            Brush normalBg = destructive ? _dangerFillSoft : LiquidGlassTheme.CreateGlassTileBrush(false);
            Brush normalBorder = destructive ? _dangerRimSoft : LiquidGlassTheme.DividerBrush;
            Brush hoverBg = destructive ? LiquidGlassTheme.CreateDangerBrush() : LiquidGlassTheme.AccentBlueBrush;
            Brush normalFg = destructive ? LiquidGlassTheme.CreateDangerBrush() : LiquidGlassTheme.PrimaryTextBrush;

            Border b = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = normalBg,
                BorderBrush = normalBorder,
                BorderThickness = new Thickness(1),
                Padding = string.IsNullOrEmpty(text) ? new Thickness(8, 5, 8, 5) : new Thickness(11, 6, 11, 6),
                Cursor = Cursors.Hand
            };

            StackPanel content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            if (!string.IsNullOrEmpty(sfIconName))
            {
                UIElement icon = LiquidGlassTheme.CreateSfIcon(sfIconName, 12.5, normalFg);
                FrameworkElement iconFe = icon as FrameworkElement;
                if (iconFe != null && !string.IsNullOrEmpty(text))
                {
                    iconFe.Margin = new Thickness(0, 0, 6, 0);
                }
                content.Children.Add(icon);
            }

            TextBlock labelBlock = null;
            if (!string.IsNullOrEmpty(text))
            {
                labelBlock = new TextBlock
                {
                    Text = text,
                    FontSize = 12,
                    FontWeight = FontWeights.Medium,
                    Foreground = normalFg,
                    VerticalAlignment = VerticalAlignment.Center
                };
                content.Children.Add(labelBlock);
            }

            b.Child = content;

            b.MouseEnter += delegate
            {
                b.Background = hoverBg;
                b.BorderBrush = hoverBg;
                if (!string.IsNullOrEmpty(sfIconName) && content.Children.Count > 0)
                {
                    UIElement hoverIcon = LiquidGlassTheme.CreateSfIcon(sfIconName, 12.5, Brushes.White);
                    FrameworkElement hoverFe = hoverIcon as FrameworkElement;
                    if (hoverFe != null && !string.IsNullOrEmpty(text)) hoverFe.Margin = new Thickness(0, 0, 6, 0);
                    content.Children.RemoveAt(0);
                    content.Children.Insert(0, hoverIcon);
                }
                if (labelBlock != null) labelBlock.Foreground = Brushes.White;
            };
            b.MouseLeave += delegate
            {
                b.Background = normalBg;
                b.BorderBrush = normalBorder;
                if (!string.IsNullOrEmpty(sfIconName) && content.Children.Count > 0)
                {
                    UIElement restIcon = LiquidGlassTheme.CreateSfIcon(sfIconName, 12.5, normalFg);
                    FrameworkElement restFe = restIcon as FrameworkElement;
                    if (restFe != null && !string.IsNullOrEmpty(text)) restFe.Margin = new Thickness(0, 0, 6, 0);
                    content.Children.RemoveAt(0);
                    content.Children.Insert(0, restIcon);
                }
                if (labelBlock != null) labelBlock.Foreground = normalFg;
            };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return b;
        }
    }
}
