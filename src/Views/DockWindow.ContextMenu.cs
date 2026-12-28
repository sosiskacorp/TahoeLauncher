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
    public partial class DockWindow : Window, IThemeRefreshable
    {
        private void CloseDockContextMenu()
        {
            try
            {
                Popup p = _dockContextMenuPopup;
                _dockContextMenuPopup = null;
                if (p != null && p.IsOpen)
                {
                    p.IsOpen = false;
                }
            }
            catch { }
        }


        private void ShowDockContextMenu(DockAppItem item)
        {
            if (item == null || item.IsSeparator || IsBlockedByFullscreen()) return;
            CloseDockContextMenu();

            Popup popup = new Popup();
            popup.AllowsTransparency = true;
            popup.PlacementTarget = item.RootContainer;
            popup.Placement = PlacementMode.Top;
            popup.VerticalOffset = -12;
            popup.StaysOpen = false;
            popup.PopupAnimation = PopupAnimation.None;

            ScaleTransform menuScale = new ScaleTransform(1.0, 1.0);
            Border outer = new Border
            {
                Margin = new Thickness(14),
                Background = LiquidGlassTheme.CreateGlassBrush(234, 248),
                BorderBrush = LiquidGlassTheme.CreateSpecularBorderBrush(),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                MinWidth = 236,
                MaxWidth = 310,
                Opacity = 0.0,
                RenderTransformOrigin = new Point(0.5, 1.0),
                RenderTransform = menuScale,
                Effect = _menuShadowEffect
            };

            Grid innerGrid = new Grid();
            Border topSheen = new Border
            {
                Height = 22.0,
                VerticalAlignment = VerticalAlignment.Top,
                CornerRadius = new CornerRadius(13, 13, 0, 0),
                Background = LiquidGlassTheme.CreateTopSheenBrush(),
                IsHitTestVisible = false
            };
            innerGrid.Children.Add(topSheen);

            StackPanel stack = new StackPanel
            {
                Margin = new Thickness(5)
            };

            List<OpenWindowEntry> appWindows = GetWindowsForDockItem(item);
            long trashCount = 0;
            bool trashQueried = item.IsTrash && NativeMethods.GetTrashItemCount(out trashCount);

            // Header section
            string subtitle;
            if (item.IsTrash)
            {
                subtitle = (trashQueried && trashCount > 0)
                    ? FormatCountNoun(trashCount, "объект в корзине", "объекта в корзине", "объектов в корзине")
                    : "Корзина пуста";
            }
            else if (item.IsAppsLauncher)
            {
                subtitle = "Лаунчер приложений";
            }
            else if (item.IsWindowSwitcher)
            {
                subtitle = "Обзор окон и рабочих столов";
            }
            else if (appWindows.Count > 0)
            {
                subtitle = FormatCountNoun(appWindows.Count, "открытое окно", "открытых окна", "открытых окон");
            }
            else
            {
                subtitle = "Не запущено";
            }
            stack.Children.Add(CreateDockMenuHeader(item.Name, subtitle));

            // List open windows of this app
            if (appWindows.Count > 0)
            {
                stack.Children.Add(CreateDockSeparator());
                IntPtr fgHwnd = NativeMethods.GetForegroundWindow();
                int winCap = Math.Min(appWindows.Count, 8);
                for (int i = 0; i < winCap; i++)
                {
                    OpenWindowEntry winEntry = appWindows[i];
                    bool isForeground = (winEntry.Hwnd == fgHwnd);
                    string sfName = isForeground ? "check" : (winEntry.IsMinimized ? "minimize" : "windows");
                    string title = string.IsNullOrEmpty(winEntry.WindowTitle) ? item.Name : winEntry.WindowTitle;
                    stack.Children.Add(CreateDockMenuRow(sfName, title, false, delegate
                    {
                        popup.IsOpen = false;
                        if (winEntry.Hwnd != IntPtr.Zero && NativeMethods.IsWindow(winEntry.Hwnd))
                        {
                            if (ShellController.Instance != null)
                            {
                                ShellController.Instance.RevealWindowForActivation(winEntry.Hwnd);
                            }
                            NativeMethods.ForceForegroundWindow(winEntry.Hwnd);
                            if (ShellController.Instance != null)
                            {
                                ShellController.Instance.NoteWindowActivated(winEntry.Pid, winEntry.Hwnd);
                            }
                        }
                    }));
                }
            }

            stack.Children.Add(CreateDockSeparator());

            // Primary actions
            if (item.IsTrash)
            {
                stack.Children.Add(CreateDockMenuRow("folder", "Открыть Корзину", false, delegate
                {
                    popup.IsOpen = false;
                    if (ShellController.Instance != null) ShellController.Instance.LaunchOrFocusDockItem(item);
                }));
                string emptyLabel = (trashQueried && trashCount > 0)
                    ? ("Очистить корзину (" + trashCount.ToString(CultureInfo.InvariantCulture) + ")")
                    : "Очистить корзину";
                stack.Children.Add(CreateDockMenuRow("trash", emptyLabel, true, delegate
                {
                    popup.IsOpen = false;
                    NativeMethods.EmptyRecycleBinAsync();
                }));
            }
            else if (item.IsAppsLauncher || item.IsWindowSwitcher)
            {
                string openIcon = item.IsAppsLauncher ? "apps" : "windows";
                stack.Children.Add(CreateDockMenuRow(openIcon, "Открыть «" + item.Name + "»", false, delegate
                {
                    popup.IsOpen = false;
                    if (ShellController.Instance != null) ShellController.Instance.LaunchOrFocusDockItem(item);
                }));
            }
            else if (item.IsDesktopFolder || item.IsDownloadsFolder)
            {
                stack.Children.Add(CreateDockMenuRow("folder", "Показать содержимое", false, delegate
                {
                    popup.IsOpen = false;
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.ShowDockFolderPopup(item, item.RootContainer as FrameworkElement);
                    }
                }));
                stack.Children.Add(CreateDockMenuRow("desktop", "Открыть в Проводнике", false, delegate
                {
                    popup.IsOpen = false;
                    ShellController.RunProcess(item.LaunchCommand, item.LaunchArgs);
                }));
            }
            else
            {
                bool targetElevated = false;
                if (!NativeMethods.IsCurrentProcessElevated())
                {
                    uint elevPid = 0;
                    if (appWindows.Count > 0)
                    {
                        elevPid = appWindows[0].Pid;
                    }
                    else
                    {
                        IntPtr checkHwnd = ShellController.Instance != null ? ShellController.Instance.ResolveDockItemWindow(item) : item.ActiveHwnd;
                        if (checkHwnd != IntPtr.Zero && NativeMethods.IsWindow(checkHwnd))
                        {
                            NativeMethods.GetWindowThreadProcessId(checkHwnd, out elevPid);
                        }
                    }
                    if (elevPid != 0 && NativeMethods.IsProcessElevated(elevPid))
                    {
                        targetElevated = true;
                    }
                }
                if (targetElevated)
                {
                    stack.Children.Add(CreateDockMenuRow("shield", "Перезапустить Tahoe от админа", false, delegate
                    {
                        popup.IsOpen = false;
                        if (ShellController.Instance != null) ShellController.Instance.RestartAsAdministrator();
                    }));
                }

                if (appWindows.Count == 0)
                {
                    stack.Children.Add(CreateDockMenuRow("play", "Открыть «" + item.Name + "»", false, delegate
                    {
                        popup.IsOpen = false;
                        if (ShellController.Instance != null) ShellController.Instance.LaunchOrFocusDockItem(item);
                    }));
                }

                stack.Children.Add(CreateDockMenuRow("windows", "Показать все окна", false, delegate
                {
                    popup.IsOpen = false;
                    if (ShellController.Instance != null) ShellController.Instance.ToggleAppExpose();
                }));

                stack.Children.Add(CreateDockMenuRow("plus", "Новое окно", false, delegate
                {
                    popup.IsOpen = false;
                    ShellController.RunProcess(item.LaunchCommand, item.LaunchArgs);
                    ScheduleDelayedRescan(550);
                }));

                if (!item.IsExplorer)
                {
                    stack.Children.Add(CreateDockMenuRow("shield", "Запустить от имени администратора", false, delegate
                    {
                        popup.IsOpen = false;
                        ShellController.RunProcessEx(item.LaunchCommand, item.LaunchArgs, true);
                    }));
                }

                if (!string.IsNullOrEmpty(item.LaunchCommand) && item.LaunchCommand.IndexOf('\\') >= 0 && File.Exists(item.LaunchCommand))
                {
                    stack.Children.Add(CreateDockMenuRow("folder", "Открыть расположение файла", false, delegate
                    {
                        popup.IsOpen = false;
                        ShellController.OpenFileLocation(item.LaunchCommand);
                    }));
                }
            }

            // Pin / Unpin / Reorder
            if (item.IsDynamic)
            {
                stack.Children.Add(CreateDockSeparator());
                stack.Children.Add(CreateDockMenuRow("pin", "Закрепить в Dock", false, delegate
                {
                    popup.IsOpen = false;
                    string exePath = item.LaunchCommand;
                    try
                    {
                        if (item.ActiveHwnd != IntPtr.Zero)
                        {
                            uint pid;
                            NativeMethods.GetWindowThreadProcessId(item.ActiveHwnd, out pid);
                            pid = ShellController.ResolveHostedAppPid(item.ActiveHwnd, pid, NativeMethods.GetClassNameSafe(item.ActiveHwnd));
                            string safePath = NativeMethods.GetProcessImagePathSafe(pid);
                            if (!string.IsNullOrEmpty(safePath))
                            {
                                exePath = safePath;
                            }
                        }
                    }
                    catch { }
                    if (ShellController.Instance != null)
                    {
                        ShellController.Instance.PinAppToDock(item.Name, exePath, "");
                    }
                }));
            }
            else if (item.IsPinned && !item.IsExplorer && !item.IsAppsLauncher && !item.IsTrash && !item.IsDesktopFolder && !item.IsDownloadsFolder)
            {
                stack.Children.Add(CreateDockSeparator());
                stack.Children.Add(CreateDockMenuRow("chevron-left", "Переместить влево", false, delegate
                {
                    popup.IsOpen = false;
                    if (ShellController.Instance != null) ShellController.Instance.MovePinnedDockItem(item.Id, -1);
                }));
                stack.Children.Add(CreateDockMenuRow("chevron-right", "Переместить вправо", false, delegate
                {
                    popup.IsOpen = false;
                    if (ShellController.Instance != null) ShellController.Instance.MovePinnedDockItem(item.Id, 1);
                }));
                stack.Children.Add(CreateDockMenuRow("minus", "Убрать из Dock", false, delegate
                {
                    popup.IsOpen = false;
                    if (ShellController.Instance != null) ShellController.Instance.UnpinAppFromDock(item.Id);
                }));
            }

            // Spaces assignment
            if (!item.IsSeparator && !item.IsTrash && !item.IsAppsLauncher && !item.IsWindowSwitcher && ShellController.Instance != null)
            {
                string spaceKey = item.Name;
                if (item.ProcessNames != null && item.ProcessNames.Length > 0 && !string.IsNullOrEmpty(item.ProcessNames[0]))
                {
                    spaceKey = item.ProcessNames[0];
                }
                else if (item.ActiveHwnd != IntPtr.Zero && NativeMethods.IsWindow(item.ActiveHwnd))
                {
                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(item.ActiveHwnd, out pid);
                    string pn = NativeMethods.GetProcessNameSafe(pid);
                    if (!string.IsNullOrEmpty(pn)) spaceKey = pn;
                }

                int curSpace = ShellController.Instance.Config.CurrentSpaceIndex;
                int assignedSpace = ShellController.Instance.GetAppSpaceAssignment(spaceKey);
                stack.Children.Add(CreateDockSeparator());
                stack.Children.Add(CreateDockMenuRow(
                    assignedSpace == curSpace ? "check" : "desktop",
                    "Назначить на: Рабочий стол " + (curSpace + 1).ToString(CultureInfo.InvariantCulture),
                    false,
                    delegate
                    {
                        popup.IsOpen = false;
                        ShellController.Instance.AssignAppToSpace(spaceKey, curSpace);
                    }));
                stack.Children.Add(CreateDockMenuRow(
                    assignedSpace == -1 ? "check" : "spaces",
                    "Назначить на: Все рабочие столы",
                    false,
                    delegate
                    {
                        popup.IsOpen = false;
                        ShellController.Instance.AssignAppToSpace(spaceKey, -1);
                    }));
                if (assignedSpace != -2)
                {
                    stack.Children.Add(CreateDockMenuRow("minus", "Назначить на: Нет (по умолчанию)", false, delegate
                    {
                        popup.IsOpen = false;
                        ShellController.Instance.ClearAppSpaceAssignment(spaceKey);
                    }));
                }
            }

            // Running app controls: Скрыть / Показать & Завершить
            if (!item.IsTrash && !item.IsAppsLauncher && !item.IsWindowSwitcher && !item.IsDesktopFolder && !item.IsDownloadsFolder &&
                (appWindows.Count > 0 || item.ActiveHwnd != IntPtr.Zero))
            {
                bool anyVisible = false;
                for (int i = 0; i < appWindows.Count; i++)
                {
                    if (!appWindows[i].IsMinimized)
                    {
                        anyVisible = true;
                        break;
                    }
                }
                if (appWindows.Count == 0 && item.ActiveHwnd != IntPtr.Zero && NativeMethods.IsWindow(item.ActiveHwnd))
                {
                    anyVisible = !NativeMethods.IsIconic(item.ActiveHwnd);
                }

                stack.Children.Add(CreateDockSeparator());
                if (anyVisible || appWindows.Count == 0)
                {
                    stack.Children.Add(CreateDockMenuRow("eye", "Скрыть", false, delegate
                    {
                        popup.IsOpen = false;
                        if (appWindows.Count > 0)
                        {
                            for (int i = 0; i < appWindows.Count; i++)
                            {
                                IntPtr hwnd = appWindows[i].Hwnd;
                                if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
                                {
                                    NativeMethods.TryMinimizeWindow(hwnd);
                                }
                            }
                        }
                        else
                        {
                            IntPtr h = ShellController.Instance != null ? ShellController.Instance.ResolveDockItemWindow(item) : item.ActiveHwnd;
                            if (h != IntPtr.Zero && NativeMethods.IsWindow(h))
                            {
                                NativeMethods.TryMinimizeWindow(h);
                            }
                        }
                        ScheduleDelayedRescan(250);
                    }));
                }
                else
                {
                    stack.Children.Add(CreateDockMenuRow("eye", "Показать", false, delegate
                    {
                        popup.IsOpen = false;
                        OpenWindowEntry first = appWindows[0];
                        if (first.Hwnd != IntPtr.Zero && NativeMethods.IsWindow(first.Hwnd))
                        {
                            if (ShellController.Instance != null) ShellController.Instance.RevealWindowForActivation(first.Hwnd);
                            NativeMethods.ForceForegroundWindow(first.Hwnd);
                            if (ShellController.Instance != null) ShellController.Instance.NoteWindowActivated(first.Pid, first.Hwnd);
                        }
                    }));
                }

                stack.Children.Add(CreateDockMenuRow("power", "Завершить", true, delegate
                {
                    popup.IsOpen = false;
                    if (appWindows.Count > 0)
                    {
                        for (int i = 0; i < appWindows.Count; i++)
                        {
                            IntPtr hwnd = appWindows[i].Hwnd;
                            if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
                            {
                                NativeMethods.PostMessage(hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                            }
                        }
                    }
                    else
                    {
                        IntPtr h = ShellController.Instance != null ? ShellController.Instance.ResolveDockItemWindow(item) : item.ActiveHwnd;
                        if (h != IntPtr.Zero && NativeMethods.IsWindow(h))
                        {
                            NativeMethods.PostMessage(h, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                        }
                    }
                    ScheduleDelayedRescan(350);
                }));
            }

            stack.Children.Add(CreateDockSeparator());
            stack.Children.Add(CreateDockMenuRow("settings", "Настройки Dock и лаунчера...", false, delegate
            {
                popup.IsOpen = false;
                if (ShellController.Instance != null) ShellController.Instance.ShowLauncherSettings();
            }));

            innerGrid.Children.Add(stack);
            outer.Child = innerGrid;
            popup.Child = outer;
            _dockContextMenuPopup = popup;
            popup.IsOpen = true;
            AnimationHelper.SpringPopIn(outer, menuScale, 0.92, 180, null);
        }

        private FrameworkElement CreateDockMenuHeader(string title, string subtitle)
        {
            StackPanel sp = new StackPanel
            {
                Margin = new Thickness(10, 5, 10, 4)
            };
            sp.Children.Add(new TextBlock
            {
                Text = title ?? "",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (!string.IsNullOrEmpty(subtitle))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = subtitle,
                    FontSize = 11.0,
                    Foreground = _menuMutedTextBrush,
                    Margin = new Thickness(0, 1, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            return sp;
        }

        private FrameworkElement CreateDockSeparator()
        {
            return new Border
            {
                Height = 1,
                Background = _menuSeparatorBrush,
                Margin = new Thickness(8, 4, 8, 4)
            };
        }

        private FrameworkElement CreateDockMenuRow(string sfIconName, string text, bool isDestructive, Action onClick)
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

            Brush defaultIconBrush = isDestructive ? _menuDangerIconBrush : _menuIconBrush;
            UIElement iconElem = LiquidGlassTheme.CreateSfIcon(sfIconName, 14.0, defaultIconBrush);
            FrameworkElement iconFe = iconElem as FrameworkElement;
            if (iconFe != null)
            {
                iconFe.Margin = new Thickness(0, 0, 9, 0);
                iconFe.VerticalAlignment = VerticalAlignment.Center;
            }
            content.Children.Add(iconElem);

            TextBlock label = new TextBlock
            {
                Text = text ?? "",
                FontSize = 12.8,
                FontWeight = FontWeights.Medium,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 235.0
            };
            content.Children.Add(label);

            row.Child = content;
            row.MouseEnter += delegate
            {
                row.Background = isDestructive ? _menuDangerHoverBrush : LiquidGlassTheme.AccentBlueBrush;
            };
            row.MouseLeave += delegate
            {
                row.Background = Brushes.Transparent;
            };
            row.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return row;
        }

    }
}
