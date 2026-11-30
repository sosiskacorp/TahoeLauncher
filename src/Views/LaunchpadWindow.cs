using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace MacOSTahoe
{
    public class LaunchpadWindow : Window
    {
        private const int ColumnsPerPage = 8;
        private const int RowsPerPage = 4;
        private const int AppsPerPage = ColumnsPerPage * RowsPerPage;

        private sealed class TileVisual
        {
            public Border Box;
            public Grid IconWrap;
            public ScaleTransform IconScale;
            public AppCatalogEntry Entry;
            public bool IsHovered;
        }

        // Frozen shared brushes & effects (dark-frosted surface -> white/light text in all modes)
        private static readonly Brush _backdropBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(202, 10, 12, 20)));
        private static readonly Brush _searchBorderDefault = CreateDarkSpecularBorder();
        private static readonly Brush _searchBorderFocused = FreezeBrush(new SolidColorBrush(Color.FromArgb(205, 90, 178, 255)));
        private static readonly Brush _headerBtnBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(44, 255, 255, 255)));
        private static readonly Brush _headerBtnHoverBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(88, 10, 132, 255)));
        private static readonly Brush _headerBtnBorder = FreezeBrush(new SolidColorBrush(Color.FromArgb(72, 255, 255, 255)));
        private static readonly Brush _pillInactiveBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)));
        private static readonly Brush _pillHoverBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(64, 255, 255, 255)));
        private static readonly Brush _pillInactiveBorder = FreezeBrush(new SolidColorBrush(Color.FromArgb(52, 255, 255, 255)));
        private static readonly Brush _pillActiveBorder = FreezeBrush(new SolidColorBrush(Color.FromArgb(175, 255, 255, 255)));
        private static readonly Brush _tileHoverBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)));
        private static readonly Brush _tileHoverBorder = FreezeBrush(new SolidColorBrush(Color.FromArgb(105, 255, 255, 255)));
        private static readonly Brush _tileSelectedBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(50, 10, 132, 255)));
        private static readonly Brush _tileSelectedBorder = FreezeBrush(new SolidColorBrush(Color.FromArgb(180, 110, 192, 255)));
        private static readonly Brush _favBadgeBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(232, 255, 195, 10)));
        private static readonly Brush _favStarGold = FreezeBrush(new SolidColorBrush(Color.FromRgb(255, 214, 10)));
        private static readonly Brush _dotInactiveBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(92, 255, 255, 255)));
        private static readonly Brush _dotHoverBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)));
        private static readonly Brush _arrowEnabledBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)));
        private static readonly Brush _arrowHoverBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(84, 255, 255, 255)));
        private static readonly Brush _arrowDisabledBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(16, 255, 255, 255)));
        private static readonly Brush _clearBtnBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(54, 255, 255, 255)));
        private static readonly Brush _clearBtnHoverBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(96, 255, 255, 255)));
        private static readonly Brush _lightMutedText = FreezeBrush(new SolidColorBrush(Color.FromArgb(150, 235, 235, 245)));
        private static readonly Brush _subtleWhiteIcon = FreezeBrush(new SolidColorBrush(Color.FromArgb(215, 245, 247, 255)));
        private static readonly Brush _disabledWhiteIcon = FreezeBrush(new SolidColorBrush(Color.FromArgb(85, 255, 255, 255)));
        private static readonly Brush _menuSeparatorBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(42, 255, 255, 255)));

        private static readonly DropShadowEffect _searchShadow = LiquidGlassTheme.CreateSoftShadow(18.0, 4.0, 0.35);
        private static readonly DropShadowEffect _tileIconShadow = LiquidGlassTheme.CreateSoftShadow(14.0, 5.0, 0.48);
        private static readonly DropShadowEffect _tileGlowShadow = FreezeShadow(new DropShadowEffect
        {
            BlurRadius = 20.0,
            ShadowDepth = 0.0,
            Opacity = 0.42,
            Color = Color.FromRgb(115, 190, 255)
        });
        private static readonly DropShadowEffect _dotGlowShadow = FreezeShadow(new DropShadowEffect
        {
            BlurRadius = 10.0,
            ShadowDepth = 0.0,
            Opacity = 0.92,
            Color = Colors.White
        });
        private static readonly DropShadowEffect _menuShadow = LiquidGlassTheme.CreateSoftShadow(22.0, 6.0, 0.58);

        private Grid _root;
        private Border _searchBorder;
        private Grid _searchClipHost;
        private Border _clearFilterBtn;
        private UniformGrid _gridPanel;
        private Grid _gridHost;
        private StackPanel _emptyStatePanel;
        private Border _gridViewport;
        private TranslateTransform _gridTranslate;
        private TextBox _filterBox;
        private TextBlock _placeholderText;
        private StackPanel _categoryPanel;
        private StackPanel _dotsPanel;
        private ScaleTransform _scaleTransform;
        private Popup _appContextMenuPopup;

        private string _activeCategory = "Все";
        private int _currentPage = 0;
        private int _totalPages = 1;
        private int _selectedOnPage = 0;
        private int _desiredSelectedOnPage = 0;
        private bool _isClosing = false;
        private int _animGeneration = 0;

        private readonly List<AppCatalogEntry> _filteredApps = new List<AppCatalogEntry>();
        private readonly List<TileVisual> _pageTiles = new List<TileVisual>();

        private static readonly string[] CategoryIds = new string[]
        {
            "Все", "Избранное", "Игры", "Разработка", "Интернет", "Медиа и Офис", "Система", "Программы"
        };

        private static readonly string[] CategorySfIcons = new string[]
        {
            "apps", "star-filled", "play", "terminal", "web", "music", "settings", "folder"
        };

        public LaunchpadWindow()
        {
            Title = "Приложения";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Left = 0;
            Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;
            Background = _backdropBrush;
            FontFamily = LiquidGlassTheme.UiFont;

            Visibility = Visibility.Collapsed;

            BuildUI();

            SourceInitialized += delegate
            {
                NativeMethods.MakeToolWindow(this, false);
                NativeMethods.EnableBlur(this, 0xBB0E0E16);
            };

            Closing += delegate(object s, CancelEventArgs e)
            {
                if (ShellController.Instance != null && !ShellController.Instance.IsCleanShutdown)
                {
                    e.Cancel = true;
                    HideWithAnimation();
                }
            };

            PreviewKeyDown += OnPreviewKeyDown;
            PreviewMouseWheel += OnPreviewMouseWheel;
        }

        private static Brush FreezeBrush(Brush b)
        {
            if (b != null && b.CanFreeze) b.Freeze();
            return b;
        }

        private static Brush CreateDarkSpecularBorder()
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0, 0);
            b.EndPoint = new Point(0.25, 1);
            b.GradientStops.Add(new GradientStop(Color.FromArgb(148, 255, 255, 255), 0.0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(58, 220, 232, 255), 0.35));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(30, 255, 255, 255), 1.0));
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        private static DropShadowEffect FreezeShadow(DropShadowEffect e)
        {
            if (e != null && e.CanFreeze) e.Freeze();
            return e;
        }

        private void BuildUI()
        {
            _root = new Grid();
            _root.Background = Brushes.Transparent;
            _scaleTransform = new ScaleTransform(1.0, 1.0, Width / 2.0, Height / 2.0);
            _root.RenderTransform = _scaleTransform;

            StackPanel container = new StackPanel();
            container.HorizontalAlignment = HorizontalAlignment.Center;
            container.VerticalAlignment = VerticalAlignment.Top;
            container.Margin = new Thickness(0, 44, 0, 0);

            // Top Header Row: Liquid Glass Search Pill + Quick Actions
            StackPanel topHeaderRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 14)
            };

            _searchBorder = new Border
            {
                Width = 390,
                Height = 40,
                CornerRadius = new CornerRadius(20),
                Background = LiquidGlassTheme.CreateGlassBrush(126, 152),
                BorderBrush = _searchBorderDefault,
                BorderThickness = new Thickness(1),
                Effect = _searchShadow
            };

            _searchClipHost = new Grid();
            _searchClipHost.SizeChanged += delegate
            {
                double w = _searchClipHost.ActualWidth;
                double h = _searchClipHost.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), 19.0, 19.0);
                    if (clip.CanFreeze) clip.Freeze();
                    _searchClipHost.Clip = clip;
                }
            };

            Border searchSheen = new Border
            {
                Height = 16,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            _searchClipHost.Children.Add(searchSheen);

            Grid searchGrid = new Grid
            {
                Margin = new Thickness(14, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            UIElement searchIcon = LiquidGlassTheme.CreateSfIcon("search", 15.0, _subtleWhiteIcon);
            FrameworkElement searchIconFe = searchIcon as FrameworkElement;
            if (searchIconFe != null)
            {
                searchIconFe.VerticalAlignment = VerticalAlignment.Center;
                searchIconFe.Margin = new Thickness(0, 0, 9, 0);
            }
            Grid.SetColumn(searchIcon, 0);
            searchGrid.Children.Add(searchIcon);

            _placeholderText = new TextBlock
            {
                Text = "Поиск приложений...",
                FontSize = 14,
                Foreground = _lightMutedText,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            Grid.SetColumn(_placeholderText, 1);
            searchGrid.Children.Add(_placeholderText);

            _filterBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = Brushes.White,
                CaretBrush = LiquidGlassTheme.AccentBlueBrush,
                FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center
            };
            _filterBox.GotKeyboardFocus += delegate
            {
                _searchBorder.BorderBrush = _searchBorderFocused;
            };
            _filterBox.LostKeyboardFocus += delegate
            {
                _searchBorder.BorderBrush = _searchBorderDefault;
            };
            _filterBox.TextChanged += delegate
            {
                bool isEmpty = string.IsNullOrEmpty(_filterBox.Text);
                _placeholderText.Visibility = isEmpty ? Visibility.Visible : Visibility.Hidden;
                if (_clearFilterBtn != null)
                {
                    _clearFilterBtn.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;
                }
                _currentPage = 0;
                _desiredSelectedOnPage = 0;
                RenderAppGrid(_filterBox.Text.Trim(), 0, false);
            };
            Grid.SetColumn(_filterBox, 1);
            searchGrid.Children.Add(_filterBox);

            _clearFilterBtn = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = _clearBtnBg,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed,
                ToolTip = "Очистить поиск"
            };
            _clearFilterBtn.Child = LiquidGlassTheme.CreateSfIcon("close", 10.0, Brushes.White);
            _clearFilterBtn.MouseEnter += delegate { _clearFilterBtn.Background = _clearBtnHoverBg; };
            _clearFilterBtn.MouseLeave += delegate { _clearFilterBtn.Background = _clearBtnBg; };
            _clearFilterBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _filterBox.Text = "";
                _filterBox.Focus();
            };
            Grid.SetColumn(_clearFilterBtn, 2);
            searchGrid.Children.Add(_clearFilterBtn);

            _searchClipHost.Children.Add(searchGrid);
            _searchBorder.Child = _searchClipHost;
            topHeaderRow.Children.Add(_searchBorder);

            Border settingsBtn = CreateHeaderActionButton("settings", "Настройки лаунчера", delegate
            {
                HideWithAnimationCore(delegate
                {
                    if (ShellController.Instance != null) ShellController.Instance.ShowLauncherSettings();
                });
            });
            settingsBtn.Margin = new Thickness(12, 0, 0, 0);
            topHeaderRow.Children.Add(settingsBtn);

            Border winOverviewBtn = CreateHeaderActionButton("windows", "Активные окна", delegate
            {
                HideWithAnimationCore(delegate
                {
                    if (ShellController.Instance != null) ShellController.Instance.ToggleWindowSwitcher();
                });
            });
            winOverviewBtn.Margin = new Thickness(8, 0, 0, 0);
            topHeaderRow.Children.Add(winOverviewBtn);

            container.Children.Add(topHeaderRow);

            // Category Filter Pills Bar
            _categoryPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 18)
            };
            container.Children.Add(_categoryPanel);
            RebuildCategoryPills();

            // 8x4 UniformGrid inside clipped viewport for silky horizontal page slides
            double gridW = Math.Min(1280, Math.Max(640, Width - 120));
            double gridH = Math.Min(560, Math.Max(340, Height - 275));

            _gridViewport = new Border
            {
                Width = gridW,
                Height = gridH,
                ClipToBounds = true,
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            _gridPanel = new UniformGrid
            {
                Columns = ColumnsPerPage,
                Rows = RowsPerPage,
                Width = gridW,
                Height = gridH,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _gridTranslate = new TranslateTransform(0, 0);
            _gridPanel.RenderTransform = _gridTranslate;

            _emptyStatePanel = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            UIElement emptyIcon = LiquidGlassTheme.CreateSfIcon("search", 34.0, _lightMutedText);
            FrameworkElement emptyIconFe = emptyIcon as FrameworkElement;
            if (emptyIconFe != null) emptyIconFe.Margin = new Thickness(0, 0, 0, 10);
            _emptyStatePanel.Children.Add(emptyIcon);
            _emptyStatePanel.Children.Add(new TextBlock
            {
                Text = "Ничего не найдено",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            _emptyStatePanel.Children.Add(new TextBlock
            {
                Text = "Попробуйте изменить запрос или категорию",
                FontSize = 12.5,
                Foreground = _lightMutedText,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 14)
            });
            Border resetBtn = CreateHeaderActionButton("refresh", "Сбросить фильтр", delegate
            {
                _activeCategory = "Все";
                _filterBox.Text = "";
                RebuildCategoryPills();
                RenderAppGrid("", 0, true);
                _filterBox.Focus();
            });
            resetBtn.HorizontalAlignment = HorizontalAlignment.Center;
            _emptyStatePanel.Children.Add(resetBtn);

            _gridHost = new Grid { Background = Brushes.Transparent };
            _gridHost.Children.Add(_gridPanel);
            _gridHost.Children.Add(_emptyStatePanel);

            _gridViewport.Child = _gridHost;
            container.Children.Add(_gridViewport);

            // Page Dots & Navigation Bar
            _dotsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 16, 0, 0)
            };
            container.Children.Add(_dotsPanel);

            _root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.OriginalSource == _root || e.OriginalSource == container ||
                    e.OriginalSource == _gridViewport || e.OriginalSource == _gridHost || e.OriginalSource == _gridPanel)
                {
                    HideWithAnimation();
                }
            };

            _root.Children.Add(container);
            Content = _root;

            RenderAppGrid("", 0, false);
        }

        private Border CreateHeaderActionButton(string sfIconName, string label, Action onClick)
        {
            Border b = new Border
            {
                Height = 40,
                CornerRadius = new CornerRadius(20),
                Background = _headerBtnBg,
                BorderBrush = _headerBtnBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 0, 15, 0),
                Cursor = Cursors.Hand
            };

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement ico = LiquidGlassTheme.CreateSfIcon(sfIconName, 14.0, Brushes.White);
            FrameworkElement icoFe = ico as FrameworkElement;
            if (icoFe != null)
            {
                icoFe.VerticalAlignment = VerticalAlignment.Center;
                icoFe.Margin = new Thickness(0, 0, 7, 0);
            }
            sp.Children.Add(ico);
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            });
            b.Child = sp;

            b.MouseEnter += delegate
            {
                b.Background = _headerBtnHoverBg;
                b.BorderBrush = _pillActiveBorder;
            };
            b.MouseLeave += delegate
            {
                b.Background = _headerBtnBg;
                b.BorderBrush = _headerBtnBorder;
            };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return b;
        }

        private void RebuildCategoryPills()
        {
            if (_categoryPanel == null) return;
            _categoryPanel.Children.Clear();

            for (int i = 0; i < CategoryIds.Length; i++)
            {
                string cat = CategoryIds[i];
                string sfIcon = CategorySfIcons[i];
                bool active = string.Equals(cat, _activeCategory, StringComparison.OrdinalIgnoreCase);

                Border pill = new Border
                {
                    CornerRadius = new CornerRadius(15),
                    Background = active ? LiquidGlassTheme.CreateGlassTileBrush(true) : _pillInactiveBg,
                    BorderBrush = active ? _pillActiveBorder : _pillInactiveBorder,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(13, 6, 14, 6),
                    Margin = new Thickness(4, 0, 4, 0),
                    Cursor = Cursors.Hand
                };

                StackPanel sp = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Brush iconBrush = active
                    ? Brushes.White
                    : (string.Equals(cat, "Избранное", StringComparison.Ordinal) ? _favStarGold : _subtleWhiteIcon);
                UIElement iconElem = LiquidGlassTheme.CreateSfIcon(sfIcon, 12.5, iconBrush);
                FrameworkElement iconFe = iconElem as FrameworkElement;
                if (iconFe != null)
                {
                    iconFe.VerticalAlignment = VerticalAlignment.Center;
                    iconFe.Margin = new Thickness(0, 0, 6, 0);
                }
                sp.Children.Add(iconElem);
                sp.Children.Add(new TextBlock
                {
                    Text = cat,
                    FontSize = 12.5,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium,
                    Foreground = Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center
                });
                pill.Child = sp;

                string capturedCat = cat;
                bool capturedActive = active;
                Border capturedPill = pill;
                pill.MouseEnter += delegate
                {
                    if (!capturedActive) capturedPill.Background = _pillHoverBg;
                };
                pill.MouseLeave += delegate
                {
                    if (!capturedActive) capturedPill.Background = _pillInactiveBg;
                };
                pill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    _activeCategory = capturedCat;
                    _currentPage = 0;
                    _desiredSelectedOnPage = 0;
                    RebuildCategoryPills();
                    RenderAppGrid(_filterBox.Text.Trim(), 0, true);
                };
                _categoryPanel.Children.Add(pill);
            }
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (_appContextMenuPopup != null && _appContextMenuPopup.IsOpen)
                {
                    _appContextMenuPopup.IsOpen = false;
                }
                else
                {
                    HideWithAnimation();
                }
                return;
            }

            if (e.Key == Key.Enter)
            {
                if (_pageTiles.Count > 0)
                {
                    e.Handled = true;
                    int idx = Math.Max(0, Math.Min(_selectedOnPage, _pageTiles.Count - 1));
                    AppCatalogEntry target = _pageTiles[idx].Entry;
                    LaunchEntry(target);
                }
                return;
            }

            if (e.Key == Key.PageDown)
            {
                if (_currentPage < _totalPages - 1)
                {
                    e.Handled = true;
                    SwitchToPage(_currentPage + 1, 1, 0);
                }
                return;
            }

            if (e.Key == Key.PageUp)
            {
                if (_currentPage > 0)
                {
                    e.Handled = true;
                    SwitchToPage(_currentPage - 1, -1, 0);
                }
                return;
            }

            if (e.Key == Key.Down)
            {
                if (_pageTiles.Count > 0)
                {
                    e.Handled = true;
                    int next = _selectedOnPage + ColumnsPerPage;
                    if (next < _pageTiles.Count)
                    {
                        _selectedOnPage = next;
                        UpdateTileVisualStates();
                    }
                    else
                    {
                        int curRow = _selectedOnPage / ColumnsPerPage;
                        int lastRow = (_pageTiles.Count - 1) / ColumnsPerPage;
                        if (curRow < lastRow)
                        {
                            _selectedOnPage = _pageTiles.Count - 1;
                            UpdateTileVisualStates();
                        }
                        else if (_currentPage < _totalPages - 1)
                        {
                            SwitchToPage(_currentPage + 1, 1, _selectedOnPage % ColumnsPerPage);
                        }
                    }
                }
                return;
            }

            if (e.Key == Key.Up)
            {
                if (_pageTiles.Count > 0)
                {
                    e.Handled = true;
                    int prev = _selectedOnPage - ColumnsPerPage;
                    if (prev >= 0)
                    {
                        _selectedOnPage = prev;
                        UpdateTileVisualStates();
                    }
                    else if (_currentPage > 0)
                    {
                        int targetOnPrev = (RowsPerPage - 1) * ColumnsPerPage + (_selectedOnPage % ColumnsPerPage);
                        SwitchToPage(_currentPage - 1, -1, targetOnPrev);
                    }
                }
                return;
            }

            if (e.Key == Key.Right)
            {
                if (_filterBox != null && _filterBox.IsKeyboardFocused && !string.IsNullOrEmpty(_filterBox.Text))
                {
                    return;
                }
                bool hasModifiers = (Keyboard.Modifiers & (ModifierKeys.Shift | ModifierKeys.Control | ModifierKeys.Alt)) != 0;
                if (!hasModifiers && _pageTiles.Count > 0)
                {
                    e.Handled = true;
                    if (_selectedOnPage + 1 < _pageTiles.Count)
                    {
                        _selectedOnPage++;
                        UpdateTileVisualStates();
                    }
                    else if (_currentPage < _totalPages - 1)
                    {
                        SwitchToPage(_currentPage + 1, 1, 0);
                    }
                }
                return;
            }

            if (e.Key == Key.Left)
            {
                if (_filterBox != null && _filterBox.IsKeyboardFocused && !string.IsNullOrEmpty(_filterBox.Text))
                {
                    return;
                }
                bool hasModifiers = (Keyboard.Modifiers & (ModifierKeys.Shift | ModifierKeys.Control | ModifierKeys.Alt)) != 0;
                if (!hasModifiers && _pageTiles.Count > 0)
                {
                    e.Handled = true;
                    if (_selectedOnPage > 0)
                    {
                        _selectedOnPage--;
                        UpdateTileVisualStates();
                    }
                    else if (_currentPage > 0)
                    {
                        SwitchToPage(_currentPage - 1, -1, AppsPerPage - 1);
                    }
                }
            }
        }

        private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Delta < 0 && _currentPage < _totalPages - 1)
            {
                SwitchToPage(_currentPage + 1, 1, 0);
            }
            else if (e.Delta > 0 && _currentPage > 0)
            {
                SwitchToPage(_currentPage - 1, -1, 0);
            }
        }

        private void SwitchToPage(int newPage, int direction, int targetSelectedOnPage)
        {
            if (newPage < 0 || newPage >= _totalPages || newPage == _currentPage) return;
            _currentPage = newPage;
            _desiredSelectedOnPage = targetSelectedOnPage;
            RenderAppGrid(_filterBox.Text.Trim(), direction, false);
        }

        public void OnCatalogUpdated()
        {
            RenderAppGrid(_filterBox != null ? _filterBox.Text.Trim() : "", 0, false);
        }

        public void ApplyThemeVisuals()
        {
            RebuildCategoryPills();
            RenderAppGrid(_filterBox != null ? _filterBox.Text.Trim() : "", 0, false);
        }

        private void LaunchEntry(AppCatalogEntry entry)
        {
            if (entry == null) return;
            HideWithAnimation();
            ShellController.RunProcess(entry.Cmd, entry.Args);
        }

        private void RenderAppGrid(string filter, int slideDirection, bool animateStagger)
        {
            _gridPanel.Children.Clear();
            _filteredApps.Clear();
            _pageTiles.Clear();

            List<AppCatalogEntry> allApps = ShellController.Instance != null
                ? ShellController.Instance.InstalledApps
                : new List<AppCatalogEntry>();

            _placeholderText.Text = string.Format("Поиск среди {0} приложений (ПКМ — меню)...", allApps.Count);

            for (int i = 0; i < allApps.Count; i++)
            {
                AppCatalogEntry entry = allApps[i];
                if (!string.IsNullOrEmpty(filter))
                {
                    if (entry.Title.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0 &&
                        (entry.Category ?? "").IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                }
                else if (_activeCategory != "Все")
                {
                    if (_activeCategory == "Избранное")
                    {
                        if (ShellController.Instance == null || !ShellController.Instance.IsFavoriteApp(entry.Title)) continue;
                    }
                    else if (!string.Equals(entry.Category, _activeCategory, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                }
                _filteredApps.Add(entry);
            }

            _totalPages = Math.Max(1, (int)Math.Ceiling(_filteredApps.Count / (double)AppsPerPage));
            if (_currentPage >= _totalPages) _currentPage = _totalPages - 1;
            if (_currentPage < 0) _currentPage = 0;

            int startIdx = _currentPage * AppsPerPage;
            int endIdx = Math.Min(startIdx + AppsPerPage, _filteredApps.Count);

            List<UIElement> staggerItems = animateStagger ? new List<UIElement>(endIdx - startIdx) : null;

            for (int i = startIdx; i < endIdx; i++)
            {
                AppCatalogEntry entry = _filteredApps[i];
                bool isFav = ShellController.Instance != null && ShellController.Instance.IsFavoriteApp(entry.Title);

                Border itemBox = new Border
                {
                    Margin = new Thickness(6, 4, 6, 4),
                    CornerRadius = new CornerRadius(18),
                    Background = Brushes.Transparent,
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand
                };

                StackPanel sp = new StackPanel
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };

                ScaleTransform iconScale = new ScaleTransform(1.0, 1.0);
                Grid iconWrap = new Grid
                {
                    Width = 78,
                    Height = 78,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = iconScale
                };

                ImageSource fallbackIcon = ShellController.Instance != null ? ShellController.Instance.GetIcon("finder.png") : null;
                Image img = new Image
                {
                    Source = entry.IconSource ?? fallbackIcon,
                    Width = 72,
                    Height = 72,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Effect = _tileIconShadow
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                iconWrap.Children.Add(img);

                if (isFav)
                {
                    Border starBadge = new Border
                    {
                        Width = 18,
                        Height = 18,
                        CornerRadius = new CornerRadius(9),
                        Background = _favBadgeBg,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(0, 2, 2, 0)
                    };
                    starBadge.Child = LiquidGlassTheme.CreateSfIcon("star-filled", 10.5, Brushes.Black);
                    iconWrap.Children.Add(starBadge);
                }
                sp.Children.Add(iconWrap);

                TextBlock titleBlock = new TextBlock
                {
                    Text = entry.Title,
                    Foreground = Brushes.White,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Medium,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextAlignment = TextAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 136,
                    Margin = new Thickness(0, 6, 0, 0)
                };
                sp.Children.Add(titleBlock);

                itemBox.Child = sp;

                TileVisual tv = new TileVisual
                {
                    Box = itemBox,
                    IconWrap = iconWrap,
                    IconScale = iconScale,
                    Entry = entry,
                    IsHovered = false
                };
                _pageTiles.Add(tv);

                TileVisual capTv = tv;
                itemBox.MouseEnter += delegate
                {
                    capTv.IsHovered = true;
                    UpdateSingleTileVisual(capTv, _pageTiles.IndexOf(capTv) == _selectedOnPage);
                };
                itemBox.MouseLeave += delegate
                {
                    capTv.IsHovered = false;
                    UpdateSingleTileVisual(capTv, _pageTiles.IndexOf(capTv) == _selectedOnPage);
                };
                itemBox.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    LaunchEntry(capTv.Entry);
                };
                itemBox.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    ShowAppContextMenu(capTv.Box, capTv.Entry);
                };

                _gridPanel.Children.Add(itemBox);
                if (staggerItems != null) staggerItems.Add(itemBox);
            }

            if (_pageTiles.Count > 0)
            {
                if (_emptyStatePanel != null) _emptyStatePanel.Visibility = Visibility.Collapsed;
                _selectedOnPage = Math.Max(0, Math.Min(_desiredSelectedOnPage, _pageTiles.Count - 1));
                UpdateTileVisualStates();
            }
            else
            {
                _selectedOnPage = 0;
                if (_emptyStatePanel != null) _emptyStatePanel.Visibility = Visibility.Visible;
            }
            _desiredSelectedOnPage = 0;

            RebuildPageDots();

            if (slideDirection != 0 && _gridTranslate != null)
            {
                _gridPanel.Opacity = 0.25;
                AnimationHelper.AnimateOpacity(_gridPanel, 1.0, 180);
                DoubleAnimation slideAnim = new DoubleAnimation
                {
                    From = slideDirection * 120.0,
                    To = 0.0,
                    Duration = TimeSpan.FromMilliseconds(240),
                    EasingFunction = AnimationHelper.ExpoEaseOut
                };
                _gridTranslate.BeginAnimation(TranslateTransform.XProperty, slideAnim);
            }
            else
            {
                _gridTranslate.BeginAnimation(TranslateTransform.XProperty, null);
                _gridTranslate.X = 0.0;
                _gridPanel.BeginAnimation(UIElement.OpacityProperty, null);
                _gridPanel.Opacity = 1.0;

                if (staggerItems != null && staggerItems.Count > 0)
                {
                    AnimationHelper.StaggerFadeSlideIn(staggerItems, 9.0, 10.0, 200.0);
                }
            }
        }

        private void UpdateTileVisualStates()
        {
            for (int i = 0; i < _pageTiles.Count; i++)
            {
                UpdateSingleTileVisual(_pageTiles[i], i == _selectedOnPage);
            }
        }

        private void UpdateSingleTileVisual(TileVisual tv, bool isSelected)
        {
            if (tv == null || tv.Box == null || tv.IconScale == null) return;

            if (tv.IsHovered)
            {
                tv.Box.Background = _tileHoverBg;
                tv.Box.BorderBrush = _tileHoverBorder;
                tv.Box.Effect = _tileGlowShadow;
                AnimationHelper.AnimateScale(tv.IconScale, 1.12, 130);
            }
            else if (isSelected)
            {
                tv.Box.Background = _tileSelectedBg;
                tv.Box.BorderBrush = _tileSelectedBorder;
                tv.Box.Effect = _tileGlowShadow;
                AnimationHelper.AnimateScale(tv.IconScale, 1.05, 130);
            }
            else
            {
                tv.Box.Background = Brushes.Transparent;
                tv.Box.BorderBrush = Brushes.Transparent;
                tv.Box.Effect = null;
                AnimationHelper.AnimateScale(tv.IconScale, 1.0, 150);
            }
        }

        private void RebuildPageDots()
        {
            _dotsPanel.Children.Clear();
            if (_totalPages <= 1) return;

            Border prevBtn = CreatePageArrow(true, _currentPage > 0, delegate
            {
                SwitchToPage(_currentPage - 1, -1, 0);
            });
            _dotsPanel.Children.Add(prevBtn);

            for (int p = 0; p < _totalPages; p++)
            {
                int pageIndex = p;
                bool active = (p == _currentPage);
                Border dot = new Border
                {
                    Width = active ? 22 : 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = active ? Brushes.White : _dotInactiveBg,
                    Effect = active ? _dotGlowShadow : null,
                    Margin = new Thickness(5, 0, 5, 0),
                    Cursor = Cursors.Hand
                };
                if (!active)
                {
                    Border capDot = dot;
                    dot.MouseEnter += delegate { capDot.Background = _dotHoverBg; };
                    dot.MouseLeave += delegate { capDot.Background = _dotInactiveBg; };
                }
                dot.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    SwitchToPage(pageIndex, pageIndex > _currentPage ? 1 : -1, 0);
                };
                _dotsPanel.Children.Add(dot);
            }

            Border nextBtn = CreatePageArrow(false, _currentPage < _totalPages - 1, delegate
            {
                SwitchToPage(_currentPage + 1, 1, 0);
            });
            _dotsPanel.Children.Add(nextBtn);
        }

        private void ShowAppContextMenu(FrameworkElement anchor, AppCatalogEntry app)
        {
            if (_appContextMenuPopup != null && _appContextMenuPopup.IsOpen)
            {
                _appContextMenuPopup.IsOpen = false;
            }

            Popup popup = new Popup
            {
                AllowsTransparency = true,
                PlacementTarget = anchor,
                Placement = PlacementMode.Bottom,
                VerticalOffset = -8,
                StaysOpen = false,
                PopupAnimation = PopupAnimation.Fade
            };

            Border outer = new Border
            {
                Margin = new Thickness(10),
                Background = LiquidGlassTheme.CreateGlassBrush(236, 248),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(5),
                MinWidth = 235,
                Effect = _menuShadow
            };

            StackPanel stack = new StackPanel();
            stack.Children.Add(CreateMenuRow("play", Brushes.White, "Открыть «" + app.Title + "»", delegate
            {
                popup.IsOpen = false;
                HideWithAnimation();
                ShellController.RunProcess(app.Cmd, app.Args);
            }));

            stack.Children.Add(CreateMenuRow("shield", Brushes.White, "Запустить от имени администратора", delegate
            {
                popup.IsOpen = false;
                HideWithAnimation();
                ShellController.RunProcessEx(app.Cmd, app.Args, true);
            }));

            bool pinned = ShellController.Instance != null &&
                (ShellController.Instance.IsAppPinnedInDock(app.Cmd) || ShellController.Instance.IsAppPinnedInDock(app.Title));
            stack.Children.Add(CreateMenuRow(pinned ? "close" : "pin", Brushes.White,
                pinned ? "Открепить из Dock" : "Закрепить в Dock", delegate
            {
                popup.IsOpen = false;
                if (ShellController.Instance == null) return;
                if (pinned)
                {
                    string unpinKey = (!string.IsNullOrEmpty(app.Cmd) && !string.Equals(app.Cmd, "explorer.exe", StringComparison.OrdinalIgnoreCase))
                        ? app.Cmd
                        : app.Title;
                    ShellController.Instance.UnpinAppFromDock(unpinKey);
                }
                else
                {
                    ShellController.Instance.PinAppToDock(app.Title, app.Cmd, app.Args);
                }
            }));

            bool isFav = ShellController.Instance != null && ShellController.Instance.IsFavoriteApp(app.Title);
            stack.Children.Add(CreateMenuRow(isFav ? "star" : "star-filled", isFav ? Brushes.White : _favStarGold,
                isFav ? "Убрать из Избранного" : "Добавить в Избранное", delegate
            {
                popup.IsOpen = false;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.ToggleFavoriteApp(app.Title);
                }
                RenderAppGrid(_filterBox.Text.Trim(), 0, false);
            }));

            if (!string.IsNullOrEmpty(app.Cmd) && app.Cmd.IndexOf('\\') >= 0 && File.Exists(app.Cmd))
            {
                stack.Children.Add(CreateMenuRow("folder", Brushes.White, "Открыть расположение файла", delegate
                {
                    popup.IsOpen = false;
                    HideWithAnimation();
                    ShellController.OpenFileLocation(app.Cmd);
                }));
            }

            stack.Children.Add(new Border
            {
                Height = 1,
                Background = _menuSeparatorBrush,
                Margin = new Thickness(8, 4, 8, 4)
            });

            stack.Children.Add(CreateMenuRow("eye", _subtleWhiteIcon, "Скрыть из лаунчера", delegate
            {
                popup.IsOpen = false;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.HideAppFromCatalog(app.Title);
                }
            }));

            outer.Child = stack;
            popup.Child = outer;
            _appContextMenuPopup = popup;
            popup.IsOpen = true;
        }

        private FrameworkElement CreateMenuRow(string sfIconName, Brush iconBrush, string text, Action onClick)
        {
            Border row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 6, 10, 6),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            Border icoSlot = new Border
            {
                Width = 20,
                Height = 16,
                Margin = new Thickness(0, 0, 8, 0),
                Child = LiquidGlassTheme.CreateSfIcon(sfIconName, 13.0, iconBrush)
            };
            sp.Children.Add(icoSlot);
            sp.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 13,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            });
            row.Child = sp;

            row.MouseEnter += delegate { row.Background = LiquidGlassTheme.AccentBlueBrush; };
            row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
            row.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return row;
        }

        private Border CreatePageArrow(bool isLeft, bool enabled, Action onClick)
        {
            Border b = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = enabled ? _arrowEnabledBg : _arrowDisabledBg,
                Margin = new Thickness(10, 0, 10, 0),
                Cursor = enabled ? Cursors.Hand : Cursors.Arrow
            };
            b.Child = LiquidGlassTheme.CreateSfIcon(
                isLeft ? "chevron-left" : "chevron-right",
                12.5,
                enabled ? _subtleWhiteIcon : _disabledWhiteIcon);

            if (enabled)
            {
                b.MouseEnter += delegate { b.Background = _arrowHoverBg; };
                b.MouseLeave += delegate { b.Background = _arrowEnabledBg; };
                b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    if (onClick != null) onClick();
                };
            }
            return b;
        }

        public void ShowWithAnimation()
        {
            _animGeneration++;
            _isClosing = false;

            Left = 0;
            Top = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = SystemParameters.PrimaryScreenHeight;
            _scaleTransform.CenterX = Width / 2.0;
            _scaleTransform.CenterY = Height / 2.0;

            if (ShellController.Instance != null)
            {
                ShellController.Instance.RefreshInstalledAppsAsync(true);
            }

            _filterBox.Text = "";
            _placeholderText.Visibility = Visibility.Visible;
            if (_clearFilterBtn != null) _clearFilterBtn.Visibility = Visibility.Collapsed;
            _currentPage = 0;
            _desiredSelectedOnPage = 0;

            RebuildCategoryPills();
            RenderAppGrid("", 0, true);

            _root.BeginAnimation(UIElement.OpacityProperty, null);
            _root.Opacity = 0.0;
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _scaleTransform.ScaleX = 1.07;
            _scaleTransform.ScaleY = 1.07;

            Show();
            Activate();
            _filterBox.Focus();
            Keyboard.Focus(_filterBox);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (IsVisible && !_isClosing)
                {
                    Activate();
                    _filterBox.Focus();
                    Keyboard.Focus(_filterBox);
                }
            }));

            AnimationHelper.FadeIn(_root, 200);
            DoubleAnimation scaleAnim = new DoubleAnimation
            {
                From = 1.07,
                To = 1.0,
                Duration = TimeSpan.FromMilliseconds(230),
                EasingFunction = AnimationHelper.ExpoEaseOut
            };
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnim);
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnim);
        }

        public void HideWithAnimation()
        {
            HideWithAnimationCore(null);
        }

        private void HideWithAnimationCore(Action onCompleted)
        {
            if (_appContextMenuPopup != null) _appContextMenuPopup.IsOpen = false;
            if (!IsVisible || _isClosing)
            {
                if (!IsVisible && onCompleted != null) onCompleted();
                return;
            }

            _isClosing = true;
            int gen = _animGeneration;

            AnimationHelper.FadeOut(_root, 150, delegate
            {
                if (_animGeneration == gen && _isClosing)
                {
                    _isClosing = false;
                    Hide();
                    if (onCompleted != null) onCompleted();
                }
            });

            DoubleAnimation scaleOut = new DoubleAnimation
            {
                From = _scaleTransform.ScaleX,
                To = 1.05,
                Duration = TimeSpan.FromMilliseconds(150),
                EasingFunction = AnimationHelper.DefaultEaseIn
            };
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, scaleOut);
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, scaleOut);
        }
    }
}
