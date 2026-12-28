using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacOSTahoe
{
    public class AppSwitcherWindow : Window, IThemeRefreshable
    {
        private const double CapsuleRadius = 24.0;

        private static readonly Brush _selectionPillDarkBg = LiquidGlassTheme.CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(64, 255, 255, 255), 0.0),
            new GradientStop(Color.FromArgb(36, 235, 244, 255), 1.0));
        private static readonly Brush _selectionPillDarkBorder = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(148, 255, 255, 255));

        private static readonly Brush _selectionPillLightBg = LiquidGlassTheme.CreateFrozenLinearBrush(
            new Point(0, 0), new Point(0, 1),
            new GradientStop(Color.FromArgb(36, 18, 26, 44), 0.0),
            new GradientStop(Color.FromArgb(20, 18, 26, 44), 1.0));
        private static readonly Brush _selectionPillLightBorder = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(92, 10, 132, 255));

        private static readonly Brush _hintsBgDark = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(34, 255, 255, 255));
        private static readonly Brush _hintsBgLight = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(22, 18, 26, 44));

        private static readonly Brush _badgeRimBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromArgb(165, 255, 255, 255));
        private static readonly DropShadowEffect _cardShadow = LiquidGlassTheme.CreateSoftShadow(36.0, 10.0, 0.46);
        private static readonly DropShadowEffect _iconShadow = LiquidGlassTheme.CreateSoftShadow(10.0, 3.0, 0.34);
        private static readonly DropShadowEffect _badgeShadow = LiquidGlassTheme.CreateSoftShadow(6.0, 2.0, 0.36);

        private StackPanel _iconsStack;
        private TextBlock _appNameText;
        private Border _glassCard;
        private Grid _capsuleInner;
        private Border _sheenOverlay;
        private Border _hintsBar;
        private TextBlock _hintsText;
        private ScaleTransform _scaleTransform;

        private bool _isClosing = false;
        private bool _windowMode = false;
        private bool _holdAltToCommit = false;
        private DispatcherTimer _altReleaseWatchdog;
        private List<OpenWindowEntry> _apps = new List<OpenWindowEntry>();
        private List<int> _windowCounts = new List<int>();
        private List<Border> _itemCards = new List<Border>();
        private List<Border> _selectionPills = new List<Border>();
        private List<ScaleTransform> _iconScales = new List<ScaleTransform>();
        private int _selectedIndex = 0;
        private int _hideToken = 0;
        private DateTime _shownAt = DateTime.MinValue;
        private DwmPreviewHostWindow _livePreviewHost;

        /// <summary>
        /// Thread-safe mirror of IsVisible. The keyboard hook runs off the UI thread and must
        /// not touch dependency properties, so it reads this flag instead.
        /// </summary>
        public static volatile bool Active;

        /// <summary>Environment.TickCount of the last time the panel went away; used by the hook
        /// to swallow the matching Tab key-up so the target app never sees a stray Tab.</summary>
        private static volatile int _lastClosedTick = 0;
        private static volatile bool _hasClosedOnce = false;

        public static bool UsedWithin(int milliseconds)
        {
            if (!_hasClosedOnce) return false;
            return unchecked((uint)(Environment.TickCount - _lastClosedTick)) < (uint)milliseconds;
        }

        private static void MarkClosed()
        {
            _lastClosedTick = Environment.TickCount;
            _hasClosedOnce = true;
        }

        public AppSwitcherWindow()
        {
            Title = "Command + Tab";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;
            SizeToContent = SizeToContent.WidthAndHeight;

            BuildUI();

            Visibility = Visibility.Collapsed;

            IsVisibleChanged += delegate
            {
                Active = IsVisible;
                if (!IsVisible && _livePreviewHost != null) _livePreviewHost.HidePreview();
            };

            Closed += delegate
            {
                if (_livePreviewHost != null)
                {
                    try { _livePreviewHost.Close(); } catch { }
                    _livePreviewHost = null;
                }
            };

            Closing += delegate(object s, CancelEventArgs e)
            {
                if (ShellController.Instance != null && !ShellController.Instance.IsCleanShutdown)
                {
                    e.Cancel = true;
                    HideAnimated(null);
                }
            };

            SourceInitialized += delegate
            {
                // Allow activation while still hiding from taskbar/native Alt+Tab via WS_EX_TOOLWINDOW,
                // so Activate() grants foreground permission for reliable handoff to the target window.
                NativeMethods.MakeToolWindow(this, false);
                // Do not call EnableBlur here: in WPF with AllowsTransparency=true, DWM EnableBlur
                // produces an opaque black rectangle around transparent rounded corners.
            };

            _altReleaseWatchdog = new DispatcherTimer(
                TimeSpan.FromMilliseconds(80),
                DispatcherPriority.Background,
                OnAltWatchdogTick,
                Dispatcher);
            _altReleaseWatchdog.Stop();

            Deactivated += delegate
            {
                if (!IsVisible) return;
                // Activation handshakes right after Show() must not close the panel;
                // clicking outside cancels without yanking focus away from the clicked window.
                if ((DateTime.UtcNow - _shownAt).TotalMilliseconds < 250.0) return;
                Cancel();
            };
        }

        private void BuildUI()
        {
            _scaleTransform = new ScaleTransform(1.0, 1.0);

            _glassCard = new Border
            {
                CornerRadius = new CornerRadius(CapsuleRadius),
                Background = LiquidGlassTheme.CreateCardGlassBrush(true),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(36), // Margin prevents drop shadow clipping
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _scaleTransform,
                Effect = _cardShadow
            };

            _capsuleInner = new Grid();
            _capsuleInner.SizeChanged += delegate
            {
                double w = _capsuleInner.ActualWidth;
                double h = _capsuleInner.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), CapsuleRadius - 1.0, CapsuleRadius - 1.0);
                    if (clip.CanFreeze) clip.Freeze();
                    _capsuleInner.Clip = clip;
                }
            };

            _sheenOverlay = new Border
            {
                Height = 32.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            _capsuleInner.Children.Add(_sheenOverlay);

            StackPanel root = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(18, 16, 18, 13)
            };

            ScrollViewer sv = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalAlignment = HorizontalAlignment.Center,
                MaxWidth = Math.Max(320, SystemParameters.PrimaryScreenWidth - 120)
            };

            _iconsStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            sv.Content = _iconsStack;
            root.Children.Add(sv);

            _appNameText = new TextBlock
            {
                Text = "",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 9, 0, 0),
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = Math.Max(300, SystemParameters.PrimaryScreenWidth - 180)
            };
            root.Children.Add(_appNameText);

            _hintsBar = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 4, 12, 4),
                Margin = new Thickness(0, 8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false
            };

            _hintsText = new TextBlock
            {
                Text = "Tab / → вперед · ← назад · Q закрыть · H скрыть · Enter открыть · Esc отмена",
                FontSize = 11.0,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = Math.Max(300, SystemParameters.PrimaryScreenWidth - 160)
            };
            _hintsBar.Child = _hintsText;
            root.Children.Add(_hintsBar);

            _capsuleInner.Children.Add(root);
            _glassCard.Child = _capsuleInner;
            Content = _glassCard;

            ApplyThemeVisuals();
        }

        public void ApplyThemeVisuals()
        {
            bool dark = LiquidGlassTheme.IsDarkMode;
            if (_glassCard != null)
            {
                _glassCard.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
                _glassCard.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            }
            if (_sheenOverlay != null)
            {
                _sheenOverlay.Background = LiquidGlassTheme.CreateTopSheenBrush();
            }
            if (_appNameText != null)
            {
                _appNameText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            }
            if (_hintsBar != null)
            {
                _hintsBar.Background = dark ? _hintsBgDark : _hintsBgLight;
                _hintsBar.BorderBrush = LiquidGlassTheme.DividerBrush;
            }
            if (_hintsText != null)
            {
                _hintsText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            }

            Brush pillBg = dark ? _selectionPillDarkBg : _selectionPillLightBg;
            Brush pillBorder = dark ? _selectionPillDarkBorder : _selectionPillLightBorder;
            for (int i = 0; i < _selectionPills.Count; i++)
            {
                _selectionPills[i].Background = pillBg;
                _selectionPills[i].BorderBrush = pillBorder;
            }
        }

        private static bool IsAnyAltDown()
        {
            return ((NativeMethods.GetAsyncKeyState(0x12) & 0x8000) != 0) ||
                   ((NativeMethods.GetAsyncKeyState(0xA4) & 0x8000) != 0) ||
                   ((NativeMethods.GetAsyncKeyState(0xA5) & 0x8000) != 0);
        }

        private void StartAltWatchdog()
        {
            if (_altReleaseWatchdog != null) _altReleaseWatchdog.Start();
        }

        private void StopAltWatchdog()
        {
            if (_altReleaseWatchdog != null) _altReleaseWatchdog.Stop();
        }

        private void OnAltWatchdogTick(object sender, EventArgs e)
        {
            if (!IsVisible || _isClosing || !_holdAltToCommit)
            {
                StopAltWatchdog();
                return;
            }
            if (!IsAnyAltDown())
            {
                CommitSelection();
            }
        }

        public void ShowAndStep(bool backward)
        {
            ShowAndStep(backward, false);
        }

        public void ShowAndStep(bool backward, bool holdAltToCommit)
        {
            bool startNewSession = !IsVisible || _isClosing;

            if (_isClosing)
            {
                _hideToken++;
                _isClosing = false;
                _shownAt = DateTime.UtcNow;
                _glassCard.BeginAnimation(UIElement.OpacityProperty, null);
                _glassCard.Opacity = 1.0;
                _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                _scaleTransform.ScaleX = 1.0;
                _scaleTransform.ScaleY = 1.0;
            }

            if (startNewSession)
            {
                if (ShellController.Instance == null)
                {
                    Active = false;
                    return;
                }

                List<OpenWindowEntry> allWins = ShellController.Instance.GetOpenApplicationWindows();
                List<OpenWindowEntry> raw = ShellController.Instance.GetOpenAppsForSwitcher(allWins);
                if (raw.Count == 0)
                {
                    Active = false;
                    return;
                }

                Dictionary<string, int> titleCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < allWins.Count; i++)
                {
                    string key = allWins[i].AppTitle ?? "";
                    int cnt;
                    if (titleCounts.TryGetValue(key, out cnt)) titleCounts[key] = cnt + 1;
                    else titleCounts[key] = 1;
                }

                // Order by MRU recency FIRST so deduplicating by AppTitle keeps the most
                // recently used process instance when multiple processes share a name.
                raw = OrderByRecency(raw);

                List<OpenWindowEntry> unique = new List<OpenWindowEntry>();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < raw.Count; i++)
                {
                    string key = raw[i].AppTitle;
                    if (!seen.Contains(key))
                    {
                        seen.Add(key);
                        unique.Add(raw[i]);
                    }
                }

                _windowCounts.Clear();
                if (unique.Count <= 1)
                {
                    if (allWins.Count >= 2)
                    {
                        _apps = allWins;
                        _windowMode = true;
                        for (int i = 0; i < _apps.Count; i++) _windowCounts.Add(1);
                    }
                    else
                    {
                        _apps = unique;
                        _windowMode = false;
                        for (int i = 0; i < _apps.Count; i++)
                        {
                            int c;
                            _windowCounts.Add(titleCounts.TryGetValue(_apps[i].AppTitle ?? "", out c) ? c : 1);
                        }
                    }
                }
                else
                {
                    _apps = unique;
                    _windowMode = false;
                    for (int i = 0; i < _apps.Count; i++)
                    {
                        int c;
                        _windowCounts.Add(titleCounts.TryGetValue(_apps[i].AppTitle ?? "", out c) ? c : 1);
                    }
                }

                ApplyThemeVisuals();
                RebuildVisuals();

                _selectedIndex = PickDefaultSelection(backward);
                HighlightSelection(false);

                _holdAltToCommit = holdAltToCommit;
                _isClosing = false;
                _shownAt = DateTime.UtcNow;
                Active = true;
                _glassCard.Opacity = 0.0;
                _scaleTransform.ScaleX = 0.90;
                _scaleTransform.ScaleY = 0.90;
                Show();
                Activate();
                UpdateLayout();
                ScreenInfo mon = ScreenHelper.GetActiveMonitor();
                Left = mon.BoundsDip.Left + (mon.BoundsDip.Width - ActualWidth) / 2.0;
                Top = mon.BoundsDip.Top + (mon.BoundsDip.Height - ActualHeight) / 2.0;
                AnimationHelper.SpringPopIn(_glassCard, _scaleTransform, 0.90, 200, null);

                if (_holdAltToCommit) StartAltWatchdog();
                else StopAltWatchdog();
            }
            else
            {
                if (_apps.Count == 0) return;
                if (holdAltToCommit)
                {
                    _holdAltToCommit = true;
                    StartAltWatchdog();
                }
                if (!backward)
                {
                    _selectedIndex = (_selectedIndex + 1) % _apps.Count;
                }
                else
                {
                    _selectedIndex = (_selectedIndex - 1 + _apps.Count) % _apps.Count;
                }
                HighlightSelection(true);
            }
        }

        /// <summary>
        /// Most recently used first. The window list arrives in z-order, which is only a rough
        /// approximation of usage (topmost windows, UWP frames and overlays break it), so the
        /// shell's foreground history decides the order the icons are shown in.
        /// </summary>
        private static List<OpenWindowEntry> OrderByRecency(List<OpenWindowEntry> apps)
        {
            List<KeyValuePair<long, OpenWindowEntry>> keyed = new List<KeyValuePair<long, OpenWindowEntry>>();
            for (int i = 0; i < apps.Count; i++)
            {
                int rank = ShellController.Instance != null ? ShellController.Instance.GetAppRecencyRank(apps[i].Pid) : int.MaxValue;
                if (rank < 0) rank = int.MaxValue;
                if (rank > 60000) rank = 60000;
                keyed.Add(new KeyValuePair<long, OpenWindowEntry>(((long)rank << 16) + i, apps[i]));
            }
            keyed.Sort(delegate(KeyValuePair<long, OpenWindowEntry> a, KeyValuePair<long, OpenWindowEntry> b)
            {
                return a.Key.CompareTo(b.Key);
            });

            List<OpenWindowEntry> ordered = new List<OpenWindowEntry>(keyed.Count);
            for (int i = 0; i < keyed.Count; i++) ordered.Add(keyed[i].Value);
            return ordered;
        }

        /// <summary>
        /// Picks the initial target entry when opening the switcher: next app/window when stepping
        /// forward (Alt+Tab), or previous/last entry when stepping backward (Alt+Shift+Tab).
        /// </summary>
        private int PickDefaultSelection(bool backward)
        {
            if (_apps.Count <= 1) return 0;

            uint fgPid = 0;
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                NativeMethods.GetWindowThreadProcessId(fg, out fgPid);
            }
            if (fg == IntPtr.Zero || (ShellController.Instance != null && fgPid == ShellController.Instance.SelfPid))
            {
                IntPtr lastExt = ShellController.Instance != null ? ShellController.Instance.LastExternalForegroundHwnd : IntPtr.Zero;
                if (lastExt != IntPtr.Zero && NativeMethods.IsWindow(lastExt))
                {
                    fg = lastExt;
                }
                else
                {
                    fg = IntPtr.Zero;
                }
            }

            if (fg != IntPtr.Zero && NativeMethods.IsDesktopWindow(fg))
            {
                fg = IntPtr.Zero;
                fgPid = 0;
            }
            else if (fg != IntPtr.Zero && NativeMethods.IsWindow(fg))
            {
                NativeMethods.GetWindowThreadProcessId(fg, out fgPid);
                fgPid = ShellController.ResolveHostedAppPid(fg, fgPid, NativeMethods.GetClassNameSafe(fg));
            }
            else
            {
                fgPid = 0;
            }

            int currentIdx = -1;
            if (fg != IntPtr.Zero)
            {
                for (int i = 0; i < _apps.Count; i++)
                {
                    if (_apps[i].Hwnd == fg)
                    {
                        currentIdx = i;
                        break;
                    }
                }
            }
            if (currentIdx < 0 && !_windowMode && fgPid != 0)
            {
                for (int i = 0; i < _apps.Count; i++)
                {
                    if (_apps[i].Pid == fgPid)
                    {
                        currentIdx = i;
                        break;
                    }
                }
            }

            if (backward)
            {
                return currentIdx >= 0 ? (currentIdx - 1 + _apps.Count) % _apps.Count : (_apps.Count - 1);
            }
            return currentIdx >= 0 ? (currentIdx + 1) % _apps.Count : 0;
        }

        private void RebuildVisuals()
        {
            _iconsStack.Children.Clear();
            _itemCards.Clear();
            _selectionPills.Clear();
            _iconScales.Clear();

            bool dark = LiquidGlassTheme.IsDarkMode;
            Brush pillBg = dark ? _selectionPillDarkBg : _selectionPillLightBg;
            Brush pillBorder = dark ? _selectionPillDarkBorder : _selectionPillLightBorder;

            for (int i = 0; i < _apps.Count; i++)
            {
                int idx = i;
                OpenWindowEntry app = _apps[i];
                int winCount = (i < _windowCounts.Count) ? _windowCounts[i] : 1;

                Border card = new Border
                {
                    Width = 76,
                    Height = 76,
                    CornerRadius = new CornerRadius(16),
                    Background = Brushes.Transparent,
                    Margin = new Thickness(4, 2, 4, 2),
                    Cursor = Cursors.Hand
                };

                Grid cardGrid = new Grid();

                Border pill = new Border
                {
                    CornerRadius = new CornerRadius(16),
                    Background = pillBg,
                    BorderBrush = pillBorder,
                    BorderThickness = new Thickness(1),
                    Opacity = 0.0,
                    IsHitTestVisible = false
                };
                cardGrid.Children.Add(pill);

                ScaleTransform iconScale = new ScaleTransform(1.0, 1.0);
                Image iconImg = new Image
                {
                    Width = 50,
                    Height = 50,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = iconScale,
                    Effect = _iconShadow
                };
                RenderOptions.SetBitmapScalingMode(iconImg, BitmapScalingMode.HighQuality);
                iconImg.Source = app.Icon != null
                    ? app.Icon
                    : (ShellController.Instance != null ? ShellController.Instance.DefaultAppIcon : null);
                cardGrid.Children.Add(iconImg);

                if (!_windowMode && winCount > 1)
                {
                    Border countBadge = new Border
                    {
                        MinWidth = 18,
                        Height = 18,
                        CornerRadius = new CornerRadius(9),
                        Padding = new Thickness(5, 0, 5, 0),
                        Background = LiquidGlassTheme.CreateAccentGradientBrush(),
                        BorderBrush = _badgeRimBrush,
                        BorderThickness = new Thickness(0.85),
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(0, 5, 5, 0),
                        Effect = _badgeShadow,
                        IsHitTestVisible = false
                    };
                    countBadge.Child = new TextBlock
                    {
                        Text = winCount.ToString(CultureInfo.InvariantCulture),
                        FontSize = 10.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    cardGrid.Children.Add(countBadge);
                }

                card.Child = cardGrid;

                card.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    _selectedIndex = idx;
                    HighlightSelection(false);
                    CommitSelection();
                };

                _itemCards.Add(card);
                _selectionPills.Add(pill);
                _iconScales.Add(iconScale);
                _iconsStack.Children.Add(card);
            }
        }

        private void HighlightSelection(bool animate)
        {
            if (_selectedIndex < 0 || _selectedIndex >= _apps.Count) return;

            for (int i = 0; i < _itemCards.Count; i++)
            {
                bool isSelected = (i == _selectedIndex);
                double targetOpacity = isSelected ? 1.0 : 0.0;
                double targetScale = isSelected ? 1.10 : 1.0;

                if (animate)
                {
                    if (i < _selectionPills.Count)
                    {
                        AnimationHelper.AnimateOpacity(_selectionPills[i], targetOpacity, 110);
                    }
                    if (i < _iconScales.Count)
                    {
                        AnimationHelper.AnimateScale(_iconScales[i], targetScale, 130);
                    }
                }
                else
                {
                    if (i < _selectionPills.Count)
                    {
                        _selectionPills[i].BeginAnimation(UIElement.OpacityProperty, null);
                        _selectionPills[i].Opacity = targetOpacity;
                    }
                    if (i < _iconScales.Count)
                    {
                        _iconScales[i].BeginAnimation(ScaleTransform.ScaleXProperty, null);
                        _iconScales[i].BeginAnimation(ScaleTransform.ScaleYProperty, null);
                        _iconScales[i].ScaleX = targetScale;
                        _iconScales[i].ScaleY = targetScale;
                    }
                }
            }

            _appNameText.Text = (_windowMode && !string.IsNullOrEmpty(_apps[_selectedIndex].WindowTitle))
                ? _apps[_selectedIndex].WindowTitle
                : _apps[_selectedIndex].AppTitle;
            if (_selectedIndex >= 0 && _selectedIndex < _itemCards.Count)
            {
                try { _itemCards[_selectedIndex].BringIntoView(); } catch { }
            }
            UpdateLivePreviewForSelected();
        }

        private void UpdateLivePreviewForSelected()
        {
            if (!IsVisible || _isClosing || _apps.Count == 0 || _selectedIndex < 0 || _selectedIndex >= _apps.Count)
            {
                if (_livePreviewHost != null) _livePreviewHost.HidePreview();
                return;
            }
            OpenWindowEntry sel = _apps[_selectedIndex];
            if (sel == null || sel.Hwnd == IntPtr.Zero || !NativeMethods.IsWindow(sel.Hwnd))
            {
                if (_livePreviewHost != null) _livePreviewHost.HidePreview();
                return;
            }
            if (_livePreviewHost == null)
            {
                _livePreviewHost = new DwmPreviewHostWindow(true);
            }
            double w = ActualWidth > 10 ? ActualWidth : (DesiredSize.Width > 10 ? DesiredSize.Width : 300.0);
            _livePreviewHost.ShowSinglePreview(sel.Hwnd, Left + w / 2.0, Top, sel.WindowTitle);
        }

        public void HideAnimated(Action onCompleted = null)
        {
            if (_isClosing || !IsVisible) return;
            Active = false;
            _holdAltToCommit = false;
            StopAltWatchdog();
            if (_livePreviewHost != null) _livePreviewHost.HidePreview();
            _isClosing = true;
            int token = ++_hideToken;
            AnimationHelper.ScaleAndFadeOut(_glassCard, _scaleTransform, 0.94, 120, delegate
            {
                // A newer Alt+Tab reopened the panel: this close is obsolete.
                if (token != _hideToken) return;
                Hide();
                _isClosing = false;
                MarkClosed();
                if (onCompleted != null) onCompleted();
            });
        }

        public void CommitSelection()
        {
            if (!IsVisible || _isClosing) return;

            _hideToken++;
            _glassCard.BeginAnimation(UIElement.OpacityProperty, null);
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);

            Active = false;
            _isClosing = false;
            _holdAltToCommit = false;
            StopAltWatchdog();

            if (_apps.Count == 0 || _selectedIndex < 0 || _selectedIndex >= _apps.Count)
            {
                Hide();
                MarkClosed();
                return;
            }

            OpenWindowEntry selected = _apps[_selectedIndex];
            IntPtr targetHwnd = selected.Hwnd;

            // Hide the HUD BEFORE activating the target window so there is zero 120 ms topmost
            // overlap and the keyboard hook stops intercepting Q/H/arrows/Esc immediately.
            if (_livePreviewHost != null) _livePreviewHost.HidePreview();
            Hide();
            MarkClosed();

            if (targetHwnd != IntPtr.Zero && NativeMethods.IsWindow(targetHwnd))
            {
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.RevealWindowForActivation(targetHwnd);
                }
                NativeMethods.ForceForegroundWindow(targetHwnd);
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.NoteWindowActivated(selected.Pid, targetHwnd);
                }
            }
            else if (ShellController.Instance != null)
            {
                ShellController.Instance.NoteAppUsed(selected.Pid);
            }
        }

        public void QuitSelectedApp()
        {
            if (!IsVisible || _selectedIndex < 0 || _selectedIndex >= _apps.Count) return;
            OpenWindowEntry target = _apps[_selectedIndex];
            if (target.Hwnd != IntPtr.Zero && NativeMethods.IsWindow(target.Hwnd))
            {
                NativeMethods.PostMessage(target.Hwnd, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
            }

            _apps.RemoveAt(_selectedIndex);
            if (_selectedIndex < _windowCounts.Count) _windowCounts.RemoveAt(_selectedIndex);
            if (_apps.Count == 0)
            {
                Active = false;
                _holdAltToCommit = false;
                StopAltWatchdog();
                Hide();
                MarkClosed();
                return;
            }

            if (_selectedIndex >= _apps.Count) _selectedIndex = _apps.Count - 1;
            RebuildVisuals();
            HighlightSelection(false);
            UpdateLayout();
            ScreenInfo mon = ScreenHelper.GetActiveMonitor();
            Left = mon.BoundsDip.Left + (mon.BoundsDip.Width - ActualWidth) / 2.0;
            Top = mon.BoundsDip.Top + (mon.BoundsDip.Height - ActualHeight) / 2.0;
        }

        public void HideSelectedApp()
        {
            if (!IsVisible || _selectedIndex < 0 || _selectedIndex >= _apps.Count) return;
            _hideToken++;
            _glassCard.BeginAnimation(UIElement.OpacityProperty, null);
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _isClosing = false;
            Active = false;
            _holdAltToCommit = false;
            StopAltWatchdog();
            if (_livePreviewHost != null) _livePreviewHost.HidePreview();
            OpenWindowEntry target = _apps[_selectedIndex];
            if (target.Hwnd != IntPtr.Zero && NativeMethods.IsWindow(target.Hwnd))
            {
                NativeMethods.TryMinimizeWindow(target.Hwnd);
            }
            Hide();
            MarkClosed();
        }

        public void Cancel()
        {
            // Drop a running close animation, then hide immediately.
            _hideToken++;
            _glassCard.BeginAnimation(UIElement.OpacityProperty, null);
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _scaleTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _isClosing = false;
            Active = false;
            _holdAltToCommit = false;
            StopAltWatchdog();
            if (_livePreviewHost != null) _livePreviewHost.HidePreview();
            Hide();
            MarkClosed();
        }
    }
}
