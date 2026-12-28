using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MacOSTahoe
{
    /// <summary>
    /// Lightweight secondary-monitor menu bar. Does NOT register an AppBar, keyboard hook,
    /// or hot-corner timer — those remain exclusively owned by the primary TopBarWindow.
    /// </summary>
    public class SecondaryTopBarWindow : Window, IThemeRefreshable
    {
        private static readonly CultureInfo RuCulture = new CultureInfo("ru-RU");
        private static readonly Brush _barBottomRimBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(48, 255, 255, 255));
        private static readonly Brush _pillBgBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(26, 255, 255, 255));

        private ScreenInfo _monitor;
        private Border _rootBorder;
        private TextBlock _appText;
        private Border _spacePill;
        private TextBlock _spaceText;
        private TextBlock _clockText;
        private DispatcherTimer _pollTimer;

        public IntPtr MonitorHandle
        {
            get { return _monitor != null ? _monitor.HMonitor : IntPtr.Zero; }
        }

        public SecondaryTopBarWindow(ScreenInfo monitor)
        {
            _monitor = monitor;
            Title = "Tahoe Secondary TopBar";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            BuildUI();
            UpdateBoundsForMonitor(monitor);

            SourceInitialized += delegate
            {
                NativeMethods.MakeToolWindow(this, true);
            };

            _pollTimer = new DispatcherTimer();
            _pollTimer.Interval = TimeSpan.FromMilliseconds(1000);
            _pollTimer.Tick += OnPollTick;
            _pollTimer.Start();

            Closed += delegate
            {
                if (_pollTimer != null) _pollTimer.Stop();
            };

            RefreshContent();
        }

        private void BuildUI()
        {
            _rootBorder = new Border
            {
                BorderBrush = _barBottomRimBrush,
                BorderThickness = new Thickness(0, 0, 0, 1)
            };

            Grid grid = new Grid { Margin = new Thickness(12, 0, 12, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _appText = new TextBlock
            {
                Text = "Рабочий стол",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };
            _appText.MouseLeftButtonDown += delegate
            {
                if (ShellController.Instance != null) ShellController.Instance.ToggleWindowSwitcher();
            };
            left.Children.Add(_appText);

            _spacePill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = _pillBgBrush,
                Padding = new Thickness(7, 1, 7, 1),
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };
            _spaceText = new TextBlock
            {
                Text = "1",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };
            _spacePill.Child = _spaceText;
            _spacePill.MouseLeftButtonDown += delegate
            {
                if (ShellController.Instance != null) ShellController.Instance.ToggleWindowSwitcher();
            };
            left.Children.Add(_spacePill);

            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            _clockText = new TextBlock
            {
                Text = "",
                FontSize = 12.0,
                FontWeight = FontWeights.Medium,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };
            _clockText.MouseLeftButtonDown += delegate
            {
                if (ShellController.Instance != null) ShellController.Instance.ToggleCalendarPopup();
            };
            Grid.SetColumn(_clockText, 1);
            grid.Children.Add(_clockText);

            _rootBorder.Child = grid;
            Content = _rootBorder;
            ApplyThemeVisuals();
        }

        public void UpdateBoundsForMonitor(ScreenInfo monitor)
        {
            _monitor = monitor;
            if (monitor == null) return;
            Left = monitor.BoundsDip.Left;
            Top = monitor.BoundsDip.Top;
            Width = monitor.BoundsDip.Width;
            Height = 28.0;
        }

        public void ApplyThemeVisuals()
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            NativeMethods.EnableAcrylicBlur(this, dark ? 0xB81C1E26u : 0xCCEFF1F5u);
            _rootBorder.Background = LiquidGlassTheme.CreateFrozenBrush(
                dark ? Color.FromArgb(48, 22, 24, 32) : Color.FromArgb(72, 245, 247, 252));
            Brush fg = dark ? LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(240, 255, 255, 255))
                            : LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(24, 26, 32));
            _appText.Foreground = fg;
            _spaceText.Foreground = fg;
            _clockText.Foreground = fg;
            _rootBorder.BorderBrush = dark ? _barBottomRimBrush : LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(30, 0, 0, 0));
            _spacePill.Background = LiquidGlassTheme.CreateFrozenBrush(dark ? Color.FromArgb(28, 255, 255, 255) : Color.FromArgb(20, 0, 0, 0));
            if (_spacePill != null)
            {
                bool showPill = ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.ShowTopBarSpacePill;
                _spacePill.Visibility = showPill ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            if (ShellController.Instance == null || ShellController.Instance.IsCleanShutdown) return;
            bool shouldHide = _monitor != null && ScreenHelper.IsMonitorCoveredByFullscreen(_monitor.HMonitor);
            if (shouldHide)
            {
                if (IsVisible) Hide();
                return;
            }
            bool wantVisible = ShellController.Instance.Config != null &&
                               ShellController.Instance.Config.ShowTopBar &&
                               ShellController.Instance.Config.ShowSecondaryTopBars;
            if (wantVisible && !IsVisible) Show();
            if (IsVisible) RefreshContent();
        }

        public void RefreshContent()
        {
            ShellController sc = ShellController.Instance;
            if (sc != null)
            {
                string appName = !string.IsNullOrEmpty(sc.ActiveAppName) ? sc.ActiveAppName : "Рабочий стол";
                if (!string.Equals(_appText.Text, appName, StringComparison.Ordinal))
                {
                    _appText.Text = appName;
                }
                int spaceIdx = (sc.Config != null && sc.Config.CurrentSpaceIndex >= 0) ? sc.Config.CurrentSpaceIndex + 1 : 1;
                string spaceLabel = "Стол " + spaceIdx.ToString(CultureInfo.InvariantCulture);
                if (!string.Equals(_spaceText.Text, spaceLabel, StringComparison.Ordinal))
                {
                    _spaceText.Text = spaceLabel;
                }
            }
            if (_spacePill != null)
            {
                bool showPill = sc != null && sc.Config != null && sc.Config.ShowTopBarSpacePill;
                _spacePill.Visibility = showPill ? Visibility.Visible : Visibility.Collapsed;
            }
            _clockText.Text = DateTime.Now.ToString("ddd, d MMM HH:mm", RuCulture);
        }
    }
}
