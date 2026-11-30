using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml;
using IOPath = System.IO.Path;
using Microsoft.Win32;

namespace MacOSTahoe
{
    public class BackgroundAppItem
    {
        public int Pid;
        public List<int> Pids = new List<int>();
        public string ProcessName;
        public string DisplayName;
        public string TrayTooltip = "";
        public string ExePath;
        public string PackageAumid = "";
        public long MemoryMb;
        public ImageSource Icon;
        public IntPtr Hwnd;
        public bool HasVisibleWindow = false;
        public bool IsMinimized = false;
    }

    public class BackgroundTasksWindow : Window
    {
        private static readonly Brush _killSoftFill = CreateFrozenBrush(Color.FromArgb(34, 255, 69, 58));
        private static readonly Brush _killSoftRim = CreateFrozenBrush(Color.FromArgb(75, 255, 69, 58));

        private Border _card;
        private Border _topSheen;
        private TextBlock _titleText;
        private TextBlock _countText;

        private Border _taskmgrBtn;
        private TextBlock _taskmgrText;

        private Border _trayCard;
        private TextBlock _trayTitleText;
        private TextBlock _trayDescText;
        private Border _toggleBarBtn;
        private TextBlock _taskbarToggleText;
        private Border _settingsTrayBtn;
        private TextBlock _settingsTrayText;

        private TextBlock _subTitleText;
        private Border _refreshPill;
        private TextBlock _refreshText;

        private StackPanel _itemsListPanel;
        private List<BackgroundAppItem> _lastAppsList;
        private readonly List<Border> _footerChips = new List<Border>();
        private readonly List<TextBlock> _footerTexts = new List<TextBlock>();
        private readonly string[] _footerIcons = new string[] { "play", "shield", "settings" };

        private ScaleTransform _scaleTransform;
        private TranslateTransform _translateTransform;
        private bool _isClosing = false;

        public BackgroundTasksWindow()
        {
            Title = "Фоновые задачи и системный трей";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Width = 408;
            Height = 568;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            BuildUI();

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
            };

            Deactivated += delegate(object s, EventArgs e)
            {
                if (!_isClosing && IsVisible) HideAnimated();
            };

            SourceInitialized += delegate(object s, EventArgs e)
            {
                NativeMethods.MakeToolWindow(this, false);
                // Do NOT call EnableBlur here: in transparent WPF windows DWM produces a pitch-black rectangular border
            };
        }

        private static Brush CreateFrozenBrush(Color color)
        {
            SolidColorBrush b = new SolidColorBrush(color);
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        private void BuildUI()
        {
            const double cardRadius = 22.0;

            _scaleTransform = new ScaleTransform(1.0, 1.0);
            _translateTransform = new TranslateTransform(0.0, 0.0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(_scaleTransform);
            tg.Children.Add(_translateTransform);

            _card = new Border
            {
                Margin = new Thickness(14),
                CornerRadius = new CornerRadius(cardRadius),
                Background = LiquidGlassTheme.CreateCardGlassBrush(true),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Effect = LiquidGlassTheme.CreateSoftShadow(28.0, 8.0, 0.58),
                RenderTransformOrigin = new Point(0.5, 0.0),
                RenderTransform = tg,
                Opacity = 0.0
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

            _topSheen = new Border
            {
                Height = 32.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            clippedHost.Children.Add(_topSheen);

            Grid root = new Grid { Margin = new Thickness(16, 14, 16, 14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Native Taskbar Card
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 2: Sub-header
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 3: Apps Scroll
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 4: Footer Links

            // --- 0. HEADER ---
            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleCol = new StackPanel();
            _titleText = new TextBlock
            {
                Text = "Фоновые задачи и трей",
                FontSize = 15.5,
                FontWeight = FontWeights.Bold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            };
            _countText = new TextBlock
            {
                Text = "Загрузка процессов...",
                FontSize = 11.5,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                Margin = new Thickness(0, 2, 0, 0)
            };
            titleCol.Children.Add(_titleText);
            titleCol.Children.Add(_countText);
            Grid.SetColumn(titleCol, 0);
            header.Children.Add(titleCol);

            _taskmgrBtn = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 5, 10, 5),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel tmContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement tmIcon = LiquidGlassTheme.CreateSfIcon("cpu", 12.0, LiquidGlassTheme.PrimaryTextBrush);
            FrameworkElement tmFe = tmIcon as FrameworkElement;
            if (tmFe != null) tmFe.Margin = new Thickness(0, 0, 5, 0);
            tmContent.Children.Add(tmIcon);
            _taskmgrText = new TextBlock
            {
                Text = "Диспетчер задач",
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            tmContent.Children.Add(_taskmgrText);
            _taskmgrBtn.Child = tmContent;
            _taskmgrBtn.MouseEnter += delegate
            {
                _taskmgrBtn.Background = LiquidGlassTheme.AccentBlueBrush;
                _taskmgrBtn.BorderBrush = LiquidGlassTheme.AccentBlueBrush;
                if (tmContent.Children.Count > 0)
                {
                    UIElement hi = LiquidGlassTheme.CreateSfIcon("cpu", 12.0, Brushes.White);
                    FrameworkElement hfe = hi as FrameworkElement;
                    if (hfe != null) hfe.Margin = new Thickness(0, 0, 5, 0);
                    tmContent.Children.RemoveAt(0);
                    tmContent.Children.Insert(0, hi);
                }
                _taskmgrText.Foreground = Brushes.White;
            };
            _taskmgrBtn.MouseLeave += delegate
            {
                _taskmgrBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _taskmgrBtn.BorderBrush = LiquidGlassTheme.DividerBrush;
                if (tmContent.Children.Count > 0)
                {
                    UIElement ri = LiquidGlassTheme.CreateSfIcon("cpu", 12.0, LiquidGlassTheme.PrimaryTextBrush);
                    FrameworkElement rfe = ri as FrameworkElement;
                    if (rfe != null) rfe.Margin = new Thickness(0, 0, 5, 0);
                    tmContent.Children.RemoveAt(0);
                    tmContent.Children.Insert(0, ri);
                }
                _taskmgrText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            };
            _taskmgrBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                NativeMethods.AllowSetForegroundWindow(-1);
                _isClosing = false;
                Hide();
                ShellController.RunProcess("taskmgr.exe", "");
            };
            Grid.SetColumn(_taskmgrBtn, 1);
            header.Children.Add(_taskmgrBtn);

            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // --- 1. NATIVE TASKBAR / TRAY CONTROLS ---
            _trayCard = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };

            StackPanel trayStack = new StackPanel();
            _trayTitleText = new TextBlock
            {
                Text = "Панель задач и область уведомлений Windows",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                Margin = new Thickness(0, 0, 0, 3)
            };
            _trayDescText = new TextBlock
            {
                Text = "Быстрый переключатель нативной панели задач и системных настроек трея",
                FontSize = 11,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                Margin = new Thickness(0, 0, 0, 9),
                TextWrapping = TextWrapping.Wrap
            };
            trayStack.Children.Add(_trayTitleText);
            trayStack.Children.Add(_trayDescText);

            Grid trayBtns = new Grid();
            trayBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            trayBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            trayBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _toggleBarBtn = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = LiquidGlassTheme.CreateAccentGradientBrush(),
                Padding = new Thickness(8, 7, 8, 7),
                Cursor = Cursors.Hand
            };
            StackPanel toggleBarRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement tbIcon = LiquidGlassTheme.CreateSfIcon("desktop", 12.0, Brushes.White);
            FrameworkElement tbFe = tbIcon as FrameworkElement;
            if (tbFe != null) tbFe.Margin = new Thickness(0, 0, 5, 0);
            toggleBarRow.Children.Add(tbIcon);
            _taskbarToggleText = new TextBlock
            {
                Text = "Показать панель задач",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };
            toggleBarRow.Children.Add(_taskbarToggleText);
            _toggleBarBtn.Child = toggleBarRow;
            _toggleBarBtn.MouseEnter += delegate { _toggleBarBtn.Background = LiquidGlassTheme.AccentBlueBrush; };
            _toggleBarBtn.MouseLeave += delegate { _toggleBarBtn.Background = LiquidGlassTheme.CreateAccentGradientBrush(); };
            _toggleBarBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                StopTrayAutoHideWatcher();
                NativeMethods.ToggleNativeTaskbar();
                bool visibleNow = NativeMethods.IsNativeTaskbarVisible();
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.TaskbarTemporarilyShown = visibleNow;
                    if (!visibleNow && ShellController.Instance.TopBar != null)
                    {
                        ShellController.Instance.TopBar.EnforceWorkAreaPublic();
                    }
                }
                UpdateTaskbarToggleText();
            };
            Grid.SetColumn(_toggleBarBtn, 0);
            trayBtns.Children.Add(_toggleBarBtn);

            _settingsTrayBtn = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 7, 8, 7),
                Cursor = Cursors.Hand
            };
            StackPanel traySetRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement stIcon = LiquidGlassTheme.CreateSfIcon("settings", 12.0, LiquidGlassTheme.PrimaryTextBrush);
            FrameworkElement stFe = stIcon as FrameworkElement;
            if (stFe != null) stFe.Margin = new Thickness(0, 0, 5, 0);
            traySetRow.Children.Add(stIcon);
            _settingsTrayText = new TextBlock
            {
                Text = "Параметры трея",
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            traySetRow.Children.Add(_settingsTrayText);
            _settingsTrayBtn.Child = traySetRow;
            _settingsTrayBtn.MouseEnter += delegate { _settingsTrayBtn.Background = LiquidGlassTheme.CreateHoverPillBrush(); };
            _settingsTrayBtn.MouseLeave += delegate { _settingsTrayBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false); };
            _settingsTrayBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                NativeMethods.AllowSetForegroundWindow(-1);
                _isClosing = false;
                Hide();
                ShellController.RunProcess("explorer.exe", "ms-settings:taskbar");
            };
            Grid.SetColumn(_settingsTrayBtn, 2);
            trayBtns.Children.Add(_settingsTrayBtn);

            trayStack.Children.Add(trayBtns);
            _trayCard.Child = trayStack;

            Grid.SetRow(_trayCard, 1);
            root.Children.Add(_trayCard);

            // --- 2. SUB-HEADER ---
            Grid subHeader = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            subHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            subHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _subTitleText = new TextBlock
            {
                Text = "Активные программы в трее",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_subTitleText, 0);
            subHeader.Children.Add(_subTitleText);

            _refreshPill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = Brushes.Transparent,
                Padding = new Thickness(7, 3, 7, 3),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            StackPanel refreshRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement refIcon = LiquidGlassTheme.CreateSfIcon("refresh", 11.5, LiquidGlassTheme.AccentBlueBrush);
            FrameworkElement refFe = refIcon as FrameworkElement;
            if (refFe != null) refFe.Margin = new Thickness(0, 0, 5, 0);
            refreshRow.Children.Add(refIcon);
            _refreshText = new TextBlock
            {
                Text = "Обновить",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.AccentBlueBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            refreshRow.Children.Add(_refreshText);
            _refreshPill.Child = refreshRow;
            _refreshPill.MouseEnter += delegate { _refreshPill.Background = LiquidGlassTheme.CreateHoverPillBrush(); };
            _refreshPill.MouseLeave += delegate { _refreshPill.Background = Brushes.Transparent; };
            _refreshPill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                RefreshTasks();
            };
            Grid.SetColumn(_refreshPill, 1);
            subHeader.Children.Add(_refreshPill);

            Grid.SetRow(subHeader, 2);
            root.Children.Add(subHeader);

            // --- 3. APPS SCROLLVIEWER ---
            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(0, 0, 0, 10)
            };
            _itemsListPanel = new StackPanel();
            sv.Content = _itemsListPanel;

            Grid.SetRow(sv, 3);
            root.Children.Add(sv);

            // --- 4. FOOTER LINKS ---
            Grid footer = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            footer.Children.Add(CreateFooterChip("play", "Автозагрузка", 0, delegate
            {
                NativeMethods.AllowSetForegroundWindow(-1);
                _isClosing = false;
                Hide();
                ShellController.RunProcess("explorer.exe", "ms-settings:startupapps");
            }));
            footer.Children.Add(CreateFooterChip("shield", "Службы", 2, delegate
            {
                NativeMethods.AllowSetForegroundWindow(-1);
                _isClosing = false;
                Hide();
                ShellController.RunProcess("services.msc", "");
            }));
            footer.Children.Add(CreateFooterChip("settings", "Параметры", 4, delegate
            {
                NativeMethods.AllowSetForegroundWindow(-1);
                _isClosing = false;
                Hide();
                ShellController.RunProcess("explorer.exe", "ms-settings:privacy-backgroundapps");
            }));

            Grid.SetRow(footer, 4);
            root.Children.Add(footer);

            clippedHost.Children.Add(root);
            _card.Child = clippedHost;
            Content = _card;
        }

        public void ApplyThemeVisuals()
        {
            if (_card != null)
            {
                _card.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
                _card.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            }
            if (_topSheen != null) _topSheen.Background = LiquidGlassTheme.CreateTopSheenBrush();
            if (_titleText != null) _titleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_countText != null) _countText.Foreground = LiquidGlassTheme.SecondaryTextBrush;

            if (_taskmgrBtn != null)
            {
                _taskmgrBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _taskmgrBtn.BorderBrush = LiquidGlassTheme.DividerBrush;
                StackPanel tm = _taskmgrBtn.Child as StackPanel;
                if (tm != null && tm.Children.Count > 0)
                {
                    UIElement icon = LiquidGlassTheme.CreateSfIcon("cpu", 12.0, LiquidGlassTheme.PrimaryTextBrush);
                    FrameworkElement fe = icon as FrameworkElement;
                    if (fe != null) fe.Margin = new Thickness(0, 0, 5, 0);
                    tm.Children.RemoveAt(0);
                    tm.Children.Insert(0, icon);
                }
            }
            if (_taskmgrText != null) _taskmgrText.Foreground = LiquidGlassTheme.PrimaryTextBrush;

            if (_trayCard != null)
            {
                _trayCard.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _trayCard.BorderBrush = LiquidGlassTheme.DividerBrush;
            }
            if (_trayTitleText != null) _trayTitleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_trayDescText != null) _trayDescText.Foreground = LiquidGlassTheme.SecondaryTextBrush;

            if (_settingsTrayBtn != null)
            {
                _settingsTrayBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _settingsTrayBtn.BorderBrush = LiquidGlassTheme.DividerBrush;
                StackPanel st = _settingsTrayBtn.Child as StackPanel;
                if (st != null && st.Children.Count > 0)
                {
                    UIElement icon = LiquidGlassTheme.CreateSfIcon("settings", 12.0, LiquidGlassTheme.PrimaryTextBrush);
                    FrameworkElement fe = icon as FrameworkElement;
                    if (fe != null) fe.Margin = new Thickness(0, 0, 5, 0);
                    st.Children.RemoveAt(0);
                    st.Children.Insert(0, icon);
                }
            }
            if (_settingsTrayText != null) _settingsTrayText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_subTitleText != null) _subTitleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;

            for (int i = 0; i < _footerChips.Count; i++)
            {
                _footerChips[i].Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _footerChips[i].BorderBrush = LiquidGlassTheme.DividerBrush;
                StackPanel fp = _footerChips[i].Child as StackPanel;
                if (fp != null && fp.Children.Count > 0 && i < _footerIcons.Length)
                {
                    UIElement icon = LiquidGlassTheme.CreateSfIcon(_footerIcons[i], 11.0, LiquidGlassTheme.SecondaryTextBrush);
                    FrameworkElement fe = icon as FrameworkElement;
                    if (fe != null) fe.Margin = new Thickness(0, 0, 4, 0);
                    fp.Children.RemoveAt(0);
                    fp.Children.Insert(0, icon);
                }
            }
            for (int i = 0; i < _footerTexts.Count; i++)
            {
                _footerTexts[i].Foreground = LiquidGlassTheme.SecondaryTextBrush;
            }

            if (_lastAppsList != null)
            {
                RenderAppsList(_lastAppsList);
            }
        }

        private Border CreateFooterChip(string sfIconName, string label, int col, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6, 6, 6, 6),
                Cursor = Cursors.Hand
            };

            StackPanel content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement icon = LiquidGlassTheme.CreateSfIcon(sfIconName, 11.0, LiquidGlassTheme.SecondaryTextBrush);
            FrameworkElement iconFe = icon as FrameworkElement;
            if (iconFe != null) iconFe.Margin = new Thickness(0, 0, 4, 0);
            content.Children.Add(icon);

            TextBlock tb = new TextBlock
            {
                Text = label,
                FontSize = 10.5,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(tb);
            b.Child = content;

            _footerChips.Add(b);
            _footerTexts.Add(tb);

            b.MouseEnter += delegate
            {
                b.Background = LiquidGlassTheme.CreateHoverPillBrush();
                tb.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            };
            b.MouseLeave += delegate
            {
                b.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                tb.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            Grid.SetColumn(b, col);
            return b;
        }

        private void UpdateTaskbarToggleText()
        {
            if (_taskbarToggleText == null) return;
            bool vis = NativeMethods.IsNativeTaskbarVisible();
            _taskbarToggleText.Text = vis ? "Скрыть панель задач" : "Показать панель задач";
        }

        private static string ReplaceGuidToken(string input, string guid, string value)
        {
            if (string.IsNullOrEmpty(input) || string.IsNullOrEmpty(value)) return input;
            if (input.IndexOf(guid, StringComparison.OrdinalIgnoreCase) < 0) return input;
            return Regex.Replace(input, Regex.Escape(guid), value.Replace("$", "$$"), RegexOptions.IgnoreCase);
        }

        public static string ResolveKnownFolder(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string progFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string sysX86 = Environment.GetFolderPath(Environment.SpecialFolder.SystemX86);
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roamingApp = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string userProf = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string commonApp = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);

            path = ReplaceGuidToken(path, "{6D809377-6AF0-444B-8957-A3773F02200E}", progFiles);
            path = ReplaceGuidToken(path, "{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", progFilesX86);
            path = ReplaceGuidToken(path, "{F38BF404-1D43-42F2-9305-67DE0B28FC23}", winDir);
            path = ReplaceGuidToken(path, "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}", sys32);
            path = ReplaceGuidToken(path, "{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}", sysX86);
            path = ReplaceGuidToken(path, "{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}", localApp);
            path = ReplaceGuidToken(path, "{3EB685DB-65F9-4CF6-A03A-E3EF65729F3D}", roamingApp);
            path = ReplaceGuidToken(path, "{5E6C858F-0E22-4760-9AFE-EA3317B67173}", userProf);
            path = ReplaceGuidToken(path, "{62AB5D82-FDC1-4DC3-A9DD-070D1D495D97}", commonApp);
            path = ReplaceGuidToken(path, "{A77F5D77-2E2B-44C3-A6A2-ABA601054A51}", programs);
            return Environment.ExpandEnvironmentVariables(path);
        }

        public static string ResolveWindowsAppsAumid(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return "";
            try
            {
                string marker = "\\WindowsApps\\";
                int idx = exePath.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) return "";

                int start = idx + marker.Length;
                if (start >= exePath.Length) return "";

                int nextSlash = exePath.IndexOfAny(new char[] { '\\', '/' }, start);
                string pkgFullName = nextSlash > start ? exePath.Substring(start, nextSlash - start) : exePath.Substring(start);
                if (string.IsNullOrEmpty(pkgFullName)) return "";

                int firstUnderscore = pkgFullName.IndexOf('_');
                int lastUnderscore = pkgFullName.LastIndexOf('_');
                if (firstUnderscore <= 0 || lastUnderscore <= firstUnderscore || lastUnderscore >= pkgFullName.Length - 1)
                {
                    return "";
                }
                string familyName = pkgFullName.Substring(0, firstUnderscore) + "_" + pkgFullName.Substring(lastUnderscore + 1);
                string pkgRoot = exePath.Substring(0, start) + pkgFullName;
                string manifestPath = IOPath.Combine(pkgRoot, "AppxManifest.xml");

                string appId = "App";
                if (File.Exists(manifestPath))
                {
                    XmlDocument doc = new XmlDocument();
                    doc.Load(manifestPath);
                    XmlNodeList apps = doc.GetElementsByTagName("Application");
                    if (apps != null && apps.Count > 0 && apps[0].Attributes != null)
                    {
                        XmlAttribute idAttr = apps[0].Attributes["Id"];
                        if (idAttr != null && !string.IsNullOrEmpty(idAttr.Value))
                        {
                            appId = idAttr.Value.Trim();
                        }
                    }
                }
                return familyName + "!" + appId;
            }
            catch
            {
                return "";
            }
        }

        public static bool IsUriProtocolRegistered(string scheme)
        {
            if (string.IsNullOrEmpty(scheme)) return false;
            try
            {
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(scheme + "\\shell\\open\\command"))
                {
                    return key != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public static string ResolvePackageAumidFromRegistry(string packageNamePrefix, string defaultAppId)
        {
            if (string.IsNullOrEmpty(packageNamePrefix)) return "";
            try
            {
                const string pkgBasePath = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
                using (RegistryKey root = Registry.CurrentUser.OpenSubKey(pkgBasePath))
                {
                    if (root == null) return "";
                    string[] subNames = root.GetSubKeyNames();
                    string bestFullName = "";
                    for (int i = 0; i < subNames.Length; i++)
                    {
                        string name = subNames[i];
                        if (!name.StartsWith(packageNamePrefix, StringComparison.OrdinalIgnoreCase)) continue;
                        if (string.Compare(name, bestFullName, StringComparison.OrdinalIgnoreCase) > 0)
                        {
                            bestFullName = name;
                        }
                    }
                    if (string.IsNullOrEmpty(bestFullName)) return "";

                    int firstUnderscore = bestFullName.IndexOf('_');
                    int lastUnderscore = bestFullName.LastIndexOf('_');
                    if (firstUnderscore <= 0 || lastUnderscore <= firstUnderscore || lastUnderscore >= bestFullName.Length - 1)
                    {
                        return "";
                    }
                    string familyName = bestFullName.Substring(0, firstUnderscore) + "_" + bestFullName.Substring(lastUnderscore + 1);
                    string appId = !string.IsNullOrEmpty(defaultAppId) ? defaultAppId : "App";

                    try
                    {
                        using (RegistryKey pkgKey = root.OpenSubKey(bestFullName))
                        {
                            string rootFolder = pkgKey != null ? (pkgKey.GetValue("PackageRootFolder") as string) : "";
                            if (!string.IsNullOrEmpty(rootFolder))
                            {
                                string aumid = ResolveWindowsAppsAumid(IOPath.Combine(rootFolder, "dummy.exe"));
                                if (!string.IsNullOrEmpty(aumid)) return aumid;
                            }
                        }
                    }
                    catch { }

                    return familyName + "!" + appId;
                }
            }
            catch
            {
                return "";
            }
        }

        private static DispatcherTimer _trayAutoHideTimer;
        private static DateTime _trayPeekStartedUtc = DateTime.MinValue;
        private static bool _trayPeekSawOverflow = false;
        private static int _trayPeekInactiveTicks = 0;
        private static int _trayPeekIdleAfterCloseTicks = 0;
        private static int _trayActivationDepth = 0;

        public static bool ShouldAutoHideNativeTrayPeek(
            double elapsedSec,
            bool sawOverflow,
            bool overflowOpen,
            bool menuOpen,
            bool cursorOnTaskbar,
            int inactiveTicks,
            int idleAfterCloseTicks)
        {
            if (elapsedSec < 1.2) return false;
            if (overflowOpen || menuOpen) return false;
            if (sawOverflow)
            {
                if (!cursorOnTaskbar && inactiveTicks >= 2) return true;
                if (idleAfterCloseTicks >= 6) return true;
                return false;
            }
            if (!cursorOnTaskbar && inactiveTicks >= 2) return true;
            if (elapsedSec >= 6.0) return true;
            return false;
        }

        private static bool IsTrayOverflowOpen()
        {
            try
            {
                IntPtr xamlOverflow = NativeMethods.FindWindow("TopLevelWindowForOverflowXamlIsland", null);
                if (xamlOverflow != IntPtr.Zero && NativeMethods.IsWindowVisible(xamlOverflow)) return true;

                IntPtr win10Overflow = NativeMethods.FindWindow("NotifyIconOverflowWindow", null);
                if (win10Overflow != IntPtr.Zero && NativeMethods.IsWindowVisible(win10Overflow)) return true;
            }
            catch { }
            return false;
        }

        private static bool IsTrayPopupMenuOpen()
        {
            try
            {
                IntPtr menuWnd = NativeMethods.FindWindow("#32768", null);
                if (menuWnd != IntPtr.Zero && NativeMethods.IsWindowVisible(menuWnd)) return true;

                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg != IntPtr.Zero)
                {
                    StringBuilder sbCls = new StringBuilder(96);
                    NativeMethods.GetClassName(fg, sbCls, sbCls.Capacity);
                    string cls = sbCls.ToString();
                    if (cls == "#32768" ||
                        cls == "Xaml_WindowedPopupClass" ||
                        cls == "TopLevelWindowForOverflowXamlIsland" ||
                        cls == "NotifyIconOverflowWindow")
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool IsCursorOverNativeTaskbar()
        {
            try
            {
                NativeMethods.POINT pt;
                if (!NativeMethods.GetCursorPos(out pt)) return false;

                NativeMethods.RECT rc;
                IntPtr tray = NativeMethods.FindWindow("Shell_TrayWnd", null);
                if (tray != IntPtr.Zero && NativeMethods.IsWindowVisible(tray) &&
                    NativeMethods.GetWindowRect(tray, out rc) &&
                    pt.X >= rc.Left && pt.X <= rc.Right && pt.Y >= rc.Top && pt.Y <= rc.Bottom)
                {
                    return true;
                }

                IntPtr secTray = IntPtr.Zero;
                while ((secTray = NativeMethods.FindWindowEx(IntPtr.Zero, secTray, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
                {
                    if (NativeMethods.IsWindowVisible(secTray) &&
                        NativeMethods.GetWindowRect(secTray, out rc) &&
                        pt.X >= rc.Left && pt.X <= rc.Right && pt.Y >= rc.Top && pt.Y <= rc.Bottom)
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static void StopTrayAutoHideWatcher()
        {
            try
            {
                if (_trayAutoHideTimer != null)
                {
                    _trayAutoHideTimer.Stop();
                    _trayAutoHideTimer = null;
                }
            }
            catch { }
            _trayPeekStartedUtc = DateTime.MinValue;
            _trayPeekSawOverflow = false;
            _trayPeekInactiveTicks = 0;
            _trayPeekIdleAfterCloseTicks = 0;
        }

        private static void StartTrayAutoHideWatcher()
        {
            StopTrayAutoHideWatcher();
            _trayPeekStartedUtc = DateTime.UtcNow;

            Dispatcher disp = Application.Current != null ? Application.Current.Dispatcher : Dispatcher.CurrentDispatcher;
            _trayAutoHideTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, delegate
            {
                try
                {
                    if (ShellController.Instance == null ||
                        ShellController.Instance.Config == null ||
                        !ShellController.Instance.Config.HideWindowsTaskbar ||
                        !ShellController.Instance.TaskbarTemporarilyShown)
                    {
                        StopTrayAutoHideWatcher();
                        return;
                    }

                    bool overflowOpen = IsTrayOverflowOpen();
                    bool menuOpen = IsTrayPopupMenuOpen();
                    bool cursorOnTaskbar = IsCursorOverNativeTaskbar();

                    if (Interlocked.CompareExchange(ref _trayActivationDepth, 0, 0) > 0)
                    {
                        if (overflowOpen || menuOpen) _trayPeekSawOverflow = true;
                        _trayPeekInactiveTicks = 0;
                        _trayPeekIdleAfterCloseTicks = 0;
                        return;
                    }

                    if (overflowOpen || menuOpen)
                    {
                        _trayPeekSawOverflow = true;
                        _trayPeekInactiveTicks = 0;
                        _trayPeekIdleAfterCloseTicks = 0;
                        return;
                    }

                    _trayPeekIdleAfterCloseTicks++;
                    if (!cursorOnTaskbar)
                    {
                        _trayPeekInactiveTicks++;
                    }
                    else
                    {
                        _trayPeekInactiveTicks = 0;
                    }

                    double elapsedSec = (DateTime.UtcNow - _trayPeekStartedUtc).TotalSeconds;
                    if (ShouldAutoHideNativeTrayPeek(elapsedSec, _trayPeekSawOverflow, overflowOpen, menuOpen,
                        cursorOnTaskbar, _trayPeekInactiveTicks, _trayPeekIdleAfterCloseTicks))
                    {
                        StopTrayAutoHideWatcher();
                        ShellController.Instance.TaskbarTemporarilyShown = false;
                        NativeMethods.HideNativeTaskbars(true);
                        if (ShellController.Instance.TopBar != null)
                        {
                            ShellController.Instance.TopBar.EnforceWorkAreaPublic();
                        }
                    }
                }
                catch
                {
                    StopTrayAutoHideWatcher();
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.TaskbarTemporarilyShown = false;
                        if (ShellController.Instance.Config != null && ShellController.Instance.Config.HideWindowsTaskbar)
                        {
                            NativeMethods.HideNativeTaskbars(true);
                        }
                    }
                }
            }, disp);
            _trayAutoHideTimer.Start();
        }

        private static void OpenNativeTraySafely(string osdMessage, bool forceStartWatcher = false)
        {
            try
            {
                bool hideEnabled = (ShellController.Instance != null &&
                                    ShellController.Instance.Config != null &&
                                    ShellController.Instance.Config.HideWindowsTaskbar);
                bool alreadyShown = (ShellController.Instance != null && ShellController.Instance.TaskbarTemporarilyShown);
                bool shouldAutoHide = hideEnabled && (!alreadyShown || forceStartWatcher);

                if (hideEnabled && ShellController.Instance != null)
                {
                    ShellController.Instance.TaskbarTemporarilyShown = true;
                }
                Interlocked.Increment(ref _trayActivationDepth);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        NativeMethods.OpenNativeTrayOverflow();
                    }
                    finally
                    {
                        _trayPeekStartedUtc = DateTime.UtcNow;
                        Interlocked.Decrement(ref _trayActivationDepth);
                    }
                });
                if (!string.IsNullOrEmpty(osdMessage) && ShellController.Instance != null)
                {
                    ShellController.Instance.ShowOsd("apps", osdMessage, -1.0);
                }
                if (shouldAutoHide)
                {
                    StartTrayAutoHideWatcher();
                }
            }
            catch { }
        }

        public static bool ResolveSpecialLaunchTarget(string processName, string exePath, string packageAumid, out string launchCmd, out string launchArgs)
        {
            launchCmd = "";
            launchArgs = "";
            try
            {
                if (!string.IsNullOrEmpty(packageAumid))
                {
                    launchCmd = "explorer.exe";
                    launchArgs = "shell:AppsFolder\\" + packageAumid;
                    return true;
                }

                if (string.Equals(processName, "wallpaper32", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(processName, "wallpaper64", StringComparison.OrdinalIgnoreCase))
                {
                    string baseDir = !string.IsNullOrEmpty(exePath) ? IOPath.GetDirectoryName(exePath) : "";
                    if (!string.IsNullOrEmpty(baseDir))
                    {
                        string launcher = IOPath.Combine(baseDir, "launcher.exe");
                        if (File.Exists(launcher))
                        {
                            launchCmd = launcher;
                            return true;
                        }
                        string uiExe = IOPath.Combine(baseDir, IOPath.Combine("bin", "wallpaperui.exe"));
                        if (File.Exists(uiExe))
                        {
                            launchCmd = uiExe;
                            return true;
                        }
                    }
                    return false;
                }

                if (string.Equals(processName, "steam", StringComparison.OrdinalIgnoreCase))
                {
                    launchCmd = "steam://open/main";
                    return true;
                }

                if (string.Equals(processName, "EpicGamesLauncher", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsUriProtocolRegistered("com.epicgames.launcher"))
                    {
                        launchCmd = "com.epicgames.launcher://store";
                        return true;
                    }
                    return false;
                }

                if (string.Equals(processName, "Discord", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsUriProtocolRegistered("discord"))
                    {
                        launchCmd = "discord://-/channels/@me";
                        return true;
                    }
                    return false;
                }

                if (string.Equals(processName, "net-merge-tray", StringComparison.OrdinalIgnoreCase))
                {
                    launchCmd = "@tray-context";
                    launchArgs = "net-merge: выберите значок в системном трее";
                    return true;
                }

                if (string.Equals(processName, "sunshine", StringComparison.OrdinalIgnoreCase))
                {
                    int webPort = ResolveSunshineWebPort(exePath);
                    launchCmd = "https://localhost:" + webPort.ToString(CultureInfo.InvariantCulture);
                    return true;
                }

                if (string.Equals(processName, "nvcontainer", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(processName, "NVDisplay.Container", StringComparison.OrdinalIgnoreCase))
                {
                    string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                    string nvApp = IOPath.Combine(pf, "NVIDIA Corporation\\NVIDIA App\\CEF\\NVIDIA App.exe");
                    if (File.Exists(nvApp))
                    {
                        launchCmd = nvApp;
                        return true;
                    }

                    string nvAumid = ResolvePackageAumidFromRegistry("NVIDIACorp.NVIDIAControlPanel_", "NVIDIACorp.NVIDIAControlPanel");
                    if (!string.IsNullOrEmpty(nvAumid))
                    {
                        launchCmd = "explorer.exe";
                        launchArgs = "shell:AppsFolder\\" + nvAumid;
                        return true;
                    }

                    launchCmd = "nvcplui.exe";
                    return true;
                }

                if (string.Equals(processName, "MoNotificationUx", StringComparison.OrdinalIgnoreCase))
                {
                    launchCmd = "explorer.exe";
                    launchArgs = "ms-settings:windowsupdate";
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static int ResolveSunshineWebPort(string exePath)
        {
            int webPort = 47990;
            try
            {
                List<string> confPaths = new List<string>();
                if (!string.IsNullOrEmpty(exePath))
                {
                    string dir = IOPath.GetDirectoryName(exePath);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        confPaths.Add(IOPath.Combine(dir, IOPath.Combine("config", "sunshine.conf")));
                    }
                }
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                confPaths.Add(IOPath.Combine(pf, "Apollo\\config\\sunshine.conf"));
                confPaths.Add(IOPath.Combine(pf, "Sunshine\\config\\sunshine.conf"));

                for (int i = 0; i < confPaths.Count; i++)
                {
                    string cp = confPaths[i];
                    if (!File.Exists(cp)) continue;
                    string[] lines = File.ReadAllLines(cp);
                    for (int l = 0; l < lines.Length; l++)
                    {
                        string line = lines[l].Trim();
                        if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = line.Substring(0, eq).Trim();
                        if (string.Equals(key, "port", StringComparison.OrdinalIgnoreCase))
                        {
                            string val = line.Substring(eq + 1).Trim();
                            int basePort;
                            if (int.TryParse(val, out basePort) && basePort > 0 && basePort < 65535)
                            {
                                return basePort + 1;
                            }
                        }
                    }
                    break;
                }
            }
            catch { }
            return webPort;
        }

        private static string NormalizeTrayKey(string exeName)
        {
            if (string.IsNullOrEmpty(exeName)) return "";
            if (string.Equals(exeName, "nvcontainer", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(exeName, "NVDisplay.Container", StringComparison.OrdinalIgnoreCase))
            {
                return "nvidia-tray";
            }
            return exeName;
        }

        private static ImageSource ImageFromPngBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch { }
            return null;
        }

        private static ImageSource ExtractIconFromExe(string exePath)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
            try
            {
                using (System.Drawing.Icon ico = System.Drawing.Icon.ExtractAssociatedIcon(exePath))
                {
                    if (ico != null)
                    {
                        BitmapSource bs = Imaging.CreateBitmapSourceFromHIcon(ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        bs.Freeze();
                        return bs;
                    }
                }
            }
            catch { }
            return null;
        }

        private static string FormatFriendlyName(string exeName, string tip, string exePath)
        {
            if (string.Equals(exeName, "MSIAfterburner", StringComparison.OrdinalIgnoreCase)) return "MSI Afterburner";
            if (string.Equals(exeName, "wallpaper32", StringComparison.OrdinalIgnoreCase) || string.Equals(exeName, "wallpaper64", StringComparison.OrdinalIgnoreCase)) return "Wallpaper Engine";
            if (string.Equals(exeName, "DCv2", StringComparison.OrdinalIgnoreCase)) return "MSI Center";
            if (string.Equals(exeName, "sunshine", StringComparison.OrdinalIgnoreCase)) return "Sunshine (Game Stream)";
            if (string.Equals(exeName, "steam", StringComparison.OrdinalIgnoreCase)) return "Steam";
            if (string.Equals(exeName, "Discord", StringComparison.OrdinalIgnoreCase)) return "Discord";
            if (string.Equals(exeName, "iMe", StringComparison.OrdinalIgnoreCase)) return "Telegram (iMe)";
            if (string.Equals(exeName, "Telegram", StringComparison.OrdinalIgnoreCase)) return "Telegram Desktop";
            if (string.Equals(exeName, "AnyDesk", StringComparison.OrdinalIgnoreCase)) return "AnyDesk";
            if (string.Equals(exeName, "fixnet", StringComparison.OrdinalIgnoreCase)) return "Fixnet";
            if (string.Equals(exeName, "SCSKiller", StringComparison.OrdinalIgnoreCase)) return "SCSKiller";
            if (string.Equals(exeName, "nvcontainer", StringComparison.OrdinalIgnoreCase) || string.Equals(exeName, "NVDisplay.Container", StringComparison.OrdinalIgnoreCase)) return "Настройки NVIDIA";
            if (string.Equals(exeName, "vlc", StringComparison.OrdinalIgnoreCase)) return "VLC Media Player";
            if (string.Equals(exeName, "DSX", StringComparison.OrdinalIgnoreCase)) return "DualSenseX (DSX)";
            if (string.Equals(exeName, "EpicGamesLauncher", StringComparison.OrdinalIgnoreCase)) return "Epic Games Launcher";
            if (string.Equals(exeName, "deluge", StringComparison.OrdinalIgnoreCase)) return "Deluge Torrent";
            if (string.Equals(exeName, "Creative Cloud", StringComparison.OrdinalIgnoreCase)) return "Adobe Creative Cloud";

            if (!string.IsNullOrEmpty(tip) && tip.Length >= 2 && !tip.StartsWith("@") && !tip.Contains("\n") && !tip.Contains("\r") && !tip.Contains("?"))
            {
                int dashIdx = tip.IndexOf(" — ");
                if (dashIdx > 2) return tip.Substring(0, dashIdx).Trim();
                int hyphenIdx = tip.IndexOf(" - ");
                if (hyphenIdx > 2) return tip.Substring(0, hyphenIdx).Trim();
                return tip.Trim();
            }

            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                try
                {
                    FileVersionInfo vi = FileVersionInfo.GetVersionInfo(exePath);
                    if (!string.IsNullOrEmpty(vi.FileDescription) && !vi.FileDescription.Contains("?"))
                    {
                        return vi.FileDescription.Trim();
                    }
                }
                catch { }
            }

            return exeName;
        }

        public void ShowAnimated()
        {
            _isClosing = false;
            ApplyThemeVisuals();
            RefreshTasks();
            Height = Math.Min(568, Math.Max(360, SystemParameters.WorkArea.Height - 48));
            Left = Math.Max(10, SystemParameters.PrimaryScreenWidth - Width - 12);
            Top = (ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.ShowTopBar) ? 34 : 12;

            if (_card != null)
            {
                _card.BeginAnimation(UIElement.OpacityProperty, null);
                _card.Opacity = 0.0;
            }
            Show();
            Activate();

            AnimationHelper.SpringSlideDownIn(_card, _translateTransform, _scaleTransform, -14.0, 240, null);
        }

        public void HideAnimated(Action onCompleted = null)
        {
            if (_isClosing || !IsVisible) return;
            _isClosing = true;
            AnimationHelper.AnimateScale(_scaleTransform, 0.96, 130);
            AnimationHelper.SlideUpAndFadeOut(_card, _translateTransform, -12.0, 130, delegate
            {
                Hide();
                _isClosing = false;
                if (_scaleTransform != null)
                {
                    _scaleTransform.ScaleX = 1.0;
                    _scaleTransform.ScaleY = 1.0;
                }
                if (onCompleted != null) onCompleted();
            });
        }

        public void RefreshProcessList()
        {
            RefreshTasks();
        }

        public void RefreshTasks()
        {
            UpdateTaskbarToggleText();
            _itemsListPanel.Children.Clear();

            int curSession = 0;
            using (Process self = Process.GetCurrentProcess())
            {
                curSession = self.SessionId;
            }
            Dictionary<string, List<Process>> runningMap = new Dictionary<string, List<Process>>(StringComparer.OrdinalIgnoreCase);

            Process[] allProcs = Process.GetProcesses();
            for (int i = 0; i < allProcs.Length; i++)
            {
                Process p = allProcs[i];
                try
                {
                    if (p.SessionId != curSession) { p.Dispose(); continue; }
                    string pn = p.ProcessName;
                    if (string.IsNullOrEmpty(pn)) { p.Dispose(); continue; }

                    List<Process> pList;
                    if (!runningMap.TryGetValue(pn, out pList))
                    {
                        pList = new List<Process>();
                        runningMap[pn] = pList;
                    }
                    pList.Add(p);
                }
                catch
                {
                    p.Dispose();
                }
            }

            Dictionary<string, BackgroundAppItem> trayApps = new Dictionary<string, BackgroundAppItem>(StringComparer.OrdinalIgnoreCase);

            try
            {
                // 1. Scan real Windows NotifyIconSettings registry
                try
                {
                    using (RegistryKey root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
                    {
                        if (root != null)
                        {
                            string[] subKeys = root.GetSubKeyNames();
                            for (int k = 0; k < subKeys.Length; k++)
                            {
                                using (RegistryKey sk = root.OpenSubKey(subKeys[k]))
                                {
                                    if (sk == null) continue;
                                    string rawPath = (sk.GetValue("ExecutablePath") as string) ?? "";
                                    string tip = (sk.GetValue("InitialTooltip") as string) ?? "";
                                    byte[] iconBytes = sk.GetValue("IconSnapshot") as byte[];

                                    string resolved = ResolveKnownFolder(rawPath);
                                    string exeName = IOPath.GetFileNameWithoutExtension(resolved);
                                    if (string.IsNullOrEmpty(exeName)) continue;

                                    if (string.Equals(exeName, "explorer", StringComparison.OrdinalIgnoreCase) ||
                                        string.Equals(exeName, "MacOSTahoe", StringComparison.OrdinalIgnoreCase) ||
                                        string.Equals(exeName, "Taskmgr", StringComparison.OrdinalIgnoreCase) ||
                                        string.Equals(exeName, "Antigravity", StringComparison.OrdinalIgnoreCase))
                                    {
                                        continue;
                                    }

                                    List<Process> procs;
                                    string trayKey = NormalizeTrayKey(exeName);
                                    BackgroundAppItem existingTray;
                                    if (trayApps.TryGetValue(trayKey, out existingTray))
                                    {
                                        if (string.IsNullOrEmpty(existingTray.TrayTooltip) && !string.IsNullOrEmpty(tip))
                                        {
                                            existingTray.TrayTooltip = tip;
                                            existingTray.DisplayName = FormatFriendlyName(exeName, tip, existingTray.ExePath);
                                        }
                                        if (existingTray.Icon == null && iconBytes != null)
                                        {
                                            existingTray.Icon = ImageFromPngBytes(iconBytes);
                                        }
                                        continue;
                                    }

                                    if (runningMap.TryGetValue(exeName, out procs) && procs.Count > 0)
                                    {
                                        long mem = 0;
                                        int mainPid = procs[0].Id;
                                        List<int> pids = new List<int>(procs.Count);
                                        string liveExePath = File.Exists(resolved) ? resolved : "";
                                        for (int pIdx = 0; pIdx < procs.Count; pIdx++)
                                        {
                                            try
                                            {
                                                pids.Add(procs[pIdx].Id);
                                                mem += procs[pIdx].WorkingSet64 / (1024 * 1024);
                                                if (procs[pIdx].MainWindowHandle != IntPtr.Zero)
                                                {
                                                    mainPid = procs[pIdx].Id;
                                                }
                                                if (string.IsNullOrEmpty(liveExePath))
                                                {
                                                    string safeExe = NativeMethods.GetProcessImagePathSafe((uint)procs[pIdx].Id);
                                                    if (!string.IsNullOrEmpty(safeExe) && File.Exists(safeExe))
                                                    {
                                                        liveExePath = safeExe;
                                                    }
                                                }
                                            }
                                            catch { }
                                        }

                                        string finalExePath = !string.IsNullOrEmpty(liveExePath) ? liveExePath : resolved;
                                        IntPtr bestHwnd = FindBestLiveAppWindow(exeName, pids);
                                        if (bestHwnd != IntPtr.Zero)
                                        {
                                            uint wPid = 0;
                                            NativeMethods.GetWindowThreadProcessId(bestHwnd, out wPid);
                                            if (wPid != 0) mainPid = (int)wPid;
                                        }

                                        ImageSource icon = ImageFromPngBytes(iconBytes);
                                        if (icon == null) icon = ExtractIconFromExe(finalExePath);
                                        if (icon == null && ShellController.Instance != null)
                                        {
                                            icon = ShellController.Instance.ResolveDynamicIcon(exeName, (uint)mainPid);
                                        }

                                        string friendlyName = FormatFriendlyName(exeName, tip, finalExePath);

                                        trayApps[trayKey] = new BackgroundAppItem
                                        {
                                            Pid = mainPid,
                                            Pids = pids,
                                            ProcessName = exeName,
                                            DisplayName = friendlyName,
                                            TrayTooltip = tip,
                                            ExePath = finalExePath,
                                            PackageAumid = ResolveWindowsAppsAumid(finalExePath),
                                            MemoryMb = mem,
                                            Icon = icon,
                                            Hwnd = bestHwnd,
                                            HasVisibleWindow = (bestHwnd != IntPtr.Zero),
                                            IsMinimized = (bestHwnd != IntPtr.Zero && NativeMethods.IsIconic(bestHwnd))
                                        };
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }

                // 2. Also check for active background user utilities
                string[] knownTrayUtilities = new string[] {
                    "MSIAfterburner", "sunshine", "wallpaper32", "wallpaper64", "DCv2",
                    "Fixnet", "AnyDesk", "steam", "Discord", "Telegram", "iMe", "DSX", "vlc",
                    "EpicGamesLauncher", "deluge", "qbittorrent", "Spotify", "RazerSynapse",
                    "LogiOptionsPlus", "Voicemeeter", "ShareX", "Lightshot", "PowerToys"
                };

                for (int u = 0; u < knownTrayUtilities.Length; u++)
                {
                    string utilName = knownTrayUtilities[u];
                    string trayKey = NormalizeTrayKey(utilName);
                    if (trayApps.ContainsKey(trayKey)) continue;

                    List<Process> procs;
                    if (runningMap.TryGetValue(utilName, out procs) && procs.Count > 0)
                    {
                        long mem = 0;
                        int mainPid = procs[0].Id;
                        List<int> pids = new List<int>(procs.Count);
                        string exePath = "";
                        for (int pIdx = 0; pIdx < procs.Count; pIdx++)
                        {
                            try
                            {
                                pids.Add(procs[pIdx].Id);
                                mem += procs[pIdx].WorkingSet64 / (1024 * 1024);
                                if (procs[pIdx].MainWindowHandle != IntPtr.Zero)
                                {
                                    mainPid = procs[pIdx].Id;
                                }
                                if (string.IsNullOrEmpty(exePath))
                                {
                                    exePath = NativeMethods.GetProcessImagePathSafe((uint)procs[pIdx].Id);
                                }
                            }
                            catch { }
                        }

                        IntPtr bestHwnd = FindBestLiveAppWindow(utilName, pids);
                        if (bestHwnd != IntPtr.Zero)
                        {
                            uint wPid = 0;
                            NativeMethods.GetWindowThreadProcessId(bestHwnd, out wPid);
                            if (wPid != 0) mainPid = (int)wPid;
                        }

                        ImageSource icon = ExtractIconFromExe(exePath);
                        if (icon == null && ShellController.Instance != null)
                        {
                            icon = ShellController.Instance.ResolveDynamicIcon(utilName, (uint)mainPid);
                        }

                        string friendly = FormatFriendlyName(utilName, "", exePath);
                        trayApps[trayKey] = new BackgroundAppItem
                        {
                            Pid = mainPid,
                            Pids = pids,
                            ProcessName = utilName,
                            DisplayName = friendly,
                            ExePath = exePath,
                            PackageAumid = ResolveWindowsAppsAumid(exePath),
                            MemoryMb = mem,
                            Icon = icon,
                            Hwnd = bestHwnd,
                            HasVisibleWindow = (bestHwnd != IntPtr.Zero),
                            IsMinimized = (bestHwnd != IntPtr.Zero && NativeMethods.IsIconic(bestHwnd))
                        };
                    }
                }

                List<BackgroundAppItem> list = new List<BackgroundAppItem>(trayApps.Values);
                list.Sort(delegate(BackgroundAppItem a, BackgroundAppItem b)
                {
                    return b.MemoryMb.CompareTo(a.MemoryMb);
                });

                _lastAppsList = list;
                RenderAppsList(list);
            }
            finally
            {
                foreach (List<Process> pList in runningMap.Values)
                {
                    for (int pi = 0; pi < pList.Count; pi++)
                    {
                        try { if (pList[pi] != null) pList[pi].Dispose(); } catch { }
                    }
                }
                runningMap.Clear();
            }
        }

        private void RenderAppsList(List<BackgroundAppItem> list)
        {
            if (_itemsListPanel == null || list == null) return;
            _itemsListPanel.Children.Clear();
            if (_countText != null)
            {
                _countText.Text = string.Format("Найдено: {0} активных приложений в трее", list.Count);
            }

            if (list.Count == 0)
            {
                Border emptyBox = new Border
                {
                    Padding = new Thickness(16, 24, 16, 24),
                    Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                    BorderBrush = LiquidGlassTheme.DividerBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Margin = new Thickness(0, 10, 0, 10)
                };
                StackPanel emptyStack = new StackPanel
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                UIElement emptyIcon = LiquidGlassTheme.CreateSfIcon("apps", 24.0, LiquidGlassTheme.MutedTextBrush);
                FrameworkElement emptyFe = emptyIcon as FrameworkElement;
                if (emptyFe != null) emptyFe.Margin = new Thickness(0, 0, 0, 8);
                emptyStack.Children.Add(emptyIcon);
                emptyStack.Children.Add(new TextBlock
                {
                    Text = "Нет активных фоновых программ в трее",
                    FontSize = 12,
                    Foreground = LiquidGlassTheme.MutedTextBrush,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                emptyBox.Child = emptyStack;
                _itemsListPanel.Children.Add(emptyBox);
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                _itemsListPanel.Children.Add(CreateAppRow(list[i]));
            }
        }

        private FrameworkElement CreateAppRow(BackgroundAppItem app)
        {
            Border row = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand,
                ToolTip = "ЛКМ — открыть • ПКМ — меню трея"
            };

            row.MouseEnter += delegate { row.Background = LiquidGlassTheme.CreateHoverPillBrush(); };
            row.MouseLeave += delegate { row.Background = LiquidGlassTheme.CreateGlassTileBrush(false); };
            row.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                RestoreBackgroundApp(app);
            };
            row.MouseRightButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                TrayIconHelper.PreGrantForegroundForDirectTray(app.Pids, app.ProcessName);
                _isClosing = false;
                Hide();
                string label = !string.IsNullOrEmpty(app.DisplayName) ? app.DisplayName : "Программа";
                ActivateViaTrayOrFallback(app, true, label + ": выберите значок в системном трее");
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) }); // Icon
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Info
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); // Actions

            // 1. Icon
            if (app.Icon != null)
            {
                Image img = new Image
                {
                    Source = app.Icon,
                    Width = 26,
                    Height = 26,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                Grid.SetColumn(img, 0);
                g.Children.Add(img);
            }
            else if (ShellController.Instance != null && ShellController.Instance.GetIcon("settings.png") != null)
            {
                Image img = new Image
                {
                    Source = ShellController.Instance.GetIcon("settings.png"),
                    Width = 26,
                    Height = 26,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                Grid.SetColumn(img, 0);
                g.Children.Add(img);
            }
            else
            {
                UIElement fallbackIcon = LiquidGlassTheme.CreateSfIcon("apps", 20.0, LiquidGlassTheme.SecondaryTextBrush);
                FrameworkElement fbFe = fallbackIcon as FrameworkElement;
                if (fbFe != null)
                {
                    fbFe.VerticalAlignment = VerticalAlignment.Center;
                    fbFe.HorizontalAlignment = HorizontalAlignment.Left;
                    fbFe.Margin = new Thickness(3, 0, 0, 0);
                }
                Grid.SetColumn(fallbackIcon, 0);
                g.Children.Add(fallbackIcon);
            }

            // 2. Info
            StackPanel info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 8, 0) };
            TextBlock nameText = new TextBlock
            {
                Text = app.DisplayName,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            string stateLabel = app.HasVisibleWindow ? (app.IsMinimized ? "Свёрнуто" : "Открыто") : "В трее";
            TextBlock subText = new TextBlock
            {
                Text = string.Format("{0}.exe • {1} МБ ОЗУ • {2}", app.ProcessName, app.MemoryMb, stateLabel),
                FontSize = 10.5,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                Margin = new Thickness(0, 1, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            info.Children.Add(nameText);
            info.Children.Add(subText);
            Grid.SetColumn(info, 1);
            g.Children.Add(info);

            // 3. Actions
            StackPanel actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            Border openBtn = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 4, 9, 4),
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 6, 0)
            };
            TextBlock openTxt = new TextBlock
            {
                Text = "Открыть",
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            };
            openBtn.Child = openTxt;
            openBtn.MouseEnter += delegate
            {
                openBtn.Background = LiquidGlassTheme.AccentBlueBrush;
                openBtn.BorderBrush = LiquidGlassTheme.AccentBlueBrush;
                openTxt.Foreground = Brushes.White;
            };
            openBtn.MouseLeave += delegate
            {
                openBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                openBtn.BorderBrush = LiquidGlassTheme.DividerBrush;
                openTxt.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            };
            openBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                RestoreBackgroundApp(app);
            };
            actions.Children.Add(openBtn);

            Border killBtn = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(8),
                Background = _killSoftFill,
                BorderBrush = _killSoftRim,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = "Завершить процесс"
            };
            killBtn.Child = LiquidGlassTheme.CreateSfIcon("close", 10.5, LiquidGlassTheme.CreateDangerBrush());
            killBtn.MouseEnter += delegate
            {
                killBtn.Background = LiquidGlassTheme.CreateDangerBrush();
                killBtn.BorderBrush = LiquidGlassTheme.CreateDangerBrush();
                killBtn.Child = LiquidGlassTheme.CreateSfIcon("close", 10.5, Brushes.White);
            };
            killBtn.MouseLeave += delegate
            {
                killBtn.Background = _killSoftFill;
                killBtn.BorderBrush = _killSoftRim;
                killBtn.Child = LiquidGlassTheme.CreateSfIcon("close", 10.5, LiquidGlassTheme.CreateDangerBrush());
            };
            killBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                KillBackgroundApp(app);
            };
            actions.Children.Add(killBtn);

            Grid.SetColumn(actions, 2);
            g.Children.Add(actions);

            row.Child = g;
            return row;
        }

        private static IntPtr FindBestLiveAppWindow(string processName, List<int> pids)
        {
            if (!string.IsNullOrEmpty(processName))
            {
                IntPtr h = ShellController.FindProcessWindow(processName);
                if (h != IntPtr.Zero) return h;

                if (string.Equals(processName, "wallpaper32", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(processName, "wallpaper64", StringComparison.OrdinalIgnoreCase))
                {
                    h = ShellController.FindProcessWindow("wallpaperui");
                    if (h != IntPtr.Zero) return h;
                }
                else if (string.Equals(processName, "nvcontainer", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(processName, "NVDisplay.Container", StringComparison.OrdinalIgnoreCase))
                {
                    h = ShellController.FindProcessWindow("NVIDIA App");
                    if (h != IntPtr.Zero) return h;
                    h = ShellController.FindProcessWindow("nvcplui");
                    if (h != IntPtr.Zero) return h;
                }
                else if (string.Equals(processName, "steam", StringComparison.OrdinalIgnoreCase))
                {
                    h = ShellController.FindProcessWindow("steamwebhelper");
                    if (h != IntPtr.Zero) return h;
                }
            }

            if (pids == null || pids.Count == 0) return IntPtr.Zero;

            HashSet<uint> pidSet = new HashSet<uint>();
            for (int i = 0; i < pids.Count; i++)
            {
                if (pids[i] > 0) pidSet.Add((uint)pids[i]);
            }
            if (pidSet.Count == 0) return IntPtr.Zero;

            IntPtr foundTitled = IntPtr.Zero;
            IntPtr foundUntitled = IntPtr.Zero;
            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lp)
            {
                if (hWnd == IntPtr.Zero || !NativeMethods.IsWindow(hWnd)) return true;
                bool hiddenBySpace = ShellController.Instance != null && ShellController.Instance.IsWindowHiddenBySpaces(hWnd);
                if (!NativeMethods.IsWindowVisible(hWnd) && !hiddenBySpace) return true;

                if (!hiddenBySpace)
                {
                    int cloaked = 0;
                    NativeMethods.DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int));
                    if (cloaked != 0) return true;
                }

                bool coversMon = NativeMethods.CoversWholeMonitor(hWnd);
                if (NativeMethods.GetWindow(hWnd, 4) != IntPtr.Zero && !coversMon) return true;

                int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                if (((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0 ||
                     (exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0) && !coversMon)
                {
                    return true;
                }

                bool isIconic = NativeMethods.IsIconic(hWnd);
                if (!isIconic && !hiddenBySpace && !coversMon)
                {
                    NativeMethods.RECT rc;
                    if (NativeMethods.GetWindowRect(hWnd, out rc))
                    {
                        if (rc.Right - rc.Left < 40 || rc.Bottom - rc.Top < 40) return true;
                    }
                }

                uint pid = 0;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                if (pid == 0) return true;

                StringBuilder cls = new StringBuilder(96);
                NativeMethods.GetClassName(hWnd, cls, cls.Capacity);
                string clsName = cls.ToString();
                if (clsName == "CEF-OSC-WIDGET") return true;

                uint hostedPid = ShellController.ResolveHostedAppPid(hWnd, pid, clsName);
                if (!pidSet.Contains(pid) && !pidSet.Contains(hostedPid)) return true;

                string rawTitle = NativeMethods.GetWindowTextSafe(hWnd);
                if (ShellController.IsIgnoredChromiumHelperWindow(clsName, rawTitle, coversMon)) return true;

                if (!string.IsNullOrEmpty(rawTitle))
                {
                    foundTitled = hWnd;
                    return false;
                }
                if (foundUntitled == IntPtr.Zero) foundUntitled = hWnd;
                return true;
            }, IntPtr.Zero);

            return foundTitled != IntPtr.Zero ? foundTitled : foundUntitled;
        }

        private static string ResolveLiveExePath(BackgroundAppItem app)
        {
            if (app == null) return "";
            if (!string.IsNullOrEmpty(app.ExePath) && File.Exists(app.ExePath))
            {
                return app.ExePath;
            }
            if (app.Pids != null)
            {
                for (int i = 0; i < app.Pids.Count; i++)
                {
                    if (app.Pids[i] <= 0) continue;
                    string path = NativeMethods.GetProcessImagePathSafe((uint)app.Pids[i]);
                    if (!string.IsNullOrEmpty(path) && File.Exists(path)) return path;
                }
            }
            if (app.Pid > 0)
            {
                string p = NativeMethods.GetProcessImagePathSafe((uint)app.Pid);
                if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
            }
            return app.ExePath ?? "";
        }

        private void ActivateResolvedWindow(BackgroundAppItem app, IntPtr target)
        {
            if (ShellController.Instance != null)
            {
                ShellController.Instance.RevealWindowForActivation(target);
            }
            bool activated = NativeMethods.TryForceForegroundWindow(target);
            uint pid = 0;
            NativeMethods.GetWindowThreadProcessId(target, out pid);
            if (pid != 0)
            {
                StringBuilder cls = new StringBuilder(96);
                NativeMethods.GetClassName(target, cls, cls.Capacity);
                pid = ShellController.ResolveHostedAppPid(target, pid, cls.ToString());
                if (!activated && !NativeMethods.IsCurrentProcessElevated() &&
                    pid != 0 && NativeMethods.IsProcessElevated(pid))
                {
                    if (ShellController.Instance != null)
                    {
                        string label = !string.IsNullOrEmpty(app.DisplayName) ? app.DisplayName : "Приложение";
                        ShellController.Instance.ShowOsd("shield", label + ": окно от админа — перезапустите Tahoe от админа", -1.0);
                    }
                }
                if (ShellController.Instance != null && pid != 0 && pid != ShellController.Instance.SelfPid)
                {
                    ShellController.Instance.NoteWindowActivated(pid, target);
                }
            }
        }

        private static bool IsChromiumOrQtTrayApp(string processName)
        {
            if (string.IsNullOrEmpty(processName)) return false;
            return string.Equals(processName, "chrome", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "msedge", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "brave", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "opera", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "firefox", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "Discord", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "Spotify", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "iMe", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "Telegram", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "YandexMusic", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "Яндекс Музыка", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "steam", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "EpicGamesLauncher", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "Code", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "RobloxPlayerBeta", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsAnyPidElevated(List<int> pids, int mainPid)
        {
            try
            {
                if (pids != null)
                {
                    for (int i = 0; i < pids.Count; i++)
                    {
                        if (pids[i] > 0 && NativeMethods.IsProcessElevated((uint)pids[i])) return true;
                    }
                }
                if (mainPid > 0 && NativeMethods.IsProcessElevated((uint)mainPid)) return true;
            }
            catch { }
            return false;
        }

        private static IntPtr FindStrictHiddenAppFrameWindow(List<int> pids)
        {
            if (pids == null || pids.Count == 0) return IntPtr.Zero;
            HashSet<uint> pidSet = new HashSet<uint>();
            for (int i = 0; i < pids.Count; i++)
            {
                if (pids[i] > 0) pidSet.Add((uint)pids[i]);
            }
            if (pidSet.Count == 0) return IntPtr.Zero;

            const int WS_SYSMENU = 0x00080000;
            const int WS_MINIMIZEBOX = 0x00020000;
            IntPtr found = IntPtr.Zero;
            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lp)
            {
                if (hWnd == IntPtr.Zero || !NativeMethods.IsWindow(hWnd)) return true;
                if (NativeMethods.GetWindow(hWnd, 4) != IntPtr.Zero) return true;

                int cloaked = 0;
                NativeMethods.DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int));
                if (cloaked != 0) return true;

                int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0 ||
                    (exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0)
                {
                    return true;
                }

                int style = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_STYLE);
                bool hasFrameBits = ((style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION) ||
                                    ((style & WS_SYSMENU) != 0) ||
                                    ((style & WS_MINIMIZEBOX) != 0);
                if (!hasFrameBits) return true;

                uint pid = 0;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                if (pid == 0 || !pidSet.Contains(pid)) return true;

                StringBuilder cls = new StringBuilder(96);
                NativeMethods.GetClassName(hWnd, cls, cls.Capacity);
                string clsName = cls.ToString();
                if (clsName.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase) ||
                    clsName == "IME" || clsName == "MSCTFIME UI" ||
                    clsName.IndexOf("GDI+", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    clsName == "CEF-OSC-WIDGET" || clsName == "ApplicationFrameWindow" ||
                    clsName == "tooltips_class32" ||
                    clsName.IndexOf("ToolSaveBits", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                string title = NativeMethods.GetWindowTextSafe(hWnd);
                if (string.IsNullOrEmpty(title) ||
                    string.Equals(title.Trim(), "Hidden Window", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (!NativeMethods.IsIconic(hWnd))
                {
                    NativeMethods.RECT rc;
                    if (NativeMethods.GetWindowRect(hWnd, out rc))
                    {
                        if (rc.Right - rc.Left < 240 || rc.Bottom - rc.Top < 160) return true;
                    }
                }

                found = hWnd;
                return false;
            }, IntPtr.Zero);
            return found;
        }

        public static string DescribeRestoreAction(BackgroundAppItem app)
        {
            if (app == null) return "NONE";

            IntPtr target = FindBestLiveAppWindow(app.ProcessName, app.Pids);
            if (target != IntPtr.Zero)
            {
                return "WINDOW:" + target.ToInt64().ToString(CultureInfo.InvariantCulture);
            }

            string liveExePath = ResolveLiveExePath(app);
            string aumid = !string.IsNullOrEmpty(app.PackageAumid) ? app.PackageAumid : ResolveWindowsAppsAumid(liveExePath);
            string specialCmd;
            string specialArgs;
            if (ResolveSpecialLaunchTarget(app.ProcessName, liveExePath, aumid, out specialCmd, out specialArgs))
            {
                if (string.Equals(specialCmd, "@tray-context", StringComparison.OrdinalIgnoreCase))
                {
                    return "TRAY_CONTEXT:" + (!string.IsNullOrEmpty(app.TrayTooltip) ? app.TrayTooltip : app.DisplayName);
                }
                if (string.Equals(specialCmd, "@native-tray", StringComparison.OrdinalIgnoreCase))
                {
                    return "TRAY_OVERFLOW:" + specialArgs;
                }
                return "SPECIAL:" + specialCmd + (string.IsNullOrEmpty(specialArgs) ? "" : (" " + specialArgs));
            }

            if (!IsChromiumOrQtTrayApp(app.ProcessName))
            {
                if (!NativeMethods.IsCurrentProcessElevated() &&
                    IsAnyPidElevated(app.Pids, app.Pid) &&
                    string.Equals(app.ProcessName, "MSIAfterburner", StringComparison.OrdinalIgnoreCase))
                {
                    return "TRAY_INVOKE:ELEVATED_MSI_AFTERBURNER";
                }

                IntPtr hiddenFrame = FindStrictHiddenAppFrameWindow(app.Pids);
                if (hiddenFrame != IntPtr.Zero)
                {
                    return "HIDDEN_FRAME:" + hiddenFrame.ToInt64().ToString(CultureInfo.InvariantCulture);
                }
            }

            if (!string.IsNullOrEmpty(liveExePath) && File.Exists(liveExePath))
            {
                if (string.Equals(app.ProcessName, "MSIAfterburner", StringComparison.OrdinalIgnoreCase) &&
                    !NativeMethods.IsCurrentProcessElevated())
                {
                    return "TRAY_INVOKE:ELEVATED_MSI_AFTERBURNER";
                }
                return "EXE:" + liveExePath;
            }

            return "TRAY_OVERFLOW:" + app.DisplayName;
        }

        private void ActivateViaTrayOrFallback(BackgroundAppItem app, bool contextMenu, string fallbackOsdMessage)
        {
            if (app == null)
            {
                OpenNativeTraySafely(fallbackOsdMessage);
                return;
            }

            List<int> pidsCopy = app.Pids != null ? new List<int>(app.Pids) : new List<int>();
            string procName = app.ProcessName ?? "";
            string dispName = app.DisplayName ?? "";
            string tip = app.TrayTooltip ?? "";
            Dispatcher uiDisp = Dispatcher;

            ThreadPool.QueueUserWorkItem(delegate
            {
                // 1. Direct zero-taskbar trigger (e.g. fyne.io/systray SystrayClass apps like net-merge)
                if (TrayIconHelper.TryTriggerDirectTrayIcon(pidsCopy, procName, contextMenu))
                {
                    return;
                }

                // 2. Fallback to UIA + temporary native tray activation for arbitrary tray apps
                bool prepared = false;
                if (uiDisp != null && !uiDisp.HasShutdownStarted)
                {
                    try
                    {
                        uiDisp.Invoke(new Action(delegate
                        {
                            bool hideEnabled = (ShellController.Instance != null &&
                                                ShellController.Instance.Config != null &&
                                                ShellController.Instance.Config.HideWindowsTaskbar);
                            bool alreadyShown = (ShellController.Instance != null && ShellController.Instance.TaskbarTemporarilyShown);
                            bool shouldAutoHide = hideEnabled && !alreadyShown;

                            if (hideEnabled && ShellController.Instance != null)
                            {
                                ShellController.Instance.TaskbarTemporarilyShown = true;
                            }
                            Interlocked.Increment(ref _trayActivationDepth);
                            if (shouldAutoHide)
                            {
                                StartTrayAutoHideWatcher();
                            }
                            prepared = true;
                        }));
                    }
                    catch { }
                }

                if (!prepared)
                {
                    Interlocked.Increment(ref _trayActivationDepth);
                }

                bool ok = false;
                try
                {
                    ok = TrayIconHelper.TryActivateTrayIcon(procName, dispName, tip, contextMenu);
                }
                catch
                {
                    ok = false;
                }
                finally
                {
                    _trayPeekStartedUtc = DateTime.UtcNow;
                    if (Interlocked.Decrement(ref _trayActivationDepth) < 0)
                    {
                        Interlocked.Exchange(ref _trayActivationDepth, 0);
                    }
                }

                if (!ok && uiDisp != null && !uiDisp.HasShutdownStarted)
                {
                    try
                    {
                        uiDisp.BeginInvoke(new Action(delegate
                        {
                            OpenNativeTraySafely(fallbackOsdMessage, true);
                        }));
                    }
                    catch { }
                }
            });
        }

        private void RestoreBackgroundApp(BackgroundAppItem app)
        {
            if (app == null) return;
            TrayIconHelper.PreGrantForegroundForDirectTray(app.Pids, app.ProcessName);
            _isClosing = false;
            Hide();
            try
            {
                // Tier 1: live visible or space-hidden window across all matching process PIDs / companion UI
                IntPtr target = FindBestLiveAppWindow(app.ProcessName, app.Pids);
                if (target != IntPtr.Zero)
                {
                    ActivateResolvedWindow(app, target);
                    return;
                }

                // Tier 2: special tray-only / daemon / URI / split-UI / MSIX launch targets
                string liveExePath = ResolveLiveExePath(app);
                string aumid = !string.IsNullOrEmpty(app.PackageAumid) ? app.PackageAumid : ResolveWindowsAppsAumid(liveExePath);
                string specialCmd;
                string specialArgs;
                if (ResolveSpecialLaunchTarget(app.ProcessName, liveExePath, aumid, out specialCmd, out specialArgs))
                {
                    if (string.Equals(specialCmd, "@tray-context", StringComparison.OrdinalIgnoreCase))
                    {
                        ActivateViaTrayOrFallback(app, true, specialArgs);
                    }
                    else if (string.Equals(specialCmd, "@native-tray", StringComparison.OrdinalIgnoreCase))
                    {
                        ActivateViaTrayOrFallback(app, false, specialArgs);
                    }
                    else
                    {
                        ShellController.RunProcess(specialCmd, specialArgs);
                    }
                    return;
                }

                // Tier 3: strict hidden framed UI window (non-Chromium/Qt tray apps like DSX / Afterburner / AnyDesk)
                if (!IsChromiumOrQtTrayApp(app.ProcessName))
                {
                    if (!NativeMethods.IsCurrentProcessElevated() &&
                        IsAnyPidElevated(app.Pids, app.Pid) &&
                        string.Equals(app.ProcessName, "MSIAfterburner", StringComparison.OrdinalIgnoreCase))
                    {
                        ActivateViaTrayOrFallback(app, false, "MSI Afterburner (от админа): откройте в трее или перезапустите Tahoe от админа");
                        return;
                    }

                    IntPtr hiddenFrame = FindStrictHiddenAppFrameWindow(app.Pids);
                    if (hiddenFrame != IntPtr.Zero)
                    {
                        int swCmd = NativeMethods.IsIconic(hiddenFrame) ? NativeMethods.SW_RESTORE : NativeMethods.SW_SHOW;
                        NativeMethods.ShowWindowAsync(hiddenFrame, swCmd);
                        ActivateResolvedWindow(app, hiddenFrame);
                        if (NativeMethods.IsWindowVisible(hiddenFrame))
                        {
                            return;
                        }
                    }
                }

                // Tier 4: re-launch single-instance GUI executable so it pops its own tray window
                if (!string.IsNullOrEmpty(liveExePath) && File.Exists(liveExePath))
                {
                    if (string.Equals(app.ProcessName, "MSIAfterburner", StringComparison.OrdinalIgnoreCase) &&
                        !NativeMethods.IsCurrentProcessElevated())
                    {
                        ActivateViaTrayOrFallback(app, false, "MSI Afterburner (от админа): откройте в трее или перезапустите Tahoe от админа");
                        return;
                    }
                    ShellController.RunProcess(liveExePath, "");
                    return;
                }

                // Tier 5: fallback via direct UIA tray activation or Windows tray overflow
                ActivateViaTrayOrFallback(app, false, (!string.IsNullOrEmpty(app.DisplayName) ? app.DisplayName : "Программа") + ": выберите значок в системном трее");
            }
            catch { }
        }

        private void KillBackgroundApp(BackgroundAppItem app)
        {
            if (app == null) return;
            int killed = 0;
            bool accessDenied = false;
            try
            {
                if (!string.IsNullOrEmpty(app.ProcessName))
                {
                    Process[] procs = Process.GetProcessesByName(app.ProcessName);
                    for (int i = 0; i < procs.Length; i++)
                    {
                        try
                        {
                            procs[i].Kill();
                            killed++;
                        }
                        catch (Win32Exception)
                        {
                            accessDenied = true;
                        }
                        catch (UnauthorizedAccessException)
                        {
                            accessDenied = true;
                        }
                        catch { }
                        finally { try { procs[i].Dispose(); } catch { } }
                    }
                }
                else
                {
                    using (Process p = Process.GetProcessById(app.Pid))
                    {
                        p.Kill();
                        killed++;
                    }
                }
            }
            catch (Win32Exception)
            {
                accessDenied = true;
            }
            catch (UnauthorizedAccessException)
            {
                accessDenied = true;
            }
            catch { }

            if (killed == 0 && accessDenied && !NativeMethods.IsCurrentProcessElevated() && ShellController.Instance != null)
            {
                string label = !string.IsNullOrEmpty(app.DisplayName) ? app.DisplayName : "процесс";
                ShellController.Instance.ShowOsd("shield", "Нет прав для завершения " + label + " — запустите Tahoe от админа", -1.0);
            }

            DispatcherTimer delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            delay.Tick += delegate
            {
                delay.Stop();
                if (IsVisible) RefreshTasks();
            };
            delay.Start();
        }
    }
}
