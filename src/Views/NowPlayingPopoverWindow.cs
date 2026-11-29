using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MacOSTahoe
{
    /// <summary>
    /// macOS-style Liquid Glass Now Playing popover triggered from the TopBar media pill.
    /// Features artwork-tinted ambient glow, live equalizer bars, interactive timeline scrubber,
    /// skip +/-10s, shuffle/repeat, multi-session switcher, source app activation, and AirPlay output strip.
    /// </summary>
    public class NowPlayingPopoverWindow : Window
    {
        private static readonly Brush _chipInactiveDark = FreezeBrush(Color.FromArgb(46, 255, 255, 255));
        private static readonly Brush _chipInactiveLight = FreezeBrush(Color.FromArgb(26, 18, 24, 38));
        private static readonly Brush _chipHoverDark = FreezeBrush(Color.FromArgb(74, 255, 255, 255));
        private static readonly Brush _chipHoverLight = FreezeBrush(Color.FromArgb(44, 18, 24, 38));
        private static readonly Brush _coverBgDark = FreezeBrush(Color.FromArgb(44, 255, 255, 255));
        private static readonly Brush _coverBgLight = FreezeBrush(Color.FromArgb(26, 18, 24, 38));

        private Border _card;
        private Grid _cardInner;
        private Border _ambientGlowOverlay;
        private Border _sheenOverlay;
        private TranslateTransform _translateTransform;
        private ScaleTransform _scaleTransform;
        private bool _isClosing = false;

        private Border _sourcePill;
        private Border _sourceIconHost;
        private TextBlock _sourceLabel;
        private SessionSwitcherBadge _sessionSwitcher;
        private MiniEqualizerBars _eqBars;
        private TextBlock _statusLabel;

        private Border _coverBorder;
        private Border _coverFallback;
        private Image _coverImage;
        private TextBlock _titleText;
        private TextBlock _artistText;
        private TextBlock _albumText;

        private InteractiveMediaScrubber _scrubber;

        private Border _shuffleChip;
        private Border _rewind10Chip;
        private Border _prevChip;
        private Border _playPauseChip;
        private Border _nextChip;
        private Border _forward10Chip;
        private Border _repeatChip;

        private Border _outputRow;
        private Border _outputIconHost;
        private TextBlock _outputDeviceText;
        private Border _outputChevronHost;

        private bool _lastPlayingState = false;
        private Color _lastGlowColor = Colors.Transparent;
        private bool _lastGlowCustom = false;
        private bool _lastGlowDark = true;
        private Brush _cachedAccentBrush = null;

        private static Brush FreezeBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        public NowPlayingPopoverWindow()
        {
            Title = "Сейчас играет";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Width = 340;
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

            PreviewKeyDown += OnPopoverKeyDown;

            Deactivated += delegate
            {
                if (!_isClosing && IsVisible && (_scrubber == null || !_scrubber.IsDragging))
                {
                    HideAnimated();
                }
            };

            IsVisibleChanged += delegate
            {
                if (IsVisible)
                {
                    NowPlayingManager.Instance.Acquire();
                }
                else
                {
                    if (_eqBars != null) _eqBars.ForceStop();
                    NowPlayingManager.Instance.Release();
                }
            };

            NowPlayingManager.Instance.MediaUpdated += delegate
            {
                if (!Dispatcher.HasShutdownStarted)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (IsVisible) UpdateMediaUI();
                    }));
                }
            };
        }

        private void OnPopoverKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                HideAnimated();
            }
            else if (e.Key == Key.Space)
            {
                e.Handled = true;
                NowPlayingManager.Instance.PlayPause();
            }
            else if (e.Key == Key.Left)
            {
                e.Handled = true;
                bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
                NowPlayingInfo info = NowPlayingManager.Instance.CurrentInfo;
                if (!shift && info != null && info.CanSeek) NowPlayingManager.Instance.SeekRelative(-5.0);
                else NowPlayingManager.Instance.PreviousTrack();
            }
            else if (e.Key == Key.Right)
            {
                e.Handled = true;
                bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
                NowPlayingInfo info = NowPlayingManager.Instance.CurrentInfo;
                if (!shift && info != null && info.CanSeek) NowPlayingManager.Instance.SeekRelative(5.0);
                else NowPlayingManager.Instance.NextTrack();
            }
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

            _ambientGlowOverlay = new Border
            {
                Height = 140.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = MediaUiBrushes.CreateAmbientGlowBrush(NowPlayingManager.DefaultAccentColor, false, LiquidGlassTheme.IsDarkMode),
                IsHitTestVisible = false
            };
            _cardInner.Children.Add(_ambientGlowOverlay);

            _sheenOverlay = new Border
            {
                Height = 32.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            _cardInner.Children.Add(_sheenOverlay);

            StackPanel root = new StackPanel { Margin = new Thickness(14) };

            // 1. HEADER ROW: Source Pill + Multi-Session Switcher + Equalizer/Status
            Grid headerRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel sourceInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _sourceIconHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0),
                Child = LiquidGlassTheme.CreateSfIcon("music", 12.0, LiquidGlassTheme.AccentBlueBrush)
            };
            _sourceLabel = new TextBlock
            {
                Text = "Медиаплеер",
                FontSize = 11.0,
                FontWeight = FontWeights.Bold,
                Foreground = LiquidGlassTheme.AccentBlueBrush,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 128.0,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            sourceInner.Children.Add(_sourceIconHost);
            sourceInner.Children.Add(_sourceLabel);

            _sourcePill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6, 3, 7, 3),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = "Открыть окно плеера",
                Child = sourceInner
            };
            _sourcePill.MouseEnter += delegate { _sourcePill.Background = LiquidGlassTheme.CreateHoverPillBrush(); };
            _sourcePill.MouseLeave += delegate { _sourcePill.Background = Brushes.Transparent; };
            _sourcePill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                NowPlayingManager.Instance.ActivateSourceApp();
                HideAnimated();
            };
            Grid.SetColumn(_sourcePill, 0);
            headerRow.Children.Add(_sourcePill);

            _sessionSwitcher = new SessionSwitcherBadge
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(6, 0, 6, 0)
            };
            Grid.SetColumn(_sessionSwitcher, 1);
            headerRow.Children.Add(_sessionSwitcher);

            StackPanel statusCluster = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _eqBars = new MiniEqualizerBars(12.0, 2.3, 1.8, LiquidGlassTheme.AccentBlueBrush);
            _eqBars.Margin = new Thickness(0, 0, 6, 0);
            _statusLabel = new TextBlock
            {
                Text = "Пауза",
                FontSize = 10.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            statusCluster.Children.Add(_eqBars);
            statusCluster.Children.Add(_statusLabel);
            Grid.SetColumn(statusCluster, 2);
            headerRow.Children.Add(statusCluster);
            root.Children.Add(headerRow);

            // 2. HERO TRACK ROW (64x64 cover art + Title / Artist / Album)
            Grid heroRow = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            heroRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            heroRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _coverBorder = new Border
            {
                Width = 64,
                Height = 64,
                CornerRadius = new CornerRadius(12),
                Background = LiquidGlassTheme.IsDarkMode ? _coverBgDark : _coverBgLight,
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                Effect = LiquidGlassTheme.CreateSoftShadow(14.0, 4.0, 0.36),
                Cursor = Cursors.Hand,
                ToolTip = "Открыть окно плеера"
            };
            _coverBorder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                NowPlayingManager.Instance.ActivateSourceApp();
                HideAnimated();
            };

            Grid coverGrid = new Grid();
            coverGrid.SizeChanged += delegate
            {
                double w = coverGrid.ActualWidth;
                double h = coverGrid.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), 11.0, 11.0);
                    if (clip.CanFreeze) clip.Freeze();
                    coverGrid.Clip = clip;
                }
            };
            _coverFallback = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = LiquidGlassTheme.CreateSfIcon("music", 26.0, LiquidGlassTheme.AccentBlueBrush)
            };
            _coverImage = new Image
            {
                Stretch = Stretch.UniformToFill,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            coverGrid.Children.Add(_coverFallback);
            coverGrid.Children.Add(_coverImage);
            _coverBorder.Child = coverGrid;
            Grid.SetColumn(_coverBorder, 0);
            heroRow.Children.Add(_coverBorder);

            StackPanel metaCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _titleText = new TextBlock
            {
                Text = "Музыка не играет",
                FontSize = 14.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _artistText = new TextBlock
            {
                Text = "Запустите Яндекс Музыку или плеер",
                FontSize = 12.0,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0)
            };
            _albumText = new TextBlock
            {
                Text = "",
                FontSize = 10.5,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0),
                Visibility = Visibility.Collapsed
            };
            metaCol.Children.Add(_titleText);
            metaCol.Children.Add(_artistText);
            metaCol.Children.Add(_albumText);
            Grid.SetColumn(metaCol, 1);
            heroRow.Children.Add(metaCol);
            root.Children.Add(heroRow);

            // 3. INTERACTIVE TIMELINE SCRUBBER
            _scrubber = new InteractiveMediaScrubber
            {
                Margin = new Thickness(0, 0, 0, 10)
            };
            root.Children.Add(_scrubber);

            // 4. TRANSPORT CONTROLS ROW
            StackPanel controlsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 12)
            };

            _shuffleChip = CreateTransportChip("shuffle", 28.0, 12.0, false, delegate { NowPlayingManager.Instance.ToggleShuffle(); },
                delegate { return NowPlayingManager.Instance.CurrentInfo != null && NowPlayingManager.Instance.CurrentInfo.IsShuffleActive; });
            _shuffleChip.ToolTip = "Перемешать";
            _shuffleChip.Margin = new Thickness(0, 0, 6, 0);
            controlsRow.Children.Add(_shuffleChip);

            _rewind10Chip = CreateTransportChip("rewind-10", 28.0, 13.0, false, delegate { NowPlayingManager.Instance.SeekRelative(-10.0); }, null);
            _rewind10Chip.ToolTip = "Назад на 10 сек";
            _rewind10Chip.Margin = new Thickness(0, 0, 6, 0);
            controlsRow.Children.Add(_rewind10Chip);

            _prevChip = CreateTransportChip("prev", 32.0, 13.5, false, delegate { NowPlayingManager.Instance.PreviousTrack(); }, null);
            _prevChip.ToolTip = "Предыдущий трек";
            controlsRow.Children.Add(_prevChip);

            _playPauseChip = CreateTransportChip("play", 40.0, 16.0, true, delegate { NowPlayingManager.Instance.PlayPause(); }, null);
            _playPauseChip.Margin = new Thickness(10, 0, 10, 0);
            _playPauseChip.ToolTip = "Воспроизвести / Пауза (Пробел)";
            controlsRow.Children.Add(_playPauseChip);

            _nextChip = CreateTransportChip("next", 32.0, 13.5, false, delegate { NowPlayingManager.Instance.NextTrack(); }, null);
            _nextChip.ToolTip = "Следующий трек";
            controlsRow.Children.Add(_nextChip);

            _forward10Chip = CreateTransportChip("forward-10", 28.0, 13.0, false, delegate { NowPlayingManager.Instance.SeekRelative(10.0); }, null);
            _forward10Chip.ToolTip = "Вперёд на 10 сек";
            _forward10Chip.Margin = new Thickness(6, 0, 0, 0);
            controlsRow.Children.Add(_forward10Chip);

            _repeatChip = CreateTransportChip("repeat", 28.0, 12.0, false, delegate { NowPlayingManager.Instance.CycleRepeatMode(); },
                delegate { return NowPlayingManager.Instance.CurrentInfo != null && NowPlayingManager.Instance.CurrentInfo.RepeatMode != MediaRepeatMode.None; });
            _repeatChip.ToolTip = "Повтор";
            _repeatChip.Margin = new Thickness(6, 0, 0, 0);
            controlsRow.Children.Add(_repeatChip);

            root.Children.Add(controlsRow);

            // 5. FOOTER AUDIO OUTPUT / AIRPLAY STRIP
            _outputRow = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                Cursor = Cursors.Hand,
                ToolTip = "Переключить устройство вывода звука"
            };
            Grid outGrid = new Grid();
            outGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            outGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            outGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _outputIconHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                Child = LiquidGlassTheme.CreateSfIcon("airplay", 13.5, LiquidGlassTheme.SecondaryTextBrush)
            };
            Grid.SetColumn(_outputIconHost, 0);
            outGrid.Children.Add(_outputIconHost);

            _outputDeviceText = new TextBlock
            {
                Text = "Вывод звука",
                FontSize = 11.2,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_outputDeviceText, 1);
            outGrid.Children.Add(_outputDeviceText);

            _outputChevronHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
                Child = LiquidGlassTheme.CreateSfIcon("chevron-right", 12.0, LiquidGlassTheme.MutedTextBrush)
            };
            Grid.SetColumn(_outputChevronHost, 2);
            outGrid.Children.Add(_outputChevronHost);

            _outputRow.Child = outGrid;
            _outputRow.MouseEnter += delegate { _outputRow.Background = LiquidGlassTheme.CreateHoverPillBrush(); };
            _outputRow.MouseLeave += delegate { _outputRow.Background = LiquidGlassTheme.CreateGlassTileBrush(false); };
            _outputRow.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                HideAnimated(delegate
                {
                    if (ShellController.Instance != null) ShellController.Instance.ToggleSoundMenu();
                });
            };
            root.Children.Add(_outputRow);

            _cardInner.Children.Add(root);
            _card.Child = _cardInner;
            Content = _card;
        }

        private Border CreateTransportChip(string sfIcon, double diameter, double iconSize, bool accent, Action onClick, Func<bool> isActiveCheck)
        {
            Border chip = new Border
            {
                Width = diameter,
                Height = diameter,
                CornerRadius = new CornerRadius(diameter / 2.0),
                Background = accent
                    ? (Brush)LiquidGlassTheme.CreateAccentGradientBrush()
                    : (LiquidGlassTheme.IsDarkMode ? _chipInactiveDark : _chipInactiveLight),
                Cursor = Cursors.Hand
            };
            chip.Child = LiquidGlassTheme.CreateSfIcon(sfIcon, iconSize, accent ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush);
            chip.MouseEnter += delegate
            {
                bool active = accent || (isActiveCheck != null && isActiveCheck());
                if (!active)
                {
                    chip.Background = LiquidGlassTheme.IsDarkMode ? _chipHoverDark : _chipHoverLight;
                }
            };
            chip.MouseLeave += delegate
            {
                bool active = accent || (isActiveCheck != null && isActiveCheck());
                if (active)
                {
                    chip.Background = _cachedAccentBrush ?? (Brush)LiquidGlassTheme.CreateAccentGradientBrush();
                }
                else
                {
                    chip.Background = LiquidGlassTheme.IsDarkMode ? _chipInactiveDark : _chipInactiveLight;
                }
            };
            chip.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return chip;
        }

        public void ApplyThemeVisuals()
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            _card.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
            _card.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            _sheenOverlay.Background = LiquidGlassTheme.CreateTopSheenBrush();

            _titleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            _artistText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            _albumText.Foreground = LiquidGlassTheme.MutedTextBrush;
            _statusLabel.Foreground = LiquidGlassTheme.MutedTextBrush;

            _coverBorder.Background = dark ? _coverBgDark : _coverBgLight;
            _coverBorder.BorderBrush = LiquidGlassTheme.DividerBrush;

            Brush chipBg = dark ? _chipInactiveDark : _chipInactiveLight;
            Brush pri = LiquidGlassTheme.PrimaryTextBrush;
            _rewind10Chip.Background = chipBg;
            _rewind10Chip.Child = LiquidGlassTheme.CreateSfIcon("rewind-10", 13.0, pri);
            _prevChip.Background = chipBg;
            _prevChip.Child = LiquidGlassTheme.CreateSfIcon("prev", 13.5, pri);
            _nextChip.Background = chipBg;
            _nextChip.Child = LiquidGlassTheme.CreateSfIcon("next", 13.5, pri);
            _forward10Chip.Background = chipBg;
            _forward10Chip.Child = LiquidGlassTheme.CreateSfIcon("forward-10", 13.0, pri);

            _outputRow.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            _outputRow.BorderBrush = LiquidGlassTheme.DividerBrush;
            _outputIconHost.Child = LiquidGlassTheme.CreateSfIcon("airplay", 13.5, LiquidGlassTheme.SecondaryTextBrush);
            _outputDeviceText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            _outputChevronHost.Child = LiquidGlassTheme.CreateSfIcon("chevron-right", 12.0, LiquidGlassTheme.MutedTextBrush);

            if (_scrubber != null) _scrubber.ApplyThemeVisuals();
            if (_sessionSwitcher != null) _sessionSwitcher.ApplyThemeVisuals();

            _lastGlowColor = Colors.Transparent;
            UpdateMediaUI();
        }

        public void RefreshState()
        {
            RefreshOutputDeviceLabel();
            UpdateMediaUI();
        }

        private void RefreshOutputDeviceLabel()
        {
            try
            {
                List<AudioDeviceItem> devices = AudioHelper.GetPlaybackDevices();
                string activeName = "Вывод звука";
                for (int i = 0; i < devices.Count; i++)
                {
                    if (devices[i].IsDefault && !string.IsNullOrEmpty(devices[i].Name))
                    {
                        activeName = devices[i].Name;
                        break;
                    }
                }
                _outputDeviceText.Text = activeName;
            }
            catch
            {
                _outputDeviceText.Text = "Вывод звука";
            }
        }

        private void UpdateMediaUI()
        {
            NowPlayingInfo info = NowPlayingManager.Instance.CurrentInfo;
            if (info == null) return;

            bool dark = LiquidGlassTheme.IsDarkMode;
            if (_cachedAccentBrush == null || _lastGlowColor != info.AccentColor || _lastGlowCustom != info.HasCustomAccent || _lastGlowDark != dark)
            {
                _lastGlowColor = info.AccentColor;
                _lastGlowCustom = info.HasCustomAccent;
                _lastGlowDark = dark;
                _cachedAccentBrush = MediaUiBrushes.CreateDynamicAccentGradient(info.AccentColor, info.HasCustomAccent);
                _ambientGlowOverlay.Background = MediaUiBrushes.CreateAmbientGlowBrush(info.AccentColor, info.HasCustomAccent, dark);
                _playPauseChip.Background = _cachedAccentBrush;
                _eqBars.SetAccentBrush(_cachedAccentBrush);
                _sourceIconHost.Child = LiquidGlassTheme.CreateSfIcon("music", 12.0, _cachedAccentBrush);
                _sourceLabel.Foreground = _cachedAccentBrush;
            }

            _sourceLabel.Text = info.SourceApp;
            _sessionSwitcher.Update(info);

            bool playing = info.HasActiveMedia && info.IsPlaying;
            _eqBars.Visibility = info.HasActiveMedia ? Visibility.Visible : Visibility.Collapsed;
            _eqBars.SetPlaying(playing && IsVisible);
            _statusLabel.Text = info.HasActiveMedia
                ? (info.IsLiveStream ? "Прямой эфир" : (info.IsPlaying ? "Играет" : "Пауза"))
                : "Ожидание";

            _titleText.Text = info.Title;
            _artistText.Text = info.Artist;
            if (!string.IsNullOrEmpty(info.Album))
            {
                _albumText.Text = info.Album;
                _albumText.Visibility = Visibility.Visible;
            }
            else
            {
                _albumText.Text = "";
                _albumText.Visibility = Visibility.Collapsed;
            }

            if (info.CoverImage != null)
            {
                _coverImage.Source = info.CoverImage;
                _coverImage.Visibility = Visibility.Visible;
                _coverFallback.Visibility = Visibility.Collapsed;
            }
            else
            {
                _coverImage.Source = null;
                _coverImage.Visibility = Visibility.Collapsed;
                _coverFallback.Visibility = Visibility.Visible;
            }

            if (_playPauseChip.Child == null || _lastPlayingState != playing)
            {
                _lastPlayingState = playing;
                _playPauseChip.Child = LiquidGlassTheme.CreateSfIcon(playing ? "pause" : "play", 16.0, Brushes.White);
            }

            _rewind10Chip.Visibility = info.CanSeek ? Visibility.Visible : Visibility.Collapsed;
            _forward10Chip.Visibility = info.CanSeek ? Visibility.Visible : Visibility.Collapsed;

            _shuffleChip.Visibility = info.CanShuffle ? Visibility.Visible : Visibility.Collapsed;
            if (info.CanShuffle)
            {
                _shuffleChip.Background = info.IsShuffleActive
                    ? _cachedAccentBrush
                    : (dark ? _chipInactiveDark : _chipInactiveLight);
                _shuffleChip.Child = LiquidGlassTheme.CreateSfIcon("shuffle", 12.0, info.IsShuffleActive ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush);
            }

            _repeatChip.Visibility = info.CanRepeat ? Visibility.Visible : Visibility.Collapsed;
            if (info.CanRepeat)
            {
                bool repOn = info.RepeatMode != MediaRepeatMode.None;
                string repIcon = info.RepeatMode == MediaRepeatMode.Track ? "repeat-one" : "repeat";
                _repeatChip.Background = repOn
                    ? _cachedAccentBrush
                    : (dark ? _chipInactiveDark : _chipInactiveLight);
                _repeatChip.Child = LiquidGlassTheme.CreateSfIcon(repIcon, 12.0, repOn ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush);
            }

            _scrubber.Update(info);
        }

        public void ShowAnimated(double anchorCenterX)
        {
            _isClosing = false;
            ApplyThemeVisuals();
            RefreshState();

            double screenW = SystemParameters.PrimaryScreenWidth;
            double desiredLeft = (anchorCenterX > 0.0)
                ? (anchorCenterX - (Width / 2.0))
                : (screenW - Width - 160.0);
            if (desiredLeft < 8.0) desiredLeft = 8.0;
            if (desiredLeft > screenW - Width - 8.0) desiredLeft = screenW - Width - 8.0;
            Left = desiredLeft;
            Top = (ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.ShowTopBar) ? 34.0 : 12.0;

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
            if (_isClosing || !IsVisible)
            {
                if (!IsVisible && onCompleted != null) onCompleted();
                return;
            }
            _isClosing = true;
            if (_eqBars != null) _eqBars.ForceStop();
            AnimationHelper.SlideUpAndFadeOut(_card, _translateTransform, -12.0, 130, delegate
            {
                Hide();
                _isClosing = false;
                if (onCompleted != null) onCompleted();
            });
        }
    }
}
