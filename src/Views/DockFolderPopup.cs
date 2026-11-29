using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using IOPath = System.IO.Path;

namespace MacOSTahoe
{
    public class DockFolderPopup : Window
    {
        private enum FolderSortMode
        {
            Date,
            Name,
            Type
        }

        private sealed class FolderItemEntry
        {
            public string Name;
            public string FullPath;
            public string Extension;
            public bool IsDirectory;
            public long SizeBytes;
            public DateTime ModifiedUtc;
            public ImageSource Icon;
        }

        private sealed class TileVisual
        {
            public Border Tile;
            public TextBlock NameText;
            public FolderItemEntry Entry;
            public bool IsHovered;
        }

        private const int MaxScanEntries = 600;
        private const int MaxDisplayEntries = 120;
        private const int MaxThumbImages = 48;

        private static readonly Brush _tileHoverDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)));
        private static readonly Brush _tileHoverLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(30, 18, 24, 38)));
        private static readonly Brush _tileSelectedDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(72, 10, 132, 255)));
        private static readonly Brush _tileSelectedLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(52, 10, 132, 255)));
        private static readonly Brush _tileSelectedRim = FreezeBrush(new SolidColorBrush(Color.FromArgb(215, 10, 132, 255)));
        private static readonly Brush _menuDividerDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(44, 255, 255, 255)));
        private static readonly Brush _menuDividerLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(36, 20, 24, 36)));

        private static readonly DropShadowEffect _cardShadow = LiquidGlassTheme.CreateSoftShadow(30.0, 9.0, 0.56);
        private static readonly DropShadowEffect _menuShadow = LiquidGlassTheme.CreateSoftShadow(22.0, 7.0, 0.54);
        private static readonly DropShadowEffect _tileIconShadow = LiquidGlassTheme.CreateSoftShadow(8.0, 2.5, 0.34);

        private static readonly HashSet<string> _imageThumbExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".bmp", ".gif"
        };

        private static readonly Dictionary<string, ImageSource> _extIconCache =
            new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        private readonly List<FolderItemEntry> _entries = new List<FolderItemEntry>();
        private readonly List<TileVisual> _tileVisuals = new List<TileVisual>();

        private Border _card;
        private Grid _cardClipHost;
        private Border _topSheen;
        private ScaleTransform _scaleTransform;
        private TranslateTransform _slideTransform;

        private Border _headerIconHost;
        private TextBlock _titleText;
        private Border _countPill;
        private TextBlock _countText;

        private Border _sortDatePill;
        private TextBlock _sortDateText;
        private Border _sortNamePill;
        private TextBlock _sortNameText;
        private Border _sortTypePill;
        private TextBlock _sortTypeText;

        private Border _topDivider;
        private ScrollViewer _gridScroll;
        private UniformGrid _gridPanel;
        private Border _emptyHost;
        private TextBlock _emptyTitleText;
        private TextBlock _emptySubText;
        private Border _bottomDivider;
        private Border _footerBtn;
        private StackPanel _footerContent;
        private TextBlock _footerText;

        private Popup _itemMenuPopup;
        private FolderSortMode _sortMode = FolderSortMode.Date;
        private string _folderTitle = "Папка";
        private string _folderPath = "";
        private int _selectedIndex = -1;
        private bool _isClosing = false;
        private int _animGeneration = 0;

        public DockFolderPopup()
        {
            Title = "Содержимое папки";
            Width = 468;
            Height = 452;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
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

            Deactivated += delegate
            {
                if (_itemMenuPopup != null && _itemMenuPopup.IsOpen) return;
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
            _scaleTransform = new ScaleTransform(1.0, 1.0);
            _slideTransform = new TranslateTransform(0.0, 0.0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(_scaleTransform);
            tg.Children.Add(_slideTransform);

            _card = new Border
            {
                Margin = new Thickness(14),
                CornerRadius = new CornerRadius(20),
                Background = LiquidGlassTheme.CreateCardGlassBrush(true),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Effect = _cardShadow,
                RenderTransformOrigin = new Point(0.5, 1.0),
                RenderTransform = tg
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
                Height = 40.0,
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
                Margin = new Thickness(14, 12, 14, 10)
            };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleLeft = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _headerIconHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0),
                Child = LiquidGlassTheme.CreateSfIcon("folder", 15.0, LiquidGlassTheme.AccentBlueBrush)
            };
            titleLeft.Children.Add(_headerIconHost);

            _titleText = new TextBlock
            {
                Text = "Папка",
                FontSize = 14.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 148
            };
            titleLeft.Children.Add(_titleText);

            _countPill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _countText = new TextBlock
            {
                Text = "0",
                FontSize = 10.5,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.SecondaryTextBrush
            };
            _countPill.Child = _countText;
            titleLeft.Children.Add(_countPill);

            Grid.SetColumn(titleLeft, 0);
            header.Children.Add(titleLeft);

            StackPanel sortRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _sortDatePill = CreateSortPill("По дате", FolderSortMode.Date, out _sortDateText);
            _sortDatePill.Margin = new Thickness(0, 0, 4, 0);
            sortRow.Children.Add(_sortDatePill);

            _sortNamePill = CreateSortPill("По имени", FolderSortMode.Name, out _sortNameText);
            _sortNamePill.Margin = new Thickness(0, 0, 4, 0);
            sortRow.Children.Add(_sortNamePill);

            _sortTypePill = CreateSortPill("По типу", FolderSortMode.Type, out _sortTypeText);
            sortRow.Children.Add(_sortTypePill);

            Grid.SetColumn(sortRow, 1);
            header.Children.Add(sortRow);

            Grid.SetRow(header, 0);
            layout.Children.Add(header);

            _topDivider = new Border
            {
                Height = 1,
                Background = LiquidGlassTheme.DividerBrush
            };
            Grid.SetRow(_topDivider, 1);
            layout.Children.Add(_topDivider);

            // Body: 4-column grid + empty state
            Grid bodyHost = new Grid();
            _gridScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(10, 8, 10, 8)
            };
            _gridPanel = new UniformGrid
            {
                Columns = 4,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Top
            };
            _gridScroll.Content = _gridPanel;
            bodyHost.Children.Add(_gridScroll);

            _emptyHost = new Border
            {
                Visibility = Visibility.Collapsed,
                Padding = new Thickness(20)
            };
            StackPanel emptySp = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            emptySp.Children.Add(new Border
            {
                Width = 52,
                Height = 52,
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10),
                Child = LiquidGlassTheme.CreateSfIcon("folder", 26.0, LiquidGlassTheme.MutedTextBrush)
            });
            _emptyTitleText = new TextBlock
            {
                Text = "Папка пуста",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            emptySp.Children.Add(_emptyTitleText);

            _emptySubText = new TextBlock
            {
                Text = "Нет доступных файлов или подпапок",
                FontSize = 11.5,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            };
            emptySp.Children.Add(_emptySubText);
            _emptyHost.Child = emptySp;
            bodyHost.Children.Add(_emptyHost);

            Grid.SetRow(bodyHost, 2);
            layout.Children.Add(bodyHost);

            _bottomDivider = new Border
            {
                Height = 1,
                Background = LiquidGlassTheme.DividerBrush
            };
            Grid.SetRow(_bottomDivider, 3);
            layout.Children.Add(_bottomDivider);

            // Footer bar
            _footerBtn = new Border
            {
                Margin = new Thickness(12, 8, 12, 10),
                CornerRadius = new CornerRadius(10),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 7, 12, 7),
                Cursor = Cursors.Hand
            };
            _footerContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement footIcon = LiquidGlassTheme.CreateSfIcon("folder", 13.0, LiquidGlassTheme.AccentBlueBrush);
            FrameworkElement footFe = footIcon as FrameworkElement;
            if (footFe != null) footFe.Margin = new Thickness(0, 0, 7, 0);
            _footerContent.Children.Add(footIcon);

            _footerText = new TextBlock
            {
                Text = "Открыть в Проводнике ↗",
                FontSize = 12.0,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            _footerContent.Children.Add(_footerText);
            _footerBtn.Child = _footerContent;

            _footerBtn.MouseEnter += delegate
            {
                _footerBtn.Background = LiquidGlassTheme.CreateHoverPillBrush();
            };
            _footerBtn.MouseLeave += delegate
            {
                _footerBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            };
            _footerBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (!string.IsNullOrEmpty(_folderPath))
                {
                    string dir = _folderPath;
                    HideAnimated();
                    ShellController.RunProcess("explorer.exe", "\"" + dir + "\"");
                }
            };

            Grid.SetRow(_footerBtn, 4);
            layout.Children.Add(_footerBtn);

            _cardClipHost.Children.Add(layout);
            _card.Child = _cardClipHost;
            Content = _card;
        }

        private Border CreateSortPill(string label, FolderSortMode mode, out TextBlock textBlock)
        {
            Border pill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                Padding = new Thickness(8, 3, 8, 3),
                Cursor = Cursors.Hand
            };
            textBlock = new TextBlock
            {
                Text = label,
                FontSize = 10.5,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            pill.Child = textBlock;

            FolderSortMode capMode = mode;
            pill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (_sortMode != capMode)
                {
                    _sortMode = capMode;
                    RefreshGridContent();
                    UpdateSortPillsTheme();
                }
            };
            return pill;
        }

        public void ShowForFolder(string title, string folderPath, Rect anchorScreenRect)
        {
            CloseItemMenu();
            _animGeneration++;
            _isClosing = false;

            _folderTitle = string.IsNullOrEmpty(title) ? "Папка" : title.Trim();
            _folderPath = string.IsNullOrEmpty(folderPath) ? "" : folderPath.Trim();

            if (_titleText != null) _titleText.Text = _folderTitle;
            if (_footerText != null) _footerText.Text = "Открыть «" + _folderTitle + "» в Проводнике ↗";

            RefreshGridContent();
            UpdateDesiredHeight();
            PositionAboveAnchor(anchorScreenRect);
            ApplyThemeVisuals();

            _card.BeginAnimation(UIElement.OpacityProperty, null);
            _card.Opacity = 0.0;
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _slideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            _slideTransform.Y = 10.0;

            if (!IsVisible)
            {
                Show();
            }
            Activate();
            Focus();

            AnimationHelper.SpringSlideDownIn(_card, _slideTransform, _scaleTransform, 12.0, 220);
        }

        public void HideAnimated()
        {
            CloseItemMenu();
            if (_isClosing || !IsVisible)
            {
                return;
            }
            _isClosing = true;
            int gen = _animGeneration;

            AnimationHelper.ScaleAndFadeOut(_card, _scaleTransform, 0.94, 125, delegate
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
            if (_headerIconHost != null)
            {
                _headerIconHost.Child = LiquidGlassTheme.CreateSfIcon("folder", 15.0, LiquidGlassTheme.AccentBlueBrush);
            }
            if (_titleText != null) _titleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_countPill != null) _countPill.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            if (_countText != null) _countText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            if (_topDivider != null) _topDivider.Background = LiquidGlassTheme.DividerBrush;
            if (_bottomDivider != null) _bottomDivider.Background = LiquidGlassTheme.DividerBrush;
            if (_emptyTitleText != null) _emptyTitleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_emptySubText != null) _emptySubText.Foreground = LiquidGlassTheme.MutedTextBrush;

            if (_footerBtn != null)
            {
                _footerBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _footerBtn.BorderBrush = LiquidGlassTheme.DividerBrush;
            }
            if (_footerText != null) _footerText.Foreground = LiquidGlassTheme.PrimaryTextBrush;

            UpdateSortPillsTheme();
            UpdateTileSelectionVisuals(false);
        }

        private void UpdateSortPillsTheme()
        {
            UpdateSingleSortPill(_sortDatePill, _sortDateText, _sortMode == FolderSortMode.Date);
            UpdateSingleSortPill(_sortNamePill, _sortNameText, _sortMode == FolderSortMode.Name);
            UpdateSingleSortPill(_sortTypePill, _sortTypeText, _sortMode == FolderSortMode.Type);
        }

        private static void UpdateSingleSortPill(Border pill, TextBlock tb, bool active)
        {
            if (pill == null || tb == null) return;
            pill.Background = active ? LiquidGlassTheme.CreateAccentGradientBrush() : LiquidGlassTheme.CreateGlassTileBrush(false);
            tb.Foreground = active ? Brushes.White : LiquidGlassTheme.SecondaryTextBrush;
            tb.FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium;
        }

        private void UpdateDesiredHeight()
        {
            double screenH = SystemParameters.PrimaryScreenHeight;
            int rows;
            if (_entries.Count == 0)
            {
                rows = 1;
            }
            else
            {
                rows = (int)Math.Ceiling(_entries.Count / 4.0);
                if (rows < 1) rows = 1;
                if (rows > 3) rows = 3;
            }

            double targetH = 148.0 + rows * 102.0;
            double maxAllowed = Math.Max(260.0, Math.Min(476.0, screenH - 120.0));
            Height = Math.Max(250.0, Math.Min(maxAllowed, targetH));
        }

        private void PositionAboveAnchor(Rect anchorScreenRect)
        {
            double screenW = SystemParameters.PrimaryScreenWidth;
            double screenH = SystemParameters.PrimaryScreenHeight;
            double margin = 12.0;

            double dpiScale = NativeMethods.GetDpiScale(this);
            if (double.IsNaN(dpiScale) || double.IsInfinity(dpiScale) || dpiScale <= 0.1)
            {
                dpiScale = 1.0;
            }

            Rect anchorDip = anchorScreenRect;
            if (!anchorDip.IsEmpty && (anchorDip.Right > screenW + 4.0 || anchorDip.Bottom > screenH + 4.0))
            {
                anchorDip = new Rect(
                    anchorDip.X / dpiScale,
                    anchorDip.Y / dpiScale,
                    anchorDip.Width / dpiScale,
                    anchorDip.Height / dpiScale);
            }

            double targetLeft;
            double targetTop;
            if (!anchorDip.IsEmpty && anchorDip.Width > 0.0 && anchorDip.Height > 0.0)
            {
                targetLeft = anchorDip.Left + (anchorDip.Width - Width) / 2.0;
                targetTop = anchorDip.Top - Height - 8.0;
            }
            else
            {
                targetLeft = (screenW - Width) / 2.0;
                targetTop = screenH - Height - 96.0;
            }

            if (targetLeft < margin) targetLeft = margin;
            if (targetLeft + Width > screenW - margin) targetLeft = Math.Max(margin, screenW - Width - margin);

            if (targetTop < 38.0) targetTop = 38.0;
            if (targetTop + Height > screenH - margin) targetTop = Math.Max(38.0, screenH - Height - margin);

            Left = targetLeft;
            Top = targetTop;
        }

        private void RefreshGridContent()
        {
            _entries.Clear();
            _tileVisuals.Clear();
            _gridPanel.Children.Clear();
            _selectedIndex = -1;

            LoadFolderEntries();

            if (_countText != null)
            {
                _countText.Text = _entries.Count.ToString(CultureInfo.InvariantCulture);
            }

            if (_entries.Count == 0)
            {
                _gridScroll.Visibility = Visibility.Collapsed;
                _emptyHost.Visibility = Visibility.Visible;
                return;
            }

            _gridScroll.Visibility = Visibility.Visible;
            _emptyHost.Visibility = Visibility.Collapsed;

            int thumbCount = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                FolderItemEntry entry = _entries[i];
                bool allowThumb = (!entry.IsDirectory && thumbCount < MaxThumbImages &&
                    _imageThumbExtensions.Contains(entry.Extension) && entry.SizeBytes <= 20L * 1024L * 1024L);
                if (allowThumb) thumbCount++;
                entry.Icon = ResolveEntryIcon(entry, allowThumb);
                AddGridTile(entry, i);
            }

            UpdateTileSelectionVisuals(false);
        }

        private void LoadFolderEntries()
        {
            if (string.IsNullOrEmpty(_folderPath) || !Directory.Exists(_folderPath))
            {
                return;
            }

            List<FolderItemEntry> scanned = new List<FolderItemEntry>();
            try
            {
                DirectoryInfo di = new DirectoryInfo(_folderPath);
                IEnumerable<FileSystemInfo> fsEntries = di.EnumerateFileSystemInfos();
                int count = 0;
                foreach (FileSystemInfo fsi in fsEntries)
                {
                    if (count >= MaxScanEntries) break;
                    string name = fsi.Name;
                    if (string.IsNullOrEmpty(name)) continue;
                    if (string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;

                    FileAttributes attrs = FileAttributes.Normal;
                    try { attrs = fsi.Attributes; } catch { }
                    if ((attrs & FileAttributes.Hidden) != 0 && (attrs & FileAttributes.System) != 0)
                    {
                        continue;
                    }

                    bool isDir = (attrs & FileAttributes.Directory) != 0;
                    long size = 0;
                    DateTime modUtc = DateTime.MinValue;
                    try { modUtc = fsi.LastWriteTimeUtc; } catch { }
                    if (!isDir)
                    {
                        FileInfo fi = fsi as FileInfo;
                        if (fi != null)
                        {
                            try { size = fi.Length; } catch { }
                        }
                    }

                    scanned.Add(new FolderItemEntry
                    {
                        Name = name,
                        FullPath = fsi.FullName,
                        Extension = isDir ? "" : (IOPath.GetExtension(name) ?? ""),
                        IsDirectory = isDir,
                        SizeBytes = size,
                        ModifiedUtc = modUtc
                    });
                    count++;
                }
            }
            catch { }

            scanned.Sort(CompareEntries);

            int cap = Math.Min(MaxDisplayEntries, scanned.Count);
            for (int i = 0; i < cap; i++)
            {
                _entries.Add(scanned[i]);
            }
        }

        private int CompareEntries(FolderItemEntry a, FolderItemEntry b)
        {
            if (_sortMode == FolderSortMode.Date)
            {
                int dateCmp = b.ModifiedUtc.CompareTo(a.ModifiedUtc);
                if (dateCmp != 0) return dateCmp;
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            }
            if (_sortMode == FolderSortMode.Type)
            {
                if (a.IsDirectory != b.IsDirectory)
                {
                    return a.IsDirectory ? -1 : 1;
                }
                int extCmp = string.Compare(a.Extension, b.Extension, StringComparison.OrdinalIgnoreCase);
                if (extCmp != 0) return extCmp;
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            }

            if (a.IsDirectory != b.IsDirectory)
            {
                return a.IsDirectory ? -1 : 1;
            }
            return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
        }

        private void AddGridTile(FolderItemEntry entry, int index)
        {
            Border tile = new Border
            {
                Height = 96,
                CornerRadius = new CornerRadius(12),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Background = Brushes.Transparent,
                Padding = new Thickness(6, 7, 6, 5),
                Margin = new Thickness(2),
                Cursor = Cursors.Hand,
                ToolTip = entry.Name
            };

            StackPanel sp = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top
            };

            if (entry.Icon != null)
            {
                Border iconFrame = new Border
                {
                    Width = 46,
                    Height = 46,
                    CornerRadius = new CornerRadius(9),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 5),
                    ClipToBounds = true
                };
                Image img = new Image
                {
                    Source = entry.Icon,
                    Width = 44,
                    Height = 44,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Effect = _tileIconShadow
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                iconFrame.Child = img;
                sp.Children.Add(iconFrame);
            }
            else
            {
                Border fallback = new Border
                {
                    Width = 44,
                    Height = 44,
                    CornerRadius = new CornerRadius(10),
                    Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 5),
                    Child = LiquidGlassTheme.CreateSfIcon(entry.IsDirectory ? "folder" : "note", 22.0, LiquidGlassTheme.PrimaryTextBrush)
                };
                sp.Children.Add(fallback);
            }

            TextBlock nameLbl = new TextBlock
            {
                Text = entry.Name,
                FontSize = 11.0,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                LineHeight = 13.5,
                MaxHeight = 28.0,
                Width = 86.0
            };
            sp.Children.Add(nameLbl);

            tile.Child = sp;

            TileVisual tv = new TileVisual
            {
                Tile = tile,
                NameText = nameLbl,
                Entry = entry,
                IsHovered = false
            };
            _tileVisuals.Add(tv);

            int capIdx = index;
            TileVisual capTv = tv;
            FolderItemEntry capEntry = entry;

            tile.MouseEnter += delegate
            {
                capTv.IsHovered = true;
                if (_selectedIndex != capIdx)
                {
                    _selectedIndex = capIdx;
                    UpdateTileSelectionVisuals(false);
                }
            };
            tile.MouseLeave += delegate
            {
                capTv.IsHovered = false;
                if (_selectedIndex != capIdx)
                {
                    capTv.Tile.Background = Brushes.Transparent;
                    capTv.Tile.BorderBrush = Brushes.Transparent;
                }
            };
            tile.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                OpenEntryAndClose(capEntry);
            };
            tile.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _selectedIndex = capIdx;
                UpdateTileSelectionVisuals(false);
                ShowItemContextMenu(capTv.Tile, capEntry);
            };

            _gridPanel.Children.Add(tile);
        }

        private void UpdateTileSelectionVisuals(bool scrollIntoView)
        {
            for (int i = 0; i < _tileVisuals.Count; i++)
            {
                TileVisual tv = _tileVisuals[i];
                bool selected = (i == _selectedIndex);
                if (selected)
                {
                    tv.Tile.Background = LiquidGlassTheme.IsDarkMode ? _tileSelectedDark : _tileSelectedLight;
                    tv.Tile.BorderBrush = _tileSelectedRim;
                    if (scrollIntoView) tv.Tile.BringIntoView();
                }
                else
                {
                    tv.Tile.Background = tv.IsHovered
                        ? (LiquidGlassTheme.IsDarkMode ? _tileHoverDark : _tileHoverLight)
                        : Brushes.Transparent;
                    tv.Tile.BorderBrush = Brushes.Transparent;
                }
                if (tv.NameText != null)
                {
                    tv.NameText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
                }
            }
        }

        private void OpenEntryAndClose(FolderItemEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.FullPath)) return;
            string p = entry.FullPath;
            HideAnimated();
            ShellController.RunProcess(p, "");
        }

        private void OpenQuickLookForItem(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            HideAnimated();
            if (ShellController.Instance != null)
            {
                ShellController.Instance.ShowQuickLook(path);
            }
        }

        private void CloseItemMenu()
        {
            try
            {
                if (_itemMenuPopup != null)
                {
                    _itemMenuPopup.IsOpen = false;
                    _itemMenuPopup = null;
                }
            }
            catch { }
        }

        private void ShowItemContextMenu(FrameworkElement target, FolderItemEntry entry)
        {
            if (entry == null) return;
            CloseItemMenu();

            Popup popup = new Popup
            {
                AllowsTransparency = true,
                PlacementTarget = target,
                Placement = PlacementMode.MousePoint,
                StaysOpen = false,
                PopupAnimation = PopupAnimation.None
            };

            ScaleTransform menuScale = new ScaleTransform(1.0, 1.0);
            Border outer = new Border
            {
                Margin = new Thickness(12),
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassBrush(234, 248),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                MinWidth = 212,
                Opacity = 0.0,
                RenderTransformOrigin = new Point(0.0, 0.0),
                RenderTransform = menuScale,
                Effect = _menuShadow
            };

            Grid host = new Grid();
            Border sheen = new Border
            {
                Height = 22.0,
                VerticalAlignment = VerticalAlignment.Top,
                CornerRadius = new CornerRadius(13, 13, 0, 0),
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            host.Children.Add(sheen);

            StackPanel stack = new StackPanel
            {
                Margin = new Thickness(5)
            };

            stack.Children.Add(CreateMenuItem("play", "Открыть", delegate
            {
                popup.IsOpen = false;
                OpenEntryAndClose(entry);
            }));

            stack.Children.Add(CreateMenuItem("eye", "Быстрый просмотр", delegate
            {
                popup.IsOpen = false;
                OpenQuickLookForItem(entry.FullPath);
            }));

            stack.Children.Add(new Border
            {
                Height = 1,
                Margin = new Thickness(8, 3, 8, 3),
                Background = LiquidGlassTheme.IsDarkMode ? _menuDividerDark : _menuDividerLight
            });

            stack.Children.Add(CreateMenuItem("folder", "Показать в Проводнике", delegate
            {
                popup.IsOpen = false;
                string p = entry.FullPath;
                HideAnimated();
                ShellController.OpenFileLocation(p);
            }));

            stack.Children.Add(CreateMenuItem("note", "Копировать путь", delegate
            {
                popup.IsOpen = false;
                CopyTextSafe(entry.FullPath);
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.ShowOsd("note", "Путь скопирован", -1.0);
                }
            }));

            host.Children.Add(stack);
            outer.Child = host;
            popup.Child = outer;
            _itemMenuPopup = popup;
            popup.IsOpen = true;
            AnimationHelper.SpringPopIn(outer, menuScale, 0.92, 170);
        }

        private static Border CreateMenuItem(string sfIcon, string label, Action onClick)
        {
            Border row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 6, 10, 6),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement ico = LiquidGlassTheme.CreateSfIcon(sfIcon, 13.0, LiquidGlassTheme.PrimaryTextBrush);
            FrameworkElement icoFe = ico as FrameworkElement;
            if (icoFe != null) icoFe.Margin = new Thickness(0, 0, 8, 0);
            sp.Children.Add(ico);

            TextBlock tb = new TextBlock
            {
                Text = label,
                FontSize = 12.0,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            sp.Children.Add(tb);
            row.Child = sp;

            row.MouseEnter += delegate
            {
                row.Background = LiquidGlassTheme.CreateAccentGradientBrush();
                tb.Foreground = Brushes.White;
                if (sp.Children.Count > 0)
                {
                    UIElement wIco = LiquidGlassTheme.CreateSfIcon(sfIcon, 13.0, Brushes.White);
                    FrameworkElement wFe = wIco as FrameworkElement;
                    if (wFe != null) wFe.Margin = new Thickness(0, 0, 8, 0);
                    sp.Children.RemoveAt(0);
                    sp.Children.Insert(0, wIco);
                }
            };
            row.MouseLeave += delegate
            {
                row.Background = Brushes.Transparent;
                tb.Foreground = LiquidGlassTheme.PrimaryTextBrush;
                if (sp.Children.Count > 0)
                {
                    UIElement nIco = LiquidGlassTheme.CreateSfIcon(sfIcon, 13.0, LiquidGlassTheme.PrimaryTextBrush);
                    FrameworkElement nFe = nIco as FrameworkElement;
                    if (nFe != null) nFe.Margin = new Thickness(0, 0, 8, 0);
                    sp.Children.RemoveAt(0);
                    sp.Children.Insert(0, nIco);
                }
            };
            row.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return row;
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (_itemMenuPopup != null && _itemMenuPopup.IsOpen)
                {
                    CloseItemMenu();
                }
                else
                {
                    HideAnimated();
                }
                return;
            }

            if (_entries.Count == 0) return;

            if (e.Key == Key.Space)
            {
                if (_selectedIndex >= 0 && _selectedIndex < _entries.Count)
                {
                    e.Handled = true;
                    OpenQuickLookForItem(_entries[_selectedIndex].FullPath);
                }
                return;
            }

            if (e.Key == Key.Enter)
            {
                if (_selectedIndex >= 0 && _selectedIndex < _entries.Count)
                {
                    e.Handled = true;
                    OpenEntryAndClose(_entries[_selectedIndex]);
                }
                return;
            }

            int next = _selectedIndex;
            if (e.Key == Key.Right)
            {
                next = _selectedIndex < 0 ? 0 : Math.Min(_entries.Count - 1, _selectedIndex + 1);
            }
            else if (e.Key == Key.Left)
            {
                next = _selectedIndex < 0 ? 0 : Math.Max(0, _selectedIndex - 1);
            }
            else if (e.Key == Key.Down)
            {
                next = _selectedIndex < 0 ? 0 : Math.Min(_entries.Count - 1, _selectedIndex + 4);
            }
            else if (e.Key == Key.Up)
            {
                next = _selectedIndex < 0 ? 0 : Math.Max(0, _selectedIndex - 4);
            }
            else
            {
                return;
            }

            e.Handled = true;
            if (next != _selectedIndex)
            {
                _selectedIndex = next;
                UpdateTileSelectionVisuals(true);
            }
        }

        private static ImageSource ResolveEntryIcon(FolderItemEntry entry, bool allowImageThumb)
        {
            if (entry == null) return null;

            if (allowImageThumb)
            {
                ImageSource thumb = TryLoadImageThumbnail(entry.FullPath, 72);
                if (thumb != null) return thumb;
            }

            string ext = entry.Extension ?? "";
            bool perFileIcon = entry.IsDirectory ||
                               string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(ext, ".ico", StringComparison.OrdinalIgnoreCase);

            if (!perFileIcon && !string.IsNullOrEmpty(ext))
            {
                lock (_extIconCache)
                {
                    ImageSource cached;
                    if (_extIconCache.TryGetValue(ext, out cached))
                    {
                        return cached;
                    }
                }
            }
            else if (entry.IsDirectory)
            {
                lock (_extIconCache)
                {
                    ImageSource folderCached;
                    if (_extIconCache.TryGetValue(":folder:", out folderCached))
                    {
                        return folderCached;
                    }
                }
            }

            ImageSource extracted = null;
            if (!entry.IsDirectory && ShellController.Instance != null &&
                (string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(ext, ".ico", StringComparison.OrdinalIgnoreCase)))
            {
                extracted = ShellController.Instance.ExtractHighResIcon(entry.FullPath, 0);
            }

            if (extracted == null)
            {
                extracted = ExtractShellTileIcon(entry.FullPath);
            }

            if (extracted != null)
            {
                if (entry.IsDirectory)
                {
                    lock (_extIconCache)
                    {
                        _extIconCache[":folder:"] = extracted;
                    }
                }
                else if (!perFileIcon && !string.IsNullOrEmpty(ext))
                {
                    lock (_extIconCache)
                    {
                        if (_extIconCache.Count > 128) _extIconCache.Clear();
                        _extIconCache[ext] = extracted;
                    }
                }
                return extracted;
            }

            if (ShellController.Instance != null)
            {
                return ShellController.Instance.GetIcon("finder.png");
            }
            return null;
        }

        private static ImageSource TryLoadImageThumbnail(string path, int decodeWidth)
        {
            try
            {
                byte[] bytes;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    int len = (int)fs.Length;
                    if (len <= 0) return null;
                    bytes = new byte[len];
                    int offset = 0;
                    while (offset < len)
                    {
                        int r = fs.Read(bytes, offset, len - offset);
                        if (r <= 0) break;
                        offset += r;
                    }
                    if (offset != len)
                    {
                        byte[] trimmed = new byte[offset];
                        Buffer.BlockCopy(bytes, 0, trimmed, 0, offset);
                        bytes = trimmed;
                    }
                }

                int origW = 0;
                using (MemoryStream msProbe = new MemoryStream(bytes))
                {
                    BitmapDecoder decoder = BitmapDecoder.Create(
                        msProbe,
                        BitmapCreateOptions.IgnoreColorProfile,
                        BitmapCacheOption.None);
                    if (decoder != null && decoder.Frames.Count > 0)
                    {
                        origW = decoder.Frames[0].PixelWidth;
                    }
                }

                BitmapImage bmp = new BitmapImage();
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    if (origW <= 0 || origW > decodeWidth)
                    {
                        bmp.DecodePixelWidth = decodeWidth;
                    }
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                }
                if (bmp.CanFreeze) bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private static ImageSource ExtractShellTileIcon(string path)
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
                    Guid iid = NativeMethods.IID_IImageList;
                    if (NativeMethods.SHGetImageList(NativeMethods.SHIL_EXTRALARGE, ref iid, out imgList) == 0 && imgList != null)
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
    }
}
