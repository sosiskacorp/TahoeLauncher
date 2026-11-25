using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace MacOSTahoe
{
    public class SplitViewDividerWindow : Window
    {
        // =====================================================================
        // FROZEN SHARED BRUSHES & EFFECTS (0-allocation reuse, C# 5.0)
        // =====================================================================
        private static readonly Brush _trackBorderNormal = FreezeBrush(new SolidColorBrush(Color.FromArgb(62, 255, 255, 255)));
        private static readonly Brush _trackBorderHover = FreezeBrush(new SolidColorBrush(Color.FromArgb(148, 255, 255, 255)));
        private static readonly Brush _pillNormalBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(205, 255, 255, 255)));
        private static readonly Brush _pillHoverBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(255, 255, 255, 255)));
        private static readonly Brush _menuDividerBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(42, 255, 255, 255)));
        private static readonly Brush _dangerBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(255, 69, 58)));

        private static readonly DropShadowEffect _pillNormalEffect = LiquidGlassTheme.CreateSoftShadow(8.0, 0.0, 0.45);
        private static readonly DropShadowEffect _pillGlowEffect = CreateFrozenGlow(Color.FromRgb(255, 255, 255), 12.0, 0.88);
        private static readonly DropShadowEffect _pillDragGlowEffect = CreateFrozenGlow(Color.FromRgb(10, 132, 255), 14.0, 0.92);
        private static readonly DropShadowEffect _popupShadow = LiquidGlassTheme.CreateSoftShadow(20.0, 6.0, 0.55);

        private static Brush FreezeBrush(Brush b)
        {
            if (b != null && b.CanFreeze) b.Freeze();
            return b;
        }

        private static DropShadowEffect CreateFrozenGlow(Color color, double blur, double opacity)
        {
            DropShadowEffect e = new DropShadowEffect
            {
                BlurRadius = blur,
                ShadowDepth = 0.0,
                Opacity = opacity,
                Color = color
            };
            if (e.CanFreeze) e.Freeze();
            return e;
        }

        // =====================================================================
        // INSTANCE FIELDS
        // =====================================================================
        public IntPtr LeftHwnd { get; set; }
        public IntPtr RightHwnd { get; set; }
        public double SplitRatio { get; set; }

        private Border _trackBorder;
        private Border _topSheen;
        private Border _grabPill;
        private ScaleTransform _pillScale;
        private bool _isDragging = false;
        private Point _dragStartPoint;
        private double _startRatio;
        private double _lastCursorRatio = 0.5;
        private List<IntPtr> _isolatedMinWindows = new List<IntPtr>();
        private Popup _menuPopup;
        private DispatcherTimerCompat _aliveWatchdog;

        public SplitViewDividerWindow()
        {
            Title = "SplitViewDivider";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Background = Brushes.Transparent;
            Cursor = Cursors.SizeWE;
            SplitRatio = 0.5;

            Width = 14;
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
                    ShellController.Instance.ExitSplitView();
                }
            };

            Closed += delegate
            {
                if (_aliveWatchdog != null) _aliveWatchdog.Stop();
            };

            MouseEnter += delegate
            {
                SetHoverVisual(true, _isDragging);
            };

            MouseLeave += delegate
            {
                if (!_isDragging)
                {
                    SetHoverVisual(false, false);
                }
            };

            MouseLeftButtonDown += OnMouseDown;
            MouseLeftButtonUp += OnMouseUp;
            MouseMove += OnMouseMove;
            MouseDoubleClick += OnMouseDoubleClick;
            MouseRightButtonUp += OnMouseRightButtonUp;

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.ExitSplitView();
                    }
                    else
                    {
                        StopSplitView();
                    }
                }
            };
        }

        // Light wrapper matching DispatcherTimer without ambiguity
        private sealed class DispatcherTimerCompat
        {
            private readonly System.Windows.Threading.DispatcherTimer _timer;

            public DispatcherTimerCompat(int intervalMs, EventHandler onTick)
            {
                _timer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(intervalMs)
                };
                _timer.Tick += onTick;
            }

            public void Start()
            {
                _timer.Start();
            }

            public void Stop()
            {
                _timer.Stop();
            }
        }

        private void BuildUI()
        {
            _trackBorder = new Border
            {
                CornerRadius = new CornerRadius(5),
                Background = LiquidGlassTheme.CreateGlassBrush(145, 185),
                BorderBrush = _trackBorderNormal,
                BorderThickness = new Thickness(1, 0, 1, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };

            Grid trackGrid = new Grid();
            _topSheen = new Border
            {
                Height = 60,
                CornerRadius = new CornerRadius(4, 4, 0, 0),
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false
            };
            trackGrid.Children.Add(_topSheen);

            _grabPill = new Border
            {
                Width = 4,
                Height = 48,
                CornerRadius = new CornerRadius(2),
                Background = _pillNormalBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Effect = _pillNormalEffect,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            _pillScale = new ScaleTransform(1.0, 1.0);
            _grabPill.RenderTransform = _pillScale;

            trackGrid.Children.Add(_grabPill);
            _trackBorder.Child = trackGrid;
            Content = _trackBorder;
        }

        public void ApplyThemeVisuals()
        {
            if (_topSheen != null)
            {
                _topSheen.Background = LiquidGlassTheme.CreateTopSheenBrush();
            }
            SetHoverVisual(IsMouseOver, _isDragging);
        }

        private void SetHoverVisual(bool hovered, bool dragging)
        {
            if (_trackBorder == null || _grabPill == null || _pillScale == null) return;

            if (dragging)
            {
                _trackBorder.Background = LiquidGlassTheme.CreateGlassBrush(208, 236);
                _trackBorder.BorderBrush = _trackBorderHover;
                _grabPill.Background = _pillHoverBrush;
                _grabPill.Effect = _pillDragGlowEffect;
                AnimatePillScale(1.45, 1.18, 110);
            }
            else if (hovered)
            {
                _trackBorder.Background = LiquidGlassTheme.CreateGlassBrush(192, 224);
                _trackBorder.BorderBrush = _trackBorderHover;
                _grabPill.Background = _pillHoverBrush;
                _grabPill.Effect = _pillGlowEffect;
                AnimatePillScale(1.35, 1.12, 130);
            }
            else
            {
                _trackBorder.Background = LiquidGlassTheme.CreateGlassBrush(145, 185);
                _trackBorder.BorderBrush = _trackBorderNormal;
                _grabPill.Background = _pillNormalBrush;
                _grabPill.Effect = _pillNormalEffect;
                AnimatePillScale(1.0, 1.0, 140);
            }
        }

        private void AnimatePillScale(double scaleX, double scaleY, double durationMs)
        {
            if (_pillScale == null) return;
            TimeSpan dur = TimeSpan.FromMilliseconds(durationMs);
            DoubleAnimation ax = new DoubleAnimation
            {
                To = scaleX,
                Duration = dur,
                EasingFunction = AnimationHelper.DefaultEaseOut
            };
            DoubleAnimation ay = new DoubleAnimation
            {
                To = scaleY,
                Duration = dur,
                EasingFunction = AnimationHelper.DefaultEaseOut
            };
            _pillScale.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            _pillScale.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        public void StartSplitView(IntPtr leftHwnd, IntPtr rightHwnd, double ratio)
        {
            LeftHwnd = leftHwnd;
            RightHwnd = rightHwnd;
            SplitRatio = Math.Max(0.25, Math.Min(0.75, ratio));
            _lastCursorRatio = SplitRatio;

            IsolateAndApplyLayout();
            SetHoverVisual(false, false);
            Show();

            if (_aliveWatchdog == null)
            {
                _aliveWatchdog = new DispatcherTimerCompat(500, delegate
                {
                    if ((LeftHwnd == IntPtr.Zero || !NativeMethods.IsWindow(LeftHwnd)) ||
                        (RightHwnd == IntPtr.Zero || !NativeMethods.IsWindow(RightHwnd)))
                    {
                        if (ShellController.Instance != null) ShellController.Instance.ExitSplitView();
                        else StopSplitView();
                    }
                });
            }
            _aliveWatchdog.Start();
        }

        public void StopSplitView()
        {
            if (_aliveWatchdog != null) _aliveWatchdog.Stop();
            if (_menuPopup != null && _menuPopup.IsOpen) _menuPopup.IsOpen = false;
            _isDragging = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            RestoreIsolatedWindows();
            LeftHwnd = IntPtr.Zero;
            RightHwnd = IntPtr.Zero;
            if (IsVisible) Hide();
        }

        public void SwapWindows()
        {
            if (LeftHwnd == IntPtr.Zero || RightHwnd == IntPtr.Zero) return;
            IntPtr temp = LeftHwnd;
            LeftHwnd = RightHwnd;
            RightHwnd = temp;
            SplitRatio = Math.Max(0.20, Math.Min(0.80, 1.0 - SplitRatio));
            _lastCursorRatio = SplitRatio;
            ApplyLayout();
        }

        public void IsolateAndApplyLayout()
        {
            _isolatedMinWindows.Clear();
            if (ShellController.Instance != null)
            {
                List<OpenWindowEntry> allWins = ShellController.Instance.GetOpenApplicationWindows();
                for (int i = 0; i < allWins.Count; i++)
                {
                    IntPtr h = allWins[i].Hwnd;
                    if (h != LeftHwnd && h != RightHwnd &&
                        !ShellController.Instance.IsWindowHiddenBySpaces(h) &&
                        NativeMethods.IsWindow(h) && !NativeMethods.IsIconic(h))
                    {
                        _isolatedMinWindows.Add(h);
                        NativeMethods.ShowWindow(h, NativeMethods.SW_SHOWMINNOACTIVE);
                    }
                }
            }
            ApplyLayout();
        }

        public void RestoreIsolatedWindows()
        {
            for (int i = 0; i < _isolatedMinWindows.Count; i++)
            {
                IntPtr h = _isolatedMinWindows[i];
                if (NativeMethods.IsWindow(h) && NativeMethods.IsIconic(h))
                {
                    NativeMethods.ShowWindow(h, NativeMethods.SW_RESTORE);
                }
            }
            _isolatedMinWindows.Clear();
        }

        public void ApplyLayout()
        {
            if (double.IsNaN(SplitRatio) || double.IsInfinity(SplitRatio))
            {
                SplitRatio = 0.5;
            }
            double safeRatio = Math.Max(0.20, Math.Min(0.80, SplitRatio));
            SplitRatio = safeRatio;

            NativeMethods.RECT work = SnapHelper.GetPrimaryWorkAreaPixels();
            double dpi = NativeMethods.GetDpiScale(this);
            if (dpi <= 0.0 || double.IsNaN(dpi) || double.IsInfinity(dpi)) dpi = 1.0;
            int dockPx = (ShellController.Instance != null && ShellController.Instance.Dock != null &&
                          ShellController.Instance.Config != null &&
                          ShellController.Instance.Config.ShowDock && !ShellController.Instance.Config.DockAutoHide)
                ? (int)Math.Round(76.0 * dpi)
                : 0;

            int workW = Math.Max(400, work.Right - work.Left);
            int usableH = Math.Max(200, (work.Bottom - work.Top) - dockPx);
            int topPx = work.Top;
            int splitPx = work.Left + (int)Math.Round(workW * safeRatio);
            int halfGapPx = Math.Max(4, (int)Math.Round(5.0 * dpi));

            Width = 14;
            Left = (splitPx / dpi) - (Width / 2.0);
            Top = topPx / dpi;
            Height = usableH / dpi;

            if (LeftHwnd != IntPtr.Zero && NativeMethods.IsWindow(LeftHwnd))
            {
                if (ShellController.Instance != null) ShellController.Instance.RevealWindowForActivation(LeftHwnd);
                if (NativeMethods.IsIconic(LeftHwnd) || NativeMethods.IsZoomed(LeftHwnd))
                    NativeMethods.ShowWindow(LeftHwnd, NativeMethods.SW_RESTORE);
                int leftW = Math.Max(200, (splitPx - work.Left) - halfGapPx);
                NativeMethods.MoveWindow(LeftHwnd, work.Left, topPx, leftW, usableH, true);
            }

            if (RightHwnd != IntPtr.Zero && NativeMethods.IsWindow(RightHwnd))
            {
                if (ShellController.Instance != null) ShellController.Instance.RevealWindowForActivation(RightHwnd);
                if (NativeMethods.IsIconic(RightHwnd) || NativeMethods.IsZoomed(RightHwnd))
                    NativeMethods.ShowWindow(RightHwnd, NativeMethods.SW_RESTORE);
                int rightX = splitPx + halfGapPx;
                int rightW = Math.Max(200, work.Right - rightX);
                NativeMethods.MoveWindow(RightHwnd, rightX, topPx, rightW, usableH, true);
            }
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                _isDragging = true;
                _dragStartPoint = e.GetPosition(this);
                _startRatio = SplitRatio;
                _lastCursorRatio = SplitRatio;
                SetHoverVisual(true, true);
                CaptureMouse();
            }
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_isDragging)
            {
                _isDragging = false;
                if (IsMouseCaptured) ReleaseMouseCapture();
                SetHoverVisual(IsMouseOver, false);

                if (_lastCursorRatio < 0.12 || _lastCursorRatio > 0.88)
                {
                    if (ShellController.Instance != null) ShellController.Instance.ExitSplitView();
                }
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (_isDragging)
            {
                NativeMethods.POINT pt;
                if (NativeMethods.GetCursorPos(out pt))
                {
                    NativeMethods.RECT work = SnapHelper.GetPrimaryWorkAreaPixels();
                    double workW = Math.Max(1, work.Right - work.Left);
                    double rawRatio = (pt.X - work.Left) / workW;
                    _lastCursorRatio = rawRatio;

                    double clamped = Math.Max(0.20, Math.Min(0.80, rawRatio));
                    if (Math.Abs(clamped - SplitRatio) > 0.002)
                    {
                        SplitRatio = clamped;
                        ApplyLayout();
                    }
                }
            }
        }

        private void OnMouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            SplitRatio = 0.5;
            ApplyLayout();
        }

        private void OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            ShowPresetsMenu();
        }

        private void ShowPresetsMenu()
        {
            if (_menuPopup != null && _menuPopup.IsOpen)
            {
                _menuPopup.IsOpen = false;
            }

            Popup popup = new Popup
            {
                AllowsTransparency = true,
                PlacementTarget = this,
                Placement = PlacementMode.MousePoint,
                StaysOpen = false,
                PopupAnimation = PopupAnimation.None
            };

            Border card = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassBrush(226, 246),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                MinWidth = 216,
                Margin = new Thickness(6),
                Effect = _popupShadow,
                RenderTransformOrigin = new Point(0.5, 0.2),
                Opacity = 0.0
            };
            ScaleTransform cardScale = new ScaleTransform(1.0, 1.0);
            card.RenderTransform = cardScale;

            Grid cardGrid = new Grid();
            Border topSheen = new Border
            {
                Height = 24,
                CornerRadius = new CornerRadius(13, 13, 0, 0),
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false
            };
            cardGrid.Children.Add(topSheen);

            StackPanel sp = new StackPanel { Margin = new Thickness(6) };
            sp.Children.Add(CreateMenuRow("spaces", "50 / 50 Пополам", false, delegate { SplitRatio = 0.5; ApplyLayout(); }));
            sp.Children.Add(CreateMenuRow("windows", "70 / 30 Слева шире", false, delegate { SplitRatio = 0.7; ApplyLayout(); }));
            sp.Children.Add(CreateMenuRow("windows", "30 / 70 Справа шире", false, delegate { SplitRatio = 0.3; ApplyLayout(); }));
            sp.Children.Add(new Border { Height = 1, Background = _menuDividerBrush, Margin = new Thickness(4, 4, 4, 4) });
            sp.Children.Add(CreateMenuRow("refresh", "Поменять окна местами", false, delegate { SwapWindows(); }));
            sp.Children.Add(new Border { Height = 1, Background = _menuDividerBrush, Margin = new Thickness(4, 4, 4, 4) });
            sp.Children.Add(CreateMenuRow("close", "Выйти из Split View (Esc)", true, delegate
            {
                if (ShellController.Instance != null) ShellController.Instance.ExitSplitView();
                else StopSplitView();
            }));

            cardGrid.Children.Add(sp);
            card.Child = cardGrid;
            popup.Child = card;
            _menuPopup = popup;
            popup.IsOpen = true;
            AnimationHelper.SpringPopIn(card, cardScale, 0.90, 210);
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
            b.MouseEnter += delegate { b.Background = isDanger ? _dangerBrush : LiquidGlassTheme.AccentBlueBrush; };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (_menuPopup != null) _menuPopup.IsOpen = false;
                if (onClick != null) onClick();
            };
            return b;
        }
    }
}
