using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using IOPath = System.IO.Path;
using WpfPath = System.Windows.Shapes.Path;

namespace MacOSTahoe
{
    public class DesktopWidgetsWindow : Window, IThemeRefreshable
    {
        private static readonly Brush _cpuRingBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(10, 132, 255));
        private static readonly Brush _ramRingBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(48, 209, 88));
        private static readonly Brush _diskRingBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(255, 159, 10));
        private static readonly Brush _monoRingDarkBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(165, 220, 225, 235));
        private static readonly Brush _monoRingLightBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(145, 70, 75, 88));

        private static readonly Brush _calRedBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(255, 69, 58));
        private static readonly Brush _noteHeaderBrush = LiquidGlassTheme.CreateFrozenLinearBrush(
            new Point(0, 0), new Point(1, 0),
            new GradientStop(Color.FromRgb(255, 214, 10), 0.0),
            new GradientStop(Color.FromRgb(255, 180, 0), 1.0));
        private static readonly Brush _noteHeaderInk = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(42, 30, 0));

        private static readonly Brush _ringTrackDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(46, 255, 255, 255));
        private static readonly Brush _ringTrackLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(30, 20, 26, 40));

        private static readonly Brush _noteWellDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(32, 0, 0, 0));
        private static readonly Brush _noteWellLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(145, 255, 255, 255));
        private static readonly CultureInfo _ruCulture = new CultureInfo("ru-RU");

        private StackPanel _rootStack;
        private readonly List<Border> _widgetCards = new List<Border>();
        private readonly List<Border> _cardSheens = new List<Border>();

        // Small Clock widget (160x160)
        private Line _hourHand;
        private Line _minuteHand;
        private TextBlock _digitalTimeText;
        private Ellipse _clockFaceBorder;
        private TextBlock _clockPeriodText;

        // Small Calendar widget (160x160)
        private TextBlock _calWeekdayText;
        private TextBlock _calDayText;
        private TextBlock _calMonthYearText;
        private TextBlock _calSubText;

        // Medium Activity Rings widget (332x160)
        private WpfPath _cpuArc;
        private Ellipse _cpuTrack;
        private TextBlock _cpuPctText;
        private TextBlock _cpuCapText;

        private WpfPath _ramArc;
        private Ellipse _ramTrack;
        private TextBlock _ramPctText;
        private TextBlock _ramCapText;

        private WpfPath _diskArc;
        private Ellipse _diskTrack;
        private TextBlock _diskPctText;
        private TextBlock _diskCapText;

        private TextBlock _activityHeaderText;

        // Medium Notes widget (332x160)
        private TextBlock _noteStatusText;
        private Border _noteWell;
        private TextBox _noteBox;

        private DispatcherTimer _timer;
        private DispatcherTimer _noteSaveTimer;
        private PerformanceCounter _cpuCounter;
        private bool _cpuCounterReady = false;
        private bool _lastDarkMode = true;
        private bool _isMonochromeFade = false;
        private bool _isHovered = false;
        private uint _selfPid = 0;

        public DesktopWidgetsWindow()
        {
            Title = "Tahoe Desktop Widgets";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = false;
            ShowInTaskbar = false;
            Width = 356;
            SizeToContent = SizeToContent.Height;
            Left = Math.Max(10, SystemParameters.PrimaryScreenWidth - Width - 18);
            Top = 44;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            try
            {
                using (Process self = Process.GetCurrentProcess()) _selfPid = (uint)self.Id;
            }
            catch { }

            _lastDarkMode = LiquidGlassTheme.IsDarkMode;
            BuildUI();

            MouseEnter += delegate
            {
                _isHovered = true;
                UpdateInactiveFadeState(true);
            };
            MouseLeave += delegate
            {
                _isHovered = false;
                UpdateInactiveFadeState(true);
            };

            SourceInitialized += delegate
            {
                NativeMethods.MakeToolWindow(this, false);
                NativeMethods.SendWindowToBottom(this);
            };

            Deactivated += delegate
            {
                NativeMethods.SendWindowToBottom(this);
            };

            Closed += delegate
            {
                if (_timer != null) _timer.Stop();
                if (_noteSaveTimer != null && _noteSaveTimer.IsEnabled)
                {
                    _noteSaveTimer.Stop();
                    if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
                }
                if (_cpuCounter != null)
                {
                    try { _cpuCounter.Dispose(); } catch { }
                    _cpuCounter = null;
                }
            };

            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromMilliseconds(900);
            _timer.Tick += OnTick;
            _timer.Start();
            RefreshTelemetry();
        }

        public void UpdateDimensionsForScreen()
        {
            try
            {
                Left = Math.Max(10, SystemParameters.PrimaryScreenWidth - Width - 18);
                Top = 44;
                NativeMethods.SendWindowToBottom(this);
            }
            catch { }
        }

        private Border CreateWidgetCard(UIElement child, double width, double height, double radius, Thickness margin, Thickness padding)
        {
            Border card = new Border
            {
                Width = width,
                Height = height,
                Margin = margin,
                CornerRadius = new CornerRadius(radius),
                Background = LiquidGlassTheme.CreateCardGlassBrush(false),
                BorderBrush = LiquidGlassTheme.CreateOuterHairlineBorderBrush(),
                BorderThickness = new Thickness(1),
                Effect = LiquidGlassTheme.CreateSoftShadow(20.0, 5.0, 0.36)
            };

            Grid clipHost = new Grid();
            clipHost.SizeChanged += delegate
            {
                double w = clipHost.ActualWidth;
                double h = clipHost.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), radius - 1.0, radius - 1.0);
                    if (clip.CanFreeze) clip.Freeze();
                    clipHost.Clip = clip;
                }
            };

            clipHost.Children.Add(LiquidGlassTheme.CreateInnerRimOverlay(new CornerRadius(radius)));

            Border sheen = new Border
            {
                Height = 28.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            clipHost.Children.Add(sheen);
            _cardSheens.Add(sheen);

            Border contentWrap = new Border
            {
                Padding = padding,
                Child = child
            };
            clipHost.Children.Add(contentWrap);

            card.Child = clipHost;
            _widgetCards.Add(card);
            return card;
        }

        private void BuildUI()
        {
            _rootStack = new StackPanel
            {
                Margin = new Thickness(12, 0, 12, 12)
            };

            // ROW 1: Two 160x160 Small Widgets (Clock + Calendar)
            StackPanel smallRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 12)
            };

            // Clock Small Widget (160x160)
            Grid clockContent = new Grid();
            clockContent.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            StackPanel clockCenter = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            Canvas dial = new Canvas { Width = 78, Height = 78, HorizontalAlignment = HorizontalAlignment.Center };
            _clockFaceBorder = new Ellipse
            {
                Width = 78,
                Height = 78,
                Stroke = LiquidGlassTheme.DividerBrush,
                StrokeThickness = 1.4
            };
            dial.Children.Add(_clockFaceBorder);

            for (int t = 0; t < 12; t++)
            {
                double ang = t * 30.0 * Math.PI / 180.0;
                double rOuter = 36.0;
                double rInner = (t % 3 == 0) ? 30.0 : 32.5;
                Line tick = new Line
                {
                    X1 = 39.0 + Math.Sin(ang) * rInner,
                    Y1 = 39.0 - Math.Cos(ang) * rInner,
                    X2 = 39.0 + Math.Sin(ang) * rOuter,
                    Y2 = 39.0 - Math.Cos(ang) * rOuter,
                    Stroke = LiquidGlassTheme.SecondaryTextBrush,
                    StrokeThickness = (t % 3 == 0) ? 1.8 : 1.0,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                };
                dial.Children.Add(tick);
            }

            _hourHand = new Line
            {
                X1 = 39.0,
                Y1 = 39.0,
                X2 = 39.0,
                Y2 = 20.0,
                Stroke = LiquidGlassTheme.PrimaryTextBrush,
                StrokeThickness = 2.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            _minuteHand = new Line
            {
                X1 = 39.0,
                Y1 = 39.0,
                X2 = 39.0,
                Y2 = 12.0,
                Stroke = LiquidGlassTheme.PrimaryTextBrush,
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            Ellipse centerDot = new Ellipse { Width = 6, Height = 6, Fill = _calRedBrush };
            Canvas.SetLeft(centerDot, 36.0);
            Canvas.SetTop(centerDot, 36.0);

            dial.Children.Add(_hourHand);
            dial.Children.Add(_minuteHand);
            dial.Children.Add(centerDot);
            clockCenter.Children.Add(dial);

            _digitalTimeText = new TextBlock
            {
                Text = DateTime.Now.ToString("HH:mm"),
                FontSize = 18.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            };
            clockCenter.Children.Add(_digitalTimeText);

            _clockPeriodText = new TextBlock
            {
                Text = "Местное время",
                FontSize = 9.5,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 1, 0, 0)
            };
            clockCenter.Children.Add(_clockPeriodText);
            clockContent.Children.Add(clockCenter);

            Border clockCard = CreateWidgetCard(clockContent, 160, 160, 22, new Thickness(0, 0, 12, 0), new Thickness(12));
            smallRow.Children.Add(clockCard);

            // Calendar Small Widget (160x160)
            StackPanel calStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            calStack.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (ShellController.Instance != null) ShellController.Instance.ToggleCalendarPopup();
            };

            _calWeekdayText = new TextBlock
            {
                Text = "СРЕДА",
                FontSize = 12.0,
                FontWeight = FontWeights.Bold,
                Foreground = _calRedBrush,
                Margin = new Thickness(2, 0, 0, 0)
            };
            calStack.Children.Add(_calWeekdayText);

            _calDayText = new TextBlock
            {
                Text = DateTime.Now.Day.ToString(CultureInfo.InvariantCulture),
                FontSize = 48.0,
                FontWeight = FontWeights.Light,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                Margin = new Thickness(0, -6, 0, 0)
            };
            calStack.Children.Add(_calDayText);

            _calMonthYearText = new TextBlock
            {
                Text = "",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                Margin = new Thickness(2, 2, 0, 0)
            };
            calStack.Children.Add(_calMonthYearText);

            _calSubText = new TextBlock
            {
                Text = "Нажмите для календаря",
                FontSize = 10.0,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                Margin = new Thickness(2, 8, 0, 0)
            };
            calStack.Children.Add(_calSubText);

            Border calCard = CreateWidgetCard(calStack, 160, 160, 22, new Thickness(0), new Thickness(16, 14, 14, 14));
            calCard.Cursor = Cursors.Hand;
            smallRow.Children.Add(calCard);

            _rootStack.Children.Add(smallRow);

            // ROW 2: Medium Activity / System Rings Card (332x160)
            StackPanel activityStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _activityHeaderText = new TextBlock
            {
                Text = "Активность системы",
                FontSize = 12.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                Margin = new Thickness(2, 0, 0, 10)
            };
            activityStack.Children.Add(_activityHeaderText);

            Grid ringsGrid = new Grid();
            ringsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ringsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ringsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            UIElement cpuRing = CreateCircularRingWidget("CPU", _cpuRingBrush, out _cpuTrack, out _cpuArc, out _cpuPctText, out _cpuCapText);
            Grid.SetColumn(cpuRing, 0);
            ringsGrid.Children.Add(cpuRing);

            UIElement ramRing = CreateCircularRingWidget("ОЗУ", _ramRingBrush, out _ramTrack, out _ramArc, out _ramPctText, out _ramCapText);
            Grid.SetColumn(ramRing, 1);
            ringsGrid.Children.Add(ramRing);

            UIElement diskRing = CreateCircularRingWidget("Диск C:", _diskRingBrush, out _diskTrack, out _diskArc, out _diskPctText, out _diskCapText);
            Grid.SetColumn(diskRing, 2);
            ringsGrid.Children.Add(diskRing);

            activityStack.Children.Add(ringsGrid);

            Border activityCard = CreateWidgetCard(activityStack, 332, 160, 22, new Thickness(0, 0, 0, 12), new Thickness(16, 14, 16, 14));
            _rootStack.Children.Add(activityCard);

            // ROW 3: Medium Notes Card with warm amber-gold header strip (332x160)
            Grid noteLayout = new Grid();
            noteLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            noteLayout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Border noteHeaderBar = new Border
            {
                Background = _noteHeaderBrush,
                Padding = new Thickness(14, 0, 14, 0)
            };
            Grid noteHeaderGrid = new Grid();
            noteHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            noteHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock noteTitle = new TextBlock
            {
                Text = "Заметки",
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Foreground = _noteHeaderInk,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(noteTitle, 0);
            noteHeaderGrid.Children.Add(noteTitle);

            _noteStatusText = new TextBlock
            {
                Text = "Автосохранение",
                FontSize = 10.0,
                Foreground = _noteHeaderInk,
                Opacity = 0.72,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_noteStatusText, 1);
            noteHeaderGrid.Children.Add(_noteStatusText);
            noteHeaderBar.Child = noteHeaderGrid;
            Grid.SetRow(noteHeaderBar, 0);
            noteLayout.Children.Add(noteHeaderBar);

            string initialNote = "";
            if (ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.QuickNoteText != null)
            {
                initialNote = ShellController.Instance.Config.QuickNoteText;
            }

            _noteWell = new Border
            {
                Margin = new Thickness(10, 8, 10, 10),
                CornerRadius = new CornerRadius(12),
                Background = LiquidGlassTheme.IsDarkMode ? _noteWellDark : _noteWellLight,
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1)
            };
            _noteBox = new TextBox
            {
                Text = initialNote,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                CaretBrush = LiquidGlassTheme.PrimaryTextBrush,
                SelectionBrush = LiquidGlassTheme.AccentBlueBrush,
                FontSize = 12.0,
                Padding = new Thickness(10, 7, 10, 7)
            };
            _noteBox.TextChanged += delegate
            {
                if (ShellController.Instance == null || ShellController.Instance.Config == null) return;
                ShellController.Instance.Config.QuickNoteText = _noteBox.Text;
                if (_noteStatusText != null) _noteStatusText.Text = "Сохранение...";
                if (_noteSaveTimer == null)
                {
                    _noteSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(550) };
                    _noteSaveTimer.Tick += delegate
                    {
                        _noteSaveTimer.Stop();
                        if (ShellController.Instance != null) ShellController.Instance.SaveConfig();
                        if (_noteStatusText != null) _noteStatusText.Text = "Сохранено";
                    };
                }
                _noteSaveTimer.Stop();
                _noteSaveTimer.Start();
            };
            _noteWell.Child = _noteBox;
            Grid.SetRow(_noteWell, 1);
            noteLayout.Children.Add(_noteWell);

            Border noteCard = CreateWidgetCard(noteLayout, 332, 160, 22, new Thickness(0), new Thickness(0));
            _rootStack.Children.Add(noteCard);

            Content = _rootStack;
        }

        private UIElement CreateCircularRingWidget(
            string caption,
            Brush ringBrush,
            out Ellipse trackOut,
            out WpfPath arcOut,
            out TextBlock pctOut,
            out TextBlock capOut)
        {
            StackPanel sp = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            Grid ringHost = new Grid { Width = 72, Height = 72, HorizontalAlignment = HorizontalAlignment.Center };
            trackOut = new Ellipse
            {
                Width = 66,
                Height = 66,
                Stroke = LiquidGlassTheme.IsDarkMode ? _ringTrackDark : _ringTrackLight,
                StrokeThickness = 6.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            ringHost.Children.Add(trackOut);

            arcOut = new WpfPath
            {
                Stroke = ringBrush,
                StrokeThickness = 6.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Data = BuildArcGeometry(36.0, 36.0, 29.75, 0.05)
            };
            ringHost.Children.Add(arcOut);

            pctOut = new TextBlock
            {
                Text = "0%",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            ringHost.Children.Add(pctOut);

            sp.Children.Add(ringHost);

            capOut = new TextBlock
            {
                Text = caption,
                FontSize = 11.0,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0)
            };
            sp.Children.Add(capOut);
            return sp;
        }

        private static Geometry BuildArcGeometry(double cx, double cy, double radius, double ratio01)
        {
            double clamped = ratio01;
            if (clamped < 0.01) clamped = 0.01;
            if (clamped > 0.999) clamped = 0.999;

            double angleRad = clamped * 2.0 * Math.PI;
            double startX = cx;
            double startY = cy - radius;
            double endX = cx + Math.Sin(angleRad) * radius;
            double endY = cy - Math.Cos(angleRad) * radius;
            bool isLarge = clamped > 0.5;

            PathFigure fig = new PathFigure { StartPoint = new Point(startX, startY), IsClosed = false };
            fig.Segments.Add(new ArcSegment(
                new Point(endX, endY),
                new Size(radius, radius),
                0.0,
                isLarge,
                SweepDirection.Clockwise,
                true));
            PathGeometry geom = new PathGeometry();
            geom.Figures.Add(fig);
            if (geom.CanFreeze) geom.Freeze();
            return geom;
        }

        public void RefreshFavorites()
        {
            // Favorites moved into streamlined Tahoe modular widget grid; kept for ShellController compatibility.
        }

        public void ApplyThemeVisuals()
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            _lastDarkMode = dark;

            Brush specRim = LiquidGlassTheme.CreateOuterHairlineBorderBrush();
            Brush topSheen = LiquidGlassTheme.CreateTopSheenBrush();
            for (int i = 0; i < _widgetCards.Count; i++)
            {
                _widgetCards[i].Background = WallpaperVibrancyHelper.CreateBackdropBrushForElement(_widgetCards[i], dark, 0.88);
                _widgetCards[i].BorderBrush = specRim;
            }
            for (int i = 0; i < _cardSheens.Count; i++)
            {
                _cardSheens[i].Background = topSheen;
            }

            if (_digitalTimeText != null) _digitalTimeText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_clockPeriodText != null) _clockPeriodText.Foreground = LiquidGlassTheme.MutedTextBrush;
            if (_clockFaceBorder != null) _clockFaceBorder.Stroke = LiquidGlassTheme.DividerBrush;
            if (_hourHand != null) _hourHand.Stroke = LiquidGlassTheme.PrimaryTextBrush;
            if (_minuteHand != null) _minuteHand.Stroke = LiquidGlassTheme.PrimaryTextBrush;

            if (_calDayText != null) _calDayText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_calMonthYearText != null) _calMonthYearText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            if (_calSubText != null) _calSubText.Foreground = LiquidGlassTheme.MutedTextBrush;

            if (_activityHeaderText != null) _activityHeaderText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            Brush track = dark ? _ringTrackDark : _ringTrackLight;
            if (_cpuTrack != null) _cpuTrack.Stroke = track;
            if (_ramTrack != null) _ramTrack.Stroke = track;
            if (_diskTrack != null) _diskTrack.Stroke = track;
            if (_cpuPctText != null) _cpuPctText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_ramPctText != null) _ramPctText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_diskPctText != null) _diskPctText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_cpuCapText != null) _cpuCapText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            if (_ramCapText != null) _ramCapText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            if (_diskCapText != null) _diskCapText.Foreground = LiquidGlassTheme.SecondaryTextBrush;

            if (_noteWell != null)
            {
                _noteWell.Background = dark ? _noteWellDark : _noteWellLight;
                _noteWell.BorderBrush = LiquidGlassTheme.DividerBrush;
            }
            if (_noteBox != null)
            {
                _noteBox.Foreground = LiquidGlassTheme.PrimaryTextBrush;
                _noteBox.CaretBrush = LiquidGlassTheme.PrimaryTextBrush;
            }

            UpdateInactiveFadeState(true);
        }

        private void UpdateInactiveFadeState(bool force)
        {
            bool enableFade = ShellController.Instance == null ||
                              ShellController.Instance.Config == null ||
                              ShellController.Instance.Config.WidgetMonochromeWhenInactive;

            bool externalForeground = false;
            if (enableFade && !_isHovered)
            {
                try
                {
                    IntPtr fg = NativeMethods.GetForegroundWindow();
                    if (fg != IntPtr.Zero && !NativeMethods.IsDesktopWindow(fg))
                    {
                        uint pid;
                        NativeMethods.GetWindowThreadProcessId(fg, out pid);
                        if (pid != _selfPid && _selfPid != 0)
                        {
                            string cls = NativeMethods.GetClassNameSafe(fg);
                            if (cls != "Progman" && cls != "WorkerW" && cls != "Shell_TrayWnd" && cls != "Shell_SecondaryTrayWnd")
                            {
                                externalForeground = true;
                            }
                        }
                    }
                }
                catch { }
            }

            if (!force && externalForeground == _isMonochromeFade) return;
            _isMonochromeFade = externalForeground;

            bool dark = LiquidGlassTheme.IsDarkMode;
            if (_rootStack != null)
            {
                AnimationHelper.AnimateOpacity(_rootStack, externalForeground ? 0.58 : 1.0, 220);
            }
            Brush mono = dark ? _monoRingDarkBrush : _monoRingLightBrush;
            if (_cpuArc != null) _cpuArc.Stroke = externalForeground ? mono : _cpuRingBrush;
            if (_ramArc != null) _ramArc.Stroke = externalForeground ? mono : _ramRingBrush;
            if (_diskArc != null) _diskArc.Stroke = externalForeground ? mono : _diskRingBrush;
            if (_calWeekdayText != null) _calWeekdayText.Foreground = externalForeground ? LiquidGlassTheme.SecondaryTextBrush : _calRedBrush;
        }

        private double SampleCpuPercent()
        {
            try
            {
                if (_cpuCounter == null)
                {
                    _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total", true);
                    _cpuCounter.NextValue();
                    _cpuCounterReady = true;
                    return 8.0;
                }
                if (_cpuCounterReady)
                {
                    return Math.Max(0.0, Math.Min(100.0, _cpuCounter.NextValue()));
                }
            }
            catch { }
            return 0.0;
        }

        public void RefreshTelemetry()
        {
            if (LiquidGlassTheme.IsDarkMode != _lastDarkMode)
            {
                ApplyThemeVisuals();
            }

            DateTime now = DateTime.Now;
            if (_digitalTimeText != null) _digitalTimeText.Text = now.ToString("HH:mm");

            double hourAngle = ((now.Hour % 12) + now.Minute / 60.0) * 30.0 * Math.PI / 180.0;
            double minAngle = (now.Minute + now.Second / 60.0) * 6.0 * Math.PI / 180.0;
            if (_hourHand != null)
            {
                _hourHand.X2 = 39.0 + Math.Sin(hourAngle) * 19.0;
                _hourHand.Y2 = 39.0 - Math.Cos(hourAngle) * 19.0;
            }
            if (_minuteHand != null)
            {
                _minuteHand.X2 = 39.0 + Math.Sin(minAngle) * 26.5;
                _minuteHand.Y2 = 39.0 - Math.Cos(minAngle) * 26.5;
            }

            if (_calWeekdayText != null)
            {
                _calWeekdayText.Text = now.ToString("dddd", _ruCulture).ToUpper(_ruCulture);
            }
            if (_calDayText != null) _calDayText.Text = now.Day.ToString(CultureInfo.InvariantCulture);
            if (_calMonthYearText != null)
            {
                string m = now.ToString("MMMM yyyy", _ruCulture);
                if (!string.IsNullOrEmpty(m)) m = char.ToUpper(m[0], _ruCulture) + m.Substring(1);
                _calMonthYearText.Text = m;
            }

            double cpuPct = SampleCpuPercent();
            if (_cpuArc != null) _cpuArc.Data = BuildArcGeometry(36.0, 36.0, 29.75, cpuPct / 100.0);
            if (_cpuPctText != null) _cpuPctText.Text = string.Format("{0:0}%", cpuPct);

            NativeMethods.MEMORYSTATUSEX mem = new NativeMethods.MEMORYSTATUSEX();
            mem.dwLength = (uint)Marshal.SizeOf(mem);
            if (NativeMethods.GlobalMemoryStatusEx(ref mem))
            {
                double ramPct = mem.dwMemoryLoad;
                if (_ramArc != null) _ramArc.Data = BuildArcGeometry(36.0, 36.0, 29.75, ramPct / 100.0);
                if (_ramPctText != null) _ramPctText.Text = string.Format("{0:0}%", ramPct);
            }

            try
            {
                string sysRoot = IOPath.GetPathRoot(Environment.SystemDirectory);
                if (string.IsNullOrEmpty(sysRoot)) sysRoot = "C:\\";
                DriveInfo di = new DriveInfo(sysRoot);
                if (di.IsReady && di.TotalSize > 0)
                {
                    double usedPct = ((double)(di.TotalSize - di.AvailableFreeSpace) / (double)di.TotalSize) * 100.0;
                    if (_diskArc != null) _diskArc.Data = BuildArcGeometry(36.0, 36.0, 29.75, usedPct / 100.0);
                    if (_diskPctText != null) _diskPctText.Text = string.Format("{0:0}%", usedPct);
                }
            }
            catch { }

            UpdateInactiveFadeState(false);
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!IsVisible) return;
            if (!IsActive) NativeMethods.SendWindowToBottom(this);
            RefreshTelemetry();
        }
    }
}
