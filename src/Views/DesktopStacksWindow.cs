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
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using IOPath = System.IO.Path;
using WpfPath = System.Windows.Shapes.Path;

namespace MacOSTahoe
{
    public class DesktopStacksWindow : Window
    {
        // =====================================================================
        // FROZEN SHARED BRUSHES & EFFECTS (C# 5.0)
        // =====================================================================

        private static readonly Brush _titlePillDark = CreateFrozenBrush(Color.FromArgb(148, 16, 20, 32));
        private static readonly Brush _titlePillLight = CreateFrozenBrush(Color.FromArgb(198, 246, 249, 255));
        private static readonly Brush _titlePillRimDark = CreateFrozenBrush(Color.FromArgb(52, 255, 255, 255));
        private static readonly Brush _titlePillRimLight = CreateFrozenBrush(Color.FromArgb(72, 140, 155, 180));
        private static readonly Brush _badgeBorderBrush = CreateFrozenBrush(Color.FromArgb(115, 255, 255, 255));
        private static readonly Brush _overlayDimBrush = CreateFrozenBrush(Color.FromArgb(92, 8, 10, 18));
        private static readonly Brush _dangerHoverBrush = CreateFrozenBrush(Color.FromRgb(255, 69, 58));
        private static readonly Brush _dangerIconBrush = CreateFrozenBrush(Color.FromRgb(255, 112, 102));

        private static readonly DropShadowEffect _cardShadow = LiquidGlassTheme.CreateSoftShadow(18.0, 5.0, 0.45);
        private static readonly DropShadowEffect _badgeShadow = LiquidGlassTheme.CreateSoftShadow(8.0, 2.0, 0.38);
        private static readonly DropShadowEffect _popupShadow = LiquidGlassTheme.CreateSoftShadow(28.0, 8.0, 0.56);
        private static readonly DropShadowEffect _menuShadow = LiquidGlassTheme.CreateSoftShadow(22.0, 6.0, 0.54);

        private static readonly HashSet<string> _thumbImageExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".ico", ".tif", ".tiff"
        };

        private static readonly string[] _kindOrder = new string[]
        {
            "Системные", "Папки", "Приложения", "Изображения", "Документы", "PDF", "Архивы", "Медиа", "Прочее"
        };

        private static readonly string[] _dateOrder = new string[]
        {
            "Сегодня", "На этой неделе", "В этом месяце", "Ранее"
        };

        // =====================================================================
        // SHFileOperation P/INVOKE FOR RECYCLE BIN DELETION
        // =====================================================================

        private const uint FO_DELETE = 3;
        private const ushort FOF_ALLOWUNDO = 0x0040;
        private const ushort FOF_NOCONFIRMATION = 0x0010;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCT64
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        private struct SHFILEOPSTRUCT32
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
        private static extern int SHFileOperation64(ref SHFILEOPSTRUCT64 lpFileOp);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
        private static extern int SHFileOperation32(ref SHFILEOPSTRUCT32 lpFileOp);

        // =====================================================================
        // INSTANCE STATE
        // =====================================================================

        private Grid _rootGrid;
        private Border _headerPill;
        private TextBlock _headerPillText;
        private ScrollViewer _scrollViewer;
        private Canvas _stacksCanvas;

        private Popup _expandedPopup;
        private string _expandedGroupKey = "";
        private DesktopFileEntry _selectedPopupEntry;
        private Border _selectedPopupTile;
        private Grid _popupItemMenuOverlay;

        private Popup _contextMenuPopup;
        private readonly Dictionary<string, ImageSource> _iconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public DesktopStacksWindow()
        {
            Title = "Tahoe Desktop Stacks";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = false;
            ShowInTaskbar = false;
            Background = null;
            FontFamily = LiquidGlassTheme.UiFont;

            UpdateDimensionsForScreen();
            BuildUI();

            SourceInitialized += delegate
            {
                NativeMethods.MakeToolWindow(this, true);
                NativeMethods.SendWindowToBottom(this);
                UpdateDimensionsForScreen();
            };

            Deactivated += delegate
            {
                NativeMethods.SendWindowToBottom(this);
            };

            IsVisibleChanged += delegate(object s, DependencyPropertyChangedEventArgs e)
            {
                if ((bool)e.NewValue)
                {
                    if (ShellController.Instance != null && ShellController.Instance.IsFullscreenUiHidden)
                    {
                        Hide();
                        return;
                    }
                    UpdateDimensionsForScreen();
                    DesktopOrganizer.StartDesktopWatchers(OnDesktopWatcherChanged);
                    RefreshStacks();
                    NativeMethods.SendWindowToBottom(this);
                }
                else
                {
                    CloseExpandedStack();
                    CloseContextMenu();
                    DesktopOrganizer.StopDesktopWatchers();
                }
            };

            Closing += delegate(object s, CancelEventArgs e)
            {
                if (ShellController.Instance != null && !ShellController.Instance.IsCleanShutdown)
                {
                    e.Cancel = true;
                    CloseExpandedStack();
                    CloseContextMenu();
                    Hide();
                }
            };

            Closed += delegate
            {
                CloseExpandedStack();
                CloseContextMenu();
                DesktopOrganizer.StopDesktopWatchers();
            };
        }

        private static Brush CreateFrozenBrush(Color color)
        {
            SolidColorBrush b = new SolidColorBrush(color);
            if (b.CanFreeze) b.Freeze();
            return b;
        }

        private void OnDesktopWatcherChanged()
        {
            if (!IsVisible) return;
            RefreshStacks();
        }

        public void UpdateDimensionsForScreen()
        {
            try
            {
                double dpi = NativeMethods.GetDpiScale(this);
                if (double.IsNaN(dpi) || double.IsInfinity(dpi) || dpi <= 0.0) dpi = 1.0;

                NativeMethods.RECT mon = NativeMethods.GetPrimaryMonitorRect();
                double monLeft = mon.Left / dpi;
                double monTop = mon.Top / dpi;
                double monW = (mon.Right - mon.Left) / dpi;
                double monH = (mon.Bottom - mon.Top) / dpi;

                if (monW <= 100.0 || monH <= 100.0)
                {
                    monLeft = 0.0;
                    monTop = 0.0;
                    monW = SystemParameters.PrimaryScreenWidth;
                    monH = SystemParameters.PrimaryScreenHeight;
                }

                Width = 240.0;
                Height = Math.Max(220.0, monH - 130.0);
                Left = Math.Max(monLeft + 10.0, monLeft + monW - Width - 12.0);
                Top = monTop + 36.0;
                NativeMethods.SendWindowToBottom(this);
            }
            catch { }
        }

        private void BuildUI()
        {
            // Keep Background = null on window and layout panel so empty desktop passes clicks through.
            _rootGrid = new Grid();
            _rootGrid.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ShowStackMenu(_headerPill != null ? (FrameworkElement)_headerPill : _rootGrid);
            };

            _headerPill = new Border
            {
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(9, 0, 9, 0),
                Margin = new Thickness(0, 2, 6, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateCardGlassBrush(false),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                Opacity = 0.88,
                ToolTip = "Параметры стопок рабочего стола"
            };

            StackPanel pillRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            pillRow.Children.Add(CreatePillIcon());
            _headerPillText = new TextBlock
            {
                Text = GetGroupModeLabel(),
                FontSize = 11.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            pillRow.Children.Add(_headerPillText);
            _headerPill.Child = pillRow;

            _headerPill.MouseEnter += delegate
            {
                _headerPill.Opacity = 1.0;
                _headerPill.Background = LiquidGlassTheme.CreateHoverPillBrush();
            };
            _headerPill.MouseLeave += delegate
            {
                _headerPill.Opacity = 0.88;
                _headerPill.Background = LiquidGlassTheme.CreateCardGlassBrush(false);
            };
            _headerPill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ShowStackMenu(_headerPill);
            };
            _headerPill.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ShowStackMenu(_headerPill);
            };

            _rootGrid.Children.Add(_headerPill);

            _scrollViewer = new ScrollViewer
            {
                Margin = new Thickness(0, 32, 0, 0),
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            _stacksCanvas = new Canvas
            {
                Width = 236.0
            };
            _scrollViewer.Content = _stacksCanvas;
            _rootGrid.Children.Add(_scrollViewer);

            Content = _rootGrid;
            RefreshStacks();
        }

        private UIElement CreatePillIcon()
        {
            UIElement icon = LiquidGlassTheme.CreateSfIcon("desktop", 11.5, LiquidGlassTheme.PrimaryTextBrush);
            FrameworkElement fe = icon as FrameworkElement;
            if (fe != null) fe.Margin = new Thickness(0, 0, 5, 0);
            return icon;
        }

        private static string GetGroupByConfig()
        {
            if (ShellController.Instance != null &&
                ShellController.Instance.Config != null &&
                !string.IsNullOrEmpty(ShellController.Instance.Config.DesktopStackGroupBy))
            {
                return ShellController.Instance.Config.DesktopStackGroupBy;
            }
            return "Kind";
        }

        private static string GetGroupModeLabel()
        {
            string mode = GetGroupByConfig();
            if (string.Equals(mode, "Date", StringComparison.OrdinalIgnoreCase))
            {
                return "Стопки · По дате";
            }
            return "Стопки · По типу";
        }

        // =====================================================================
        // PUBLIC API
        // =====================================================================

        public void ApplyThemeVisuals()
        {
            if (_headerPill != null)
            {
                _headerPill.Background = LiquidGlassTheme.CreateCardGlassBrush(false);
                _headerPill.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
                StackPanel sp = _headerPill.Child as StackPanel;
                if (sp != null && sp.Children.Count > 0)
                {
                    sp.Children.RemoveAt(0);
                    sp.Children.Insert(0, CreatePillIcon());
                }
            }
            if (_headerPillText != null)
            {
                _headerPillText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
                _headerPillText.Text = GetGroupModeLabel();
            }

            CloseContextMenu();
            RefreshStacks();
        }

        public void CloseExpandedStack()
        {
            _popupItemMenuOverlay = null;
            _selectedPopupTile = null;
            _selectedPopupEntry = null;
            _expandedGroupKey = "";
            if (_expandedPopup != null)
            {
                Popup p = _expandedPopup;
                _expandedPopup = null;
                try { p.IsOpen = false; } catch { }
            }
        }

        private void CloseContextMenu()
        {
            if (_contextMenuPopup != null)
            {
                Popup p = _contextMenuPopup;
                _contextMenuPopup = null;
                try { p.IsOpen = false; } catch { }
            }
        }

        public void RefreshStacks()
        {
            if (_stacksCanvas == null) return;

            CloseExpandedStack();
            if (_headerPillText != null)
            {
                _headerPillText.Text = GetGroupModeLabel();
            }

            _stacksCanvas.Children.Clear();

            List<DesktopFileEntry> entries = DesktopOrganizer.GetDesktopEntries();
            string groupBy = GetGroupByConfig();
            bool byDate = string.Equals(groupBy, "Date", StringComparison.OrdinalIgnoreCase);

            List<StackGroupBucket> buckets = BuildGroupedBuckets(entries, byDate);
            if (buckets.Count == 0)
            {
                _stacksCanvas.Height = 120.0;
                return;
            }

            const double tileW = 108.0;
            const double tileH = 116.0;
            const double colGap = 10.0;
            const double rowGap = 10.0;

            double availHeight = double.IsNaN(Height) || Height <= 0.0
                ? Math.Max(300.0, SystemParameters.PrimaryScreenHeight - 170.0)
                : Math.Max(200.0, Height - 38.0);
            int rowsPerCol = Math.Max(1, (int)Math.Floor((availHeight + rowGap) / (tileH + rowGap)));
            int colsNeeded = (buckets.Count + rowsPerCol - 1) / rowsPerCol;
            if (colsNeeded > 2)
            {
                // Cap visually to 2 columns and scroll vertically inside the 240px strip
                rowsPerCol = (buckets.Count + 1) / 2;
            }

            double maxBottom = 0.0;
            for (int i = 0; i < buckets.Count; i++)
            {
                int col = i / rowsPerCol;
                int row = i % rowsPerCol;
                double x = _stacksCanvas.Width - (col + 1) * tileW - col * colGap - 4.0;
                if (x < 2.0) x = 2.0;
                double y = row * (tileH + rowGap);

                Border stackTile = CreateStackTile(buckets[i], tileW, tileH);
                Canvas.SetLeft(stackTile, x);
                Canvas.SetTop(stackTile, y);
                _stacksCanvas.Children.Add(stackTile);

                if (y + tileH > maxBottom) maxBottom = y + tileH;
            }

            _stacksCanvas.Height = Math.Max(120.0, maxBottom + 8.0);
        }

        // =====================================================================
        // GROUPING LOGIC
        // =====================================================================

        private sealed class StackGroupBucket
        {
            public string Title;
            public List<DesktopFileEntry> Entries;
        }

        private static List<StackGroupBucket> BuildGroupedBuckets(List<DesktopFileEntry> entries, bool byDate)
        {
            Dictionary<string, List<DesktopFileEntry>> map = new Dictionary<string, List<DesktopFileEntry>>(StringComparer.Ordinal);
            DateTime today = DateTime.Today;

            for (int i = 0; i < entries.Count; i++)
            {
                DesktopFileEntry e = entries[i];
                if (e == null) continue;
                string key;
                if (byDate)
                {
                    key = ClassifyDateBucket(e.ModifiedUtc, today);
                }
                else
                {
                    key = string.IsNullOrEmpty(e.Category) ? "Прочее" : e.Category;
                }

                List<DesktopFileEntry> bucketList;
                if (!map.TryGetValue(key, out bucketList))
                {
                    bucketList = new List<DesktopFileEntry>();
                    map[key] = bucketList;
                }
                bucketList.Add(e);
            }

            string[] order = byDate ? _dateOrder : _kindOrder;
            List<StackGroupBucket> result = new List<StackGroupBucket>();
            HashSet<string> emitted = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < order.Length; i++)
            {
                string key = order[i];
                List<DesktopFileEntry> items;
                if (map.TryGetValue(key, out items) && items.Count > 0)
                {
                    SortBucketItems(items, byDate);
                    StackGroupBucket b = new StackGroupBucket();
                    b.Title = key;
                    b.Entries = items;
                    result.Add(b);
                    emitted.Add(key);
                }
            }

            foreach (KeyValuePair<string, List<DesktopFileEntry>> kv in map)
            {
                if (!emitted.Contains(kv.Key) && kv.Value.Count > 0)
                {
                    SortBucketItems(kv.Value, byDate);
                    StackGroupBucket b = new StackGroupBucket();
                    b.Title = kv.Key;
                    b.Entries = kv.Value;
                    result.Add(b);
                }
            }

            return result;
        }

        private static string ClassifyDateBucket(DateTime modifiedUtc, DateTime localToday)
        {
            if (modifiedUtc == DateTime.MinValue) return "Ранее";
            DateTime localDate = modifiedUtc.ToLocalTime().Date;
            if (localDate >= localToday) return "Сегодня";
            if (localDate >= localToday.AddDays(-7)) return "На этой неделе";
            if (localDate >= localToday.AddDays(-30)) return "В этом месяце";
            return "Ранее";
        }

        private static void SortBucketItems(List<DesktopFileEntry> items, bool byDate)
        {
            items.Sort(delegate(DesktopFileEntry a, DesktopFileEntry b)
            {
                if (byDate)
                {
                    int dateCmp = b.ModifiedUtc.CompareTo(a.ModifiedUtc);
                    if (dateCmp != 0) return dateCmp;
                }
                return DesktopOrganizer.CompareNamesLogical(a.Name, b.Name);
            });
        }

        // =====================================================================
        // STACK TILE RENDERING
        // =====================================================================

        private Border CreateStackTile(StackGroupBucket bucket, double tileW, double tileH)
        {
            bool dark = LiquidGlassTheme.IsDarkMode;

            Border hitCard = new Border
            {
                Width = tileW,
                Height = tileH,
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = string.Format("{0} ({1})", bucket.Title, bucket.Entries.Count)
            };

            StackPanel sp = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top
            };

            Grid stackBox = new Grid
            {
                Width = 84,
                Height = 76,
                Margin = new Thickness(0, 2, 0, 0)
            };

            // Backing card 2 (bottom-most, tilted left)
            RotateTransform rotBack2 = new RotateTransform(-6.5);
            TranslateTransform trBack2 = new TranslateTransform(-3.0, 2.5);
            TransformGroup tgBack2 = new TransformGroup();
            tgBack2.Children.Add(rotBack2);
            tgBack2.Children.Add(trBack2);

            Border backCard2 = new Border
            {
                Width = 62,
                Height = 62,
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateCardGlassBrush(false),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Opacity = bucket.Entries.Count > 1 ? 0.72 : 0.45,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = tgBack2,
                IsHitTestVisible = false
            };
            stackBox.Children.Add(backCard2);

            // Backing card 1 (middle, tilted right)
            RotateTransform rotBack1 = new RotateTransform(5.5);
            TranslateTransform trBack1 = new TranslateTransform(3.0, 1.0);
            TransformGroup tgBack1 = new TransformGroup();
            tgBack1.Children.Add(rotBack1);
            tgBack1.Children.Add(trBack1);

            Border backCard1 = new Border
            {
                Width = 62,
                Height = 62,
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateCardGlassBrush(false),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Opacity = bucket.Entries.Count > 1 ? 0.88 : 0.62,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = tgBack1,
                IsHitTestVisible = false
            };
            stackBox.Children.Add(backCard1);

            // Front top card
            ScaleTransform topScale = new ScaleTransform(1.0, 1.0);
            Border topCard = new Border
            {
                Width = 66,
                Height = 66,
                CornerRadius = new CornerRadius(15),
                Background = LiquidGlassTheme.CreateCardGlassBrush(true),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Effect = _cardShadow,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = topScale
            };

            Grid topInner = new Grid();
            topInner.SizeChanged += delegate
            {
                double w = topInner.ActualWidth;
                double h = topInner.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), 14.0, 14.0);
                    if (clip.CanFreeze) clip.Freeze();
                    topInner.Clip = clip;
                }
            };

            Border sheen = new Border
            {
                Height = 22,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            topInner.Children.Add(sheen);

            DesktopFileEntry repEntry = bucket.Entries[0];
            bool isImageThumb;
            ImageSource repIcon = ResolveEntryIcon(repEntry, out isImageThumb);
            if (repIcon != null)
            {
                Image img = new Image
                {
                    Source = repIcon,
                    Width = isImageThumb ? 50 : 42,
                    Height = isImageThumb ? 50 : 42,
                    Stretch = isImageThumb ? Stretch.UniformToFill : Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                if (isImageThumb)
                {
                    RectangleGeometry thumbClip = new RectangleGeometry(new Rect(0, 0, 50, 50), 9, 9);
                    if (thumbClip.CanFreeze) thumbClip.Freeze();
                    img.Clip = thumbClip;
                }
                topInner.Children.Add(img);
            }
            else
            {
                topInner.Children.Add(LiquidGlassTheme.CreateSfIcon(GetCategorySfIcon(bucket.Title), 28.0, LiquidGlassTheme.PrimaryTextBrush));
            }

            topCard.Child = topInner;
            stackBox.Children.Add(topCard);

            // Count badge pill
            Border badge = new Border
            {
                CornerRadius = new CornerRadius(9),
                MinWidth = 20,
                Height = 18,
                Padding = new Thickness(5, 0, 5, 0),
                Background = LiquidGlassTheme.CreateAccentGradientBrush(),
                BorderBrush = _badgeBorderBrush,
                BorderThickness = new Thickness(0.8),
                Effect = _badgeShadow,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 1, 2, 0),
                IsHitTestVisible = false
            };
            badge.Child = new TextBlock
            {
                Text = bucket.Entries.Count.ToString(CultureInfo.InvariantCulture),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            stackBox.Children.Add(badge);
            sp.Children.Add(stackBox);

            // Stack title pill
            Border titlePill = new Border
            {
                Margin = new Thickness(2, 5, 2, 0),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(7, 2, 7, 2),
                Background = dark ? _titlePillDark : _titlePillLight,
                BorderBrush = dark ? _titlePillRimDark : _titlePillRimLight,
                BorderThickness = new Thickness(0.75),
                HorizontalAlignment = HorizontalAlignment.Center,
                MaxWidth = tileW - 4.0
            };
            titlePill.Child = new TextBlock
            {
                Text = bucket.Title,
                FontSize = 11.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center
            };
            sp.Children.Add(titlePill);

            hitCard.Child = sp;

            // Hover fan-out animations
            hitCard.MouseEnter += delegate
            {
                AnimationHelper.AnimateScale(topScale, 1.06, 150);
                AnimateAngle(rotBack2, -10.5, 160);
                AnimateAngle(rotBack1, 9.0, 160);
            };
            hitCard.MouseLeave += delegate
            {
                AnimationHelper.AnimateScale(topScale, 1.0, 150);
                AnimateAngle(rotBack2, -6.5, 160);
                AnimateAngle(rotBack1, 5.5, 160);
            };

            hitCard.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (_expandedPopup != null && _expandedPopup.IsOpen &&
                    string.Equals(_expandedGroupKey, bucket.Title, StringComparison.Ordinal))
                {
                    CloseExpandedStack();
                    return;
                }
                OpenExpandedStack(bucket, hitCard);
            };

            hitCard.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ShowStackMenu(hitCard);
            };

            return hitCard;
        }

        private static void AnimateAngle(RotateTransform rt, double toAngle, double durationMs)
        {
            if (rt == null || rt.IsFrozen) return;
            DoubleAnimation anim = new DoubleAnimation
            {
                To = toAngle,
                Duration = TimeSpan.FromMilliseconds(durationMs),
                EasingFunction = AnimationHelper.DefaultEaseOut
            };
            rt.BeginAnimation(RotateTransform.AngleProperty, anim);
        }

        private static string GetCategorySfIcon(string groupTitle)
        {
            if (groupTitle == "Папки") return "folder";
            if (groupTitle == "Приложения") return "apps";
            if (groupTitle == "Изображения") return "eye";
            if (groupTitle == "Документы" || groupTitle == "PDF") return "note";
            if (groupTitle == "Медиа") return "play";
            if (groupTitle == "Системные") return "desktop";
            if (groupTitle == "Сегодня" || groupTitle == "На этой неделе" || groupTitle == "В этом месяце" || groupTitle == "Ранее") return "clock";
            return "folder";
        }

        // =====================================================================
        // EXPANDED STACK POPUP
        // =====================================================================

        private void OpenExpandedStack(StackGroupBucket bucket, FrameworkElement anchorCard)
        {
            CloseContextMenu();
            CloseExpandedStack();
            if (bucket == null || bucket.Entries == null || bucket.Entries.Count == 0) return;

            Popup popup = new Popup();
            popup.AllowsTransparency = true;
            popup.PlacementTarget = anchorCard;
            popup.Placement = PlacementMode.Left;
            popup.HorizontalOffset = -8;
            popup.VerticalOffset = -10;
            popup.StaysOpen = false;
            popup.PopupAnimation = PopupAnimation.None;

            int cols = bucket.Entries.Count <= 4
                ? Math.Max(2, bucket.Entries.Count)
                : (bucket.Entries.Count <= 9 ? 3 : 4);
            double wrapWidth = cols * 96.0;

            ScaleTransform popScale = new ScaleTransform(1.0, 1.0);
            Border outer = new Border
            {
                Margin = new Thickness(14),
                MinWidth = Math.Max(272.0, wrapWidth + 28.0),
                MaxWidth = 438.0,
                MinHeight = 196.0,
                CornerRadius = new CornerRadius(20),
                Background = LiquidGlassTheme.CreateCardGlassBrush(true),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Effect = _popupShadow,
                Opacity = 0.0,
                RenderTransformOrigin = new Point(1.0, 0.25),
                RenderTransform = popScale,
                Focusable = true
            };

            Grid outerClip = new Grid();
            outerClip.SizeChanged += delegate
            {
                double w = outerClip.ActualWidth;
                double h = outerClip.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), 19.0, 19.0);
                    if (clip.CanFreeze) clip.Freeze();
                    outerClip.Clip = clip;
                }
            };

            Border topSheen = new Border
            {
                Height = 28,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            outerClip.Children.Add(topSheen);

            StackPanel mainStack = new StackPanel
            {
                Margin = new Thickness(12, 11, 12, 12)
            };

            // Header bar
            Grid header = new Grid { Margin = new Thickness(2, 0, 2, 8) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement catIcon = LiquidGlassTheme.CreateSfIcon(GetCategorySfIcon(bucket.Title), 14.0, LiquidGlassTheme.AccentBlueBrush);
            FrameworkElement catFe = catIcon as FrameworkElement;
            if (catFe != null) catFe.Margin = new Thickness(0, 0, 7, 0);
            titleRow.Children.Add(catIcon);

            titleRow.Children.Add(new TextBlock
            {
                Text = bucket.Title,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            });

            Border countPill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            countPill.Child = new TextBlock
            {
                Text = bucket.Entries.Count.ToString(CultureInfo.InvariantCulture),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.SecondaryTextBrush
            };
            titleRow.Children.Add(countPill);

            Grid.SetColumn(titleRow, 0);
            header.Children.Add(titleRow);

            Border closeBtn = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = "Закрыть"
            };
            closeBtn.Child = LiquidGlassTheme.CreateSfIcon("close", 11.0, LiquidGlassTheme.SecondaryTextBrush);
            closeBtn.MouseEnter += delegate { closeBtn.Background = LiquidGlassTheme.CreateHoverPillBrush(); };
            closeBtn.MouseLeave += delegate { closeBtn.Background = Brushes.Transparent; };
            closeBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                CloseExpandedStack();
            };
            Grid.SetColumn(closeBtn, 1);
            header.Children.Add(closeBtn);
            mainStack.Children.Add(header);

            // Divider
            mainStack.Children.Add(new Border
            {
                Height = 1,
                Background = LiquidGlassTheme.DividerBrush,
                Margin = new Thickness(0, 0, 0, 8)
            });

            // Scrollable grid of file tiles
            ScrollViewer sv = new ScrollViewer
            {
                MaxHeight = 356,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            WrapPanel itemsWrap = new WrapPanel
            {
                Width = wrapWidth
            };

            _selectedPopupEntry = bucket.Entries[0];
            _selectedPopupTile = null;

            for (int i = 0; i < bucket.Entries.Count; i++)
            {
                DesktopFileEntry entry = bucket.Entries[i];
                Border itemTile = CreatePopupFileTile(entry, i == 0);
                itemsWrap.Children.Add(itemTile);
            }

            sv.Content = itemsWrap;
            mainStack.Children.Add(sv);

            // Footer hint
            mainStack.Children.Add(new TextBlock
            {
                Text = "Пробел — быстрый просмотр  •  ПКМ — действия",
                FontSize = 10.2,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                Margin = new Thickness(2, 7, 2, 0),
                TextAlignment = TextAlignment.Center
            });

            outerClip.Children.Add(mainStack);

            // Inline overlay layer for item right-click menu (avoids nested Popup capture conflicts)
            _popupItemMenuOverlay = new Grid
            {
                Visibility = Visibility.Collapsed,
                Background = _overlayDimBrush
            };
            _popupItemMenuOverlay.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                HidePopupItemMenu();
            };
            _popupItemMenuOverlay.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                HidePopupItemMenu();
            };
            outerClip.Children.Add(_popupItemMenuOverlay);

            outer.Child = outerClip;
            popup.Child = outer;

            outer.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    if (_popupItemMenuOverlay != null && _popupItemMenuOverlay.Visibility == Visibility.Visible)
                    {
                        HidePopupItemMenu();
                    }
                    else
                    {
                        CloseExpandedStack();
                    }
                    return;
                }
                if (e.Key == Key.Space)
                {
                    e.Handled = true;
                    if (_selectedPopupEntry != null && !string.IsNullOrEmpty(_selectedPopupEntry.FullPath))
                    {
                        string quickLookPath = _selectedPopupEntry.FullPath;
                        CloseExpandedStack();
                        if (ShellController.Instance != null)
                        {
                            ShellController.Instance.ShowQuickLook(quickLookPath);
                        }
                    }
                    return;
                }
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    if (_selectedPopupEntry != null)
                    {
                        DesktopFileEntry toOpen = _selectedPopupEntry;
                        CloseExpandedStack();
                        OpenDesktopEntry(toOpen);
                    }
                }
            };

            popup.Opened += delegate
            {
                try
                {
                    outer.Focus();
                    Keyboard.Focus(outer);
                }
                catch { }
            };

            popup.Closed += delegate
            {
                if (ReferenceEquals(_expandedPopup, popup))
                {
                    _expandedPopup = null;
                    _popupItemMenuOverlay = null;
                    _selectedPopupTile = null;
                    _selectedPopupEntry = null;
                    _expandedGroupKey = "";
                }
            };

            _expandedPopup = popup;
            _expandedGroupKey = bucket.Title;
            popup.IsOpen = true;
            AnimationHelper.SpringPopIn(outer, popScale, 0.90, 200, null);
        }

        private Border CreatePopupFileTile(DesktopFileEntry entry, bool initialSelected)
        {
            Border tile = new Border
            {
                Width = 90,
                Height = 92,
                Margin = new Thickness(3),
                Padding = new Thickness(4, 6, 4, 4),
                CornerRadius = new CornerRadius(12),
                Background = initialSelected ? LiquidGlassTheme.CreateHoverPillBrush() : Brushes.Transparent,
                BorderBrush = initialSelected ? LiquidGlassTheme.AccentBlueBrush : Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = entry.FullPath
            };

            if (initialSelected)
            {
                _selectedPopupTile = tile;
                _selectedPopupEntry = entry;
            }

            StackPanel sp = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top
            };

            bool isImageThumb;
            ImageSource ico = ResolveEntryIcon(entry, out isImageThumb);
            if (ico != null)
            {
                Image img = new Image
                {
                    Source = ico,
                    Width = 44,
                    Height = 44,
                    Stretch = isImageThumb ? Stretch.UniformToFill : Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                if (isImageThumb)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0, 0, 44, 44), 8, 8);
                    if (clip.CanFreeze) clip.Freeze();
                    img.Clip = clip;
                }
                sp.Children.Add(img);
            }
            else
            {
                sp.Children.Add(LiquidGlassTheme.CreateSfIcon(entry.IsFolder ? "folder" : "note", 32.0, LiquidGlassTheme.PrimaryTextBrush));
            }

            sp.Children.Add(new TextBlock
            {
                Text = GetDisplayLabel(entry),
                FontSize = 10.8,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 80,
                MaxHeight = 32,
                Margin = new Thickness(0, 5, 0, 0)
            });

            tile.Child = sp;

            tile.MouseEnter += delegate
            {
                SelectPopupTile(tile, entry);
            };

            tile.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                CloseExpandedStack();
                OpenDesktopEntry(entry);
            };

            tile.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                SelectPopupTile(tile, entry);
                ShowPopupItemMenu(entry);
            };

            return tile;
        }

        private void SelectPopupTile(Border tile, DesktopFileEntry entry)
        {
            if (_selectedPopupTile != null && !ReferenceEquals(_selectedPopupTile, tile))
            {
                _selectedPopupTile.Background = Brushes.Transparent;
                _selectedPopupTile.BorderBrush = Brushes.Transparent;
            }
            _selectedPopupTile = tile;
            _selectedPopupEntry = entry;
            if (tile != null)
            {
                tile.Background = LiquidGlassTheme.CreateHoverPillBrush();
                tile.BorderBrush = LiquidGlassTheme.AccentBlueBrush;
            }
        }

        private void HidePopupItemMenu()
        {
            if (_popupItemMenuOverlay != null)
            {
                _popupItemMenuOverlay.Children.Clear();
                _popupItemMenuOverlay.Visibility = Visibility.Collapsed;
            }
        }

        private void ShowPopupItemMenu(DesktopFileEntry entry)
        {
            if (_popupItemMenuOverlay == null || entry == null) return;
            _popupItemMenuOverlay.Children.Clear();

            ScaleTransform menuScale = new ScaleTransform(1.0, 1.0);
            Border menuCard = new Border
            {
                Width = 226,
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateCardGlassBrush(true),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Effect = _menuShadow,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.0,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = menuScale
            };
            menuCard.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };

            Grid menuClip = new Grid();
            Border sheen = new Border
            {
                Height = 20,
                CornerRadius = new CornerRadius(13, 13, 0, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            menuClip.Children.Add(sheen);

            StackPanel stack = new StackPanel { Margin = new Thickness(5) };
            stack.Children.Add(CreateMenuHeader(GetDisplayLabel(entry), entry.Category));
            stack.Children.Add(CreateMenuSeparator());

            stack.Children.Add(CreateMenuRow("play", "Открыть", false, false, delegate
            {
                HidePopupItemMenu();
                CloseExpandedStack();
                OpenDesktopEntry(entry);
            }));

            stack.Children.Add(CreateMenuRow("eye", "Быстрый просмотр", false, false, delegate
            {
                HidePopupItemMenu();
                CloseExpandedStack();
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.ShowQuickLook(entry.FullPath);
                }
            }));

            stack.Children.Add(CreateMenuRow("folder", "Показать в Проводнике", false, false, delegate
            {
                HidePopupItemMenu();
                CloseExpandedStack();
                ShellController.OpenFileLocation(entry.FullPath);
            }));

            stack.Children.Add(CreateMenuRow("note", "Копировать путь", false, false, delegate
            {
                HidePopupItemMenu();
                try { Clipboard.SetText(entry.FullPath); } catch { }
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.ShowOsd("check", "Путь скопирован", -1.0);
                }
            }));

            stack.Children.Add(CreateMenuSeparator());

            stack.Children.Add(CreateMenuRow("trash", "Удалить в корзину", true, false, delegate
            {
                HidePopupItemMenu();
                bool deleted = MoveToRecycleBin(entry.FullPath);
                if (deleted)
                {
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.RefreshTrashIcon();
                    }
                    RefreshStacks();
                }
            }));

            menuClip.Children.Add(stack);
            menuCard.Child = menuClip;
            _popupItemMenuOverlay.Children.Add(menuCard);
            _popupItemMenuOverlay.Visibility = Visibility.Visible;
            AnimationHelper.SpringPopIn(menuCard, menuScale, 0.90, 160, null);
        }

        // =====================================================================
        // DESKTOP STACKS RIGHT-CLICK MENU
        // =====================================================================

        private void ShowStackMenu(FrameworkElement anchor)
        {
            CloseContextMenu();

            Popup popup = new Popup();
            popup.AllowsTransparency = true;
            popup.PlacementTarget = anchor != null ? anchor : (FrameworkElement)this;
            popup.Placement = PlacementMode.MousePoint;
            popup.StaysOpen = false;
            popup.PopupAnimation = PopupAnimation.None;

            ScaleTransform menuScale = new ScaleTransform(1.0, 1.0);
            Border outer = new Border
            {
                Margin = new Thickness(12),
                MinWidth = 236,
                MaxWidth = 290,
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateCardGlassBrush(true),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Effect = _menuShadow,
                Opacity = 0.0,
                RenderTransformOrigin = new Point(1.0, 0.0),
                RenderTransform = menuScale,
                Focusable = true
            };

            Grid innerGrid = new Grid();
            innerGrid.SizeChanged += delegate
            {
                double w = innerGrid.ActualWidth;
                double h = innerGrid.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), 13.0, 13.0);
                    if (clip.CanFreeze) clip.Freeze();
                    innerGrid.Clip = clip;
                }
            };

            Border sheen = new Border
            {
                Height = 22,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            innerGrid.Children.Add(sheen);

            string groupBy = GetGroupByConfig();
            string sortMode = (ShellController.Instance != null &&
                               ShellController.Instance.Config != null &&
                               !string.IsNullOrEmpty(ShellController.Instance.Config.DesktopSortMode))
                ? ShellController.Instance.Config.DesktopSortMode
                : "Kind";

            StackPanel stack = new StackPanel { Margin = new Thickness(5) };
            stack.Children.Add(CreateMenuHeader("Стопки рабочего стола", GetGroupModeLabel()));
            stack.Children.Add(CreateMenuSeparator());

            // Group by options
            bool isKindGroup = !string.Equals(groupBy, "Date", StringComparison.OrdinalIgnoreCase);
            stack.Children.Add(CreateMenuRow(isKindGroup ? "check" : "apps", "Группировать по типу", false, isKindGroup, delegate
            {
                CloseContextMenu();
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SetDesktopStackGroupBy("Kind");
                }
                RefreshStacks();
            }));
            stack.Children.Add(CreateMenuRow(!isKindGroup ? "check" : "clock", "Группировать по дате", false, !isKindGroup, delegate
            {
                CloseContextMenu();
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SetDesktopStackGroupBy("Date");
                }
                RefreshStacks();
            }));

            stack.Children.Add(CreateMenuSeparator());

            // Desktop sort options
            stack.Children.Add(CreateSortRow("Kind", sortMode, "Сортировать: По типу"));
            stack.Children.Add(CreateSortRow("Name", sortMode, "Сортировать: По имени"));
            stack.Children.Add(CreateSortRow("DateModified", sortMode, "Сортировать: По дате"));
            stack.Children.Add(CreateSortRow("Size", sortMode, "Сортировать: По размеру"));

            stack.Children.Add(CreateMenuRow("desktop", "Упорядочить по сетке", false, false, delegate
            {
                CloseContextMenu();
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.CleanUpDesktop();
                }
            }));

            stack.Children.Add(CreateMenuSeparator());

            stack.Children.Add(CreateMenuRow("refresh", "Обновить стопки", false, false, delegate
            {
                CloseContextMenu();
                RefreshStacks();
            }));

            stack.Children.Add(CreateMenuRow("windows", "Выключить стопки", false, false, delegate
            {
                CloseContextMenu();
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.ToggleDesktopStacks();
                }
            }));

            stack.Children.Add(CreateMenuRow("settings", "Настройки...", false, false, delegate
            {
                CloseContextMenu();
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.ShowLauncherSettings();
                }
            }));

            innerGrid.Children.Add(stack);
            outer.Child = innerGrid;
            popup.Child = outer;
            outer.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    CloseContextMenu();
                }
            };
            popup.Opened += delegate
            {
                try
                {
                    outer.Focus();
                    Keyboard.Focus(outer);
                }
                catch { }
            };
            popup.Closed += delegate
            {
                if (ReferenceEquals(_contextMenuPopup, popup))
                {
                    _contextMenuPopup = null;
                }
            };

            _contextMenuPopup = popup;
            popup.IsOpen = true;
            AnimationHelper.SpringPopIn(outer, menuScale, 0.92, 170, null);
        }

        private FrameworkElement CreateSortRow(string mode, string activeMode, string title)
        {
            bool active = string.Equals(mode, activeMode, StringComparison.OrdinalIgnoreCase);
            return CreateMenuRow(active ? "check" : "chevron-right", title, false, active, delegate
            {
                CloseContextMenu();
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.SortDesktop(mode);
                }
            });
        }

        private static FrameworkElement CreateMenuHeader(string title, string subtitle)
        {
            StackPanel sp = new StackPanel
            {
                Margin = new Thickness(9, 4, 9, 3)
            };
            sp.Children.Add(new TextBlock
            {
                Text = title ?? "",
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (!string.IsNullOrEmpty(subtitle))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = subtitle,
                    FontSize = 10.6,
                    Foreground = LiquidGlassTheme.MutedTextBrush,
                    Margin = new Thickness(0, 1, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            return sp;
        }

        private static FrameworkElement CreateMenuSeparator()
        {
            return new Border
            {
                Height = 1,
                Background = LiquidGlassTheme.DividerBrush,
                Margin = new Thickness(7, 4, 7, 4)
            };
        }

        private static void TintSfIcon(UIElement iconElem, Brush brush)
        {
            Viewbox vb = iconElem as Viewbox;
            if (vb == null) return;
            Canvas canvas = vb.Child as Canvas;
            if (canvas == null) return;
            for (int i = 0; i < canvas.Children.Count; i++)
            {
                WpfPath p = canvas.Children[i] as WpfPath;
                if (p == null) continue;
                if (p.Fill != null) p.Fill = brush;
                if (p.Stroke != null) p.Stroke = brush;
            }
        }

        private static FrameworkElement CreateMenuRow(string sfIconName, string text, bool isDanger, bool isChecked, Action onClick)
        {
            Border row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 6, 10, 6),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };

            StackPanel content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            Brush normalIconBrush = isDanger
                ? _dangerIconBrush
                : (isChecked ? LiquidGlassTheme.AccentBlueBrush : LiquidGlassTheme.SecondaryTextBrush);
            Brush normalTextBrush = isDanger ? _dangerIconBrush : LiquidGlassTheme.PrimaryTextBrush;

            UIElement iconElem = LiquidGlassTheme.CreateSfIcon(sfIconName, 13.0, normalIconBrush);
            FrameworkElement iconFe = iconElem as FrameworkElement;
            if (iconFe != null)
            {
                iconFe.Margin = new Thickness(0, 0, 8, 0);
                iconFe.VerticalAlignment = VerticalAlignment.Center;
            }
            content.Children.Add(iconElem);

            TextBlock label = new TextBlock
            {
                Text = text ?? "",
                FontSize = 12.4,
                FontWeight = isChecked ? FontWeights.SemiBold : FontWeights.Medium,
                Foreground = normalTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 220.0
            };
            content.Children.Add(label);

            row.Child = content;
            row.MouseEnter += delegate
            {
                row.Background = isDanger ? _dangerHoverBrush : LiquidGlassTheme.AccentBlueBrush;
                label.Foreground = Brushes.White;
                TintSfIcon(iconElem, Brushes.White);
            };
            row.MouseLeave += delegate
            {
                row.Background = Brushes.Transparent;
                label.Foreground = normalTextBrush;
                TintSfIcon(iconElem, normalIconBrush);
            };
            row.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return row;
        }

        // =====================================================================
        // FILE ACTIONS, THUMBNAILS & SHELL ICON RESOLUTION
        // =====================================================================

        private static string GetDisplayLabel(DesktopFileEntry entry)
        {
            if (entry == null) return "";
            string name = entry.Name ?? "";
            if (!entry.IsFolder &&
                (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
                 name.EndsWith(".url", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    string stem = IOPath.GetFileNameWithoutExtension(name);
                    if (!string.IsNullOrEmpty(stem)) return stem;
                }
                catch { }
            }
            return name;
        }

        private static void OpenDesktopEntry(DesktopFileEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.FullPath)) return;
            ShellController.RunProcess(entry.FullPath, "");
        }

        private static bool MoveToRecycleBin(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return false;
            try
            {
                if (!File.Exists(fullPath) && !Directory.Exists(fullPath)) return false;
                string pFrom = fullPath + "\0\0";
                ushort flags = (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMATION);
                int rc;
                if (IntPtr.Size == 8)
                {
                    SHFILEOPSTRUCT64 op = new SHFILEOPSTRUCT64();
                    op.hwnd = IntPtr.Zero;
                    op.wFunc = FO_DELETE;
                    op.pFrom = pFrom;
                    op.pTo = null;
                    op.fFlags = flags;
                    rc = SHFileOperation64(ref op);
                    return rc == 0 && !op.fAnyOperationsAborted;
                }
                else
                {
                    SHFILEOPSTRUCT32 op = new SHFILEOPSTRUCT32();
                    op.hwnd = IntPtr.Zero;
                    op.wFunc = FO_DELETE;
                    op.pFrom = pFrom;
                    op.pTo = null;
                    op.fFlags = flags;
                    rc = SHFileOperation32(ref op);
                    return rc == 0 && !op.fAnyOperationsAborted;
                }
            }
            catch
            {
                return false;
            }
        }

        private ImageSource ResolveEntryIcon(DesktopFileEntry entry, out bool isImageThumb)
        {
            isImageThumb = false;
            if (entry == null || string.IsNullOrEmpty(entry.FullPath)) return null;

            string ext = "";
            try { ext = IOPath.GetExtension(entry.FullPath); } catch { ext = ""; }
            bool wantThumb = !entry.IsFolder && !string.IsNullOrEmpty(ext) && _thumbImageExts.Contains(ext);

            string cacheKey = entry.FullPath + "|" + entry.ModifiedUtc.Ticks.ToString(CultureInfo.InvariantCulture) + (wantThumb ? "|t" : "|i");
            ImageSource cached;
            if (_iconCache.TryGetValue(cacheKey, out cached))
            {
                isImageThumb = wantThumb && cached != null;
                return cached;
            }

            ImageSource resolved = null;
            if (wantThumb)
            {
                resolved = TryLoadImageThumbnail(entry.FullPath);
                if (resolved != null)
                {
                    isImageThumb = true;
                }
            }

            if (resolved == null && !entry.IsFolder && ShellController.Instance != null)
            {
                try
                {
                    resolved = ShellController.Instance.ExtractHighResIcon(entry.FullPath, 0);
                }
                catch { }
            }

            if (resolved == null)
            {
                resolved = TryExtractShellIconForPath(entry.FullPath);
            }

            if (resolved == null && ShellController.Instance != null)
            {
                try { resolved = ShellController.Instance.GetIcon("finder.png"); } catch { }
            }

            if (resolved != null)
            {
                if (_iconCache.Count > 180) _iconCache.Clear();
                _iconCache[cacheKey] = resolved;
            }
            return resolved;
        }

        private static ImageSource TryLoadImageThumbnail(string filePath)
        {
            try
            {
                FileInfo fi = new FileInfo(filePath);
                if (!fi.Exists || fi.Length <= 0 || fi.Length > 25L * 1024L * 1024L) return null;

                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 96;
                    bmp.StreamSource = fs;
                    bmp.EndInit();
                    if (bmp.CanFreeze) bmp.Freeze();
                    return bmp;
                }
            }
            catch
            {
                return null;
            }
        }

        private static ImageSource TryExtractShellIconForPath(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return null;
            NativeMethods.IImageList imgList = null;
            IntPtr hIcon = IntPtr.Zero;
            try
            {
                NativeMethods.SHFILEINFO shfi = new NativeMethods.SHFILEINFO();
                IntPtr res = NativeMethods.SHGetFileInfo(
                    fullPath,
                    0,
                    ref shfi,
                    (uint)Marshal.SizeOf(typeof(NativeMethods.SHFILEINFO)),
                    NativeMethods.SHGFI_SYSICONINDEX);

                if (shfi.hIcon != IntPtr.Zero)
                {
                    try { NativeMethods.DestroyIcon(shfi.hIcon); } catch { }
                }

                if (res != IntPtr.Zero && shfi.iIcon >= 0)
                {
                    Guid iid = NativeMethods.IID_IImageList;
                    int hr = NativeMethods.SHGetImageList(NativeMethods.SHIL_EXTRALARGE, ref iid, out imgList);
                    if (hr == 0 && imgList != null)
                    {
                        hr = imgList.GetIcon(shfi.iIcon, NativeMethods.ILD_TRANSPARENT, out hIcon);
                        if (hr == 0 && hIcon != IntPtr.Zero)
                        {
                            BitmapSource bmp = Imaging.CreateBitmapSourceFromHIcon(
                                hIcon,
                                Int32Rect.Empty,
                                BitmapSizeOptions.FromEmptyOptions());
                            if (bmp != null && bmp.CanFreeze) bmp.Freeze();
                            return bmp;
                        }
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
    }
}
