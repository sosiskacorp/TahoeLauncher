using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using IOPath = System.IO.Path;

namespace MacOSTahoe
{
    public class SpotlightResultItem
    {
        public string Title;
        public string Subtitle;
        public string Badge;
        public string Category;
        public ImageSource Icon;
        public string SfIconName;
        public Action OnExecute;
        public Action OnAdminExecute;
        public string FileLocation;

        // Extended Quick Preview & Intelligence metadata
        public string PrimaryActionLabel;
        public string SecondaryActionLabel;
        public Action OnSecondaryAction;
        public string ExtraDetail;
        public string HeroValue;
        public string HeroCaption;
        public bool HasColorSwatch;
        public Color SwatchColor;
    }

    public class SpotlightWindow : Window
    {
        private sealed class RowVisual
        {
            public Border Row;
            public Border SfIconBox;
            public string SfIconName;
            public Border SwatchBox;
            public TextBlock TitleText;
            public TextBlock SubtitleText;
            public Border BadgeBorder;
            public TextBlock BadgeText;
            public bool IsHovered;
        }

        private sealed class SystemCommandDef
        {
            public string Title;
            public string Subtitle;
            public string Keywords;
            public string SfIcon;
            public string IconFile;
            public Action Action;
        }

        // Frozen shared brushes & effects
        private static readonly Brush _selectedSubtitleBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(222, 245, 248, 255)));
        private static readonly Brush _selectedBadgeBg = FreezeBrush(new SolidColorBrush(Color.FromArgb(52, 255, 255, 255)));
        private static readonly Brush _swatchRimLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(145, 255, 255, 255)));
        private static readonly Brush _swatchRimDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(95, 20, 24, 36)));
        private static readonly Brush _actionPillHoverOverlay = FreezeBrush(new SolidColorBrush(Color.FromArgb(42, 10, 132, 255)));

        private static readonly DropShadowEffect _cardShadow = LiquidGlassTheme.CreateSoftShadow(34.0, 11.0, 0.58);
        private static readonly DropShadowEffect _heroShadow = LiquidGlassTheme.CreateSoftShadow(18.0, 5.0, 0.38);

        private Border _card;
        private Grid _cardClipHost;
        private Border _topSheen;
        private Border _searchIconSlot;
        private TextBox _searchBox;
        private TextBlock _hintText;
        private Border _clearBtn;
        private Border _shortcutPill;
        private TextBlock _shortcutText;
        private Border _topDivider;
        private Grid _panesContainer;
        private ScrollViewer _resultsScroll;
        private StackPanel _resultsPanel;
        private Border _paneDivider;
        private Border _inspectorCard;
        private StackPanel _inspectorStack;
        private ScaleTransform _scaleTransform;

        private readonly List<SpotlightResultItem> _currentItems = new List<SpotlightResultItem>();
        private readonly List<RowVisual> _rowVisuals = new List<RowVisual>();
        private int _selectedIndex = 0;
        private bool _isClosing = false;
        private int _animGeneration = 0;

        public SpotlightWindow()
        {
            Title = "Быстрый поиск";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Topmost = true;
            ShowInTaskbar = false;
            Width = Math.Min(780.0, SystemParameters.PrimaryScreenWidth - 36.0);
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2.0;
            Top = SystemParameters.PrimaryScreenHeight * 0.18;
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

            Deactivated += delegate
            {
                if (!_isClosing && IsVisible) HideAnimated();
            };
            PreviewKeyDown += OnWindowPreviewKeyDown;
        }

        private static Brush FreezeBrush(Brush b)
        {
            if (b != null && b.CanFreeze) b.Freeze();
            return b;
        }

        private void BuildUI()
        {
            _card = new Border();
            _card.Margin = new Thickness(22);
            _card.CornerRadius = new CornerRadius(22);
            _card.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
            _card.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            _card.BorderThickness = new Thickness(1);
            _card.Effect = _cardShadow;

            _scaleTransform = new ScaleTransform(1.0, 1.0);
            _card.RenderTransform = _scaleTransform;
            _card.RenderTransformOrigin = new Point(0.5, 0.5);

            _cardClipHost = new Grid();
            _cardClipHost.SizeChanged += delegate
            {
                double w = _cardClipHost.ActualWidth;
                double h = _cardClipHost.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), 21.0, 21.0);
                    if (clip.CanFreeze) clip.Freeze();
                    _cardClipHost.Clip = clip;
                }
            };

            _topSheen = new Border
            {
                Height = 46.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            _cardClipHost.Children.Add(_topSheen);

            StackPanel root = new StackPanel
            {
                Margin = new Thickness(16, 14, 16, 14)
            };

            // Search Capsule Header
            Grid searchHeader = new Grid();
            searchHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _searchIconSlot = new Border
            {
                Width = 24,
                Height = 24,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 10, 0),
                Child = LiquidGlassTheme.CreateSfIcon("search", 18.0, LiquidGlassTheme.SecondaryTextBrush)
            };
            Grid.SetColumn(_searchIconSlot, 0);
            searchHeader.Children.Add(_searchIconSlot);

            _hintText = new TextBlock
            {
                Text = "Программы, >команды, cb буфер, 24*15, #FF5F57, 100 km to mi...",
                FontSize = 14.5,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                IsHitTestVisible = false
            };
            Grid.SetColumn(_hintText, 1);
            searchHeader.Children.Add(_hintText);

            _searchBox = new TextBox
            {
                FontSize = 19,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                CaretBrush = LiquidGlassTheme.AccentBlueBrush,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _searchBox.TextChanged += OnSearchTextChanged;
            Grid.SetColumn(_searchBox, 1);
            searchHeader.Children.Add(_searchBox);

            _clearBtn = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed,
                ToolTip = "Очистить"
            };
            _clearBtn.Child = LiquidGlassTheme.CreateSfIcon("close", 10.0, LiquidGlassTheme.SecondaryTextBrush);
            _clearBtn.MouseEnter += delegate
            {
                _clearBtn.Background = LiquidGlassTheme.CreateHoverPillBrush();
            };
            _clearBtn.MouseLeave += delegate
            {
                _clearBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            };
            _clearBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _searchBox.Text = "";
                _searchBox.Focus();
            };
            Grid.SetColumn(_clearBtn, 2);
            searchHeader.Children.Add(_clearBtn);

            _shortcutPill = new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _shortcutText = new TextBlock
            {
                Text = "↑↓ • Enter • Tab • Ctrl+Space",
                FontSize = 10.5,
                Foreground = LiquidGlassTheme.MutedTextBrush
            };
            _shortcutPill.Child = _shortcutText;
            Grid.SetColumn(_shortcutPill, 3);
            searchHeader.Children.Add(_shortcutPill);

            root.Children.Add(searchHeader);

            _topDivider = new Border
            {
                Height = 1,
                Background = LiquidGlassTheme.DividerBrush,
                Margin = new Thickness(0, 12, 0, 10)
            };
            root.Children.Add(_topDivider);

            // Authentic macOS 2-Pane Layout (Left: Results list, Right: Quick Preview Inspector)
            _panesContainer = new Grid
            {
                Height = 328
            };
            _panesContainer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.18, GridUnitType.Star) });
            _panesContainer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _panesContainer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            _resultsScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 4, 0)
            };
            _resultsPanel = new StackPanel();
            _resultsScroll.Content = _resultsPanel;
            Grid.SetColumn(_resultsScroll, 0);
            _panesContainer.Children.Add(_resultsScroll);

            _paneDivider = new Border
            {
                Width = 1,
                Background = LiquidGlassTheme.DividerBrush,
                Margin = new Thickness(8, 2, 12, 2)
            };
            Grid.SetColumn(_paneDivider, 1);
            _panesContainer.Children.Add(_paneDivider);

            _inspectorCard = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 14, 14, 14)
            };
            _inspectorStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Stretch
            };
            _inspectorCard.Child = _inspectorStack;
            Grid.SetColumn(_inspectorCard, 2);
            _panesContainer.Children.Add(_inspectorCard);

            root.Children.Add(_panesContainer);

            _cardClipHost.Children.Add(root);
            _card.Child = _cardClipHost;
            Content = _card;

            PopulateResults("");
        }

        public void ApplyThemeVisuals()
        {
            _card.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
            _card.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            _topSheen.Background = LiquidGlassTheme.CreateTopSheenBrush();
            _searchIconSlot.Child = LiquidGlassTheme.CreateSfIcon("search", 18.0, LiquidGlassTheme.SecondaryTextBrush);
            _hintText.Foreground = LiquidGlassTheme.MutedTextBrush;
            _searchBox.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            _clearBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            _clearBtn.Child = LiquidGlassTheme.CreateSfIcon("close", 10.0, LiquidGlassTheme.SecondaryTextBrush);
            _shortcutPill.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            _shortcutText.Foreground = LiquidGlassTheme.MutedTextBrush;
            _topDivider.Background = LiquidGlassTheme.DividerBrush;
            _paneDivider.Background = LiquidGlassTheme.DividerBrush;
            _inspectorCard.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            _inspectorCard.BorderBrush = LiquidGlassTheme.DividerBrush;

            if (_currentItems.Count > 0)
            {
                UpdateSelectionVisuals(false);
            }
        }

        public void ShowAnimated()
        {
            _animGeneration++;
            _isClosing = false;

            Width = Math.Min(780.0, SystemParameters.PrimaryScreenWidth - 36.0);
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2.0;
            Top = SystemParameters.PrimaryScreenHeight * 0.18;

            ApplyThemeVisuals();

            _searchBox.Text = "";
            _hintText.Visibility = Visibility.Visible;
            if (_clearBtn != null) _clearBtn.Visibility = Visibility.Collapsed;
            PopulateResults("");

            _card.BeginAnimation(UIElement.OpacityProperty, null);
            _card.Opacity = 0.0;
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);

            Show();
            Activate();
            _searchBox.Focus();
            Keyboard.Focus(_searchBox);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (IsVisible && !_isClosing)
                {
                    Activate();
                    _searchBox.Focus();
                    Keyboard.Focus(_searchBox);
                }
            }));

            AnimationHelper.SpringPopIn(_card, _scaleTransform, 0.90, 240);
        }

        public void ShowAndFocus()
        {
            ShowAnimated();
        }

        public void HideAnimated(Action onCompleted = null)
        {
            if (_isClosing || !IsVisible)
            {
                if (!IsVisible && onCompleted != null) onCompleted();
                return;
            }
            _isClosing = true;
            int gen = _animGeneration;

            AnimationHelper.ScaleAndFadeOut(_card, _scaleTransform, 0.95, 130, delegate
            {
                if (_animGeneration == gen && _isClosing)
                {
                    Hide();
                    _isClosing = false;
                    if (onCompleted != null) onCompleted();
                }
            });
        }

        private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
        {
            bool empty = string.IsNullOrEmpty(_searchBox.Text);
            _hintText.Visibility = empty ? Visibility.Visible : Visibility.Hidden;
            if (_clearBtn != null)
            {
                _clearBtn.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
            }
            PopulateResults(_searchBox.Text.Trim());
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                HideAnimated();
            }
            else if (e.Key == Key.Down)
            {
                if (_currentItems.Count > 0)
                {
                    e.Handled = true;
                    _selectedIndex = (_selectedIndex + 1) % _currentItems.Count;
                    UpdateSelectionVisuals(true);
                }
            }
            else if (e.Key == Key.Up)
            {
                if (_currentItems.Count > 0)
                {
                    e.Handled = true;
                    _selectedIndex = (_selectedIndex - 1 + _currentItems.Count) % _currentItems.Count;
                    UpdateSelectionVisuals(true);
                }
            }
            else if ((e.Key == Key.Space || (e.Key == Key.ImeProcessed && e.ImeProcessedKey == Key.Space)) &&
                     (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                if (_selectedIndex >= 0 && _selectedIndex < _currentItems.Count)
                {
                    string loc = _currentItems[_selectedIndex].FileLocation;
                    if (!string.IsNullOrEmpty(loc) && (File.Exists(loc) || Directory.Exists(loc)))
                    {
                        e.Handled = true;
                        string capLoc = loc;
                        HideAnimated(delegate
                        {
                            if (ShellController.Instance != null) ShellController.Instance.ShowQuickLook(capLoc);
                        });
                    }
                }
            }
            else if (e.Key == Key.Tab)
            {
                e.Handled = true;
                if (_selectedIndex >= 0 && _selectedIndex < _currentItems.Count)
                {
                    string loc = _currentItems[_selectedIndex].FileLocation;
                    if (!string.IsNullOrEmpty(loc))
                    {
                        HideAnimated(delegate { ShellController.OpenFileLocation(loc); });
                    }
                }
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (_selectedIndex >= 0 && _selectedIndex < _currentItems.Count)
                {
                    SpotlightResultItem sel = _currentItems[_selectedIndex];
                    bool ctrlHeld = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
                    Action runAct = sel.OnExecute;
                    if (ctrlHeld)
                    {
                        if (sel.OnAdminExecute != null)
                        {
                            runAct = sel.OnAdminExecute;
                        }
                        else if (sel.OnSecondaryAction != null)
                        {
                            runAct = sel.OnSecondaryAction;
                        }
                        else if (!string.IsNullOrEmpty(sel.FileLocation))
                        {
                            string loc = sel.FileLocation;
                            runAct = delegate { ShellController.OpenFileLocation(loc); };
                        }
                    }
                    HideAnimated(delegate { if (runAct != null) runAct(); });
                }
            }
        }

        private void UpdateSelectionVisuals(bool scrollIntoView)
        {
            Brush selectedBg = LiquidGlassTheme.CreateAccentGradientBrush();
            Brush unselectedBadgeBg = LiquidGlassTheme.CreateGlassTileBrush(false);
            Brush swatchRimUnselected = LiquidGlassTheme.IsDarkMode ? _swatchRimLight : _swatchRimDark;

            for (int i = 0; i < _rowVisuals.Count; i++)
            {
                RowVisual rv = _rowVisuals[i];
                bool selected = (i == _selectedIndex);
                if (selected)
                {
                    rv.Row.Background = selectedBg;
                    if (rv.SfIconBox != null)
                    {
                        rv.SfIconBox.Background = _selectedBadgeBg;
                        rv.SfIconBox.Child = LiquidGlassTheme.CreateSfIcon(rv.SfIconName, 15.0, Brushes.White);
                    }
                    if (rv.SwatchBox != null) rv.SwatchBox.BorderBrush = _swatchRimLight;
                    if (rv.TitleText != null) rv.TitleText.Foreground = Brushes.White;
                    if (rv.SubtitleText != null) rv.SubtitleText.Foreground = _selectedSubtitleBrush;
                    if (rv.BadgeBorder != null) rv.BadgeBorder.Background = _selectedBadgeBg;
                    if (rv.BadgeText != null) rv.BadgeText.Foreground = Brushes.White;
                    if (scrollIntoView) rv.Row.BringIntoView();
                }
                else
                {
                    rv.Row.Background = rv.IsHovered ? LiquidGlassTheme.CreateHoverPillBrush() : Brushes.Transparent;
                    if (rv.SfIconBox != null)
                    {
                        rv.SfIconBox.Background = unselectedBadgeBg;
                        rv.SfIconBox.Child = LiquidGlassTheme.CreateSfIcon(rv.SfIconName, 15.0, LiquidGlassTheme.PrimaryTextBrush);
                    }
                    if (rv.SwatchBox != null) rv.SwatchBox.BorderBrush = swatchRimUnselected;
                    if (rv.TitleText != null) rv.TitleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
                    if (rv.SubtitleText != null) rv.SubtitleText.Foreground = LiquidGlassTheme.MutedTextBrush;
                    if (rv.BadgeBorder != null) rv.BadgeBorder.Background = unselectedBadgeBg;
                    if (rv.BadgeText != null) rv.BadgeText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
                }
            }

            if (_selectedIndex >= 0 && _selectedIndex < _currentItems.Count)
            {
                UpdateInspector(_currentItems[_selectedIndex]);
            }
            else
            {
                _inspectorStack.Children.Clear();
            }
        }

        private void UpdateInspector(SpotlightResultItem item)
        {
            _inspectorStack.Children.Clear();
            if (item == null) return;

            // 1. Hero Visual (72px app icon / color swatch / intelligence readout / SF squircle)
            FrameworkElement heroElement;
            if (item.HasColorSwatch)
            {
                Border swatchHero = new Border
                {
                    Width = 72,
                    Height = 72,
                    CornerRadius = new CornerRadius(18),
                    Background = FreezeBrush(new SolidColorBrush(item.SwatchColor)),
                    BorderBrush = LiquidGlassTheme.IsDarkMode ? _swatchRimLight : _swatchRimDark,
                    BorderThickness = new Thickness(1.5),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Effect = _heroShadow,
                    Margin = new Thickness(0, 4, 0, 12)
                };
                heroElement = swatchHero;
            }
            else if (!string.IsNullOrEmpty(item.HeroValue))
            {
                Border heroCard = new Border
                {
                    MinHeight = 72,
                    MaxWidth = 280,
                    CornerRadius = new CornerRadius(16),
                    Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                    BorderBrush = LiquidGlassTheme.DividerBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(14, 10, 14, 10),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Margin = new Thickness(0, 4, 0, 12)
                };
                StackPanel heroSp = new StackPanel
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                if (!string.IsNullOrEmpty(item.HeroCaption))
                {
                    heroSp.Children.Add(new TextBlock
                    {
                        Text = item.HeroCaption,
                        FontSize = 11.5,
                        Foreground = LiquidGlassTheme.MutedTextBrush,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                }
                heroSp.Children.Add(new TextBlock
                {
                    Text = item.HeroValue,
                    FontSize = item.HeroValue.Length > 14 ? 19.0 : 24.0,
                    FontWeight = FontWeights.Bold,
                    Foreground = LiquidGlassTheme.PrimaryTextBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
                heroCard.Child = heroSp;
                heroElement = heroCard;
            }
            else if (item.Icon != null)
            {
                Image bigIcon = new Image
                {
                    Source = item.Icon,
                    Width = 72,
                    Height = 72,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 4, 0, 12),
                    Effect = _heroShadow
                };
                RenderOptions.SetBitmapScalingMode(bigIcon, BitmapScalingMode.HighQuality);
                heroElement = bigIcon;
            }
            else
            {
                Border sfHero = new Border
                {
                    Width = 72,
                    Height = 72,
                    CornerRadius = new CornerRadius(18),
                    Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                    BorderBrush = LiquidGlassTheme.DividerBrush,
                    BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 4, 0, 12),
                    Child = LiquidGlassTheme.CreateSfIcon(
                        string.IsNullOrEmpty(item.SfIconName) ? "info" : item.SfIconName,
                        36.0,
                        LiquidGlassTheme.PrimaryTextBrush)
                };
                heroElement = sfHero;
            }
            _inspectorStack.Children.Add(heroElement);

            // 2. Title + Badge
            _inspectorStack.Children.Add(new TextBlock
            {
                Text = item.Title ?? "",
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxHeight = 46,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            string badgeStr = !string.IsNullOrEmpty(item.Category) ? item.Category : item.Badge;
            if (!string.IsNullOrEmpty(badgeStr))
            {
                Border badgePill = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                    Padding = new Thickness(9, 3, 9, 3),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 6, 0, 0)
                };
                badgePill.Child = new TextBlock
                {
                    Text = badgeStr,
                    FontSize = 11,
                    FontWeight = FontWeights.Medium,
                    Foreground = LiquidGlassTheme.SecondaryTextBrush
                };
                _inspectorStack.Children.Add(badgePill);
            }

            // 3. Subtitle / Path / Extra Detail
            _inspectorStack.Children.Add(new Border
            {
                Height = 1,
                Background = LiquidGlassTheme.DividerBrush,
                Margin = new Thickness(0, 10, 0, 8)
            });

            if (!string.IsNullOrEmpty(item.Subtitle))
            {
                _inspectorStack.Children.Add(new TextBlock
                {
                    Text = item.Subtitle,
                    FontSize = 12,
                    Foreground = LiquidGlassTheme.SecondaryTextBrush,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    MaxHeight = 36,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }

            if (!string.IsNullOrEmpty(item.ExtraDetail))
            {
                _inspectorStack.Children.Add(new TextBlock
                {
                    Text = item.ExtraDetail,
                    FontSize = 11.5,
                    Foreground = LiquidGlassTheme.MutedTextBrush,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    MaxHeight = 76,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 4, 0, 0)
                });
            }

            if (!string.IsNullOrEmpty(item.FileLocation))
            {
                _inspectorStack.Children.Add(new TextBlock
                {
                    Text = item.FileLocation,
                    FontSize = 10.5,
                    Foreground = LiquidGlassTheme.MutedTextBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    MaxWidth = 270,
                    Margin = new Thickness(0, 5, 0, 0),
                    ToolTip = item.FileLocation
                });
            }

            // 4. Clickable Quick Action Pills
            WrapPanel actionsPanel = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0)
            };

            if (item.OnExecute != null)
            {
                string primaryLabel = string.IsNullOrEmpty(item.PrimaryActionLabel)
                    ? "Открыть (Enter)"
                    : item.PrimaryActionLabel;
                Action capExec = item.OnExecute;
                actionsPanel.Children.Add(CreateInspectorActionPill(
                    primaryLabel,
                    null,
                    true,
                    delegate
                    {
                        HideAnimated(delegate { capExec(); });
                    }));
            }

            if (item.OnAdminExecute != null)
            {
                Action capAdmin = item.OnAdminExecute;
                actionsPanel.Children.Add(CreateInspectorActionPill(
                    "От админа",
                    "shield",
                    false,
                    delegate
                    {
                        HideAnimated(delegate { capAdmin(); });
                    }));
            }

            if (!string.IsNullOrEmpty(item.FileLocation))
            {
                string capLoc = item.FileLocation;
                if (File.Exists(capLoc) || Directory.Exists(capLoc))
                {
                    Border qlPill = CreateInspectorActionPill(
                        "Быстрый просмотр",
                        "eye",
                        false,
                        delegate
                        {
                            HideAnimated(delegate
                            {
                                if (ShellController.Instance != null) ShellController.Instance.ShowQuickLook(capLoc);
                            });
                        });
                    qlPill.ToolTip = "Открыть в Quick Look (Ctrl+Space)";
                    actionsPanel.Children.Add(qlPill);
                }

                actionsPanel.Children.Add(CreateInspectorActionPill(
                    "Показать в папке",
                    "folder",
                    false,
                    delegate
                    {
                        HideAnimated(delegate { ShellController.OpenFileLocation(capLoc); });
                    }));
            }

            if (!string.IsNullOrEmpty(item.SecondaryActionLabel) && item.OnSecondaryAction != null)
            {
                Action capSec = item.OnSecondaryAction;
                actionsPanel.Children.Add(CreateInspectorActionPill(
                    item.SecondaryActionLabel,
                    null,
                    false,
                    delegate
                    {
                        HideAnimated(delegate { capSec(); });
                    }));
            }

            if (actionsPanel.Children.Count > 0)
            {
                _inspectorStack.Children.Add(actionsPanel);
            }
        }

        private Border CreateInspectorActionPill(string label, string sfIconName, bool isPrimary, Action onClick)
        {
            Brush normalBg = isPrimary ? LiquidGlassTheme.CreateAccentGradientBrush() : LiquidGlassTheme.CreateGlassTileBrush(false);
            Brush fg = isPrimary ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush;

            Border pill = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = normalBg,
                BorderBrush = isPrimary ? Brushes.Transparent : LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(3, 3, 3, 3),
                Cursor = Cursors.Hand
            };

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (!string.IsNullOrEmpty(sfIconName))
            {
                UIElement ico = LiquidGlassTheme.CreateSfIcon(sfIconName, 12.0, fg);
                FrameworkElement icoFe = ico as FrameworkElement;
                if (icoFe != null)
                {
                    icoFe.VerticalAlignment = VerticalAlignment.Center;
                    icoFe.Margin = new Thickness(0, 0, 5, 0);
                }
                sp.Children.Add(ico);
            }
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11.5,
                FontWeight = isPrimary ? FontWeights.SemiBold : FontWeights.Medium,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center
            });
            pill.Child = sp;

            pill.MouseEnter += delegate
            {
                pill.Background = isPrimary ? LiquidGlassTheme.AccentBlueBrush : _actionPillHoverOverlay;
            };
            pill.MouseLeave += delegate
            {
                pill.Background = normalBg;
            };
            pill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };

            return pill;
        }

        private void PopulateResults(string query)
        {
            _resultsPanel.Children.Clear();
            _currentItems.Clear();
            _rowVisuals.Clear();
            _selectedIndex = 0;

            bool cmdMode = query.StartsWith(">");
            string cleanQuery = cmdMode ? query.Substring(1).Trim() : query;

            string lowerQuery = (query ?? "").ToLowerInvariant();
            bool clipboardMode = false;
            string clipboardFilter = "";
            if (!cmdMode)
            {
                if (lowerQuery == "cb" || lowerQuery == "буфер")
                {
                    clipboardMode = true;
                    clipboardFilter = "";
                }
                else if (lowerQuery.StartsWith("cb ") || lowerQuery.StartsWith("cb:"))
                {
                    clipboardMode = true;
                    clipboardFilter = query.Substring(3).Trim();
                }
                else if (lowerQuery.StartsWith("буфер ") || lowerQuery.StartsWith("буфер:"))
                {
                    clipboardMode = true;
                    clipboardFilter = query.Substring(6).Trim();
                }
            }

            int maxItems = (cmdMode || clipboardMode) ? 40 : 12;

            if (clipboardMode)
            {
                PopulateClipboardResults(clipboardFilter, true, maxItems, maxItems);
                if (string.IsNullOrEmpty(clipboardFilter) || _currentItems.Count == 0)
                {
                    AddResultItem(new SpotlightResultItem
                    {
                        Title = "Открыть окно истории буфера обмена",
                        Subtitle = _currentItems.Count == 0
                            ? "Совпадений не найдено — открыть полный список буфера"
                            : "Открыть интерактивный менеджер буфера обмена",
                        Badge = "Буфер",
                        Category = "Буфер обмена",
                        SfIconName = "note",
                        Icon = GetShellIcon("notes.png"),
                        PrimaryActionLabel = "Открыть (Enter)",
                        OnExecute = delegate
                        {
                            if (ShellController.Instance != null) ShellController.Instance.ToggleClipboardHistory();
                        }
                    }, maxItems);
                }

                bool hasCbResults = _currentItems.Count > 0;
                _topDivider.Visibility = hasCbResults ? Visibility.Visible : Visibility.Collapsed;
                _panesContainer.Visibility = hasCbResults ? Visibility.Visible : Visibility.Collapsed;
                UpdateSelectionVisuals(false);
                return;
            }

            // 1. Hex / RGB Color Preview Swatch
            if (!cmdMode && !string.IsNullOrEmpty(query) && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                SpotlightResultItem colorItem = TryBuildColorResult(query);
                if (colorItem != null)
                {
                    AddResultItem(colorItem, maxItems);
                }
            }

            // 2. Unit Conversion (km<->mi, kg<->lb, c<->f, cm<->in, gb<->mb)
            if (!cmdMode && !string.IsNullOrEmpty(query) && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                SpotlightResultItem unitItem = TryBuildUnitResult(query);
                if (unitItem != null)
                {
                    AddResultItem(unitItem, maxItems);
                }
            }

            // 3. Math expression evaluation (require at least one operator; support comma decimals)
            if (!cmdMode && !string.IsNullOrEmpty(query) && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                SpotlightResultItem mathItem = TryBuildMathResult(query);
                if (mathItem != null)
                {
                    AddResultItem(mathItem, maxItems);
                }
            }

            // 4. Terminal command ($...)
            if (query.StartsWith("$") && query.Length > 1)
            {
                string termCmd = query.Substring(1).Trim();
                string escapedCmd = termCmd.Replace("\"", "\\\"");
                AddResultItem(new SpotlightResultItem
                {
                    Title = "Выполнить в Терминале: " + termCmd,
                    Subtitle = "PowerShell / Windows Terminal",
                    Badge = "Терминал",
                    Category = "Терминал",
                    SfIconName = "terminal",
                    Icon = GetShellIcon("terminal.png"),
                    PrimaryActionLabel = "Открыть (Enter)",
                    OnExecute = delegate { ShellController.RunProcess("powershell.exe", "-NoExit -Command \"" + escapedCmd + "\""); }
                }, maxItems);
            }

            // 5. Web search (?...)
            if (query.StartsWith("?") && query.Length > 1)
            {
                string webQ = query.Substring(1).Trim();
                AddResultItem(new SpotlightResultItem
                {
                    Title = "Найти в Google: «" + webQ + "»",
                    Subtitle = "Открыть в браузере по умолчанию",
                    Badge = "Веб-поиск",
                    Category = "Веб-поиск",
                    SfIconName = "web",
                    Icon = GetShellIcon("chrome.png"),
                    PrimaryActionLabel = "Открыть (Enter)",
                    OnExecute = delegate { ShellController.RunProcess("https://www.google.com/search?q=" + Uri.EscapeDataString(webQ), ""); }
                }, maxItems);
            }

            // 6. Built-in Launcher & System Commands (>...)
            PopulateSystemCommands(cleanQuery, cmdMode, maxItems);

            // 7. Installed Applications Search (prefix-ranked + RU<->EN layout transliteration)
            if (!cmdMode && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                List<AppCatalogEntry> apps = ShellController.Instance != null
                    ? ShellController.Instance.InstalledApps
                    : new List<AppCatalogEntry>();

                if (string.IsNullOrEmpty(cleanQuery))
                {
                    for (int i = 0; i < apps.Count && _currentItems.Count < maxItems; i++)
                    {
                        AppCatalogEntry cap = apps[i];
                        AddResultItem(BuildAppResultItem(cap), maxItems);
                    }
                }
                else
                {
                    string altQuery = ConvertKeyboardLayout(cleanQuery);
                    List<KeyValuePair<int, AppCatalogEntry>> ranked = new List<KeyValuePair<int, AppCatalogEntry>>();
                    for (int i = 0; i < apps.Count; i++)
                    {
                        AppCatalogEntry item = apps[i];
                        int score = ScoreAppMatch(item, cleanQuery, altQuery);
                        if (score < 100) ranked.Add(new KeyValuePair<int, AppCatalogEntry>(score, item));
                    }
                    ranked.Sort(delegate(KeyValuePair<int, AppCatalogEntry> a, KeyValuePair<int, AppCatalogEntry> b)
                    {
                        int c = a.Key.CompareTo(b.Key);
                        return c != 0 ? c : string.Compare(a.Value.Title, b.Value.Title, StringComparison.CurrentCultureIgnoreCase);
                    });
                    for (int i = 0; i < ranked.Count && _currentItems.Count < maxItems; i++)
                    {
                        AddResultItem(BuildAppResultItem(ranked[i].Value), maxItems);
                    }
                }
            }

            // 7b. Direct file/folder path & Desktop files search (supports Quick Look via Ctrl+Space)
            if (!cmdMode && !string.IsNullOrEmpty(cleanQuery) && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                PopulateFileResults(cleanQuery, maxItems);
            }

            // 7c. Matching Clipboard History entries inside normal search
            if (!cmdMode && cleanQuery.Length >= 2 && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                PopulateClipboardResults(cleanQuery, false, maxItems, 3);
            }

            // 8. Fallback web search if query didn't match or user wants web search
            if (!string.IsNullOrEmpty(cleanQuery) && _currentItems.Count < maxItems &&
                !cmdMode && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                string qCopy = cleanQuery;
                AddResultItem(new SpotlightResultItem
                {
                    Title = "Искать в Интернете: «" + qCopy + "»",
                    Subtitle = "Открыть результаты поиска Google в браузере",
                    Badge = "Интернет",
                    Category = "Веб-поиск",
                    SfIconName = "web",
                    Icon = GetShellIcon("chrome.png"),
                    PrimaryActionLabel = "Открыть (Enter)",
                    OnExecute = delegate { ShellController.RunProcess("https://www.google.com/search?q=" + Uri.EscapeDataString(qCopy), ""); }
                }, maxItems);
            }

            bool hasResults = _currentItems.Count > 0;
            _topDivider.Visibility = hasResults ? Visibility.Visible : Visibility.Collapsed;
            _panesContainer.Visibility = hasResults ? Visibility.Visible : Visibility.Collapsed;

            UpdateSelectionVisuals(false);
        }

        private SpotlightResultItem BuildAppResultItem(AppCatalogEntry cap)
        {
            string exeName = string.IsNullOrEmpty(cap.Cmd) ? "" : IOPath.GetFileName(cap.Cmd);
            string sub = !string.IsNullOrEmpty(cap.Category)
                ? (string.IsNullOrEmpty(exeName) ? cap.Category : cap.Category + " • " + exeName)
                : exeName;

            return new SpotlightResultItem
            {
                Title = cap.Title,
                Subtitle = sub,
                Badge = "Приложение",
                Category = !string.IsNullOrEmpty(cap.Category) ? cap.Category : "Приложение",
                Icon = cap.IconSource ?? GetShellIcon("finder.png"),
                SfIconName = "apps",
                FileLocation = cap.Cmd,
                PrimaryActionLabel = "Открыть (Enter)",
                OnExecute = delegate { ShellController.RunProcess(cap.Cmd, cap.Args); },
                OnAdminExecute = delegate { ShellController.RunProcessEx(cap.Cmd, cap.Args, true); }
            };
        }

        private SpotlightResultItem TryBuildMathResult(string query)
        {
            string expr = query.Replace(',', '.').Trim();
            if (!Regex.IsMatch(expr, @"^[0-9\s\+\-\*/%\(\)\.]+$") ||
                !Regex.IsMatch(expr, @"[\d\)]\s*[\+\-\*/%]") ||
                !Regex.IsMatch(expr, @"[\+\-\*/%]\s*[\(\-\+]?\s*\d"))
            {
                return null;
            }

            try
            {
                using (System.Data.DataTable dt = new System.Data.DataTable())
                {
                    object val = dt.Compute(expr, "");
                    if (val != null && !(val is DBNull))
                    {
                        double num = Convert.ToDouble(val, CultureInfo.InvariantCulture);
                        if (!double.IsNaN(num) && !double.IsInfinity(num))
                        {
                            string resStr = num.ToString("G12", CultureInfo.InvariantCulture);
                            return new SpotlightResultItem
                            {
                                Title = query + " = " + resStr,
                                Subtitle = "Нажмите Enter, чтобы скопировать результат",
                                Badge = "Калькулятор",
                                Category = "Вычисления",
                                SfIconName = "calculator",
                                Icon = GetShellIcon("calculator.png"),
                                HeroValue = "= " + resStr,
                                HeroCaption = query,
                                PrimaryActionLabel = "Копировать (Enter)",
                                ExtraDetail = "Результат вычисления готов к вставке",
                                OnExecute = delegate
                                {
                                    CopyTextSafe(resStr);
                                    if (ShellController.Instance != null)
                                    {
                                        ShellController.Instance.ShowOsd("calculator", "Скопировано: " + resStr, -1.0);
                                    }
                                }
                            };
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private SpotlightResultItem TryBuildColorResult(string query)
        {
            Color parsed;
            if (!TryParseColor(query, out parsed)) return null;

            string hex = parsed.A == 255
                ? string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", parsed.R, parsed.G, parsed.B)
                : string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}{3:X2}", parsed.A, parsed.R, parsed.G, parsed.B);
            string rgbText = string.Format(CultureInfo.InvariantCulture, "rgb({0}, {1}, {2})", parsed.R, parsed.G, parsed.B);
            string hslText = FormatHsl(parsed);

            return new SpotlightResultItem
            {
                Title = hex,
                Subtitle = rgbText + " • Enter — скопировать HEX",
                Badge = "Цвет",
                Category = "Палитра цветов",
                SfIconName = "palette",
                HasColorSwatch = true,
                SwatchColor = parsed,
                ExtraDetail = rgbText + "\n" + hslText,
                PrimaryActionLabel = "Копировать (Enter)",
                SecondaryActionLabel = "Копировать RGB",
                OnExecute = delegate
                {
                    CopyTextSafe(hex);
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.ShowOsd("palette", "HEX скопирован: " + hex, -1.0);
                    }
                },
                OnSecondaryAction = delegate
                {
                    CopyTextSafe(rgbText);
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.ShowOsd("palette", "RGB скопирован: " + rgbText, -1.0);
                    }
                }
            };
        }

        private static bool TryParseColor(string raw, out Color color)
        {
            color = Colors.Transparent;
            if (string.IsNullOrEmpty(raw)) return false;
            string s = raw.Trim();

            Match hexMatch = Regex.Match(s, @"^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$");
            if (hexMatch.Success)
            {
                string h = hexMatch.Groups[1].Value;
                if (h.Length == 3)
                {
                    byte r = (byte)(Convert.ToByte(h.Substring(0, 1), 16) * 17);
                    byte g = (byte)(Convert.ToByte(h.Substring(1, 1), 16) * 17);
                    byte b = (byte)(Convert.ToByte(h.Substring(2, 1), 16) * 17);
                    color = Color.FromRgb(r, g, b);
                    return true;
                }
                if (h.Length == 6)
                {
                    byte r = Convert.ToByte(h.Substring(0, 2), 16);
                    byte g = Convert.ToByte(h.Substring(2, 2), 16);
                    byte b = Convert.ToByte(h.Substring(4, 2), 16);
                    color = Color.FromRgb(r, g, b);
                    return true;
                }
                if (h.Length == 8)
                {
                    byte a = Convert.ToByte(h.Substring(0, 2), 16);
                    byte r = Convert.ToByte(h.Substring(2, 2), 16);
                    byte g = Convert.ToByte(h.Substring(4, 2), 16);
                    byte b = Convert.ToByte(h.Substring(6, 2), 16);
                    color = Color.FromArgb(a, r, g, b);
                    return true;
                }
            }

            Match rgbFunc = Regex.Match(s, @"^rgb\s*\(\s*(\d{1,3})\s*[,;\s]\s*(\d{1,3})\s*[,;\s]\s*(\d{1,3})\s*\)$", RegexOptions.IgnoreCase);
            if (!rgbFunc.Success)
            {
                rgbFunc = Regex.Match(s, @"^(\d{1,3})\s*[,;]\s*(\d{1,3})\s*[,;]\s*(\d{1,3})$");
            }

            if (rgbFunc.Success)
            {
                int r, g, b;
                if (int.TryParse(rgbFunc.Groups[1].Value, out r) &&
                    int.TryParse(rgbFunc.Groups[2].Value, out g) &&
                    int.TryParse(rgbFunc.Groups[3].Value, out b) &&
                    r >= 0 && r <= 255 && g >= 0 && g <= 255 && b >= 0 && b <= 255)
                {
                    color = Color.FromRgb((byte)r, (byte)g, (byte)b);
                    return true;
                }
            }

            return false;
        }

        private static string FormatHsl(Color c)
        {
            double r = c.R / 255.0;
            double g = c.G / 255.0;
            double b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            double l = (max + min) / 2.0;
            double h = 0.0;
            double s = 0.0;

            if (max != min)
            {
                double d = max - min;
                s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
                if (max == r) h = (g - b) / d + (g < b ? 6.0 : 0.0);
                else if (max == g) h = (b - r) / d + 2.0;
                else h = (r - g) / d + 4.0;
                h /= 6.0;
            }

            return string.Format(CultureInfo.InvariantCulture,
                "hsl({0}°, {1}%, {2}%)",
                (int)Math.Round(h * 360.0),
                (int)Math.Round(s * 100.0),
                (int)Math.Round(l * 100.0));
        }

        private SpotlightResultItem TryBuildUnitResult(string query)
        {
            Match m = Regex.Match(
                query,
                @"^\s*([-+]?\d+(?:[.,]\d+)?)\s*([a-zA-Zа-яА-ЯёЁ°]+)(?:(?:\s+(?:to|in|as|в)\s+|\s*(?:->|=)\s*|\s+)([a-zA-Zа-яА-ЯёЁ°]+))?\s*$",
                RegexOptions.IgnoreCase);
            if (!m.Success) return null;

            double inputVal;
            string numStr = m.Groups[1].Value.Replace(',', '.');
            if (!double.TryParse(numStr, NumberStyles.Float, CultureInfo.InvariantCulture, out inputVal))
            {
                return null;
            }

            string fromUnit = NormalizeUnit(m.Groups[2].Value);
            if (string.IsNullOrEmpty(fromUnit)) return null;

            string toUnit = m.Groups[3].Success ? NormalizeUnit(m.Groups[3].Value) : GetDefaultPairedUnit(fromUnit);
            if (string.IsNullOrEmpty(toUnit) || string.Equals(fromUnit, toUnit, StringComparison.Ordinal))
            {
                return null;
            }

            double converted;
            string formulaNote;
            if (!TryConvertUnitValues(inputVal, fromUnit, toUnit, out converted, out formulaNote))
            {
                return null;
            }

            string inLabel = GetUnitDisplayLabel(fromUnit);
            string outLabel = GetUnitDisplayLabel(toUnit);
            string inFormatted = FormatNumber(inputVal);
            string outFormatted = FormatNumber(converted);
            string fullResult = outFormatted + " " + outLabel;

            return new SpotlightResultItem
            {
                Title = inFormatted + " " + inLabel + " = " + fullResult,
                Subtitle = formulaNote + " • Enter — скопировать",
                Badge = "Конвертер",
                Category = "Конвертация величин",
                SfIconName = "info",
                HeroValue = fullResult,
                HeroCaption = inFormatted + " " + inLabel,
                ExtraDetail = formulaNote,
                PrimaryActionLabel = "Копировать (Enter)",
                SecondaryActionLabel = "Копировать с ед.",
                OnExecute = delegate
                {
                    CopyTextSafe(outFormatted);
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.ShowOsd("info", "Скопировано: " + fullResult, -1.0);
                    }
                },
                OnSecondaryAction = delegate
                {
                    CopyTextSafe(fullResult);
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.ShowOsd("info", "Скопировано: " + fullResult, -1.0);
                    }
                }
            };
        }

        private static string NormalizeUnit(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string u = raw.Trim().ToLowerInvariant().Replace("°", "");
            if (u == "km" || u == "км" || u == "kilometer" || u == "kilometers" || u == "километр" || u == "километра" || u == "километров") return "km";
            if (u == "mi" || u == "mile" || u == "miles" || u == "миля" || u == "мили" || u == "миль" || u == "мил") return "mi";
            if (u == "kg" || u == "кг" || u == "kilogram" || u == "kilograms" || u == "килограмм" || u == "килограмма" || u == "килограммов") return "kg";
            if (u == "lb" || u == "lbs" || u == "pound" || u == "pounds" || u == "фунт" || u == "фунта" || u == "фунтов") return "lb";
            if (u == "c" || u == "celsius" || u == "цельсий" || u == "цельсия" || u == "с") return "c";
            if (u == "f" || u == "fahrenheit" || u == "фаренгейт" || u == "фаренгейта" || u == "ф") return "f";
            if (u == "cm" || u == "см" || u == "centimeter" || u == "centimeters" || u == "сантиметр" || u == "сантиметра" || u == "сантиметров") return "cm";
            if (u == "in" || u == "inch" || u == "inches" || u == "дюйм" || u == "дюйма" || u == "дюймов") return "in";
            if (u == "gb" || u == "гб" || u == "gigabyte" || u == "gigabytes" || u == "гигабайт" || u == "гигабайта" || u == "гигабайтов") return "gb";
            if (u == "mb" || u == "мб" || u == "megabyte" || u == "megabytes" || u == "мегабайт" || u == "мегабайта" || u == "мегабайтов") return "mb";
            return null;
        }

        private static string GetDefaultPairedUnit(string fromUnit)
        {
            if (fromUnit == "km") return "mi";
            if (fromUnit == "mi") return "km";
            if (fromUnit == "kg") return "lb";
            if (fromUnit == "lb") return "kg";
            if (fromUnit == "c") return "f";
            if (fromUnit == "f") return "c";
            if (fromUnit == "cm") return "in";
            if (fromUnit == "in") return "cm";
            if (fromUnit == "gb") return "mb";
            if (fromUnit == "mb") return "gb";
            return null;
        }

        private static bool TryConvertUnitValues(double value, string fromUnit, string toUnit, out double result, out string note)
        {
            result = 0.0;
            note = "";
            if (fromUnit == "km" && toUnit == "mi")
            {
                result = value * 0.62137119223733;
                note = "1 км ≈ 0.6214 миль";
                return true;
            }
            if (fromUnit == "mi" && toUnit == "km")
            {
                result = value * 1.609344;
                note = "1 миля = 1.6093 км";
                return true;
            }
            if (fromUnit == "kg" && toUnit == "lb")
            {
                result = value * 2.20462262185;
                note = "1 кг ≈ 2.2046 фунтов";
                return true;
            }
            if (fromUnit == "lb" && toUnit == "kg")
            {
                result = value * 0.45359237;
                note = "1 фунт ≈ 0.4536 кг";
                return true;
            }
            if (fromUnit == "c" && toUnit == "f")
            {
                result = value * 9.0 / 5.0 + 32.0;
                note = "°F = °C × 9/5 + 32";
                return true;
            }
            if (fromUnit == "f" && toUnit == "c")
            {
                result = (value - 32.0) * 5.0 / 9.0;
                note = "°C = (°F − 32) × 5/9";
                return true;
            }
            if (fromUnit == "cm" && toUnit == "in")
            {
                result = value / 2.54;
                note = "1 дюйм = 2.54 см";
                return true;
            }
            if (fromUnit == "in" && toUnit == "cm")
            {
                result = value * 2.54;
                note = "1 дюйм = 2.54 см";
                return true;
            }
            if (fromUnit == "gb" && toUnit == "mb")
            {
                result = value * 1024.0;
                note = "1 ГБ = 1024 МБ (" + FormatNumber(value * 1000.0) + " МБ дес.)";
                return true;
            }
            if (fromUnit == "mb" && toUnit == "gb")
            {
                result = value / 1024.0;
                note = "1024 МБ = 1 ГБ (" + FormatNumber(value / 1000.0) + " ГБ дес.)";
                return true;
            }
            return false;
        }

        private static string GetUnitDisplayLabel(string canonical)
        {
            if (canonical == "km") return "км";
            if (canonical == "mi") return "миль";
            if (canonical == "kg") return "кг";
            if (canonical == "lb") return "фунтов";
            if (canonical == "c") return "°C";
            if (canonical == "f") return "°F";
            if (canonical == "cm") return "см";
            if (canonical == "in") return "дюйм";
            if (canonical == "gb") return "ГБ";
            if (canonical == "mb") return "МБ";
            return canonical;
        }

        private static string FormatNumber(double value)
        {
            double rounded = Math.Round(value, 4);
            if (Math.Abs(rounded) >= 1e9 || (Math.Abs(rounded) > 0 && Math.Abs(rounded) < 1e-4))
            {
                return value.ToString("G8", CultureInfo.InvariantCulture);
            }
            return rounded.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private void PopulateSystemCommands(string cleanQuery, bool cmdMode, int maxItems)
        {
            if (!cmdMode && string.IsNullOrEmpty(cleanQuery)) return;

            long trashCount = 0;
            bool hasTrashCount = NativeMethods.GetTrashItemCount(out trashCount);
            string trashEmptySubtitle = hasTrashCount
                ? (trashCount > 0 ? string.Format("Удалить {0} объектов из Корзины Windows", trashCount) : "Корзина сейчас пуста")
                : "Удалить все файлы из Корзины Windows";

            SystemCommandDef[] cmds = new SystemCommandDef[]
            {
                new SystemCommandDef
                {
                    Title = "Снимок области экрана",
                    Subtitle = "Сделать скриншот выделенной области экрана",
                    Keywords = "скриншот screenshot снимок экран захват",
                    SfIcon = "screenshot",
                    IconFile = "preview.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.LaunchScreenshotTool(); }
                },
                new SystemCommandDef
                {
                    Title = "Тёмная тема",
                    Subtitle = "Включить тёмное оформление Windows и обои Tahoe Dark",
                    Keywords = "темная тёмная тема dark mode ночь",
                    SfIcon = "moon",
                    IconFile = "wallpaper.png",
                    Action = delegate
                    {
                        if (ShellController.Instance == null) return;
                        if (!ShellController.Instance.IsDarkMode) ShellController.Instance.ToggleDarkMode();
                        else ShellController.Instance.ShowOsd("moon", "Тёмная тема", -1.0);
                    }
                },
                new SystemCommandDef
                {
                    Title = "Светлая тема",
                    Subtitle = "Включить светлое оформление Windows и обои Tahoe Light",
                    Keywords = "светлая тема light mode день",
                    SfIcon = "sun",
                    IconFile = "wallpaper.png",
                    Action = delegate
                    {
                        if (ShellController.Instance == null) return;
                        if (ShellController.Instance.IsDarkMode) ShellController.Instance.ToggleDarkMode();
                        else ShellController.Instance.ShowOsd("sun", "Светлая тема", -1.0);
                    }
                },
                new SystemCommandDef
                {
                    Title = "Очистить Корзину",
                    Subtitle = trashEmptySubtitle,
                    Keywords = "корзина очистить trash empty recycle",
                    SfIcon = "trash",
                    IconFile = "trash-full.png",
                    Action = delegate { NativeMethods.EmptyRecycleBinAsync(); }
                },
                new SystemCommandDef
                {
                    Title = "Открыть Корзину",
                    Subtitle = "Показать содержимое Корзины в Проводнике",
                    Keywords = "корзина открыть trash open recycle",
                    SfIcon = "folder",
                    IconFile = "trash.png",
                    Action = delegate { ShellController.RunProcess("explorer.exe", "shell:RecycleBinFolder"); }
                },
                new SystemCommandDef
                {
                    Title = "Спящий режим",
                    Subtitle = "Перевести компьютер в режим сна",
                    Keywords = "сон sleep спящий режим",
                    SfIcon = "sleep",
                    IconFile = "settings.png",
                    Action = delegate { NativeMethods.SetSuspendState(false, false, false); }
                },
                new SystemCommandDef
                {
                    Title = "Заблокировать экран",
                    Subtitle = "Заблокировать сеанс Windows (Win+L)",
                    Keywords = "блокировка lock заблокировать экран",
                    SfIcon = "lock",
                    IconFile = "passwords.png",
                    Action = delegate { NativeMethods.LockWorkStation(); }
                },
                new SystemCommandDef
                {
                    Title = "Перезагрузка",
                    Subtitle = "Перезагрузить компьютер (с подтверждением)",
                    Keywords = "перезагрузка restart reboot",
                    SfIcon = "restart",
                    IconFile = "settings.png",
                    Action = delegate
                    {
                        if (MessageBox.Show("Перезагрузить компьютер сейчас?", "Перезагрузка",
                                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                        {
                            if (ShellController.Instance != null) ShellController.Instance.IsCleanShutdown = true;
                            NativeMethods.RestoreAllNativeShell();
                            ShellController.RunProcess("shutdown.exe", "/r /t 0");
                        }
                    }
                },
                new SystemCommandDef
                {
                    Title = "Настройки лаунчера",
                    Subtitle = "Управление панелями, Dock, обоями и автозапуском",
                    Keywords = "настройки settings параметры лаунчер",
                    SfIcon = "settings",
                    IconFile = "settings.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ShowLauncherSettings(); }
                },
                new SystemCommandDef
                {
                    Title = "Mission Control (Обзор окон)",
                    Subtitle = "Рабочие пространства и все открытые окна (F3)",
                    Keywords = "мишн mission control обзор окна spaces пространства",
                    SfIcon = "spaces",
                    IconFile = "mission-control.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleWindowSwitcher(); }
                },
                new SystemCommandDef
                {
                    Title = "Stage Manager (Постановщик)",
                    Subtitle = "Переключить группировку активных окон слева",
                    Keywords = "stage manager постановщик сцена",
                    SfIcon = "stage",
                    IconFile = "control-center.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleStageManager(); }
                },
                new SystemCommandDef
                {
                    Title = "Автоскрытие Dock",
                    Subtitle = "Включить или выключить автоматическое скрытие Dock",
                    Keywords = "dock док автоскрытие скрыть панель",
                    SfIcon = "dock",
                    IconFile = "launchpad.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleDockAutoHide(); }
                },
                new SystemCommandDef
                {
                    Title = "Все приложения",
                    Subtitle = "Открыть полноэкранный каталог программ (Win)",
                    Keywords = "все приложения launchpad лаунчпад каталог",
                    SfIcon = "apps",
                    IconFile = "launchpad.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleLaunchpad(); }
                },
                new SystemCommandDef
                {
                    Title = "Виджеты рабочего стола",
                    Subtitle = "Показать или скрыть виджеты часов, ресурсов и заметок",
                    Keywords = "виджеты widgets рабочий стол",
                    SfIcon = "widgets",
                    IconFile = "control-center.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleDesktopWidgets(); }
                },
                new SystemCommandDef
                {
                    Title = "Значки рабочего стола",
                    Subtitle = "Показать или скрыть ярлыки рабочего стола Windows",
                    Keywords = "значки иконки desktop рабочий стол",
                    SfIcon = "desktop",
                    IconFile = "desktop.png",
                    Action = delegate { NativeMethods.ToggleDesktopIcons(); }
                },
                new SystemCommandDef
                {
                    Title = "Сортировать рабочий стол: по типу",
                    Subtitle = "Упорядочить значки рабочего стола по категории файла",
                    Keywords = "сортировать сортировка рабочий стол по типу kind sort desktop",
                    SfIcon = "desktop",
                    IconFile = "desktop.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("Kind"); }
                },
                new SystemCommandDef
                {
                    Title = "Сортировать рабочий стол: по имени",
                    Subtitle = "Упорядочить значки рабочего стола по алфавиту",
                    Keywords = "сортировать сортировка рабочий стол по имени name sort desktop",
                    SfIcon = "desktop",
                    IconFile = "desktop.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("Name"); }
                },
                new SystemCommandDef
                {
                    Title = "Сортировать рабочий стол: по дате",
                    Subtitle = "Упорядочить значки рабочего стола по дате изменения",
                    Keywords = "сортировать сортировка рабочий стол по дате date modified sort desktop",
                    SfIcon = "desktop",
                    IconFile = "desktop.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("DateModified"); }
                },
                new SystemCommandDef
                {
                    Title = "Сортировать рабочий стол: по размеру",
                    Subtitle = "Упорядочить значки рабочего стола по размеру файла",
                    Keywords = "сортировать сортировка рабочий стол по размеру size sort desktop",
                    SfIcon = "desktop",
                    IconFile = "desktop.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("Size"); }
                },
                new SystemCommandDef
                {
                    Title = "Упорядочить значки (Clean Up)",
                    Subtitle = "Выровнять и аккуратно расставить значки рабочего стола",
                    Keywords = "упорядочить значки иконки clean up cleanup рабочий стол выровнять",
                    SfIcon = "refresh",
                    IconFile = "desktop.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.CleanUpDesktop(); }
                },
                new SystemCommandDef
                {
                    Title = "Стопки рабочего стола (Вкл/Выкл)",
                    Subtitle = "Сгруппировать файлы рабочего стола в интерактивные стопки",
                    Keywords = "стопки stacks рабочий стол группировка",
                    SfIcon = "folder",
                    IconFile = "desktop.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleDesktopStacks(); }
                },
                new SystemCommandDef
                {
                    Title = "Окно: влево",
                    Subtitle = "Разместить активное окно в левой половине экрана",
                    Keywords = "окно влево половина left tile snap sequoia тайлинг",
                    SfIcon = "chevron-left",
                    IconFile = "mission-control.png",
                    Action = delegate { SnapHelper.TileWindow(IntPtr.Zero, "left"); }
                },
                new SystemCommandDef
                {
                    Title = "Окно: вправо",
                    Subtitle = "Разместить активное окно в правой половине экрана",
                    Keywords = "окно вправо половина right tile snap sequoia тайлинг",
                    SfIcon = "chevron-right",
                    IconFile = "mission-control.png",
                    Action = delegate { SnapHelper.TileWindow(IntPtr.Zero, "right"); }
                },
                new SystemCommandDef
                {
                    Title = "Окно: на весь экран (Fill)",
                    Subtitle = "Заполнить рабочую область экрана активным окном",
                    Keywords = "окно весь экран развернуть fill maximize tile sequoia",
                    SfIcon = "maximize",
                    IconFile = "mission-control.png",
                    Action = delegate { SnapHelper.TileWindow(IntPtr.Zero, "fill"); }
                },
                new SystemCommandDef
                {
                    Title = "Окно: по центру",
                    Subtitle = "Центрировать активное окно (74% × 80%)",
                    Keywords = "окно по центру центр center tile sequoia",
                    SfIcon = "windows",
                    IconFile = "mission-control.png",
                    Action = delegate { SnapHelper.TileWindow(IntPtr.Zero, "center"); }
                },
                new SystemCommandDef
                {
                    Title = "Окно: вернуть размер",
                    Subtitle = "Восстановить исходные размер и позицию окна до тайлинга",
                    Keywords = "окно вернуть размер восстановить restore tile sequoia",
                    SfIcon = "minimize",
                    IconFile = "mission-control.png",
                    Action = delegate { SnapHelper.TileWindow(IntPtr.Zero, "restore"); }
                },
                new SystemCommandDef
                {
                    Title = "История буфера обмена",
                    Subtitle = "Открыть журнал скопированных текстов, изображений и файлов",
                    Keywords = "история буфер обмена clipboard history cb вставка",
                    SfIcon = "note",
                    IconFile = "notes.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleClipboardHistory(); }
                },
                new SystemCommandDef
                {
                    Title = "Ночной свет (Night Shift)",
                    Subtitle = "Включить или выключить тёплую цветовую температуру экрана",
                    Keywords = "ночной свет night shift теплый экран температура",
                    SfIcon = "sun",
                    IconFile = "settings.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleNightShift(); }
                },
                new SystemCommandDef
                {
                    Title = "Фокус (Не беспокоить)",
                    Subtitle = "Переключить режим фокусирования и отключения уведомлений",
                    Keywords = "фокус не беспокоить focus dnd do not disturb",
                    SfIcon = "moon",
                    IconFile = "settings.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleFocusMode(); }
                },
                new SystemCommandDef
                {
                    Title = "Выход из лаунчера",
                    Subtitle = "Закрыть Tahoe Launcher и вернуть панель Windows",
                    Keywords = "выход exit quit закрыть панель windows",
                    SfIcon = "power",
                    IconFile = "activity-monitor.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ShutdownAndRestoreWindows(); }
                }
            };

            string normQuery = NormalizeSearchText(cleanQuery);
            string normAlt = NormalizeSearchText(ConvertKeyboardLayout(cleanQuery));
            if (string.Equals(normAlt, normQuery, StringComparison.Ordinal)) normAlt = "";

            List<KeyValuePair<int, SystemCommandDef>> matched = new List<KeyValuePair<int, SystemCommandDef>>();
            for (int i = 0; i < cmds.Length; i++)
            {
                SystemCommandDef cmd = cmds[i];
                int score = i;
                if (!string.IsNullOrEmpty(normQuery))
                {
                    string normTitle = NormalizeSearchText(cmd.Title);
                    string normKw = NormalizeSearchText(cmd.Keywords);
                    string normSub = NormalizeSearchText(cmd.Subtitle);

                    if (normTitle.StartsWith(normQuery, StringComparison.OrdinalIgnoreCase))
                        score = 0 + i;
                    else if ((" " + normKw + " ").IndexOf(" " + normQuery + " ", StringComparison.OrdinalIgnoreCase) >= 0)
                        score = 100 + i;
                    else if (normTitle.IndexOf(normQuery, StringComparison.OrdinalIgnoreCase) >= 0)
                        score = 200 + i;
                    else if (normKw.IndexOf(normQuery, StringComparison.OrdinalIgnoreCase) >= 0)
                        score = 300 + i;
                    else if (normSub.IndexOf(normQuery, StringComparison.OrdinalIgnoreCase) >= 0)
                        score = 400 + i;
                    else if (!string.IsNullOrEmpty(normAlt) && normTitle.StartsWith(normAlt, StringComparison.OrdinalIgnoreCase))
                        score = 500 + i;
                    else if (!string.IsNullOrEmpty(normAlt) && (" " + normKw + " ").IndexOf(" " + normAlt + " ", StringComparison.OrdinalIgnoreCase) >= 0)
                        score = 600 + i;
                    else if (!string.IsNullOrEmpty(normAlt) && (normTitle.IndexOf(normAlt, StringComparison.OrdinalIgnoreCase) >= 0 || normKw.IndexOf(normAlt, StringComparison.OrdinalIgnoreCase) >= 0))
                        score = 700 + i;
                    else
                        continue;
                }
                matched.Add(new KeyValuePair<int, SystemCommandDef>(score, cmd));
            }

            matched.Sort(delegate(KeyValuePair<int, SystemCommandDef> a, KeyValuePair<int, SystemCommandDef> b)
            {
                return a.Key.CompareTo(b.Key);
            });

            for (int i = 0; i < matched.Count && _currentItems.Count < maxItems; i++)
            {
                SystemCommandDef cmd = matched[i].Value;
                AddResultItem(new SpotlightResultItem
                {
                    Title = cmd.Title,
                    Subtitle = cmd.Subtitle,
                    Badge = "Команда",
                    Category = "Системная команда",
                    SfIconName = cmd.SfIcon,
                    Icon = GetShellIcon(cmd.IconFile),
                    PrimaryActionLabel = "Открыть (Enter)",
                    OnExecute = cmd.Action
                }, maxItems);
            }
        }

        private static string NormalizeSearchText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.ToLowerInvariant().Replace('ё', 'е');
        }

        private static ImageSource GetShellIcon(string fileName)
        {
            return ShellController.Instance != null ? ShellController.Instance.GetIcon(fileName) : null;
        }

        private static void CopyTextSafe(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            try
            {
                Clipboard.SetText(text);
            }
            catch
            {
                try { Clipboard.SetDataObject(text, false); } catch { }
            }
        }

        private static List<ClipboardHistoryItem> GetClipboardSnapshotSafe()
        {
            try
            {
                if (ShellController.Instance != null)
                {
                    List<ClipboardHistoryItem> items = ShellController.Instance.GetClipboardHistorySnapshot();
                    if (items != null) return items;
                }
            }
            catch { }
            return new List<ClipboardHistoryItem>();
        }

        private void PopulateClipboardResults(string filter, bool includeNonTextWhenUnfiltered, int maxItems, int capToAdd)
        {
            List<ClipboardHistoryItem> snapshot = GetClipboardSnapshotSafe();
            if (snapshot.Count == 0 || capToAdd <= 0) return;

            string normFilter = NormalizeSearchText(filter);
            string altFilter = NormalizeSearchText(ConvertKeyboardLayout(filter));
            if (string.Equals(altFilter, normFilter, StringComparison.Ordinal)) altFilter = "";

            int added = 0;
            for (int i = 0; i < snapshot.Count && _currentItems.Count < maxItems && added < capToAdd; i++)
            {
                ClipboardHistoryItem item = snapshot[i];
                if (item == null) continue;

                string textPool = !string.IsNullOrEmpty(item.FullText) ? item.FullText : (item.PreviewText ?? "");
                if (!includeNonTextWhenUnfiltered && string.IsNullOrEmpty(textPool)) continue;

                if (!string.IsNullOrEmpty(normFilter))
                {
                    string normPool = NormalizeSearchText(textPool + " " + (item.PreviewText ?? ""));
                    bool match = normPool.IndexOf(normFilter, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!match && !string.IsNullOrEmpty(altFilter))
                    {
                        match = normPool.IndexOf(altFilter, StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                    if (!match) continue;
                }

                AddResultItem(BuildClipboardResultItem(item), maxItems);
                added++;
            }
        }

        private SpotlightResultItem BuildClipboardResultItem(ClipboardHistoryItem cb)
        {
            string rawFull = !string.IsNullOrEmpty(cb.FullText) ? cb.FullText : (cb.PreviewText ?? "");
            string rawPreview = !string.IsNullOrEmpty(cb.PreviewText) ? cb.PreviewText : rawFull;
            string singleLine = Regex.Replace(rawPreview.Trim(), @"\s+", " ");
            if (singleLine.Length > 72) singleLine = singleLine.Substring(0, 69) + "...";
            if (string.IsNullOrEmpty(singleLine))
            {
                singleLine = string.Equals(cb.Kind, "image", StringComparison.OrdinalIgnoreCase)
                    ? "Изображение из буфера"
                    : "(Запись буфера обмена)";
            }

            string kindLabel = "Текст";
            if (string.Equals(cb.Kind, "image", StringComparison.OrdinalIgnoreCase)) kindLabel = "Изображение";
            else if (string.Equals(cb.Kind, "files", StringComparison.OrdinalIgnoreCase)) kindLabel = "Файлы";

            DateTime localTime = cb.CapturedAt.Kind == DateTimeKind.Utc
                ? cb.CapturedAt.ToLocalTime()
                : cb.CapturedAt;
            string timeStr = cb.CapturedAt != DateTime.MinValue
                ? localTime.ToString("dd.MM HH:mm", CultureInfo.InvariantCulture)
                : "";
            string sub = kindLabel
                + (string.IsNullOrEmpty(timeStr) ? "" : (" • " + timeStr))
                + (cb.IsPinned ? " • Закреплено" : "");

            string detailText = rawFull.Trim();
            if (detailText.Length > 320) detailText = detailText.Substring(0, 317) + "...";

            string fileLoc = null;
            if (string.Equals(cb.Kind, "files", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(rawFull))
            {
                try
                {
                    string[] lines = rawFull.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length > 0)
                    {
                        string firstPath = lines[0].Trim();
                        if (!string.IsNullOrEmpty(firstPath) && (File.Exists(firstPath) || Directory.Exists(firstPath)))
                        {
                            fileLoc = firstPath;
                        }
                    }
                }
                catch { }
            }

            ClipboardHistoryItem capturedCb = cb;
            bool isRichClipboard = string.Equals(cb.Kind, "image", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(cb.Kind, "files", StringComparison.OrdinalIgnoreCase);
            string copyPayload = rawFull;
            return new SpotlightResultItem
            {
                Title = singleLine,
                Subtitle = sub,
                Badge = cb.IsPinned ? "Закреплено" : "Буфер",
                Category = "Буфер обмена",
                SfIconName = cb.IsPinned ? "pin" : "note",
                ExtraDetail = !string.IsNullOrEmpty(detailText) ? detailText : null,
                FileLocation = fileLoc,
                PrimaryActionLabel = (isRichClipboard || !string.IsNullOrEmpty(copyPayload)) ? "Вставить (Enter)" : "Открыть (Enter)",
                SecondaryActionLabel = isRichClipboard || string.IsNullOrEmpty(copyPayload) ? null : "Только копировать",
                OnExecute = delegate
                {
                    if (isRichClipboard && ShellController.Instance != null && ShellController.Instance.ClipboardHistory != null)
                    {
                        ShellController.Instance.ClipboardHistory.PasteEntry(capturedCb);
                        return;
                    }
                    CopyAndPasteClipboardText(copyPayload);
                },
                OnSecondaryAction = (isRichClipboard || string.IsNullOrEmpty(copyPayload))
                    ? (Action)null
                    : delegate
                    {
                        CopyTextSafe(copyPayload);
                        if (ShellController.Instance != null)
                        {
                            ShellController.Instance.ShowOsd("note", "Скопировано в буфер", -1.0);
                        }
                    }
            };
        }

        private static void CopyAndPasteClipboardText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                if (ShellController.Instance != null) ShellController.Instance.ToggleClipboardHistory();
                return;
            }

            CopyTextSafe(text);

            IntPtr target = ShellController.Instance != null ? ShellController.Instance.LastExternalForegroundHwnd : IntPtr.Zero;
            if (target == IntPtr.Zero || !NativeMethods.IsWindow(target) || NativeMethods.IsDesktopWindow(target))
            {
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.ShowOsd("note", "Скопировано в буфер", -1.0);
                }
                return;
            }

            if (ShellController.Instance != null)
            {
                ShellController.Instance.RevealWindowForActivation(target);
            }
            bool activated = NativeMethods.TryForceForegroundWindow(target);
            if (!activated)
            {
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.ShowOsd("note", "Скопировано в буфер", -1.0);
                }
                return;
            }

            DispatcherTimer pasteTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(55) };
            pasteTimer.Tick += delegate
            {
                pasteTimer.Stop();
                try
                {
                    if (NativeMethods.GetForegroundWindow() == target)
                    {
                        NativeMethods.ClearKeyboardModifiers();
                        NativeMethods.SelfKey(0x11, 0);
                        NativeMethods.SelfKey(0x56, 0);
                        NativeMethods.SelfKey(0x56, NativeMethods.KEYEVENTF_KEYUP);
                        NativeMethods.SelfKey(0x11, NativeMethods.KEYEVENTF_KEYUP);
                    }
                }
                catch { }
            };
            pasteTimer.Start();
        }

        private bool ContainsFileLocation(string path)
        {
            for (int i = 0; i < _currentItems.Count; i++)
            {
                string loc = _currentItems[i].FileLocation;
                if (!string.IsNullOrEmpty(loc) && string.Equals(loc, path, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private void PopulateFileResults(string cleanQuery, int maxItems)
        {
            if (_currentItems.Count >= maxItems || string.IsNullOrEmpty(cleanQuery)) return;

            try
            {
                string candidate = cleanQuery.Trim().Trim('"');
                if (candidate.StartsWith("~\\") || candidate.StartsWith("~/") || candidate == "~")
                {
                    string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    candidate = candidate.Length <= 2 ? home : IOPath.Combine(home, candidate.Substring(2));
                }
                if (candidate.IndexOf('%') >= 0)
                {
                    candidate = Environment.ExpandEnvironmentVariables(candidate);
                }
                if (candidate.IndexOf('\\') >= 0 || candidate.IndexOf('/') >= 0 ||
                    (candidate.Length >= 2 && candidate[1] == ':'))
                {
                    bool isFile = File.Exists(candidate);
                    bool isDir = !isFile && Directory.Exists(candidate);
                    if ((isFile || isDir) && !ContainsFileLocation(candidate))
                    {
                        AddResultItem(BuildFileResultItem(candidate, isDir), maxItems);
                    }
                }
            }
            catch { }

            if (cleanQuery.Length < 2 || _currentItems.Count >= maxItems) return;

            try
            {
                string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (string.IsNullOrEmpty(desktopDir) || !Directory.Exists(desktopDir)) return;

                string altQuery = ConvertKeyboardLayout(cleanQuery);
                string[] entries = Directory.GetFileSystemEntries(desktopDir);
                List<KeyValuePair<int, string>> matchedFiles = new List<KeyValuePair<int, string>>();
                int scanLimit = Math.Min(entries.Length, 100);
                for (int i = 0; i < scanLimit; i++)
                {
                    string path = entries[i];
                    string name = IOPath.GetFileName(path);
                    if (string.IsNullOrEmpty(name) || string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        FileAttributes attrs = File.GetAttributes(path);
                        if ((attrs & (FileAttributes.Hidden | FileAttributes.System)) == (FileAttributes.Hidden | FileAttributes.System))
                        {
                            continue;
                        }
                    }
                    catch { continue; }

                    if (ContainsFileLocation(path)) continue;

                    int score = 999;
                    if (name.StartsWith(cleanQuery, StringComparison.OrdinalIgnoreCase)) score = 0;
                    else if (name.IndexOf(cleanQuery, StringComparison.OrdinalIgnoreCase) >= 0) score = 2;
                    else if (!string.IsNullOrEmpty(altQuery) && !string.Equals(altQuery, cleanQuery, StringComparison.Ordinal))
                    {
                        if (name.StartsWith(altQuery, StringComparison.OrdinalIgnoreCase)) score = 4;
                        else if (name.IndexOf(altQuery, StringComparison.OrdinalIgnoreCase) >= 0) score = 6;
                    }
                    if (score < 100) matchedFiles.Add(new KeyValuePair<int, string>(score, path));
                }

                matchedFiles.Sort(delegate(KeyValuePair<int, string> a, KeyValuePair<int, string> b)
                {
                    int c = a.Key.CompareTo(b.Key);
                    return c != 0 ? c : string.Compare(IOPath.GetFileName(a.Value), IOPath.GetFileName(b.Value), StringComparison.CurrentCultureIgnoreCase);
                });

                int added = 0;
                for (int i = 0; i < matchedFiles.Count && _currentItems.Count < maxItems && added < 4; i++)
                {
                    string p = matchedFiles[i].Value;
                    bool isDir = Directory.Exists(p);
                    AddResultItem(BuildFileResultItem(p, isDir), maxItems);
                    added++;
                }
            }
            catch { }
        }

        private SpotlightResultItem BuildFileResultItem(string fullPath, bool isDir)
        {
            string name = IOPath.GetFileName(fullPath);
            if (string.IsNullOrEmpty(name)) name = fullPath;

            ImageSource ico = null;
            if (!isDir && ShellController.Instance != null)
            {
                try { ico = ShellController.Instance.ExtractHighResIcon(fullPath, 0); } catch { }
            }

            string capPath = fullPath;
            return new SpotlightResultItem
            {
                Title = name,
                Subtitle = isDir ? "Папка • Рабочий стол" : "Файл • Ctrl+Space для Quick Look",
                Badge = isDir ? "Папка" : "Файл",
                Category = isDir ? "Папка" : "Файл",
                SfIconName = isDir ? "folder" : "note",
                Icon = ico,
                FileLocation = fullPath,
                PrimaryActionLabel = "Открыть (Enter)",
                OnExecute = delegate { ShellController.RunProcess(capPath, ""); }
            };
        }

        private static int ScoreAppMatch(AppCatalogEntry item, string query, string altQuery)
        {
            string title = item.Title ?? "";
            string exe = IOPath.GetFileNameWithoutExtension(item.Cmd ?? "");
            if (title.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 0;
            if (exe.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 1;
            if (title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return 2;
            if (exe.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return 3;
            if (!string.IsNullOrEmpty(altQuery) && !string.Equals(altQuery, query, StringComparison.Ordinal))
            {
                if (title.StartsWith(altQuery, StringComparison.OrdinalIgnoreCase)) return 4;
                if (exe.StartsWith(altQuery, StringComparison.OrdinalIgnoreCase)) return 5;
                if (title.IndexOf(altQuery, StringComparison.OrdinalIgnoreCase) >= 0) return 6;
                if (exe.IndexOf(altQuery, StringComparison.OrdinalIgnoreCase) >= 0) return 7;
            }
            return 999;
        }

        private static string ConvertKeyboardLayout(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            const string en = "qwertyuiop[]asdfghjkl;'zxcvbnm,.QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>";
            const string ru = "йцукенгшщзхъфывапролджэячсмитьбюЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ";
            StringBuilder sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char ch = input[i];
                int idx = en.IndexOf(ch);
                if (idx >= 0) { sb.Append(ru[idx]); continue; }
                idx = ru.IndexOf(ch);
                if (idx >= 0) { sb.Append(en[idx]); continue; }
                sb.Append(ch);
            }
            return sb.ToString();
        }

        private void AddResultItem(SpotlightResultItem item, int maxItems)
        {
            if (_currentItems.Count >= maxItems) return;
            int idx = _currentItems.Count;
            _currentItems.Add(item);

            Border row = new Border
            {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 1, 0, 1),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            FrameworkElement rowGraphic;
            Border sfIconBox = null;
            string sfIconName = string.IsNullOrEmpty(item.SfIconName) ? "info" : item.SfIconName;
            Border swatchBox = null;
            if (item.HasColorSwatch)
            {
                swatchBox = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(7),
                    Background = FreezeBrush(new SolidColorBrush(item.SwatchColor)),
                    BorderBrush = LiquidGlassTheme.IsDarkMode ? _swatchRimLight : _swatchRimDark,
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 11, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                rowGraphic = swatchBox;
            }
            else if (item.Icon != null)
            {
                Image icon = new Image
                {
                    Source = item.Icon,
                    Width = 28,
                    Height = 28,
                    Margin = new Thickness(0, 0, 11, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
                rowGraphic = icon;
            }
            else
            {
                sfIconBox = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(7),
                    Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                    Margin = new Thickness(0, 0, 11, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = LiquidGlassTheme.CreateSfIcon(
                        sfIconName,
                        15.0,
                        LiquidGlassTheme.PrimaryTextBrush)
                };
                rowGraphic = sfIconBox;
            }
            Grid.SetColumn(rowGraphic, 0);
            g.Children.Add(rowGraphic);

            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock titleText = new TextBlock
            {
                Text = item.Title,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            texts.Children.Add(titleText);

            TextBlock subtitleText = null;
            if (!string.IsNullOrEmpty(item.Subtitle))
            {
                subtitleText = new TextBlock
                {
                    Text = item.Subtitle,
                    FontSize = 11,
                    Foreground = LiquidGlassTheme.MutedTextBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                texts.Children.Add(subtitleText);
            }
            Grid.SetColumn(texts, 1);
            g.Children.Add(texts);

            Border badgeBorder = null;
            TextBlock badgeText = null;
            if (!string.IsNullOrEmpty(item.Badge))
            {
                badgeBorder = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                    Padding = new Thickness(7, 2, 7, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                badgeText = new TextBlock
                {
                    Text = item.Badge,
                    FontSize = 10.5,
                    Foreground = LiquidGlassTheme.SecondaryTextBrush
                };
                badgeBorder.Child = badgeText;
                Grid.SetColumn(badgeBorder, 2);
                g.Children.Add(badgeBorder);
            }

            row.Child = g;

            RowVisual rv = new RowVisual
            {
                Row = row,
                SfIconBox = sfIconBox,
                SfIconName = sfIconName,
                SwatchBox = swatchBox,
                TitleText = titleText,
                SubtitleText = subtitleText,
                BadgeBorder = badgeBorder,
                BadgeText = badgeText,
                IsHovered = false
            };
            _rowVisuals.Add(rv);

            int capturedIdx = idx;
            SpotlightResultItem capturedItem = item;
            RowVisual capturedRv = rv;
            row.MouseEnter += delegate
            {
                capturedRv.IsHovered = true;
                if (_selectedIndex != capturedIdx)
                {
                    _selectedIndex = capturedIdx;
                    UpdateSelectionVisuals(false);
                }
            };
            row.MouseLeave += delegate
            {
                capturedRv.IsHovered = false;
                if (_selectedIndex != capturedIdx)
                {
                    capturedRv.Row.Background = Brushes.Transparent;
                }
            };
            row.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                HideAnimated(delegate
                {
                    if (capturedItem.OnExecute != null) capturedItem.OnExecute();
                });
            };

            _resultsPanel.Children.Add(row);
        }
    }
}
