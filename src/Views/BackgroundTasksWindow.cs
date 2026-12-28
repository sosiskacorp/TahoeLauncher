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

    public partial class BackgroundTasksWindow : Window, IThemeRefreshable
    {
        private static readonly Brush _killSoftFill = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(34, 255, 69, 58));
        private static readonly Brush _killSoftRim = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(75, 255, 69, 58));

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

    }
}
