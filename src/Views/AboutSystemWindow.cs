using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace MacOSTahoe
{
    public class AboutSystemWindow : Window, IThemeRefreshable
    {
        private static readonly Brush _emblemGlowBrush = CreateFrozenGlowBrush();

        private Border _card;
        private Border _topSheen;
        private TextBlock _headerCaption;
        private Border _emblemFrame;
        private Grid _emblemClipGrid;
        private bool _hasLogoImage = false;
        private Border _emblemSheen;
        private TextBlock _machineNameText;
        private TextBlock _versionText;
        private Border _specsCard;
        private Border _moreBtn;
        private TextBlock _moreBtnText;
        private StackPanel _moreBtnRow;
        private readonly List<Border> _specDividers = new List<Border>();
        private readonly List<TextBlock> _specKeys = new List<TextBlock>();
        private readonly List<TextBlock> _specVals = new List<TextBlock>();
        private ScaleTransform _scaleTransform;
        private bool _isClosing = false;
        private bool _allowDirectClose = false;

        public AboutSystemWindow()
        {
            Title = "Об этом ПК";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Width = 316;
            SizeToContent = SizeToContent.Height;
            Background = Brushes.Transparent;
            FontFamily = LiquidGlassTheme.UiFont;

            BuildUI();

            IsVisibleChanged += delegate(object s, DependencyPropertyChangedEventArgs e)
            {
                if (e.NewValue is bool && (bool)e.NewValue)
                {
                    _isClosing = false;
                    _allowDirectClose = false;
                    ApplyThemeVisuals();
                    if (_card != null && _scaleTransform != null)
                    {
                        _card.Opacity = 0.0;
                        AnimationHelper.SpringPopIn(_card, _scaleTransform, 0.88, 250, null);
                    }
                }
            };

            Closing += delegate(object s, CancelEventArgs e)
            {
                if (!IsVisible || _card == null || _scaleTransform == null) return;
                if (!_allowDirectClose && (ShellController.Instance == null || !ShellController.Instance.IsCleanShutdown))
                {
                    e.Cancel = true;
                    CloseAnimated(null);
                }
            };

            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    CloseAnimated(null);
                }
            };
        }

        private static Brush CreateFrozenGlowBrush()
        {
            RadialGradientBrush b = new RadialGradientBrush();
            b.GradientOrigin = new Point(0.5, 0.5);
            b.Center = new Point(0.5, 0.5);
            b.RadiusX = 0.5;
            b.RadiusY = 0.5;
            b.GradientStops.Add(new GradientStop(Color.FromArgb(135, 10, 132, 255), 0.0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(65, 90, 200, 250), 0.45));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0, 10, 132, 255), 1.0));
            return LiquidGlassTheme.Freeze(b);
        }

        private void CloseAnimated(Action afterClose)
        {
            if (_isClosing) return;
            _isClosing = true;
            if (IsVisible && _card != null && _scaleTransform != null)
            {
                AnimationHelper.ScaleAndFadeOut(_card, _scaleTransform, 0.94, 140, delegate
                {
                    _allowDirectClose = true;
                    Close();
                    if (afterClose != null) afterClose();
                });
            }
            else
            {
                _allowDirectClose = true;
                Close();
                if (afterClose != null) afterClose();
            }
        }

        private static string DetectCpuName()
        {
            try
            {
                using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(@"HARDWARE\Description\System\CentralProcessor\0"))
                {
                    if (rk != null)
                    {
                        object val = rk.GetValue("ProcessorNameString");
                        if (val != null) return val.ToString().Trim();
                    }
                }
            }
            catch { }
            return string.Format("Процессор ({0} потоков)", Environment.ProcessorCount);
        }

        private static string DetectGpuName()
        {
            try
            {
                List<string> candidates = new List<string>();
                using (RegistryKey baseKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (baseKey != null)
                    {
                        string[] subs = baseKey.GetSubKeyNames();
                        for (int i = 0; i < subs.Length; i++)
                        {
                            if (!subs[i].StartsWith("0")) continue;
                            using (RegistryKey sub = baseKey.OpenSubKey(subs[i]))
                            {
                                if (sub == null) continue;
                                object desc = sub.GetValue("DriverDesc");
                                if (desc != null)
                                {
                                    string s = desc.ToString().Trim();
                                    if (!string.IsNullOrEmpty(s)) candidates.Add(s);
                                }
                            }
                        }
                    }
                }

                string fallback = null;
                for (int i = 0; i < candidates.Count; i++)
                {
                    string gpu = candidates[i];
                    string low = gpu.ToLowerInvariant();
                    bool isVirtual = low.Contains("parsec") || low.Contains("sudomaker") ||
                                     low.Contains("virtual") || low.Contains("indirect") ||
                                     low.Contains("microsoft basic") || low.Contains("mirror");
                    if (isVirtual) continue;
                    if (fallback == null) fallback = gpu;
                    if (low.Contains("nvidia") || low.Contains("rtx") || low.Contains("gtx") ||
                        low.Contains("geforce") || low.Contains("radeon") || low.Contains("amd"))
                    {
                        return gpu;
                    }
                }
                if (!string.IsNullOrEmpty(fallback)) return fallback;
                if (candidates.Count > 0) return candidates[0];
            }
            catch { }
            return "DirectX 12 GPU";
        }

        private static string DetectRamSize()
        {
            try
            {
                NativeMethods.MEMORYSTATUSEX mem = new NativeMethods.MEMORYSTATUSEX();
                mem.dwLength = (uint)Marshal.SizeOf(mem);
                if (NativeMethods.GlobalMemoryStatusEx(ref mem))
                {
                    double gb = Math.Round(mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0));
                    return string.Format("{0:0} ГБ ОЗУ", gb);
                }
            }
            catch { }
            return "16 ГБ ОЗУ";
        }

        private static string DetectOsVersion()
        {
            try
            {
                using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (rk != null)
                    {
                        string displayVer = rk.GetValue("DisplayVersion") as string;
                        string buildStr = rk.GetValue("CurrentBuildNumber") as string;
                        int buildNum = 0;
                        if (!string.IsNullOrEmpty(buildStr)) int.TryParse(buildStr, out buildNum);
                        string osLabel = buildNum >= 22000 ? "Windows 11" : "Windows 10";
                        if (!string.IsNullOrEmpty(displayVer) && !string.IsNullOrEmpty(buildStr))
                        {
                            return string.Format("{0} {1} (Build {2})", osLabel, displayVer, buildStr);
                        }
                        if (!string.IsNullOrEmpty(buildStr))
                        {
                            return string.Format("{0} (Build {1})", osLabel, buildStr);
                        }
                    }
                }
            }
            catch { }
            return "Windows 11";
        }

        private static string DetectDisplayInfo()
        {
            int w = (int)Math.Round(SystemParameters.PrimaryScreenWidth);
            int h = (int)Math.Round(SystemParameters.PrimaryScreenHeight);
            return string.Format("{0} × {1} (Основной)", w, h);
        }

        private void BuildUI()
        {
            const double cardRadius = 22.0;
            _scaleTransform = new ScaleTransform(1.0, 1.0);

            _card = new Border
            {
                Margin = new Thickness(18),
                CornerRadius = new CornerRadius(cardRadius),
                Background = LiquidGlassTheme.CreateCardGlassBrush(true),
                BorderBrush = LiquidGlassTheme.CreateOuterHairlineBorderBrush(),
                BorderThickness = new Thickness(1),
                Effect = LiquidGlassTheme.CreateSoftShadow(30.0, 10.0, 0.56),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _scaleTransform,
                Opacity = 0.0
            };

            _card.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            Grid clippedHost = new Grid();
            clippedHost.SizeChanged += delegate
            {
                double w = clippedHost.ActualWidth;
                double h = clippedHost.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), cardRadius - 1.0, cardRadius - 1.0);
                    if (clip.CanFreeze) clip.Freeze();
                    clippedHost.Clip = clip;
                }
            };

            clippedHost.Children.Add(LiquidGlassTheme.CreateInnerRimOverlay(new CornerRadius(cardRadius)));

            _topSheen = new Border
            {
                Height = 34.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            clippedHost.Children.Add(_topSheen);

            StackPanel root = new StackPanel
            {
                Margin = new Thickness(18, 14, 18, 18)
            };

            // Header bar with Traffic Lights + Caption
            Grid headerRow = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            StackPanel traffic = LiquidGlassTheme.CreateTrafficLights(
                delegate { CloseAnimated(null); },
                null,
                null);
            traffic.HorizontalAlignment = HorizontalAlignment.Left;
            headerRow.Children.Add(traffic);

            _headerCaption = new TextBlock
            {
                Text = "Об этом ПК",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = LiquidGlassTheme.MutedTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            headerRow.Children.Add(_headerCaption);
            root.Children.Add(headerRow);

            // Tahoe Glass Emblem & Ambient Glow
            Grid emblemContainer = new Grid
            {
                Width = 116,
                Height = 116,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            };

            Ellipse ambientGlow = new Ellipse
            {
                Width = 116,
                Height = 116,
                Fill = _emblemGlowBrush,
                IsHitTestVisible = false
            };
            emblemContainer.Children.Add(ambientGlow);

            _emblemFrame = new Border
            {
                Width = 84,
                Height = 84,
                CornerRadius = new CornerRadius(24),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1.2),
                Effect = LiquidGlassTheme.CreateSoftShadow(18.0, 4.0, 0.42)
            };
            _emblemClipGrid = new Grid();
            RectangleGeometry emblemClip = new RectangleGeometry(new Rect(0.0, 0.0, 82.0, 82.0), 22.5, 22.5);
            if (emblemClip.CanFreeze) emblemClip.Freeze();
            _emblemClipGrid.Clip = emblemClip;

            ImageSource logoSrc = ShellController.Instance != null ? ShellController.Instance.GetIcon("wallpaper.png") : null;
            if (logoSrc != null)
            {
                _hasLogoImage = true;
                Image img = new Image
                {
                    Source = logoSrc,
                    Stretch = Stretch.UniformToFill
                };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                _emblemClipGrid.Children.Add(img);
            }
            else
            {
                _hasLogoImage = false;
                _emblemClipGrid.Children.Add(LiquidGlassTheme.CreateSfIcon("desktop", 42.0, LiquidGlassTheme.PrimaryTextBrush));
            }

            _emblemSheen = new Border
            {
                Height = 32,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            _emblemClipGrid.Children.Add(_emblemSheen);
            _emblemFrame.Child = _emblemClipGrid;
            emblemContainer.Children.Add(_emblemFrame);
            root.Children.Add(emblemContainer);

            _machineNameText = new TextBlock
            {
                Text = Environment.MachineName,
                FontSize = 21,
                FontWeight = FontWeights.Bold,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            root.Children.Add(_machineNameText);

            _versionText = new TextBlock
            {
                Text = "Tahoe 26.4",
                FontSize = 12,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 14)
            };
            root.Children.Add(_versionText);

            // Hardware Specs Glass Card
            _specsCard = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 6, 12, 6)
            };
            StackPanel specsStack = new StackPanel();
            specsStack.Children.Add(CreateSpecRow("Процессор", DetectCpuName(), false));
            specsStack.Children.Add(CreateSpecRow("Графика", DetectGpuName(), true));
            specsStack.Children.Add(CreateSpecRow("Память", DetectRamSize(), true));
            specsStack.Children.Add(CreateSpecRow("Дисплей", DetectDisplayInfo(), true));
            specsStack.Children.Add(CreateSpecRow("Оболочка", "Tahoe 26.4", true));
            specsStack.Children.Add(CreateSpecRow("Система", DetectOsVersion(), true));
            _specsCard.Child = specsStack;
            root.Children.Add(_specsCard);

            // Action Buttons Row
            StackPanel btnRow = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 14, 0, 0)
            };

            _moreBtn = CreateActionButton("info", "Подробнее...", false, delegate
            {
                CloseAnimated(delegate
                {
                    ShellController.RunProcess("explorer.exe", "ms-settings:about");
                });
            });
            _moreBtn.HorizontalAlignment = HorizontalAlignment.Center;
            _moreBtn.Margin = new Thickness(0, 0, 0, 8);
            btnRow.Children.Add(_moreBtn);

            Border settingsBtn = CreateActionButton("settings", "Настройки", true, delegate
            {
                CloseAnimated(delegate
                {
                    if (ShellController.Instance != null) ShellController.Instance.ShowLauncherSettings();
                });
            });
            settingsBtn.HorizontalAlignment = HorizontalAlignment.Center;
            btnRow.Children.Add(settingsBtn);

            root.Children.Add(btnRow);

            clippedHost.Children.Add(root);
            _card.Child = clippedHost;
            Content = _card;
        }

        public void ApplyThemeVisuals()
        {
            if (_card != null)
            {
                _card.Background = WallpaperVibrancyHelper.CreateBackdropBrushForElement(_card, LiquidGlassTheme.IsDarkMode, 0.94);
                _card.BorderBrush = LiquidGlassTheme.CreateOuterHairlineBorderBrush();
            }
            if (_topSheen != null) _topSheen.Background = LiquidGlassTheme.CreateTopSheenBrush();
            if (_headerCaption != null) _headerCaption.Foreground = LiquidGlassTheme.MutedTextBrush;
            if (_emblemFrame != null)
            {
                _emblemFrame.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _emblemFrame.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            }
            if (!_hasLogoImage && _emblemClipGrid != null && _emblemClipGrid.Children.Count > 0)
            {
                _emblemClipGrid.Children.RemoveAt(0);
                _emblemClipGrid.Children.Insert(0, LiquidGlassTheme.CreateSfIcon("desktop", 42.0, LiquidGlassTheme.PrimaryTextBrush));
            }
            if (_emblemSheen != null) _emblemSheen.Background = LiquidGlassTheme.CreateTopSheenBrush();
            if (_machineNameText != null) _machineNameText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_versionText != null) _versionText.Foreground = LiquidGlassTheme.SecondaryTextBrush;
            if (_specsCard != null)
            {
                _specsCard.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _specsCard.BorderBrush = LiquidGlassTheme.DividerBrush;
            }
            for (int i = 0; i < _specDividers.Count; i++)
            {
                _specDividers[i].Background = LiquidGlassTheme.DividerBrush;
            }
            for (int i = 0; i < _specKeys.Count; i++)
            {
                _specKeys[i].Foreground = LiquidGlassTheme.SecondaryTextBrush;
            }
            for (int i = 0; i < _specVals.Count; i++)
            {
                _specVals[i].Foreground = LiquidGlassTheme.PrimaryTextBrush;
            }
            if (_moreBtn != null)
            {
                _moreBtn.Background = LiquidGlassTheme.CreateGlassTileBrush(false);
                _moreBtn.BorderBrush = LiquidGlassTheme.DividerBrush;
            }
            if (_moreBtnText != null) _moreBtnText.Foreground = LiquidGlassTheme.PrimaryTextBrush;
            if (_moreBtnRow != null && _moreBtnRow.Children.Count > 0)
            {
                UIElement icon = LiquidGlassTheme.CreateSfIcon("info", 12.5, LiquidGlassTheme.PrimaryTextBrush);
                FrameworkElement iconFe = icon as FrameworkElement;
                if (iconFe != null) iconFe.Margin = new Thickness(0, 0, 6, 0);
                _moreBtnRow.Children.RemoveAt(0);
                _moreBtnRow.Children.Insert(0, icon);
            }
        }

        private Border CreateActionButton(string sfIcon, string label, bool primary, Action onClick)
        {
            Border btn = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = primary ? LiquidGlassTheme.CreateAccentGradientBrush() : LiquidGlassTheme.CreateGlassTileBrush(false),
                BorderBrush = primary ? Brushes.Transparent : LiquidGlassTheme.DividerBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 7, 13, 7),
                Cursor = Cursors.Hand
            };

            Brush initialFg = primary ? Brushes.White : LiquidGlassTheme.PrimaryTextBrush;
            StackPanel row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            UIElement icon = LiquidGlassTheme.CreateSfIcon(sfIcon, 12.5, initialFg);
            FrameworkElement iconFe = icon as FrameworkElement;
            if (iconFe != null) iconFe.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Add(icon);

            TextBlock tb = new TextBlock
            {
                Text = label,
                Foreground = initialFg,
                FontSize = 12,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            row.Children.Add(tb);
            btn.Child = row;

            if (!primary)
            {
                _moreBtnText = tb;
                _moreBtnRow = row;
            }

            btn.MouseEnter += delegate
            {
                btn.Background = primary ? LiquidGlassTheme.AccentBlueBrush : LiquidGlassTheme.CreateHoverPillBrush();
            };
            btn.MouseLeave += delegate
            {
                btn.Background = primary ? LiquidGlassTheme.CreateAccentGradientBrush() : LiquidGlassTheme.CreateGlassTileBrush(false);
            };
            btn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return btn;
        }

        private UIElement CreateSpecRow(string key, string val, bool addTopDivider)
        {
            StackPanel container = new StackPanel();
            if (addTopDivider)
            {
                Border div = new Border
                {
                    Height = 1,
                    Background = LiquidGlassTheme.DividerBrush,
                    Margin = new Thickness(0, 2, 0, 2)
                };
                _specDividers.Add(div);
                container.Children.Add(div);
            }

            Grid g = new Grid { Margin = new Thickness(0, 5, 0, 5) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock k = new TextBlock
            {
                Text = key,
                FontSize = 11.5,
                Foreground = LiquidGlassTheme.SecondaryTextBrush,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _specKeys.Add(k);
            Grid.SetColumn(k, 0);
            g.Children.Add(k);

            TextBlock v = new TextBlock
            {
                Text = val,
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                Foreground = LiquidGlassTheme.PrimaryTextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = val,
                VerticalAlignment = VerticalAlignment.Center
            };
            _specVals.Add(v);
            Grid.SetColumn(v, 1);
            g.Children.Add(v);

            container.Children.Add(g);
            return container;
        }
    }
}
