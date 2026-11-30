using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace MacOSTahoe
{
    public class CalendarWidgetWindow : Window
    {
        private static readonly CultureInfo RuCulture = new CultureInfo("ru-RU");
        private static readonly Brush _weekendHeaderBrush = FreezeBrush(Color.FromArgb(205, 255, 105, 97));
        private static readonly Brush _calBadgeBgDark = FreezeBrush(Color.FromArgb(46, 10, 132, 255));
        private static readonly Brush _calBadgeBgLight = FreezeBrush(Color.FromArgb(30, 10, 132, 255));
        private static readonly Brush _navBtnBgDark = FreezeBrush(Color.FromArgb(44, 255, 255, 255));
        private static readonly Brush _navBtnBgLight = FreezeBrush(Color.FromArgb(24, 18, 24, 38));
        private static readonly DropShadowEffect _todayGlowEffect = CreateFrozenBlueGlow();

        private TextBlock _bigTime;
        private TextBlock _bigDate;
        private Border _calBadge;
        private Border _calCard;
        private Border _prevBtn;
        private Border _todayBtn;
        private TextBlock _todayBtnText;
        private Border _nextBtn;
        private TextBlock _monthTitleText;
        private UniformGrid _calGrid;
        private DateTime _displayedMonth;

        private Border _card;
        private Grid _cardInner;
        private Border _sheenOverlay;
        private TranslateTransform _translateTransform;
        private ScaleTransform _scaleTransform;
        private bool _isClosing = false;
        private DispatcherTimer _clockTimer;
        private DateTime _lastClockDay = DateTime.Today;

        private static Brush FreezeBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        private static DropShadowEffect CreateFrozenBlueGlow()
        {
            DropShadowEffect glow = new DropShadowEffect
            {
                Color = Color.FromRgb(10, 132, 255),
                BlurRadius = 12.0,
                ShadowDepth = 0.0,
                Opacity = 0.72
            };
            if (glow.CanFreeze) glow.Freeze();
            return glow;
        }

        public CalendarWidgetWindow()
        {
            Title = "Календарь";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Width = 344;
            SizeToContent = SizeToContent.Height;
            MaxHeight = SystemParameters.WorkArea.Height - 40;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            DateTime today = DateTime.Today;
            _displayedMonth = new DateTime(today.Year, today.Month, 1);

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
                else if (e.Key == Key.Left)
                {
                    e.Handled = true;
                    NavigateMonth(-1);
                }
                else if (e.Key == Key.Right)
                {
                    e.Handled = true;
                    NavigateMonth(1);
                }
                else if (e.Key == Key.Home || e.Key == Key.T)
                {
                    e.Handled = true;
                    GoToToday();
                }
            };

            Deactivated += delegate
            {
                if (!_isClosing && IsVisible) HideAnimated();
            };
        }

        private void BuildUI()
        {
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

            StackPanel root = new StackPanel { Margin = new Thickness(16) };

            // Header: Time + macOS Calendar SF badge
            Grid headerRow = new Grid();
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _bigTime = new TextBlock
            {
                Text = DateTime.Now.ToString("HH:mm"),
                FontSize = 42,
                FontWeight = FontWeights.Light,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            };
            Grid.SetColumn(_bigTime, 0);
            headerRow.Children.Add(_bigTime);

            _calBadge = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(11),
                Background = _calBadgeBgDark,
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = LiquidGlassTheme.CreateSfIcon("calendar", 18.0, LiquidGlassTheme.AccentBlueBrush)
            };
            Grid.SetColumn(_calBadge, 1);
            headerRow.Children.Add(_calBadge);
            root.Children.Add(headerRow);

            _bigDate = new TextBlock
            {
                Text = FormatBigDate(DateTime.Now),
                FontSize = 13.5,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                Margin = new Thickness(0, 1, 0, 14)
            };
            root.Children.Add(_bigDate);

            // Inner Calendar Glass Card
            _calCard = new Border
            {
                CornerRadius = new CornerRadius(16),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 12)
            };

            StackPanel calInner = new StackPanel();

            Grid navRow = new Grid { Margin = new Thickness(2, 0, 2, 10) };
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            navRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _prevBtn = CreateIconNavBtn("chevron-left", delegate
            {
                _displayedMonth = _displayedMonth.AddMonths(-1);
                RebuildCalendarGrid();
            });
            Grid.SetColumn(_prevBtn, 0);
            navRow.Children.Add(_prevBtn);

            _monthTitleText = new TextBlock
            {
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_monthTitleText, 1);
            navRow.Children.Add(_monthTitleText);

            _todayBtnText = new TextBlock
            {
                Text = "Сегодня",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            _todayBtn = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = _navBtnBgDark,
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(0, 0, 6, 0),
                Cursor = Cursors.Hand,
                Child = _todayBtnText
            };
            _todayBtn.MouseEnter += delegate
            {
                _todayBtn.Background = LiquidGlassTheme.CreateAccentGradientBrush();
                _todayBtnText.Foreground = Brushes.White;
            };
            _todayBtn.MouseLeave += delegate
            {
                _todayBtn.Background = LiquidGlassTheme.IsDarkMode ? _navBtnBgDark : _navBtnBgLight;
                _todayBtnText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            };
            _todayBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                DateTime t = DateTime.Today;
                _displayedMonth = new DateTime(t.Year, t.Month, 1);
                RebuildCalendarGrid();
            };
            Grid.SetColumn(_todayBtn, 2);
            navRow.Children.Add(_todayBtn);

            _nextBtn = CreateIconNavBtn("chevron-right", delegate
            {
                _displayedMonth = _displayedMonth.AddMonths(1);
                RebuildCalendarGrid();
            });
            Grid.SetColumn(_nextBtn, 3);
            navRow.Children.Add(_nextBtn);

            calInner.Children.Add(navRow);

            _calGrid = new UniformGrid { Columns = 7 };
            RebuildCalendarGrid();
            calInner.Children.Add(_calGrid);

            _calCard.Child = calInner;
            _calCard.MouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                e.Handled = true;
                NavigateMonth(e.Delta > 0 ? -1 : 1);
            };
            root.Children.Add(_calCard);

            _cardInner.Children.Add(root);
            _card.Child = _cardInner;
            Content = _card;
        }

        private Border CreateIconNavBtn(string sfIcon, Action onClick)
        {
            Border b = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(8),
                Background = LiquidGlassTheme.IsDarkMode ? _navBtnBgDark : _navBtnBgLight,
                Cursor = Cursors.Hand,
                Child = LiquidGlassTheme.CreateSfIcon(sfIcon, 12.0, LiquidGlassTheme.PrimaryTextBrush)
            };
            b.MouseEnter += delegate
            {
                b.Background = LiquidGlassTheme.CreateAccentGradientBrush();
                b.Child = LiquidGlassTheme.CreateSfIcon(sfIcon, 12.0, Brushes.White);
            };
            b.MouseLeave += delegate
            {
                b.Background = LiquidGlassTheme.IsDarkMode ? _navBtnBgDark : _navBtnBgLight;
                b.Child = LiquidGlassTheme.CreateSfIcon(sfIcon, 12.0, LiquidGlassTheme.PrimaryTextBrush);
            };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return b;
        }

        private static string FormatBigDate(DateTime dt)
        {
            string raw = dt.ToString("dddd, d MMMM yyyy г.", RuCulture);
            if (!string.IsNullOrEmpty(raw))
            {
                raw = char.ToUpper(raw[0], RuCulture) + raw.Substring(1);
            }
            return raw;
        }

        public DateTime DisplayedMonth
        {
            get { return _displayedMonth; }
        }

        public void NavigateMonth(int deltaMonths)
        {
            _displayedMonth = _displayedMonth.AddMonths(deltaMonths);
            RebuildCalendarGrid();
        }

        public void GoToToday()
        {
            DateTime t = DateTime.Today;
            _displayedMonth = new DateTime(t.Year, t.Month, 1);
            RebuildCalendarGrid();
        }

        public void ApplyThemeVisuals()
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            _card.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
            _card.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            _sheenOverlay.Background = LiquidGlassTheme.CreateTopSheenBrush();

            _bigTime.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            _bigDate.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            _calBadge.Background = dark ? _calBadgeBgDark : _calBadgeBgLight;
            _calBadge.BorderBrush = LiquidGlassTheme.DividerBrush;

            _calCard.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            _calCard.BorderBrush = LiquidGlassTheme.DividerBrush;
            _monthTitleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;

            Brush navBg = dark ? _navBtnBgDark : _navBtnBgLight;
            _prevBtn.Background = navBg;
            _prevBtn.Child = LiquidGlassTheme.CreateSfIcon("chevron-left", 12.0, LiquidGlassTheme.PrimaryTextBrush);
            _nextBtn.Background = navBg;
            _nextBtn.Child = LiquidGlassTheme.CreateSfIcon("chevron-right", 12.0, LiquidGlassTheme.PrimaryTextBrush);
            _todayBtn.Background = navBg;
            _todayBtnText.Foreground = LiquidGlassTheme.PrimaryTextBrush;

            RebuildCalendarGrid();
        }

        private void RebuildCalendarGrid()
        {
            if (_calGrid == null) return;
            _calGrid.Children.Clear();

            string monthTitle = _displayedMonth.ToString("MMMM yyyy", RuCulture);
            if (!string.IsNullOrEmpty(monthTitle))
            {
                monthTitle = char.ToUpper(monthTitle[0], RuCulture) + monthTitle.Substring(1);
            }
            if (_monthTitleText != null) _monthTitleText.Text = monthTitle;

            Brush muted = LiquidGlassTheme.MutedTextBrush;
            string[] days = new string[] { "ПН", "ВТ", "СР", "ЧТ", "ПТ", "СБ", "ВС" };
            for (int i = 0; i < 7; i++)
            {
                _calGrid.Children.Add(new TextBlock
                {
                    Text = days[i],
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = (i >= 5) ? _weekendHeaderBrush : muted,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 6)
                });
            }

            DateTime today = DateTime.Today;
            DateTime firstDay = new DateTime(_displayedMonth.Year, _displayedMonth.Month, 1);
            int offset = ((int)firstDay.DayOfWeek + 6) % 7;
            int daysInMonth = DateTime.DaysInMonth(_displayedMonth.Year, _displayedMonth.Month);
            bool isCurrentMonth = (_displayedMonth.Year == today.Year && _displayedMonth.Month == today.Month);

            for (int b = 0; b < offset; b++)
            {
                _calGrid.Children.Add(new Border { Width = 30, Height = 30 });
            }

            Brush primary = LiquidGlassTheme.PrimaryTextBrush;
            Brush secondary = LiquidGlassTheme.SecondaryTextBrush;

            for (int d = 1; d <= daysInMonth; d++)
            {
                bool isToday = isCurrentMonth && (d == today.Day);
                int dayOfWeekCol = (offset + d - 1) % 7;
                bool isWeekend = (dayOfWeekCol >= 5);

                Border dayPill = new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(15),
                    Background = isToday ? (Brush)LiquidGlassTheme.CreateAccentGradientBrush() : Brushes.Transparent,
                    Effect = isToday ? _todayGlowEffect : null,
                    Margin = new Thickness(1)
                };
                dayPill.Child = new TextBlock
                {
                    Text = d.ToString(CultureInfo.InvariantCulture),
                    FontSize = 12,
                    FontWeight = isToday ? FontWeights.Bold : FontWeights.Medium,
                    Foreground = isToday ? Brushes.White : (isWeekend ? secondary : primary),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };

                if (!isToday)
                {
                    dayPill.MouseEnter += delegate { dayPill.Background = LiquidGlassTheme.CreateHoverPillBrush(); };
                    dayPill.MouseLeave += delegate { dayPill.Background = Brushes.Transparent; };
                }

                _calGrid.Children.Add(dayPill);
            }
        }

        public void ShowAnimated()
        {
            _isClosing = false;
            DateTime today = DateTime.Today;
            _lastClockDay = today;
            _displayedMonth = new DateTime(today.Year, today.Month, 1);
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
            if (_card != null)
            {
                _card.BeginAnimation(UIElement.OpacityProperty, null);
                _card.Opacity = 0.0;
            }
            Show();
            Activate();

            if (_clockTimer == null)
            {
                _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
                _clockTimer.Tick += delegate
                {
                    if (!IsVisible) return;
                    DateTime now = DateTime.Now;
                    if (_bigTime != null) _bigTime.Text = now.ToString("HH:mm");
                    if (_bigDate != null) _bigDate.Text = FormatBigDate(now);
                    if (now.Date != _lastClockDay)
                    {
                        _lastClockDay = now.Date;
                        RebuildCalendarGrid();
                    }
                };
            }
            _clockTimer.Start();

            AnimationHelper.SpringSlideDownIn(_card, _translateTransform, _scaleTransform, -14.0, 240);
        }

        public void HideAnimated(Action onCompleted = null)
        {
            if (_clockTimer != null) _clockTimer.Stop();
            if (_isClosing || !IsVisible) return;
            _isClosing = true;
            AnimationHelper.SlideUpAndFadeOut(_card, _translateTransform, -12.0, 130, delegate
            {
                Hide();
                _isClosing = false;
                if (onCompleted != null) onCompleted();
            });
        }

        public void RefreshState()
        {
            ApplyThemeVisuals();
            DateTime now = DateTime.Now;
            _bigTime.Text = now.ToString("HH:mm");
            _bigDate.Text = FormatBigDate(now);
        }
    }
}
