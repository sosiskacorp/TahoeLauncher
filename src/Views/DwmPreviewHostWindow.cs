using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacOSTahoe
{
    /// <summary>
    /// Non-layered borderless host HWND capable of rendering live DwmRegisterThumbnail previews.
    /// AllowsTransparency must remain false because Win32/DWM thumbnails do not composite onto
    /// WS_EX_LAYERED WPF windows.
    /// </summary>
    public class DwmPreviewHostWindow : Window, IThemeRefreshable
    {
        private sealed class ThumbSlot
        {
            public IntPtr TargetHwnd;
            public IntPtr ThumbHandle;
            public Border PreviewRegion;
            public Image FallbackImage;
            public OpenWindowEntry Entry;
        }

        private static readonly Brush _hostBgDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(22, 24, 34));
        private static readonly Brush _hostBgLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(236, 239, 246));
        private static readonly Brush _cardBgDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(32, 35, 48));
        private static readonly Brush _cardBgLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(250, 251, 255));
        private static readonly Brush _cardRimDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(60, 255, 255, 255));
        private static readonly Brush _cardRimLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(46, 18, 24, 38));
        private static readonly Brush _cardHoverRim = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(10, 132, 255));
        private static readonly Brush _closeBgDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(140, 60, 64, 80));
        private static readonly Brush _closeHoverRed = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(255, 69, 58));

        private readonly Border _rootBorder;
        private readonly StackPanel _stripPanel;
        private readonly List<ThumbSlot> _slots = new List<ThumbSlot>();
        private IntPtr _hostHwnd = IntPtr.Zero;
        private bool _clickThrough = false;

        public DwmPreviewHostWindow(bool clickThrough)
        {
            _clickThrough = clickThrough;
            Title = "Tahoe Live Preview";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            FontFamily = LiquidGlassTheme.UiFont;

            _stripPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(8)
            };

            _rootBorder = new Border
            {
                BorderThickness = new Thickness(1),
                Child = _stripPanel
            };
            Content = _rootBorder;
            ApplyThemeVisuals();

            SourceInitialized += OnHostSourceInitialized;
            SizeChanged += OnHostSizeChanged;
            Closed += OnHostClosed;
        }

        private void OnHostSourceInitialized(object sender, EventArgs e)
        {
            WindowInteropHelper helper = new WindowInteropHelper(this);
            _hostHwnd = helper.Handle;
            if (_hostHwnd != IntPtr.Zero)
            {
                int ex = NativeMethods.GetWindowLong(_hostHwnd, NativeMethods.GWL_EXSTYLE);
                int add = NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
                if (_clickThrough) add |= NativeMethods.WS_EX_TRANSPARENT;
                NativeMethods.SetWindowLong(_hostHwnd, NativeMethods.GWL_EXSTYLE, ex | add);
                NativeMethods.ApplyRoundedCorners(_hostHwnd);
            }
            RegisterPendingThumbnails();
        }

        private void OnHostSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (IsVisible) UpdateThumbnailRects();
        }

        private void OnHostClosed(object sender, EventArgs e)
        {
            UnregisterAllThumbnails();
        }

        public void ApplyThemeVisuals()
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            Background = dark ? _hostBgDark : _hostBgLight;
            _rootBorder.Background = dark ? _hostBgDark : _hostBgLight;
            _rootBorder.BorderBrush = dark ? _cardRimDark : _cardRimLight;
        }

        public bool ContainsScreenPoint(int px, int py)
        {
            if (!IsVisible || _hostHwnd == IntPtr.Zero) return false;
            NativeMethods.RECT r;
            if (!NativeMethods.GetWindowRect(_hostHwnd, out r)) return false;
            return px >= r.Left && px <= r.Right && py >= r.Top && py <= r.Bottom;
        }

        public void ShowSinglePreview(IntPtr targetHwnd, double centerXDip, double bottomYDip, string title)
        {
            if (targetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(targetHwnd))
            {
                HidePreview();
                return;
            }

            List<OpenWindowEntry> list = new List<OpenWindowEntry>(1);
            list.Add(new OpenWindowEntry
            {
                Hwnd = targetHwnd,
                WindowTitle = title ?? "",
                IsMinimized = NativeMethods.IsIconic(targetHwnd)
            });

            Rect anchor = new Rect(centerXDip - 1, bottomYDip + 8, 2, 2);
            ShowForWindows(list, anchor, null, null, 280.0, 166.0, false);
        }

        public void ShowForWindows(
            IList<OpenWindowEntry> windows,
            Rect anchorDipRect,
            Action<OpenWindowEntry> onSelect,
            Action<OpenWindowEntry> onClose,
            double cardWidth,
            double cardHeight,
            bool showHeader)
        {
            UnregisterAllThumbnails();
            _stripPanel.Children.Clear();

            if (windows == null || windows.Count == 0)
            {
                HidePreview();
                return;
            }

            int maxCards = Math.Min(windows.Count, 5);
            bool dark = LiquidGlassTheme.IsDarkMode;

            for (int i = 0; i < maxCards; i++)
            {
                OpenWindowEntry entry = windows[i];
                if (entry == null || entry.Hwnd == IntPtr.Zero || !NativeMethods.IsWindow(entry.Hwnd)) continue;

                Border card = new Border
                {
                    Width = cardWidth,
                    Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0),
                    CornerRadius = new CornerRadius(10),
                    Background = dark ? _cardBgDark : _cardBgLight,
                    BorderBrush = dark ? _cardRimDark : _cardRimLight,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(6),
                    Cursor = onSelect != null ? Cursors.Hand : Cursors.Arrow
                };

                Grid cardGrid = new Grid();
                if (showHeader)
                {
                    cardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
                }
                cardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(cardHeight) });

                if (showHeader)
                {
                    Grid header = new Grid { Margin = new Thickness(2, 0, 0, 4) };
                    header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    if (entry.Icon != null)
                    {
                        Image ico = new Image
                        {
                            Width = 14,
                            Height = 14,
                            Source = entry.Icon,
                            Margin = new Thickness(0, 0, 5, 0),
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        RenderOptions.SetBitmapScalingMode(ico, BitmapScalingMode.HighQuality);
                        Grid.SetColumn(ico, 0);
                        header.Children.Add(ico);
                    }

                    string labelText = !string.IsNullOrEmpty(entry.WindowTitle) ? entry.WindowTitle : entry.AppTitle;
                    TextBlock titleTb = new TextBlock
                    {
                        Text = labelText ?? "",
                        FontSize = 11.0,
                        FontWeight = FontWeights.Medium,
                        Foreground = LiquidGlassTheme.PrimaryTextBrush,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 6, 0)
                    };
                    Grid.SetColumn(titleTb, 1);
                    header.Children.Add(titleTb);

                    if (onClose != null)
                    {
                        OpenWindowEntry capturedClose = entry;
                        Border closeBtn = new Border
                        {
                            Width = 18,
                            Height = 18,
                            CornerRadius = new CornerRadius(9),
                            Background = _closeBgDark,
                            Cursor = Cursors.Hand,
                            VerticalAlignment = VerticalAlignment.Center,
                            Child = new TextBlock
                            {
                                Text = "\u00D7",
                                FontSize = 12,
                                FontWeight = FontWeights.Bold,
                                Foreground = Brushes.White,
                                HorizontalAlignment = HorizontalAlignment.Center,
                                VerticalAlignment = VerticalAlignment.Center,
                                Margin = new Thickness(0, -1, 0, 0)
                            }
                        };
                        closeBtn.MouseEnter += delegate { closeBtn.Background = _closeHoverRed; };
                        closeBtn.MouseLeave += delegate { closeBtn.Background = _closeBgDark; };
                        closeBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                        {
                            e.Handled = true;
                            onClose(capturedClose);
                        };
                        Grid.SetColumn(closeBtn, 2);
                        header.Children.Add(closeBtn);
                    }

                    Grid.SetRow(header, 0);
                    cardGrid.Children.Add(header);
                }

                Border previewRegion = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Background = dark ? _hostBgDark : _hostBgLight,
                    ClipToBounds = true
                };
                Image fallbackImg = new Image
                {
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(fallbackImg, BitmapScalingMode.HighQuality);
                previewRegion.Child = fallbackImg;

                Grid.SetRow(previewRegion, showHeader ? 1 : 0);
                cardGrid.Children.Add(previewRegion);

                card.Child = cardGrid;

                if (onSelect != null)
                {
                    OpenWindowEntry capturedEntry = entry;
                    Brush idleRim = dark ? _cardRimDark : _cardRimLight;
                    card.MouseEnter += delegate { card.BorderBrush = _cardHoverRim; };
                    card.MouseLeave += delegate { card.BorderBrush = idleRim; };
                    card.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                    {
                        e.Handled = true;
                        onSelect(capturedEntry);
                    };
                }

                _stripPanel.Children.Add(card);
                _slots.Add(new ThumbSlot
                {
                    TargetHwnd = entry.Hwnd,
                    ThumbHandle = IntPtr.Zero,
                    PreviewRegion = previewRegion,
                    FallbackImage = fallbackImg,
                    Entry = entry
                });
            }

            if (_slots.Count == 0)
            {
                HidePreview();
                return;
            }

            double totalW = 18.0 + _slots.Count * (cardWidth + 14.0) + Math.Max(0, _slots.Count - 1) * 8.0;
            double totalH = 18.0 + cardHeight + 14.0 + (showHeader ? 24.0 : 0.0);
            Width = totalW;
            Height = totalH;

            ScreenInfo mon = ScreenHelper.GetMonitorFromDipRect(anchorDipRect);
            double monLeft = mon.BoundsDip.Left;
            double monTop = mon.BoundsDip.Top;
            double monRight = mon.BoundsDip.Right;
            double anchorCenterX = anchorDipRect.Left + anchorDipRect.Width / 2.0;
            double targetLeft = anchorCenterX - totalW / 2.0;
            double targetTop = anchorDipRect.Top - totalH - 10.0;

            if (targetLeft < monLeft + 8.0) targetLeft = monLeft + 8.0;
            if (targetLeft + totalW > monRight - 8.0) targetLeft = monRight - totalW - 8.0;
            if (targetTop < monTop + 32.0) targetTop = monTop + 32.0;

            Left = targetLeft;
            Top = targetTop;

            if (!IsVisible) Show();
            UpdateLayout();
            RegisterPendingThumbnails();
            UpdateThumbnailRects();
        }

        public void HidePreview()
        {
            UnregisterAllThumbnails();
            _stripPanel.Children.Clear();
            if (IsVisible) Hide();
        }

        private void RegisterPendingThumbnails()
        {
            if (_hostHwnd == IntPtr.Zero) return;
            for (int i = 0; i < _slots.Count; i++)
            {
                ThumbSlot slot = _slots[i];
                if (slot.ThumbHandle != IntPtr.Zero) continue;
                if (slot.TargetHwnd == IntPtr.Zero || !NativeMethods.IsWindow(slot.TargetHwnd)) continue;

                bool useFallback = NativeMethods.IsIconic(slot.TargetHwnd) || !NativeMethods.IsWindowVisible(slot.TargetHwnd);
                if (!useFallback)
                {
                    IntPtr hThumb;
                    int hr = NativeMethods.DwmRegisterThumbnail(_hostHwnd, slot.TargetHwnd, out hThumb);
                    if (hr == 0 && hThumb != IntPtr.Zero)
                    {
                        NativeMethods.PSIZE srcSize;
                        int szHr = NativeMethods.DwmQueryThumbnailSourceSize(hThumb, out srcSize);
                        if (szHr == 0 && srcSize.x > 0 && srcSize.y > 0)
                        {
                            slot.ThumbHandle = hThumb;
                            slot.FallbackImage.Source = null;
                            continue;
                        }
                        NativeMethods.DwmUnregisterThumbnail(hThumb);
                    }
                }

                BitmapSource snap = WindowThumbnailHelper.CaptureWindowSnapshot(slot.TargetHwnd, 280, 166);
                if (snap != null)
                {
                    slot.FallbackImage.Source = snap;
                }
                else if (slot.Entry != null && slot.Entry.Icon != null)
                {
                    slot.FallbackImage.Width = 56;
                    slot.FallbackImage.Height = 56;
                    slot.FallbackImage.Source = slot.Entry.Icon;
                }
            }
        }

        private void UpdateThumbnailRects()
        {
            if (_hostHwnd == IntPtr.Zero || !IsVisible) return;
            double dpi = NativeMethods.GetDpiScale(this);
            if (dpi <= 0.1) dpi = 1.0;
            double dpiX = dpi;
            double dpiY = dpi;

            for (int i = 0; i < _slots.Count; i++)
            {
                ThumbSlot slot = _slots[i];
                if (slot.ThumbHandle == IntPtr.Zero || slot.PreviewRegion == null) continue;
                try
                {
                    double rw = slot.PreviewRegion.ActualWidth;
                    double rh = slot.PreviewRegion.ActualHeight;
                    if (rw <= 2.0 || rh <= 2.0) continue;

                    Point originDip = slot.PreviewRegion.TranslatePoint(new Point(0, 0), this);
                    int destLeft = (int)Math.Round(originDip.X * dpiX);
                    int destTop = (int)Math.Round(originDip.Y * dpiY);
                    int destW = (int)Math.Round(rw * dpiX);
                    int destH = (int)Math.Round(rh * dpiY);

                    NativeMethods.PSIZE srcSize;
                    if (NativeMethods.DwmQueryThumbnailSourceSize(slot.ThumbHandle, out srcSize) == 0 && srcSize.x > 0 && srcSize.y > 0)
                    {
                        double scale = Math.Min((double)destW / srcSize.x, (double)destH / srcSize.y);
                        int fitW = Math.Max(1, (int)Math.Round(srcSize.x * scale));
                        int fitH = Math.Max(1, (int)Math.Round(srcSize.y * scale));
                        destLeft += (destW - fitW) / 2;
                        destTop += (destH - fitH) / 2;
                        destW = fitW;
                        destH = fitH;
                    }

                    NativeMethods.DWM_THUMBNAIL_PROPERTIES props = new NativeMethods.DWM_THUMBNAIL_PROPERTIES();
                    props.dwFlags = NativeMethods.DWM_TNP_RECTDESTINATION |
                                    NativeMethods.DWM_TNP_VISIBLE |
                                    NativeMethods.DWM_TNP_OPACITY |
                                    NativeMethods.DWM_TNP_SOURCECLIENTAREAONLY;
                    props.rcDestination = new NativeMethods.RECT
                    {
                        Left = destLeft,
                        Top = destTop,
                        Right = destLeft + destW,
                        Bottom = destTop + destH
                    };
                    props.opacity = 255;
                    props.fVisible = true;
                    props.fSourceClientAreaOnly = false;
                    NativeMethods.DwmUpdateThumbnailProperties(slot.ThumbHandle, ref props);
                }
                catch { }
            }
        }

        private void UnregisterAllThumbnails()
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].ThumbHandle != IntPtr.Zero)
                {
                    try { NativeMethods.DwmUnregisterThumbnail(_slots[i].ThumbHandle); } catch { }
                    _slots[i].ThumbHandle = IntPtr.Zero;
                }
            }
            _slots.Clear();
        }
    }
}
