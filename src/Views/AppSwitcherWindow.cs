using System;
using System.Collections.Generic;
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

namespace MacOSTahoe
{
    public class AppSwitcherWindow : Window
    {
        private StackPanel _iconsStack;
        private TextBlock _appNameText;
        private Border _glassCard;
        private ScaleTransform _scaleTransform;
        private bool _isClosing = false;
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

        public static bool UsedWithin(int milliseconds)
        {
            return unchecked(Environment.TickCount - _lastClosedTick) < milliseconds;
        }

        private static void MarkClosed()
        {
            _lastClosedTick = Environment.TickCount;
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

            SourceInitialized += delegate
            {
                NativeMethods.MakeToolWindow(this, true);
                // Do not call EnableBlur here: in WPF with AllowsTransparency=true, DWM EnableBlur
                // produces an opaque black rectangle around transparent rounded corners.
            };

            Deactivated += delegate
            {
                if (!IsVisible) return;
                // Activation handshakes and focus juggling right after Show() must not close the
                // panel; only a real "user looked elsewhere" should commit.
                if ((DateTime.UtcNow - _shownAt).TotalMilliseconds < 250.0) return;
                CommitSelection();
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
                HorizontalAlignment = HorizontalAlignment.Center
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

        public void ShowAndStep(bool backward)
        {
            // A press during the 120 ms close animation means a new Alt+Tab session, not a
            // step inside the old one: the old list belongs to the previous foreground app.
            bool startNewSession = !IsVisible || _isClosing;

            if (_isClosing)
            {
                // The panel is still fading out from the previous release. A new Alt+Tab within
                // that ~120 ms must bring it back instead of being silently ignored, which is
                // what made the switcher feel like it needed two presses.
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
                _apps = ShellController.Instance.GetOpenApplicationWindows();
                if (_apps.Count == 0) return;

                // Group by app/process title to avoid duplicate icons in Cmd+Tab
                List<OpenWindowEntry> unique = new List<OpenWindowEntry>();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < _apps.Count; i++)
                {
                    string key = _apps[i].AppTitle;
                    if (!seen.Contains(key))
                    {
                        seen.Add(key);
                        unique.Add(_apps[i]);
                    }
                }
                _apps = OrderByRecency(unique);

                RebuildVisuals();

                // Select the app that was used before the current one, like macOS Cmd+Tab.
                _selectedIndex = PickDefaultSelection();
                HighlightSelection();

                _isClosing = false;
                _shownAt = DateTime.UtcNow;
                Show();
                Activate();
                UpdateLayout();
                Left = (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2.0;
                Top = (SystemParameters.PrimaryScreenHeight - ActualHeight) / 2.0;
                AnimationHelper.ScaleAndFadeIn(_glassCard, _scaleTransform, 0.94, 150);
            }
            else
            {
                if (_apps.Count == 0) return;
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
        /// First entry that is not the app currently in the foreground. When the foreground
        /// window is not in the list at all (UWP host, desktop, transient shell overlay) that is
        /// simply the most recently used app, which is exactly what Alt+Tab should pick.
        /// </summary>
        private int PickDefaultSelection()
        {
            uint fgPid = 0;
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg != IntPtr.Zero) NativeMethods.GetWindowThreadProcessId(fg, out fgPid);

            for (int i = 0; i < _apps.Count; i++)
            {
                if (_apps[i].Pid != fgPid) return i;
            }
            return 0;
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

            _appNameText.Text = _apps[_selectedIndex].AppTitle;
        }

        public void HideAnimated(Action onCompleted = null)
        {
            if (_isClosing || !IsVisible) return;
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
            if (_apps.Count == 0 || _selectedIndex < 0 || _selectedIndex >= _apps.Count)
            {
                HideAnimated(null);
                return;
            }

            // Release the Alt keys so Windows and the target app do not see a stuck modifier.
            NativeMethods.ReleaseAltKeys();

            OpenWindowEntry selected = _apps[_selectedIndex];
            IntPtr targetHwnd = selected.Hwnd;

            HideAnimated(null);
            if (targetHwnd != IntPtr.Zero && NativeMethods.IsWindow(targetHwnd))
            {
                // Activate immediately instead of waiting for the fade-out: the HUD is
                // topmost and used to keep keyboard focus for another 120 ms, which swallowed
                // every quick keystroke right after Alt+Tab.
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.RevealWindowForActivation(targetHwnd);
                }
                NativeMethods.ForceForegroundWindow(targetHwnd);
            }
            if (ShellController.Instance != null) ShellController.Instance.NoteAppUsed(selected.Pid);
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
            Hide();
            MarkClosed();
            NativeMethods.ReleaseAltKeys();
        }
    }
}
