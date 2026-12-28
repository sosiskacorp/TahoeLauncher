using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MacOSTahoe
{
    public class StageManagerWindow : Window, IThemeRefreshable
    {
        // =====================================================================
        // FROZEN SHARED BRUSHES & EFFECTS (0-allocation reuse, C# 5.0)
        // =====================================================================
        private static readonly Brush _pillBgBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(44, 255, 255, 255));
        private static readonly Brush _pillBorderBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(68, 255, 255, 255));
        private static readonly Brush _headerTextBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(205, 240, 242, 252));
        private static readonly Brush _mutedTextBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(165, 232, 234, 245));
        private static readonly Brush _emptyCardBgBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(32, 255, 255, 255));
        private static readonly Brush _backCard1Bg = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(95, 24, 28, 42));
        private static readonly Brush _backCard1Rim = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(60, 255, 255, 255));
        private static readonly Brush _backCard2Bg = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(65, 18, 22, 34));
        private static readonly Brush _backCard2Rim = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(44, 255, 255, 255));
        private static readonly Brush _overlayBgBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(215, 14, 16, 26));
        private static readonly Brush _cardActionBgBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(132, 24, 28, 44));
        private static readonly Brush _cardActionRimBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(72, 255, 255, 255));
        private static readonly Brush _cardHoverBorderBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(230, 120, 192, 255));
        private static readonly Brush _tlRedBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(255, 95, 87));
        private static readonly Brush _tlYellowBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(254, 188, 46));
        private static readonly Brush _tlGreenBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(40, 200, 64));
        private static readonly Brush _dangerHoverBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(255, 69, 58));

        private static readonly DropShadowEffect _shelfShadow = LiquidGlassTheme.CreateSoftShadow(26.0, 6.0, 0.55);
        private static readonly DropShadowEffect _cardShadow = LiquidGlassTheme.CreateSoftShadow(14.0, 4.0, 0.48);

        // =====================================================================
        // INSTANCE FIELDS
        // =====================================================================
        private StackPanel _shelfStack;
        private Border _glassCard;
        private Border _topSheen;
        private TranslateTransform _translateTransform;
        private bool _isClosing = false;
        private bool _suppressVisibleAnim = false;
        private Border _desktopBtn;
        private ContentControl _desktopBtnIconHost;
        private TextBlock _desktopBtnText;
        private bool _lastDesktopRevealed = false;
        private string _lastRenderedSignature = "";
        private DispatcherTimer _pollTimer;
        private bool _isHovered = false;
        private bool _isCardDragging = false;
        private Point _dragStartPoint;
        private StageGroup _draggedGroup;
        private readonly Dictionary<IntPtr, DateTime> _closingHwnds = new Dictionary<IntPtr, DateTime>();

        private const double NORMAL_WIDTH = 144.0;
        private const double COLLAPSED_WIDTH = 10.0;

        public StageManagerWindow()
        {
            Title = "Постановщик (Stage Manager)";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            UpdateDimensions();
            BuildUI();

            Visibility = Visibility.Collapsed;

            SourceInitialized += delegate
            {
                NativeMethods.MakeToolWindow(this, false);
            };

            IsVisibleChanged += delegate(object s, DependencyPropertyChangedEventArgs e)
            {
                if ((bool)e.NewValue && ShellController.Instance != null && ShellController.Instance.IsFullscreenUiHidden)
                {
                    Visibility = Visibility.Collapsed;
                    _suppressVisibleAnim = false;
                    return;
                }
                if ((bool)e.NewValue && !_suppressVisibleAnim && !_isClosing && _glassCard != null && _translateTransform != null)
                {
                    bool collapsedAutoHide = ShellController.Instance != null &&
                                             ShellController.Instance.Config.StageManagerAutoHide &&
                                             !_isHovered;
                    if (collapsedAutoHide)
                    {
                        _glassCard.BeginAnimation(UIElement.OpacityProperty, null);
                        _glassCard.Opacity = 0.35;
                        _translateTransform.X = 0.0;
                    }
                    else
                    {
                        _glassCard.Opacity = 0.0;
                        AnimationHelper.SlideRightAndFadeIn(_glassCard, _translateTransform, -46.0, 210);
                    }
                }
                _suppressVisibleAnim = false;
            };

            Closing += delegate(object s, CancelEventArgs e)
            {
                if (ShellController.Instance != null && !ShellController.Instance.IsCleanShutdown)
                {
                    e.Cancel = true;
                    Hide();
                }
            };

            Closed += delegate
            {
                StopPoll();
            };

            MouseEnter += delegate
            {
                _isHovered = true;
                if (ShellController.Instance != null && ShellController.Instance.Config.StageManagerAutoHide)
                {
                    SetAutoHideExpanded(true);
                }
            };

            MouseLeave += delegate
            {
                _isHovered = false;
                if (ShellController.Instance != null && ShellController.Instance.Config.StageManagerAutoHide && !_isCardDragging)
                {
                    SetAutoHideExpanded(false);
                }
            };

            _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            _pollTimer.Tick += OnPollTick;
            if (ShellController.Instance != null && ShellController.Instance.Config.EnableStageManager)
            {
                _pollTimer.Start();
            }
        }

        private void SetAutoHideExpanded(bool expanded)
        {
            if (_glassCard == null || _translateTransform == null) return;
            if (expanded && ShellController.Instance != null && ShellController.Instance.IsFullscreenUiHidden) return;
            if (expanded)
            {
                if (Width != NORMAL_WIDTH)
                {
                    Width = NORMAL_WIDTH;
                    DoubleAnimation slideIn = new DoubleAnimation
                    {
                        From = -26.0,
                        To = 0.0,
                        Duration = TimeSpan.FromMilliseconds(170),
                        EasingFunction = AnimationHelper.DefaultEaseOut
                    };
                    _translateTransform.BeginAnimation(TranslateTransform.XProperty, slideIn);
                }
                AnimationHelper.AnimateOpacity(_glassCard, 1.0, 150);
            }
            else
            {
                if (Width != COLLAPSED_WIDTH)
                {
                    Width = COLLAPSED_WIDTH;
                }
                AnimationHelper.AnimateOpacity(_glassCard, 0.35, 160);
            }
        }

        public void ShowAnimated()
        {
            if (ShellController.Instance != null && ShellController.Instance.IsFullscreenUiHidden)
            {
                if (IsVisible) Hide();
                return;
            }
            _isClosing = false;
            UpdateDimensions();
            _suppressVisibleAnim = true;
            _glassCard.Opacity = 0.0;
            Show();
            AnimationHelper.SlideRightAndFadeIn(_glassCard, _translateTransform, -70.0, 220);
        }

        public void HideAnimated(Action onCompleted = null)
        {
            if (_isClosing || !IsVisible) return;
            _isClosing = true;
            AnimationHelper.SlideLeftAndFadeOut(_glassCard, _translateTransform, -70.0, 180, delegate
            {
                Hide();
                _glassCard.BeginAnimation(UIElement.OpacityProperty, null);
                _glassCard.Opacity = 1.0;
                _translateTransform.BeginAnimation(TranslateTransform.XProperty, null);
                _translateTransform.X = 0.0;
                _isClosing = false;
                if (onCompleted != null) onCompleted();
            });
        }

        public void StartPoll()
        {
            if (_pollTimer == null)
            {
                _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
                _pollTimer.Tick += OnPollTick;
            }
            if (!_pollTimer.IsEnabled) _pollTimer.Start();
        }

        public void StopPoll()
        {
            if (_pollTimer != null && _pollTimer.IsEnabled) _pollTimer.Stop();
            _lastRenderedSignature = "";
        }

        public void UpdateDimensionsForScreen()
        {
            UpdateDimensions();
        }

        public void UpdateDimensions()
        {
            double topH = (ShellController.Instance != null && ShellController.Instance.Config.ShowTopBar) ? 34.0 : 8.0;
            double dockH = (ShellController.Instance != null && ShellController.Instance.Config.ShowDock && !ShellController.Instance.Config.DockAutoHide) ? 78.0 : 12.0;

            Left = 6;
            Top = topH;
            Height = Math.Max(260, SystemParameters.PrimaryScreenHeight - topH - dockH);
            Width = (ShellController.Instance != null && ShellController.Instance.Config.StageManagerAutoHide) ? COLLAPSED_WIDTH : NORMAL_WIDTH;
        }

        public void ApplyAutoHideSetting()
        {
            UpdateDimensions();
            if (ShellController.Instance != null && ShellController.Instance.Config.StageManagerAutoHide)
            {
                SetAutoHideExpanded(_isHovered);
            }
            else
            {
                Width = NORMAL_WIDTH;
                if (_glassCard != null) AnimationHelper.AnimateOpacity(_glassCard, 1.0, 140);
            }
        }

        private void BuildUI()
        {
            _glassCard = new Border
            {
                CornerRadius = new CornerRadius(20),
                Background = LiquidGlassTheme.CreateGlassBrush(180, 222),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Effect = _shelfShadow
            };

            Grid shellGrid = new Grid();

            // Specular inner top highlight rim
            _topSheen = new Border
            {
                Height = 36,
                CornerRadius = new CornerRadius(19, 19, 0, 0),
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false
            };
            shellGrid.Children.Add(_topSheen);

            Grid rootGrid = new Grid { Margin = new Thickness(6, 10, 6, 10) };
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // 1. Header: Frosted Pill Badge with SF Icon
            Border headerBadge = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = _pillBgBrush,
                BorderBrush = _pillBorderBrush,
                BorderThickness = new Thickness(0.8),
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(2, 0, 2, 8),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            StackPanel headerRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            UIElement stageIcon = LiquidGlassTheme.CreateSfIcon("stage", 11, _headerTextBrush);
            FrameworkElement stageIconFe = stageIcon as FrameworkElement;
            if (stageIconFe != null) stageIconFe.Margin = new Thickness(0, 0, 5, 0);
            headerRow.Children.Add(stageIcon);
            headerRow.Children.Add(new TextBlock
            {
                Text = "ПОСТАНОВЩИК",
                FontSize = 9.2,
                FontWeight = FontWeights.Bold,
                Foreground = _headerTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            headerBadge.Child = headerRow;
            Grid.SetRow(headerBadge, 0);
            rootGrid.Children.Add(headerBadge);

            // 2. Middle: Scrollable Stack of Stage Groups
            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalAlignment = VerticalAlignment.Center
            };
            _shelfStack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            sv.Content = _shelfStack;
            Grid.SetRow(sv, 1);
            rootGrid.Children.Add(sv);

            // 3. Footer: Desktop Access Pill Button
            _desktopBtn = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = _pillBgBrush,
                BorderBrush = _pillBorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 6, 7, 6),
                Margin = new Thickness(3, 8, 3, 0),
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            ScaleTransform deskScale = new ScaleTransform(1.0, 1.0);
            _desktopBtn.RenderTransform = deskScale;

            StackPanel desktopRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _desktopBtnIconHost = new ContentControl
            {
                Content = LiquidGlassTheme.CreateSfIcon("desktop", 12, Brushes.White),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0),
                IsHitTestVisible = false
            };
            desktopRow.Children.Add(_desktopBtnIconHost);

            _desktopBtnText = new TextBlock
            {
                Text = "Рабочий стол",
                FontSize = 10.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };
            desktopRow.Children.Add(_desktopBtnText);
            _desktopBtn.Child = desktopRow;

            _desktopBtn.MouseEnter += delegate
            {
                _desktopBtn.Background = LiquidGlassTheme.CreateAccentGradientBrush();
                _desktopBtn.BorderBrush = _cardHoverBorderBrush;
                AnimationHelper.AnimateScale(deskScale, 1.03, 120);
            };
            _desktopBtn.MouseLeave += delegate
            {
                UpdateDesktopBtnState(true);
                AnimationHelper.AnimateScale(deskScale, 1.0, 120);
            };
            _desktopBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.HideActiveStageToDesktop();
                }
                UpdateDesktopBtnState(true);
            };
            Grid.SetRow(_desktopBtn, 2);
            rootGrid.Children.Add(_desktopBtn);

            shellGrid.Children.Add(rootGrid);
            _glassCard.Child = shellGrid;
            _translateTransform = new TranslateTransform(0, 0);
            _glassCard.RenderTransform = _translateTransform;
            Content = _glassCard;
        }

        private void UpdateDesktopBtnState(bool forceUpdate = false)
        {
            if (_desktopBtn == null) return;
            bool revealed = ShellController.Instance != null && ShellController.Instance.IsStageDesktopRevealed;
            if (!forceUpdate && revealed == _lastDesktopRevealed) return;
            _lastDesktopRevealed = revealed;

            if (revealed)
            {
                _desktopBtn.Background = LiquidGlassTheme.CreateAccentGradientBrush();
                _desktopBtn.BorderBrush = _cardHoverBorderBrush;
                if (_desktopBtnIconHost != null) _desktopBtnIconHost.Content = LiquidGlassTheme.CreateSfIcon("refresh", 12, Brushes.White);
                _desktopBtnText.Text = "Вернуть сцену";
            }
            else
            {
                _desktopBtn.Background = _pillBgBrush;
                _desktopBtn.BorderBrush = _pillBorderBrush;
                if (_desktopBtnIconHost != null) _desktopBtnIconHost.Content = LiquidGlassTheme.CreateSfIcon("desktop", 12, Brushes.White);
                _desktopBtnText.Text = "Рабочий стол";
            }
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            if (ShellController.Instance == null || !ShellController.Instance.Config.EnableStageManager)
            {
                StopPoll();
                if (IsVisible) Hide();
                return;
            }

            if (ShellController.Instance.IsFullscreenUiHidden)
            {
                if (Visibility != Visibility.Collapsed) Visibility = Visibility.Collapsed;
                return;
            }

            // Auto-hide when active foreground window on primary monitor is Maximized / Fullscreen
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg != IntPtr.Zero && NativeMethods.IsWindow(fg) && !NativeMethods.IsDesktopWindow(fg))
            {
                uint fgPid;
                NativeMethods.GetWindowThreadProcessId(fg, out fgPid);
                if (ShellController.Instance != null && fgPid != ShellController.Instance.SelfPid &&
                    !ShellController.IsShellOverlayProcess(fgPid))
                {
                    bool isMaximized = NativeMethods.IsOnPrimaryMonitor(fg) &&
                                       (NativeMethods.IsZoomed(fg) || NativeMethods.CoversWholeMonitor(fg));
                    if (isMaximized)
                    {
                        if (Visibility != Visibility.Collapsed) Visibility = Visibility.Collapsed;
                        return;
                    }
                    else
                    {
                        if (Visibility != Visibility.Visible) Visibility = Visibility.Visible;
                    }
                }
            }
            else if (fg != IntPtr.Zero && NativeMethods.IsDesktopWindow(fg))
            {
                if (Visibility != Visibility.Visible) Visibility = Visibility.Visible;
            }

            // Mouse proximity trigger for AutoHide (DPI-scaled primary monitor coordinates)
            if (ShellController.Instance.Config.StageManagerAutoHide)
            {
                NativeMethods.POINT pt;
                if (NativeMethods.GetCursorPos(out pt))
                {
                    NativeMethods.RECT mon = NativeMethods.GetPrimaryMonitorRect();
                    double dpiX = NativeMethods.GetDpiScale(this);
                    double relX = (pt.X - mon.Left) / dpiX;
                    if (relX <= 14.0 && !_isHovered)
                    {
                        SetAutoHideExpanded(true);
                    }
                    else if (relX > 160.0 && !_isHovered && !_isCardDragging && Width > COLLAPSED_WIDTH)
                    {
                        SetAutoHideExpanded(false);
                    }
                }
            }

            RefreshShelf();
        }

        public void ApplyThemeVisuals()
        {
            if (_glassCard != null)
            {
                _glassCard.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            }
            if (_topSheen != null)
            {
                _topSheen.Background = LiquidGlassTheme.CreateTopSheenBrush();
            }
            _lastRenderedSignature = "";
            UpdateDesktopBtnState(true);
            if (IsVisible && ShellController.Instance != null &&
                ShellController.Instance.Config.EnableStageManager &&
                !ShellController.Instance.IsFullscreenUiHidden)
            {
                RefreshShelf();
            }
        }

        private bool IsGroupFullyClosing(StageGroup g)
        {
            if (g == null || g.Windows == null || g.Windows.Count == 0) return false;
            if (_closingHwnds.Count == 0) return false;
            for (int i = 0; i < g.Windows.Count; i++)
            {
                if (!_closingHwnds.ContainsKey(g.Windows[i].Hwnd)) return false;
            }
            return true;
        }

        private void PruneClosingHwnds()
        {
            if (_closingHwnds.Count == 0) return;
            DateTime now = DateTime.UtcNow;
            List<IntPtr> expired = null;
            foreach (KeyValuePair<IntPtr, DateTime> kv in _closingHwnds)
            {
                if ((now - kv.Value).TotalSeconds > 2.5 || !NativeMethods.IsWindow(kv.Key))
                {
                    if (expired == null) expired = new List<IntPtr>();
                    expired.Add(kv.Key);
                }
            }
            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++) _closingHwnds.Remove(expired[i]);
            }
        }

        public void RefreshShelf()
        {
            if (ShellController.Instance == null || !ShellController.Instance.Config.EnableStageManager || ShellController.Instance.IsFullscreenUiHidden)
            {
                if (IsVisible) Hide();
                return;
            }

            if (!IsVisible)
            {
                UpdateDimensions();
                Show();
            }

            PruneClosingHwnds();
            List<StageGroup> allGroups = ShellController.Instance.RefreshStageGroups();
            StageGroup activeGroup = ShellController.Instance.ActiveStageGroup;

            // Performance: Compute signature of visible shelf cards to avoid rebuilding DOM every 800ms
            StringBuilder sig = new StringBuilder();
            sig.Append(ShellController.Instance.IsStageDesktopRevealed ? "D1" : "D0");
            sig.Append("|");
            sig.Append(activeGroup != null ? activeGroup.Id : "none");
            sig.Append("|");
            int sigCount = 0;
            for (int i = 0; i < allGroups.Count && sigCount < 6; i++)
            {
                StageGroup g = allGroups[i];
                if (g == activeGroup && !ShellController.Instance.IsStageDesktopRevealed) continue;
                if (IsGroupFullyClosing(g)) continue;
                sig.Append(g.Id).Append(":").Append(g.Windows.Count).Append(";");
                sigCount++;
            }
            string currentSig = sig.ToString();

            if (currentSig == _lastRenderedSignature && _shelfStack.Children.Count > 0)
            {
                UpdateDesktopBtnState();
                return;
            }
            _lastRenderedSignature = currentSig;

            _shelfStack.Children.Clear();
            UpdateDesktopBtnState(true);

            List<UIElement> renderedCards = new List<UIElement>();
            int renderedCount = 0;
            for (int i = 0; i < allGroups.Count; i++)
            {
                StageGroup g = allGroups[i];
                if (g == activeGroup && !ShellController.Instance.IsStageDesktopRevealed) continue;
                if (IsGroupFullyClosing(g)) continue;

                Border card = CreateStageCard(g);
                _shelfStack.Children.Add(card);
                renderedCards.Add(card);
                renderedCount++;
                if (renderedCount >= 6) break;
            }

            if (renderedCount == 0)
            {
                Border emptyCard = new Border
                {
                    CornerRadius = new CornerRadius(13),
                    Background = _emptyCardBgBrush,
                    BorderBrush = _pillBorderBrush,
                    BorderThickness = new Thickness(0.8),
                    Padding = new Thickness(8, 16, 8, 16),
                    Margin = new Thickness(4),
                    Width = 124
                };
                StackPanel emptyStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                UIElement emptyIcon = LiquidGlassTheme.CreateSfIcon("windows", 18, _mutedTextBrush);
                FrameworkElement emptyIconFe = emptyIcon as FrameworkElement;
                if (emptyIconFe != null) emptyIconFe.Margin = new Thickness(0, 0, 0, 6);
                emptyStack.Children.Add(emptyIcon);
                emptyStack.Children.Add(new TextBlock
                {
                    Text = "Нет фоновых\nокон",
                    FontSize = 10.5,
                    Foreground = _mutedTextBrush,
                    TextAlignment = TextAlignment.Center
                });
                emptyCard.Child = emptyStack;
                _shelfStack.Children.Add(emptyCard);
            }
            else
            {
                AnimationHelper.StaggerFadeSlideIn(renderedCards, 20.0, 8.0, 180.0);
            }
        }

        private Border CreateStageCard(StageGroup group)
        {
            Grid containerGrid = new Grid
            {
                Width = 128,
                Height = 86,
                Margin = new Thickness(0, 5, 0, 5),
                Cursor = Cursors.Hand,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            ScaleTransform hoverScale = new ScaleTransform(1.0, 1.0);
            TranslateTransform hoverLift = new TranslateTransform(0.0, 0.0);
            TransformGroup hoverTg = new TransformGroup();
            hoverTg.Children.Add(hoverScale);
            hoverTg.Children.Add(hoverLift);
            containerGrid.RenderTransform = hoverTg;

            int windowCount = group.Windows.Count;

            // 1. 3D Stack offset deck cards for multi-window groups
            if (windowCount > 2)
            {
                Border backCard2 = new Border
                {
                    Width = 118,
                    Height = 76,
                    CornerRadius = new CornerRadius(12),
                    Background = _backCard2Bg,
                    BorderBrush = _backCard2Rim,
                    BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 8),
                    Opacity = 0.58
                };
                containerGrid.Children.Add(backCard2);
            }
            if (windowCount > 1)
            {
                Border backCard1 = new Border
                {
                    Width = 122,
                    Height = 80,
                    CornerRadius = new CornerRadius(13),
                    Background = _backCard1Bg,
                    BorderBrush = _backCard1Rim,
                    BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(4, 0, 0, 4),
                    Opacity = 0.80
                };
                containerGrid.Children.Add(backCard1);
            }

            // 2. Front Main Card
            Border frontCard = new Border
            {
                Width = 126,
                Height = 84,
                CornerRadius = new CornerRadius(15),
                Background = LiquidGlassTheme.CreateGlassBrush(188, 228),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Effect = _cardShadow
            };

            Grid frontOuterGrid = new Grid();
            Border cardSheen = new Border
            {
                Height = 20,
                CornerRadius = new CornerRadius(14, 14, 0, 0),
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false
            };
            frontOuterGrid.Children.Add(cardSheen);

            Grid cardLayout = new Grid { Margin = new Thickness(7) };
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            cardLayout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Window Header (Traffic Lights + Window Count Pill)
            Grid topRow = new Grid();
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel trafficLights = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            trafficLights.Children.Add(new Ellipse { Width = 5, Height = 5, Fill = _tlRedBrush, Margin = new Thickness(0, 0, 3, 0) });
            trafficLights.Children.Add(new Ellipse { Width = 5, Height = 5, Fill = _tlYellowBrush, Margin = new Thickness(0, 0, 3, 0) });
            trafficLights.Children.Add(new Ellipse { Width = 5, Height = 5, Fill = _tlGreenBrush });
            Grid.SetColumn(trafficLights, 0);
            topRow.Children.Add(trafficLights);

            if (windowCount > 1)
            {
                Border badge = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Background = LiquidGlassTheme.CreateAccentGradientBrush(),
                    Padding = new Thickness(5, 1, 5, 1),
                    VerticalAlignment = VerticalAlignment.Center
                };
                StackPanel badgeRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                UIElement badgeIcon = LiquidGlassTheme.CreateSfIcon("windows", 8, Brushes.White);
                FrameworkElement badgeIconFe = badgeIcon as FrameworkElement;
                if (badgeIconFe != null) badgeIconFe.Margin = new Thickness(0, 0, 3, 0);
                badgeRow.Children.Add(badgeIcon);
                badgeRow.Children.Add(new TextBlock
                {
                    Text = windowCount.ToString(),
                    FontSize = 9,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center
                });
                badge.Child = badgeRow;
                Grid.SetColumn(badge, 2);
                topRow.Children.Add(badge);
            }
            Grid.SetRow(topRow, 0);
            cardLayout.Children.Add(topRow);

            // Center: Live window snapshot with small app-icon badge (fallback: centered app icon)
            ImageSource appIconSrc = group.Icon != null ? group.Icon : (ShellController.Instance != null ? ShellController.Instance.DefaultAppIcon : null);
            BitmapSource stageSnap = (group.Windows != null && group.Windows.Count > 0)
                ? WindowThumbnailHelper.CaptureWindowSnapshot(group.Windows[0].Hwnd, 118, 50)
                : null;
            if (stageSnap != null)
            {
                Grid snapCell = new Grid { Margin = new Thickness(0, 1, 0, 1) };
                Border snapFrame = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    ClipToBounds = true,
                    Background = Brushes.Black,
                    Child = new Image
                    {
                        Source = stageSnap,
                        Stretch = Stretch.UniformToFill
                    }
                };
                RenderOptions.SetBitmapScalingMode(snapFrame, BitmapScalingMode.HighQuality);
                snapCell.Children.Add(snapFrame);
                if (appIconSrc != null)
                {
                    Image miniBadge = new Image
                    {
                        Width = 18,
                        Height = 18,
                        Source = appIconSrc,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(0, 0, 2, 2),
                        Effect = _cardShadow
                    };
                    RenderOptions.SetBitmapScalingMode(miniBadge, BitmapScalingMode.HighQuality);
                    snapCell.Children.Add(miniBadge);
                }
                Grid.SetRow(snapCell, 1);
                cardLayout.Children.Add(snapCell);
            }
            else
            {
                Image iconImg = new Image
                {
                    Width = 34,
                    Height = 34,
                    Source = appIconSrc,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(iconImg, BitmapScalingMode.HighQuality);
                Grid.SetRow(iconImg, 1);
                cardLayout.Children.Add(iconImg);
            }

            // Bottom: Title
            TextBlock titleTxt = new TextBlock
            {
                Text = group.Title,
                FontSize = 10.5,
                FontWeight = FontWeights.Medium,
                Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            };
            Grid.SetRow(titleTxt, 2);
            cardLayout.Children.Add(titleTxt);

            // Hover Action Overlay
            Border hoverOverlay = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = _overlayBgBrush,
                Visibility = Visibility.Collapsed,
                Opacity = 0.0,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            StackPanel overlayStack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            Border addBtn = CreateCardActionPill("plus", "В сцену", false, delegate
            {
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.AddGroupToActiveStage(group);
                }
            });
            overlayStack.Children.Add(addBtn);

            Border splitBtn = CreateCardActionPill("spaces", "Split View", false, delegate
            {
                if (ShellController.Instance != null &&
                    group.Windows.Count > 0 &&
                    ShellController.Instance.ActiveStageGroup != null &&
                    ShellController.Instance.ActiveStageGroup.Windows.Count > 0)
                {
                    ShellController.Instance.EnterSplitView(
                        ShellController.Instance.ActiveStageGroup.Windows[0].Hwnd,
                        group.Windows[0].Hwnd,
                        0.5);
                }
            });
            splitBtn.Margin = new Thickness(0, 3, 0, 3);
            overlayStack.Children.Add(splitBtn);

            Border closeBtn = CreateCardActionPill("close", "Закрыть", true, delegate
            {
                DateTime now = DateTime.UtcNow;
                for (int i = 0; i < group.Windows.Count; i++)
                {
                    IntPtr wh = group.Windows[i].Hwnd;
                    _closingHwnds[wh] = now;
                    if (wh != IntPtr.Zero && NativeMethods.IsWindow(wh))
                    {
                        NativeMethods.PostMessage(wh, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
                    }
                }
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.CurrentStageGroups.Remove(group);
                }
                _lastRenderedSignature = "";
                RefreshShelf();
            });
            overlayStack.Children.Add(closeBtn);

            hoverOverlay.Child = overlayStack;

            frontOuterGrid.Children.Add(cardLayout);
            frontOuterGrid.Children.Add(hoverOverlay);
            frontCard.Child = frontOuterGrid;

            containerGrid.Children.Add(frontCard);

            Border wrapper = new Border
            {
                Child = containerGrid,
                Margin = new Thickness(0, 2, 0, 2)
            };

            // Hover Scale + Lift Animation
            wrapper.MouseEnter += delegate
            {
                frontCard.BorderBrush = _cardHoverBorderBrush;
                hoverOverlay.Visibility = Visibility.Visible;
                AnimationHelper.AnimateOpacity(hoverOverlay, 1.0, 120);
                AnimationHelper.AnimateScale(hoverScale, 1.045, 140);
                DoubleAnimation liftUp = new DoubleAnimation
                {
                    To = -2.5,
                    Duration = TimeSpan.FromMilliseconds(140),
                    EasingFunction = AnimationHelper.DefaultEaseOut
                };
                hoverLift.BeginAnimation(TranslateTransform.YProperty, liftUp);
            };
            wrapper.MouseLeave += delegate
            {
                frontCard.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
                hoverOverlay.Visibility = Visibility.Collapsed;
                hoverOverlay.Opacity = 0.0;
                AnimationHelper.AnimateScale(hoverScale, 1.0, 140);
                DoubleAnimation liftDown = new DoubleAnimation
                {
                    To = 0.0,
                    Duration = TimeSpan.FromMilliseconds(140),
                    EasingFunction = AnimationHelper.DefaultEaseOut
                };
                hoverLift.BeginAnimation(TranslateTransform.YProperty, liftDown);
            };

            // Drag and Drop: dragging card right pulls it into current stage; click switches stage
            wrapper.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _dragStartPoint = e.GetPosition(this);
                _draggedGroup = group;
                _isCardDragging = false;
                wrapper.CaptureMouse();
            };

            wrapper.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed && _draggedGroup == group)
                {
                    Point cur = e.GetPosition(this);
                    if (!_isCardDragging && (Math.Abs(cur.X - _dragStartPoint.X) > 12 || Math.Abs(cur.Y - _dragStartPoint.Y) > 12))
                    {
                        _isCardDragging = true;
                    }
                    if (_isCardDragging)
                    {
                        NativeMethods.POINT screenPt;
                        if (NativeMethods.GetCursorPos(out screenPt))
                        {
                            NativeMethods.RECT mon = NativeMethods.GetPrimaryMonitorRect();
                            double dpiX = NativeMethods.GetDpiScale(this);
                            if ((screenPt.X - mon.Left) / dpiX > 165.0)
                            {
                                _isCardDragging = false;
                                _draggedGroup = null;
                                if (wrapper.IsMouseCaptured) wrapper.ReleaseMouseCapture();
                                if (ShellController.Instance != null)
                                {
                                    ShellController.Instance.AddGroupToActiveStage(group);
                                }
                            }
                        }
                    }
                }
            };

            wrapper.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (wrapper.IsMouseCaptured) wrapper.ReleaseMouseCapture();

                bool handledDrop = false;
                if (_isCardDragging && _draggedGroup == group)
                {
                    NativeMethods.POINT screenPt;
                    if (NativeMethods.GetCursorPos(out screenPt))
                    {
                        NativeMethods.RECT mon = NativeMethods.GetPrimaryMonitorRect();
                        double dpiX = NativeMethods.GetDpiScale(this);
                        if ((screenPt.X - mon.Left) / dpiX > 150.0)
                        {
                            handledDrop = true;
                            if (ShellController.Instance != null)
                            {
                                ShellController.Instance.AddGroupToActiveStage(group);
                            }
                        }
                    }
                }

                bool wasClick = !_isCardDragging && !handledDrop && _draggedGroup == group;
                _isCardDragging = false;
                _draggedGroup = null;

                if (wasClick && ShellController.Instance != null)
                {
                    ShellController.Instance.SwitchToStageGroup(group);
                }
            };

            return wrapper;
        }

        private Border CreateCardActionPill(string sfIconName, string text, bool isDanger, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = _cardActionBgBrush,
                BorderBrush = _cardActionRimBrush,
                BorderThickness = new Thickness(0.9),
                Padding = new Thickness(7, 2.5, 7, 2.5),
                MinWidth = 92,
                Cursor = Cursors.Hand
            };
            StackPanel row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement icon = LiquidGlassTheme.CreateSfIcon(sfIconName, 9.5, Brushes.White);
            FrameworkElement iconFe = icon as FrameworkElement;
            if (iconFe != null) iconFe.Margin = new Thickness(0, 0, 4, 0);
            row.Children.Add(icon);
            row.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            });
            b.Child = row;
            b.MouseEnter += delegate
            {
                b.Background = isDanger ? _dangerHoverBrush : LiquidGlassTheme.AccentBlueBrush;
            };
            b.MouseLeave += delegate { b.Background = _cardActionBgBrush; };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return b;
        }
    }
}
