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
    public class AppSwitcherWindow : Window
    {
        private StackPanel _iconsStack;
        private TextBlock _appNameText;
        private Border _glassCard;
        private ScaleTransform _scaleTransform;
        private bool _isClosing = false;
        private bool _windowMode = false;
        private bool _holdAltToCommit = false;
        private DispatcherTimer _altReleaseWatchdog;
        private List<OpenWindowEntry> _apps = new List<OpenWindowEntry>();
        private List<Border> _itemCards = new List<Border>();
        private int _selectedIndex = 0;
        private int _hideToken = 0;
        private DateTime _shownAt = DateTime.MinValue;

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

            IsVisibleChanged += delegate { Active = IsVisible; };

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
            _glassCard = new Border
            {
                CornerRadius = new CornerRadius(22),
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(0, 1),
                    GradientStops = new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(175, 42, 45, 58), 0.0),
                        new GradientStop(Color.FromArgb(195, 24, 26, 36), 1.0)
                    }
                },
                BorderBrush = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(0, 1),
                    GradientStops = new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(140, 255, 255, 255), 0.0),
                        new GradientStop(Color.FromArgb(40, 255, 255, 255), 1.0)
                    }
                },
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 14, 16, 12),
                Margin = new Thickness(36), // Margin prevents drop shadow clipping
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _glassCard.Effect = new DropShadowEffect
            {
                BlurRadius = 36,
                ShadowDepth = 8,
                Opacity = 0.38,
                Color = Colors.Black
            };

            StackPanel root = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center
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
                FontSize = 13.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(245, 245, 247)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0),
                TextAlignment = TextAlignment.Center
            };
            _appNameText.Effect = new DropShadowEffect
            {
                BlurRadius = 4,
                ShadowDepth = 1,
                Opacity = 0.6,
                Color = Colors.Black
            };
            root.Children.Add(_appNameText);

            _scaleTransform = new ScaleTransform(1.0, 1.0);
            _glassCard.RenderTransform = _scaleTransform;
            _glassCard.RenderTransformOrigin = new Point(0.5, 0.5);
            _glassCard.Child = root;
            Content = _glassCard;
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

                List<OpenWindowEntry> raw = ShellController.Instance.GetOpenAppsForSwitcher();
                if (raw.Count == 0)
                {
                    Active = false;
                    return;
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

                if (unique.Count <= 1)
                {
                    List<OpenWindowEntry> allWins = ShellController.Instance.GetOpenApplicationWindows();
                    if (allWins.Count >= 2)
                    {
                        _apps = allWins;
                        _windowMode = true;
                    }
                    else
                    {
                        _apps = unique;
                        _windowMode = false;
                    }
                }
                else
                {
                    _apps = unique;
                    _windowMode = false;
                }

                RebuildVisuals();

                _selectedIndex = PickDefaultSelection(backward);
                HighlightSelection();

                _holdAltToCommit = holdAltToCommit;
                _isClosing = false;
                _shownAt = DateTime.UtcNow;
                Active = true;
                _glassCard.Opacity = 0.0;
                Show();
                Activate();
                UpdateLayout();
                Left = (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2.0;
                Top = (SystemParameters.PrimaryScreenHeight - ActualHeight) / 2.0;
                AnimationHelper.ScaleAndFadeIn(_glassCard, _scaleTransform, 0.94, 150);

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
                HighlightSelection();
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
                StringBuilder cls = new StringBuilder(96);
                NativeMethods.GetClassName(fg, cls, cls.Capacity);
                fgPid = ShellController.ResolveHostedAppPid(fg, fgPid, cls.ToString());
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

            for (int i = 0; i < _apps.Count; i++)
            {
                int idx = i;
                OpenWindowEntry app = _apps[i];

                Border card = new Border
                {
                    Width = 68,
                    Height = 68,
                    CornerRadius = new CornerRadius(14),
                    Background = Brushes.Transparent,
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(4, 0, 4, 0),
                    Cursor = Cursors.Hand
                };

                Grid iconGrid = new Grid();
                Image iconImg = new Image
                {
                    Width = 50,
                    Height = 50,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                RenderOptions.SetBitmapScalingMode(iconImg, BitmapScalingMode.HighQuality);
                iconImg.Source = app.Icon != null ? app.Icon : ShellController.Instance.DefaultAppIcon;
                iconGrid.Children.Add(iconImg);

                card.Child = iconGrid;

                card.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
                {
                    _selectedIndex = idx;
                    HighlightSelection();
                    CommitSelection();
                };

                _itemCards.Add(card);
                _iconsStack.Children.Add(card);
            }
        }

        private void HighlightSelection()
        {
            if (_selectedIndex < 0 || _selectedIndex >= _apps.Count) return;

            for (int i = 0; i < _itemCards.Count; i++)
            {
                if (i == _selectedIndex)
                {
                    _itemCards[i].Background = new SolidColorBrush(Color.FromArgb(75, 255, 255, 255));
                    _itemCards[i].BorderBrush = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255));
                }
                else
                {
                    _itemCards[i].Background = Brushes.Transparent;
                    _itemCards[i].BorderBrush = Brushes.Transparent;
                }
            }

            _appNameText.Text = (_windowMode && !string.IsNullOrEmpty(_apps[_selectedIndex].WindowTitle))
                ? _apps[_selectedIndex].WindowTitle
                : _apps[_selectedIndex].AppTitle;
            if (_selectedIndex >= 0 && _selectedIndex < _itemCards.Count)
            {
                try { _itemCards[_selectedIndex].BringIntoView(); } catch { }
            }
        }

        public void HideAnimated(Action onCompleted = null)
        {
            if (_isClosing || !IsVisible) return;
            Active = false;
            _holdAltToCommit = false;
            StopAltWatchdog();
            _isClosing = true;
            int token = ++_hideToken;
            AnimationHelper.ScaleAndFadeOut(_glassCard, _scaleTransform, 0.96, 120, delegate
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
            HighlightSelection();
            UpdateLayout();
            Left = (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2.0;
            Top = (SystemParameters.PrimaryScreenHeight - ActualHeight) / 2.0;
        }

        public void HideSelectedApp()
        {
            if (!IsVisible || _selectedIndex < 0 || _selectedIndex >= _apps.Count) return;
            Active = false;
            _holdAltToCommit = false;
            StopAltWatchdog();
            OpenWindowEntry target = _apps[_selectedIndex];
            if (target.Hwnd != IntPtr.Zero && NativeMethods.IsWindow(target.Hwnd))
            {
                NativeMethods.ShowWindow(target.Hwnd, NativeMethods.SW_SHOWMINIMIZED);
            }
            Hide();
            MarkClosed();
        }

        public void Cancel()
        {
            // Drop a running close animation, then hide immediately.
            _hideToken++;
            _isClosing = false;
            Active = false;
            _holdAltToCommit = false;
            StopAltWatchdog();
            Hide();
            MarkClosed();
        }
    }
}
