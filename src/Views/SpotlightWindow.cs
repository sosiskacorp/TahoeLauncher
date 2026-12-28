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
        public string FrecencyKey;
        public int MatchScore;
    }

    public partial class SpotlightWindow : Window, IThemeRefreshable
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
        private static readonly Brush _selectedSubtitleBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(222, 245, 248, 255));
        private static readonly Brush _selectedBadgeBg = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(52, 255, 255, 255));
        private static readonly Brush _swatchRimLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(145, 255, 255, 255));
        private static readonly Brush _swatchRimDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(95, 20, 24, 36));
        private static readonly Brush _actionPillHoverOverlay = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(42, 10, 132, 255));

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
            ScreenInfo mon = ScreenHelper.GetActiveMonitor();
            Width = Math.Min(780.0, mon.BoundsDip.Width - 36.0);
            Left = mon.BoundsDip.Left + (mon.BoundsDip.Width - Width) / 2.0;
            Top = mon.BoundsDip.Top + mon.BoundsDip.Height * 0.18;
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

            ScreenInfo mon = ScreenHelper.GetActiveMonitor();
            Width = Math.Min(780.0, mon.BoundsDip.Width - 36.0);
            Left = mon.BoundsDip.Left + (mon.BoundsDip.Width - Width) / 2.0;
            Top = mon.BoundsDip.Top + mon.BoundsDip.Height * 0.18;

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
            string q = _searchBox.Text.Trim();
            PopulateResults(q);
            ScheduleAsyncWindowsSearch(q);
        }

        private void ExecuteResultItem(SpotlightResultItem item, Action runAct)
        {
            if (item != null && !string.IsNullOrEmpty(item.FrecencyKey))
            {
                RecordFrecencyUse(item.FrecencyKey);
            }
            HideAnimated(delegate { if (runAct != null) runAct(); });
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
                    ExecuteResultItem(sel, runAct);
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
                    Background = LiquidGlassTheme.CreateFrozenBrush(item.SwatchColor),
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
                    Background = LiquidGlassTheme.CreateFrozenBrush(item.SwatchColor),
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
                ExecuteResultItem(capturedItem, capturedItem.OnExecute);
            };

            _resultsPanel.Children.Add(row);
        }
    }
}
