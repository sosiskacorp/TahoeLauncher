using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using IOPath = System.IO.Path;
using WpfPath = System.Windows.Shapes.Path;

namespace MacOSTahoe
{
    public class SpotlightResultItem
    {
        public string Title;
        public string Subtitle;
        public string Badge;
        public ImageSource Icon;
        public Action OnExecute;
        public Action OnAdminExecute;
        public string FileLocation;
    }

    public class SpotlightWindow : Window
    {
        private TextBox _searchBox;
        private TextBlock _hintText;
        private StackPanel _resultsPanel;
        private List<SpotlightResultItem> _currentItems = new List<SpotlightResultItem>();
        private List<Border> _resultRows = new List<Border>();
        private int _selectedIndex = 0;
        private ScaleTransform _scaleTransform;
        private Border _card;
        private bool _isClosing = false;

        public SpotlightWindow()
        {
            Title = "Быстрый поиск";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Width = 680;
            Height = 470;
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2.0;
            Top = SystemParameters.PrimaryScreenHeight * 0.20;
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
            Border card = new Border();
            card.Margin = new Thickness(16);
            card.CornerRadius = new CornerRadius(22);
            card.Background = LiquidGlassTheme.CreateGlassBrush(230, 244);
            card.BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush();
            card.BorderThickness = new Thickness(1);
            card.Padding = new Thickness(16);
            card.Effect = new DropShadowEffect
            {
                BlurRadius = 32,
                ShadowDepth = 10,
                Opacity = 0.65,
                Color = Colors.Black
            };

            StackPanel root = new StackPanel();

            Grid searchHeader = new Grid();
            searchHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock lens = new TextBlock
            {
                Text = "🔍",
                FontSize = 18,
                Foreground = new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 12, 0)
            };
            Grid.SetColumn(lens, 0);
            searchHeader.Children.Add(lens);

            _hintText = new TextBlock
            {
                Text = "Программы, >команды, математика (24*15), ?веб-поиск, $терминал...",
                FontSize = 15,
                Foreground = new SolidColorBrush(Color.FromArgb(120, 235, 235, 245)),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            Grid.SetColumn(_hintText, 1);
            searchHeader.Children.Add(_hintText);

            _searchBox = new TextBox();
            _searchBox.FontSize = 19;
            _searchBox.Foreground = Brushes.White;
            _searchBox.CaretBrush = LiquidGlassTheme.AccentBlueBrush;
            _searchBox.Background = Brushes.Transparent;
            _searchBox.BorderThickness = new Thickness(0);
            _searchBox.VerticalAlignment = VerticalAlignment.Center;
            _searchBox.TextChanged += OnSearchTextChanged;
            Grid.SetColumn(_searchBox, 1);
            searchHeader.Children.Add(_searchBox);

            Border footerHint = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromArgb(35, 255, 255, 255)),
                Padding = new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Center
            };
            footerHint.Child = new TextBlock
            {
                Text = "↑↓ выбор • Enter запуск • Tab папка",
                FontSize = 10.5,
                Foreground = new SolidColorBrush(Color.FromArgb(180, 235, 235, 245))
            };
            Grid.SetColumn(footerHint, 2);
            searchHeader.Children.Add(footerHint);

            root.Children.Add(searchHeader);

            Border sep = new Border
            {
                Height = 1,
                Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                Margin = new Thickness(0, 12, 0, 10)
            };
            root.Children.Add(sep);

            _resultsPanel = new StackPanel();
            root.Children.Add(_resultsPanel);

            card.Child = root;
            _card = card;
            _scaleTransform = new ScaleTransform(1.0, 1.0);
            _card.RenderTransform = _scaleTransform;
            _card.RenderTransformOrigin = new Point(0.5, 0.5);
            Content = card;

            PopulateResults("");
        }

        public void ShowAnimated()
        {
            _isClosing = false;
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2.0;
            Top = SystemParameters.PrimaryScreenHeight * 0.20;
            _searchBox.Text = "";
            _hintText.Visibility = Visibility.Visible;
            PopulateResults("");
            Show();
            Activate();
            _searchBox.Focus();
            Keyboard.Focus(_searchBox);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (IsVisible)
                {
                    Activate();
                    _searchBox.Focus();
                    Keyboard.Focus(_searchBox);
                }
            }));

            AnimationHelper.ScaleAndFadeIn(_card, _scaleTransform, 0.94, 180);
        }

        public void ShowAndFocus()
        {
            ShowAnimated();
        }

        public void HideAnimated(Action onCompleted = null)
        {
            if (_isClosing || !IsVisible) return;
            _isClosing = true;
            AnimationHelper.ScaleAndFadeOut(_card, _scaleTransform, 0.95, 130, delegate
            {
                Hide();
                _isClosing = false;
                if (onCompleted != null) onCompleted();
            });
        }

        private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
        {
            _hintText.Visibility = string.IsNullOrEmpty(_searchBox.Text) ? Visibility.Visible : Visibility.Hidden;
            PopulateResults(_searchBox.Text.Trim());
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
                    UpdateSelectionVisuals();
                }
            }
            else if (e.Key == Key.Up)
            {
                if (_currentItems.Count > 0)
                {
                    e.Handled = true;
                    _selectedIndex = (_selectedIndex - 1 + _currentItems.Count) % _currentItems.Count;
                    UpdateSelectionVisuals();
                }
            }
            else if (e.Key == Key.Tab)
            {
                if (_selectedIndex >= 0 && _selectedIndex < _currentItems.Count)
                {
                    string loc = _currentItems[_selectedIndex].FileLocation;
                    if (!string.IsNullOrEmpty(loc))
                    {
                        e.Handled = true;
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
                    bool ctrlShift = (Keyboard.Modifiers & ModifierKeys.Control) != 0 && (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                    Action runAct = (ctrlShift && sel.OnAdminExecute != null) ? sel.OnAdminExecute : sel.OnExecute;
                    HideAnimated(delegate { if (runAct != null) runAct(); });
                }
            }
        }

        private void UpdateSelectionVisuals()
        {
            for (int i = 0; i < _resultRows.Count; i++)
            {
                _resultRows[i].Background = (i == _selectedIndex)
                    ? new SolidColorBrush(Color.FromArgb(125, 10, 132, 255))
                    : Brushes.Transparent;
            }
        }

        private void PopulateResults(string query)
        {
            _resultsPanel.Children.Clear();
            _currentItems.Clear();
            _resultRows.Clear();
            _selectedIndex = 0;

            bool cmdMode = query.StartsWith(">");
            string cleanQuery = cmdMode ? query.Substring(1).Trim() : query;

            // 1. Math expression evaluation (require at least one operator; support comma decimals)
            if (!cmdMode && !string.IsNullOrEmpty(query) && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                string expr = query.Replace(',', '.').Trim();
                if (Regex.IsMatch(expr, @"^[0-9\s\+\-\*/%\(\)\.]+$") &&
                    Regex.IsMatch(expr, @"[\+\-\*/%]"))
                {
                    try
                    {
                        using (System.Data.DataTable dt = new System.Data.DataTable())
                        {
                            object val = dt.Compute(expr, "");
                            if (val != null && !(val is DBNull))
                            {
                                double num;
                                if (double.TryParse(val.ToString(), NumberStyles.Any, CultureInfo.CurrentCulture, out num) &&
                                    !double.IsNaN(num) && !double.IsInfinity(num))
                                {
                                    string resStr = num.ToString("G12", CultureInfo.InvariantCulture);
                                    AddResultItem(new SpotlightResultItem
                                    {
                                        Title = query + " = " + resStr,
                                        Subtitle = "Нажмите Enter, чтобы скопировать результат в буфер обмена",
                                        Badge = "Калькулятор",
                                        Icon = ShellController.Instance.GetIcon("calculator.png"),
                                        OnExecute = delegate { try { Clipboard.SetText(resStr); } catch { } }
                                    });
                                }
                            }
                        }
                    }
                    catch { }
                }
            }

            // 2. Terminal command ($...)
            if (query.StartsWith("$") && query.Length > 1)
            {
                string termCmd = query.Substring(1).Trim();
                string escapedCmd = termCmd.Replace("\"", "\\\"");
                AddResultItem(new SpotlightResultItem
                {
                    Title = "Выполнить в Терминале: " + termCmd,
                    Subtitle = "PowerShell / Windows Terminal",
                    Badge = "Терминал",
                    Icon = ShellController.Instance.GetIcon("terminal.png"),
                    OnExecute = delegate { ShellController.RunProcess("powershell.exe", "-NoExit -Command \"" + escapedCmd + "\""); }
                });
            }

            // 3. Web search (?...)
            if (query.StartsWith("?") && query.Length > 1)
            {
                string webQ = query.Substring(1).Trim();
                AddResultItem(new SpotlightResultItem
                {
                    Title = "Найти в Google: «" + webQ + "»",
                    Subtitle = "Открыть в браузере по умолчанию",
                    Badge = "Веб-поиск",
                    Icon = ShellController.Instance.GetIcon("chrome.png"),
                    OnExecute = delegate { ShellController.RunProcess("https://www.google.com/search?q=" + Uri.EscapeDataString(webQ), ""); }
                });
            }

            // 4. Built-in Launcher & System Commands
            AddMatchingCommand(cleanQuery, cmdMode, "Настройки лаунчера", "Управление панелями, Dock, виджетами и автозапуском", "settings.png",
                delegate { ShellController.Instance.ShowLauncherSettings(); });
            AddMatchingCommand(cleanQuery, cmdMode, "Все приложения", "Открыть полноэкранный каталог программ (Win)", "launchpad.png",
                delegate { ShellController.Instance.ToggleLaunchpad(); });
            AddMatchingCommand(cleanQuery, cmdMode, "Обзор активных окон", "Показать все открытые окна и переключиться", "mission-control.png",
                delegate { ShellController.Instance.ToggleWindowSwitcher(); });
            AddMatchingCommand(cleanQuery, cmdMode, "Переключить тему (Тёмная / Светлая)", "Смена оформления Windows и обоев 6K", "wallpaper.png",
                delegate { ShellController.Instance.ToggleDarkMode(); });
            AddMatchingCommand(cleanQuery, cmdMode, "Показать / Скрыть виджеты рабочего стола", "Виджеты часов, ресурсов ПК и заметок", "control-center.png",
                delegate { ShellController.Instance.ToggleDesktopWidgets(); });
            AddMatchingCommand(cleanQuery, cmdMode, "Показать / Скрыть значки рабочего стола", "Переключение видимости ярлыков стола", "desktop.png",
                delegate { NativeMethods.ToggleDesktopIcons(); });
            AddMatchingCommand(cleanQuery, cmdMode, "Очистить Корзину", "Удалить все файлы из Корзины Windows", "trash-full.png",
                delegate { NativeMethods.EmptyRecycleBinAsync(); });
            AddMatchingCommand(cleanQuery, cmdMode, "Выход из лаунчера (вернуть панель Windows)", "Закрыть Tahoe Launcher и вернуть стандартный интерфейс", "activity-monitor.png",
                delegate { ShellController.Instance.ShutdownAndRestoreWindows(); });

            // 5. Installed Applications Search (prefix-ranked + RU<->EN layout transliteration)
            if (!cmdMode && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                List<AppCatalogEntry> apps = ShellController.Instance.InstalledApps;
                if (string.IsNullOrEmpty(cleanQuery))
                {
                    for (int i = 0; i < apps.Count && _currentItems.Count < 7; i++)
                    {
                        AppCatalogEntry cap = apps[i];
                        AddResultItem(new SpotlightResultItem
                        {
                            Title = cap.Title,
                            Subtitle = cap.Category + " • " + IOPath.GetFileName(cap.Cmd),
                            Badge = "Приложение",
                            Icon = cap.IconSource ?? ShellController.Instance.GetIcon("finder.png"),
                            FileLocation = cap.Cmd,
                            OnExecute = delegate { ShellController.RunProcess(cap.Cmd, cap.Args); },
                            OnAdminExecute = delegate { ShellController.RunProcessEx(cap.Cmd, cap.Args, true); }
                        });
                    }
                }
                else
                {
                    string altQuery = ConvertKeyboardLayout(cleanQuery);
                    List<KeyValuePair<int, AppCatalogEntry>> ranked = new List<KeyValuePair<int, AppCatalogEntry>>();
                    for (int i = 0; i < apps.Count; i++)
                    {
                        AppCatalogEntry item = apps[i];
                        int score = ScoreAppMatch(item, cleanQuery, altQuery);
                        if (score < 100) ranked.Add(new KeyValuePair<int, AppCatalogEntry>(score, item));
                    }
                    ranked.Sort(delegate(KeyValuePair<int, AppCatalogEntry> a, KeyValuePair<int, AppCatalogEntry> b)
                    {
                        int c = a.Key.CompareTo(b.Key);
                        return c != 0 ? c : string.Compare(a.Value.Title, b.Value.Title, StringComparison.CurrentCultureIgnoreCase);
                    });
                    for (int i = 0; i < ranked.Count && _currentItems.Count < 7; i++)
                    {
                        AppCatalogEntry cap = ranked[i].Value;
                        AddResultItem(new SpotlightResultItem
                        {
                            Title = cap.Title,
                            Subtitle = cap.Category + " • " + IOPath.GetFileName(cap.Cmd),
                            Badge = "Приложение",
                            Icon = cap.IconSource ?? ShellController.Instance.GetIcon("finder.png"),
                            FileLocation = cap.Cmd,
                            OnExecute = delegate { ShellController.RunProcess(cap.Cmd, cap.Args); },
                            OnAdminExecute = delegate { ShellController.RunProcessEx(cap.Cmd, cap.Args, true); }
                        });
                    }
                }
            }

            // 6. Fallback web search if query didn't match or user wants web search
            if (!string.IsNullOrEmpty(cleanQuery) && _currentItems.Count < 7 && !cmdMode && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                string qCopy = cleanQuery;
                AddResultItem(new SpotlightResultItem
                {
                    Title = "Искать в Интернете: «" + qCopy + "»",
                    Subtitle = "Открыть результаты поиска Google в браузере",
                    Badge = "Интернет",
                    Icon = ShellController.Instance.GetIcon("chrome.png"),
                    OnExecute = delegate { ShellController.RunProcess("https://www.google.com/search?q=" + Uri.EscapeDataString(qCopy), ""); }
                });
            }

            UpdateSelectionVisuals();
        }

        private static int ScoreAppMatch(AppCatalogEntry item, string query, string altQuery)
        {
            string title = item.Title ?? "";
            string exe = IOPath.GetFileNameWithoutExtension(item.Cmd ?? "");
            if (title.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 0;
            if (exe.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 1;
            if (title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return 2;
            if (exe.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return 3;
            if (!string.IsNullOrEmpty(altQuery) && !string.Equals(altQuery, query, StringComparison.Ordinal))
            {
                if (title.StartsWith(altQuery, StringComparison.OrdinalIgnoreCase)) return 4;
                if (exe.StartsWith(altQuery, StringComparison.OrdinalIgnoreCase)) return 5;
                if (title.IndexOf(altQuery, StringComparison.OrdinalIgnoreCase) >= 0) return 6;
                if (exe.IndexOf(altQuery, StringComparison.OrdinalIgnoreCase) >= 0) return 7;
            }
            return 999;
        }

        private static string ConvertKeyboardLayout(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            const string en = "qwertyuiop[]asdfghjkl;'zxcvbnm,.QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>";
            const string ru = "йцукенгшщзхъфывапролджэячсмитьбюЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ";
            StringBuilder sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char ch = input[i];
                int idx = en.IndexOf(ch);
                if (idx >= 0) { sb.Append(ru[idx]); continue; }
                idx = ru.IndexOf(ch);
                if (idx >= 0) { sb.Append(en[idx]); continue; }
                sb.Append(ch);
            }
            return sb.ToString();
        }

        private void AddMatchingCommand(string query, bool cmdMode, string title, string subtitle, string iconFile, Action action)
        {
            if (_currentItems.Count >= 7) return;
            if (!cmdMode && string.IsNullOrEmpty(query)) return;
            if (!string.IsNullOrEmpty(query) &&
                title.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0 &&
                subtitle.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                return;

            AddResultItem(new SpotlightResultItem
            {
                Title = title,
                Subtitle = subtitle,
                Badge = "Команда",
                Icon = ShellController.Instance.GetIcon(iconFile),
                OnExecute = action
            });
        }

        private void AddResultItem(SpotlightResultItem item)
        {
            if (_currentItems.Count >= 7) return;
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

            Image icon = new Image
            {
                Source = item.Icon ?? ShellController.Instance.GetIcon("finder.png"),
                Width = 30,
                Height = 30,
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            Grid.SetColumn(icon, 0);
            g.Children.Add(icon);

            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(new TextBlock
            {
                Text = item.Title,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (!string.IsNullOrEmpty(item.Subtitle))
            {
                texts.Children.Add(new TextBlock
                {
                    Text = item.Subtitle,
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Color.FromArgb(165, 235, 235, 245)),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            Grid.SetColumn(texts, 1);
            g.Children.Add(texts);

            if (!string.IsNullOrEmpty(item.Badge))
            {
                Border badge = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)),
                    Padding = new Thickness(8, 2, 8, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(10, 0, 0, 0)
                };
                badge.Child = new TextBlock
                {
                    Text = item.Badge,
                    FontSize = 10.5,
                    Foreground = new SolidColorBrush(Color.FromArgb(200, 235, 235, 245))
                };
                Grid.SetColumn(badge, 2);
                g.Children.Add(badge);
            }

            row.Child = g;

            int capturedIdx = idx;
            SpotlightResultItem capturedItem = item;
            row.MouseEnter += delegate
            {
                _selectedIndex = capturedIdx;
                UpdateSelectionVisuals();
            };
            row.MouseLeftButtonDown += delegate
            {
                HideAnimated(delegate
                {
                    if (capturedItem.OnExecute != null) capturedItem.OnExecute();
                });
            };

            _resultRows.Add(row);
            _resultsPanel.Children.Add(row);
        }
    }
    // =========================================================================
    // 6. FULLSCREEN APPS LAUNCHER (Приложения — Категории, ПКМ-меню, Живой каталог)
    // =========================================================================
}
