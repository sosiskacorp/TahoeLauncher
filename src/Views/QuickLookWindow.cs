using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IOPath = System.IO.Path;

namespace MacOSTahoe
{
    public class QuickLookWindow : Window
    {
        public static volatile bool Active = false;

        private const int MaxTextPreviewBytes = 65536;
        private const int FolderCountCap = 500;

        private static readonly Brush _wellBgDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(46, 0, 0, 0)));
        private static readonly Brush _wellBgLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(148, 255, 255, 255)));
        private static readonly Brush _mediaStageBgDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(170, 8, 10, 16)));
        private static readonly Brush _mediaStageBgLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(210, 22, 26, 36)));
        private static readonly Brush _buttonHoverDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(62, 255, 255, 255)));
        private static readonly Brush _buttonHoverLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(36, 18, 24, 38)));
        private static readonly DropShadowEffect _cardShadow = LiquidGlassTheme.CreateSoftShadow(32.0, 10.0, 0.56);
        private static readonly DropShadowEffect _iconShadow = LiquidGlassTheme.CreateSoftShadow(16.0, 5.0, 0.42);
        private static readonly FontFamily _monoFont = new FontFamily("Consolas, Cascadia Mono, Courier New");

        private static readonly HashSet<string> _imageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".ico", ".tif", ".tiff"
        };

        private static readonly HashSet<string> _textExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".md", ".json", ".cs", ".py", ".js", ".ts", ".html", ".css",
            ".xml", ".yaml", ".yml", ".ini", ".log", ".ps1", ".bat", ".cmd",
            ".sh", ".csv", ".url"
        };

        private static readonly HashSet<string> _audioExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp3", ".wav", ".wma", ".m4a"
        };

        private static readonly HashSet<string> _videoExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".wmv", ".avi", ".mov"
        };

        private static readonly HashSet<string> _archiveExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".zip", ".rar", ".7z", ".tar", ".gz", ".xz", ".bz2", ".cab", ".iso"
        };

        private Border _card;
        private Grid _cardClipHost;
        private Border _topSheen;
        private ScaleTransform _scaleTransform;

        private Border _topDivider;
        private Border _bottomDivider;
        private TextBlock _titleText;
        private Border _metaPill;
        private TextBlock _metaText;
        private Border _qlBadge;
        private StackPanel _qlBadgeContent;
        private TextBlock _qlBadgeText;
        private Grid _previewHost;
        private TextBlock _footerHintText;

        private Border _btnOpen;
        private Border _btnReveal;
        private Border _btnCopyPath;
        private Border _textWellBorder;
        private TextBox _textPreviewBox;
        private Border _infoCardBorder;
        private readonly List<TextBlock> _dynamicPrimaryTexts = new List<TextBlock>();
        private readonly List<TextBlock> _dynamicSecondaryTexts = new List<TextBlock>();
        private readonly List<TextBlock> _dynamicMutedTexts = new List<TextBlock>();
        private readonly List<Border> _actionButtons = new List<Border>();

        private MediaElement _activeMediaElement;
        private bool _mediaIsPlaying = false;
        private Border _mediaPlayBtn;
        private TextBlock _mediaStatusText;
        private DispatcherTimer _mediaTimer;
        private DispatcherTimer _copyFeedbackTimer;

        private string _currentPath = "";
        private string _openTargetPath = "";
        private string _openTargetArgs = "";
        private string _loadedTextContent = "";
        private bool _currentExists = false;
        private bool _isClosing = false;
        private int _animGeneration = 0;

        public QuickLookWindow()
        {
            Title = "Быстрый просмотр";
            Width = 700;
            Height = 540;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            BuildUI();
            ApplyThemeVisuals();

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

            Closed += delegate
            {
                Active = false;
                StopAndClearMedia();
                StopTimers();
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
            _scaleTransform = new ScaleTransform(1.0, 1.0);

            _card = new Border
            {
                Margin = new Thickness(20),
                CornerRadius = new CornerRadius(20),
                Background = LiquidGlassTheme.CreateCardGlassBrush(true),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Effect = _cardShadow,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _scaleTransform
            };

            _cardClipHost = new Grid();
            _cardClipHost.SizeChanged += delegate
            {
                double w = _cardClipHost.ActualWidth;
                double h = _cardClipHost.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), 19.0, 19.0);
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

            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header bar
            Grid header = new Grid
            {
                Margin = new Thickness(16, 12, 16, 10),
                Background = Brushes.Transparent
            };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            StackPanel trafficLights = LiquidGlassTheme.CreateTrafficLights(
                delegate { HideAnimated(); },
                null,
                null);
            Grid.SetColumn(trafficLights, 0);
            header.Children.Add(trafficLights);

            StackPanel titleStack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 12, 0)
            };

            _titleText = new TextBlock
            {
                Text = "Быстрый просмотр",
                FontSize = 14.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 370.0
            };
            titleStack.Children.Add(_titleText);

            _metaPill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(0, 4, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _metaText = new TextBlock
            {
                Text = "",
                FontSize = 11.0,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 360.0
            };
            _metaPill.Child = _metaText;
            titleStack.Children.Add(_metaPill);

            Grid.SetColumn(titleStack, 1);
            header.Children.Add(titleStack);

            _qlBadge = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 4, 9, 4),
                VerticalAlignment = VerticalAlignment.Center
            };
            _qlBadgeContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement eyeIcon = LiquidGlassTheme.CreateSfIcon("eye", 12.0, LiquidGlassTheme.SecondaryTextBrush);
            FrameworkElement eyeFe = eyeIcon as FrameworkElement;
            if (eyeFe != null) eyeFe.Margin = new Thickness(0, 0, 5, 0);
            _qlBadgeContent.Children.Add(eyeIcon);

            _qlBadgeText = new TextBlock
            {
                Text = "Quick Look",
                FontSize = 11.0,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            _qlBadgeContent.Children.Add(_qlBadgeText);
            _qlBadge.Child = _qlBadgeContent;
            Grid.SetColumn(_qlBadge, 2);
            header.Children.Add(_qlBadge);

            Grid.SetRow(header, 0);
            layout.Children.Add(header);

            _topDivider = new Border
            {
                Height = 1,
                Background = LiquidGlassTheme.DividerBrush
            };
            Grid.SetRow(_topDivider, 1);
            layout.Children.Add(_topDivider);

            // Preview content host
            _previewHost = new Grid
            {
                Margin = new Thickness(16, 12, 16, 12)
            };
            Grid.SetRow(_previewHost, 2);
            layout.Children.Add(_previewHost);

            _bottomDivider = new Border
            {
                Height = 1,
                Background = LiquidGlassTheme.DividerBrush
            };
            Grid.SetRow(_bottomDivider, 3);
            layout.Children.Add(_bottomDivider);

            // Bottom action bar
            Grid footer = new Grid
            {
                Margin = new Thickness(16, 10, 16, 12)
            };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _footerHintText = new TextBlock
            {
                Text = "Пробел или Esc — закрыть",
                FontSize = 11.0,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_footerHintText, 0);
            footer.Children.Add(_footerHintText);

            StackPanel actionRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _btnCopyPath = CreateActionButton("Копировать путь", "note", false, delegate
            {
                if (!string.IsNullOrEmpty(_currentPath))
                {
                    CopyTextSafe(_currentPath);
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.ShowOsd("note", "Путь скопирован", -1.0);
                    }
                }
            });
            _btnCopyPath.Margin = new Thickness(0, 0, 8, 0);
            actionRow.Children.Add(_btnCopyPath);

            _btnReveal = CreateActionButton("Показать в Проводнике", "folder", false, delegate
            {
                if (!string.IsNullOrEmpty(_currentPath) && _currentExists)
                {
                    string p = _currentPath;
                    HideAnimated();
                    ShellController.OpenFileLocation(p);
                }
            });
            _btnReveal.Margin = new Thickness(0, 0, 8, 0);
            actionRow.Children.Add(_btnReveal);

            _btnOpen = CreateActionButton("Открыть", "play", true, delegate
            {
                if (!string.IsNullOrEmpty(_openTargetPath) && _currentExists)
                {
                    string target = _openTargetPath;
                    string args = _openTargetArgs;
                    HideAnimated();
                    ShellController.RunProcess(target, args);
                }
            });
            actionRow.Children.Add(_btnOpen);

            Grid.SetColumn(actionRow, 1);
            footer.Children.Add(actionRow);

            Grid.SetRow(footer, 4);
            layout.Children.Add(footer);

            _cardClipHost.Children.Add(layout);
            _card.Child = _cardClipHost;
            Content = _card;
        }

        private Border CreateActionButton(string label, string sfIconName, bool isPrimary, Action onClick)
        {
            Border pill = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = isPrimary ? LiquidGlassTheme.CreateAccentGradientBrush() : LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = isPrimary ? Brushes.Transparent : LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 6, 11, 6),
                Cursor = Cursors.Hand,
                Tag = isPrimary
            };

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            Brush fg = isPrimary ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush;
            if (!string.IsNullOrEmpty(sfIconName))
            {
                UIElement ico = LiquidGlassTheme.CreateSfIcon(sfIconName, 12.0, fg);
                FrameworkElement icoFe = ico as FrameworkElement;
                if (icoFe != null)
                {
                    icoFe.VerticalAlignment = VerticalAlignment.Center;
                    icoFe.Margin = new Thickness(0, 0, 6, 0);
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
                bool primary = (pill.Tag is bool) && (bool)pill.Tag;
                if (primary)
                {
                    pill.Background = LiquidGlassTheme.AccentBlueBrush;
                }
                else
                {
                    pill.Background = LiquidGlassTheme.IsDarkMode ? _buttonHoverDark : _buttonHoverLight;
                }
            };
            pill.MouseLeave += delegate
            {
                bool primary = (pill.Tag is bool) && (bool)pill.Tag;
                pill.Background = primary ? LiquidGlassTheme.CreateAccentGradientBrush() : LiquidGlassTheme.CreateGlassTileBrush(false);
            };
            pill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };

            _actionButtons.Add(pill);
            return pill;
        }

        private static void UpdateActionButtonTheme(Border pill, string sfIconName)
        {
            if (pill == null) return;
            bool isPrimary = (pill.Tag is bool) && (bool)pill.Tag;
            pill.Background = isPrimary ? LiquidGlassTheme.CreateAccentGradientBrush() : LiquidGlassTheme.CreateGlassTileBrush(false);
            pill.BorderBrush = isPrimary ? Brushes.Transparent : LiquidGlassTheme.DividerBrush;

            StackPanel sp = pill.Child as StackPanel;
            if (sp == null) return;
            Brush fg = isPrimary ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush;
            for (int i = 0; i < sp.Children.Count; i++)
            {
                TextBlock tb = sp.Children[i] as TextBlock;
                if (tb != null)
                {
                    tb.Foreground = fg;
                }
                else if (i == 0 && !string.IsNullOrEmpty(sfIconName))
                {
                    UIElement icon = LiquidGlassTheme.CreateSfIcon(sfIconName, 12.0, fg);
                    FrameworkElement icoFe = icon as FrameworkElement;
                    if (icoFe != null)
                    {
                        icoFe.VerticalAlignment = VerticalAlignment.Center;
                        icoFe.Margin = new Thickness(0, 0, 6, 0);
                    }
                    sp.Children.RemoveAt(0);
                    sp.Children.Insert(0, icon);
                }
            }
        }

        public void ShowForPath(string filePath)
        {
            _animGeneration++;
            _isClosing = false;
            StopAndClearMedia();
            StopTimers();

            _currentPath = string.IsNullOrEmpty(filePath) ? "" : filePath.Trim();
            _openTargetPath = _currentPath;
            _openTargetArgs = "";
            _loadedTextContent = "";

            CenterOnPrimaryScreen();
            BuildPreviewForPath(_currentPath);
            ApplyThemeVisuals();

            Active = true;
            _card.BeginAnimation(UIElement.OpacityProperty, null);
            _card.Opacity = 0.0;
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);

            if (!IsVisible)
            {
                Show();
            }
            Activate();
            Focus();

            AnimationHelper.SpringPopIn(_card, _scaleTransform, 0.91, 220);
        }

        public void HideAnimated()
        {
            Active = false;
            StopAndClearMedia();
            StopTimers();

            if (_isClosing || !IsVisible)
            {
                return;
            }
            _isClosing = true;
            int gen = _animGeneration;

            AnimationHelper.ScaleAndFadeOut(_card, _scaleTransform, 0.94, 130, delegate
            {
                if (_animGeneration == gen && _isClosing)
                {
                    Hide();
                    _isClosing = false;
                }
            });
        }

        public void ApplyThemeVisuals()
        {
            if (_card != null)
            {
                _card.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
                _card.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            }
            if (_topSheen != null) _topSheen.Background = LiquidGlassTheme.CreateTopSheenBrush();
            if (_topDivider != null) _topDivider.Background = LiquidGlassTheme.DividerBrush;
            if (_bottomDivider != null) _bottomDivider.Background = LiquidGlassTheme.DividerBrush;
            if (_titleText != null) _titleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_metaPill != null) _metaPill.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            if (_metaText != null) _metaText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            if (_qlBadge != null)
            {
                _qlBadge.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _qlBadge.BorderBrush = LiquidGlassTheme.DividerBrush;
            }
            if (_qlBadgeText != null) _qlBadgeText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            if (_qlBadgeContent != null && _qlBadgeContent.Children.Count > 0)
            {
                UIElement eye = LiquidGlassTheme.CreateSfIcon("eye", 12.0, LiquidGlassTheme.SecondaryTextBrush);
                FrameworkElement eyeFe = eye as FrameworkElement;
                if (eyeFe != null) eyeFe.Margin = new Thickness(0, 0, 5, 0);
                _qlBadgeContent.Children.RemoveAt(0);
                _qlBadgeContent.Children.Insert(0, eye);
            }
            if (_footerHintText != null) _footerHintText.Foreground = LiquidGlassTheme.MutedTextBrush;

            UpdateActionButtonTheme(_btnCopyPath, "note");
            UpdateActionButtonTheme(_btnReveal, "folder");
            UpdateActionButtonTheme(_btnOpen, "play");

            if (_textWellBorder != null)
            {
                _textWellBorder.Background = LiquidGlassTheme.IsDarkMode ? _wellBgDark : _wellBgLight;
                _textWellBorder.BorderBrush = LiquidGlassTheme.DividerBrush;
            }
            if (_textPreviewBox != null)
            {
                _textPreviewBox.Foreground = LiquidGlassTheme.PrimaryTextBrush;
                _textPreviewBox.CaretBrush = LiquidGlassTheme.AccentBlueBrush;
            }
            if (_infoCardBorder != null)
            {
                _infoCardBorder.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _infoCardBorder.BorderBrush = LiquidGlassTheme.DividerBrush;
            }
            for (int i = 0; i < _dynamicPrimaryTexts.Count; i++)
            {
                _dynamicPrimaryTexts[i].Foreground = LiquidGlassTheme.PrimaryTextBrush;
            }
            for (int i = 0; i < _dynamicSecondaryTexts.Count; i++)
            {
                _dynamicSecondaryTexts[i].Foreground = LiquidGlassTheme.SecondaryTextBrush;
            }
            for (int i = 0; i < _dynamicMutedTexts.Count; i++)
            {
                _dynamicMutedTexts[i].Foreground = LiquidGlassTheme.MutedTextBrush;
            }
        }

        private void CenterOnPrimaryScreen()
        {
            double screenW = SystemParameters.PrimaryScreenWidth;
            double screenH = SystemParameters.PrimaryScreenHeight;
            Left = Math.Max(12.0, (screenW - Width) / 2.0);
            Top = Math.Max(36.0, (screenH - Height) / 2.0);
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape || e.Key == Key.Space)
            {
                e.Handled = true;
                HideAnimated();
            }
        }

        private void StopTimers()
        {
            if (_mediaTimer != null)
            {
                _mediaTimer.Stop();
                _mediaTimer = null;
            }
            if (_copyFeedbackTimer != null)
            {
                _copyFeedbackTimer.Stop();
                _copyFeedbackTimer = null;
            }
        }

        private void StopAndClearMedia()
        {
            _mediaIsPlaying = false;
            if (_activeMediaElement != null)
            {
                try { _activeMediaElement.Stop(); } catch { }
                try { _activeMediaElement.Close(); } catch { }
                try { _activeMediaElement.Source = null; } catch { }
                _activeMediaElement = null;
            }
            _mediaPlayBtn = null;
            _mediaStatusText = null;
        }

        private void BuildPreviewForPath(string path)
        {
            _previewHost.Children.Clear();
            _dynamicPrimaryTexts.Clear();
            _dynamicSecondaryTexts.Clear();
            _dynamicMutedTexts.Clear();
            _textWellBorder = null;
            _textPreviewBox = null;
            _infoCardBorder = null;

            bool isFile = !string.IsNullOrEmpty(path) && File.Exists(path);
            bool isDir = !isFile && !string.IsNullOrEmpty(path) && Directory.Exists(path);
            _currentExists = isFile || isDir;

            if (!_currentExists)
            {
                _titleText.Text = string.IsNullOrEmpty(path) ? "Нет выбранного файла" : IOPath.GetFileName(path);
                if (string.IsNullOrEmpty(_titleText.Text)) _titleText.Text = path;
                _metaText.Text = "Объект не найден";
                _metaPill.Visibility = Visibility.Visible;
                SetActionButtonsEnabled(false, false, !string.IsNullOrEmpty(path));
                RenderMissingCard(path);
                return;
            }

            SetActionButtonsEnabled(true, true, true);

            if (isDir)
            {
                string dirName = IOPath.GetFileName(path.TrimEnd('\\', '/'));
                if (string.IsNullOrEmpty(dirName)) dirName = path;
                _titleText.Text = dirName;
                RenderFolderOrInfoCard(path, true);
                return;
            }

            string fileName = IOPath.GetFileName(path);
            _titleText.Text = string.IsNullOrEmpty(fileName) ? path : fileName;
            string ext = (IOPath.GetExtension(path) ?? "").ToLowerInvariant();

            if (_imageExtensions.Contains(ext))
            {
                if (TryRenderImagePreview(path, ext))
                {
                    return;
                }
            }

            if (_textExtensions.Contains(ext))
            {
                if (TryRenderTextPreview(path, ext))
                {
                    return;
                }
            }

            if (_audioExtensions.Contains(ext) || _videoExtensions.Contains(ext))
            {
                if (TryRenderMediaPreview(path, ext, _audioExtensions.Contains(ext)))
                {
                    return;
                }
            }

            RenderFolderOrInfoCard(path, false);
        }

        private void SetActionButtonsEnabled(bool canOpen, bool canReveal, bool canCopyPath)
        {
            if (_btnOpen != null)
            {
                _btnOpen.IsEnabled = canOpen;
                _btnOpen.Opacity = canOpen ? 1.0 : 0.45;
            }
            if (_btnReveal != null)
            {
                _btnReveal.IsEnabled = canReveal;
                _btnReveal.Opacity = canReveal ? 1.0 : 0.45;
            }
            if (_btnCopyPath != null)
            {
                _btnCopyPath.IsEnabled = canCopyPath;
                _btnCopyPath.Opacity = canCopyPath ? 1.0 : 0.45;
            }
        }

        private void RenderMissingCard(string path)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(24)
            };
            _infoCardBorder = card;

            StackPanel sp = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            Border iconCircle = new Border
            {
                Width = 64,
                Height = 64,
                CornerRadius = new CornerRadius(18),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 14),
                Child = LiquidGlassTheme.CreateSfIcon("info", 32.0, LiquidGlassTheme.SecondaryTextBrush)
            };
            sp.Children.Add(iconCircle);

            TextBlock heading = new TextBlock
            {
                Text = "Не удалось открыть объект",
                FontSize = 15.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _dynamicPrimaryTexts.Add(heading);
            sp.Children.Add(heading);

            TextBlock sub = new TextBlock
            {
                Text = string.IsNullOrEmpty(path) ? "Путь не указан." : path,
                FontSize = 12.0,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 520,
                Margin = new Thickness(0, 6, 0, 0)
            };
            _dynamicMutedTexts.Add(sub);
            sp.Children.Add(sub);

            card.Child = sp;
            _previewHost.Children.Add(card);
        }

        private bool TryRenderImagePreview(string path, string ext)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                byte[] bytes = null;
                int origW = 0;
                int origH = 0;

                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length > 64L * 1024L * 1024L)
                    {
                        return false;
                    }
                    bytes = ReadStreamBytes(fs, (int)fs.Length);
                }

                if (bytes == null || bytes.Length == 0) return false;

                using (MemoryStream msProbe = new MemoryStream(bytes))
                {
                    BitmapDecoder decoder = BitmapDecoder.Create(
                        msProbe,
                        BitmapCreateOptions.IgnoreColorProfile,
                        BitmapCacheOption.None);
                    if (decoder != null && decoder.Frames.Count > 0)
                    {
                        origW = decoder.Frames[0].PixelWidth;
                        origH = decoder.Frames[0].PixelHeight;
                    }
                }

                BitmapImage bmp = new BitmapImage();
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    if (origW <= 0 || origW > 1200)
                    {
                        bmp.DecodePixelWidth = 1200;
                    }
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                }
                if (bmp.CanFreeze) bmp.Freeze();

                string dimPart = (origW > 0 && origH > 0)
                    ? (origW.ToString(CultureInfo.InvariantCulture) + " × " + origH.ToString(CultureInfo.InvariantCulture) + " • ")
                    : "";
                _metaText.Text = dimPart + FormatByteSize(fi.Length) + " • " + ext.TrimStart('.').ToUpperInvariant();
                _metaPill.Visibility = Visibility.Visible;

                Border stage = new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Background = LiquidGlassTheme.IsDarkMode ? _wellBgDark : _wellBgLight,
                    BorderBrush = LiquidGlassTheme.DividerBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(12)
                };
                _textWellBorder = stage;

                Image img = new Image
                {
                    Source = bmp,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                stage.Child = img;

                _previewHost.Children.Add(stage);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private bool TryRenderTextPreview(string path, string ext)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                byte[] buffer = new byte[MaxTextPreviewBytes];
                int readBytes = 0;

                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    while (readBytes < MaxTextPreviewBytes)
                    {
                        int n = fs.Read(buffer, readBytes, MaxTextPreviewBytes - readBytes);
                        if (n <= 0) break;
                        readBytes += n;
                    }
                }

                bool truncated = fi.Length > readBytes;
                string decoded = DecodeTextBytes(buffer, readBytes);
                _loadedTextContent = decoded;

                int lineCount = CountLines(decoded);
                string extLabel = ext.TrimStart('.').ToUpperInvariant();
                _metaText.Text = extLabel + " • " + FormatByteSize(fi.Length) + " • " +
                    lineCount.ToString(CultureInfo.InvariantCulture) + " строк" +
                    (truncated ? " (первые 64 КБ)" : "");
                _metaPill.Visibility = Visibility.Visible;

                Border well = new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Background = LiquidGlassTheme.IsDarkMode ? _wellBgDark : _wellBgLight,
                    BorderBrush = LiquidGlassTheme.DividerBrush,
                    BorderThickness = new Thickness(1)
                };
                _textWellBorder = well;

                Grid wellGrid = new Grid();
                wellGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                wellGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

                // Top toolbar inside text box
                Grid bar = new Grid
                {
                    Margin = new Thickness(12, 8, 12, 6)
                };
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                TextBlock infoLbl = new TextBlock
                {
                    Text = truncated ? "Предпросмотр первых 64 КБ файла" : "Текстовый предпросмотр",
                    FontSize = 11.0,
                    Foreground = LiquidGlassTheme.MutedTextBrush,
                    VerticalAlignment = VerticalAlignment.Center
                };
                _dynamicMutedTexts.Add(infoLbl);
                Grid.SetColumn(infoLbl, 0);
                bar.Children.Add(infoLbl);

                TextBlock copyBtnLbl = null;
                Border copyTextBtn = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                    BorderBrush = LiquidGlassTheme.DividerBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(9, 4, 9, 4),
                    Cursor = Cursors.Hand
                };
                StackPanel copySp = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    VerticalAlignment = VerticalAlignment.Center
                };
                UIElement noteIco = LiquidGlassTheme.CreateSfIcon("note", 11.5, LiquidGlassTheme.PrimaryTextBrush);
                FrameworkElement noteFe = noteIco as FrameworkElement;
                if (noteFe != null) noteFe.Margin = new Thickness(0, 0, 5, 0);
                copySp.Children.Add(noteIco);

                copyBtnLbl = new TextBlock
                {
                    Text = "Копировать текст",
                    FontSize = 11.0,
                    FontWeight = FontWeights.Medium,
                    Foreground = LiquidGlassTheme.PrimaryTextBrush,
                    VerticalAlignment = VerticalAlignment.Center
                };
                _dynamicPrimaryTexts.Add(copyBtnLbl);
                copySp.Children.Add(copyBtnLbl);
                copyTextBtn.Child = copySp;

                copyTextBtn.MouseEnter += delegate
                {
                    copyTextBtn.Background = LiquidGlassTheme.IsDarkMode ? _buttonHoverDark : _buttonHoverLight;
                };
                copyTextBtn.MouseLeave += delegate
                {
                    copyTextBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                };
                copyTextBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    CopyTextSafe(_loadedTextContent);
                    copyBtnLbl.Text = "Скопировано";
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.ShowOsd("note", "Текст скопирован", -1.0);
                    }
                    if (_copyFeedbackTimer != null) _copyFeedbackTimer.Stop();
                    _copyFeedbackTimer = new DispatcherTimer();
                    _copyFeedbackTimer.Interval = TimeSpan.FromMilliseconds(1500);
                    _copyFeedbackTimer.Tick += delegate
                    {
                        if (_copyFeedbackTimer != null) _copyFeedbackTimer.Stop();
                        copyBtnLbl.Text = "Копировать текст";
                    };
                    _copyFeedbackTimer.Start();
                };
                Grid.SetColumn(copyTextBtn, 1);
                bar.Children.Add(copyTextBtn);

                Grid.SetRow(bar, 0);
                wellGrid.Children.Add(bar);

                _textPreviewBox = new TextBox
                {
                    Text = decoded,
                    IsReadOnly = true,
                    AcceptsReturn = true,
                    FontFamily = _monoFont,
                    FontSize = 12.2,
                    Foreground = LiquidGlassTheme.PrimaryTextBrush,
                    CaretBrush = LiquidGlassTheme.AccentBlueBrush,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(12, 2, 12, 10),
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    TextWrapping = TextWrapping.NoWrap
                };
                Grid.SetRow(_textPreviewBox, 1);
                wellGrid.Children.Add(_textPreviewBox);

                well.Child = wellGrid;
                _previewHost.Children.Add(well);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private bool TryRenderMediaPreview(string path, string ext, bool isAudio)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                _metaText.Text = (isAudio ? "Аудио" : "Видео") + " • " + ext.TrimStart('.').ToUpperInvariant() + " • " + FormatByteSize(fi.Length);
                _metaPill.Visibility = Visibility.Visible;

                Border stage = new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Background = LiquidGlassTheme.IsDarkMode ? _mediaStageBgDark : _mediaStageBgLight,
                    BorderBrush = LiquidGlassTheme.DividerBrush,
                    BorderThickness = new Thickness(1)
                };

                Grid mediaGrid = new Grid();
                mediaGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                mediaGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                MediaElement me = new MediaElement
                {
                    LoadedBehavior = MediaState.Manual,
                    UnloadedBehavior = MediaState.Manual,
                    Stretch = Stretch.Uniform,
                    Volume = 0.85
                };
                _activeMediaElement = me;

                if (isAudio)
                {
                    me.Width = 1;
                    me.Height = 1;
                    me.Visibility = Visibility.Hidden;
                    mediaGrid.Children.Add(me);

                    StackPanel audioVisual = new StackPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(20)
                    };
                    Border artTile = new Border
                    {
                        Width = 110,
                        Height = 110,
                        CornerRadius = new CornerRadius(24),
                        Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                        BorderBrush = LiquidGlassTheme.DividerBrush,
                        BorderThickness = new Thickness(1),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Effect = _iconShadow,
                        Child = LiquidGlassTheme.CreateSfIcon("music", 52.0, LiquidGlassTheme.AccentBlueBrush)
                    };
                    audioVisual.Children.Add(artTile);

                    TextBlock trackName = new TextBlock
                    {
                        Text = IOPath.GetFileNameWithoutExtension(path),
                        FontSize = 15.0,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxWidth = 480,
                        Margin = new Thickness(0, 14, 0, 0)
                    };
                    audioVisual.Children.Add(trackName);

                    Grid.SetRow(audioVisual, 0);
                    mediaGrid.Children.Add(audioVisual);
                }
                else
                {
                    Border videoClip = new Border
                    {
                        CornerRadius = new CornerRadius(12, 12, 0, 0),
                        Margin = new Thickness(6, 6, 6, 0),
                        ClipToBounds = true,
                        Child = me
                    };
                    Grid.SetRow(videoClip, 0);
                    mediaGrid.Children.Add(videoClip);
                }

                // Controls strip
                Border controlBar = new Border
                {
                    Padding = new Thickness(14, 10, 14, 12),
                    Background = FreezeBrush(new SolidColorBrush(Color.FromArgb(90, 0, 0, 0))),
                    CornerRadius = new CornerRadius(0, 0, 13, 13)
                };
                Grid ctrlGrid = new Grid();
                ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                ctrlGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                _mediaPlayBtn = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Background = LiquidGlassTheme.CreateAccentGradientBrush(),
                    Padding = new Thickness(12, 6, 14, 6),
                    Cursor = Cursors.Hand
                };
                UpdateMediaButtonVisual(true);
                _mediaPlayBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    ToggleMediaPlayPause();
                };
                Grid.SetColumn(_mediaPlayBtn, 0);
                ctrlGrid.Children.Add(_mediaPlayBtn);

                _mediaStatusText = new TextBlock
                {
                    Text = "Воспроизведение...",
                    FontSize = 12.0,
                    Foreground = FreezeBrush(new SolidColorBrush(Color.FromArgb(220, 240, 244, 255))),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right
                };
                Grid.SetColumn(_mediaStatusText, 1);
                ctrlGrid.Children.Add(_mediaStatusText);

                controlBar.Child = ctrlGrid;
                Grid.SetRow(controlBar, 1);
                mediaGrid.Children.Add(controlBar);

                stage.Child = mediaGrid;
                _previewHost.Children.Add(stage);

                me.MediaEnded += delegate
                {
                    _mediaIsPlaying = false;
                    try
                    {
                        me.Stop();
                        me.Position = TimeSpan.Zero;
                    }
                    catch { }
                    UpdateMediaButtonVisual(false);
                    if (_mediaStatusText != null) _mediaStatusText.Text = "Завершено";
                };
                me.MediaFailed += delegate
                {
                    _mediaIsPlaying = false;
                    UpdateMediaButtonVisual(false);
                    if (_mediaStatusText != null) _mediaStatusText.Text = "Формат не поддерживается кодеками Windows";
                };

                me.Source = new Uri(path, UriKind.Absolute);
                me.Play();
                _mediaIsPlaying = true;
                UpdateMediaButtonVisual(true);

                _mediaTimer = new DispatcherTimer();
                _mediaTimer.Interval = TimeSpan.FromMilliseconds(250);
                _mediaTimer.Tick += delegate
                {
                    UpdateMediaStatusClock();
                };
                _mediaTimer.Start();

                return true;
            }
            catch
            {
                StopAndClearMedia();
                return false;
            }
        }

        private void ToggleMediaPlayPause()
        {
            if (_activeMediaElement == null) return;
            try
            {
                if (_mediaIsPlaying)
                {
                    _activeMediaElement.Pause();
                    _mediaIsPlaying = false;
                }
                else
                {
                    _activeMediaElement.Play();
                    _mediaIsPlaying = true;
                }
                UpdateMediaButtonVisual(_mediaIsPlaying);
                UpdateMediaStatusClock();
            }
            catch { }
        }

        private void UpdateMediaButtonVisual(bool isPlaying)
        {
            if (_mediaPlayBtn == null) return;
            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement ico = LiquidGlassTheme.CreateSfIcon(isPlaying ? "pause" : "play", 13.0, Brushes.White);
            FrameworkElement icoFe = ico as FrameworkElement;
            if (icoFe != null) icoFe.Margin = new Thickness(0, 0, 6, 0);
            sp.Children.Add(ico);

            sp.Children.Add(new TextBlock
            {
                Text = isPlaying ? "Пауза" : "Воспроизвести",
                FontSize = 12.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            });
            _mediaPlayBtn.Child = sp;
        }

        private void UpdateMediaStatusClock()
        {
            if (_activeMediaElement == null || _mediaStatusText == null) return;
            try
            {
                TimeSpan pos = _activeMediaElement.Position;
                string posStr = FormatDuration(pos);
                if (_activeMediaElement.NaturalDuration.HasTimeSpan)
                {
                    string durStr = FormatDuration(_activeMediaElement.NaturalDuration.TimeSpan);
                    _mediaStatusText.Text = posStr + " / " + durStr;
                }
                else if (_mediaIsPlaying)
                {
                    _mediaStatusText.Text = posStr;
                }
            }
            catch { }
        }

        private static string FormatDuration(TimeSpan ts)
        {
            if (ts.TotalHours >= 1.0)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}:{1:D2}:{2:D2}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
            }
            return string.Format(CultureInfo.InvariantCulture, "{0:D2}:{1:D2}", ts.Minutes, ts.Seconds);
        }

        private void RenderFolderOrInfoCard(string path, bool isFolder)
        {
            string ext = isFolder ? "" : (IOPath.GetExtension(path) ?? "").ToLowerInvariant();
            bool isShortcut = !isFolder && string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase);

            string lnkTarget = "";
            string lnkArgs = "";
            string lnkIconPath = "";
            int lnkIconIdx = 0;
            string lnkDesc = "";
            if (isShortcut)
            {
                ResolveShortcut(path, out lnkTarget, out lnkArgs, out lnkIconPath, out lnkIconIdx, out lnkDesc);
            }

            string folderCountStr = "";
            long fileSizeBytes = 0;
            DateTime created = DateTime.MinValue;
            DateTime modified = DateTime.MinValue;

            if (isFolder)
            {
                try
                {
                    DirectoryInfo di = new DirectoryInfo(path);
                    created = di.CreationTime;
                    modified = di.LastWriteTime;
                }
                catch { }
                folderCountStr = CountFolderItemsCapped(path, FolderCountCap);
                _metaText.Text = "Папка • " + folderCountStr;
                _metaPill.Visibility = Visibility.Visible;
            }
            else
            {
                try
                {
                    FileInfo fi = new FileInfo(path);
                    fileSizeBytes = fi.Length;
                    created = fi.CreationTime;
                    modified = fi.LastWriteTime;
                }
                catch { }

                string kindLabel = GetFriendlyKindLabel(ext, isShortcut);
                _metaText.Text = kindLabel + " • " + FormatByteSize(fileSizeBytes);
                _metaPill.Visibility = Visibility.Visible;
            }

            Border card = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(24, 20, 24, 20)
            };
            _infoCardBorder = card;

            StackPanel root = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };

            // Large sharp icon
            ImageSource heroIcon = ResolvePreviewIcon(path, isFolder, isShortcut, lnkTarget, lnkIconPath, lnkIconIdx);
            if (heroIcon != null)
            {
                Image img = new Image
                {
                    Source = heroIcon,
                    Width = 96,
                    Height = 96,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Effect = _iconShadow,
                    Margin = new Thickness(0, 2, 0, 12)
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                root.Children.Add(img);
            }
            else
            {
                Border fallbackTile = new Border
                {
                    Width = 88,
                    Height = 88,
                    CornerRadius = new CornerRadius(22),
                    Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                    BorderBrush = LiquidGlassTheme.DividerBrush,
                    BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 12),
                    Child = LiquidGlassTheme.CreateSfIcon(isFolder ? "folder" : "apps", 42.0, LiquidGlassTheme.PrimaryTextBrush)
                };
                root.Children.Add(fallbackTile);
            }

            TextBlock titleLbl = new TextBlock
            {
                Text = _titleText.Text,
                FontSize = 17.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 540
            };
            _dynamicPrimaryTexts.Add(titleLbl);
            root.Children.Add(titleLbl);

            TextBlock typeSub = new TextBlock
            {
                Text = isFolder ? "Папка Windows" : GetFriendlyKindLabel(ext, isShortcut),
                FontSize = 12.0,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 16)
            };
            _dynamicSecondaryTexts.Add(typeSub);
            root.Children.Add(typeSub);

            // Key-value metadata table
            Border infoTableBorder = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = LiquidGlassTheme.IsDarkMode ? _wellBgDark : _wellBgLight,
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 10, 16, 10),
                MaxWidth = 560,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            _textWellBorder = infoTableBorder;

            StackPanel rows = new StackPanel();
            if (isShortcut && !string.IsNullOrEmpty(lnkTarget))
            {
                string fullTarget = string.IsNullOrEmpty(lnkArgs) ? lnkTarget : (lnkTarget + " " + lnkArgs);
                rows.Children.Add(CreateMetadataRow("Цель ярлыка", fullTarget));
            }
            if (isShortcut && !string.IsNullOrEmpty(lnkDesc))
            {
                rows.Children.Add(CreateMetadataRow("Описание", lnkDesc));
            }
            if (isFolder)
            {
                rows.Children.Add(CreateMetadataRow("Элементы", folderCountStr));
            }
            else
            {
                rows.Children.Add(CreateMetadataRow("Размер", FormatByteSize(fileSizeBytes) + " (" + fileSizeBytes.ToString("N0", CultureInfo.CurrentCulture) + " Б)"));
            }
            if (created != DateTime.MinValue)
            {
                rows.Children.Add(CreateMetadataRow("Создан", created.ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.CurrentCulture)));
            }
            if (modified != DateTime.MinValue)
            {
                rows.Children.Add(CreateMetadataRow("Изменён", modified.ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.CurrentCulture)));
            }
            rows.Children.Add(CreateMetadataRow("Путь", path));

            infoTableBorder.Child = rows;
            root.Children.Add(infoTableBorder);

            card.Child = root;
            _previewHost.Children.Add(card);
        }

        private Grid CreateMetadataRow(string key, string value)
        {
            Grid row = new Grid
            {
                Margin = new Thickness(0, 3, 0, 3)
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock kText = new TextBlock
            {
                Text = key,
                FontSize = 11.5,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            _dynamicMutedTexts.Add(kText);
            Grid.SetColumn(kText, 0);
            row.Children.Add(kText);

            TextBlock vText = new TextBlock
            {
                Text = value ?? "",
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = value
            };
            _dynamicPrimaryTexts.Add(vText);
            Grid.SetColumn(vText, 1);
            row.Children.Add(vText);

            return row;
        }

        private static ImageSource ResolvePreviewIcon(
            string path,
            bool isFolder,
            bool isShortcut,
            string lnkTarget,
            string lnkIconPath,
            int lnkIconIdx)
        {
            if (ShellController.Instance != null)
            {
                if (isShortcut && !string.IsNullOrEmpty(lnkIconPath) && File.Exists(lnkIconPath))
                {
                    ImageSource sIcon = ShellController.Instance.ExtractHighResIcon(lnkIconPath, lnkIconIdx);
                    if (sIcon != null) return sIcon;
                }
                if (isShortcut && !string.IsNullOrEmpty(lnkTarget) && File.Exists(lnkTarget))
                {
                    ImageSource tIcon = ShellController.Instance.ExtractHighResIcon(lnkTarget, 0);
                    if (tIcon != null) return tIcon;
                }
                if (!isFolder && File.Exists(path))
                {
                    ImageSource fIcon = ShellController.Instance.ExtractHighResIcon(path, 0);
                    if (fIcon != null) return fIcon;
                }
            }

            ImageSource shellJumbo = ExtractShellJumboIcon(path);
            if (shellJumbo != null) return shellJumbo;

            if (ShellController.Instance != null)
            {
                return ShellController.Instance.GetIcon("finder.png");
            }
            return null;
        }

        private static ImageSource ExtractShellJumboIcon(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            NativeMethods.IImageList imgList = null;
            IntPtr hIcon = IntPtr.Zero;
            try
            {
                NativeMethods.SHFILEINFO shfi = new NativeMethods.SHFILEINFO();
                IntPtr res = NativeMethods.SHGetFileInfo(
                    path,
                    0,
                    ref shfi,
                    (uint)Marshal.SizeOf(typeof(NativeMethods.SHFILEINFO)),
                    NativeMethods.SHGFI_SYSICONINDEX);
                if (shfi.hIcon != IntPtr.Zero)
                {
                    try { NativeMethods.DestroyIcon(shfi.hIcon); } catch { }
                    shfi.hIcon = IntPtr.Zero;
                }

                if (res != IntPtr.Zero && shfi.iIcon >= 0)
                {
                    int[] sizes = new int[] { NativeMethods.SHIL_JUMBO, NativeMethods.SHIL_EXTRALARGE };
                    for (int i = 0; i < sizes.Length; i++)
                    {
                        Guid iid = NativeMethods.IID_IImageList;
                        if (NativeMethods.SHGetImageList(sizes[i], ref iid, out imgList) == 0 && imgList != null)
                        {
                            if (imgList.GetIcon(shfi.iIcon, NativeMethods.ILD_TRANSPARENT, out hIcon) == 0 && hIcon != IntPtr.Zero)
                            {
                                BitmapSource bmp = Imaging.CreateBitmapSourceFromHIcon(
                                    hIcon,
                                    Int32Rect.Empty,
                                    BitmapSizeOptions.FromEmptyOptions());
                                if (bmp != null)
                                {
                                    if (bmp.CanFreeze) bmp.Freeze();
                                    return bmp;
                                }
                            }
                        }
                        if (hIcon != IntPtr.Zero)
                        {
                            try { NativeMethods.DestroyIcon(hIcon); } catch { }
                            hIcon = IntPtr.Zero;
                        }
                        if (imgList != null)
                        {
                            try { Marshal.ReleaseComObject(imgList); } catch { }
                            imgList = null;
                        }
                    }
                }

                NativeMethods.SHFILEINFO shfiIcon = new NativeMethods.SHFILEINFO();
                IntPtr iconRes = NativeMethods.SHGetFileInfo(
                    path,
                    0,
                    ref shfiIcon,
                    (uint)Marshal.SizeOf(typeof(NativeMethods.SHFILEINFO)),
                    NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON);
                if (iconRes != IntPtr.Zero && shfiIcon.hIcon != IntPtr.Zero)
                {
                    try
                    {
                        BitmapSource bmp = Imaging.CreateBitmapSourceFromHIcon(
                            shfiIcon.hIcon,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                        if (bmp != null)
                        {
                            if (bmp.CanFreeze) bmp.Freeze();
                            return bmp;
                        }
                    }
                    finally
                    {
                        try { NativeMethods.DestroyIcon(shfiIcon.hIcon); } catch { }
                    }
                }
            }
            catch { }
            finally
            {
                if (hIcon != IntPtr.Zero)
                {
                    try { NativeMethods.DestroyIcon(hIcon); } catch { }
                }
                if (imgList != null)
                {
                    try { Marshal.ReleaseComObject(imgList); } catch { }
                }
            }
            return null;
        }

        private static void ResolveShortcut(
            string lnkPath,
            out string target,
            out string args,
            out string iconPath,
            out int iconIndex,
            out string description)
        {
            target = "";
            args = "";
            iconPath = "";
            iconIndex = 0;
            description = "";
            NativeMethods.ShellLink link = null;
            try
            {
                link = new NativeMethods.ShellLink();
                ((IPersistFile)link).Load(lnkPath, 0);
                NativeMethods.IShellLinkW sl = (NativeMethods.IShellLinkW)link;

                StringBuilder sbPath = new StringBuilder(512);
                sl.GetPath(sbPath, sbPath.Capacity, IntPtr.Zero, 0);
                target = sbPath.ToString();

                StringBuilder sbArgs = new StringBuilder(512);
                sl.GetArguments(sbArgs, sbArgs.Capacity);
                args = sbArgs.ToString();

                StringBuilder sbIcon = new StringBuilder(512);
                sl.GetIconLocation(sbIcon, sbIcon.Capacity, out iconIndex);
                iconPath = sbIcon.ToString();

                StringBuilder sbDesc = new StringBuilder(512);
                sl.GetDescription(sbDesc, sbDesc.Capacity);
                description = sbDesc.ToString();
            }
            catch { }
            finally
            {
                if (link != null)
                {
                    try { Marshal.FinalReleaseComObject(link); } catch { }
                }
            }
        }

        private static string CountFolderItemsCapped(string folderPath, int cap)
        {
            int count = 0;
            bool capped = false;
            try
            {
                IEnumerable<string> entries = Directory.EnumerateFileSystemEntries(folderPath);
                foreach (string entry in entries)
                {
                    string name = IOPath.GetFileName(entry);
                    if (string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    count++;
                    if (count > cap)
                    {
                        capped = true;
                        break;
                    }
                }
            }
            catch
            {
                return "Нет доступа";
            }

            if (capped)
            {
                return "Более " + cap.ToString(CultureInfo.InvariantCulture) + " объектов";
            }
            if (count == 0) return "Пустая папка";
            return FormatRussianCount(count, "объект", "объекта", "объектов");
        }

        private static string FormatRussianCount(int n, string one, string few, string many)
        {
            int mod100 = n % 100;
            int mod10 = n % 10;
            string noun;
            if (mod100 >= 11 && mod100 <= 14) noun = many;
            else if (mod10 == 1) noun = one;
            else if (mod10 >= 2 && mod10 <= 4) noun = few;
            else noun = many;
            return n.ToString(CultureInfo.InvariantCulture) + " " + noun;
        }

        private static string GetFriendlyKindLabel(string ext, bool isShortcut)
        {
            if (isShortcut) return "Ярлык (.lnk)";
            if (string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".msi", StringComparison.OrdinalIgnoreCase))
            {
                return "Приложение Windows (" + ext.ToUpperInvariant() + ")";
            }
            if (_archiveExtensions.Contains(ext))
            {
                return "Архив (" + ext.TrimStart('.').ToUpperInvariant() + ")";
            }
            if (string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase))
            {
                return "Документ PDF";
            }
            if (string.IsNullOrEmpty(ext)) return "Файл";
            return "Файл " + ext.TrimStart('.').ToUpperInvariant();
        }

        private static string FormatByteSize(long bytes)
        {
            if (bytes < 1024L) return bytes.ToString(CultureInfo.InvariantCulture) + " Б";
            double kb = bytes / 1024.0;
            if (kb < 1024.0) return kb.ToString("0.#", CultureInfo.InvariantCulture) + " КБ";
            double mb = kb / 1024.0;
            if (mb < 1024.0) return mb.ToString("0.##", CultureInfo.InvariantCulture) + " МБ";
            double gb = mb / 1024.0;
            return gb.ToString("0.##", CultureInfo.InvariantCulture) + " ГБ";
        }

        private static byte[] ReadStreamBytes(Stream s, int lengthHint)
        {
            if (lengthHint > 0)
            {
                byte[] buf = new byte[lengthHint];
                int offset = 0;
                while (offset < lengthHint)
                {
                    int r = s.Read(buf, offset, lengthHint - offset);
                    if (r <= 0) break;
                    offset += r;
                }
                if (offset == lengthHint) return buf;
                byte[] trimmed = new byte[offset];
                Buffer.BlockCopy(buf, 0, trimmed, 0, offset);
                return trimmed;
            }
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] chunk = new byte[8192];
                int r;
                while ((r = s.Read(chunk, 0, chunk.Length)) > 0)
                {
                    ms.Write(chunk, 0, r);
                }
                return ms.ToArray();
            }
        }

        private static string DecodeTextBytes(byte[] data, int length)
        {
            if (data == null || length <= 0) return "";
            if (length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
            {
                return Encoding.UTF8.GetString(data, 3, length - 3);
            }
            if (length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
            {
                return Encoding.Unicode.GetString(data, 2, length - 2);
            }
            if (length >= 2 && data[0] == 0xFE && data[1] == 0xFF)
            {
                return Encoding.BigEndianUnicode.GetString(data, 2, length - 2);
            }
            try
            {
                UTF8Encoding strictUtf8 = new UTF8Encoding(false, true);
                return strictUtf8.GetString(data, 0, length);
            }
            catch
            {
                return Encoding.Default.GetString(data, 0, length);
            }
        }

        private static int CountLines(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int lines = 1;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\n') lines++;
            }
            return lines;
        }

        private static void CopyTextSafe(string text)
        {
            if (text == null) return;
            try
            {
                Clipboard.SetText(text);
            }
            catch
            {
                try { Clipboard.SetDataObject(text, false); } catch { }
            }
        }

        public static string TryGetSelectedFileInExplorer(IntPtr explorerHwnd)
        {
            if (explorerHwnd == IntPtr.Zero) return "";
            long targetHwnd = explorerHwnd.ToInt64();
            long rootHwnd = 0L;
            try
            {
                IntPtr rootPtr = NativeMethods.GetAncestor(explorerHwnd, NativeMethods.GA_ROOT);
                if (rootPtr != IntPtr.Zero) rootHwnd = rootPtr.ToInt64();
            }
            catch { }

            object shellWindows = null;
            try
            {
                Type swType = Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"));
                if (swType == null) return "";
                shellWindows = Activator.CreateInstance(swType);
                if (shellWindows == null) return "";

                object countObj = swType.InvokeMember(
                    "Count", BindingFlags.GetProperty, null, shellWindows, null);
                int count = countObj != null ? Convert.ToInt32(countObj, CultureInfo.InvariantCulture) : 0;

                for (int i = 0; i < count; i++)
                {
                    object win = null;
                    object doc = null;
                    object selectedItems = null;
                    object item0 = null;
                    try
                    {
                        win = swType.InvokeMember(
                            "Item",
                            BindingFlags.InvokeMethod | BindingFlags.GetProperty,
                            null,
                            shellWindows,
                            new object[] { i });
                        if (win == null) continue;

                        object hwndObj = win.GetType().InvokeMember(
                            "HWND", BindingFlags.GetProperty, null, win, null);
                        long winHwnd = hwndObj != null ? Convert.ToInt64(hwndObj, CultureInfo.InvariantCulture) : 0L;
                        if (winHwnd == 0L) continue;
                        if (winHwnd != targetHwnd && (rootHwnd == 0L || winHwnd != rootHwnd))
                        {
                            continue;
                        }

                        doc = win.GetType().InvokeMember(
                            "Document", BindingFlags.GetProperty, null, win, null);
                        if (doc == null) continue;

                        selectedItems = doc.GetType().InvokeMember(
                            "SelectedItems",
                            BindingFlags.InvokeMethod | BindingFlags.GetProperty,
                            null,
                            doc,
                            null);
                        if (selectedItems == null) continue;

                        object selCountObj = selectedItems.GetType().InvokeMember(
                            "Count", BindingFlags.GetProperty, null, selectedItems, null);
                        int selCount = selCountObj != null ? Convert.ToInt32(selCountObj, CultureInfo.InvariantCulture) : 0;
                        if (selCount <= 0) return "";

                        item0 = selectedItems.GetType().InvokeMember(
                            "Item",
                            BindingFlags.InvokeMethod | BindingFlags.GetProperty,
                            null,
                            selectedItems,
                            new object[] { 0 });
                        if (item0 == null) return "";

                        object pathObj = item0.GetType().InvokeMember(
                            "Path", BindingFlags.GetProperty, null, item0, null);
                        string selectedPath = pathObj as string;
                        return !string.IsNullOrEmpty(selectedPath) ? selectedPath : "";
                    }
                    catch
                    {
                        continue;
                    }
                    finally
                    {
                        SafeReleaseCom(item0);
                        SafeReleaseCom(selectedItems);
                        SafeReleaseCom(doc);
                        SafeReleaseCom(win);
                    }
                }
            }
            catch { }
            finally
            {
                SafeReleaseCom(shellWindows);
            }

            return "";
        }

        private static void SafeReleaseCom(object comObj)
        {
            if (comObj != null)
            {
                try
                {
                    if (Marshal.IsComObject(comObj))
                    {
                        Marshal.ReleaseComObject(comObj);
                    }
                }
                catch { }
            }
        }
    }
}
