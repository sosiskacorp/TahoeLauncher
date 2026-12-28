using System;
using System.Collections.Generic;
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
    public partial class TopBarWindow : Window, IThemeRefreshable
    {
        private void CloseActiveMenuPopup()
        {
            try
            {
                Popup oldPopup = _activeMenuPopup;
                Border oldBtn = _activeMenuButton;
                _activeMenuPopup = null;
                _activeMenuButton = null;
                if (oldBtn != null) oldBtn.Background = Brushes.Transparent;
                if (oldPopup != null && oldPopup.IsOpen)
                {
                    oldPopup.IsOpen = false;
                }
            }
            catch { }
        }


        private void CheckMenuScrubAtScreenPoint(int screenX, int screenY)
        {
            for (int i = 0; i < _leftMenuEntries.Count; i++)
            {
                MenuButtonEntry entry = _leftMenuEntries[i];
                if (entry.Button == null || !entry.Button.IsVisible) continue;
                if (ReferenceEquals(entry.Button, _activeMenuButton)) continue;
                try
                {
                    Point topLeft = entry.Button.PointToScreen(new Point(0.0, 0.0));
                    Point bottomRight = entry.Button.PointToScreen(new Point(entry.Button.ActualWidth, entry.Button.ActualHeight));
                    if (screenX >= topLeft.X && screenX <= bottomRight.X &&
                        screenY >= topLeft.Y && screenY <= bottomRight.Y)
                    {
                        ShowMenuDropdown(entry.Button, entry.Builder(), true);
                        return;
                    }
                }
                catch { }
            }
        }

        private void ShowMenuDropdown(FrameworkElement anchor, List<FrameworkElement> items, bool isScrub)
        {
            if (_suspendedForFullscreen && !_edgeRevealed)
            {
                CloseActiveMenuPopup();
                return;
            }

            Border anchorBtn = anchor as Border;

            if (_activeMenuPopup != null && _activeMenuPopup.IsOpen)
            {
                FrameworkElement prevTarget = _activeMenuPopup.PlacementTarget as FrameworkElement;
                if (isScrub && ReferenceEquals(prevTarget, anchor)) return;

                Popup oldPopup = _activeMenuPopup;
                Border oldBtn = _activeMenuButton;
                _activeMenuPopup = null;
                _activeMenuButton = null;
                if (oldBtn != null) oldBtn.Background = Brushes.Transparent;
                oldPopup.IsOpen = false;

                if (!isScrub && ReferenceEquals(prevTarget, anchor))
                {
                    return;
                }
            }

            if (isScrub)
            {
                _lastMenuClosedTarget = null;
            }
            else if (anchor != null && anchor == _lastMenuClosedTarget &&
                     (DateTime.UtcNow - _lastMenuClosedAt).TotalMilliseconds < 220.0)
            {
                _lastMenuClosedTarget = null;
                return;
            }

            Popup popup = new Popup();
            popup.AllowsTransparency = true;
            popup.PlacementTarget = anchor;
            popup.Placement = PlacementMode.Bottom;
            popup.VerticalOffset = 3;
            popup.StaysOpen = false;
            popup.PopupAnimation = PopupAnimation.Fade;

            Border outer = new Border();
            outer.Margin = new Thickness(10, 4, 10, 14);
            outer.Background = LiquidGlassTheme.CreateCardGlassBrush(true);
            outer.BorderBrush = LiquidGlassTheme.CreateOuterHairlineBorderBrush();
            outer.BorderThickness = new Thickness(1);
            outer.CornerRadius = new CornerRadius(10);
            outer.MinWidth = 236;
            outer.Effect = LiquidGlassTheme.CreateSoftShadow(20.0, 6.0, 0.50);

            Grid outerInner = new Grid();
            outerInner.SizeChanged += delegate
            {
                double w = outerInner.ActualWidth;
                double h = outerInner.ActualHeight;
                if (w > 0.0 && h > 0.0)
                {
                    RectangleGeometry clip = new RectangleGeometry(new Rect(0.0, 0.0, w, h), 9.0, 9.0);
                    if (clip.CanFreeze) clip.Freeze();
                    outerInner.Clip = clip;
                }
            };

            outerInner.Children.Add(LiquidGlassTheme.CreateInnerRimOverlay(new CornerRadius(10)));

            Border menuSheen = new Border
            {
                Height = 20.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            outerInner.Children.Add(menuSheen);

            StackPanel stack = new StackPanel { Margin = new Thickness(5) };
            foreach (FrameworkElement el in items)
            {
                stack.Children.Add(el);
            }
            outerInner.Children.Add(stack);
            outer.Child = outerInner;
            popup.Child = outer;

            UIElement attachedPopupRoot = null;
            MouseEventHandler scrubMoveHandler = null;

            popup.Opened += delegate
            {
                try
                {
                    HwndSource popupSource = PresentationSource.FromVisual(outer) as HwndSource;
                    UIElement popupRoot = popupSource != null ? (popupSource.RootVisual as UIElement) : null;
                    if (popupRoot != null)
                    {
                        attachedPopupRoot = popupRoot;
                        scrubMoveHandler = delegate(object ms, MouseEventArgs me)
                        {
                            if (!ReferenceEquals(_activeMenuPopup, popup) || !popup.IsOpen) return;
                            NativeMethods.POINT pt;
                            if (!NativeMethods.GetCursorPos(out pt)) return;
                            CheckMenuScrubAtScreenPoint(pt.X, pt.Y);
                        };
                        popupRoot.AddHandler(UIElement.PreviewMouseMoveEvent, scrubMoveHandler, true);
                    }
                }
                catch { }
            };

            popup.Closed += delegate
            {
                if (attachedPopupRoot != null && scrubMoveHandler != null)
                {
                    try { attachedPopupRoot.RemoveHandler(UIElement.PreviewMouseMoveEvent, scrubMoveHandler); } catch { }
                    attachedPopupRoot = null;
                    scrubMoveHandler = null;
                }
                _lastMenuClosedTarget = anchor;
                _lastMenuClosedAt = DateTime.UtcNow;
                if (ReferenceEquals(_activeMenuButton, anchorBtn) && anchorBtn != null)
                {
                    anchorBtn.Background = anchorBtn.IsMouseOver ? (_currentUseDarkFg ? _barHoverLightBrush : _barHoverBrush) : Brushes.Transparent;
                }
                if (ReferenceEquals(_activeMenuPopup, popup))
                {
                    _activeMenuPopup = null;
                    _activeMenuButton = null;
                }
                UpdateTopBarBackdrop(false);
            };

            _activeMenuPopup = popup;
            _activeMenuButton = anchorBtn;
            if (anchorBtn != null) anchorBtn.Background = _currentUseDarkFg ? _barActivePillLightBrush : _barActivePillBrush;
            UpdateTopBarBackdrop(false);
            popup.IsOpen = true;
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

        private FrameworkElement CreateDropdownItem(string label, string shortcut, Action action)
        {
            return CreateDropdownItem(label, shortcut, action, null);
        }

        private FrameworkElement CreateDropdownItem(string label, string shortcut, Action action, string sfIcon)
        {
            Border itemBorder = new Border();
            itemBorder.CornerRadius = new CornerRadius(5);
            itemBorder.MinHeight = 23.0;
            itemBorder.Padding = new Thickness(7, 2.5, 9, 2.5);
            itemBorder.Background = Brushes.Transparent;

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Brush normalIconBrush = LiquidGlassTheme.SecondaryTextBrush;
            Brush normalTextBrush = LiquidGlassTheme.PrimaryTextBrush;
            Brush normalShortcutBrush = LiquidGlassTheme.MutedTextBrush;

            UIElement iconElem = null;
            if (!string.IsNullOrEmpty(sfIcon))
            {
                iconElem = LiquidGlassTheme.CreateSfIcon(sfIcon, 13.0, normalIconBrush);
                FrameworkElement iconFe = iconElem as FrameworkElement;
                if (iconFe != null)
                {
                    iconFe.VerticalAlignment = VerticalAlignment.Center;
                    iconFe.HorizontalAlignment = HorizontalAlignment.Center;
                }
                Grid.SetColumn(iconElem, 0);
                g.Children.Add(iconElem);
            }

            TextBlock lbl = new TextBlock
            {
                Text = label,
                FontSize = 12.8,
                Foreground = normalTextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(lbl, 1);
            g.Children.Add(lbl);

            TextBlock sc = null;
            bool useCompact = ShellController.Instance == null || ShellController.Instance.Config == null || ShellController.Instance.Config.UseCompactKeySymbols;
            string formattedShortcut = LiquidGlassTheme.FormatShortcutHint(shortcut, useCompact);
            if (!string.IsNullOrEmpty(formattedShortcut))
            {
                sc = new TextBlock
                {
                    Text = formattedShortcut,
                    FontSize = 11.5,
                    Foreground = normalShortcutBrush,
                    Margin = new Thickness(18, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(sc, 2);
                g.Children.Add(sc);
            }

            itemBorder.Child = g;

            itemBorder.MouseEnter += delegate(object s, MouseEventArgs e)
            {
                itemBorder.Background = LiquidGlassTheme.AccentBlueBrush;
                lbl.Foreground = Brushes.White;
                if (sc != null) sc.Foreground = _menuShortcutHoverBrush;
                if (iconElem != null) TintSfIcon(iconElem, Brushes.White);
            };
            itemBorder.MouseLeave += delegate(object s, MouseEventArgs e)
            {
                itemBorder.Background = Brushes.Transparent;
                lbl.Foreground = normalTextBrush;
                if (sc != null) sc.Foreground = normalShortcutBrush;
                if (iconElem != null) TintSfIcon(iconElem, normalIconBrush);
            };
            itemBorder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (_activeMenuPopup != null) _activeMenuPopup.IsOpen = false;
                if (action != null) action();
            };
            return itemBorder;
        }

        private FrameworkElement CreateDropdownSeparator()
        {
            Border sep = new Border();
            sep.Height = 1;
            sep.Background = LiquidGlassTheme.DividerBrush;
            sep.Margin = new Thickness(10, 4, 10, 4);
            return sep;
        }

        private List<FrameworkElement> BuildSystemMenuItems()
        {
            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("О системе", "", delegate() { ShellController.Instance.ShowAboutSystem(); }, "info"));
            list.Add(CreateDropdownItem("Настройки лаунчера...", GetHotkeyDisplayString("LauncherSettings"), delegate() { ShellController.Instance.ShowLauncherSettings(); }, "settings"));
            if (!NativeMethods.IsCurrentProcessElevated())
            {
                list.Add(CreateDropdownItem("Перезапустить от администратора", "", delegate()
                {
                    if (ShellController.Instance != null) ShellController.Instance.RestartAsAdministrator();
                }, "shield"));
            }
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Параметры Windows...", "Win+I", delegate() { ShellController.RunProcess("explorer.exe", "ms-settings:"); }, "settings"));
            list.Add(CreateDropdownItem("Microsoft Store...", "", delegate() { ShellController.RunProcess("explorer.exe", "ms-windows-store:"); }, "apps"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Mission Control (все окна)", GetHotkeyDisplayString("MissionControl"), delegate() { ShellController.Instance.ToggleWindowSwitcher(); }, "spaces"));
            list.Add(CreateDropdownItem("Постановщик (Stage Manager)", "", delegate() { ShellController.Instance.ToggleStageManager(); }, "stage"));
            list.Add(CreateDropdownItem("Фоновые задачи и трей...", GetHotkeyDisplayString("BackgroundTasks"), delegate() { ShellController.Instance.ToggleBackgroundTasks(); }, "chevron-up"));
            list.Add(CreateDropdownItem("Диспетчер задач...", "Ctrl+Shift+Esc", delegate() { ShellController.RunProcess("taskmgr.exe", ""); }, "cpu"));
            list.Add(CreateDropdownItem("Закрыть активное окно", "Alt+F4", delegate()
            {
                IntPtr h = ShellController.Instance.LastExternalForegroundHwnd;
                if (h != IntPtr.Zero) NativeMethods.PostMessage(h, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }, "close"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Спящий режим", "", delegate()
            {
                NativeMethods.SetSuspendState(false, false, false);
            }, "sleep"));
            list.Add(CreateDropdownItem("Перезагрузка...", "", delegate()
            {
                if (MessageBox.Show(this, "Перезагрузить компьютер сейчас?", "Перезагрузка",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    ShellController.Instance.IsCleanShutdown = true;
                    NativeMethods.RestoreAllNativeShell();
                    ShellController.RunProcess("shutdown.exe", "/r /t 0");
                }
            }, "restart"));
            list.Add(CreateDropdownItem("Выключение...", "", delegate()
            {
                if (MessageBox.Show(this, "Выключить компьютер сейчас?", "Выключение",
                        MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    ShellController.Instance.IsCleanShutdown = true;
                    NativeMethods.RestoreAllNativeShell();
                    ShellController.RunProcess("shutdown.exe", "/s /t 0");
                }
            }, "power"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Заблокировать экран", "Win+L", delegate() { NativeMethods.LockWorkStation(); }, "lock"));
            list.Add(CreateDropdownItem("Выход из лаунчера", "", delegate() { ShellController.Instance.ShutdownAndRestoreWindows(); }, "power"));
            return list;
        }

        private List<FrameworkElement> BuildActiveAppMenuItems()
        {
            string app = (ShellController.Instance != null && !string.IsNullOrEmpty(ShellController.Instance.ActiveAppName))
                ? ShellController.Instance.ActiveAppName
                : "Рабочий стол";
            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("Настройки лаунчера...", "Win+Shift+A", delegate() { if (ShellController.Instance != null) ShellController.Instance.ShowLauncherSettings(); }, "settings"));
            list.Add(CreateDropdownItem("О системе", "", delegate() { if (ShellController.Instance != null) ShellController.Instance.ShowAboutSystem(); }, "info"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Свернуть «" + app + "»", "", delegate()
            {
                IntPtr h = ShellController.Instance != null ? ShellController.Instance.LastExternalForegroundHwnd : IntPtr.Zero;
                if (h != IntPtr.Zero) NativeMethods.TryMinimizeWindow(h);
            }, "minimize"));
            list.Add(CreateDropdownItem("Все приложения", "Win", delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleLaunchpad(); }, "apps"));
            list.Add(CreateDropdownItem("Обзор окон", "", delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleWindowSwitcher(); }, "spaces"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Закрыть «" + app + "»", "Alt+F4", delegate()
            {
                IntPtr h = ShellController.Instance != null ? ShellController.Instance.LastExternalForegroundHwnd : IntPtr.Zero;
                if (h != IntPtr.Zero) NativeMethods.PostMessage(h, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }, "close"));
            return list;
        }

        private List<FrameworkElement> BuildFileMenuItems()
        {
            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("Новое окно Проводника", "Win+E", delegate() { ShellController.RunProcess("explorer.exe", ""); }, "folder"));
            list.Add(CreateDropdownItem("Открыть Терминал", "", delegate() { ShellController.RunProcess("wt.exe", ""); }, "terminal"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Папка «Рабочий стол»", "", delegate()
            {
                ShellController.RunProcess("explorer.exe", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            }, "desktop"));
            list.Add(CreateDropdownItem("Скриншот области...", "Win+Shift+S", delegate()
            {
                ShellController.Instance.LaunchScreenshotTool();
            }, "screenshot"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Очистить Корзину...", "", delegate()
            {
                NativeMethods.EmptyRecycleBinAsync();
            }, "trash"));
            list.Add(CreateDropdownItem("Закрыть окно", "Alt+F4", delegate()
            {
                IntPtr h = ShellController.Instance.LastExternalForegroundHwnd;
                if (h != IntPtr.Zero) NativeMethods.PostMessage(h, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }, "close"));
            return list;
        }

        private void SendShortcutToLastWindow(byte vkWithCtrl)
        {
            IntPtr h = ShellController.Instance.LastExternalForegroundHwnd;
            if (h != IntPtr.Zero) NativeMethods.SetForegroundWindow(h);
            Thread.Sleep(40);
            NativeMethods.SelfKey(0x11, 0);
            NativeMethods.SelfKey(vkWithCtrl, 0);
            NativeMethods.SelfKey(vkWithCtrl, 2);
            NativeMethods.SelfKey(0x11, 2);
        }

        private List<FrameworkElement> BuildEditMenuItems()
        {
            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("Отменить", "Ctrl+Z", delegate() { SendShortcutToLastWindow(0x5A); }, "chevron-left"));
            list.Add(CreateDropdownItem("Повторить", "Ctrl+Y", delegate() { SendShortcutToLastWindow(0x59); }, "chevron-right"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Вырезать", "Ctrl+X", delegate() { SendShortcutToLastWindow(0x58); }, "minus"));
            list.Add(CreateDropdownItem("Копировать", "Ctrl+C", delegate() { SendShortcutToLastWindow(0x43); }, "note"));
            list.Add(CreateDropdownItem("Вставить", "Ctrl+V", delegate() { SendShortcutToLastWindow(0x56); }, "plus"));
            list.Add(CreateDropdownItem("Выделить всё", "Ctrl+A", delegate() { SendShortcutToLastWindow(0x41); }, "check"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("История буфера обмена", "Ctrl+Alt+V", delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleClipboardHistory(); }, "note"));
            return list;
        }

        private List<FrameworkElement> BuildViewMenuItems()
        {
            bool isDark = LiquidGlassTheme.IsDarkMode;
            bool showWidgets = ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.ShowDesktopWidgets;
            bool dockAutoHide = ShellController.Instance != null && ShellController.Instance.DockAutoHide;
            bool desktopStacks = ShellController.Instance != null && ShellController.Instance.Config != null && ShellController.Instance.Config.EnableDesktopStacks;

            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("Все приложения", "Win", delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleLaunchpad(); }, "apps"));
            list.Add(CreateDropdownItem("Быстрый поиск", "Alt+Пробел", delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleSpotlight(); }, "search"));
            list.Add(CreateDropdownItem("Обзор активных окон", "", delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleWindowSwitcher(); }, "spaces"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem(
                isDark ? "Переключить на Светлую тему" : "Переключить на Тёмную тему",
                "",
                delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleDarkMode(); },
                isDark ? "sun" : "moon"));
            list.Add(CreateDropdownItem(
                showWidgets ? "Скрыть виджеты рабочего стола" : "Показать виджеты рабочего стола",
                "",
                delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleDesktopWidgets(); }, "widgets"));
            list.Add(CreateDropdownItem(
                NativeMethods.AreDesktopIconsVisible() ? "Скрыть значки рабочего стола" : "Показать значки рабочего стола",
                "",
                delegate() { NativeMethods.ToggleDesktopIcons(); }, "eye"));
            list.Add(CreateDropdownItem(
                dockAutoHide ? "Закрепить Dock (всегда виден)" : "Скрывать Dock в полноэкранных окнах",
                "",
                delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleDockAutoHide(); }, "dock"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem(
                "Использовать стопки рабочего стола",
                "Ctrl+Alt+S",
                delegate() { if (ShellController.Instance != null) ShellController.Instance.ToggleDesktopStacks(); },
                desktopStacks ? "check" : "desktop"));
            list.Add(CreateDropdownItem("Сортировать рабочий стол: по типу", "Ctrl+Alt+O", delegate() { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("Kind"); }, "desktop"));
            list.Add(CreateDropdownItem("Сортировать рабочий стол: по имени", "", delegate() { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("Name"); }, "desktop"));
            list.Add(CreateDropdownItem("Сортировать рабочий стол: по дате изменения", "", delegate() { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("DateModified"); }, "desktop"));
            list.Add(CreateDropdownItem("Сортировать рабочий стол: по размеру", "", delegate() { if (ShellController.Instance != null) ShellController.Instance.SortDesktop("Size"); }, "desktop"));
            list.Add(CreateDropdownItem("Упорядочить значки по сетке (Clean Up)", "", delegate() { if (ShellController.Instance != null) ShellController.Instance.CleanUpDesktop(); }, "refresh"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Настройки лаунчера...", "Win+Shift+A", delegate() { if (ShellController.Instance != null) ShellController.Instance.ShowLauncherSettings(); }, "settings"));
            return list;
        }

        private List<FrameworkElement> BuildGoMenuItems()
        {
            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("Рабочий стол", "", delegate()
            {
                ShellController.RunProcess("explorer.exe", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            }, "desktop"));
            list.Add(CreateDropdownItem("Загрузки", "", delegate()
            {
                string dl = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                ShellController.RunProcess("explorer.exe", dl);
            }, "folder"));
            list.Add(CreateDropdownItem("Документы", "", delegate()
            {
                ShellController.RunProcess("explorer.exe", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            }, "note"));
            list.Add(CreateDropdownItem("Папка пользователя", "", delegate()
            {
                ShellController.RunProcess("explorer.exe", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            }, "folder"));
            list.Add(CreateDropdownItem("Этот компьютер", "", delegate()
            {
                ShellController.RunProcess("explorer.exe", "shell:MyComputerFolder");
            }, "disk"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Корзина", "", delegate()
            {
                ShellController.RunProcess("explorer.exe", "shell:RecycleBinFolder");
            }, "trash"));
            return list;
        }

        private List<FrameworkElement> BuildWindowMenuItems()
        {
            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("Mission Control (все окна)", GetHotkeyDisplayString("MissionControl"), delegate() { ShellController.Instance.ToggleWindowSwitcher(); }, "spaces"));
            list.Add(CreateDropdownItem("Постановщик (Stage Manager)", "", delegate() { ShellController.Instance.ToggleStageManager(); }, "stage"));
            list.Add(CreateDropdownItem("Фоновые задачи и трей...", GetHotkeyDisplayString("BackgroundTasks"), delegate() { ShellController.Instance.ToggleBackgroundTasks(); }, "chevron-up"));
            list.Add(CreateDropdownItem("Переключатель программ...", "Alt+Tab", delegate() { ShellController.Instance.ShowAppSwitcher(false); }, "windows"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Макеты привязки (Win + Z)...", "Win+Z", delegate() { SnapHelper.TriggerSnapLayouts(); }, "windows"));
            list.Add(CreateDropdownItem("Привязать окно слева (Snap Left)", "Win+←", delegate() { SnapHelper.SnapLeft(); }, "chevron-left"));
            list.Add(CreateDropdownItem("Привязать окно справа (Snap Right)", "Win+→", delegate() { SnapHelper.SnapRight(); }, "chevron-right"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Разместить: Левая половина", "", delegate() { SnapHelper.TileWindow(IntPtr.Zero, "left"); }, "chevron-left"));
            list.Add(CreateDropdownItem("Разместить: Правая половина", "", delegate() { SnapHelper.TileWindow(IntPtr.Zero, "right"); }, "chevron-right"));
            list.Add(CreateDropdownItem("Разместить: Верхняя половина", "", delegate() { SnapHelper.TileWindow(IntPtr.Zero, "top"); }, "chevron-up"));
            list.Add(CreateDropdownItem("Разместить: Нижняя половина", "", delegate() { SnapHelper.TileWindow(IntPtr.Zero, "bottom"); }, "chevron-down"));
            list.Add(CreateDropdownItem("Разместить: По центру", "", delegate() { SnapHelper.TileWindow(IntPtr.Zero, "center"); }, "windows"));
            list.Add(CreateDropdownItem("Разместить: На весь экран (Fill)", "", delegate() { SnapHelper.TileWindow(IntPtr.Zero, "fill"); }, "maximize"));
            list.Add(CreateDropdownItem("Восстановить размер", "", delegate() { SnapHelper.TileWindow(IntPtr.Zero, "restore"); }, "minimize"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Свернуть окно", "", delegate()
            {
                IntPtr h = ShellController.Instance.LastExternalForegroundHwnd;
                if (h != IntPtr.Zero) NativeMethods.TryMinimizeWindow(h);
            }, "minimize"));
            list.Add(CreateDropdownItem("Развернуть / Восстановить", "", delegate()
            {
                IntPtr h = ShellController.Instance.LastExternalForegroundHwnd;
                if (h != IntPtr.Zero)
                {
                    if (NativeMethods.IsZoomed(h))
                        NativeMethods.ShowWindow(h, NativeMethods.SW_RESTORE);
                    else
                        NativeMethods.ShowWindow(h, NativeMethods.SW_MAXIMIZE);
                }
            }, "maximize"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("Пункт управления", "", delegate() { ShellController.Instance.ToggleControlCenter(); }, "settings"));
            list.Add(CreateDropdownItem("Календарь", "", delegate() { ShellController.Instance.ToggleCalendarPopup(); }, "calendar"));
            return list;
        }

        private void RebuildStaticAppMenus()
        {
            if (_appMenusStack == null) return;
            // Keep Apple logo + active app entries (first 2 items in _leftMenuEntries)
            while (_leftMenuEntries.Count > 2)
            {
                _leftMenuEntries.RemoveAt(_leftMenuEntries.Count - 1);
            }
            _appMenusStack.Children.Clear();
            _showingGlobalAppMenu = false;

            string[] labels = new string[] { "Файл", "Правка", "Вид", "Переход", "Окно", "Справка" };
            Func<List<FrameworkElement>>[] builders = new Func<List<FrameworkElement>>[]
            {
                BuildFileMenuItems,
                BuildEditMenuItems,
                BuildViewMenuItems,
                BuildGoMenuItems,
                BuildWindowMenuItems,
                BuildHelpMenuItems
            };
            for (int i = 0; i < labels.Length; i++)
            {
                Border btn = CreateTextMenuButton(labels[i], builders[i]);
                _appMenusStack.Children.Add(btn);
            }
        }

        private void SyncGlobalAppMenus(IntPtr hwnd)
        {
            if (_appMenusStack == null) return;
            bool enabled = ShellController.Instance != null &&
                           ShellController.Instance.Config != null &&
                           ShellController.Instance.Config.EnableGlobalAppMenu;
            if (!enabled)
            {
                if (_showingGlobalAppMenu)
                {
                    _lastGlobalMenuHwnd = IntPtr.Zero;
                    RebuildStaticAppMenus();
                }
                return;
            }

            if (hwnd == _lastGlobalMenuHwnd) return;
            _lastGlobalMenuHwnd = hwnd;

            if (HasOpenMenu) return;

            List<GlobalMenuEntry> menus = GlobalMenuHelper.ReadTopLevelMenus(hwnd);
            if (menus == null || menus.Count == 0)
            {
                if (_showingGlobalAppMenu) RebuildStaticAppMenus();
                return;
            }

            while (_leftMenuEntries.Count > 2)
            {
                _leftMenuEntries.RemoveAt(_leftMenuEntries.Count - 1);
            }
            _appMenusStack.Children.Clear();
            _showingGlobalAppMenu = true;

            for (int i = 0; i < menus.Count; i++)
            {
                GlobalMenuEntry capturedMenu = menus[i];
                IntPtr targetHwnd = hwnd;
                Border btn = CreateTextMenuButton(capturedMenu.Label, delegate
                {
                    return BuildNativeGlobalSubMenuItems(targetHwnd, capturedMenu);
                });
                _appMenusStack.Children.Add(btn);
            }
        }

        private List<FrameworkElement> BuildNativeGlobalSubMenuItems(IntPtr targetHwnd, GlobalMenuEntry topMenu)
        {
            List<FrameworkElement> items = new List<FrameworkElement>();
            if (topMenu == null) return items;

            if (topMenu.SubMenuHandle == IntPtr.Zero)
            {
                GlobalMenuHelper.InvokeMenuCommand(targetHwnd, topMenu.CommandId);
                return items;
            }

            List<GlobalMenuEntry> sub = GlobalMenuHelper.ReadSubMenuItems(targetHwnd, topMenu.SubMenuHandle, topMenu.Position);
            for (int i = 0; i < sub.Count; i++)
            {
                GlobalMenuEntry entry = sub[i];
                if (entry.IsSeparator)
                {
                    items.Add(CreateDropdownSeparator());
                    continue;
                }
                string label = entry.IsChecked ? ("\u2713 " + entry.Label) : entry.Label;
                if (entry.SubMenuHandle != IntPtr.Zero)
                {
                    // Flatten nested Win32 submenu header + items cleanly
                    IntPtr nestedHandle = entry.SubMenuHandle;
                    int nestedPos = entry.Position;
                    items.Add(CreateDropdownItem(label + "  \u203A", entry.Shortcut, delegate
                    {
                        List<GlobalMenuEntry> nested = GlobalMenuHelper.ReadSubMenuItems(targetHwnd, nestedHandle, nestedPos);
                        if (nested.Count > 0)
                        {
                            List<FrameworkElement> nestedUi = new List<FrameworkElement>();
                            for (int j = 0; j < nested.Count; j++)
                            {
                                GlobalMenuEntry ne = nested[j];
                                if (ne.IsSeparator) { nestedUi.Add(CreateDropdownSeparator()); continue; }
                                uint nCmd = ne.CommandId;
                                bool nDis = ne.IsDisabled;
                                string nLabel = ne.IsChecked ? ("\u2713 " + ne.Label) : ne.Label;
                                nestedUi.Add(CreateDropdownItem(nLabel, ne.Shortcut, delegate
                                {
                                    if (!nDis) GlobalMenuHelper.InvokeMenuCommand(targetHwnd, nCmd);
                                }));
                            }
                            ShowMenuDropdown(_activeAppText, nestedUi, false);
                        }
                    }));
                }
                else
                {
                    uint cmdId = entry.CommandId;
                    bool disabled = entry.IsDisabled;
                    FrameworkElement row = CreateDropdownItem(label, entry.Shortcut, delegate
                    {
                        if (!disabled) GlobalMenuHelper.InvokeMenuCommand(targetHwnd, cmdId);
                    });
                    if (disabled) row.Opacity = 0.45;
                    items.Add(row);
                }
            }
            return items;
        }

        private List<FrameworkElement> BuildHelpMenuItems()
        {
            List<FrameworkElement> list = new List<FrameworkElement>();
            list.Add(CreateDropdownItem("Командная палитра и поиск...", "Alt+Пробел", delegate() { ShellController.Instance.ToggleSpotlight(); }, "search"));
            list.Add(CreateDropdownItem("Настройки лаунчера...", GetHotkeyDisplayString("LauncherSettings"), delegate() { ShellController.Instance.ShowLauncherSettings(); }, "settings"));
            list.Add(CreateDropdownSeparator());
            list.Add(CreateDropdownItem("О системе", "", delegate() { ShellController.Instance.ShowAboutSystem(); }, "info"));
            return list;
        }

    }
}
