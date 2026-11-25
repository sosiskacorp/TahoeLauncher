using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IOPath = System.IO.Path;

namespace MacOSTahoe
{
    public class DesktopWidgetsWindow : Window
    {
        private static readonly Brush _ramAccentBrush = CreateFrozenLinearBrush(
            Color.FromRgb(48, 162, 255), Color.FromRgb(10, 132, 255));
        private static readonly Brush _diskAccentBrush = CreateFrozenLinearBrush(
            Color.FromRgb(64, 224, 108), Color.FromRgb(48, 209, 88));
        private static readonly Brush _appsAccentBrush = CreateFrozenLinearBrush(
            Color.FromRgb(212, 118, 255), Color.FromRgb(191, 90, 242));

        private static readonly Brush _ramIconBrush = CreateFrozenBrush(Color.FromRgb(10, 132, 255));
        private static readonly Brush _diskIconBrush = CreateFrozenBrush(Color.FromRgb(48, 209, 88));
        private static readonly Brush _appsIconBrush = CreateFrozenBrush(Color.FromRgb(191, 90, 242));
        private static readonly Brush _goldBrush = CreateFrozenBrush(Color.FromRgb(255, 204, 0));

        private static readonly Brush _trackBrushDark = CreateFrozenBrush(Color.FromArgb(44, 255, 255, 255));
        private static readonly Brush _trackBrushLight = CreateFrozenBrush(Color.FromArgb(34, 20, 26, 40));

        private static readonly Brush _noteWellDark = CreateFrozenBrush(Color.FromArgb(36, 0, 0, 0));
        private static readonly Brush _noteWellLight = CreateFrozenBrush(Color.FromArgb(145, 255, 255, 255));

        private static readonly CultureInfo _ruCulture = new CultureInfo("ru-RU");

        private readonly List<Border> _widgetCards = new List<Border>();
        private readonly List<Border> _cardSheens = new List<Border>();

        private TextBlock _timeText;
        private TextBlock _dateText;
        private Border _settingsChip;
        private TextBlock _settingsChipText;

        private Border _ramTrack;
        private Border _ramFillBar;
        private TextBlock _ramTitleText;
        private TextBlock _ramLabel;

        private Border _diskTrack;
        private Border _diskFillBar;
        private TextBlock _diskTitleText;
        private TextBlock _diskLabel;

        private Border _appsTrack;
        private Border _appsFillBar;
        private TextBlock _appsTitleText;
        private TextBlock _appsLabel;

        private TextBlock _favTitleText;
        private Border _allAppsPill;
        private TextBlock _allAppsText;
        private WrapPanel _favWrap;

        private TextBlock _noteTitleText;
        private TextBlock _noteStatusText;
        private Border _noteWell;
        private TextBox _noteBox;

        private DispatcherTimer _timer;
        private DispatcherTimer _noteSaveTimer;

        private double _lastRamBarWidth = -1.0;
        private double _lastDiskBarWidth = -1.0;
        private double _lastAppsBarWidth = -1.0;
        private bool _lastDarkMode = true;

        public DesktopWidgetsWindow()
        {
            Title = "Tahoe Desktop Widgets";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = false;
            ShowInTaskbar = false;
            Width = 346;
            SizeToContent = SizeToContent.Height;
            Left = Math.Max(10, SystemParameters.PrimaryScreenWidth - Width - 18);
            Top = 44;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            _lastDarkMode = LiquidGlassTheme.IsDarkMode;
            BuildUI();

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
            };

            _timer = new DispatcherTimer();
            _timer.Interval = TimeSpan.FromSeconds(2);
            _timer.Tick += OnTick;
            _timer.Start();
            RefreshTelemetry();
        }

        private static Brush CreateFrozenBrush(Color color)
        {
            SolidColorBrush b = new SolidColorBrush(color);
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        private static Brush CreateFrozenLinearBrush(Color c1, Color c2)
        {
            LinearGradientBrush b = new LinearGradientBrush();
            b.StartPoint = new Point(0, 0);
            b.EndPoint = new Point(1, 0);
            b.GradientStops.Add(new GradientStop(c1, 0.0));
            b.GradientStops.Add(new GradientStop(c2, 1.0));
            if (b.CanFreeze) b.Freeze();
            return b;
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

        private static string FormatLocalizedDate(DateTime now)
        {
            string raw = now.ToString("dddd, d MMMM", _ruCulture);
            if (string.IsNullOrEmpty(raw)) return raw;
            return char.ToUpper(raw[0], _ruCulture) + raw.Substring(1);
        }

        private void BuildUI()
        {
            StackPanel root = new StackPanel();

            // WIDGET 1: Clock & System Telemetry Card
            StackPanel clockStack = new StackPanel();
            Border clockCard = CreateWidgetCard(clockStack);
            clockCard.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            Grid headerRow = new Grid();
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _timeText = new TextBlock
            {
                Text = DateTime.Now.ToString("HH:mm"),
                FontSize = 38,
                FontWeight = FontWeights.Light,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            };
            Grid.SetColumn(_timeText, 0);
            headerRow.Children.Add(_timeText);

            _settingsChip = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 5, 10, 5),
                VerticalAlignment = VerticalAlignment.Top,
                Cursor = Cursors.Hand,
                ToolTip = "Открыть Настройки лаунчера"
            };
            StackPanel settingsChipContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement settingsIcon = LiquidGlassTheme.CreateSfIcon("settings", 12.0, LiquidGlassTheme.PrimaryTextBrush);
            FrameworkElement settingsIconFe = settingsIcon as FrameworkElement;
            if (settingsIconFe != null) settingsIconFe.Margin = new Thickness(0, 0, 5, 0);
            settingsChipContent.Children.Add(settingsIcon);
            _settingsChipText = new TextBlock
            {
                Text = "Лаунчер",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            settingsChipContent.Children.Add(_settingsChipText);
            _settingsChip.Child = settingsChipContent;

            _settingsChip.MouseEnter += delegate
            {
                _settingsChip.Background = LiquidGlassTheme.CreateHoverPillBrush();
            };
            _settingsChip.MouseLeave += delegate
            {
                _settingsChip.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            };
            _settingsChip.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (ShellController.Instance != null) ShellController.Instance.ShowLauncherSettings();
            };
            Grid.SetColumn(_settingsChip, 1);
            headerRow.Children.Add(_settingsChip);
            clockStack.Children.Add(headerRow);

            _dateText = new TextBlock
            {
                Text = FormatLocalizedDate(DateTime.Now),
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                Margin = new Thickness(1, 0, 0, 12)
            };
            clockStack.Children.Add(_dateText);

            clockStack.Children.Add(CreateMetricBar(
                "memory", _ramIconBrush, "Память ОЗУ",
                out _ramTitleText, out _ramLabel, out _ramTrack, out _ramFillBar, _ramAccentBrush));
            clockStack.Children.Add(CreateMetricBar(
                "disk", _diskIconBrush, "Диск C:",
                out _diskTitleText, out _diskLabel, out _diskTrack, out _diskFillBar, _diskAccentBrush));
            clockStack.Children.Add(CreateMetricBar(
                "windows", _appsIconBrush, "Активные окна",
                out _appsTitleText, out _appsLabel, out _appsTrack, out _appsFillBar, _appsAccentBrush));

            root.Children.Add(clockCard);

            // WIDGET 2: Quick Launch / Favorites Card
            StackPanel favStack = new StackPanel();
            Border favCard = CreateWidgetCard(favStack);

            Grid favHeader = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            favHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            favHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel favTitleRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement starIcon = LiquidGlassTheme.CreateSfIcon("star-filled", 13.0, _goldBrush);
            FrameworkElement starFe = starIcon as FrameworkElement;
            if (starFe != null) starFe.Margin = new Thickness(0, 0, 6, 0);
            favTitleRow.Children.Add(starIcon);

            _favTitleText = new TextBlock
            {
                Text = "Быстрый запуск",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            favTitleRow.Children.Add(_favTitleText);
            Grid.SetColumn(favTitleRow, 0);
            favHeader.Children.Add(favTitleRow);

            _allAppsPill = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = Brushes.Transparent,
                Padding = new Thickness(7, 3, 6, 3),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel allAppsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _allAppsText = new TextBlock
            {
                Text = "Все",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.AccentBlueBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            allAppsRow.Children.Add(_allAppsText);
            UIElement chevronIcon = LiquidGlassTheme.CreateSfIcon("chevron-right", 11.0, LiquidGlassTheme.AccentBlueBrush);
            FrameworkElement chevFe = chevronIcon as FrameworkElement;
            if (chevFe != null) chevFe.Margin = new Thickness(3, 1, 0, 0);
            allAppsRow.Children.Add(chevronIcon);
            _allAppsPill.Child = allAppsRow;
            _allAppsPill.MouseEnter += delegate { _allAppsPill.Background = LiquidGlassTheme.CreateHoverPillBrush(); };
            _allAppsPill.MouseLeave += delegate { _allAppsPill.Background = Brushes.Transparent; };
            _allAppsPill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (ShellController.Instance != null) ShellController.Instance.ToggleLaunchpad();
            };
            Grid.SetColumn(_allAppsPill, 1);
            favHeader.Children.Add(_allAppsPill);
            favStack.Children.Add(favHeader);

            _favWrap = new WrapPanel();
            favStack.Children.Add(_favWrap);
            root.Children.Add(favCard);

            // WIDGET 3: Quick Notes Card
            StackPanel noteStack = new StackPanel();
            Border noteCard = CreateWidgetCard(noteStack);

            Grid noteHeader = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            noteHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            noteHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel noteTitleRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement noteIcon = LiquidGlassTheme.CreateSfIcon("note", 13.0, _goldBrush);
            FrameworkElement noteFe = noteIcon as FrameworkElement;
            if (noteFe != null) noteFe.Margin = new Thickness(0, 0, 6, 0);
            noteTitleRow.Children.Add(noteIcon);

            _noteTitleText = new TextBlock
            {
                Text = "Заметки рабочего стола",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            noteTitleRow.Children.Add(_noteTitleText);
            Grid.SetColumn(noteTitleRow, 0);
            noteHeader.Children.Add(noteTitleRow);

            _noteStatusText = new TextBlock
            {
                Text = "Автосохранение",
                FontSize = 10.0,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_noteStatusText, 1);
            noteHeader.Children.Add(_noteStatusText);
            noteStack.Children.Add(noteHeader);

            string initialNote = "";
            if (ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.QuickNoteText != null)
            {
                initialNote = ShellController.Instance.Config.QuickNoteText;
            }

            _noteWell = new Border
            {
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
                Height = 84,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                CaretBrush = LiquidGlassTheme.PrimaryTextBrush,
                SelectionBrush = LiquidGlassTheme.AccentBlueBrush,
                FontSize = 12,
                Padding = new Thickness(10, 8, 10, 8)
            };
            _noteBox.TextChanged += delegate
            {
                if (ShellController.Instance == null || ShellController.Instance.Config == null) return;
                ShellController.Instance.Config.QuickNoteText = _noteBox.Text;
                if (_noteStatusText != null) _noteStatusText.Text = "Сохранение...";
                if (_noteSaveTimer == null)
                {
                    _noteSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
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
            noteStack.Children.Add(_noteWell);
            root.Children.Add(noteCard);

            Content = root;
            RefreshFavorites();
        }

        private Border CreateWidgetCard(UIElement innerContent)
        {
            const double cardRadius = 22.0;

            Border card = new Border
            {
                Margin = new Thickness(10, 5, 10, 7),
                CornerRadius = new CornerRadius(cardRadius),
                Background = LiquidGlassTheme.CreateCardGlassBrush(false),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Effect = LiquidGlassTheme.CreateSoftShadow(22.0, 6.0, 0.42)
            };

            Grid clippedHost = new Grid();
            clippedHost.SizeChanged += delegate
            {
                double w = clippedHost.ActualWidth;
                double h = clippedHost.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), cardRadius - 1.0, cardRadius - 1.0);
                    if (clip.CanFreeze) clip.Freeze();
                    clippedHost.Clip = clip;
                }
            };

            Border topSheen = new Border
            {
                Height = 32.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            clippedHost.Children.Add(topSheen);

            Border pad = new Border
            {
                Padding = new Thickness(15, 13, 15, 13),
                Child = innerContent
            };
            clippedHost.Children.Add(pad);

            card.Child = clippedHost;
            _widgetCards.Add(card);
            _cardSheens.Add(topSheen);
            return card;
        }

        private FrameworkElement CreateMetricBar(
            string sfIconName,
            Brush iconBrush,
            string title,
            out TextBlock titleBlock,
            out TextBlock valBlock,
            out Border trackBorder,
            out Border fillBorder,
            Brush fillBrush)
        {
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 4, 0, 5) };

            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement icon = LiquidGlassTheme.CreateSfIcon(sfIconName, 12.0, iconBrush);
            FrameworkElement iconFe = icon as FrameworkElement;
            if (iconFe != null) iconFe.Margin = new Thickness(0, 0, 6, 0);
            titleRow.Children.Add(icon);

            titleBlock = new TextBlock
            {
                Text = title,
                FontSize = 11.5,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleRow.Children.Add(titleBlock);
            Grid.SetColumn(titleRow, 0);
            row.Children.Add(titleRow);

            valBlock = new TextBlock
            {
                Text = "0%",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(valBlock, 1);
            row.Children.Add(valBlock);
            sp.Children.Add(row);

            trackBorder = new Border
            {
                Height = 6.5,
                CornerRadius = new CornerRadius(3.25),
                Background = LiquidGlassTheme.IsDarkMode ? _trackBrushDark : _trackBrushLight,
                Margin = new Thickness(0, 4, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            fillBorder = new Border
            {
                Height = 6.5,
                Width = 10.0,
                CornerRadius = new CornerRadius(3.25),
                Background = fillBrush,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            trackBorder.Child = fillBorder;
            sp.Children.Add(trackBorder);
            return sp;
        }

        public void ApplyThemeVisuals()
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            _lastDarkMode = dark;

            Brush cardBg = LiquidGlassTheme.CreateCardGlassBrush(false);
            Brush specRim = LiquidGlassTheme.CreateSpecularBorderBrush();
            Brush topSheen = LiquidGlassTheme.CreateTopSheenBrush();

            for (int i = 0; i < _widgetCards.Count; i++)
            {
                _widgetCards[i].Background = cardBg;
                _widgetCards[i].BorderBrush = specRim;
            }
            for (int i = 0; i < _cardSheens.Count; i++)
            {
                _cardSheens[i].Background = topSheen;
            }

            if (_timeText != null) _timeText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_dateText != null) _dateText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            if (_settingsChip != null)
            {
                _settingsChip.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _settingsChip.BorderBrush = LiquidGlassTheme.DividerBrush;
                StackPanel contentPanel = _settingsChip.Child as StackPanel;
                if (contentPanel != null && contentPanel.Children.Count > 0)
                {
                    UIElement settingsIco = LiquidGlassTheme.CreateSfIcon("settings", 12.0, LiquidGlassTheme.PrimaryTextBrush);
                    FrameworkElement fe = settingsIco as FrameworkElement;
                    if (fe != null) fe.Margin = new Thickness(0, 0, 5, 0);
                    contentPanel.Children.RemoveAt(0);
                    contentPanel.Children.Insert(0, settingsIco);
                }
            }
            if (_settingsChipText != null) _settingsChipText.Foreground = LiquidGlassTheme.PrimaryTextBrush;

            if (_ramTitleText != null) _ramTitleText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            if (_ramLabel != null) _ramLabel.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_ramTrack != null) _ramTrack.Background = dark ? _trackBrushDark : _trackBrushLight;

            if (_diskTitleText != null) _diskTitleText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            if (_diskLabel != null) _diskLabel.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_diskTrack != null) _diskTrack.Background = dark ? _trackBrushDark : _trackBrushLight;

            if (_appsTitleText != null) _appsTitleText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            if (_appsLabel != null) _appsLabel.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_appsTrack != null) _appsTrack.Background = dark ? _trackBrushDark : _trackBrushLight;

            if (_favTitleText != null) _favTitleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_allAppsText != null) _allAppsText.Foreground = LiquidGlassTheme.AccentBlueBrush;
            if (_noteTitleText != null) _noteTitleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_noteStatusText != null) _noteStatusText.Foreground = LiquidGlassTheme.MutedTextBrush;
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

            RefreshFavorites();
        }

        public void RefreshFavorites()
        {
            if (_favWrap == null) return;
            _favWrap.Children.Clear();

            int shown = 0;
            if (ShellController.Instance != null &&
                ShellController.Instance.Config != null &&
                ShellController.Instance.Config.FavoriteApps != null &&
                ShellController.Instance.InstalledApps != null)
            {
                List<string> favs = ShellController.Instance.Config.FavoriteApps;
                List<AppCatalogEntry> catalog = ShellController.Instance.InstalledApps;

                for (int i = 0; i < favs.Count && shown < 6; i++)
                {
                    string favTitle = favs[i];
                    if (string.IsNullOrEmpty(favTitle)) continue;
                    AppCatalogEntry matched = null;
                    for (int j = 0; j < catalog.Count; j++)
                    {
                        if (catalog[j] == null || string.IsNullOrEmpty(catalog[j].Title)) continue;
                        if (string.Equals(catalog[j].Title, favTitle, StringComparison.OrdinalIgnoreCase) ||
                            catalog[j].Title.IndexOf(favTitle, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            matched = catalog[j];
                            break;
                        }
                    }
                    if (matched == null) continue;

                    AppCatalogEntry cap = matched;
                    ScaleTransform chipScale = new ScaleTransform(1.0, 1.0);
                    TranslateTransform chipLift = new TranslateTransform(0.0, 0.0);
                    TransformGroup chipTransform = new TransformGroup();
                    chipTransform.Children.Add(chipScale);
                    chipTransform.Children.Add(chipLift);

                    Border chip = new Border
                    {
                        Width = 92,
                        Height = 70,
                        Margin = new Thickness(3),
                        CornerRadius = new CornerRadius(14),
                        Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                        BorderBrush = LiquidGlassTheme.DividerBrush,
                        BorderThickness = new Thickness(1),
                        Cursor = Cursors.Hand,
                        ToolTip = "Открыть " + cap.Title,
                        RenderTransformOrigin = new Point(0.5, 0.5),
                        RenderTransform = chipTransform
                    };

                    StackPanel sp = new StackPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Image img = new Image
                    {
                        Source = cap.IconSource ?? (ShellController.Instance != null ? ShellController.Instance.GetIcon("finder.png") : null),
                        Width = 30,
                        Height = 30
                    };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    sp.Children.Add(img);
                    sp.Children.Add(new TextBlock
                    {
                        Text = cap.Title,
                        FontSize = 10.5,
                        FontWeight = FontWeights.Medium,
                        Foreground = LiquidGlassTheme.PrimaryTextBrush,
                        TextAlignment = TextAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxWidth = 82,
                        Margin = new Thickness(0, 5, 0, 0)
                    });
                    chip.Child = sp;

                    chip.MouseEnter += delegate
                    {
                        chip.Background = LiquidGlassTheme.CreateHoverPillBrush();
                        chip.BorderBrush = LiquidGlassTheme.AccentBlueBrush;
                        AnimationHelper.AnimateScale(chipScale, 1.05, 160);
                        DoubleAnimation liftAnim = new DoubleAnimation
                        {
                            To = -2.5,
                            Duration = TimeSpan.FromMilliseconds(160),
                            EasingFunction = AnimationHelper.SpringEaseOut
                        };
                        chipLift.BeginAnimation(TranslateTransform.YProperty, liftAnim);
                    };
                    chip.MouseLeave += delegate
                    {
                        chip.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                        chip.BorderBrush = LiquidGlassTheme.DividerBrush;
                        AnimationHelper.AnimateScale(chipScale, 1.0, 160);
                        DoubleAnimation dropAnim = new DoubleAnimation
                        {
                            To = 0.0,
                            Duration = TimeSpan.FromMilliseconds(160),
                            EasingFunction = AnimationHelper.DefaultEaseOut
                        };
                        chipLift.BeginAnimation(TranslateTransform.YProperty, dropAnim);
                    };
                    chip.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        AnimationHelper.AnimateScale(chipScale, 0.96, 80);
                        ShellController.RunProcess(cap.Cmd, cap.Args);
                    };
                    chip.MouseLeftButtonUp += delegate
                    {
                        AnimationHelper.AnimateScale(chipScale, chip.IsMouseOver ? 1.05 : 1.0, 120);
                    };

                    _favWrap.Children.Add(chip);
                    shown++;
                }
            }

            if (shown == 0)
            {
                _favWrap.Children.Add(new TextBlock
                {
                    Text = "Добавьте избранные приложения через ПКМ в меню «Приложения»",
                    FontSize = 11,
                    Foreground = LiquidGlassTheme.MutedTextBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(2, 4, 2, 4)
                });
            }
        }

        private void AnimateBarIfChanged(Border fillBar, Border trackBar, double ratio01, ref double lastWidth)
        {
            if (fillBar == null) return;
            double trackWidth = (trackBar != null && trackBar.ActualWidth > 20.0) ? trackBar.ActualWidth : 292.0;
            double clamped = Math.Max(0.0, Math.Min(1.0, ratio01));
            double targetWidth = Math.Max(10.0, Math.Min(trackWidth, trackWidth * clamped));

            if (Math.Abs(targetWidth - lastWidth) > 0.5)
            {
                lastWidth = targetWidth;
                AnimationHelper.AnimateWidth(fillBar, targetWidth, 320);
            }
        }

        public void RefreshTelemetry()
        {
            if (LiquidGlassTheme.IsDarkMode != _lastDarkMode)
            {
                ApplyThemeVisuals();
            }

            DateTime now = DateTime.Now;
            if (_timeText != null) _timeText.Text = now.ToString("HH:mm");
            if (_dateText != null) _dateText.Text = FormatLocalizedDate(now);

            NativeMethods.MEMORYSTATUSEX mem = new NativeMethods.MEMORYSTATUSEX();
            mem.dwLength = (uint)Marshal.SizeOf(mem);
            if (NativeMethods.GlobalMemoryStatusEx(ref mem))
            {
                double usedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
                double totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                if (_ramLabel != null)
                {
                    _ramLabel.Text = string.Format("{0:0.0} / {1:0} ГБ ({2}%)", usedGb, totalGb, mem.dwMemoryLoad);
                }
                AnimateBarIfChanged(_ramFillBar, _ramTrack, mem.dwMemoryLoad / 100.0, ref _lastRamBarWidth);
            }

            try
            {
                string sysRoot = IOPath.GetPathRoot(Environment.SystemDirectory);
                if (string.IsNullOrEmpty(sysRoot)) sysRoot = "C:\\";
                DriveInfo di = new DriveInfo(sysRoot);
                if (di.IsReady)
                {
                    double freeGb = di.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                    double totalGb = di.TotalSize / (1024.0 * 1024.0 * 1024.0);
                    double usedRatio = totalGb > 0.0 ? ((totalGb - freeGb) / totalGb) : 0.0;
                    if (_diskLabel != null)
                    {
                        _diskLabel.Text = string.Format("Свободно {0:0} ГБ", freeGb);
                    }
                    AnimateBarIfChanged(_diskFillBar, _diskTrack, usedRatio, ref _lastDiskBarWidth);
                }
            }
            catch { }

            int winCount = 0;
            if (ShellController.Instance != null)
            {
                List<OpenWindowEntry> wins = ShellController.Instance.GetOpenApplicationWindows();
                if (wins != null) winCount = wins.Count;
            }
            if (_appsLabel != null)
            {
                _appsLabel.Text = string.Format("{0} активных", winCount);
            }
            AnimateBarIfChanged(_appsFillBar, _appsTrack, winCount / 14.0, ref _lastAppsBarWidth);
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!IsVisible) return;
            if (!IsActive) NativeMethods.SendWindowToBottom(this);
            RefreshTelemetry();
        }
    }
}
