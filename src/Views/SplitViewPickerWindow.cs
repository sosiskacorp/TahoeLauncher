using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace MacOSTahoe
{
    public class SplitViewPickerWindow : Window, IThemeRefreshable
    {
        // =====================================================================
        // FROZEN SHARED EFFECTS (0-allocation reuse, C# 5.0)
        // =====================================================================
        private static readonly DropShadowEffect _outerShadow = LiquidGlassTheme.CreateSoftShadow(32.0, 8.0, 0.60);
        private static readonly DropShadowEffect _cardNormalShadow = LiquidGlassTheme.CreateSoftShadow(14.0, 4.0, 0.34);
        private static readonly DropShadowEffect _cardHoverShadow = LiquidGlassTheme.CreateSoftShadow(22.0, 8.0, 0.48);

        // =====================================================================
        // INSTANCE FIELDS
        // =====================================================================
        private IntPtr _firstHwnd;
        private bool _firstIsLeft;
        private Border _outer;
        private Border _topSheen;
        private ScaleTransform _outerScale;
        private TextBlock _titleText;
        private TextBlock _subtitleText;
        private Border _cancelBtn;
        private ContentControl _cancelIconHost;
        private TextBlock _cancelText;
        private WrapPanel _cardsWrap;
        private bool _isClosing = false;

        public SplitViewPickerWindow()
        {
            Title = "Выбор окна для Split View";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            BuildUI();

            Visibility = Visibility.Collapsed;

            SourceInitialized += delegate
            {
                NativeMethods.MakeToolWindow(this, false);
            };

            Closing += delegate(object s, CancelEventArgs e)
            {
                if (ShellController.Instance != null && !ShellController.Instance.IsCleanShutdown)
                {
                    e.Cancel = true;
                    Cancel();
                }
            };

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    Cancel();
                }
            };
        }

        private void BuildUI()
        {
            _outer = new Border
            {
                CornerRadius = new CornerRadius(18),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(10),
                Effect = _outerShadow,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            _outerScale = new ScaleTransform(1.0, 1.0);
            _outer.RenderTransform = _outerScale;

            Grid outerGrid = new Grid();

            _topSheen = new Border
            {
                Height = 40,
                CornerRadius = new CornerRadius(17, 17, 0, 0),
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false
            };
            outerGrid.Children.Add(_topSheen);

            Grid root = new Grid { Margin = new Thickness(20) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Header
            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border iconBadge = new Border
            {
                Width = 38,
                Height = 38,
                CornerRadius = new CornerRadius(11),
                Background = LiquidGlassTheme.CreateAccentGradientBrush(),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            iconBadge.Child = LiquidGlassTheme.CreateSfIcon("spaces", 19, Brushes.White);
            Grid.SetColumn(iconBadge, 0);
            header.Children.Add(iconBadge);

            StackPanel titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _titleText = new TextBlock
            {
                Text = "Разделение экрана (Split View)",
                FontSize = 18,
                FontWeight = FontWeights.Bold
            };
            titleStack.Children.Add(_titleText);

            _subtitleText = new TextBlock
            {
                Text = "Выберите второе окно для заполнения экрана",
                FontSize = 12.5,
                Margin = new Thickness(0, 2, 0, 0)
            };
            titleStack.Children.Add(_subtitleText);
            Grid.SetColumn(titleStack, 1);
            header.Children.Add(titleStack);

            _cancelBtn = new Border
            {
                CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 6, 11, 6),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            ScaleTransform cancelScale = new ScaleTransform(1.0, 1.0);
            _cancelBtn.RenderTransform = cancelScale;

            StackPanel cancelRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _cancelIconHost = new ContentControl
            {
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            cancelRow.Children.Add(_cancelIconHost);

            _cancelText = new TextBlock
            {
                Text = "Отмена (Esc)",
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            cancelRow.Children.Add(_cancelText);
            _cancelBtn.Child = cancelRow;

            _cancelBtn.MouseEnter += delegate
            {
                _cancelBtn.Background = LiquidGlassTheme.AccentBlueBrush;
                _cancelBtn.BorderBrush = LiquidGlassTheme.AccentBlueBrush;
                _cancelIconHost.Content = LiquidGlassTheme.CreateSfIcon("close", 11, Brushes.White);
                _cancelText.Foreground = Brushes.White;
                AnimationHelper.AnimateScale(cancelScale, 1.04, 120);
            };
            _cancelBtn.MouseLeave += delegate
            {
                ApplyCancelButtonTheme();
                AnimationHelper.AnimateScale(cancelScale, 1.0, 120);
            };
            _cancelBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                Cancel();
            };
            Grid.SetColumn(_cancelBtn, 2);
            header.Children.Add(_cancelBtn);

            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // Cards Viewer
            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            _cardsWrap = new WrapPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center
            };
            sv.Content = _cardsWrap;
            Grid.SetRow(sv, 1);
            root.Children.Add(sv);

            outerGrid.Children.Add(root);
            _outer.Child = outerGrid;
            Content = _outer;

            ApplyTheme();
        }

        public void ApplyThemeVisuals()
        {
            ApplyTheme();
            if (_cardsWrap != null && _cardsWrap.Children.Count > 0)
            {
                RebuildCards();
            }
        }

        private void ApplyTheme()
        {
            if (_outer != null)
            {
                _outer.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
                _outer.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            }
            if (_topSheen != null)
            {
                _topSheen.Background = LiquidGlassTheme.CreateTopSheenBrush();
            }
            if (_titleText != null)
            {
                _titleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            }
            if (_subtitleText != null)
            {
                _subtitleText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            }
            ApplyCancelButtonTheme();
        }

        private void ApplyCancelButtonTheme()
        {
            if (_cancelBtn == null) return;
            _cancelBtn.Background = LiquidGlassTheme.CreateHoverPillBrush();
            _cancelBtn.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            if (_cancelIconHost != null)
            {
                _cancelIconHost.Content = LiquidGlassTheme.CreateSfIcon("close", 11, LiquidGlassTheme.PrimaryTextBrush);
            }
            if (_cancelText != null)
            {
                _cancelText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            }
        }

        public void ShowPicker(IntPtr firstHwnd, bool firstIsLeft)
        {
            _isClosing = false;
            _firstHwnd = firstHwnd;
            _firstIsLeft = firstIsLeft;

            ApplyTheme();
            if (_subtitleText != null)
            {
                _subtitleText.Text = firstIsLeft
                    ? "Выберите окно для правой половины экрана"
                    : "Выберите окно для левой половины экрана";
            }

            ScreenInfo mon = ScreenHelper.GetActiveMonitor();
            double screenW = mon.BoundsDip.Width;
            double screenH = mon.BoundsDip.Height;
            double topBarH = (ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.ShowTopBar) ? 32.0 : 0.0;
            double dockH = (ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.ShowDock && !ShellController.Instance.Config.DockAutoHide) ? 76.0 : 0.0;
            double usableH = Math.Max(240.0, screenH - topBarH - dockH);
            double halfW = Math.Max(320.0, screenW / 2.0);

            if (firstIsLeft)
            {
                Left = mon.BoundsDip.Left + halfW;
                Top = mon.BoundsDip.Top + topBarH;
                Width = halfW;
                Height = usableH;
            }
            else
            {
                Left = mon.BoundsDip.Left;
                Top = mon.BoundsDip.Top + topBarH;
                Width = halfW;
                Height = usableH;
            }

            List<UIElement> candidateCards = RebuildCards();

            _outer.Opacity = 0.0;
            Show();
            Activate();
            Focus();

            AnimationHelper.SpringPopIn(_outer, _outerScale, 0.91, 240);
            if (candidateCards.Count > 0)
            {
                AnimationHelper.StaggerFadeSlideIn(candidateCards, 18.0, 10.0, 200.0);
            }
        }

        private List<UIElement> RebuildCards()
        {
            _cardsWrap.Children.Clear();
            List<OpenWindowEntry> allWins = (ShellController.Instance != null)
                ? ShellController.Instance.GetOpenApplicationWindows()
                : new List<OpenWindowEntry>();
            List<UIElement> candidateCards = new List<UIElement>();

            for (int i = 0; i < allWins.Count; i++)
            {
                OpenWindowEntry w = allWins[i];
                if (w.Hwnd == _firstHwnd) continue;

                Border card = CreateWindowCard(w);
                _cardsWrap.Children.Add(card);
                candidateCards.Add(card);
            }

            if (candidateCards.Count == 0)
            {
                Border noWins = new Border
                {
                    CornerRadius = new CornerRadius(15),
                    Background = LiquidGlassTheme.CreateCardGlassBrush(false),
                    BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(24),
                    Margin = new Thickness(20),
                    Effect = _cardNormalShadow
                };
                StackPanel emptyStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                UIElement emptyIcon = LiquidGlassTheme.CreateSfIcon("windows", 26, LiquidGlassTheme.MutedTextBrush);
                FrameworkElement emptyIconFe = emptyIcon as FrameworkElement;
                if (emptyIconFe != null) emptyIconFe.Margin = new Thickness(0, 0, 0, 8);
                emptyStack.Children.Add(emptyIcon);
                emptyStack.Children.Add(new TextBlock
                {
                    Text = "Нет других открытых окон для Split View.\r\nЗапустите вторую программу и повторите.",
                    FontSize = 13,
                    Foreground = LiquidGlassTheme.PrimaryTextBrush,
                    TextAlignment = TextAlignment.Center
                });
                noWins.Child = emptyStack;
                _cardsWrap.Children.Add(noWins);
            }

            return candidateCards;
        }

        private Border CreateWindowCard(OpenWindowEntry win)
        {
            Border card = new Border
            {
                Width = 212,
                Height = 138,
                CornerRadius = new CornerRadius(15),
                Background = LiquidGlassTheme.CreateCardGlassBrush(false),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(8),
                Cursor = Cursors.Hand,
                Effect = _cardNormalShadow,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };

            ScaleTransform cardScale = new ScaleTransform(1.0, 1.0);
            TranslateTransform cardTranslate = new TranslateTransform(0.0, 0.0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(cardScale);
            tg.Children.Add(cardTranslate);
            card.RenderTransform = tg;

            Grid cardOuter = new Grid();
            Border cardSheen = new Border
            {
                Height = 22,
                CornerRadius = new CornerRadius(14, 14, 0, 0),
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false
            };
            cardOuter.Children.Add(cardSheen);

            Grid g = new Grid { Margin = new Thickness(11) };
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Row 0: App Icon + Title + Hover Chevron
            Grid headerRow = new Grid();
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Image icon = new Image
            {
                Width = 22,
                Height = 22,
                Source = win.Icon != null ? win.Icon : (ShellController.Instance != null ? ShellController.Instance.DefaultAppIcon : null),
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            Grid.SetColumn(icon, 0);
            headerRow.Children.Add(icon);

            TextBlock appTitle = new TextBlock
            {
                Text = win.AppTitle,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(appTitle, 1);
            headerRow.Children.Add(appTitle);

            UIElement chevron = LiquidGlassTheme.CreateSfIcon("chevron-right", 12, LiquidGlassTheme.AccentBlueBrush);
            FrameworkElement chevronFe = chevron as FrameworkElement;
            if (chevronFe != null)
            {
                chevronFe.Opacity = 0.25;
                chevronFe.Margin = new Thickness(4, 0, 0, 0);
                chevronFe.VerticalAlignment = VerticalAlignment.Center;
            }
            Grid.SetColumn(chevron, 2);
            headerRow.Children.Add(chevron);

            Grid.SetRow(headerRow, 0);
            g.Children.Add(headerRow);

            // Row 1: Window title & process caption
            Border body = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = LiquidGlassTheme.CreateHoverPillBrush(),
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(0, 5, 0, 0)
            };
            StackPanel bodyStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            bodyStack.Children.Add(new TextBlock
            {
                Text = win.WindowTitle,
                FontSize = 11,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 36
            });
            bodyStack.Children.Add(new TextBlock
            {
                Text = win.ProcessName,
                FontSize = 9.5,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 0, 0)
            });
            body.Child = bodyStack;
            Grid.SetRow(body, 1);
            g.Children.Add(body);

            cardOuter.Children.Add(g);
            card.Child = cardOuter;

            card.MouseEnter += delegate
            {
                card.BorderBrush = LiquidGlassTheme.AccentBlueBrush;
                card.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
                card.Effect = _cardHoverShadow;
                AnimationHelper.AnimateScale(cardScale, 1.035, 130);
                AnimationHelper.AnimateOpacity(chevron, 1.0, 120);
            };
            card.MouseLeave += delegate
            {
                card.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
                card.Background = LiquidGlassTheme.CreateCardGlassBrush(false);
                card.Effect = _cardNormalShadow;
                AnimationHelper.AnimateScale(cardScale, 1.0, 130);
                AnimationHelper.AnimateOpacity(chevron, 0.25, 120);
            };

            card.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                Hide();
                if (ShellController.Instance != null)
                {
                    if (_firstIsLeft)
                    {
                        ShellController.Instance.EnterSplitView(_firstHwnd, win.Hwnd, 0.5);
                    }
                    else
                    {
                        ShellController.Instance.EnterSplitView(win.Hwnd, _firstHwnd, 0.5);
                    }
                }
            };

            return card;
        }

        public void Cancel()
        {
            if (_isClosing || !IsVisible)
            {
                if (IsVisible) Hide();
                return;
            }
            _isClosing = true;
            AnimationHelper.ScaleAndFadeOut(_outer, _outerScale, 0.94, 140, delegate
            {
                Hide();
                _outer.BeginAnimation(UIElement.OpacityProperty, null);
                _outer.Opacity = 1.0;
                _isClosing = false;
            });
        }
    }
}
