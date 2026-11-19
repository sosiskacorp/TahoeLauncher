using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MacOSTahoe
{
    public class NetworkMenuWindow : Window
    {
        private static readonly Brush _dotInactiveDark = FreezeBrush(Color.FromArgb(50, 255, 255, 255));
        private static readonly Brush _dotInactiveLight = FreezeBrush(Color.FromArgb(28, 18, 24, 38));
        private static readonly Brush _noRadioBgDark = FreezeBrush(Color.FromArgb(40, 255, 255, 255));
        private static readonly Brush _noRadioBgLight = FreezeBrush(Color.FromArgb(24, 18, 24, 38));
        private static readonly Brush _toggleRimDark = FreezeBrush(Color.FromArgb(62, 255, 255, 255));
        private static readonly Brush _toggleRimLight = FreezeBrush(Color.FromArgb(52, 20, 26, 42));

        private sealed class DetailRowRefs
        {
            public Grid Container;
            public TextBlock Label;
            public TextBlock Value;
        }

        private sealed class ActionRowRefs
        {
            public Border Row;
            public Border IconHost;
            public string IconName;
            public TextBlock Title;
            public TextBlock Sub;
            public Border ChevronHost;
        }

        private Border _card;
        private Grid _cardInner;
        private Border _sheenOverlay;
        private TranslateTransform _translateTransform;
        private ScaleTransform _scaleTransform;
        private bool _isClosing = false;

        // Master Wi-Fi row
        private Border _wifiToggleRow;
        private Border _wifiMasterDot;
        private TextBlock _wifiMasterTitle;
        private TextBlock _wifiMasterSub;
        private Border _wifiMacToggle;
        private Action<bool> _setWifiToggleVisual;
        private Border _wifiNoRadioBadge;
        private TextBlock _wifiNoRadioText;

        // Active network status card
        private Border _connRowCard;
        private Border _connStatusDot;
        private TextBlock _statusTitle;
        private TextBlock _statusSubtitle;
        private Border _connLockHost;
        private Border _connCheckHost;

        // Details card
        private Border _detailsCard;
        private DetailRowRefs _adapterRow;
        private DetailRowRefs _ipRow;
        private DetailRowRefs _speedRow;
        private DetailRowRefs _signalRow;

        private readonly List<ActionRowRefs> _actionRows = new List<ActionRowRefs>();

        private static Brush FreezeBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        public NetworkMenuWindow()
        {
            Title = "Сеть";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Width = 336;
            SizeToContent = SizeToContent.Height;
            MaxHeight = SystemParameters.WorkArea.Height - 40;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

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
            };

            Deactivated += delegate
            {
                if (!_isClosing && IsVisible) HideAnimated();
            };

            NetworkHelper.WifiStateChanged += OnNetworkUpdated;
            NetworkHelper.StatusUpdated += OnNetworkUpdated;
        }

        private void OnNetworkUpdated()
        {
            if (!Dispatcher.HasShutdownStarted)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (IsVisible) RefreshNetwork();
                }));
            }
        }

        private void BuildUI()
        {
            _actionRows.Clear();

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
                Height = 32.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            _cardInner.Children.Add(_sheenOverlay);

            StackPanel root = new StackPanel { Margin = new Thickness(14) };

            // 1. WI-FI MASTER TOGGLE ROW
            _wifiToggleRow = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 10)
            };

            Grid wifiGrid = new Grid();
            wifiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            wifiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            wifiGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _wifiMasterDot = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateAccentGradientBrush(),
                Margin = new Thickness(0, 0, 9, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = LiquidGlassTheme.CreateSfIcon("wifi", 14.0, Brushes.White)
            };
            Grid.SetColumn(_wifiMasterDot, 0);
            wifiGrid.Children.Add(_wifiMasterDot);

            StackPanel wifiLabels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _wifiMasterTitle = new TextBlock
            {
                Text = "Wi-Fi",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            };
            _wifiMasterSub = new TextBlock
            {
                Text = "Адаптер активен",
                FontSize = 10,
                Foreground = LiquidGlassTheme.MutedTextBrush
            };
            wifiLabels.Children.Add(_wifiMasterTitle);
            wifiLabels.Children.Add(_wifiMasterSub);
            Grid.SetColumn(wifiLabels, 1);
            wifiGrid.Children.Add(wifiLabels);

            StackPanel switchHost = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _wifiMacToggle = LiquidGlassTheme.CreateMacToggle(NetworkHelper.IsWifiEnabled, delegate(bool nextState)
            {
                if (!NetworkHelper.HasWifiRadio) return;
                NetworkHelper.SetWifiEnabled(nextState);
                UpdateWifiSwitchUI(nextState);
            }, out _setWifiToggleVisual);
            switchHost.Children.Add(_wifiMacToggle);

            _wifiNoRadioBadge = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 3, 8, 3),
                Background = _noRadioBgDark,
                Visibility = Visibility.Collapsed
            };
            _wifiNoRadioText = new TextBlock
            {
                Text = "Нет",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.MutedTextBrush
            };
            _wifiNoRadioBadge.Child = _wifiNoRadioText;
            switchHost.Children.Add(_wifiNoRadioBadge);

            Grid.SetColumn(switchHost, 2);
            wifiGrid.Children.Add(switchHost);

            _wifiToggleRow.Child = wifiGrid;
            root.Children.Add(_wifiToggleRow);

            // 2. ACTIVE CONNECTION HEADER ROW (SF wifi / ethernet / lock / check)
            _connRowCard = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 9, 10, 9),
                Margin = new Thickness(0, 0, 0, 10)
            };

            Grid headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _connStatusDot = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(15),
                Background = LiquidGlassTheme.CreateAccentGradientBrush(),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = LiquidGlassTheme.CreateSfIcon("wifi", 15.0, Brushes.White)
            };
            Grid.SetColumn(_connStatusDot, 0);
            headerGrid.Children.Add(_connStatusDot);

            StackPanel titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _statusTitle = new TextBlock
            {
                Text = "Подключение к сети",
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _statusSubtitle = new TextBlock
            {
                Text = "Проверка состояния...",
                FontSize = 10.5,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0)
            };
            titles.Children.Add(_statusTitle);
            titles.Children.Add(_statusSubtitle);
            Grid.SetColumn(titles, 1);
            headerGrid.Children.Add(titles);

            StackPanel badges = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            };
            _connLockHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
                Visibility = Visibility.Collapsed,
                Child = LiquidGlassTheme.CreateSfIcon("lock", 12.5, LiquidGlassTheme.MutedTextBrush)
            };
            _connCheckHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Child = LiquidGlassTheme.CreateSfIcon("check", 13.5, LiquidGlassTheme.AccentBlueBrush)
            };
            badges.Children.Add(_connLockHost);
            badges.Children.Add(_connCheckHost);
            Grid.SetColumn(badges, 2);
            headerGrid.Children.Add(badges);

            _connRowCard.Child = headerGrid;
            root.Children.Add(_connRowCard);

            // 3. CONNECTION DETAILS CARD
            _detailsCard = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 10)
            };

            StackPanel detailsStack = new StackPanel();
            _adapterRow = CreateDetailRow("Адаптер", "Ethernet");
            _ipRow = CreateDetailRow("IP-адрес", "192.168.1.1");
            _speedRow = CreateDetailRow("Скорость", "1 Гбит/с");
            _signalRow = CreateDetailRow("Сигнал Wi-Fi", "Отличный");

            detailsStack.Children.Add(_adapterRow.Container);
            detailsStack.Children.Add(_ipRow.Container);
            detailsStack.Children.Add(_speedRow.Container);
            detailsStack.Children.Add(_signalRow.Container);
            _detailsCard.Child = detailsStack;
            root.Children.Add(_detailsCard);

            // 4. QUICK ACTIONS
            Border wifiNetworksRow = CreateClickableAction("wifi", "Поиск и подключение к Wi-Fi...", "Открыть системный список сетей Windows", delegate
            {
                ShellController.RunProcess("explorer.exe", "ms-settings:network-wifi");
                HideAnimated();
            });
            root.Children.Add(wifiNetworksRow);

            Border settingsRow = CreateClickableAction("settings", "Параметры сети и Интернета...", "", delegate
            {
                ShellController.RunProcess("explorer.exe", "ms-settings:network");
                HideAnimated();
            });
            settingsRow.Margin = new Thickness(0, 5, 0, 0);
            root.Children.Add(settingsRow);

            _cardInner.Children.Add(root);
            _card.Child = _cardInner;
            Content = _card;
        }

        private DetailRowRefs CreateDetailRow(string label, string val)
        {
            Grid g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock lbl = new TextBlock
            {
                Text = label,
                FontSize = 11,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 0);
            g.Children.Add(lbl);

            TextBlock valueTb = new TextBlock
            {
                Text = val,
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Right,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(valueTb, 1);
            g.Children.Add(valueTb);

            return new DetailRowRefs { Container = g, Label = lbl, Value = valueTb };
        }

        private Border CreateClickableAction(string sfIcon, string title, string sub, Action onClick)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
                Cursor = Cursors.Hand
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border iconHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 9, 0),
                Child = LiquidGlassTheme.CreateSfIcon(sfIcon, 14.0, LiquidGlassTheme.SecondaryTextBrush)
            };
            Grid.SetColumn(iconHost, 0);
            g.Children.Add(iconHost);

            StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock titleTb = new TextBlock
            {
                Text = title,
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            };
            sp.Children.Add(titleTb);

            TextBlock subTb = null;
            if (!string.IsNullOrEmpty(sub))
            {
                subTb = new TextBlock
                {
                    Text = sub,
                    FontSize = 10,
                    Foreground = LiquidGlassTheme.MutedTextBrush,
                    Margin = new Thickness(0, 1, 0, 0)
                };
                sp.Children.Add(subTb);
            }
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);

            Border chevronHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
                Child = LiquidGlassTheme.CreateSfIcon("chevron-right", 12.5, LiquidGlassTheme.MutedTextBrush)
            };
            Grid.SetColumn(chevronHost, 2);
            g.Children.Add(chevronHost);

            b.Child = g;

            ActionRowRefs refs = new ActionRowRefs
            {
                Row = b,
                IconHost = iconHost,
                IconName = sfIcon,
                Title = titleTb,
                Sub = subTb,
                ChevronHost = chevronHost
            };
            _actionRows.Add(refs);

            b.MouseEnter += delegate
            {
                b.Background = LiquidGlassTheme.CreateAccentGradientBrush();
                titleTb.Foreground = Brushes.White;
                if (subTb != null) subTb.Foreground = Brushes.White;
                iconHost.Child = LiquidGlassTheme.CreateSfIcon(sfIcon, 14.0, Brushes.White);
                chevronHost.Child = LiquidGlassTheme.CreateSfIcon("chevron-right", 12.5, Brushes.White);
            };
            b.MouseLeave += delegate
            {
                b.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                titleTb.Foreground = LiquidGlassTheme.PrimaryTextBrush;
                if (subTb != null) subTb.Foreground = LiquidGlassTheme.MutedTextBrush;
                iconHost.Child = LiquidGlassTheme.CreateSfIcon(sfIcon, 14.0, LiquidGlassTheme.SecondaryTextBrush);
                chevronHost.Child = LiquidGlassTheme.CreateSfIcon("chevron-right", 12.5, LiquidGlassTheme.MutedTextBrush);
            };
            b.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return b;
        }

        public void ApplyThemeVisuals()
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            _card.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
            _card.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            _sheenOverlay.Background = LiquidGlassTheme.CreateTopSheenBrush();

            Brush tileBg = LiquidGlassTheme.CreateGlassTileBrush(false);
            Brush divider = LiquidGlassTheme.DividerBrush;

            _wifiToggleRow.Background = tileBg;
            _wifiToggleRow.BorderBrush = divider;
            _wifiMasterTitle.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            _wifiMasterSub.Foreground = LiquidGlassTheme.MutedTextBrush;
            if (_wifiMacToggle != null) _wifiMacToggle.BorderBrush = dark ? _toggleRimDark : _toggleRimLight;
            _wifiNoRadioBadge.Background = dark ? _noRadioBgDark : _noRadioBgLight;
            _wifiNoRadioText.Foreground = LiquidGlassTheme.MutedTextBrush;

            _connRowCard.Background = tileBg;
            _connRowCard.BorderBrush = divider;
            _statusTitle.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            _statusSubtitle.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            _connLockHost.Child = LiquidGlassTheme.CreateSfIcon("lock", 12.5, LiquidGlassTheme.MutedTextBrush);
            _connCheckHost.Child = LiquidGlassTheme.CreateSfIcon("check", 13.5, LiquidGlassTheme.AccentBlueBrush);

            _detailsCard.Background = tileBg;
            _detailsCard.BorderBrush = divider;
            ApplyDetailRowTheme(_adapterRow);
            ApplyDetailRowTheme(_ipRow);
            ApplyDetailRowTheme(_speedRow);
            ApplyDetailRowTheme(_signalRow);

            for (int i = 0; i < _actionRows.Count; i++)
            {
                ActionRowRefs r = _actionRows[i];
                r.Row.Background = tileBg;
                r.Row.BorderBrush = divider;
                r.Title.Foreground = LiquidGlassTheme.PrimaryTextBrush;
                if (r.Sub != null) r.Sub.Foreground = LiquidGlassTheme.MutedTextBrush;
                r.IconHost.Child = LiquidGlassTheme.CreateSfIcon(r.IconName, 14.0, LiquidGlassTheme.SecondaryTextBrush);
                r.ChevronHost.Child = LiquidGlassTheme.CreateSfIcon("chevron-right", 12.5, LiquidGlassTheme.MutedTextBrush);
            }
        }

        private static void ApplyDetailRowTheme(DetailRowRefs row)
        {
            if (row == null) return;
            row.Label.Foreground = LiquidGlassTheme.MutedTextBrush;
            row.Value.Foreground = LiquidGlassTheme.PrimaryTextBrush;
        }

        private void UpdateWifiSwitchUI(bool enabled)
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            if (!NetworkHelper.HasWifiRadio)
            {
                _wifiMacToggle.Visibility = Visibility.Collapsed;
                _wifiNoRadioBadge.Visibility = Visibility.Visible;
                _wifiMasterSub.Text = "Адаптер не найден";
                _wifiMasterDot.Background = dark ? _dotInactiveDark : _dotInactiveLight;
                _wifiMasterDot.Child = LiquidGlassTheme.CreateSfIcon("wifi", 14.0, LiquidGlassTheme.MutedTextBrush);
                return;
            }

            _wifiMacToggle.Visibility = Visibility.Visible;
            _wifiNoRadioBadge.Visibility = Visibility.Collapsed;
            if (_setWifiToggleVisual != null) _setWifiToggleVisual(enabled);

            _wifiMasterSub.Text = enabled ? "Включён" : "Выключен";
            _wifiMasterDot.Background = enabled
                ? (Brush)LiquidGlassTheme.CreateAccentGradientBrush()
                : (dark ? _dotInactiveDark : _dotInactiveLight);
            _wifiMasterDot.Child = LiquidGlassTheme.CreateSfIcon("wifi", 14.0, enabled ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush);
        }

        public void RefreshState()
        {
            RefreshNetwork();
        }

        public void RefreshNetwork()
        {
            ApplyThemeVisuals();
            UpdateWifiSwitchUI(NetworkHelper.IsWifiEnabled);

            bool dark = LiquidGlassTheme.IsDarkMode;
            NetworkStatusInfo info = NetworkHelper.CachedStatus ?? new NetworkStatusInfo();
            if (info.IsConnected)
            {
                _statusTitle.Text = info.ConnectionTitle;
                _statusSubtitle.Text = "Подключено • Доступ в Интернет";
                _adapterRow.Value.Text = info.InterfaceName;
                _ipRow.Value.Text = string.IsNullOrEmpty(info.IpAddress) ? "DHCP" : info.IpAddress;
                _speedRow.Value.Text = string.IsNullOrEmpty(info.Speed) ? "Авто" : info.Speed;

                _connStatusDot.Background = LiquidGlassTheme.CreateAccentGradientBrush();
                _connCheckHost.Visibility = Visibility.Visible;

                if (info.Kind == NetworkKind.WiFi)
                {
                    _connStatusDot.Child = LiquidGlassTheme.CreateSfIcon("wifi", 15.0, Brushes.White);
                    _connLockHost.Visibility = Visibility.Visible;
                    _signalRow.Container.Visibility = Visibility.Visible;
                    _signalRow.Value.Text = string.IsNullOrEmpty(info.SignalStrength) ? "Хороший" : info.SignalStrength;
                }
                else
                {
                    _connStatusDot.Child = LiquidGlassTheme.CreateSfIcon("ethernet", 15.0, Brushes.White);
                    _connLockHost.Visibility = Visibility.Collapsed;
                    _signalRow.Container.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                bool wifiOn = NetworkHelper.HasWifiRadio && NetworkHelper.IsWifiEnabled;
                _statusTitle.Text = !NetworkHelper.HasWifiRadio
                    ? "Адаптер Wi-Fi не найден"
                    : (wifiOn ? "Сеть не подключена" : "Wi-Fi выключен");
                _statusSubtitle.Text = !NetworkHelper.HasWifiRadio
                    ? "Проверьте кабель Ethernet или параметры"
                    : (wifiOn ? "Выберите сеть для подключения" : "Включите Wi-Fi для поиска сетей");
                _adapterRow.Value.Text = "Не активны";
                _ipRow.Value.Text = "—";
                _speedRow.Value.Text = "0 Мбит/с";
                _signalRow.Container.Visibility = Visibility.Collapsed;

                _connLockHost.Visibility = Visibility.Collapsed;
                _connCheckHost.Visibility = Visibility.Collapsed;
                _connStatusDot.Background = dark ? _dotInactiveDark : _dotInactiveLight;
                _connStatusDot.Child = LiquidGlassTheme.CreateSfIcon(wifiOn ? "info" : "wifi", 15.0, LiquidGlassTheme.PrimaryTextBrush);
            }
        }

        public void ShowAnimated()
        {
            _isClosing = false;
            NetworkHelper.RefreshStatusAsync();
            RefreshNetwork();
            Left = Math.Max(10, SystemParameters.PrimaryScreenWidth - Width - 110);
            Top = (ShellController.Instance != null && ShellController.Instance.Config.ShowTopBar) ? 34 : 12;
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
            _card.Opacity = 0.0;
            Show();
            Activate();

            AnimationHelper.SpringSlideDownIn(_card, _translateTransform, _scaleTransform, -14.0, 240);
        }

        public void HideAnimated(Action onCompleted = null)
        {
            if (_isClosing || !IsVisible) return;
            _isClosing = true;
            AnimationHelper.SlideUpAndFadeOut(_card, _translateTransform, -12.0, 130, delegate
            {
                Hide();
                _isClosing = false;
                if (onCompleted != null) onCompleted();
            });
        }
    }
}
