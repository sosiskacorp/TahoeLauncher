using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using IOPath = System.IO.Path;

using System.Data.OleDb;
using System.Net;
using System.Threading;
using System.Web.Script.Serialization;

namespace MacOSTahoe
{
    public partial class SpotlightWindow : Window, IThemeRefreshable
    {
        private void PopulateResults(string query)
        {
            _resultsPanel.Children.Clear();
            _currentItems.Clear();
            _rowVisuals.Clear();
            _selectedIndex = 0;

            bool cmdMode = query.StartsWith(">");
            string cleanQuery = cmdMode ? query.Substring(1).Trim() : query;

            string lowerQuery = (query ?? "").ToLowerInvariant();
            bool clipboardMode = false;
            string clipboardFilter = "";
            if (!cmdMode)
            {
                if (lowerQuery == "cb" || lowerQuery == "буфер")
                {
                    clipboardMode = true;
                    clipboardFilter = "";
                }
                else if (lowerQuery.StartsWith("cb ") || lowerQuery.StartsWith("cb:"))
                {
                    clipboardMode = true;
                    clipboardFilter = query.Substring(3).Trim();
                }
                else if (lowerQuery.StartsWith("буфер ") || lowerQuery.StartsWith("буфер:"))
                {
                    clipboardMode = true;
                    clipboardFilter = query.Substring(6).Trim();
                }
            }

            int maxItems = (cmdMode || clipboardMode) ? 40 : 12;

            if (clipboardMode)
            {
                PopulateClipboardResults(clipboardFilter, true, maxItems, maxItems);
                if (string.IsNullOrEmpty(clipboardFilter) || _currentItems.Count == 0)
                {
                    AddResultItem(new SpotlightResultItem
                    {
                        Title = "Открыть окно истории буфера обмена",
                        Subtitle = _currentItems.Count == 0
                            ? "Совпадений не найдено — открыть полный список буфера"
                            : "Открыть интерактивный менеджер буфера обмена",
                        Badge = "Буфер",
                        Category = "Буфер обмена",
                        SfIconName = "note",
                        Icon = GetShellIcon("notes.png"),
                        PrimaryActionLabel = "Открыть (Enter)",
                        OnExecute = delegate
                        {
                            if (ShellController.Instance != null) ShellController.Instance.ToggleClipboardHistory();
                        }
                    }, maxItems);
                }

                bool hasCbResults = _currentItems.Count > 0;
                _topDivider.Visibility = hasCbResults ? Visibility.Visible : Visibility.Collapsed;
                _panesContainer.Visibility = hasCbResults ? Visibility.Visible : Visibility.Collapsed;
                UpdateSelectionVisuals(false);
                return;
            }

            // 1. Hex / RGB Color Preview Swatch
            if (!cmdMode && !string.IsNullOrEmpty(query) && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                SpotlightResultItem colorItem = TryBuildColorResult(query);
                if (colorItem != null)
                {
                    AddResultItem(colorItem, maxItems);
                }
            }

            // 2. Unit Conversion & Currency Converter
            if (!cmdMode && !string.IsNullOrEmpty(query) && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                SpotlightResultItem currencyItem = TryBuildCurrencyResult(query);
                if (currencyItem != null)
                {
                    AddResultItem(currencyItem, maxItems);
                }
                SpotlightResultItem unitItem = TryBuildUnitResult(query);
                if (unitItem != null)
                {
                    AddResultItem(unitItem, maxItems);
                }
            }

            // 3. Math expression evaluation (require at least one operator; support comma decimals)
            if (!cmdMode && !string.IsNullOrEmpty(query) && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                SpotlightResultItem mathItem = TryBuildMathResult(query);
                if (mathItem != null)
                {
                    AddResultItem(mathItem, maxItems);
                }
            }

            // 4. Terminal command ($...)
            if (query.StartsWith("$") && query.Length > 1)
            {
                string termCmd = query.Substring(1).Trim();
                string escapedCmd = termCmd.Replace("\"", "\\\"");
                AddResultItem(new SpotlightResultItem
                {
                    Title = "Выполнить в Терминале: " + termCmd,
                    Subtitle = "PowerShell / Windows Terminal",
                    Badge = "Терминал",
                    Category = "Терминал",
                    SfIconName = "terminal",
                    Icon = GetShellIcon("terminal.png"),
                    PrimaryActionLabel = "Открыть (Enter)",
                    OnExecute = delegate { ShellController.RunProcess("powershell.exe", "-NoExit -Command \"" + escapedCmd + "\""); }
                }, maxItems);
            }

            // 5. Web search (?...)
            if (query.StartsWith("?") && query.Length > 1)
            {
                string webQ = query.Substring(1).Trim();
                AddResultItem(new SpotlightResultItem
                {
                    Title = "Найти в Google: «" + webQ + "»",
                    Subtitle = "Открыть в браузере по умолчанию",
                    Badge = "Веб-поиск",
                    Category = "Веб-поиск",
                    SfIconName = "web",
                    Icon = GetShellIcon("chrome.png"),
                    PrimaryActionLabel = "Открыть (Enter)",
                    OnExecute = delegate { ShellController.RunProcess("https://www.google.com/search?q=" + Uri.EscapeDataString(webQ), ""); }
                }, maxItems);
            }

            // 6. Built-in Launcher & System Commands (>...)
            PopulateSystemCommands(cleanQuery, cmdMode, maxItems);

            // 7. Installed Applications Search (prefix-ranked + RU<->EN layout transliteration)
            if (!cmdMode && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                List<AppCatalogEntry> apps = ShellController.Instance != null
                    ? ShellController.Instance.InstalledApps
                    : new List<AppCatalogEntry>();

                if (string.IsNullOrEmpty(cleanQuery))
                {
                    for (int i = 0; i < apps.Count && _currentItems.Count < maxItems; i++)
                    {
                        AppCatalogEntry cap = apps[i];
                        AddResultItem(BuildAppResultItem(cap), maxItems);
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
                    for (int i = 0; i < ranked.Count && _currentItems.Count < maxItems; i++)
                    {
                        AddResultItem(BuildAppResultItem(ranked[i].Value), maxItems);
                    }
                }
            }

            // 7a2. Open application windows match
            if (!cmdMode && cleanQuery.Length >= 2 && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                PopulateOpenWindowResults(cleanQuery, maxItems);
            }

            // 7a3. Browser bookmarks (Chrome / Edge / Brave / Yandex)
            if (!cmdMode && cleanQuery.Length >= 2 && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                PopulateBookmarkResults(cleanQuery, maxItems);
            }

            // 7b. Direct file/folder path & Desktop files search (supports Quick Look via Ctrl+Space)
            if (!cmdMode && !string.IsNullOrEmpty(cleanQuery) && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                PopulateFileResults(cleanQuery, maxItems);
            }

            // 7c. Matching Clipboard History entries inside normal search
            if (!cmdMode && cleanQuery.Length >= 2 && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                PopulateClipboardResults(cleanQuery, false, maxItems, 3);
            }

            // 8. Fallback web search if query didn't match or user wants web search
            if (!string.IsNullOrEmpty(cleanQuery) && _currentItems.Count < maxItems &&
                !cmdMode && !query.StartsWith("?") && !query.StartsWith("$"))
            {
                string qCopy = cleanQuery;
                AddResultItem(new SpotlightResultItem
                {
                    Title = "Искать в Интернете: «" + qCopy + "»",
                    Subtitle = "Открыть результаты поиска Google в браузере",
                    Badge = "Интернет",
                    Category = "Веб-поиск",
                    SfIconName = "web",
                    Icon = GetShellIcon("chrome.png"),
                    PrimaryActionLabel = "Открыть (Enter)",
                    OnExecute = delegate { ShellController.RunProcess("https://www.google.com/search?q=" + Uri.EscapeDataString(qCopy), ""); }
                }, maxItems);
            }

            bool hasResults = _currentItems.Count > 0;
            _topDivider.Visibility = hasResults ? Visibility.Visible : Visibility.Collapsed;
            _panesContainer.Visibility = hasResults ? Visibility.Visible : Visibility.Collapsed;

            UpdateSelectionVisuals(false);
        }

        private SpotlightResultItem BuildAppResultItem(AppCatalogEntry cap)
        {
            string exeName = string.IsNullOrEmpty(cap.Cmd) ? "" : IOPath.GetFileName(cap.Cmd);
            string sub = !string.IsNullOrEmpty(cap.Category)
                ? (string.IsNullOrEmpty(exeName) ? cap.Category : cap.Category + " • " + exeName)
                : exeName;

            return new SpotlightResultItem
            {
                Title = cap.Title,
                Subtitle = sub,
                Badge = "Приложение",
                Category = !string.IsNullOrEmpty(cap.Category) ? cap.Category : "Приложение",
                Icon = cap.IconSource ?? GetShellIcon("finder.png"),
                SfIconName = "apps",
                FileLocation = cap.Cmd,
                FrecencyKey = "app:" + (cap.Cmd ?? cap.Title ?? ""),
                PrimaryActionLabel = "Открыть (Enter)",
                OnExecute = delegate { ShellController.RunProcess(cap.Cmd, cap.Args); },
                OnAdminExecute = delegate { ShellController.RunProcessEx(cap.Cmd, cap.Args, true); }
            };
        }


        private void PopulateSystemCommands(string cleanQuery, bool cmdMode, int maxItems)
        {
            if (!cmdMode && string.IsNullOrEmpty(cleanQuery)) return;

            long trashCount = 0;
            bool hasTrashCount = NativeMethods.GetTrashItemCount(out trashCount);
            string trashEmptySubtitle = hasTrashCount
                ? (trashCount > 0 ? string.Format("Удалить {0} объектов из Корзины Windows", trashCount) : "Корзина сейчас пуста")
                : "Удалить все файлы из Корзины Windows";

            SystemCommandDef[] cmds = new SystemCommandDef[]
            {
                new SystemCommandDef
                {
                    Title = "Снимок области экрана",
                    Subtitle = "Сделать скриншот выделенной области экрана",
                    Keywords = "скриншот screenshot снимок экран захват",
                    SfIcon = "screenshot",
                    IconFile = "preview.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.LaunchScreenshotTool(); }
                },
                new SystemCommandDef
                {
                    Title = "Тёмная тема",
                    Subtitle = "Включить тёмное оформление Windows и обои Tahoe Dark",
                    Keywords = "темная тёмная тема dark mode ночь",
                    SfIcon = "moon",
                    IconFile = "wallpaper.png",
                    Action = delegate
                    {
                        if (ShellController.Instance == null) return;
                        if (!ShellController.Instance.IsDarkMode) ShellController.Instance.ToggleDarkMode();
                        else ShellController.Instance.ShowOsd("moon", "Тёмная тема", -1.0);
                    }
                },
                new SystemCommandDef
                {
                    Title = "Светлая тема",
                    Subtitle = "Включить светлое оформление Windows и обои Tahoe Light",
                    Keywords = "светлая тема light mode день",
                    SfIcon = "sun",
                    IconFile = "wallpaper.png",
                    Action = delegate
                    {
                        if (ShellController.Instance == null) return;
                        if (ShellController.Instance.IsDarkMode) ShellController.Instance.ToggleDarkMode();
                        else ShellController.Instance.ShowOsd("sun", "Светлая тема", -1.0);
                    }
                },
                new SystemCommandDef
                {
                    Title = "Очистить Корзину",
                    Subtitle = trashEmptySubtitle,
                    Keywords = "корзина очистить trash empty recycle",
                    SfIcon = "trash",
                    IconFile = "trash-full.png",
                    Action = delegate { NativeMethods.EmptyRecycleBinAsync(); }
                },
                new SystemCommandDef
                {
                    Title = "Открыть Корзину",
                    Subtitle = "Показать содержимое Корзины в Проводнике",
                    Keywords = "корзина открыть trash open recycle",
                    SfIcon = "folder",
                    IconFile = "trash.png",
                    Action = delegate { ShellController.RunProcess("explorer.exe", "shell:RecycleBinFolder"); }
                },
                new SystemCommandDef
                {
                    Title = "Спящий режим",
                    Subtitle = "Перевести компьютер в режим сна",
                    Keywords = "сон sleep спящий режим",
                    SfIcon = "sleep",
                    IconFile = "settings.png",
                    Action = delegate { NativeMethods.SetSuspendState(false, false, false); }
                },
                new SystemCommandDef
                {
                    Title = "Заблокировать экран",
                    Subtitle = "Заблокировать сеанс Windows (Win+L)",
                    Keywords = "блокировка lock заблокировать экран",
                    SfIcon = "lock",
                    IconFile = "passwords.png",
                    Action = delegate { NativeMethods.LockWorkStation(); }
                },
                new SystemCommandDef
                {
                    Title = "Перезагрузка",
                    Subtitle = "Перезагрузить компьютер (с подтверждением)",
                    Keywords = "перезагрузка restart reboot",
                    SfIcon = "restart",
                    IconFile = "settings.png",
                    Action = delegate
                    {
                        if (MessageBox.Show("Перезагрузить компьютер сейчас?", "Перезагрузка",
                                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                        {
                            if (ShellController.Instance != null) ShellController.Instance.IsCleanShutdown = true;
                            NativeMethods.RestoreAllNativeShell();
                            ShellController.RunProcess("shutdown.exe", "/r /t 0");
                        }
                    }
                },
                new SystemCommandDef
                {
                    Title = "Настройки лаунчера",
                    Subtitle = "Управление панелями, Dock, обоями и автозапуском",
                    Keywords = "настройки settings параметры лаунчер",
                    SfIcon = "settings",
                    IconFile = "settings.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ShowLauncherSettings(); }
                },
                new SystemCommandDef
                {
                    Title = "Mission Control (Обзор окон)",
                    Subtitle = "Рабочие пространства и все открытые окна (F3)",
                    Keywords = "мишн mission control обзор окна spaces пространства",
                    SfIcon = "spaces",
                    IconFile = "mission-control.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleWindowSwitcher(); }
                },
                new SystemCommandDef
                {
                    Title = "Stage Manager (Постановщик)",
                    Subtitle = "Переключить группировку активных окон слева",
                    Keywords = "stage manager постановщик сцена",
                    SfIcon = "stage",
                    IconFile = "control-center.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleStageManager(); }
                },
                new SystemCommandDef
                {
                    Title = "Автоскрытие Dock",
                    Subtitle = "Включить или выключить автоматическое скрытие Dock",
                    Keywords = "dock док автоскрытие скрыть панель",
                    SfIcon = "dock",
                    IconFile = "launchpad.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleDockAutoHide(); }
                },
                new SystemCommandDef
                {
                    Title = "Все приложения",
                    Subtitle = "Открыть полноэкранный каталог программ (Win)",
                    Keywords = "все приложения launchpad лаунчпад каталог",
                    SfIcon = "apps",
                    IconFile = "launchpad.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleLaunchpad(); }
                },
                new SystemCommandDef
                {
                    Title = "Виджеты рабочего стола",
                    Subtitle = "Показать или скрыть виджеты часов, ресурсов и заметок",
                    Keywords = "виджеты widgets рабочий стол",
                    SfIcon = "widgets",
                    IconFile = "control-center.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleDesktopWidgets(); }
                },
                new SystemCommandDef
                {
                    Title = "Значки рабочего стола",
                    Subtitle = "Показать или скрыть ярлыки рабочего стола Windows",
                    Keywords = "значки иконки desktop рабочий стол",
                    SfIcon = "desktop",
                    IconFile = "desktop.png",
                    Action = delegate { NativeMethods.ToggleDesktopIcons(); }
                },
                new SystemCommandDef
                {
                    Title = "Сортировать рабочий стол: по типу",
                    Subtitle = "Упорядочить значки рабочего стола по категории файла",
                    Keywords = "сортировать сортировка рабочий стол по типу kind sort desktop",
                    SfIcon = "desktop",
                    IconFile = "desktop.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("Kind"); }
                },
                new SystemCommandDef
                {
                    Title = "Сортировать рабочий стол: по имени",
                    Subtitle = "Упорядочить значки рабочего стола по алфавиту",
                    Keywords = "сортировать сортировка рабочий стол по имени name sort desktop",
                    SfIcon = "desktop",
                    IconFile = "desktop.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("Name"); }
                },
                new SystemCommandDef
                {
                    Title = "Сортировать рабочий стол: по дате",
                    Subtitle = "Упорядочить значки рабочего стола по дате изменения",
                    Keywords = "сортировать сортировка рабочий стол по дате date modified sort desktop",
                    SfIcon = "desktop",
                    IconFile = "desktop.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("DateModified"); }
                },
                new SystemCommandDef
                {
                    Title = "Сортировать рабочий стол: по размеру",
                    Subtitle = "Упорядочить значки рабочего стола по размеру файла",
                    Keywords = "сортировать сортировка рабочий стол по размеру size sort desktop",
                    SfIcon = "desktop",
                    IconFile = "desktop.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("Size"); }
                },
                new SystemCommandDef
                {
                    Title = "Упорядочить значки (Clean Up)",
                    Subtitle = "Выровнять и аккуратно расставить значки рабочего стола",
                    Keywords = "упорядочить значки иконки clean up cleanup рабочий стол выровнять",
                    SfIcon = "refresh",
                    IconFile = "desktop.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.CleanUpDesktop(); }
                },
                new SystemCommandDef
                {
                    Title = "Стопки рабочего стола (Вкл/Выкл)",
                    Subtitle = "Сгруппировать файлы рабочего стола в интерактивные стопки",
                    Keywords = "стопки stacks рабочий стол группировка",
                    SfIcon = "folder",
                    IconFile = "desktop.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleDesktopStacks(); }
                },
                new SystemCommandDef
                {
                    Title = "Окно: влево",
                    Subtitle = "Разместить активное окно в левой половине экрана",
                    Keywords = "окно влево половина left tile snap sequoia тайлинг",
                    SfIcon = "chevron-left",
                    IconFile = "mission-control.png",
                    Action = delegate { SnapHelper.TileWindow(IntPtr.Zero, "left"); }
                },
                new SystemCommandDef
                {
                    Title = "Окно: вправо",
                    Subtitle = "Разместить активное окно в правой половине экрана",
                    Keywords = "окно вправо половина right tile snap sequoia тайлинг",
                    SfIcon = "chevron-right",
                    IconFile = "mission-control.png",
                    Action = delegate { SnapHelper.TileWindow(IntPtr.Zero, "right"); }
                },
                new SystemCommandDef
                {
                    Title = "Окно: на весь экран (Fill)",
                    Subtitle = "Заполнить рабочую область экрана активным окном",
                    Keywords = "окно весь экран развернуть fill maximize tile sequoia",
                    SfIcon = "maximize",
                    IconFile = "mission-control.png",
                    Action = delegate { SnapHelper.TileWindow(IntPtr.Zero, "fill"); }
                },
                new SystemCommandDef
                {
                    Title = "Окно: по центру",
                    Subtitle = "Центрировать активное окно (74% × 80%)",
                    Keywords = "окно по центру центр center tile sequoia",
                    SfIcon = "windows",
                    IconFile = "mission-control.png",
                    Action = delegate { SnapHelper.TileWindow(IntPtr.Zero, "center"); }
                },
                new SystemCommandDef
                {
                    Title = "Окно: вернуть размер",
                    Subtitle = "Восстановить исходные размер и позицию окна до тайлинга",
                    Keywords = "окно вернуть размер восстановить restore tile sequoia",
                    SfIcon = "minimize",
                    IconFile = "mission-control.png",
                    Action = delegate { SnapHelper.TileWindow(IntPtr.Zero, "restore"); }
                },
                new SystemCommandDef
                {
                    Title = "История буфера обмена",
                    Subtitle = "Открыть журнал скопированных текстов, изображений и файлов",
                    Keywords = "история буфер обмена clipboard history cb вставка",
                    SfIcon = "note",
                    IconFile = "notes.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleClipboardHistory(); }
                },
                new SystemCommandDef
                {
                    Title = "Ночной свет (Night Shift)",
                    Subtitle = "Включить или выключить тёплую цветовую температуру экрана",
                    Keywords = "ночной свет night shift теплый экран температура",
                    SfIcon = "sun",
                    IconFile = "settings.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleNightShift(); }
                },
                new SystemCommandDef
                {
                    Title = "Фокус (Не беспокоить)",
                    Subtitle = "Переключить режим фокусирования и отключения уведомлений",
                    Keywords = "фокус не беспокоить focus dnd do not disturb",
                    SfIcon = "moon",
                    IconFile = "settings.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ToggleFocusMode(); }
                },
                new SystemCommandDef
                {
                    Title = "Выход из лаунчера",
                    Subtitle = "Закрыть Tahoe Launcher и вернуть панель Windows",
                    Keywords = "выход exit quit закрыть панель windows",
                    SfIcon = "power",
                    IconFile = "activity-monitor.png",
                    Action = delegate { if (ShellController.Instance != null) ShellController.Instance.ShutdownAndRestoreWindows(); }
                }
            };

            string normQuery = NormalizeSearchText(cleanQuery);
            string normAlt = NormalizeSearchText(ConvertKeyboardLayout(cleanQuery));
            if (string.Equals(normAlt, normQuery, StringComparison.Ordinal)) normAlt = "";

            List<KeyValuePair<int, SystemCommandDef>> matched = new List<KeyValuePair<int, SystemCommandDef>>();
            for (int i = 0; i < cmds.Length; i++)
            {
                SystemCommandDef cmd = cmds[i];
                int score = i;
                if (!string.IsNullOrEmpty(normQuery))
                {
                    string normTitle = NormalizeSearchText(cmd.Title);
                    string normKw = NormalizeSearchText(cmd.Keywords);
                    string normSub = NormalizeSearchText(cmd.Subtitle);

                    if (normTitle.StartsWith(normQuery, StringComparison.OrdinalIgnoreCase))
                        score = 0 + i;
                    else if ((" " + normKw + " ").IndexOf(" " + normQuery + " ", StringComparison.OrdinalIgnoreCase) >= 0)
                        score = 100 + i;
                    else if (normTitle.IndexOf(normQuery, StringComparison.OrdinalIgnoreCase) >= 0)
                        score = 200 + i;
                    else if (normKw.IndexOf(normQuery, StringComparison.OrdinalIgnoreCase) >= 0)
                        score = 300 + i;
                    else if (normSub.IndexOf(normQuery, StringComparison.OrdinalIgnoreCase) >= 0)
                        score = 400 + i;
                    else if (!string.IsNullOrEmpty(normAlt) && normTitle.StartsWith(normAlt, StringComparison.OrdinalIgnoreCase))
                        score = 500 + i;
                    else if (!string.IsNullOrEmpty(normAlt) && (" " + normKw + " ").IndexOf(" " + normAlt + " ", StringComparison.OrdinalIgnoreCase) >= 0)
                        score = 600 + i;
                    else if (!string.IsNullOrEmpty(normAlt) && (normTitle.IndexOf(normAlt, StringComparison.OrdinalIgnoreCase) >= 0 || normKw.IndexOf(normAlt, StringComparison.OrdinalIgnoreCase) >= 0))
                        score = 700 + i;
                    else
                        continue;
                }
                matched.Add(new KeyValuePair<int, SystemCommandDef>(score, cmd));
            }

            matched.Sort(delegate(KeyValuePair<int, SystemCommandDef> a, KeyValuePair<int, SystemCommandDef> b)
            {
                return a.Key.CompareTo(b.Key);
            });

            for (int i = 0; i < matched.Count && _currentItems.Count < maxItems; i++)
            {
                SystemCommandDef cmd = matched[i].Value;
                AddResultItem(new SpotlightResultItem
                {
                    Title = cmd.Title,
                    Subtitle = cmd.Subtitle,
                    Badge = "Команда",
                    Category = "Системная команда",
                    SfIconName = cmd.SfIcon,
                    Icon = GetShellIcon(cmd.IconFile),
                    PrimaryActionLabel = "Открыть (Enter)",
                    OnExecute = cmd.Action
                }, maxItems);
            }
        }

        private static string NormalizeSearchText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.ToLowerInvariant().Replace('ё', 'е');
        }

        private static ImageSource GetShellIcon(string fileName)
        {
            return ShellController.Instance != null ? ShellController.Instance.GetIcon(fileName) : null;
        }

        private static List<ClipboardHistoryItem> GetClipboardSnapshotSafe()
        {
            try
            {
                if (ShellController.Instance != null)
                {
                    List<ClipboardHistoryItem> items = ShellController.Instance.GetClipboardHistorySnapshot();
                    if (items != null) return items;
                }
            }
            catch { }
            return new List<ClipboardHistoryItem>();
        }

        private void PopulateClipboardResults(string filter, bool includeNonTextWhenUnfiltered, int maxItems, int capToAdd)
        {
            List<ClipboardHistoryItem> snapshot = GetClipboardSnapshotSafe();
            if (snapshot.Count == 0 || capToAdd <= 0) return;

            string normFilter = NormalizeSearchText(filter);
            string altFilter = NormalizeSearchText(ConvertKeyboardLayout(filter));
            if (string.Equals(altFilter, normFilter, StringComparison.Ordinal)) altFilter = "";

            int added = 0;
            for (int i = 0; i < snapshot.Count && _currentItems.Count < maxItems && added < capToAdd; i++)
            {
                ClipboardHistoryItem item = snapshot[i];
                if (item == null) continue;

                string textPool = !string.IsNullOrEmpty(item.FullText) ? item.FullText : (item.PreviewText ?? "");
                if (!includeNonTextWhenUnfiltered && string.IsNullOrEmpty(textPool)) continue;

                if (!string.IsNullOrEmpty(normFilter))
                {
                    string normPool = NormalizeSearchText(textPool + " " + (item.PreviewText ?? ""));
                    bool match = normPool.IndexOf(normFilter, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!match && !string.IsNullOrEmpty(altFilter))
                    {
                        match = normPool.IndexOf(altFilter, StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                    if (!match) continue;
                }

                AddResultItem(BuildClipboardResultItem(item), maxItems);
                added++;
            }
        }

        private SpotlightResultItem BuildClipboardResultItem(ClipboardHistoryItem cb)
        {
            string rawFull = !string.IsNullOrEmpty(cb.FullText) ? cb.FullText : (cb.PreviewText ?? "");
            string rawPreview = !string.IsNullOrEmpty(cb.PreviewText) ? cb.PreviewText : rawFull;
            string singleLine = Regex.Replace(rawPreview.Trim(), @"\s+", " ");
            if (singleLine.Length > 72) singleLine = singleLine.Substring(0, 69) + "...";
            if (string.IsNullOrEmpty(singleLine))
            {
                singleLine = string.Equals(cb.Kind, "image", StringComparison.OrdinalIgnoreCase)
                    ? "Изображение из буфера"
                    : "(Запись буфера обмена)";
            }

            string kindLabel = "Текст";
            if (string.Equals(cb.Kind, "image", StringComparison.OrdinalIgnoreCase)) kindLabel = "Изображение";
            else if (string.Equals(cb.Kind, "files", StringComparison.OrdinalIgnoreCase)) kindLabel = "Файлы";

            DateTime localTime = cb.CapturedAt.Kind == DateTimeKind.Utc
                ? cb.CapturedAt.ToLocalTime()
                : cb.CapturedAt;
            string timeStr = cb.CapturedAt != DateTime.MinValue
                ? localTime.ToString("dd.MM HH:mm", CultureInfo.InvariantCulture)
                : "";
            string sub = kindLabel
                + (string.IsNullOrEmpty(timeStr) ? "" : (" • " + timeStr))
                + (cb.IsPinned ? " • Закреплено" : "");

            string detailText = rawFull.Trim();
            if (detailText.Length > 320) detailText = detailText.Substring(0, 317) + "...";

            string fileLoc = null;
            if (string.Equals(cb.Kind, "files", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(rawFull))
            {
                try
                {
                    string[] lines = rawFull.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length > 0)
                    {
                        string firstPath = lines[0].Trim();
                        if (!string.IsNullOrEmpty(firstPath) && (File.Exists(firstPath) || Directory.Exists(firstPath)))
                        {
                            fileLoc = firstPath;
                        }
                    }
                }
                catch { }
            }

            ClipboardHistoryItem capturedCb = cb;
            bool isRichClipboard = string.Equals(cb.Kind, "image", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(cb.Kind, "files", StringComparison.OrdinalIgnoreCase);
            string copyPayload = rawFull;
            return new SpotlightResultItem
            {
                Title = singleLine,
                Subtitle = sub,
                Badge = cb.IsPinned ? "Закреплено" : "Буфер",
                Category = "Буфер обмена",
                SfIconName = cb.IsPinned ? "pin" : "note",
                ExtraDetail = !string.IsNullOrEmpty(detailText) ? detailText : null,
                FileLocation = fileLoc,
                PrimaryActionLabel = (isRichClipboard || !string.IsNullOrEmpty(copyPayload)) ? "Вставить (Enter)" : "Открыть (Enter)",
                SecondaryActionLabel = isRichClipboard || string.IsNullOrEmpty(copyPayload) ? null : "Только копировать",
                OnExecute = delegate
                {
                    if (isRichClipboard && ShellController.Instance != null && ShellController.Instance.ClipboardHistory != null)
                    {
                        ShellController.Instance.ClipboardHistory.PasteEntry(capturedCb);
                        return;
                    }
                    CopyAndPasteClipboardText(copyPayload);
                },
                OnSecondaryAction = (isRichClipboard || string.IsNullOrEmpty(copyPayload))
                    ? (Action)null
                    : delegate
                    {
                        ClipboardUtil.CopyTextSafe(copyPayload);
                        if (ShellController.Instance != null)
                        {
                            ShellController.Instance.ShowOsd("note", "Скопировано в буфер", -1.0);
                        }
                    }
            };
        }

        private static void CopyAndPasteClipboardText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                if (ShellController.Instance != null) ShellController.Instance.ToggleClipboardHistory();
                return;
            }

            ClipboardUtil.CopyTextSafe(text);

            IntPtr target = ShellController.Instance != null ? ShellController.Instance.LastExternalForegroundHwnd : IntPtr.Zero;
            if (target == IntPtr.Zero || !NativeMethods.IsWindow(target) || NativeMethods.IsDesktopWindow(target))
            {
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.ShowOsd("note", "Скопировано в буфер", -1.0);
                }
                return;
            }

            if (ShellController.Instance != null)
            {
                ShellController.Instance.RevealWindowForActivation(target);
            }
            bool activated = NativeMethods.TryForceForegroundWindow(target);
            if (!activated)
            {
                if (ShellController.Instance != null)
                {
                    ShellController.Instance.ShowOsd("note", "Скопировано в буфер", -1.0);
                }
                return;
            }

            DispatcherTimer pasteTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(55) };
            pasteTimer.Tick += delegate
            {
                pasteTimer.Stop();
                try
                {
                    if (NativeMethods.GetForegroundWindow() == target)
                    {
                        NativeMethods.ClearKeyboardModifiers();
                        NativeMethods.SelfKey(0x11, 0);
                        NativeMethods.SelfKey(0x56, 0);
                        NativeMethods.SelfKey(0x56, NativeMethods.KEYEVENTF_KEYUP);
                        NativeMethods.SelfKey(0x11, NativeMethods.KEYEVENTF_KEYUP);
                    }
                }
                catch { }
            };
            pasteTimer.Start();
        }

        private bool ContainsFileLocation(string path)
        {
            for (int i = 0; i < _currentItems.Count; i++)
            {
                string loc = _currentItems[i].FileLocation;
                if (!string.IsNullOrEmpty(loc) && string.Equals(loc, path, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private void PopulateFileResults(string cleanQuery, int maxItems)
        {
            if (_currentItems.Count >= maxItems || string.IsNullOrEmpty(cleanQuery)) return;

            try
            {
                string candidate = cleanQuery.Trim().Trim('"');
                if (candidate.StartsWith("~\\") || candidate.StartsWith("~/") || candidate == "~")
                {
                    string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    candidate = candidate.Length <= 2 ? home : IOPath.Combine(home, candidate.Substring(2));
                }
                if (candidate.IndexOf('%') >= 0)
                {
                    candidate = Environment.ExpandEnvironmentVariables(candidate);
                }
                if (candidate.IndexOf('\\') >= 0 || candidate.IndexOf('/') >= 0 ||
                    (candidate.Length >= 2 && candidate[1] == ':'))
                {
                    bool isFile = File.Exists(candidate);
                    bool isDir = !isFile && Directory.Exists(candidate);
                    if ((isFile || isDir) && !ContainsFileLocation(candidate))
                    {
                        AddResultItem(BuildFileResultItem(candidate, isDir), maxItems);
                    }
                }
            }
            catch { }

            if (cleanQuery.Length < 2 || _currentItems.Count >= maxItems) return;

            try
            {
                string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (string.IsNullOrEmpty(desktopDir) || !Directory.Exists(desktopDir)) return;

                string altQuery = ConvertKeyboardLayout(cleanQuery);
                string[] entries = Directory.GetFileSystemEntries(desktopDir);
                List<KeyValuePair<int, string>> matchedFiles = new List<KeyValuePair<int, string>>();
                int scanLimit = Math.Min(entries.Length, 100);
                for (int i = 0; i < scanLimit; i++)
                {
                    string path = entries[i];
                    string name = IOPath.GetFileName(path);
                    if (string.IsNullOrEmpty(name) || string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        FileAttributes attrs = File.GetAttributes(path);
                        if ((attrs & (FileAttributes.Hidden | FileAttributes.System)) == (FileAttributes.Hidden | FileAttributes.System))
                        {
                            continue;
                        }
                    }
                    catch { continue; }

                    if (ContainsFileLocation(path)) continue;

                    int score = 999;
                    if (name.StartsWith(cleanQuery, StringComparison.OrdinalIgnoreCase)) score = 0;
                    else if (name.IndexOf(cleanQuery, StringComparison.OrdinalIgnoreCase) >= 0) score = 2;
                    else if (!string.IsNullOrEmpty(altQuery) && !string.Equals(altQuery, cleanQuery, StringComparison.Ordinal))
                    {
                        if (name.StartsWith(altQuery, StringComparison.OrdinalIgnoreCase)) score = 4;
                        else if (name.IndexOf(altQuery, StringComparison.OrdinalIgnoreCase) >= 0) score = 6;
                    }
                    if (score < 100) matchedFiles.Add(new KeyValuePair<int, string>(score, path));
                }

                matchedFiles.Sort(delegate(KeyValuePair<int, string> a, KeyValuePair<int, string> b)
                {
                    int c = a.Key.CompareTo(b.Key);
                    return c != 0 ? c : string.Compare(IOPath.GetFileName(a.Value), IOPath.GetFileName(b.Value), StringComparison.CurrentCultureIgnoreCase);
                });

                int added = 0;
                for (int i = 0; i < matchedFiles.Count && _currentItems.Count < maxItems && added < 4; i++)
                {
                    string p = matchedFiles[i].Value;
                    bool isDir = Directory.Exists(p);
                    AddResultItem(BuildFileResultItem(p, isDir), maxItems);
                    added++;
                }
            }
            catch { }
        }

        private SpotlightResultItem BuildFileResultItem(string fullPath, bool isDir)
        {
            string name = IOPath.GetFileName(fullPath);
            if (string.IsNullOrEmpty(name)) name = fullPath;

            ImageSource ico = null;
            if (!isDir && ShellController.Instance != null)
            {
                try { ico = ShellController.Instance.ExtractHighResIcon(fullPath, 0); } catch { }
            }

            string capPath = fullPath;
            return new SpotlightResultItem
            {
                Title = name,
                Subtitle = isDir ? "Папка • Рабочий стол" : "Файл • Ctrl+Space для Quick Look",
                Badge = isDir ? "Папка" : "Файл",
                Category = isDir ? "Папка" : "Файл",
                SfIconName = isDir ? "folder" : "note",
                Icon = ico,
                FileLocation = fullPath,
                FrecencyKey = "file:" + fullPath,
                PrimaryActionLabel = "Открыть (Enter)",
                OnExecute = delegate { ShellController.RunProcess(capPath, ""); }
            };
        }

        // =====================================================================
        // FRECENCY, FUZZY + TYPO SCORER, WINDOWS SEARCH, WINDOWS & BOOKMARKS
        // =====================================================================

        private sealed class FrecencyEntry
        {
            public int Count { get; set; }
            public long LastUsedUtcTicks { get; set; }
        }

        private sealed class BookmarkEntry
        {
            public string Title;
            public string Url;
            public string Browser;
        }

        private static readonly object _frecencyLock = new object();
        private static Dictionary<string, FrecencyEntry> _frecencyMap;
        private static readonly object _bmLock = new object();
        private static List<BookmarkEntry> _cachedBookmarks;
        private static DateTime _bookmarksCacheTimeUtc = DateTime.MinValue;

        private int _searchGeneration = 0;
        private DispatcherTimer _winSearchDebounceTimer;
        private string _pendingWinSearchQuery = "";

        private static string GetFrecencyPath()
        {
            string dir = (ShellController.Instance != null && !string.IsNullOrEmpty(ShellController.Instance.BaseDir))
                ? ShellController.Instance.BaseDir
                : AppDomain.CurrentDomain.BaseDirectory;
            return IOPath.Combine(dir, "spotlight_frecency.json");
        }

        private static void EnsureFrecencyLoaded()
        {
            lock (_frecencyLock)
            {
                if (_frecencyMap != null) return;
                _frecencyMap = new Dictionary<string, FrecencyEntry>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    string path = GetFrecencyPath();
                    if (!File.Exists(path)) return;
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, FrecencyEntry> loaded = ser.Deserialize<Dictionary<string, FrecencyEntry>>(json);
                    if (loaded != null)
                    {
                        foreach (KeyValuePair<string, FrecencyEntry> kvp in loaded)
                        {
                            if (!string.IsNullOrEmpty(kvp.Key) && kvp.Value != null)
                            {
                                _frecencyMap[kvp.Key] = kvp.Value;
                            }
                        }
                    }
                }
                catch { }
            }
        }

        public static void RecordFrecencyUse(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            lock (_frecencyLock)
            {
                EnsureFrecencyLoaded();
                FrecencyEntry entry;
                if (!_frecencyMap.TryGetValue(key, out entry) || entry == null)
                {
                    entry = new FrecencyEntry();
                    _frecencyMap[key] = entry;
                }
                entry.Count++;
                entry.LastUsedUtcTicks = DateTime.UtcNow.Ticks;

                try
                {
                    string path = GetFrecencyPath();
                    string tmp = path + ".tmp";
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    string json = ser.Serialize(_frecencyMap);
                    File.WriteAllText(tmp, json, Encoding.UTF8);
                    if (File.Exists(path)) File.Replace(tmp, path, null, true);
                    else File.Move(tmp, path);
                }
                catch { }
            }
        }

        public static double GetFrecencyBoost(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0.0;
            lock (_frecencyLock)
            {
                EnsureFrecencyLoaded();
                FrecencyEntry entry;
                if (!_frecencyMap.TryGetValue(key, out entry) || entry == null || entry.Count <= 0)
                    return 0.0;
                double ageDays = Math.Max(0.0, (DateTime.UtcNow - new DateTime(entry.LastUsedUtcTicks, DateTimeKind.Utc)).TotalDays);
                double decay = 1.0 / (1.0 + ageDays / 7.0);
                return Math.Min(18.0, entry.Count * 2.5 * decay);
            }
        }

        public static int ComputeFuzzyScore(string target, string query, string altQuery)
        {
            if (string.IsNullOrEmpty(target) || string.IsNullOrEmpty(query)) return 999;
            int best = ScoreSingleVariant(target, query, 0);
            if (!string.IsNullOrEmpty(altQuery) && !string.Equals(altQuery, query, StringComparison.Ordinal))
            {
                int alt = ScoreSingleVariant(target, altQuery, 4);
                if (alt < best) best = alt;
            }
            return best;
        }

        private static int ScoreSingleVariant(string target, string q, int penalty)
        {
            string t = target.ToLowerInvariant();
            string ql = q.ToLowerInvariant();

            if (t == ql) return penalty;
            if (t.StartsWith(ql, StringComparison.Ordinal)) return penalty + 1;

            int subIdx = t.IndexOf(ql, StringComparison.Ordinal);
            if (subIdx >= 0)
            {
                bool wordBoundary = (subIdx == 0 || t[subIdx - 1] == ' ' || t[subIdx - 1] == '-' || t[subIdx - 1] == '_');
                return penalty + (wordBoundary ? 2 : 5);
            }

            // Subsequence match
            int qi = 0;
            int gaps = 0;
            for (int ti = 0; ti < t.Length && qi < ql.Length; ti++)
            {
                if (t[ti] == ql[qi]) qi++;
                else if (qi > 0) gaps++;
            }
            if (qi == ql.Length && gaps <= ql.Length * 3)
            {
                return penalty + 12 + Math.Min(10, gaps);
            }

            // Bounded Levenshtein typo tolerance on short tokens >= 4 chars
            if (ql.Length >= 4 && ql.Length <= 18)
            {
                string[] tokens = t.Split(new char[] { ' ', '-', '_', '.', '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < tokens.Length; i++)
                {
                    string tok = tokens[i];
                    if (Math.Abs(tok.Length - ql.Length) > 2) continue;
                    int dist = BoundedLevenshtein(tok, ql, ql.Length >= 7 ? 2 : 1);
                    if (dist <= (ql.Length >= 7 ? 2 : 1))
                    {
                        return penalty + 24 + dist * 4;
                    }
                }
            }
            return 999;
        }

        private static int BoundedLevenshtein(string a, string b, int maxDist)
        {
            int la = a.Length;
            int lb = b.Length;
            if (Math.Abs(la - lb) > maxDist) return maxDist + 1;
            int[] prev = new int[lb + 1];
            int[] curr = new int[lb + 1];
            for (int j = 0; j <= lb; j++) prev[j] = j;
            for (int i = 1; i <= la; i++)
            {
                curr[0] = i;
                int rowMin = curr[0];
                for (int j = 1; j <= lb; j++)
                {
                    int cost = (a[i - 1] == b[j - 1]) ? 0 : 1;
                    int v = Math.Min(Math.Min(curr[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                    curr[j] = v;
                    if (v < rowMin) rowMin = v;
                }
                if (rowMin > maxDist) return maxDist + 1;
                int[] tmp = prev;
                prev = curr;
                curr = tmp;
            }
            return prev[lb];
        }

        private static int ScoreAppMatch(AppCatalogEntry item, string query, string altQuery)
        {
            string title = item.Title ?? "";
            string exe = IOPath.GetFileNameWithoutExtension(item.Cmd ?? "");
            int sTitle = ComputeFuzzyScore(title, query, altQuery);
            int sExe = ComputeFuzzyScore(exe, query, altQuery);
            int best = Math.Min(sTitle, sExe < 999 ? sExe + 1 : 999);
            if (best < 100)
            {
                double boost = GetFrecencyBoost("app:" + (item.Cmd ?? item.Title ?? ""));
                best = Math.Max(0, best - (int)Math.Round(boost));
            }
            return best;
        }

        private void ScheduleAsyncWindowsSearch(string rawQuery)
        {
            int myGen = ++_searchGeneration;
            string q = (rawQuery ?? "").Trim();
            if (q.Length < 2 || q.StartsWith("?") || q.StartsWith("$") ||
                q.StartsWith(">") || q.StartsWith("cb ", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            _pendingWinSearchQuery = q;

            if (_winSearchDebounceTimer == null)
            {
                _winSearchDebounceTimer = new DispatcherTimer();
                _winSearchDebounceTimer.Interval = TimeSpan.FromMilliseconds(110);
                _winSearchDebounceTimer.Tick += delegate
                {
                    _winSearchDebounceTimer.Stop();
                    int gen = _searchGeneration;
                    string runQ = _pendingWinSearchQuery;
                    if (string.IsNullOrEmpty(runQ) || runQ.Length < 2) return;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        List<string> hits = QueryWindowsSearchIndex(runQ, 8);
                        if (hits.Count == 0 || Dispatcher.HasShutdownStarted) return;
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (gen != _searchGeneration || !IsVisible) return;
                            bool added = false;
                            for (int i = 0; i < hits.Count && _currentItems.Count < 14; i++)
                            {
                                string path = hits[i];
                                if (ContainsFileLocation(path)) continue;
                                bool isDir = Directory.Exists(path);
                                if (!isDir && !File.Exists(path)) continue;
                                AddResultItem(BuildFileResultItem(path, isDir), 14);
                                added = true;
                            }
                            if (added)
                            {
                                _topDivider.Visibility = Visibility.Visible;
                                _panesContainer.Visibility = Visibility.Visible;
                                UpdateSelectionVisuals(false);
                            }
                        }));
                    });
                };
            }
            _winSearchDebounceTimer.Stop();
            _winSearchDebounceTimer.Start();
        }

        public static List<string> QueryWindowsSearchIndex(string query, int topCount)
        {
            List<string> paths = new List<string>();
            if (string.IsNullOrEmpty(query) || query.Length < 2) return paths;
            try
            {
                string escaped = query.Replace("'", "''").Replace("%", "").Replace("_", "").Replace("[", "").Replace("]", "");
                if (string.IsNullOrEmpty(escaped)) return paths;
                string sql = "SELECT TOP " + Math.Max(1, Math.Min(20, topCount)).ToString(CultureInfo.InvariantCulture) +
                             " System.ItemPathDisplay FROM SystemIndex WHERE System.ItemName LIKE '%" + escaped + "%'";
                using (OleDbConnection conn = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';"))
                {
                    conn.Open();
                    using (OleDbCommand cmd = new OleDbCommand(sql, conn))
                    {
                        cmd.CommandTimeout = 2;
                        using (OleDbDataReader rdr = cmd.ExecuteReader())
                        {
                            while (rdr != null && rdr.Read())
                            {
                                if (rdr.IsDBNull(0)) continue;
                                string p = rdr.GetString(0);
                                if (!string.IsNullOrEmpty(p) && p.Length > 2 && p[1] == ':')
                                {
                                    paths.Add(p);
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return paths;
        }

        private void PopulateOpenWindowResults(string cleanQuery, int maxItems)
        {
            if (ShellController.Instance == null) return;
            try
            {
                string alt = ConvertKeyboardLayout(cleanQuery);
                List<OpenWindowEntry> wins = ShellController.Instance.GetOpenApplicationWindows();
                int added = 0;
                for (int i = 0; i < wins.Count && added < 3 && _currentItems.Count < maxItems; i++)
                {
                    OpenWindowEntry w = wins[i];
                    if (w == null || w.Hwnd == IntPtr.Zero) continue;
                    string label = !string.IsNullOrEmpty(w.WindowTitle) ? w.WindowTitle : w.AppTitle;
                    int score = Math.Min(ComputeFuzzyScore(label ?? "", cleanQuery, alt),
                                         ComputeFuzzyScore(w.AppTitle ?? "", cleanQuery, alt));
                    if (score <= 18)
                    {
                        IntPtr hwnd = w.Hwnd;
                        uint pid = w.Pid;
                        AddResultItem(new SpotlightResultItem
                        {
                            Title = label,
                            Subtitle = "Открытое окно • " + (w.AppTitle ?? w.ProcessName ?? ""),
                            Badge = "Окно",
                            Category = "Открытое окно",
                            SfIconName = "windows",
                            Icon = w.Icon ?? GetShellIcon("finder.png"),
                            FrecencyKey = "win:" + (w.ProcessName ?? ""),
                            PrimaryActionLabel = "Перейти (Enter)",
                            OnExecute = delegate
                            {
                                if (ShellController.Instance != null)
                                    ShellController.Instance.RevealWindowForActivation(hwnd);
                                NativeMethods.ForceForegroundWindow(hwnd);
                                if (ShellController.Instance != null)
                                    ShellController.Instance.NoteWindowActivated(pid, hwnd);
                            }
                        }, maxItems);
                        added++;
                    }
                }
            }
            catch { }
        }

        private void PopulateBookmarkResults(string cleanQuery, int maxItems)
        {
            try
            {
                List<BookmarkEntry> bms = LoadBrowserBookmarksCached();
                if (bms == null || bms.Count == 0) return;
                string alt = ConvertKeyboardLayout(cleanQuery);
                int added = 0;
                for (int i = 0; i < bms.Count && added < 3 && _currentItems.Count < maxItems; i++)
                {
                    BookmarkEntry bm = bms[i];
                    int score = ComputeFuzzyScore(bm.Title, cleanQuery, alt);
                    if (score > 16 && !string.IsNullOrEmpty(bm.Url) &&
                        bm.Url.IndexOf(cleanQuery, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        score = 16;
                    }
                    if (score <= 16)
                    {
                        string url = bm.Url;
                        AddResultItem(new SpotlightResultItem
                        {
                            Title = bm.Title,
                            Subtitle = bm.Browser + " • " + bm.Url,
                            Badge = "Закладка",
                            Category = "Закладка браузера",
                            SfIconName = "web",
                            Icon = GetShellIcon("chrome.png"),
                            FrecencyKey = "bm:" + url,
                            PrimaryActionLabel = "Открыть (Enter)",
                            OnExecute = delegate { ShellController.RunProcess(url, ""); }
                        }, maxItems);
                        added++;
                    }
                }
            }
            catch { }
        }

        private static List<BookmarkEntry> LoadBrowserBookmarksCached()
        {
            lock (_bmLock)
            {
                if (_cachedBookmarks != null && (DateTime.UtcNow - _bookmarksCacheTimeUtc).TotalMinutes < 5.0)
                {
                    return _cachedBookmarks;
                }
                List<BookmarkEntry> result = new List<BookmarkEntry>();
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string[] names = new string[] { "Chrome", "Edge", "Brave", "Yandex" };
                string[] paths = new string[]
                {
                    IOPath.Combine(local, @"Google\Chrome\User Data\Default\Bookmarks"),
                    IOPath.Combine(local, @"Microsoft\Edge\User Data\Default\Bookmarks"),
                    IOPath.Combine(local, @"BraveSoftware\Brave-Browser\User Data\Default\Bookmarks"),
                    IOPath.Combine(local, @"Yandex\YandexBrowser\User Data\Default\Bookmarks")
                };

                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 8 * 1024 * 1024;
                for (int i = 0; i < paths.Length; i++)
                {
                    try
                    {
                        if (!File.Exists(paths[i])) continue;
                        string json = File.ReadAllText(paths[i], Encoding.UTF8);
                        Dictionary<string, object> root = ser.DeserializeObject(json) as Dictionary<string, object>;
                        if (root == null || !root.ContainsKey("roots")) continue;
                        Dictionary<string, object> roots = root["roots"] as Dictionary<string, object>;
                        if (roots == null) continue;
                        foreach (object sub in roots.Values)
                        {
                            CollectBookmarkNodes(sub as Dictionary<string, object>, names[i], result, 0);
                        }
                    }
                    catch { }
                }
                _cachedBookmarks = result;
                _bookmarksCacheTimeUtc = DateTime.UtcNow;
                return result;
            }
        }

        private static void CollectBookmarkNodes(Dictionary<string, object> node, string browser, List<BookmarkEntry> outList, int depth)
        {
            if (node == null || depth > 8 || outList.Count > 1500) return;
            object typeObj;
            if (node.TryGetValue("type", out typeObj) && string.Equals(typeObj as string, "url", StringComparison.OrdinalIgnoreCase))
            {
                object nameObj, urlObj;
                if (node.TryGetValue("name", out nameObj) && node.TryGetValue("url", out urlObj))
                {
                    string name = nameObj as string;
                    string url = urlObj as string;
                    if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(url))
                    {
                        outList.Add(new BookmarkEntry { Title = name, Url = url, Browser = browser });
                    }
                }
                return;
            }
            object childrenObj;
            if (node.TryGetValue("children", out childrenObj))
            {
                object[] arr = childrenObj as object[];
                if (arr != null)
                {
                    for (int i = 0; i < arr.Length; i++)
                    {
                        CollectBookmarkNodes(arr[i] as Dictionary<string, object>, browser, outList, depth + 1);
                    }
                }
            }
        }

        public static string ConvertKeyboardLayout(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            const string en = "`~qwertyuiop[]asdfghjkl;'zxcvbnm,.QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>";
            const string ru = "ёЁйцукенгшщзхъфывапролджэячсмитьбюЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ";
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

    }
}
