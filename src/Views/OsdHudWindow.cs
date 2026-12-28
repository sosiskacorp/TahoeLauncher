using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MacOSTahoe
{
    public class OsdHudWindow : Window, IThemeRefreshable
    {
        private const double CapsuleRadius = 18.0;
        private const double LevelTrackWidth = 144.0;
        private const double LevelTrackHeight = 5.0;

        private static readonly Brush _trackBrushDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(54, 255, 255, 255));
        private static readonly Brush _trackBrushLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(42, 20, 26, 40));
        private static readonly Brush _fillBrushDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(244, 255, 255, 255));

        private Grid _outerRoot;
        private Border _capsuleBorder;
        private Grid _capsuleInner;
        private Border _sheenOverlay;
        private Border _iconBadge;
        private TextBlock _titleText;
        private Border _levelTrack;
        private Border _levelFill;

        private ScaleTransform _scaleTransform;
        private DispatcherTimer _holdTimer;
        private int _showGeneration = 0;
        private bool _isHiding = false;
        private string _lastIconName = "info";

        public OsdHudWindow()
        {
            Title = "Tahoe OSD";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            IsHitTestVisible = false;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            BuildUI();

            SourceInitialized += OnSourceInitialized;
            SizeChanged += OnWindowSizeChanged;
            Closed += OnClosed;

            _holdTimer = new DispatcherTimer();
            _holdTimer.Interval = TimeSpan.FromMilliseconds(1250);
            _holdTimer.Tick += OnHoldTimerTick;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            try
            {
                WindowInteropHelper h = new WindowInteropHelper(this);
                if (h.Handle != IntPtr.Zero)
                {
                    int ex = NativeMethods.GetWindowLong(h.Handle, NativeMethods.GWL_EXSTYLE);
                    NativeMethods.SetWindowLong(h.Handle, NativeMethods.GWL_EXSTYLE,
                        ex | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT);
                }
            }
            catch { }
        }

        private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
        {
            UpdatePosition();
        }

        private void OnClosed(object sender, EventArgs e)
        {
            try
            {
                if (_holdTimer != null) _holdTimer.Stop();
            }
            catch { }
        }

        private void BuildUI()
        {
            _outerRoot = new Grid();
            _outerRoot.Background = Brushes.Transparent;
            _outerRoot.IsHitTestVisible = false;

            _scaleTransform = new ScaleTransform(1.0, 1.0);

            _capsuleBorder = new Border();
            _capsuleBorder.Margin = new Thickness(18, 12, 18, 18);
            _capsuleBorder.MinWidth = 204.0;
            _capsuleBorder.MaxWidth = 280.0;
            _capsuleBorder.CornerRadius = new CornerRadius(CapsuleRadius);
            _capsuleBorder.BorderThickness = new Thickness(1.0);
            _capsuleBorder.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
            _capsuleBorder.BorderBrush = LiquidGlassTheme.CreateOuterHairlineBorderBrush();
            _capsuleBorder.Effect = LiquidGlassTheme.CreateSoftShadow(22.0, 6.0, 0.48);
            _capsuleBorder.RenderTransformOrigin = new Point(0.5, 0.5);
            _capsuleBorder.RenderTransform = _scaleTransform;
            _capsuleBorder.Opacity = 0.0;

            _capsuleInner = new Grid();
            _capsuleInner.SizeChanged += delegate
            {
                double w = _capsuleInner.ActualWidth;
                double h = _capsuleInner.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), CapsuleRadius - 1.0, CapsuleRadius - 1.0);
                    if (clip.CanFreeze) clip.Freeze();
                    _capsuleInner.Clip = clip;
                }
            };

            _capsuleInner.Children.Add(LiquidGlassTheme.CreateInnerRimOverlay(new CornerRadius(CapsuleRadius)));

            _sheenOverlay = new Border();
            _sheenOverlay.Height = 20.0;
            _sheenOverlay.VerticalAlignment = VerticalAlignment.Top;
            _sheenOverlay.Background = LiquidGlassTheme.CreateTopSheenBrush();
            _sheenOverlay.IsHitTestVisible = false;
            _capsuleInner.Children.Add(_sheenOverlay);

            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.Margin = new Thickness(12, 8, 14, 8);
            row.VerticalAlignment = VerticalAlignment.Center;

            _iconBadge = new Border();
            _iconBadge.Width = 28.0;
            _iconBadge.Height = 28.0;
            _iconBadge.CornerRadius = new CornerRadius(9.0);
            _iconBadge.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            _iconBadge.VerticalAlignment = VerticalAlignment.Center;
            _iconBadge.Margin = new Thickness(0, 0, 10, 0);
            row.Children.Add(_iconBadge);

            StackPanel textAndBar = new StackPanel();
            textAndBar.Orientation = Orientation.Vertical;
            textAndBar.VerticalAlignment = VerticalAlignment.Center;

            _titleText = new TextBlock();
            _titleText.FontSize = 12.5;
            _titleText.FontWeight = FontWeights.SemiBold;
            _titleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            _titleText.TextTrimming = TextTrimming.CharacterEllipsis;
            _titleText.MaxWidth = 200.0;
            _titleText.VerticalAlignment = VerticalAlignment.Center;
            textAndBar.Children.Add(_titleText);

            _levelTrack = new Border();
            _levelTrack.Width = LevelTrackWidth;
            _levelTrack.Height = LevelTrackHeight;
            _levelTrack.CornerRadius = new CornerRadius(LevelTrackHeight / 2.0);
            _levelTrack.Background = _trackBrushDark;
            _levelTrack.Margin = new Thickness(0, 7, 0, 1);
            _levelTrack.HorizontalAlignment = HorizontalAlignment.Left;
            _levelTrack.Visibility = Visibility.Collapsed;

            _levelFill = new Border();
            _levelFill.Height = LevelTrackHeight;
            _levelFill.Width = 0.0;
            _levelFill.CornerRadius = new CornerRadius(LevelTrackHeight / 2.0);
            _levelFill.Background = _fillBrushDark;
            _levelFill.HorizontalAlignment = HorizontalAlignment.Left;
            _levelTrack.Child = _levelFill;

            textAndBar.Children.Add(_levelTrack);
            row.Children.Add(textAndBar);

            _capsuleInner.Children.Add(row);
            _capsuleBorder.Child = _capsuleInner;
            _outerRoot.Children.Add(_capsuleBorder);
            Content = _outerRoot;
        }

        public void ApplyThemeVisuals()
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            _capsuleBorder.Background = WallpaperVibrancyHelper.CreateBackdropBrushForElement(_capsuleBorder, dark, 0.94);
            _capsuleBorder.BorderBrush = LiquidGlassTheme.CreateOuterHairlineBorderBrush();
            _sheenOverlay.Background = LiquidGlassTheme.CreateTopSheenBrush();
            _iconBadge.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            if (!string.IsNullOrEmpty(_lastIconName))
            {
                _iconBadge.Child = LiquidGlassTheme.CreateSfIcon(_lastIconName, 15.5, LiquidGlassTheme.PrimaryTextBrush);
            }
            _titleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            _levelTrack.Background = dark ? _trackBrushDark : _trackBrushLight;
            _levelFill.Background = dark ? _fillBrushDark : LiquidGlassTheme.CreateAccentGradientBrush();
        }

        public void RefreshState()
        {
            ApplyThemeVisuals();
        }

        public void ShowAnimated()
        {
            ShowOsd("volume", "Громкость", 0.75);
        }

        public void ShowOsd(string sfIconName, string title, double level01 = -1.0)
        {
            _showGeneration++;
            bool wasActive = IsVisible && !_isHiding;
            _isHiding = false;

            if (_holdTimer != null)
            {
                _holdTimer.Stop();
                _holdTimer.Start();
            }

            string safeIcon = string.IsNullOrEmpty(sfIconName) ? "info" : sfIconName;
            _lastIconName = safeIcon;
            ApplyThemeVisuals();
            _titleText.Text = title ?? "";

            if (level01 >= 0.0)
            {
                double clamped = level01;
                if (double.IsNaN(clamped)) clamped = 0.0;
                if (clamped < 0.0) clamped = 0.0;
                if (clamped > 1.0) clamped = 1.0;

                _levelTrack.Visibility = Visibility.Visible;
                double targetW = clamped <= 0.001 ? 0.0 : Math.Max(LevelTrackHeight, LevelTrackWidth * clamped);
                if (wasActive)
                {
                    AnimationHelper.AnimateWidth(_levelFill, targetW, 110);
                }
                else
                {
                    _levelFill.BeginAnimation(FrameworkElement.WidthProperty, null);
                    _levelFill.Width = targetW;
                }
            }
            else
            {
                _levelFill.BeginAnimation(FrameworkElement.WidthProperty, null);
                _levelTrack.Visibility = Visibility.Collapsed;
            }

            UpdatePosition();

            if (!IsVisible)
            {
                _capsuleBorder.Opacity = 0.0;
                Show();
                UpdatePosition();
                AnimationHelper.SpringPopIn(_capsuleBorder, _scaleTransform, 0.90, 220, null);
            }
            else if (!wasActive)
            {
                AnimationHelper.SpringPopIn(_capsuleBorder, _scaleTransform, 0.92, 180, null);
            }
            else
            {
                if (_capsuleBorder.Opacity < 0.99)
                {
                    AnimationHelper.AnimateOpacity(_capsuleBorder, 1.0, 90);
                }
                AnimationHelper.AnimateScale(_scaleTransform, 1.0, 100);
            }
        }

        public void UpdatePosition()
        {
            try
            {
                _outerRoot.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double w = _outerRoot.DesiredSize.Width;
                double h = _outerRoot.DesiredSize.Height;
                if (w <= 0.0) w = ActualWidth;
                if (h <= 0.0) h = ActualHeight;
                if (w <= 0.0) w = 284.0;
                if (h <= 0.0) h = 112.0;

                ScreenInfo mon = ScreenHelper.GetActiveMonitor();
                double screenW = mon.BoundsDip.Width;
                double screenH = mon.BoundsDip.Height;
                bool compactTopRight = ShellController.Instance == null ||
                                       ShellController.Instance.Config == null ||
                                       ShellController.Instance.Config.CompactTopRightOsd;

                if (compactTopRight)
                {
                    Left = Math.Round(mon.BoundsDip.Right - w - 2.0);
                    Top = Math.Round(mon.BoundsDip.Top + 26.0);
                }
                else
                {
                    double dockBase = 50.0;
                    if (ShellController.Instance != null && ShellController.Instance.Config != null)
                    {
                        dockBase = ShellController.Instance.Config.DockIconSize;
                    }
                    double capsuleBottomFromScreenBottom = dockBase + 46.0;
                    double bottomMargin = _capsuleBorder != null ? _capsuleBorder.Margin.Bottom : 18.0;

                    Left = Math.Round(mon.BoundsDip.Left + (screenW - w) / 2.0);
                    Top = Math.Round(mon.BoundsDip.Top + screenH - h - (capsuleBottomFromScreenBottom - bottomMargin));
                }
            }
            catch { }
        }

        private void OnHoldTimerTick(object sender, EventArgs e)
        {
            if (_holdTimer != null) _holdTimer.Stop();
            HideAnimated();
        }

        public void HideAnimated()
        {
            if (!IsVisible || _isHiding) return;
            _isHiding = true;
            if (_holdTimer != null) _holdTimer.Stop();

            int gen = _showGeneration;
            AnimationHelper.AnimateScale(_scaleTransform, 0.96, 200);
            AnimationHelper.FadeOut(_capsuleBorder, 200, delegate
            {
                if (_showGeneration == gen && _isHiding)
                {
                    _isHiding = false;
                    Hide();
                }
            });
        }

        public void HideImmediately()
        {
            _showGeneration++;
            _isHiding = false;
            try
            {
                if (_holdTimer != null) _holdTimer.Stop();
                if (_capsuleBorder != null) _capsuleBorder.BeginAnimation(UIElement.OpacityProperty, null);
                if (_scaleTransform != null)
                {
                    _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    _scaleTransform.ScaleX = 1.0;
                    _scaleTransform.ScaleY = 1.0;
                }
                if (IsVisible) Hide();
            }
            catch { }
        }

        public void CloseSafely()
        {
            HideImmediately();
            try { Close(); } catch { }
        }
    }
}
