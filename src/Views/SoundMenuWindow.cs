using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacOSTahoe
{
    public class SoundMenuWindow : Window
    {
        private static readonly Brush _pillInactiveDark = FreezeBrush(Color.FromArgb(46, 255, 255, 255));
        private static readonly Brush _pillInactiveLight = FreezeBrush(Color.FromArgb(26, 18, 24, 38));
        private static readonly Brush _pillHoverDark = FreezeBrush(Color.FromArgb(72, 255, 255, 255));
        private static readonly Brush _pillHoverLight = FreezeBrush(Color.FromArgb(42, 18, 24, 38));
        private static readonly Brush _progressTrackDark = FreezeBrush(Color.FromArgb(46, 255, 255, 255));
        private static readonly Brush _progressTrackLight = FreezeBrush(Color.FromArgb(34, 18, 24, 38));
        private static readonly Brush _coverBgDark = FreezeBrush(Color.FromArgb(44, 255, 255, 255));
        private static readonly Brush _coverBgLight = FreezeBrush(Color.FromArgb(26, 18, 24, 38));
        private static readonly Brush _pillSliderTrackDark = FreezeBrush(Color.FromArgb(52, 255, 255, 255));
        private static readonly Brush _pillSliderTrackLight = FreezeBrush(Color.FromArgb(46, 16, 22, 38));
        private static readonly Brush _pillSliderRimDark = FreezeBrush(Color.FromArgb(62, 255, 255, 255));
        private static readonly Brush _pillSliderRimLight = FreezeBrush(Color.FromArgb(52, 20, 26, 42));

        private Border _card;
        private Grid _cardInner;
        private Border _sheenOverlay;
        private TranslateTransform _translateTransform;
        private ScaleTransform _scaleTransform;
        private bool _isClosing = false;

        private TextBlock _volTitle;
        private TextBlock _volLabel;
        private Border _muteBtn;
        private Border _volPill;
        private Action<double> _setVolVisual;
        private bool _suppressVolumeEvent = false;
        private TextBlock _outHeader;
        private StackPanel _devicesStack;

        // Now Playing Elements
        private Border _mediaCard;
        private Border _coverBorder;
        private Image _coverImage;
        private Border _coverFallback;
        private TextBlock _mediaTitle;
        private TextBlock _mediaArtist;
        private Border _mediaSourceIconHost;
        private TextBlock _mediaSourceBadge;
        private Border _prevBtn;
        private Border _playBtn;
        private Border _nextBtn;
        private bool _lastPlayingState = false;
        private Border _timelineTrack;
        private Border _timelineFill;
        private TextBlock _timeElapsed;
        private TextBlock _timeTotal;

        private Border _soundSettingsBtn;
        private Border _soundSettingsIconHost;
        private TextBlock _soundSettingsText;

        private static Brush FreezeBrush(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        public SoundMenuWindow()
        {
            Title = "Звук";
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

            IsVisibleChanged += delegate(object s, DependencyPropertyChangedEventArgs e)
            {
                if (IsVisible) NowPlayingManager.Instance.Acquire();
                else NowPlayingManager.Instance.Release();
            };

            NowPlayingManager.Instance.MediaUpdated += delegate
            {
                if (!Dispatcher.HasShutdownStarted)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (IsVisible) UpdateNowPlayingUI();
                    }));
                }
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
                Height = 32.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            _cardInner.Children.Add(_sheenOverlay);

            StackPanel root = new StackPanel { Margin = new Thickness(14) };

            // 1. VOLUME HEADER & LIQUID GLASS PILL SLIDER
            Grid volHeader = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            volHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            volHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _volTitle = new TextBlock
            {
                Text = "Громкость",
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush
            };
            Grid.SetColumn(_volTitle, 0);
            volHeader.Children.Add(_volTitle);

            _volLabel = new TextBlock
            {
                Text = "75%",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_volLabel, 1);
            volHeader.Children.Add(_volLabel);
            root.Children.Add(volHeader);

            Grid sliderRow = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            sliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _muteBtn = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.IsDarkMode ? _pillInactiveDark : _pillInactiveLight,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                ToolTip = "Выключить / включить звук",
                Child = LiquidGlassTheme.CreateSfIcon("volume", 14.5, LiquidGlassTheme.PrimaryTextBrush)
            };
            _muteBtn.MouseEnter += delegate { _muteBtn.Background = LiquidGlassTheme.IsDarkMode ? _pillHoverDark : _pillHoverLight; };
            _muteBtn.MouseLeave += delegate { _muteBtn.Background = LiquidGlassTheme.IsDarkMode ? _pillInactiveDark : _pillInactiveLight; };
            _muteBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                AudioHelper.ToggleMute();
                RefreshSound();
            };
            Grid.SetColumn(_muteBtn, 0);
            sliderRow.Children.Add(_muteBtn);

            _volPill = LiquidGlassTheme.CreateMacPillSlider(0.75, "volume", delegate(double v01)
            {
                if (_suppressVolumeEvent) return;
                int val = Math.Max(0, Math.Min(100, (int)Math.Round(v01 * 100.0)));
                _volLabel.Text = val.ToString(CultureInfo.InvariantCulture) + "%";
                UpdateMuteIcon(false, val);
                AudioHelper.SetMasterVolume(val);
            }, out _setVolVisual);
            Grid.SetColumn(_volPill, 1);
            sliderRow.Children.Add(_volPill);
            root.Children.Add(sliderRow);

            // 2. OUTPUT DEVICES SECTION
            _outHeader = new TextBlock
            {
                Text = "ВЫХОД ЗВУКА",
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                Margin = new Thickness(2, 0, 0, 6)
            };
            root.Children.Add(_outHeader);

            _devicesStack = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            root.Children.Add(_devicesStack);

            // 3. NOW PLAYING LIQUID GLASS CARD
            _mediaCard = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 10, 10, 10),
                Margin = new Thickness(0, 0, 0, 10)
            };

            StackPanel mediaRoot = new StackPanel();

            Grid trackRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            trackRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });
            trackRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _coverBorder = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(10),
                Background = _coverBgDark,
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            Grid coverGrid = new Grid();
            coverGrid.SizeChanged += delegate
            {
                double w = coverGrid.ActualWidth;
                double h = coverGrid.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), 9.0, 9.0);
                    if (clip.CanFreeze) clip.Freeze();
                    coverGrid.Clip = clip;
                }
            };
            _coverFallback = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = LiquidGlassTheme.CreateSfIcon("music", 20.0, LiquidGlassTheme.AccentBlueBrush)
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
            trackRow.Children.Add(_coverBorder);

            StackPanel trackCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            StackPanel sourceRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _mediaSourceIconHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0),
                Child = LiquidGlassTheme.CreateSfIcon("music", 11.0, LiquidGlassTheme.AccentBlueBrush)
            };
            _mediaSourceBadge = new TextBlock
            {
                Text = "Яндекс Музыка",
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = LiquidGlassTheme.AccentBlueBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            sourceRow.Children.Add(_mediaSourceIconHost);
            sourceRow.Children.Add(_mediaSourceBadge);

            _mediaTitle = new TextBlock
            {
                Text = "Музыка не играет",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0)
            };
            _mediaArtist = new TextBlock
            {
                Text = "Запустите плеер",
                FontSize = 11,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0)
            };
            trackCol.Children.Add(sourceRow);
            trackCol.Children.Add(_mediaTitle);
            trackCol.Children.Add(_mediaArtist);
            Grid.SetColumn(trackCol, 1);
            trackRow.Children.Add(trackCol);
            mediaRoot.Children.Add(trackRow);

            // Clean timeline pill
            Grid timelineGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            timelineGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            timelineGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            timelineGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _timeElapsed = new TextBlock
            {
                Text = "00:00",
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_timeElapsed, 0);
            timelineGrid.Children.Add(_timeElapsed);

            _timelineTrack = new Border
            {
                Height = 5.0,
                CornerRadius = new CornerRadius(2.5),
                Background = _progressTrackDark,
                Margin = new Thickness(8, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = true
            };
            _timelineFill = new Border
            {
                Height = 5.0,
                Width = 0.0,
                CornerRadius = new CornerRadius(2.5),
                Background = LiquidGlassTheme.CreateAccentGradientBrush(),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            _timelineTrack.Child = _timelineFill;
            _timelineTrack.SizeChanged += delegate { UpdateTimelineFill(); };
            Grid.SetColumn(_timelineTrack, 1);
            timelineGrid.Children.Add(_timelineTrack);

            _timeTotal = new TextBlock
            {
                Text = "03:00",
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_timeTotal, 2);
            timelineGrid.Children.Add(_timeTotal);
            mediaRoot.Children.Add(timelineGrid);

            // Playback Controls
            StackPanel controls = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            };
            _prevBtn = CreateMediaChip("prev", 28.0, false, delegate { NowPlayingManager.Instance.PreviousTrack(); });
            controls.Children.Add(_prevBtn);

            _playBtn = CreateMediaChip("play", 34.0, true, delegate { NowPlayingManager.Instance.PlayPause(); });
            _playBtn.Margin = new Thickness(12, 0, 12, 0);
            controls.Children.Add(_playBtn);

            _nextBtn = CreateMediaChip("next", 28.0, false, delegate { NowPlayingManager.Instance.NextTrack(); });
            controls.Children.Add(_nextBtn);

            mediaRoot.Children.Add(controls);
            _mediaCard.Child = mediaRoot;
            root.Children.Add(_mediaCard);

            // 4. SETTINGS LINK
            _soundSettingsBtn = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                Cursor = Cursors.Hand
            };
            StackPanel ssInner = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            _soundSettingsIconHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0),
                Child = LiquidGlassTheme.CreateSfIcon("settings", 13.5, LiquidGlassTheme.SecondaryTextBrush)
            };
            _soundSettingsText = new TextBlock
            {
                Text = "Параметры звука Windows...",
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            ssInner.Children.Add(_soundSettingsIconHost);
            ssInner.Children.Add(_soundSettingsText);
            _soundSettingsBtn.Child = ssInner;

            _soundSettingsBtn.MouseEnter += delegate
            {
                _soundSettingsBtn.Background = LiquidGlassTheme.CreateAccentGradientBrush();
                _soundSettingsText.Foreground = Brushes.White;
                _soundSettingsIconHost.Child = LiquidGlassTheme.CreateSfIcon("settings", 13.5, Brushes.White);
            };
            _soundSettingsBtn.MouseLeave += delegate
            {
                _soundSettingsBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _soundSettingsText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
                _soundSettingsIconHost.Child = LiquidGlassTheme.CreateSfIcon("settings", 13.5, LiquidGlassTheme.SecondaryTextBrush);
            };
            _soundSettingsBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ShellController.RunProcess("explorer.exe", "ms-settings:sound");
                HideAnimated();
            };
            root.Children.Add(_soundSettingsBtn);

            _cardInner.Children.Add(root);
            _card.Child = _cardInner;
            Content = _card;
        }

        private Border CreateMediaChip(string sfIcon, double size, bool accent, Action onClick)
        {
            Border chip = new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size / 2.0),
                Background = accent
                    ? (Brush)LiquidGlassTheme.CreateAccentGradientBrush()
                    : (LiquidGlassTheme.IsDarkMode ? _pillInactiveDark : _pillInactiveLight),
                Cursor = Cursors.Hand
            };
            chip.Child = LiquidGlassTheme.CreateSfIcon(sfIcon, accent ? 14.5 : 13.0, accent ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush);
            chip.MouseEnter += delegate
            {
                if (!accent) chip.Background = LiquidGlassTheme.IsDarkMode ? _pillHoverDark : _pillHoverLight;
            };
            chip.MouseLeave += delegate
            {
                if (!accent) chip.Background = LiquidGlassTheme.IsDarkMode ? _pillInactiveDark : _pillInactiveLight;
            };
            chip.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return chip;
        }

        private void UpdateMuteIcon(bool isMuted, int vol)
        {
            if (_muteBtn == null) return;
            string icon = (isMuted || vol <= 0) ? "volume-mute" : (vol <= 35 ? "volume-low" : "volume");
            _muteBtn.Child = LiquidGlassTheme.CreateSfIcon(icon, 14.5, LiquidGlassTheme.PrimaryTextBrush);
        }

        public void ApplyThemeVisuals()
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            _card.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
            _card.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            _sheenOverlay.Background = LiquidGlassTheme.CreateTopSheenBrush();
            if (_volPill != null)
            {
                _volPill.Background = dark ? _pillSliderTrackDark : _pillSliderTrackLight;
                Grid inner = _volPill.Child as Grid;
                if (inner != null && inner.Children.Count > 0)
                {
                    Border rim = inner.Children[inner.Children.Count - 1] as Border;
                    if (rim != null)
                    {
                        rim.BorderBrush = dark ? _pillSliderRimDark : _pillSliderRimLight;
                    }
                }
            }

            _volTitle.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            _volLabel.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            _outHeader.Foreground = LiquidGlassTheme.MutedTextBrush;
            _muteBtn.Background = dark ? _pillInactiveDark : _pillInactiveLight;

            _mediaCard.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            _mediaCard.BorderBrush = LiquidGlassTheme.DividerBrush;
            _coverBorder.Background = dark ? _coverBgDark : _coverBgLight;
            _coverBorder.BorderBrush = LiquidGlassTheme.DividerBrush;
            _mediaTitle.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            _mediaArtist.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            _timeElapsed.Foreground = LiquidGlassTheme.MutedTextBrush;
            _timeTotal.Foreground = LiquidGlassTheme.MutedTextBrush;
            _timelineTrack.Background = dark ? _progressTrackDark : _progressTrackLight;

            _prevBtn.Background = dark ? _pillInactiveDark : _pillInactiveLight;
            _prevBtn.Child = LiquidGlassTheme.CreateSfIcon("prev", 13.0, LiquidGlassTheme.PrimaryTextBrush);
            _nextBtn.Background = dark ? _pillInactiveDark : _pillInactiveLight;
            _nextBtn.Child = LiquidGlassTheme.CreateSfIcon("next", 13.0, LiquidGlassTheme.PrimaryTextBrush);

            _soundSettingsBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            _soundSettingsBtn.BorderBrush = LiquidGlassTheme.DividerBrush;
            _soundSettingsText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            _soundSettingsIconHost.Child = LiquidGlassTheme.CreateSfIcon("settings", 13.5, LiquidGlassTheme.SecondaryTextBrush);
        }

        public void RefreshState()
        {
            RefreshSound();
        }

        public void RefreshSound()
        {
            ApplyThemeVisuals();

            bool isMuted;
            int vol = AudioHelper.GetMasterVolume(out isMuted);
            if (_setVolVisual != null)
            {
                _suppressVolumeEvent = true;
                try { _setVolVisual(isMuted ? 0.0 : (vol / 100.0)); }
                finally { _suppressVolumeEvent = false; }
            }
            _volLabel.Text = isMuted ? "Без звука" : (vol.ToString(CultureInfo.InvariantCulture) + "%");
            UpdateMuteIcon(isMuted, vol);

            _devicesStack.Children.Clear();
            List<AudioDeviceItem> devices = AudioHelper.GetPlaybackDevices();
            for (int i = 0; i < devices.Count; i++)
            {
                _devicesStack.Children.Add(CreateDeviceRow(devices[i]));
            }

            UpdateNowPlayingUI();
        }

        private static string MapDeviceSfIcon(AudioDeviceType type)
        {
            switch (type)
            {
                case AudioDeviceType.Bluetooth: return "bluetooth";
                case AudioDeviceType.Display: return "desktop";
                case AudioDeviceType.Headphones: return "music";
                default: return "volume";
            }
        }

        private Border CreateDeviceRow(AudioDeviceItem dev)
        {
            Brush normalBg = LiquidGlassTheme.CreateGlassTileBrush(false);
            Border row = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = dev.IsDefault ? (Brush)LiquidGlassTheme.CreateAccentGradientBrush() : normalBg,
                BorderBrush = dev.IsDefault ? Brushes.Transparent : LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(0, 2, 0, 2),
                Cursor = Cursors.Hand
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Brush fg = dev.IsDefault ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush;
            UIElement icon = LiquidGlassTheme.CreateSfIcon(MapDeviceSfIcon(dev.DeviceType), 13.5, fg);
            FrameworkElement iconFe = icon as FrameworkElement;
            if (iconFe != null)
            {
                iconFe.HorizontalAlignment = HorizontalAlignment.Left;
                iconFe.VerticalAlignment = VerticalAlignment.Center;
            }
            Grid.SetColumn(icon, 0);
            g.Children.Add(icon);

            TextBlock name = new TextBlock
            {
                Text = dev.Name,
                FontSize = 11.5,
                FontWeight = dev.IsDefault ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = fg,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(name, 1);
            g.Children.Add(name);

            if (dev.IsDefault)
            {
                UIElement check = LiquidGlassTheme.CreateSfIcon("check", 13.0, Brushes.White);
                FrameworkElement checkFe = check as FrameworkElement;
                if (checkFe != null)
                {
                    checkFe.VerticalAlignment = VerticalAlignment.Center;
                    checkFe.Margin = new Thickness(6, 0, 0, 0);
                }
                Grid.SetColumn(check, 2);
                g.Children.Add(check);
            }

            row.Child = g;

            row.MouseEnter += delegate
            {
                if (!dev.IsDefault) row.Background = LiquidGlassTheme.CreateHoverPillBrush();
            };
            row.MouseLeave += delegate
            {
                if (!dev.IsDefault) row.Background = normalBg;
            };
            row.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                AudioHelper.SetDefaultAudioDevice(dev.Id);
                RefreshSound();
            };

            return row;
        }

        private void UpdateTimelineFill()
        {
            if (_timelineTrack == null || _timelineFill == null) return;
            double trackW = _timelineTrack.ActualWidth;
            if (trackW <= 0.0) return;

            NowPlayingInfo info = NowPlayingManager.Instance.CurrentInfo;
            int cur = info != null ? Math.Max(0, info.PositionSeconds) : 0;
            int total = info != null ? Math.Max(1, info.DurationSeconds) : 180;
            double ratio = Math.Max(0.0, Math.Min(1.0, (double)cur / (double)total));
            _timelineFill.Width = ratio <= 0.002 ? 0.0 : Math.Max(5.0, trackW * ratio);
        }

        private void UpdateNowPlayingUI()
        {
            NowPlayingInfo info = NowPlayingManager.Instance.CurrentInfo;
            if (info == null) return;

            _mediaSourceBadge.Text = info.SourceApp;
            _mediaTitle.Text = info.Title;
            _mediaArtist.Text = info.Artist;

            if (_playBtn.Child == null || _lastPlayingState != info.IsPlaying)
            {
                _lastPlayingState = info.IsPlaying;
                _playBtn.Child = LiquidGlassTheme.CreateSfIcon(info.IsPlaying ? "pause" : "play", 14.5, Brushes.White);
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

            int cur = Math.Max(0, info.PositionSeconds);
            int total = Math.Max(1, info.DurationSeconds);
            _timeElapsed.Text = FormatTime(cur);
            _timeTotal.Text = FormatTime(total);
            UpdateTimelineFill();
        }

        private static string FormatTime(int seconds)
        {
            if (seconds < 0) seconds = 0;
            return string.Format("{0:D2}:{1:D2}", seconds / 60, seconds % 60);
        }

        public void ShowAnimated()
        {
            _isClosing = false;
            RefreshSound();
            Left = Math.Max(10, SystemParameters.PrimaryScreenWidth - Width - 70);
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
