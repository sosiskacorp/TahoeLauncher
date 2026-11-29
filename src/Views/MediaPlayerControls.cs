using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace MacOSTahoe
{
    public static class MediaUiBrushes
    {
        public static readonly Brush LiveBadgeBrush = FreezeSolid(Color.FromRgb(255, 69, 58));

        private static Brush FreezeSolid(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        public static Brush CreateDynamicAccentGradient(Color accent, bool hasCustomAccent)
        {
            if (!hasCustomAccent)
            {
                return LiquidGlassTheme.CreateAccentGradientBrush();
            }

            Color c1 = LightenColor(accent, 0.22);
            Color c2 = DarkenColor(accent, 0.14);
            LinearGradientBrush lgb = new LinearGradientBrush(c1, c2, new Point(0.0, 0.0), new Point(1.0, 1.0));
            if (lgb.CanFreeze) lgb.Freeze();
            return lgb;
        }

        public static Brush CreateAmbientGlowBrush(Color accent, bool hasCustomAccent, bool darkMode)
        {
            Color baseC = hasCustomAccent ? accent : NowPlayingManager.DefaultAccentColor;
            byte topAlpha = darkMode ? (byte)76 : (byte)58;
            byte midAlpha = darkMode ? (byte)26 : (byte)20;

            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0.1, 0.0);
            b.EndPoint = new Point(0.9, 1.0);
            b.GradientStops.Add(new GradientStop(Color.FromArgb(topAlpha, baseC.R, baseC.G, baseC.B), 0.0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(midAlpha, baseC.R, baseC.G, baseC.B), 0.48));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0, baseC.R, baseC.G, baseC.B), 1.0));
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        private static Color LightenColor(Color c, double amount)
        {
            byte r = (byte)Math.Min(255, Math.Max(0, (int)Math.Round(c.R + (255 - c.R) * amount)));
            byte g = (byte)Math.Min(255, Math.Max(0, (int)Math.Round(c.G + (255 - c.G) * amount)));
            byte b = (byte)Math.Min(255, Math.Max(0, (int)Math.Round(c.B + (255 - c.B) * amount)));
            return Color.FromRgb(r, g, b);
        }

        private static Color DarkenColor(Color c, double amount)
        {
            double factor = 1.0 - amount;
            byte r = (byte)Math.Min(255, Math.Max(0, (int)Math.Round(c.R * factor)));
            byte g = (byte)Math.Min(255, Math.Max(0, (int)Math.Round(c.G * factor)));
            byte b = (byte)Math.Min(255, Math.Max(0, (int)Math.Round(c.B * factor)));
            return Color.FromRgb(r, g, b);
        }
    }

    /// <summary>
    /// Seekable timeline scrubber with live hover/drag thumb preview and clickable remaining-time toggle.
    /// </summary>
    public class InteractiveMediaScrubber : Grid
    {
        private static readonly Brush _trackDark = FreezeSolid(Color.FromArgb(48, 255, 255, 255));
        private static readonly Brush _trackLight = FreezeSolid(Color.FromArgb(34, 18, 24, 38));
        private static readonly Brush _thumbBorderBrush = FreezeSolid(Color.FromArgb(145, 255, 255, 255));
        private static readonly DropShadowEffect _thumbShadow = LiquidGlassTheme.CreateSoftShadow(6.0, 1.0, 0.35);

        private readonly TextBlock _elapsedText;
        private readonly Border _totalBadge;
        private readonly TextBlock _totalText;
        private readonly Grid _trackHitHost;
        private readonly Border _trackPill;
        private readonly Border _fillPill;
        private readonly Border _thumbKnob;

        private bool _isDragging = false;
        private bool _isHovered = false;
        private double _previewRatio = 0.0;
        private double _currentRatio = 0.0;
        private double _cachedDuration = 0.0;
        private bool _canSeek = false;
        private bool _isLive = false;
        private bool _hasValidDuration = false;
        private bool _hasActiveMedia = false;

        private Color _lastAccentColor = Colors.Transparent;
        private bool _lastCustomAccent = false;
        private bool _lastFillLive = false;
        private Brush _cachedFillBrush = null;

        public bool IsDragging
        {
            get { return _isDragging; }
        }

        public InteractiveMediaScrubber()
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _elapsedText = new TextBlock
            {
                Text = "00:00",
                FontSize = 9.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 31.0
            };
            SetColumn(_elapsedText, 0);
            Children.Add(_elapsedText);

            _trackHitHost = new Grid
            {
                Height = 16.0,
                Margin = new Thickness(7, 0, 7, 0),
                Background = Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Center
            };

            _trackPill = new Border
            {
                Height = 5.0,
                CornerRadius = new CornerRadius(2.5),
                Background = LiquidGlassTheme.IsDarkMode ? _trackDark : _trackLight,
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = true
            };

            _fillPill = new Border
            {
                Height = 5.0,
                Width = 0.0,
                CornerRadius = new CornerRadius(2.5),
                Background = LiquidGlassTheme.CreateAccentGradientBrush(),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            _trackPill.Child = _fillPill;
            _trackHitHost.Children.Add(_trackPill);

            _thumbKnob = new Border
            {
                Width = 11.0,
                Height = 11.0,
                CornerRadius = new CornerRadius(5.5),
                Background = Brushes.White,
                BorderBrush = _thumbBorderBrush,
                BorderThickness = new Thickness(0.5),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Effect = _thumbShadow,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            _trackHitHost.Children.Add(_thumbKnob);

            _trackHitHost.SizeChanged += delegate
            {
                UpdateFillVisual(_isDragging ? _previewRatio : _currentRatio);
            };
            _trackHitHost.MouseEnter += delegate
            {
                _isHovered = true;
                RefreshScrubberVisualState();
            };
            _trackHitHost.MouseLeave += delegate
            {
                _isHovered = false;
                if (!_isDragging) RefreshScrubberVisualState();
            };
            _trackHitHost.MouseLeftButtonDown += OnTrackMouseDown;
            _trackHitHost.MouseMove += OnTrackMouseMove;
            _trackHitHost.MouseLeftButtonUp += OnTrackMouseUp;
            _trackHitHost.LostMouseCapture += OnLostCapture;

            SetColumn(_trackHitHost, 1);
            Children.Add(_trackHitHost);

            _totalText = new TextBlock
            {
                Text = "00:00",
                FontSize = 9.8,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            _totalBadge = new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(3, 1, 3, 1),
                Background = Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                MinWidth = 34.0,
                ToolTip = "Нажмите для переключения: общее / оставшееся время",
                Child = _totalText
            };
            _totalBadge.MouseEnter += delegate
            {
                if (!_isLive) _totalBadge.Background = LiquidGlassTheme.CreateHoverPillBrush();
            };
            _totalBadge.MouseLeave += delegate
            {
                _totalBadge.Background = Brushes.Transparent;
            };
            _totalBadge.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (_hasActiveMedia && _hasValidDuration && !_isLive)
                {
                    NowPlayingManager.Instance.ShowRemainingTime = !NowPlayingManager.Instance.ShowRemainingTime;
                }
            };
            SetColumn(_totalBadge, 2);
            Children.Add(_totalBadge);
        }

        private static Brush FreezeSolid(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        public void ApplyThemeVisuals()
        {
            _elapsedText.Foreground = LiquidGlassTheme.MutedTextBrush;
            if (!_isLive)
            {
                _totalText.Foreground = LiquidGlassTheme.MutedTextBrush;
            }
            _trackPill.Background = LiquidGlassTheme.IsDarkMode ? _trackDark : _trackLight;
            _lastAccentColor = Colors.Transparent;
            UpdateFillVisual(_isDragging ? _previewRatio : _currentRatio);
        }

        public void Update(NowPlayingInfo info)
        {
            if (info == null || !info.HasActiveMedia)
            {
                _hasActiveMedia = false;
                _canSeek = false;
                _isLive = false;
                _hasValidDuration = false;
                _cachedDuration = 0.0;
                _currentRatio = 0.0;
                _elapsedText.Text = "00:00";
                _totalText.Text = "00:00";
                _totalText.Foreground = LiquidGlassTheme.MutedTextBrush;
                _totalBadge.Cursor = Cursors.Arrow;
                EnsureAccentFillBrush(NowPlayingManager.DefaultAccentColor, false);
                RefreshScrubberVisualState();
                UpdateFillVisual(0.0);
                return;
            }

            _hasActiveMedia = true;
            _hasValidDuration = info.HasValidDuration && info.DurationExactSeconds > 0.0;
            _isLive = info.IsLiveStream;
            _cachedDuration = _hasValidDuration ? info.DurationExactSeconds : 0.0;
            _canSeek = info.CanSeek && _hasValidDuration && !_isLive;

            EnsureAccentFillBrush(info.AccentColor, info.HasCustomAccent);

            if (_isDragging)
            {
                // Live UI preview during scrub drag
                double dragSec = _previewRatio * _cachedDuration;
                UpdateTimeLabels(dragSec, _cachedDuration);
                UpdateFillVisual(_previewRatio);
                return;
            }

            double pos = Math.Max(0.0, info.PositionExactSeconds);
            if (_hasValidDuration)
            {
                if (pos > _cachedDuration) pos = _cachedDuration;
                _currentRatio = Math.Max(0.0, Math.Min(1.0, pos / _cachedDuration));
            }
            else if (_isLive)
            {
                _currentRatio = 1.0;
            }
            else
            {
                _currentRatio = 0.0;
            }

            UpdateTimeLabels(pos, _cachedDuration);
            RefreshScrubberVisualState();
            UpdateFillVisual(_currentRatio);
        }

        private void EnsureAccentFillBrush(Color accent, bool hasCustom)
        {
            if (_cachedFillBrush == null || _lastAccentColor != accent || _lastCustomAccent != hasCustom || _lastFillLive != _isLive)
            {
                _lastAccentColor = accent;
                _lastCustomAccent = hasCustom;
                _lastFillLive = _isLive;
                _cachedFillBrush = _isLive
                    ? MediaUiBrushes.LiveBadgeBrush
                    : MediaUiBrushes.CreateDynamicAccentGradient(accent, hasCustom);
                _fillPill.Background = _cachedFillBrush;
            }
        }

        private void UpdateTimeLabels(double posSec, double durSec)
        {
            _elapsedText.Text = NowPlayingManager.FormatTime(posSec, false);
            if (_isLive)
            {
                _totalText.Text = "LIVE";
                _totalText.Foreground = MediaUiBrushes.LiveBadgeBrush;
                _totalBadge.Cursor = Cursors.Arrow;
                return;
            }

            _totalText.Foreground = LiquidGlassTheme.MutedTextBrush;
            if (!_hasValidDuration)
            {
                _totalText.Text = "--:--";
                _totalBadge.Cursor = Cursors.Arrow;
                return;
            }

            _totalBadge.Cursor = Cursors.Hand;
            if (NowPlayingManager.Instance.ShowRemainingTime)
            {
                double rem = Math.Max(0.0, durSec - posSec);
                _totalText.Text = NowPlayingManager.FormatTime(rem, true);
            }
            else
            {
                _totalText.Text = NowPlayingManager.FormatTime(durSec, false);
            }
        }

        private void RefreshScrubberVisualState()
        {
            _trackHitHost.Cursor = _canSeek ? Cursors.Hand : Cursors.Arrow;
            bool expanded = _canSeek && (_isHovered || _isDragging);
            double h = expanded ? 6.5 : 5.0;
            _trackPill.Height = h;
            _trackPill.CornerRadius = new CornerRadius(h / 2.0);
            _fillPill.Height = h;
            _fillPill.CornerRadius = new CornerRadius(h / 2.0);
            _thumbKnob.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateFillVisual(double ratio)
        {
            double trackW = _trackHitHost.ActualWidth;
            if (trackW <= 0.0) return;

            double r = Math.Max(0.0, Math.Min(1.0, ratio));
            double fillW = r <= 0.002 ? 0.0 : Math.Max(_trackPill.Height, trackW * r);
            if (fillW > trackW) fillW = trackW;
            _fillPill.Width = fillW;

            double thumbHalf = _thumbKnob.Width / 2.0;
            double thumbLeft = Math.Max(0.0, Math.Min(trackW - _thumbKnob.Width, (trackW * r) - thumbHalf));
            _thumbKnob.Margin = new Thickness(thumbLeft, 0, 0, 0);
        }

        private double ComputePointerRatio(MouseEventArgs e)
        {
            double w = _trackHitHost.ActualWidth;
            if (w <= 0.0) return 0.0;
            Point pt = e.GetPosition(_trackHitHost);
            return Math.Max(0.0, Math.Min(1.0, pt.X / w));
        }

        private void OnTrackMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!_canSeek || _cachedDuration <= 0.0) return;
            e.Handled = true;
            _isDragging = true;
            _previewRatio = ComputePointerRatio(e);
            NowPlayingManager.Instance.SetScrubbing(true);
            _trackHitHost.CaptureMouse();
            RefreshScrubberVisualState();
            UpdateTimeLabels(_previewRatio * _cachedDuration, _cachedDuration);
            UpdateFillVisual(_previewRatio);
        }

        private void OnTrackMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging || !_canSeek) return;
            _previewRatio = ComputePointerRatio(e);
            UpdateTimeLabels(_previewRatio * _cachedDuration, _cachedDuration);
            UpdateFillVisual(_previewRatio);
        }

        private void OnTrackMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging) return;
            e.Handled = true;
            _previewRatio = ComputePointerRatio(e);
            CommitSeekAndEndDrag();
        }

        private void OnLostCapture(object sender, MouseEventArgs e)
        {
            if (_isDragging)
            {
                CommitSeekAndEndDrag();
            }
        }

        private void CommitSeekAndEndDrag()
        {
            if (!_isDragging) return;
            _isDragging = false;
            try
            {
                if (_trackHitHost.IsMouseCaptured) _trackHitHost.ReleaseMouseCapture();
            }
            catch { }

            double targetSec = _previewRatio * _cachedDuration;
            _currentRatio = _previewRatio;
            NowPlayingManager.Instance.SetScrubbing(false);
            if (_canSeek && _cachedDuration > 0.0)
            {
                NowPlayingManager.Instance.SeekToSeconds(targetSec);
            }
            RefreshScrubberVisualState();
            UpdateFillVisual(_currentRatio);
        }
    }

    /// <summary>
    /// 4-bar lightweight macOS audio visualizer. Timer runs only when Visible AND Playing.
    /// </summary>
    public class MiniEqualizerBars : StackPanel
    {
        private readonly Border[] _bars = new Border[4];
        private readonly DispatcherTimer _timer;
        private double _maxBarHeight = 12.0;
        private double _phase = 0.0;
        private bool _isPlaying = false;

        public MiniEqualizerBars(double maxBarHeight, double barWidth, double gap, Brush initialBrush)
        {
            _maxBarHeight = Math.Max(6.0, maxBarHeight);
            Orientation = Orientation.Horizontal;
            VerticalAlignment = VerticalAlignment.Center;
            Height = _maxBarHeight;

            for (int i = 0; i < _bars.Length; i++)
            {
                Border b = new Border
                {
                    Width = barWidth,
                    Height = Math.Max(2.2, _maxBarHeight * 0.28),
                    CornerRadius = new CornerRadius(barWidth / 2.0),
                    Background = initialBrush ?? LiquidGlassTheme.AccentBlueBrush,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(i == 0 ? 0.0 : gap, 0.0, 0.0, 0.0)
                };
                _bars[i] = b;
                Children.Add(b);
            }

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
            _timer.Tick += OnTick;

            IsVisibleChanged += delegate { SyncTimerState(); };
            Unloaded += delegate { StopTimer(); };
        }

        public void SetAccentBrush(Brush brush)
        {
            Brush b = brush ?? LiquidGlassTheme.AccentBlueBrush;
            for (int i = 0; i < _bars.Length; i++)
            {
                _bars[i].Background = b;
            }
        }

        public void SetPlaying(bool playing)
        {
            _isPlaying = playing;
            SyncTimerState();
            if (!playing)
            {
                ApplyPausedHeights();
            }
        }

        public void ForceStop()
        {
            _isPlaying = false;
            StopTimer();
            ApplyPausedHeights();
        }

        private void SyncTimerState()
        {
            bool shouldRun = _isPlaying && IsVisible;
            if (shouldRun)
            {
                if (!_timer.IsEnabled) _timer.Start();
            }
            else
            {
                StopTimer();
                ApplyPausedHeights();
            }
        }

        private void StopTimer()
        {
            if (_timer != null && _timer.IsEnabled)
            {
                _timer.Stop();
            }
        }

        private void ApplyPausedHeights()
        {
            double[] rest = new double[] { 0.32, 0.52, 0.38, 0.28 };
            for (int i = 0; i < _bars.Length; i++)
            {
                _bars[i].Height = Math.Max(2.2, _maxBarHeight * rest[i]);
            }
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!_isPlaying || !IsVisible)
            {
                StopTimer();
                return;
            }

            _phase += 0.55;
            double[] freqs = new double[] { 1.15, 1.55, 0.92, 1.38 };
            double[] offsets = new double[] { 0.0, 1.4, 2.7, 4.1 };
            for (int i = 0; i < _bars.Length; i++)
            {
                double wave = 0.5 + 0.5 * Math.Sin(_phase * freqs[i] + offsets[i]);
                double ratio = 0.24 + 0.74 * wave;
                _bars[i].Height = Math.Max(2.2, _maxBarHeight * ratio);
            }
        }
    }

    /// <summary>
    /// Compact glass session switcher pill (&lt; 1/2 &gt;) displayed when multiple SMTC media sources exist.
    /// </summary>
    public class SessionSwitcherBadge : Border
    {
        private readonly Border _prevBtn;
        private readonly Border _nextBtn;
        private readonly TextBlock _indexText;

        public SessionSwitcherBadge()
        {
            CornerRadius = new CornerRadius(9);
            Padding = new Thickness(4, 2, 4, 2);
            Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            BorderBrush = LiquidGlassTheme.DividerBrush;
            BorderThickness = new Thickness(1);
            VerticalAlignment = VerticalAlignment.Center;
            Visibility = Visibility.Collapsed;
            ToolTip = "Переключить источник звука";

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _prevBtn = CreateChevronButton("chevron-left", delegate
            {
                NowPlayingManager.Instance.SwitchSession(-1);
            });
            _indexText = new TextBlock
            {
                Text = "1/2",
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                Margin = new Thickness(3, 0, 3, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _nextBtn = CreateChevronButton("chevron-right", delegate
            {
                NowPlayingManager.Instance.SwitchSession(1);
            });

            sp.Children.Add(_prevBtn);
            sp.Children.Add(_indexText);
            sp.Children.Add(_nextBtn);
            Child = sp;
        }

        private static Border CreateChevronButton(string icon, Action onClick)
        {
            Border b = new Border
            {
                Width = 15,
                Height = 15,
                CornerRadius = new CornerRadius(7.5),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = LiquidGlassTheme.CreateSfIcon(icon, 9.5, LiquidGlassTheme.PrimaryTextBrush)
            };
            b.MouseEnter += delegate { b.Background = LiquidGlassTheme.CreateHoverPillBrush(); };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return b;
        }

        public void ApplyThemeVisuals()
        {
            Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            BorderBrush = LiquidGlassTheme.DividerBrush;
            _indexText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            _prevBtn.Child = LiquidGlassTheme.CreateSfIcon("chevron-left", 9.5, LiquidGlassTheme.PrimaryTextBrush);
            _nextBtn.Child = LiquidGlassTheme.CreateSfIcon("chevron-right", 9.5, LiquidGlassTheme.PrimaryTextBrush);
        }

        public void Update(NowPlayingInfo info)
        {
            if (info == null || info.SessionCount <= 1)
            {
                Visibility = Visibility.Collapsed;
                return;
            }
            int idx = Math.Max(0, Math.Min(info.SessionCount - 1, info.SessionIndex)) + 1;
            _indexText.Text = string.Format("{0}/{1}", idx.ToString(CultureInfo.InvariantCulture), info.SessionCount.ToString(CultureInfo.InvariantCulture));
            Visibility = Visibility.Visible;
        }
    }
}
