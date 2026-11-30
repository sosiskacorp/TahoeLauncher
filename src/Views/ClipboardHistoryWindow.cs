using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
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
    public class ClipboardHistoryItem
    {
        public string Id;
        public string Kind;
        public string PreviewText;
        public string FullText;
        public List<string> FilePaths;
        public ImageSource ImageThumb;
        public DateTime CapturedAt;
        public bool IsPinned;

        internal byte[] ImagePngBytes;
        internal string ImageFingerprint;
    }

    public class ClipboardHistoryWindow : Window
    {
        private sealed class CardVisual
        {
            public Border Card;
            public Border IconBadge;
            public string IconKey;
            public TextBlock PreviewLabel;
            public TextBlock MetaLabel;
            public Border PinBtn;
            public Border DeleteBtn;
            public ClipboardHistoryItem Item;
            public bool IsHovered;
        }

        private const int WM_CLIPBOARDUPDATE = 0x031D;
        private const int MaxNonPinnedItems = 40;
        private const int MaxThumbDimension = 160;
        private const int MaxTextCaptureChars = 262144;

        private static readonly Brush _searchWellDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(44, 0, 0, 0)));
        private static readonly Brush _searchWellLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(148, 255, 255, 255)));
        private static readonly Brush _cardIdleDark = FreezeBrush(new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)));
        private static readonly Brush _cardIdleLight = FreezeBrush(new SolidColorBrush(Color.FromArgb(135, 255, 255, 255)));
        private static readonly Brush _selectedSubtitleBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(224, 245, 248, 255)));
        private static readonly Brush _selectedSubSurfaceBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(52, 255, 255, 255)));
        private static readonly Brush _pinActiveBgBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(215, 10, 132, 255)));
        private static readonly Brush _dangerHoverBrush = FreezeBrush(new SolidColorBrush(Color.FromArgb(190, 255, 69, 58)));
        private static readonly DropShadowEffect _cardShadow = LiquidGlassTheme.CreateSoftShadow(30.0, 9.0, 0.56);

        private readonly List<ClipboardHistoryItem> _items = new List<ClipboardHistoryItem>();
        private readonly List<ClipboardHistoryItem> _filteredItems = new List<ClipboardHistoryItem>();
        private readonly List<CardVisual> _cardVisuals = new List<CardVisual>();

        private HwndSource _listenerSource;
        private bool _isListening = false;
        private DateTime _ignoreClipboardUntilUtc = DateTime.MinValue;
        private DispatcherTimer _retryTimer;
        private int _retryAttempts = 0;
        private DispatcherTimer _pasteTimer;

        private Border _card;
        private Grid _cardClipHost;
        private Border _topSheen;
        private ScaleTransform _scaleTransform;

        private TextBlock _headerTitleText;
        private Border _countPill;
        private TextBlock _countText;
        private Border _clearAllBtn;
        private StackPanel _clearAllContent;
        private TextBlock _clearAllText;

        private Border _searchBoxBorder;
        private Border _searchIconHost;
        private TextBox _searchBox;
        private TextBlock _searchHint;
        private Border _searchClearBtn;

        private Border _topDivider;
        private ScrollViewer _listScroll;
        private StackPanel _listPanel;
        private Border _bottomDivider;
        private TextBlock _footerHintText;

        private int _selectedIndex = 0;
        private bool _isClosing = false;
        private int _animGeneration = 0;

        public ClipboardHistoryWindow()
        {
            Title = "Буфер обмена";
            Width = 480;
            Height = 560;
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
                StopListening();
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
            _scaleTransform = new ScaleTransform(1.0, 1.0);

            _card = new Border
            {
                Margin = new Thickness(16),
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
                Height = 44.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            _cardClipHost.Children.Add(_topSheen);

            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header bar
            Grid header = new Grid
            {
                Margin = new Thickness(14, 12, 14, 8),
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

            StackPanel titleCluster = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 8, 0)
            };
            _headerTitleText = new TextBlock
            {
                Text = "Буфер обмена",
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleCluster.Children.Add(_headerTitleText);

            _countPill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _countText = new TextBlock
            {
                Text = "0",
                FontSize = 11.0,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.SecondaryTextBrush
            };
            _countPill.Child = _countText;
            titleCluster.Children.Add(_countPill);

            Grid.SetColumn(titleCluster, 1);
            header.Children.Add(titleCluster);

            _clearAllBtn = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 4, 9, 4),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            _clearAllContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement trashIco = LiquidGlassTheme.CreateSfIcon("trash", 11.5, LiquidGlassTheme.SecondaryTextBrush);
            FrameworkElement trashFe = trashIco as FrameworkElement;
            if (trashFe != null) trashFe.Margin = new Thickness(0, 0, 5, 0);
            _clearAllContent.Children.Add(trashIco);

            _clearAllText = new TextBlock
            {
                Text = "Очистить историю",
                FontSize = 11.0,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            _clearAllContent.Children.Add(_clearAllText);
            _clearAllBtn.Child = _clearAllContent;
            _clearAllBtn.MouseEnter += delegate
            {
                _clearAllBtn.Background = LiquidGlassTheme.CreateHoverPillBrush();
            };
            _clearAllBtn.MouseLeave += delegate
            {
                _clearAllBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            };
            _clearAllBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ClearHistory();
            };

            Grid.SetColumn(_clearAllBtn, 2);
            header.Children.Add(_clearAllBtn);

            Grid.SetRow(header, 0);
            layout.Children.Add(header);

            // Search Bar
            _searchBoxBorder = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = LiquidGlassTheme.IsDarkMode ? _searchWellDark : _searchWellLight,
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(14, 2, 14, 10),
                Padding = new Thickness(10, 6, 10, 6)
            };

            Grid searchGrid = new Grid();
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _searchIconHost = new Border
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                Child = LiquidGlassTheme.CreateSfIcon("search", 14.0, LiquidGlassTheme.MutedTextBrush)
            };
            Grid.SetColumn(_searchIconHost, 0);
            searchGrid.Children.Add(_searchIconHost);

            _searchHint = new TextBlock
            {
                Text = "Поиск в буфере обмена...",
                FontSize = 13.0,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            Grid.SetColumn(_searchHint, 1);
            searchGrid.Children.Add(_searchHint);

            _searchBox = new TextBox
            {
                FontSize = 13.5,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                CaretBrush = LiquidGlassTheme.AccentBlueBrush,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _searchBox.TextChanged += delegate
            {
                bool empty = string.IsNullOrEmpty(_searchBox.Text);
                _searchHint.Visibility = empty ? Visibility.Visible : Visibility.Hidden;
                _searchClearBtn.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                RebuildFilteredList();
            };
            Grid.SetColumn(_searchBox, 1);
            searchGrid.Children.Add(_searchBox);

            _searchClearBtn = new Border
            {
                Width = 20,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
                Visibility = Visibility.Collapsed,
                Child = LiquidGlassTheme.CreateSfIcon("close", 9.0, LiquidGlassTheme.SecondaryTextBrush)
            };
            _searchClearBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _searchBox.Text = "";
                _searchBox.Focus();
            };
            Grid.SetColumn(_searchClearBtn, 2);
            searchGrid.Children.Add(_searchClearBtn);

            _searchBoxBorder.Child = searchGrid;
            Grid.SetRow(_searchBoxBorder, 1);
            layout.Children.Add(_searchBoxBorder);

            _topDivider = new Border
            {
                Height = 1,
                Background = LiquidGlassTheme.DividerBrush
            };
            Grid.SetRow(_topDivider, 2);
            layout.Children.Add(_topDivider);

            // Cards List
            _listScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(12, 8, 12, 8)
            };
            _listPanel = new StackPanel();
            _listScroll.Content = _listPanel;
            Grid.SetRow(_listScroll, 3);
            layout.Children.Add(_listScroll);

            _bottomDivider = new Border
            {
                Height = 1,
                Background = LiquidGlassTheme.DividerBrush
            };
            Grid.SetRow(_bottomDivider, 4);
            layout.Children.Add(_bottomDivider);

            _footerHintText = new TextBlock
            {
                Text = "↑↓ выбор • Enter — вставить • Esc — закрыть",
                FontSize = 11.0,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(12, 8, 12, 10)
            };
            Grid.SetRow(_footerHintText, 5);
            layout.Children.Add(_footerHintText);

            _cardClipHost.Children.Add(layout);
            _card.Child = _cardClipHost;
            Content = _card;
        }

        public void StartListening()
        {
            if (_isListening) return;

            try
            {
                HwndSourceParameters p = new HwndSourceParameters("TahoeClipboardListener");
                p.Width = 0;
                p.Height = 0;
                p.PositionX = 0;
                p.PositionY = 0;
                p.WindowStyle = 0;
                p.ParentWindow = new IntPtr(-3); // HWND_MESSAGE

                try
                {
                    _listenerSource = new HwndSource(p);
                }
                catch
                {
                    HwndSourceParameters fallback = new HwndSourceParameters("TahoeClipboardListenerFallback");
                    fallback.Width = 1;
                    fallback.Height = 1;
                    fallback.PositionX = -32000;
                    fallback.PositionY = -32000;
                    fallback.WindowStyle = unchecked((int)0x80000000);
                    fallback.ExtendedWindowStyle = NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
                    _listenerSource = new HwndSource(fallback);
                }

                if (_listenerSource != null && _listenerSource.Handle != IntPtr.Zero)
                {
                    _listenerSource.AddHook(OnListenerWndProc);
                    bool added = NativeMethods.AddClipboardFormatListener(_listenerSource.Handle);
                    _isListening = added;
                    CaptureCurrentClipboard(0);
                }
            }
            catch
            {
                _isListening = false;
            }
        }

        public void StopListening()
        {
            _isListening = false;
            if (_retryTimer != null)
            {
                _retryTimer.Stop();
                _retryTimer = null;
            }
            if (_pasteTimer != null)
            {
                _pasteTimer.Stop();
                _pasteTimer = null;
            }
            if (_listenerSource != null)
            {
                try
                {
                    if (_listenerSource.Handle != IntPtr.Zero)
                    {
                        NativeMethods.RemoveClipboardFormatListener(_listenerSource.Handle);
                    }
                }
                catch { }
                try { _listenerSource.RemoveHook(OnListenerWndProc); } catch { }
                try { _listenerSource.Dispose(); } catch { }
                _listenerSource = null;
            }
        }

        private IntPtr OnListenerWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_CLIPBOARDUPDATE)
            {
                if (DateTime.UtcNow <= _ignoreClipboardUntilUtc)
                {
                    _ignoreClipboardUntilUtc = DateTime.MinValue;
                    return IntPtr.Zero;
                }
                CaptureCurrentClipboard(0);
            }
            return IntPtr.Zero;
        }

        private void CaptureCurrentClipboard(int attempt)
        {
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    StringCollection files = Clipboard.GetFileDropList();
                    if (files != null && files.Count > 0)
                    {
                        List<string> paths = new List<string>(files.Count);
                        for (int i = 0; i < files.Count; i++)
                        {
                            string fp = files[i];
                            if (!string.IsNullOrEmpty(fp)) paths.Add(fp);
                        }
                        if (paths.Count > 0)
                        {
                            string full = string.Join("\r\n", paths.ToArray());
                            string preview;
                            if (paths.Count == 1)
                            {
                                string name = IOPath.GetFileName(paths[0].TrimEnd('\\', '/'));
                                preview = string.IsNullOrEmpty(name) ? paths[0] : name;
                            }
                            else
                            {
                                string first = IOPath.GetFileName(paths[0].TrimEnd('\\', '/'));
                                preview = (string.IsNullOrEmpty(first) ? paths[0] : first) +
                                    " и ещё " + (paths.Count - 1).ToString(CultureInfo.InvariantCulture);
                            }

                            AddCapturedItem(new ClipboardHistoryItem
                            {
                                Id = Guid.NewGuid().ToString("N"),
                                Kind = "files",
                                PreviewText = preview,
                                FullText = full,
                                FilePaths = paths,
                                ImageThumb = null,
                                CapturedAt = DateTime.Now,
                                IsPinned = false
                            });
                            return;
                        }
                    }
                }

                if (Clipboard.ContainsImage())
                {
                    BitmapSource img = Clipboard.GetImage();
                    if (img != null && img.PixelWidth > 0 && img.PixelHeight > 0)
                    {
                        byte[] pngBytes = EncodeImageToPngBytes(img);
                        ImageSource thumb = CreateScaledThumbnail(img, MaxThumbDimension);
                        string fp = ComputeImageFingerprint(img, pngBytes);
                        string dims = img.PixelWidth.ToString(CultureInfo.InvariantCulture) + " × " +
                                      img.PixelHeight.ToString(CultureInfo.InvariantCulture);

                        AddCapturedItem(new ClipboardHistoryItem
                        {
                            Id = Guid.NewGuid().ToString("N"),
                            Kind = "image",
                            PreviewText = "Изображение (" + dims + ")",
                            FullText = dims,
                            FilePaths = null,
                            ImageThumb = thumb,
                            CapturedAt = DateTime.Now,
                            IsPinned = false,
                            ImagePngBytes = pngBytes,
                            ImageFingerprint = fp
                        });
                        return;
                    }
                }

                if (Clipboard.ContainsText())
                {
                    string text = Clipboard.GetText();
                    if (!string.IsNullOrEmpty(text))
                    {
                        if (text.Length > MaxTextCaptureChars)
                        {
                            text = text.Substring(0, MaxTextCaptureChars);
                        }
                        string preview = MakeSingleLinePreview(text, 160);
                        if (!string.IsNullOrEmpty(preview) || text.Length > 0)
                        {
                            AddCapturedItem(new ClipboardHistoryItem
                            {
                                Id = Guid.NewGuid().ToString("N"),
                                Kind = "text",
                                PreviewText = string.IsNullOrEmpty(preview) ? "(пробелы)" : preview,
                                FullText = text,
                                FilePaths = null,
                                ImageThumb = null,
                                CapturedAt = DateTime.Now,
                                IsPinned = false
                            });
                        }
                    }
                }
            }
            catch (COMException)
            {
                if (attempt < 3)
                {
                    ScheduleClipboardRetry(attempt + 1);
                }
            }
            catch { }
        }

        private void ScheduleClipboardRetry(int nextAttempt)
        {
            _retryAttempts = nextAttempt;
            if (_retryTimer != null)
            {
                _retryTimer.Stop();
            }
            _retryTimer = new DispatcherTimer();
            _retryTimer.Interval = TimeSpan.FromMilliseconds(65);
            _retryTimer.Tick += delegate
            {
                if (_retryTimer != null) _retryTimer.Stop();
                CaptureCurrentClipboard(_retryAttempts);
            };
            _retryTimer.Start();
        }

        private void AddCapturedItem(ClipboardHistoryItem incoming)
        {
            if (incoming == null) return;

            // Avoid consecutive duplicate at the top (both pinned or unpinned)
            if (_items.Count > 0 && ItemsEqual(_items[0], incoming))
            {
                _items[0].CapturedAt = incoming.CapturedAt;
                if (IsVisible) RebuildFilteredList();
                return;
            }

            int firstNonPinned = GetFirstNonPinnedIndex();
            if (firstNonPinned < _items.Count && ItemsEqual(_items[firstNonPinned], incoming))
            {
                _items[firstNonPinned].CapturedAt = incoming.CapturedAt;
                if (IsVisible) RebuildFilteredList();
                return;
            }

            // If exact match is already pinned, refresh timestamp without duplicating
            for (int i = 0; i < firstNonPinned; i++)
            {
                if (ItemsEqual(_items[i], incoming))
                {
                    _items[i].CapturedAt = incoming.CapturedAt;
                    if (IsVisible) RebuildFilteredList();
                    return;
                }
            }

            // Deduplicate older unpinned entry so the copied item moves cleanly to the top
            for (int i = _items.Count - 1; i >= firstNonPinned; i--)
            {
                if (ItemsEqual(_items[i], incoming))
                {
                    _items.RemoveAt(i);
                }
            }

            firstNonPinned = GetFirstNonPinnedIndex();
            _items.Insert(firstNonPinned, incoming);

            TrimNonPinnedToCap();

            if (IsVisible)
            {
                RebuildFilteredList();
            }
        }

        private int GetFirstNonPinnedIndex()
        {
            int idx = 0;
            while (idx < _items.Count && _items[idx].IsPinned)
            {
                idx++;
            }
            return idx;
        }

        private void TrimNonPinnedToCap()
        {
            int nonPinnedCount = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                if (!_items[i].IsPinned) nonPinnedCount++;
            }
            while (nonPinnedCount > MaxNonPinnedItems)
            {
                bool removed = false;
                for (int i = _items.Count - 1; i >= 0; i--)
                {
                    if (!_items[i].IsPinned)
                    {
                        _items.RemoveAt(i);
                        nonPinnedCount--;
                        removed = true;
                        break;
                    }
                }
                if (!removed) break;
            }
        }

        private static bool ItemsEqual(ClipboardHistoryItem a, ClipboardHistoryItem b)
        {
            if (a == null || b == null) return false;
            if (!string.Equals(a.Kind, b.Kind, StringComparison.Ordinal)) return false;
            if (string.Equals(a.Kind, "image", StringComparison.Ordinal))
            {
                return !string.IsNullOrEmpty(a.ImageFingerprint) &&
                       string.Equals(a.ImageFingerprint, b.ImageFingerprint, StringComparison.Ordinal);
            }
            return string.Equals(a.FullText, b.FullText, StringComparison.Ordinal);
        }

        private static string MakeSingleLinePreview(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text)) return "";
            StringBuilder sb = new StringBuilder(Math.Min(text.Length, maxLen + 8));
            bool prevSpace = false;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '\r' || ch == '\n' || ch == '\t' || char.IsWhiteSpace(ch))
                {
                    if (sb.Length > 0 && !prevSpace)
                    {
                        sb.Append(' ');
                        prevSpace = true;
                    }
                }
                else
                {
                    sb.Append(ch);
                    prevSpace = false;
                }
                if (sb.Length >= maxLen) break;
            }
            string res = sb.ToString().Trim();
            if (text.Length > maxLen && res.Length >= maxLen - 1)
            {
                res = res.TrimEnd() + "…";
            }
            return res;
        }

        private static byte[] EncodeImageToPngBytes(BitmapSource source)
        {
            if (source == null) return null;
            try
            {
                BitmapSource safe = source;
                if (safe.Format != PixelFormats.Bgra32 && safe.Format != PixelFormats.Pbgra32)
                {
                    FormatConvertedBitmap conv = new FormatConvertedBitmap(safe, PixelFormats.Pbgra32, null, 0.0);
                    if (conv.CanFreeze) conv.Freeze();
                    safe = conv;
                }
                PngBitmapEncoder encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(safe));
                using (MemoryStream ms = new MemoryStream())
                {
                    encoder.Save(ms);
                    return ms.ToArray();
                }
            }
            catch
            {
                return null;
            }
        }

        private static ImageSource CreateScaledThumbnail(BitmapSource source, int maxDim)
        {
            if (source == null) return null;
            try
            {
                int w = source.PixelWidth;
                int h = source.PixelHeight;
                if (w <= 0 || h <= 0) return null;

                BitmapSource normalized = source;
                if (normalized.Format != PixelFormats.Bgra32 && normalized.Format != PixelFormats.Pbgra32)
                {
                    normalized = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0.0);
                }

                int longest = Math.Max(w, h);
                if (longest > maxDim)
                {
                    double scale = (double)maxDim / (double)longest;
                    TransformedBitmap tb = new TransformedBitmap(normalized, new ScaleTransform(scale, scale));
                    if (tb.CanFreeze) tb.Freeze();
                    return tb;
                }
                if (normalized.CanFreeze) normalized.Freeze();
                return normalized;
            }
            catch
            {
                return null;
            }
        }

        private static string ComputeImageFingerprint(BitmapSource img, byte[] pngBytes)
        {
            int len = pngBytes != null ? pngBytes.Length : 0;
            uint hash = 2166136261u;
            if (pngBytes != null && pngBytes.Length > 0)
            {
                int step = Math.Max(1, pngBytes.Length / 64);
                for (int i = 0; i < pngBytes.Length; i += step)
                {
                    hash ^= pngBytes[i];
                    hash *= 16777619u;
                }
            }
            return img.PixelWidth.ToString(CultureInfo.InvariantCulture) + "x" +
                   img.PixelHeight.ToString(CultureInfo.InvariantCulture) + ":" +
                   len.ToString(CultureInfo.InvariantCulture) + ":" +
                   hash.ToString("X8", CultureInfo.InvariantCulture);
        }

        public void ShowAnimated()
        {
            _animGeneration++;
            _isClosing = false;

            Height = Math.Min(560, Math.Max(360, SystemParameters.WorkArea.Height - 48));
            Left = Math.Max(12.0, (SystemParameters.PrimaryScreenWidth - Width) / 2.0);
            Top = Math.Max(36.0, (SystemParameters.PrimaryScreenHeight - Height) / 2.0);

            if (_searchBox != null)
            {
                _searchBox.Text = "";
            }
            if (_searchHint != null) _searchHint.Visibility = Visibility.Visible;
            if (_searchClearBtn != null) _searchClearBtn.Visibility = Visibility.Collapsed;

            RebuildFilteredList();
            ApplyThemeVisuals();

            _card.BeginAnimation(UIElement.OpacityProperty, null);
            _card.Opacity = 0.0;
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);

            if (!IsVisible)
            {
                Show();
            }
            Activate();
            if (_searchBox != null)
            {
                _searchBox.Focus();
                Keyboard.Focus(_searchBox);
            }

            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (IsVisible && !_isClosing)
                {
                    Activate();
                    if (_searchBox != null)
                    {
                        _searchBox.Focus();
                        Keyboard.Focus(_searchBox);
                    }
                }
            }));

            AnimationHelper.SpringPopIn(_card, _scaleTransform, 0.91, 220);
        }

        public void HideAnimated()
        {
            if (_isClosing || !IsVisible)
            {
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
                }
            });
        }

        public void ToggleAnimated()
        {
            if (IsVisible && !_isClosing)
            {
                HideAnimated();
            }
            else
            {
                ShowAnimated();
            }
        }

        public void ApplyThemeVisuals()
        {
            if (_card != null)
            {
                _card.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
                _card.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            }
            if (_topSheen != null) _topSheen.Background = LiquidGlassTheme.CreateTopSheenBrush();
            if (_headerTitleText != null) _headerTitleText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_countPill != null) _countPill.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
            if (_countText != null) _countText.Foreground = LiquidGlassTheme.SecondaryTextBrush;

            if (_clearAllBtn != null)
            {
                _clearAllBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _clearAllBtn.BorderBrush = LiquidGlassTheme.DividerBrush;
            }
            if (_clearAllText != null) _clearAllText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            if (_clearAllContent != null && _clearAllContent.Children.Count > 0)
            {
                UIElement trash = LiquidGlassTheme.CreateSfIcon("trash", 11.5, LiquidGlassTheme.SecondaryTextBrush);
                FrameworkElement trashFe = trash as FrameworkElement;
                if (trashFe != null) trashFe.Margin = new Thickness(0, 0, 5, 0);
                _clearAllContent.Children.RemoveAt(0);
                _clearAllContent.Children.Insert(0, trash);
            }

            if (_searchBoxBorder != null)
            {
                _searchBoxBorder.Background = LiquidGlassTheme.IsDarkMode ? _searchWellDark : _searchWellLight;
                _searchBoxBorder.BorderBrush = LiquidGlassTheme.DividerBrush;
            }
            if (_searchIconHost != null)
            {
                _searchIconHost.Child = LiquidGlassTheme.CreateSfIcon("search", 14.0, LiquidGlassTheme.MutedTextBrush);
            }
            if (_searchHint != null) _searchHint.Foreground = LiquidGlassTheme.MutedTextBrush;
            if (_searchBox != null)
            {
                _searchBox.Foreground = LiquidGlassTheme.PrimaryTextBrush;
                _searchBox.CaretBrush = LiquidGlassTheme.AccentBlueBrush;
            }
            if (_searchClearBtn != null)
            {
                _searchClearBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _searchClearBtn.Child = LiquidGlassTheme.CreateSfIcon("close", 9.0, LiquidGlassTheme.SecondaryTextBrush);
            }

            if (_topDivider != null) _topDivider.Background = LiquidGlassTheme.DividerBrush;
            if (_bottomDivider != null) _bottomDivider.Background = LiquidGlassTheme.DividerBrush;
            if (_footerHintText != null) _footerHintText.Foreground = LiquidGlassTheme.MutedTextBrush;

            if (_filteredItems.Count == 0 && _listPanel != null)
            {
                RebuildFilteredList();
            }
            else
            {
                UpdateSelectionVisuals(false);
            }
        }

        public List<ClipboardHistoryItem> GetRecentItems()
        {
            List<ClipboardHistoryItem> snapshot = new List<ClipboardHistoryItem>(_items.Count);
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].IsPinned) snapshot.Add(_items[i]);
            }
            for (int i = 0; i < _items.Count; i++)
            {
                if (!_items[i].IsPinned) snapshot.Add(_items[i]);
            }
            return snapshot;
        }

        public void PasteEntry(ClipboardHistoryItem item)
        {
            if (item == null) return;

            _ignoreClipboardUntilUtc = DateTime.UtcNow.AddMilliseconds(700);
            bool copied = WriteItemToClipboard(item);

            HideImmediateForPaste();

            IntPtr targetHwnd = ShellController.Instance != null
                ? ShellController.Instance.LastExternalForegroundHwnd
                : IntPtr.Zero;

            if (targetHwnd != IntPtr.Zero &&
                NativeMethods.IsWindow(targetHwnd) &&
                !NativeMethods.IsDesktopWindow(targetHwnd))
            {
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.RevealWindowForActivation(targetHwnd);
                }
                NativeMethods.TryForceForegroundWindow(targetHwnd);

                if (_pasteTimer != null) _pasteTimer.Stop();
                _pasteTimer = new DispatcherTimer();
                _pasteTimer.Interval = TimeSpan.FromMilliseconds(70);
                _pasteTimer.Tick += delegate
                {
                    if (_pasteTimer != null) _pasteTimer.Stop();
                    try
                    {
                        bool focused = false;
                        if (NativeMethods.IsWindow(targetHwnd))
                        {
                            focused = NativeMethods.TryForceForegroundWindow(targetHwnd);
                            if (!focused)
                            {
                                IntPtr curFg = NativeMethods.GetForegroundWindow();
                                if (curFg == targetHwnd)
                                {
                                    focused = true;
                                }
                                else if (curFg != IntPtr.Zero)
                                {
                                    uint curPid = 0;
                                    uint targetPid = 0;
                                    NativeMethods.GetWindowThreadProcessId(curFg, out curPid);
                                    NativeMethods.GetWindowThreadProcessId(targetHwnd, out targetPid);
                                    focused = (curPid != 0 && curPid == targetPid);
                                }
                            }
                        }

                        if (!focused)
                        {
                            if (copied && ShellController.Instance != null)
                            {
                                ShellController.Instance.ShowOsd("note", "Скопировано в буфер", -1.0);
                            }
                            return;
                        }

                        NativeMethods.ClearKeyboardModifiers();
                        NativeMethods.SelfKey(0x11, 0);
                        NativeMethods.SelfKey(0x56, 0);
                        NativeMethods.SelfKey(0x56, NativeMethods.KEYEVENTF_KEYUP);
                        NativeMethods.SelfKey(0x11, NativeMethods.KEYEVENTF_KEYUP);
                    }
                    catch { }
                };
                _pasteTimer.Start();
            }
            else if (copied && ShellController.Instance != null)
            {
                ShellController.Instance.ShowOsd("note", "Скопировано в буфер", -1.0);
            }
        }

        public void ClearHistory()
        {
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                if (!_items[i].IsPinned)
                {
                    _items.RemoveAt(i);
                }
            }
            RebuildFilteredList();
        }

        private void HideImmediateForPaste()
        {
            _animGeneration++;
            _isClosing = false;
            if (_card != null)
            {
                _card.BeginAnimation(UIElement.OpacityProperty, null);
                _card.Opacity = 1.0;
            }
            if (_scaleTransform != null)
            {
                _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _scaleTransform.ScaleX = 1.0;
                _scaleTransform.ScaleY = 1.0;
            }
            if (IsVisible)
            {
                Hide();
            }
        }

        private bool WriteItemToClipboard(ClipboardHistoryItem item)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    if (string.Equals(item.Kind, "files", StringComparison.Ordinal) &&
                        item.FilePaths != null && item.FilePaths.Count > 0)
                    {
                        StringCollection sc = new StringCollection();
                        for (int i = 0; i < item.FilePaths.Count; i++)
                        {
                            sc.Add(item.FilePaths[i]);
                        }
                        Clipboard.SetFileDropList(sc);
                        return true;
                    }

                    if (string.Equals(item.Kind, "image", StringComparison.Ordinal))
                    {
                        BitmapSource bmp = DecodeImageForClipboard(item);
                        if (bmp != null)
                        {
                            Clipboard.SetImage(bmp);
                            return true;
                        }
                    }

                    string txt = item.FullText ?? item.PreviewText ?? "";
                    Clipboard.SetDataObject(txt, true);
                    return true;
                }
                catch (COMException)
                {
                    if (attempt < 2)
                    {
                        System.Threading.Thread.Sleep(25);
                    }
                }
                catch
                {
                    break;
                }
            }
            _ignoreClipboardUntilUtc = DateTime.MinValue;
            return false;
        }

        private static BitmapSource DecodeImageForClipboard(ClipboardHistoryItem item)
        {
            if (item.ImagePngBytes != null && item.ImagePngBytes.Length > 0)
            {
                try
                {
                    BitmapImage bmp = new BitmapImage();
                    using (MemoryStream ms = new MemoryStream(item.ImagePngBytes))
                    {
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.StreamSource = ms;
                        bmp.EndInit();
                    }
                    if (bmp.CanFreeze) bmp.Freeze();
                    return bmp;
                }
                catch { }
            }
            return item.ImageThumb as BitmapSource;
        }

        private void RebuildFilteredList()
        {
            _listPanel.Children.Clear();
            _filteredItems.Clear();
            _cardVisuals.Clear();

            string query = _searchBox != null ? _searchBox.Text.Trim() : "";
            List<ClipboardHistoryItem> ordered = GetRecentItems();

            if (_countText != null)
            {
                _countText.Text = ordered.Count.ToString(CultureInfo.InvariantCulture);
            }

            for (int i = 0; i < ordered.Count; i++)
            {
                ClipboardHistoryItem item = ordered[i];
                if (!string.IsNullOrEmpty(query))
                {
                    string p = item.PreviewText ?? "";
                    string f = item.FullText ?? "";
                    if (p.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                        f.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }
                }
                _filteredItems.Add(item);
            }

            if (_filteredItems.Count == 0)
            {
                _selectedIndex = -1;
                RenderEmptyState(!string.IsNullOrEmpty(query));
                return;
            }

            if (_selectedIndex < 0 || _selectedIndex >= _filteredItems.Count)
            {
                _selectedIndex = 0;
            }

            for (int i = 0; i < _filteredItems.Count; i++)
            {
                AddHistoryCard(_filteredItems[i], i);
            }

            UpdateSelectionVisuals(false);
        }

        private void RenderEmptyState(bool hasQuery)
        {
            StackPanel sp = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 80, 16, 40)
            };

            Border icoTile = new Border
            {
                Width = 56,
                Height = 56,
                CornerRadius = new CornerRadius(16),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 12),
                Child = LiquidGlassTheme.CreateSfIcon(hasQuery ? "search" : "note", 26.0, LiquidGlassTheme.MutedTextBrush)
            };
            sp.Children.Add(icoTile);

            sp.Children.Add(new TextBlock
            {
                Text = hasQuery ? "Ничего не найдено" : "История буфера обмена пуста",
                FontSize = 14.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            sp.Children.Add(new TextBlock
            {
                Text = hasQuery
                    ? "Попробуйте другой поисковый запрос."
                    : "Скопируйте текст, изображение или файлы — они появятся здесь автоматически.",
                FontSize = 12.0,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 320,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0)
            });

            _listPanel.Children.Add(sp);
        }

        private void AddHistoryCard(ClipboardHistoryItem item, int idx)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            string iconKey = "note";
            if (string.Equals(item.Kind, "image", StringComparison.Ordinal)) iconKey = "eye";
            else if (string.Equals(item.Kind, "files", StringComparison.Ordinal)) iconKey = "folder";

            Border iconBadge = null;
            if (string.Equals(item.Kind, "image", StringComparison.Ordinal) && item.ImageThumb != null)
            {
                Border thumbBox = new Border
                {
                    Width = 44,
                    Height = 44,
                    CornerRadius = new CornerRadius(9),
                    BorderBrush = LiquidGlassTheme.DividerBrush,
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 10, 0),
                    ClipToBounds = true,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Image thumbImg = new Image
                {
                    Source = item.ImageThumb,
                    Stretch = Stretch.UniformToFill
                };
                RenderOptions.SetBitmapScalingMode(thumbImg, BitmapScalingMode.HighQuality);
                thumbBox.Child = thumbImg;
                Grid.SetColumn(thumbBox, 0);
                g.Children.Add(thumbBox);
            }
            else
            {
                iconBadge = new Border
                {
                    Width = 38,
                    Height = 38,
                    CornerRadius = new CornerRadius(10),
                    Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                    Margin = new Thickness(0, 0, 10, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = LiquidGlassTheme.CreateSfIcon(iconKey, 17.0, LiquidGlassTheme.PrimaryTextBrush)
                };
                Grid.SetColumn(iconBadge, 0);
                g.Children.Add(iconBadge);
            }

            StackPanel textCol = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };

            TextBlock previewLbl = new TextBlock
            {
                Text = item.PreviewText ?? "",
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 36
            };
            textCol.Children.Add(previewLbl);

            TextBlock metaLbl = new TextBlock
            {
                Text = FormatItemMeta(item),
                FontSize = 10.5,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                Margin = new Thickness(0, 3, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            textCol.Children.Add(metaLbl);

            Grid.SetColumn(textCol, 1);
            g.Children.Add(textCol);

            // Right actions: Pin & Delete
            StackPanel actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };

            Border pinBtn = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(8),
                Background = item.IsPinned ? _pinActiveBgBrush : LiquidGlassTheme.CreateGlassTileBrush(false),
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 5, 0),
                ToolTip = item.IsPinned ? "Открепить" : "Закрепить",
                Child = LiquidGlassTheme.CreateSfIcon(
                    "pin",
                    12.5,
                    item.IsPinned ? Brushes.White : LiquidGlassTheme.SecondaryTextBrush)
            };
            int capIdx = idx;
            ClipboardHistoryItem capItem = item;
            pinBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                capItem.IsPinned = !capItem.IsPinned;
                _items.Remove(capItem);
                if (capItem.IsPinned)
                {
                    _items.Insert(0, capItem);
                }
                else
                {
                    _items.Insert(GetFirstNonPinnedIndex(), capItem);
                    TrimNonPinnedToCap();
                }
                RebuildFilteredList();
            };
            actions.Children.Add(pinBtn);

            Border delBtn = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(8),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                Cursor = Cursors.Hand,
                ToolTip = "Удалить",
                Child = LiquidGlassTheme.CreateSfIcon("close", 11.0, LiquidGlassTheme.SecondaryTextBrush)
            };
            delBtn.MouseEnter += delegate
            {
                delBtn.Background = _dangerHoverBrush;
                delBtn.Child = LiquidGlassTheme.CreateSfIcon("close", 11.0, Brushes.White);
            };
            delBtn.MouseLeave += delegate
            {
                bool rowSelected = (capIdx == _selectedIndex);
                delBtn.Background = rowSelected ? _selectedSubSurfaceBrush : LiquidGlassTheme.CreateGlassTileBrush(false);
                delBtn.Child = LiquidGlassTheme.CreateSfIcon(
                    "close",
                    11.0,
                    rowSelected ? Brushes.White : LiquidGlassTheme.SecondaryTextBrush);
            };
            delBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                _items.Remove(capItem);
                RebuildFilteredList();
            };
            actions.Children.Add(delBtn);

            Grid.SetColumn(actions, 2);
            g.Children.Add(actions);

            card.Child = g;

            CardVisual cv = new CardVisual
            {
                Card = card,
                IconBadge = iconBadge,
                IconKey = iconKey,
                PreviewLabel = previewLbl,
                MetaLabel = metaLbl,
                PinBtn = pinBtn,
                DeleteBtn = delBtn,
                Item = item,
                IsHovered = false
            };
            _cardVisuals.Add(cv);

            CardVisual capCv = cv;
            card.MouseEnter += delegate
            {
                capCv.IsHovered = true;
                if (_selectedIndex != capIdx)
                {
                    _selectedIndex = capIdx;
                    UpdateSelectionVisuals(false);
                }
            };
            card.MouseLeave += delegate
            {
                capCv.IsHovered = false;
                if (_selectedIndex != capIdx)
                {
                    UpdateCardVisual(capCv, false);
                }
            };
            card.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                PasteEntry(capItem);
            };

            _listPanel.Children.Add(card);
        }

        private void UpdateSelectionVisuals(bool scrollIntoView)
        {
            for (int i = 0; i < _cardVisuals.Count; i++)
            {
                bool selected = (i == _selectedIndex);
                UpdateCardVisual(_cardVisuals[i], selected);
                if (selected && scrollIntoView)
                {
                    _cardVisuals[i].Card.BringIntoView();
                }
            }
        }

        private static void UpdateCardVisual(CardVisual cv, bool selected)
        {
            if (cv == null || cv.Card == null) return;

            if (selected)
            {
                cv.Card.Background = LiquidGlassTheme.CreateAccentGradientBrush();
                cv.Card.BorderBrush = Brushes.Transparent;
                if (cv.IconBadge != null)
                {
                    cv.IconBadge.Background = _selectedSubSurfaceBrush;
                    cv.IconBadge.Child = LiquidGlassTheme.CreateSfIcon(cv.IconKey, 17.0, Brushes.White);
                }
                if (cv.PreviewLabel != null) cv.PreviewLabel.Foreground = Brushes.White;
                if (cv.MetaLabel != null) cv.MetaLabel.Foreground = _selectedSubtitleBrush;
                if (cv.PinBtn != null && !cv.Item.IsPinned)
                {
                    cv.PinBtn.Background = _selectedSubSurfaceBrush;
                    cv.PinBtn.Child = LiquidGlassTheme.CreateSfIcon("pin", 12.5, Brushes.White);
                }
                if (cv.DeleteBtn != null)
                {
                    cv.DeleteBtn.Background = _selectedSubSurfaceBrush;
                    cv.DeleteBtn.Child = LiquidGlassTheme.CreateSfIcon("close", 11.0, Brushes.White);
                }
            }
            else
            {
                Brush idleBg = LiquidGlassTheme.IsDarkMode ? _cardIdleDark : _cardIdleLight;
                cv.Card.Background = cv.IsHovered ? LiquidGlassTheme.CreateHoverPillBrush() : idleBg;
                cv.Card.BorderBrush = LiquidGlassTheme.DividerBrush;
                if (cv.IconBadge != null)
                {
                    cv.IconBadge.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                    cv.IconBadge.Child = LiquidGlassTheme.CreateSfIcon(cv.IconKey, 17.0, LiquidGlassTheme.PrimaryTextBrush);
                }
                if (cv.PreviewLabel != null) cv.PreviewLabel.Foreground = LiquidGlassTheme.PrimaryTextBrush;
                if (cv.MetaLabel != null) cv.MetaLabel.Foreground = LiquidGlassTheme.MutedTextBrush;
                if (cv.PinBtn != null && !cv.Item.IsPinned)
                {
                    cv.PinBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                    cv.PinBtn.Child = LiquidGlassTheme.CreateSfIcon("pin", 12.5, LiquidGlassTheme.SecondaryTextBrush);
                }
                if (cv.DeleteBtn != null)
                {
                    cv.DeleteBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                    cv.DeleteBtn.Child = LiquidGlassTheme.CreateSfIcon("close", 11.0, LiquidGlassTheme.SecondaryTextBrush);
                }
            }
        }

        private static string FormatItemMeta(ClipboardHistoryItem item)
        {
            string kindStr;
            if (string.Equals(item.Kind, "image", StringComparison.Ordinal))
            {
                kindStr = "Изображение";
            }
            else if (string.Equals(item.Kind, "files", StringComparison.Ordinal))
            {
                int cnt = item.FilePaths != null ? item.FilePaths.Count : 0;
                kindStr = "Файлы (" + cnt.ToString(CultureInfo.InvariantCulture) + ")";
            }
            else
            {
                int chars = item.FullText != null ? item.FullText.Length : 0;
                kindStr = "Текст • " + chars.ToString(CultureInfo.InvariantCulture) + " симв.";
            }

            string timeStr = FormatRelativeTime(item.CapturedAt);
            if (item.IsPinned)
            {
                return "Закреплено • " + kindStr + " • " + timeStr;
            }
            return kindStr + " • " + timeStr;
        }

        private static string FormatRelativeTime(DateTime dt)
        {
            TimeSpan diff = DateTime.Now - dt;
            if (diff.TotalSeconds < 45) return "Только что";
            if (diff.TotalMinutes < 60)
            {
                int mins = Math.Max(1, (int)diff.TotalMinutes);
                return mins.ToString(CultureInfo.InvariantCulture) + " мин назад";
            }
            if (dt.Date == DateTime.Today)
            {
                return dt.ToString("HH:mm", CultureInfo.InvariantCulture);
            }
            return dt.ToString("dd.MM HH:mm", CultureInfo.InvariantCulture);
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
                if (_filteredItems.Count > 0)
                {
                    e.Handled = true;
                    _selectedIndex = (_selectedIndex + 1) % _filteredItems.Count;
                    UpdateSelectionVisuals(true);
                }
            }
            else if (e.Key == Key.Up)
            {
                if (_filteredItems.Count > 0)
                {
                    e.Handled = true;
                    _selectedIndex = (_selectedIndex - 1 + _filteredItems.Count) % _filteredItems.Count;
                    UpdateSelectionVisuals(true);
                }
            }
            else if (e.Key == Key.Enter)
            {
                if (_selectedIndex >= 0 && _selectedIndex < _filteredItems.Count)
                {
                    e.Handled = true;
                    PasteEntry(_filteredItems[_selectedIndex]);
                }
            }
        }
    }
}
