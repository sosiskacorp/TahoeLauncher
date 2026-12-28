using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace MacOSTahoe
{
    public class WindowSwitcherWindow : Window, IThemeRefreshable
    {
        // =====================================================================
        // FROZEN SHARED BRUSHES & EFFECTS (0-allocation reuse, C# 5.0)
        // =====================================================================
        private static readonly Brush _backdropBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(172, 10, 14, 24));
        private static readonly Brush _pillBgBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(46, 255, 255, 255));
        private static readonly Brush _pillBorderBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(72, 255, 255, 255));
        private static readonly Brush _pillHoverBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(78, 255, 255, 255));
        private static readonly Brush _subtleTextBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(188, 235, 235, 245));
        private static readonly Brush _mutedTextBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(148, 225, 225, 240));
        private static readonly Brush _cardBodyBgBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(28, 255, 255, 255));
        private static readonly Brush _cardTitleBarBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(22, 255, 255, 255));
        private static readonly Brush _cardHoverBorderBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(235, 130, 198, 255));
        private static readonly Brush _miniWinBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(92, 255, 255, 255));
        private static readonly Brush _miniWinRimBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(148, 255, 255, 255));
        private static readonly Brush _spaceActiveBorderBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(46, 160, 255));
        private static readonly Brush _spaceIdleBorderBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(88, 255, 255, 255));
        private static readonly Brush _spaceHoverBorderBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(190, 255, 255, 255));
        private static readonly Brush _spaceDropBorderBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(48, 209, 88));
        private static readonly Brush _spaceDropBadgeBgBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(220, 48, 209, 88));
        private static readonly Brush _closeSpaceBgBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(190, 24, 28, 38));
        private static readonly Brush _closeSpaceRimBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(120, 255, 255, 255));
        private static readonly Brush _closeRedBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(255, 95, 87));
        private static readonly Brush _closeRedHoverBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(255, 59, 48));
        private static readonly Brush _closeRedRimBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(165, 178, 42, 36));
        private static readonly Brush _tlRedBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(255, 95, 87));
        private static readonly Brush _tlYellowBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(254, 188, 46));
        private static readonly Brush _tlGreenBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(40, 200, 64));
        private static readonly Brush _menuDividerBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(42, 255, 255, 255));

        private static readonly LinearGradientBrush _spaceTitleScrimBrush = LiquidGlassTheme.CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(10, 8, 12, 20), 0.0),
            new GradientStop(Color.FromArgb(80, 8, 12, 20), 0.45),
            new GradientStop(Color.FromArgb(215, 8, 10, 18), 1.0));

        private static readonly LinearGradientBrush _spaceFallbackDarkBrush = LiquidGlassTheme.CreateFrozenLinearBrush(
            new Point(0, 0), new Point(1, 1),
            new GradientStop(Color.FromRgb(24, 58, 128), 0.0),
            new GradientStop(Color.FromRgb(56, 36, 118), 0.55),
            new GradientStop(Color.FromRgb(16, 26, 58), 1.0));

        private static readonly LinearGradientBrush _spaceFallbackLightBrush = LiquidGlassTheme.CreateFrozenLinearBrush(
            new Point(0, 0), new Point(1, 1),
            new GradientStop(Color.FromRgb(72, 148, 232), 0.0),
            new GradientStop(Color.FromRgb(108, 112, 224), 0.55),
            new GradientStop(Color.FromRgb(42, 86, 168), 1.0));

        private static readonly DropShadowEffect _cardShadow = LiquidGlassTheme.CreateSoftShadow(22.0, 6.0, 0.48);
        private static readonly DropShadowEffect _popupShadow = LiquidGlassTheme.CreateSoftShadow(20.0, 6.0, 0.55);
        private static readonly DropShadowEffect _activeSpaceGlow = LiquidGlassTheme.CreateFrozenGlow(Color.FromRgb(10, 132, 255), 18.0, 0.85);
        private static readonly DropShadowEffect _dropSpaceGlow = LiquidGlassTheme.CreateFrozenGlow(Color.FromRgb(48, 209, 88), 22.0, 0.95);
        private static readonly Brush _titleCapsuleBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(172, 22, 24, 34));
        private static readonly Brush _titleCapsuleRimBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(60, 255, 255, 255));
        private static readonly Brush _spacesStripBgBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(88, 12, 14, 22));
        private static readonly Brush _spacesStripRimBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(40, 255, 255, 255));

        private static readonly Dictionary<string, ImageSource> _wallpaperThumbCache =
            new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        // =====================================================================
        // INSTANCE FIELDS
        // =====================================================================
        private StackPanel _spacesStack;
        private Border _spacesContainer;
        private StackPanel _windowsHost;
        private int _currentSpaceIndex = 0;
        private bool _groupByApp = false;

        private OpenWindowEntry _draggedWindow = null;
        private Point _dragStartPoint;
        private bool _isDragging = false;
        private Popup _spaceMenuPopup;
        private StackPanel _container;
        private ScaleTransform _containerScale;
        private bool _isClosing = false;
        private readonly HashSet<IntPtr> _closingHwnds = new HashSet<IntPtr>();

        public WindowSwitcherWindow()
        {
            Title = "Mission Control & Spaces";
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

            BuildUI();

            Visibility = Visibility.Collapsed;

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

            PreviewMouseMove += delegate(object s, MouseEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed && _draggedWindow != null && !_isDragging)
                {
                    Point cur = e.GetPosition(this);
                    if (Math.Abs(cur.X - _dragStartPoint.X) > 10 || Math.Abs(cur.Y - _dragStartPoint.Y) > 10)
                    {
                        _isDragging = true;
                    }
                }
            };

            MouseLeftButtonUp += delegate
            {
                _isDragging = false;
                _draggedWindow = null;
            };

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape || e.Key == Key.F3)
                {
                    e.Handled = true;
                    HideAnimated();
                }
                else if (e.Key == Key.Left)
                {
                    e.Handled = true;
                    if (_currentSpaceIndex > 0 && ShellController.Instance != null)
                    {
                        _currentSpaceIndex--;
                        ShellController.Instance.SwitchToSpace(_currentSpaceIndex);
                        RefreshSpacesBar();
                        PopulateWindows(true);
                    }
                }
                else if (e.Key == Key.Right)
                {
                    e.Handled = true;
                    if (ShellController.Instance != null &&
                        ShellController.Instance.Config.Spaces != null &&
                        _currentSpaceIndex < ShellController.Instance.Config.Spaces.Count - 1)
                    {
                        _currentSpaceIndex++;
                        ShellController.Instance.SwitchToSpace(_currentSpaceIndex);
                        RefreshSpacesBar();
                        PopulateWindows(true);
                    }
                }
            };
        }

        private void BuildUI()
        {
            Grid root = new Grid { Background = Brushes.Transparent };
            root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.OriginalSource == root) HideAnimated();
            };

            StackPanel container = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 28, 0, 0),
                Width = Math.Min(1380, Width - 50)
            };
            _container = container;
            _containerScale = new ScaleTransform(1.0, 1.0);
            container.RenderTransform = _containerScale;
            container.RenderTransformOrigin = new Point(0.5, 0.35);

            // 1. MINIMALIST TOP SPACES THUMBNAIL STRIP
            _spacesContainer = new Border
            {
                Background = _spacesStripBgBrush,
                BorderBrush = _spacesStripRimBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Margin = new Thickness(0, 0, 0, 22),
                Padding = new Thickness(16, 12, 16, 12),
                CornerRadius = new CornerRadius(18)
            };

            ScrollViewer spacesScrollViewer = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            _spacesStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(2, 2, 2, 2)
            };
            spacesScrollViewer.Content = _spacesStack;
            _spacesContainer.Child = spacesScrollViewer;
            container.Children.Add(_spacesContainer);

            // 2. FRAMELESS WINDOWS GALLERY
            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = Math.Max(300, Height - 180)
            };
            _windowsHost = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            sv.Content = _windowsHost;
            container.Children.Add(sv);

            root.Children.Add(container);
            Content = root;
        }

        public void ApplyThemeVisuals()
        {
            RefreshSpacesBar();
            PopulateWindows(false);
        }

        public void ShowAnimated()
        {
            ScreenInfo mon = ScreenHelper.GetActiveMonitor();
            Left = mon.BoundsDip.Left;
            Top = mon.BoundsDip.Top;
            Width = mon.BoundsDip.Width;
            Height = mon.BoundsDip.Height;

            _isClosing = false;
            _isDragging = false;
            _draggedWindow = null;
            _closingHwnds.Clear();

            if (ShellController.Instance != null)
            {
                _currentSpaceIndex = ShellController.Instance.Config.CurrentSpaceIndex;
                _groupByApp = ShellController.Instance.Config.MissionControlGroupByApp;
            }

            RefreshSpacesBar();
            PopulateWindows(true);

            Opacity = 0.0;
            _container.Opacity = 0.0;
            Show();
            Activate();
            Focus();

            AnimationHelper.FadeIn(this, 180);
            AnimationHelper.SpringPopIn(_container, _containerScale, 0.94, 240);
        }

        public void ShowAndRefresh()
        {
            ShowAnimated();
        }

        public void HideAnimated(Action onCompleted = null)
        {
            if (_isClosing || !IsVisible) return;
            _isClosing = true;
            _isDragging = false;
            _draggedWindow = null;
            if (_spaceMenuPopup != null && _spaceMenuPopup.IsOpen) _spaceMenuPopup.IsOpen = false;

            AnimationHelper.FadeOut(this, 140);
            AnimationHelper.ScaleAndFadeOut(_container, _containerScale, 0.96, 140, delegate
            {
                Hide();
                _isClosing = false;
                if (onCompleted != null) onCompleted();
            });
        }

        private ImageSource GetSpaceWallpaperThumbnail(int spaceIndex)
        {
            try
            {
                string path = null;
                if (ShellController.Instance != null &&
                    ShellController.Instance.Config != null &&
                    ShellController.Instance.Config.SpaceWallpapers != null &&
                    spaceIndex >= 0 &&
                    spaceIndex < ShellController.Instance.Config.SpaceWallpapers.Count)
                {
                    string candidate = ShellController.Instance.Config.SpaceWallpapers[spaceIndex];
                    if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate))
                    {
                        path = candidate;
                    }
                }

                if (string.IsNullOrEmpty(path))
                {
                    using (RegistryKey dkey = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", false))
                    {
                        if (dkey != null)
                        {
                            object val = dkey.GetValue("WallPaper");
                            string regWp = val as string;
                            if (!string.IsNullOrEmpty(regWp) && File.Exists(regWp))
                            {
                                path = regWp;
                            }
                        }
                    }
                }

                if (string.IsNullOrEmpty(path) && ShellController.Instance != null && !string.IsNullOrEmpty(ShellController.Instance.WallpapersDir))
                {
                    string fileName = LiquidGlassTheme.IsDarkMode ? "26-Tahoe-Dark-6K.jpg" : "26-Tahoe-Light-6K.jpg";
                    string fallbackPath = Path.Combine(ShellController.Instance.WallpapersDir, fileName);
                    if (File.Exists(fallbackPath))
                    {
                        path = fallbackPath;
                    }
                }

                if (string.IsNullOrEmpty(path)) return null;

                long ticks = File.GetLastWriteTimeUtc(path).Ticks;
                string key = path + "|" + ticks.ToString(CultureInfo.InvariantCulture);
                ImageSource cached;
                if (_wallpaperThumbCache.TryGetValue(key, out cached))
                {
                    return cached;
                }

                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                bmp.DecodePixelWidth = 220;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                if (bmp.CanFreeze) bmp.Freeze();

                if (_wallpaperThumbCache.Count > 24)
                {
                    _wallpaperThumbCache.Clear();
                }
                _wallpaperThumbCache[key] = bmp;
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private void RefreshSpacesBar()
        {
            _spacesStack.Children.Clear();

            List<string> spaces = (ShellController.Instance != null && ShellController.Instance.Config.Spaces != null && ShellController.Instance.Config.Spaces.Count > 0)
                ? ShellController.Instance.Config.Spaces
                : new List<string> { "Рабочий стол 1" };
            _currentSpaceIndex = (ShellController.Instance != null) ? ShellController.Instance.Config.CurrentSpaceIndex : 0;
            if (_currentSpaceIndex < 0 || _currentSpaceIndex >= spaces.Count) _currentSpaceIndex = 0;

            List<OpenWindowEntry> allWins = (ShellController.Instance != null)
                ? ShellController.Instance.GetOpenApplicationWindows()
                : new List<OpenWindowEntry>();

            for (int i = 0; i < spaces.Count; i++)
            {
                int index = i;
                string spaceName = spaces[i];
                bool isActive = (index == _currentSpaceIndex);

                int spaceWinCount = 0;
                for (int w = 0; w < allWins.Count; w++)
                {
                    IntPtr wh = allWins[w].Hwnd;
                    if (_closingHwnds.Contains(wh)) continue;
                    int assigned = _currentSpaceIndex;
                    if (ShellController.Instance != null && ShellController.Instance.WindowSpaceMap != null)
                    {
                        int mapped;
                        if (ShellController.Instance.WindowSpaceMap.TryGetValue(wh, out mapped))
                        {
                            assigned = mapped;
                        }
                    }
                    if (assigned == index) spaceWinCount++;
                }

                Brush defaultBorderBrush = isActive ? _spaceActiveBorderBrush : _spaceIdleBorderBrush;
                double defaultBorderThickness = isActive ? 2.2 : 1.0;

                // Mini wallpaper background or fallback Tahoe gradient
                ImageSource wpThumb = GetSpaceWallpaperThumbnail(index);
                Brush thumbBgBrush;
                if (wpThumb != null)
                {
                    ImageBrush imgBrush = new ImageBrush(wpThumb);
                    imgBrush.Stretch = Stretch.UniformToFill;
                    if (imgBrush.CanFreeze) imgBrush.Freeze();
                    thumbBgBrush = imgBrush;
                }
                else
                {
                    thumbBgBrush = LiquidGlassTheme.IsDarkMode ? _spaceFallbackDarkBrush : _spaceFallbackLightBrush;
                }

                Border spaceCard = new Border
                {
                    Width = 136,
                    Height = 76,
                    CornerRadius = new CornerRadius(9),
                    Background = thumbBgBrush,
                    BorderBrush = defaultBorderBrush,
                    BorderThickness = new Thickness(defaultBorderThickness),
                    Margin = new Thickness(6, 2, 6, 2),
                    Cursor = Cursors.Hand,
                    Effect = isActive ? _activeSpaceGlow : _cardShadow,
                    RenderTransformOrigin = new Point(0.5, 0.5)
                };
                ScaleTransform spaceScale = new ScaleTransform(1.0, 1.0);
                spaceCard.RenderTransform = spaceScale;

                Grid cardGrid = new Grid();

                // Readability scrim + top specular sheen inside rounded thumbnail
                Border scrimLayer = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Background = _spaceTitleScrimBrush,
                    IsHitTestVisible = false
                };
                cardGrid.Children.Add(scrimLayer);

                Border thumbSheen = new Border
                {
                    Height = 26,
                    CornerRadius = new CornerRadius(10, 10, 0, 0),
                    Background = LiquidGlassTheme.CreateTopSheenBrush(),
                    VerticalAlignment = VerticalAlignment.Top,
                    IsHitTestVisible = false
                };
                cardGrid.Children.Add(thumbSheen);

                // Miniature window layout preview inside the Space thumbnail
                Grid previewArea = new Grid
                {
                    Margin = new Thickness(12, 10, 12, 32),
                    IsHitTestVisible = false
                };
                if (spaceWinCount > 0)
                {
                    int previewCount = Math.Min(3, spaceWinCount);
                    for (int p = 0; p < previewCount; p++)
                    {
                        double offsetX = (p - (previewCount - 1) * 0.5) * 20.0;
                        double offsetY = (p % 2 == 0) ? -2.0 : 3.0;
                        Border miniWin = new Border
                        {
                            Width = 46,
                            Height = 28,
                            CornerRadius = new CornerRadius(4),
                            Background = _miniWinBrush,
                            BorderBrush = _miniWinRimBrush,
                            BorderThickness = new Thickness(0.8),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(offsetX, offsetY, 0, 0)
                        };
                        previewArea.Children.Add(miniWin);
                    }
                }
                else
                {
                    UIElement desktopSf = LiquidGlassTheme.CreateSfIcon("desktop", 20, _subtleTextBrush);
                    FrameworkElement desktopFe = desktopSf as FrameworkElement;
                    if (desktopFe != null)
                    {
                        desktopFe.HorizontalAlignment = HorizontalAlignment.Center;
                        desktopFe.VerticalAlignment = VerticalAlignment.Center;
                        desktopFe.Opacity = 0.72;
                    }
                    previewArea.Children.Add(desktopSf);
                }
                cardGrid.Children.Add(previewArea);

                // Drop-target hint pill (shown only when dragging a window over this Space)
                Border dropBadge = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Background = _spaceDropBadgeBgBrush,
                    Padding = new Thickness(7, 2, 7, 2),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 6, 0, 0),
                    Opacity = 0.0,
                    IsHitTestVisible = false
                };
                dropBadge.Child = new TextBlock
                {
                    Text = "Переместить сюда",
                    FontSize = 9.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                };
                cardGrid.Children.Add(dropBadge);

                // Active indicator dot (top-left)
                if (isActive)
                {
                    Border activePill = new Border
                    {
                        CornerRadius = new CornerRadius(5),
                        Background = LiquidGlassTheme.AccentBlueBrush,
                        Padding = new Thickness(5, 1, 5, 1),
                        HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(6, 6, 0, 0),
                        IsHitTestVisible = false
                    };
                    activePill.Child = new TextBlock
                    {
                        Text = "АКТИВЕН",
                        FontSize = 8,
                        FontWeight = FontWeights.Bold,
                        Foreground = Brushes.White
                    };
                    cardGrid.Children.Add(activePill);
                }

                // Hover-revealed "×" button to close Space (when > 1 space)
                Border closeSpaceBtn = null;
                if (spaces.Count > 1)
                {
                    closeSpaceBtn = new Border
                    {
                        Width = 20,
                        Height = 20,
                        CornerRadius = new CornerRadius(10),
                        Background = _closeSpaceBgBrush,
                        BorderBrush = _closeSpaceRimBrush,
                        BorderThickness = new Thickness(0.9),
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(0, 5, 5, 0),
                        Cursor = Cursors.Hand,
                        Opacity = 0.0,
                        IsHitTestVisible = false,
                        ToolTip = "Закрыть рабочий стол"
                    };
                    closeSpaceBtn.Child = LiquidGlassTheme.CreateSfIcon("close", 9, Brushes.White);

                    closeSpaceBtn.MouseEnter += delegate
                    {
                        closeSpaceBtn.Background = _closeRedHoverBrush;
                        closeSpaceBtn.BorderBrush = _closeRedRimBrush;
                    };
                    closeSpaceBtn.MouseLeave += delegate
                    {
                        closeSpaceBtn.Background = _closeSpaceBgBrush;
                        closeSpaceBtn.BorderBrush = _closeSpaceRimBrush;
                    };
                    closeSpaceBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                    };
                    closeSpaceBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        if (ShellController.Instance != null)
                        {
                            ShellController.Instance.CloseSpace(index);
                        }
                        RefreshSpacesBar();
                        PopulateWindows(false);
                    };
                    cardGrid.Children.Add(closeSpaceBtn);
                }

                // Bottom Space title & window count
                string countText = (spaceWinCount == 0) ? "Пусто" : (spaceWinCount == 1 ? "1 окно" : (spaceWinCount < 5 ? spaceWinCount + " окна" : spaceWinCount + " окон"));
                StackPanel titleStack = new StackPanel
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(6, 0, 6, 5),
                    IsHitTestVisible = false
                };
                titleStack.Children.Add(new TextBlock
                {
                    Text = spaceName,
                    FontSize = 11,
                    FontWeight = isActive ? FontWeights.Bold : FontWeights.SemiBold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                titleStack.Children.Add(new TextBlock
                {
                    Text = countText,
                    FontSize = 9.5,
                    Foreground = _subtleTextBrush,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                cardGrid.Children.Add(titleStack);

                spaceCard.Child = cardGrid;

                spaceCard.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                };

                spaceCard.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    ShowSpaceContextMenu(spaceCard, index);
                };

                spaceCard.MouseEnter += delegate
                {
                    if (_isDragging && _draggedWindow != null)
                    {
                        spaceCard.BorderBrush = _spaceDropBorderBrush;
                        spaceCard.BorderThickness = new Thickness(2.5);
                        spaceCard.Effect = _dropSpaceGlow;
                        AnimationHelper.AnimateOpacity(dropBadge, 1.0, 100);
                        AnimationHelper.AnimateScale(spaceScale, 1.07, 130);
                    }
                    else
                    {
                        spaceCard.BorderBrush = isActive ? _spaceActiveBorderBrush : _spaceHoverBorderBrush;
                        AnimationHelper.AnimateScale(spaceScale, 1.04, 130);
                        if (closeSpaceBtn != null)
                        {
                            closeSpaceBtn.IsHitTestVisible = true;
                            AnimationHelper.AnimateOpacity(closeSpaceBtn, 1.0, 110);
                        }
                    }
                };
                spaceCard.MouseLeave += delegate
                {
                    spaceCard.BorderBrush = defaultBorderBrush;
                    spaceCard.BorderThickness = new Thickness(defaultBorderThickness);
                    spaceCard.Effect = isActive ? _activeSpaceGlow : _cardShadow;
                    AnimationHelper.AnimateOpacity(dropBadge, 0.0, 100);
                    AnimationHelper.AnimateScale(spaceScale, 1.0, 130);
                    if (closeSpaceBtn != null)
                    {
                        closeSpaceBtn.IsHitTestVisible = false;
                        AnimationHelper.AnimateOpacity(closeSpaceBtn, 0.0, 110);
                    }
                };
                spaceCard.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    if (_isDragging && _draggedWindow != null)
                    {
                        IntPtr moveHwnd = _draggedWindow.Hwnd;
                        _isDragging = false;
                        _draggedWindow = null;
                        if (ShellController.Instance != null)
                        {
                            ShellController.Instance.MoveWindowToSpace(moveHwnd, index);
                        }
                        RefreshSpacesBar();
                        PopulateWindows(true);
                        return;
                    }
                    _isDragging = false;
                    _draggedWindow = null;
                    if (_currentSpaceIndex != index)
                    {
                        _currentSpaceIndex = index;
                        if (ShellController.Instance != null)
                        {
                            ShellController.Instance.SwitchToSpace(index);
                        }
                        RefreshSpacesBar();
                        PopulateWindows(true);
                    }
                    else
                    {
                        HideAnimated();
                    }
                };

                _spacesStack.Children.Add(spaceCard);
            }

            // "+" Button to add new Space (limit up to 16)
            if (spaces.Count < 16)
            {
                Border addBtn = new Border
                {
                    Width = 48,
                    Height = 92,
                    CornerRadius = new CornerRadius(12),
                    Background = _pillBgBrush,
                    BorderBrush = _pillBorderBrush,
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(6, 2, 6, 2),
                    Cursor = Cursors.Hand,
                    ToolTip = "Добавить рабочий стол (до 16)",
                    RenderTransformOrigin = new Point(0.5, 0.5)
                };
                ScaleTransform addScale = new ScaleTransform(1.0, 1.0);
                addBtn.RenderTransform = addScale;
                addBtn.Child = LiquidGlassTheme.CreateSfIcon("plus", 18, Brushes.White);

                addBtn.MouseEnter += delegate
                {
                    addBtn.Background = LiquidGlassTheme.CreateAccentGradientBrush();
                    addBtn.BorderBrush = _cardHoverBorderBrush;
                    AnimationHelper.AnimateScale(addScale, 1.05, 130);
                };
                addBtn.MouseLeave += delegate
                {
                    addBtn.Background = _pillBgBrush;
                    addBtn.BorderBrush = _pillBorderBrush;
                    AnimationHelper.AnimateScale(addScale, 1.0, 130);
                };
                addBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.CreateNewSpace();
                    }
                    RefreshSpacesBar();
                    PopulateWindows(true);
                };
                _spacesStack.Children.Add(addBtn);
            }
        }

        private void ShowSpaceContextMenu(FrameworkElement anchor, int spaceIdx)
        {
            if (_spaceMenuPopup != null && _spaceMenuPopup.IsOpen) _spaceMenuPopup.IsOpen = false;

            Popup popup = new Popup
            {
                AllowsTransparency = true,
                PlacementTarget = anchor,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                PopupAnimation = PopupAnimation.Fade
            };

            Border card = new Border
            {
                CornerRadius = new CornerRadius(13),
                Background = LiquidGlassTheme.CreateGlassBrush(230, 246),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                MinWidth = 228,
                Margin = new Thickness(6),
                Effect = _popupShadow
            };

            Grid cardGrid = new Grid();
            Border sheen = new Border
            {
                Height = 24,
                CornerRadius = new CornerRadius(12, 12, 0, 0),
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false
            };
            cardGrid.Children.Add(sheen);

            StackPanel sp = new StackPanel { Margin = new Thickness(6) };
            sp.Children.Add(CreateMenuRow("palette", "Сменить обои для этого стола...", false, delegate
            {
                OpenFileDialog ofd = new OpenFileDialog
                {
                    Title = "Выберите обои для Рабочего стола " + (spaceIdx + 1).ToString(CultureInfo.InvariantCulture),
                    Filter = "Изображения (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp"
                };
                if (ofd.ShowDialog() == true && ShellController.Instance != null)
                {
                    ShellController.Instance.SetSpaceWallpaper(spaceIdx, ofd.FileName);
                    RefreshSpacesBar();
                }
            }));

            if (ShellController.Instance != null &&
                ShellController.Instance.Config.Spaces != null &&
                ShellController.Instance.Config.Spaces.Count > 1)
            {
                sp.Children.Add(new Border { Height = 1, Background = _menuDividerBrush, Margin = new Thickness(4, 4, 4, 4) });
                sp.Children.Add(CreateMenuRow("trash", "Удалить этот рабочий стол", true, delegate
                {
                    ShellController.Instance.CloseSpace(spaceIdx);
                    RefreshSpacesBar();
                    PopulateWindows(false);
                }));
            }

            cardGrid.Children.Add(sp);
            card.Child = cardGrid;
            popup.Child = card;
            _spaceMenuPopup = popup;
            popup.IsOpen = true;
        }

        private Border CreateMenuRow(string sfIconName, string text, bool isDanger, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 6, 10, 6),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            UIElement icon = LiquidGlassTheme.CreateSfIcon(sfIconName, 13, Brushes.White);
            FrameworkElement iconFe = icon as FrameworkElement;
            if (iconFe != null) iconFe.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(icon);
            row.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 12,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            });
            b.Child = row;
            b.MouseEnter += delegate
            {
                b.Background = isDanger ? _closeRedBrush : LiquidGlassTheme.AccentBlueBrush;
            };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (_spaceMenuPopup != null) _spaceMenuPopup.IsOpen = false;
                if (onClick != null) onClick();
            };
            return b;
        }

        private void PopulateWindows(bool animateStagger = true)
        {
            _windowsHost.Children.Clear();
            List<OpenWindowEntry> allWins = ShellController.Instance != null
                ? ShellController.Instance.GetOpenApplicationWindows()
                : new List<OpenWindowEntry>();
            List<OpenWindowEntry> wins = new List<OpenWindowEntry>();
            for (int i = 0; i < allWins.Count; i++)
            {
                IntPtr h = allWins[i].Hwnd;
                if (_closingHwnds.Contains(h)) continue;

                int space = _currentSpaceIndex;
                if (ShellController.Instance != null)
                {
                    if (!ShellController.Instance.WindowSpaceMap.TryGetValue(h, out space))
                    {
                        int assigned = ShellController.Instance.GetAppSpaceAssignment(allWins[i].ProcessName);
                        int spaceCount = (ShellController.Instance.Config != null && ShellController.Instance.Config.Spaces != null)
                            ? ShellController.Instance.Config.Spaces.Count
                            : 1;
                        int curIdx = ShellController.Instance.Config != null ? ShellController.Instance.Config.CurrentSpaceIndex : 0;
                        space = (assigned >= 0 && assigned < spaceCount) ? assigned : curIdx;
                        ShellController.Instance.WindowSpaceMap[h] = space;
                    }
                }
                if (space == _currentSpaceIndex)
                {
                    wins.Add(allWins[i]);
                }
            }

            UpdateWindowsSubtitle(wins.Count);

            if (wins.Count == 0)
            {
                AddEmptySpaceCard();
                return;
            }

            List<UIElement> createdCards = new List<UIElement>();

            if (_groupByApp)
            {
                Dictionary<string, List<OpenWindowEntry>> groups = new Dictionary<string, List<OpenWindowEntry>>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < wins.Count; i++)
                {
                    OpenWindowEntry w = wins[i];
                    string key = !string.IsNullOrEmpty(w.AppTitle) ? w.AppTitle : w.ProcessName;
                    List<OpenWindowEntry> list;
                    if (!groups.TryGetValue(key, out list))
                    {
                        list = new List<OpenWindowEntry>();
                        groups[key] = list;
                    }
                    list.Add(w);
                }

                foreach (KeyValuePair<string, List<OpenWindowEntry>> pair in groups)
                {
                    StackPanel grpStack = new StackPanel { Margin = new Thickness(0, 8, 0, 14) };

                    StackPanel grpHeader = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 0, 0, 8) };
                    Image grpIcon = new Image
                    {
                        Width = 20,
                        Height = 20,
                        Source = pair.Value[0].Icon != null ? pair.Value[0].Icon : (ShellController.Instance != null ? ShellController.Instance.DefaultAppIcon : null),
                        Margin = new Thickness(0, 0, 8, 0)
                    };
                    RenderOptions.SetBitmapScalingMode(grpIcon, BitmapScalingMode.HighQuality);
                    grpHeader.Children.Add(grpIcon);

                    TextBlock grpTitleBlock = new TextBlock
                    {
                        Text = string.Format("{0} ({1})", pair.Key, pair.Value.Count),
                        FontSize = 14,
                        FontWeight = FontWeights.Bold,
                        Foreground = Brushes.White
                    };
                    grpHeader.Children.Add(grpTitleBlock);
                    grpStack.Children.Add(grpHeader);

                    WrapPanel grpWrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
                    for (int j = 0; j < pair.Value.Count; j++)
                    {
                        Border c = CreateWindowCard(pair.Value[j], grpWrap, grpStack, grpTitleBlock, pair.Key);
                        grpWrap.Children.Add(c);
                        createdCards.Add(c);
                    }
                    grpStack.Children.Add(grpWrap);
                    _windowsHost.Children.Add(grpStack);
                }
            }
            else
            {
                WrapPanel wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
                for (int i = 0; i < wins.Count; i++)
                {
                    Border c = CreateWindowCard(wins[i], wrap, null, null, null);
                    wrap.Children.Add(c);
                    createdCards.Add(c);
                }
                _windowsHost.Children.Add(wrap);
            }

            if (animateStagger && createdCards.Count > 0)
            {
                AnimationHelper.StaggerFadeSlideIn(createdCards, 18.0, 12.0, 220.0);
            }
        }

        private void UpdateWindowsSubtitle(int count)
        {
            // Frameless Mission Control keeps no cluttered header subtitle.
        }

        private void AddEmptySpaceCard()
        {
            Border emptyCard = new Border
            {
                Width = 480,
                CornerRadius = new CornerRadius(20),
                Background = LiquidGlassTheme.CreateGlassBrush(195, 222),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(24),
                Margin = new Thickness(0, 36, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Effect = _cardShadow
            };
            StackPanel emptyStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            UIElement emptyIcon = LiquidGlassTheme.CreateSfIcon("desktop", 28, _subtleTextBrush);
            FrameworkElement emptyIconFe = emptyIcon as FrameworkElement;
            if (emptyIconFe != null) emptyIconFe.Margin = new Thickness(0, 0, 0, 10);
            emptyStack.Children.Add(emptyIcon);
            emptyStack.Children.Add(new TextBlock
            {
                Text = string.Format("Рабочий стол {0} пуст.\r\nПеретащите сюда окна или запустите программы из Dock.", _currentSpaceIndex + 1),
                FontSize = 13.5,
                Foreground = Brushes.White,
                TextAlignment = TextAlignment.Center
            });
            emptyCard.Child = emptyStack;
            _windowsHost.Children.Add(emptyCard);
        }

        private int CountVisibleWindowCards()
        {
            int count = 0;
            for (int i = 0; i < _windowsHost.Children.Count; i++)
            {
                WrapPanel wp = _windowsHost.Children[i] as WrapPanel;
                if (wp != null)
                {
                    count += wp.Children.Count;
                    continue;
                }
                StackPanel grpStack = _windowsHost.Children[i] as StackPanel;
                if (grpStack != null && grpStack.Children.Count > 1)
                {
                    WrapPanel innerWrap = grpStack.Children[1] as WrapPanel;
                    if (innerWrap != null) count += innerWrap.Children.Count;
                }
            }
            return count;
        }

        private Border CreateWindowCard(
            OpenWindowEntry win,
            WrapPanel parentWrap,
            StackPanel parentGroupStack,
            TextBlock groupHeaderText,
            string groupKey)
        {
            // Frameless outer wrapper (transparent — holds thumbnail + overlapping icon + oval title pill)
            Border card = new Border
            {
                Width = 286,
                Margin = new Thickness(14, 12, 14, 14),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };

            ScaleTransform cardScale = new ScaleTransform(1.0, 1.0);
            TranslateTransform cardTranslate = new TranslateTransform(0.0, 0.0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(cardScale);
            tg.Children.Add(cardTranslate);
            card.RenderTransform = tg;

            StackPanel cardStack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            // Frameless Rounded Thumbnail Container
            Grid thumbContainer = new Grid
            {
                Width = 280,
                Height = 166
            };

            Border thumbFrame = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = _cardBodyBgBrush,
                BorderBrush = _spacesStripRimBrush,
                BorderThickness = new Thickness(1.0),
                Effect = _cardShadow
            };

            Grid thumbClipHost = new Grid();
            RectangleGeometry thumbClip = new RectangleGeometry(new Rect(0.0, 0.0, 278.0, 164.0), 11.0, 11.0);
            if (thumbClip.CanFreeze) thumbClip.Freeze();
            thumbClipHost.Clip = thumbClip;

            BitmapSource liveSnap = WindowThumbnailHelper.CaptureWindowSnapshot(win.Hwnd, 280, 166);
            if (liveSnap != null)
            {
                Image snapImg = new Image
                {
                    Source = liveSnap,
                    Stretch = Stretch.UniformToFill,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(snapImg, BitmapScalingMode.HighQuality);
                thumbClipHost.Children.Add(snapImg);
            }
            else
            {
                StackPanel fallbackStack = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(14)
                };
                fallbackStack.Children.Add(new TextBlock
                {
                    Text = win.WindowTitle,
                    FontSize = 12,
                    FontWeight = FontWeights.Medium,
                    Foreground = Brushes.White,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextAlignment = TextAlignment.Center
                });
                thumbClipHost.Children.Add(fallbackStack);
            }
            thumbFrame.Child = thumbClipHost;
            thumbContainer.Children.Add(thumbFrame);

            // Hover-revealed circular close button ("×") at top-right corner
            Border closeBtn = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = _closeRedBrush,
                BorderBrush = _closeRedRimBrush,
                BorderThickness = new Thickness(0.9),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, -6, -6, 0),
                Opacity = 0.0,
                IsHitTestVisible = false,
                ToolTip = "Закрыть окно",
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            ScaleTransform closeBtnScale = new ScaleTransform(1.0, 1.0);
            closeBtn.RenderTransform = closeBtnScale;
            closeBtn.Child = LiquidGlassTheme.CreateSfIcon("close", 10, Brushes.White);

            bool cardClosing = false;
            closeBtn.MouseEnter += delegate
            {
                closeBtn.Background = _closeRedHoverBrush;
                AnimationHelper.AnimateScale(closeBtnScale, 1.12, 100);
            };
            closeBtn.MouseLeave += delegate
            {
                closeBtn.Background = _closeRedBrush;
                AnimationHelper.AnimateScale(closeBtnScale, 1.0, 100);
            };
            closeBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
            };
            closeBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (cardClosing) return;
                cardClosing = true;

                _closingHwnds.Add(win.Hwnd);
                if (win.Hwnd != IntPtr.Zero && NativeMethods.IsWindow(win.Hwnd))
                {
                    NativeMethods.PostMessage(win.Hwnd, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
                }

                AnimationHelper.ScaleAndFadeOut(card, cardScale, 0.84, 150, delegate
                {
                    if (parentWrap != null)
                    {
                        parentWrap.Children.Remove(card);
                        if (parentGroupStack != null && groupHeaderText != null)
                        {
                            if (parentWrap.Children.Count == 0)
                            {
                                _windowsHost.Children.Remove(parentGroupStack);
                            }
                            else
                            {
                                groupHeaderText.Text = string.Format("{0} ({1})", groupKey, parentWrap.Children.Count);
                            }
                        }
                    }

                    int remaining = CountVisibleWindowCards();
                    UpdateWindowsSubtitle(remaining);
                    if (remaining == 0)
                    {
                        _windowsHost.Children.Clear();
                        AddEmptySpaceCard();
                    }
                    RefreshSpacesBar();
                });
            };
            thumbContainer.Children.Add(closeBtn);
            cardStack.Children.Add(thumbContainer);

            // 44x44 App Icon overlapping bottom-center edge of the thumbnail
            Image iconImg = new Image
            {
                Width = 44,
                Height = 44,
                Source = win.Icon != null ? win.Icon : (ShellController.Instance != null ? ShellController.Instance.DefaultAppIcon : null),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, -22, 0, 0),
                Effect = _cardShadow,
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(iconImg, BitmapScalingMode.HighQuality);
            cardStack.Children.Add(iconImg);

            // Compact translucent oval title capsule directly below icon
            Border titleCapsule = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = _titleCapsuleBrush,
                BorderBrush = _titleCapsuleRimBrush,
                BorderThickness = new Thickness(0.8),
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 5, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                MaxWidth = 264,
                IsHitTestVisible = false
            };
            titleCapsule.Child = new TextBlock
            {
                Text = !string.IsNullOrEmpty(win.AppTitle) ? win.AppTitle : win.WindowTitle,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            cardStack.Children.Add(titleCapsule);

            card.Child = cardStack;

            // Hover & Drag Target Styling
            card.MouseEnter += delegate
            {
                if (_isDragging && _draggedWindow != null && _draggedWindow != win)
                {
                    thumbFrame.BorderBrush = _spaceDropBorderBrush;
                    thumbFrame.BorderThickness = new Thickness(2.5);
                    thumbFrame.Effect = _dropSpaceGlow;
                    AnimationHelper.AnimateScale(cardScale, 1.04, 130);
                }
                else
                {
                    thumbFrame.BorderBrush = _spaceActiveBorderBrush;
                    thumbFrame.BorderThickness = new Thickness(2.5);
                    thumbFrame.Effect = _activeSpaceGlow;
                    AnimationHelper.AnimateScale(cardScale, 1.04, 140);
                    if (!cardClosing)
                    {
                        closeBtn.IsHitTestVisible = true;
                        AnimationHelper.AnimateOpacity(closeBtn, 1.0, 120);
                    }
                }
            };
            card.MouseLeave += delegate
            {
                thumbFrame.BorderBrush = _spacesStripRimBrush;
                thumbFrame.BorderThickness = new Thickness(1.0);
                thumbFrame.Effect = _cardShadow;
                AnimationHelper.AnimateScale(cardScale, 1.0, 140);
                closeBtn.IsHitTestVisible = false;
                AnimationHelper.AnimateOpacity(closeBtn, 0.0, 120);
            };

            // Drag detection: drag onto another card for Split View, or onto a Space card
            card.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (closeBtn.IsMouseOver || cardClosing)
                {
                    _draggedWindow = null;
                    _isDragging = false;
                    return;
                }
                _dragStartPoint = e.GetPosition(this);
                _draggedWindow = win;
                _isDragging = false;
            };

            card.PreviewMouseMove += delegate(object s, MouseEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed && _draggedWindow == win)
                {
                    Point cur = e.GetPosition(this);
                    if (Math.Abs(cur.X - _dragStartPoint.X) > 10 || Math.Abs(cur.Y - _dragStartPoint.Y) > 10)
                    {
                        _isDragging = true;
                    }
                }
            };

            card.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (cardClosing || closeBtn.IsMouseOver) return;

                if (_isDragging && _draggedWindow != null && _draggedWindow != win)
                {
                    IntPtr left = _draggedWindow.Hwnd;
                    IntPtr right = win.Hwnd;
                    _isDragging = false;
                    _draggedWindow = null;
                    Hide();
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.EnterSplitView(left, right, 0.5);
                    }
                    return;
                }

                bool wasClick = !_isDragging && _draggedWindow == win;
                _isDragging = false;
                _draggedWindow = null;

                if (wasClick)
                {
                    IntPtr targetHwnd = win.Hwnd;
                    HideAnimated(delegate
                    {
                        if (targetHwnd != IntPtr.Zero && NativeMethods.IsWindow(targetHwnd))
                        {
                            if (ShellController.Instance != null)
                            {
                                ShellController.Instance.RevealWindowForActivation(targetHwnd);
                            }
                            NativeMethods.ForceForegroundWindow(targetHwnd);
                        }
                    });
                }
            };

            return card;
        }
    }
}
