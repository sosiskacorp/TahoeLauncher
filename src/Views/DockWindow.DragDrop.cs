using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using IOPath = System.IO.Path;

namespace MacOSTahoe
{
    public partial class DockWindow : Window, IThemeRefreshable
    {
        private bool _isReorderingDockItem = false;
        private bool _isExternalDragOver = false;
        private DockAppItem _dragCandidateItem = null;
        private int _dragStartSlotIndex = -1;
        private int _dragPreviewSlotIndex = -1;
        private bool _dragOffDockUnpin = false;
        private Point _dragStartScreenDip = new Point();
        private double _dragCurrentOffsetX = 0.0;
        private double _dragCurrentOffsetY = 0.0;

        private DwmPreviewHostWindow _hoverPreviewHost = null;
        private DockAppItem _hoverPreviewItem = null;
        private DockAppItem _hoverDwellItem = null;
        private DateTime _hoverDwellStartUtc = DateTime.MinValue;
        private DateTime _lastPreviewLeaveUtc = DateTime.MinValue;

        private bool CanDragDockItem(DockAppItem item)
        {
            if (item == null || !item.IsPinned) return false;
            return !item.IsSeparator && !item.IsExplorer && !item.IsAppsLauncher &&
                   !item.IsWindowSwitcher && !item.IsTrash &&
                   !item.IsDesktopFolder && !item.IsDownloadsFolder;
        }

        private void InitDockDragAndDrop()
        {
            AllowDrop = true;
            DragEnter += OnExternalDragEnter;
            DragOver += OnExternalDragOver;
            DragLeave += OnExternalDragLeave;
            Drop += OnExternalDrop;
        }

        private void AttachItemDragHandlers(Border container, DockAppItem item)
        {
            container.AllowDrop = true;
            container.DragEnter += delegate(object s, DragEventArgs e)
            {
                OnExternalDragEnter(s, e);
            };
            container.DragOver += delegate(object s, DragEventArgs e)
            {
                OnExternalDragOver(s, e);
            };
            container.Drop += delegate(object s, DragEventArgs e)
            {
                e.Handled = true;
                HandleExternalDropOnTarget(e, item);
            };

            container.MouseMove += delegate(object s, MouseEventArgs e)
            {
                OnDockItemMouseMove(item, container, e);
            };
        }

        private void BeginDockDragCandidate(DockAppItem item)
        {
            HideDockHoverPreview();
            if (!CanDragDockItem(item))
            {
                _dragCandidateItem = null;
                return;
            }
            NativeMethods.POINT pt;
            NativeMethods.GetCursorPos(out pt);
            double dpi = NativeMethods.GetDpiScale(this);
            if (dpi <= 0.1) dpi = 1.0;

            _dragCandidateItem = item;
            _dragStartScreenDip = new Point(pt.X / dpi, pt.Y / dpi);
            _dragStartSlotIndex = FindDockItemIndex(item);
            _dragPreviewSlotIndex = _dragStartSlotIndex;
            _dragOffDockUnpin = false;
            _dragCurrentOffsetX = 0.0;
            _dragCurrentOffsetY = 0.0;
        }

        private void OnDockItemMouseMove(DockAppItem item, Border container, MouseEventArgs e)
        {
            if (_dragCandidateItem != item || e.LeftButton != MouseButtonState.Pressed) return;
            if (IsBlockedByFullscreen()) return;

            NativeMethods.POINT pt;
            NativeMethods.GetCursorPos(out pt);
            double dpi = NativeMethods.GetDpiScale(this);
            if (dpi <= 0.1) dpi = 1.0;

            double curX = pt.X / dpi;
            double curY = pt.Y / dpi;
            double dx = curX - _dragStartScreenDip.X;
            double dy = curY - _dragStartScreenDip.Y;

            if (!_isReorderingDockItem)
            {
                if (Math.Abs(dx) < 8.0 && Math.Abs(dy) < 8.0) return;
                _isReorderingDockItem = true;
                HideDockHoverPreview();
                HideTooltipImmediately();
            }

            _dragCurrentOffsetX = dx;
            _dragCurrentOffsetY = dy;

            double shelfTopDip = Top + Height - (BaseIconSize + 90.0);
            _dragOffDockUnpin = (curY < shelfTopDip);

            if (ShellController.Instance != null)
            {
                List<DockAppItem> items = ShellController.Instance.DockItems;
                int minIdx = (items.Count > 0 && items[0].IsExplorer) ? 1 : 0;
                int sepIdx = items.Count;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].IsSeparator)
                    {
                        sepIdx = i;
                        break;
                    }
                }
                int maxIdx = Math.Max(minIdx, sepIdx - 1);
                double step = BaseIconSize + ItemMarginX * 2.0;
                int deltaSlots = (int)Math.Round(dx / step);
                int targetSlot = _dragStartSlotIndex + deltaSlots;
                if (targetSlot < minIdx) targetSlot = minIdx;
                if (targetSlot > maxIdx) targetSlot = maxIdx;
                _dragPreviewSlotIndex = targetSlot;

                ApplyDragReorderTransforms(items, minIdx, sepIdx, step);
            }

            if (_dragOffDockUnpin)
            {
                ShowDragStatusTooltip(item, "Убрать из Dock");
            }
            else if (_tooltipContainer != null)
            {
                HideTooltipImmediately();
            }

            EnsureRenderingActive();
        }

        private void ApplyDragReorderTransforms(List<DockAppItem> items, int minIdx, int sepIdx, double step)
        {
            for (int i = minIdx; i < sepIdx && i < items.Count; i++)
            {
                DockAppItem it = items[i];
                if (it == null || it.IconTranslateTransform == null) continue;
                if (it == _dragCandidateItem)
                {
                    it.IconTranslateTransform.X = _dragCurrentOffsetX;
                    it.IconTranslateTransform.Y = _dragCurrentOffsetY;
                    if (it.IconWrapper != null) it.IconWrapper.Opacity = _dragOffDockUnpin ? 0.55 : 0.92;
                }
                else if (_dragOffDockUnpin)
                {
                    it.IconTranslateTransform.X = 0.0;
                    if (it.IconWrapper != null) it.IconWrapper.Opacity = 1.0;
                }
                else
                {
                    double shift = 0.0;
                    if (_dragPreviewSlotIndex > _dragStartSlotIndex && i > _dragStartSlotIndex && i <= _dragPreviewSlotIndex)
                    {
                        shift = -step;
                    }
                    else if (_dragPreviewSlotIndex < _dragStartSlotIndex && i >= _dragPreviewSlotIndex && i < _dragStartSlotIndex)
                    {
                        shift = step;
                    }
                    it.IconTranslateTransform.X = shift;
                    if (it.IconWrapper != null) it.IconWrapper.Opacity = 1.0;
                }
            }
        }

        private bool CompleteDockDragIfActive(DockAppItem item)
        {
            bool wasReordering = _isReorderingDockItem && (_dragCandidateItem == item);
            bool unpin = _dragOffDockUnpin;
            int targetIdx = _dragPreviewSlotIndex;
            int startIdx = _dragStartSlotIndex;

            ResetDockDragState();

            if (!wasReordering) return false;

            if (ShellController.Instance != null && item != null)
            {
                if (unpin)
                {
                    string removedName = item.Name ?? "Приложение";
                    ShellController.Instance.UnpinAppFromDock(item.Id);
                    ShellController.Instance.ShowOsd("trash", "Убрано из Dock: " + removedName, -1.0);
                }
                else if (targetIdx >= 0 && targetIdx != startIdx)
                {
                    ShellController.Instance.MovePinnedDockItemToIndex(item.Id, targetIdx);
                }
            }
            return true;
        }

        private void ResetDockDragState()
        {
            _isReorderingDockItem = false;
            _dragCandidateItem = null;
            _dragStartSlotIndex = -1;
            _dragPreviewSlotIndex = -1;
            _dragOffDockUnpin = false;
            _dragCurrentOffsetX = 0.0;
            _dragCurrentOffsetY = 0.0;

            if (ShellController.Instance != null && ShellController.Instance.DockItems != null)
            {
                List<DockAppItem> items = ShellController.Instance.DockItems;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].IconTranslateTransform != null)
                    {
                        items[i].IconTranslateTransform.X = 0.0;
                    }
                    if (items[i].IconWrapper != null)
                    {
                        items[i].IconWrapper.Opacity = 1.0;
                    }
                }
            }
        }

        private int FindDockItemIndex(DockAppItem item)
        {
            if (ShellController.Instance == null || item == null) return -1;
            List<DockAppItem> items = ShellController.Instance.DockItems;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] == item) return i;
            }
            return -1;
        }

        private void ShowDragStatusTooltip(DockAppItem item, string text)
        {
            if (_tooltipContainer == null || _tooltipText == null || item == null || item.RootContainer == null) return;
            _tooltipContainer.Visibility = Visibility.Visible;
            if (_tooltipPill != null) _tooltipPill.Visibility = Visibility.Visible;
            _tooltipText.Text = text;
            _lastTooltipText = text;
            _tooltipOpacity = 1.0;
            _tooltipContainer.Opacity = 1.0;
            _tooltipContainer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double tipW = _tooltipContainer.DesiredSize.Width;
            double iconW = item.RootContainer.ActualWidth > 0 ? item.RootContainer.ActualWidth : BaseIconSize;
            Point centerPt = item.RootContainer.TranslatePoint(new Point(iconW / 2.0, 0), _outerRoot);
            _tooltipTransform.X = Math.Max(8.0, Math.Min(ActualWidth - tipW - 8.0, centerPt.X + _dragCurrentOffsetX - tipW / 2.0));
            _tooltipTransform.Y = -(14.0 + BaseIconSize + 14.0 - _dragCurrentOffsetY);
        }

        private void OnExternalDragEnter(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.None;
                return;
            }
            _isExternalDragOver = true;
            _dockRevealedByMouse = true;
            HideDockHoverPreview();
            e.Effects = (e.KeyStates & DragDropKeyStates.ControlKey) != 0 ? DragDropEffects.Copy : DragDropEffects.Move;
            EnsureRenderingActive();
        }

        private void OnExternalDragOver(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.None;
                return;
            }
            _isExternalDragOver = true;
            _dockRevealedByMouse = true;
            e.Effects = (e.KeyStates & DragDropKeyStates.ControlKey) != 0 ? DragDropEffects.Copy : DragDropEffects.Move;
            EnsureRenderingActive();
        }

        private void OnExternalDragLeave(object sender, DragEventArgs e)
        {
            _isExternalDragOver = false;
            EnsureRenderingActive();
        }

        private void OnExternalDrop(object sender, DragEventArgs e)
        {
            HandleExternalDropOnTarget(e, null);
        }

        private void HandleExternalDropOnTarget(DragEventArgs e, DockAppItem targetItem)
        {
            _isExternalDragOver = false;
            if (ShellController.Instance == null || !e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                return;
            }

            string[] rawFiles = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (rawFiles == null || rawFiles.Length == 0) return;

            bool copyMode = (e.KeyStates & DragDropKeyStates.ControlKey) != 0;

            // 1. Trash drop -> Recycle Bin
            if (targetItem != null && targetItem.IsTrash)
            {
                string[] toTrash = (string[])rawFiles.Clone();
                ThreadPool.QueueUserWorkItem(delegate
                {
                    bool ok = NativeMethods.MoveToRecycleBin(toTrash);
                    if (!Dispatcher.HasShutdownStarted)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (ShellController.Instance != null)
                            {
                                ShellController.Instance.RefreshTrashIcon();
                                if (ok)
                                {
                                    ShellController.Instance.ShowOsd("trash", "Перемещено в Корзину: " + toTrash.Length, -1.0);
                                }
                            }
                        }));
                    }
                });
                return;
            }

            // 2. Desktop / Downloads folder drop -> Copy or Move
            if (targetItem != null && (targetItem.IsDesktopFolder || targetItem.IsDownloadsFolder))
            {
                string destDir = targetItem.IsDesktopFolder
                    ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                    : IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                if (string.IsNullOrEmpty(destDir) || !Directory.Exists(destDir))
                {
                    destDir = targetItem.LaunchArgs ?? "";
                }
                if (Directory.Exists(destDir))
                {
                    string[] filesCopy = (string[])rawFiles.Clone();
                    string destName = targetItem.Name ?? "папку";
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        bool ok = NativeMethods.ShellCopyOrMoveFiles(filesCopy, destDir, copyMode);
                        if (!Dispatcher.HasShutdownStarted && ok)
                        {
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                if (ShellController.Instance != null)
                                {
                                    string verb = copyMode ? "Скопировано в " : "Перемещено в ";
                                    ShellController.Instance.ShowOsd("folder", verb + destName, -1.0);
                                }
                            }));
                        }
                    });
                }
                return;
            }

            // 3. Drop onto Dock shelf, separator, or gap -> Pin .exe / .lnk / folder
            bool isPinZone = (targetItem == null || targetItem.IsSeparator || targetItem.IsAppsLauncher || targetItem.IsWindowSwitcher);
            if (isPinZone)
            {
                PinDroppedItemsToDock(rawFiles);
                return;
            }

            // 4. Drop onto an app icon
            // If all dropped items are .exe/.lnk when target is Explorer, open; otherwise launch app with quoted args.
            if (targetItem.IsExplorer)
            {
                for (int i = 0; i < rawFiles.Length; i++)
                {
                    string p = rawFiles[i];
                    if (Directory.Exists(p))
                    {
                        ShellController.RunProcess("explorer.exe", "\"" + p + "\"");
                    }
                    else if (File.Exists(p))
                    {
                        ShellController.RunProcess("explorer.exe", "/select,\"" + p + "\"");
                    }
                }
                return;
            }

            string cmd = targetItem.LaunchCommand ?? "";
            if (string.IsNullOrEmpty(cmd) && targetItem.ActiveHwnd != IntPtr.Zero)
            {
                uint pid;
                NativeMethods.GetWindowThreadProcessId(targetItem.ActiveHwnd, out pid);
                if (pid != 0) cmd = NativeMethods.GetProcessImagePathSafe(pid) ?? "";
            }
            if (string.IsNullOrEmpty(cmd))
            {
                PinDroppedItemsToDock(rawFiles);
                return;
            }

            List<string> argsParts = new List<string>();
            if (!string.IsNullOrEmpty(targetItem.LaunchArgs))
            {
                argsParts.Add(targetItem.LaunchArgs);
            }
            for (int i = 0; i < rawFiles.Length; i++)
            {
                if (!string.IsNullOrEmpty(rawFiles[i]))
                {
                    argsParts.Add("\"" + rawFiles[i] + "\"");
                }
            }
            ShellController.RunProcess(cmd, string.Join(" ", argsParts.ToArray()));
            ShellController.Instance.ShowOsd("apps", "Открытие в " + (targetItem.Name ?? "приложении"), -1.0);
        }

        private void PinDroppedItemsToDock(string[] paths)
        {
            if (ShellController.Instance == null || paths == null) return;
            for (int i = 0; i < paths.Length; i++)
            {
                string p = paths[i];
                if (string.IsNullOrEmpty(p)) continue;

                if (Directory.Exists(p))
                {
                    ShellController.Instance.PinFolderToDock(p);
                    ShellController.Instance.ShowOsd("folder", "Закреплена папка: " + IOPath.GetFileName(p.TrimEnd('\\', '/')), -1.0);
                    continue;
                }

                if (!File.Exists(p)) continue;
                string ext = IOPath.GetExtension(p) ?? "";
                if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    string target, args, iconPath, desc;
                    int iconIndex;
                    ShellLinkHelper.ResolveShortcut(p, out target, out args, out iconPath, out iconIndex, out desc);
                    if (!string.IsNullOrEmpty(target))
                    {
                        if (Directory.Exists(target))
                        {
                            ShellController.Instance.PinFolderToDock(target);
                        }
                        else
                        {
                            string title = IOPath.GetFileNameWithoutExtension(p);
                            ShellController.Instance.PinAppToDock(title, target, args, null, -1);
                            ShellController.Instance.ShowOsd("apps", "Закреплено: " + title, -1.0);
                        }
                    }
                }
                else if (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    string title = IOPath.GetFileNameWithoutExtension(p);
                    ShellController.Instance.PinAppToDock(title, p, "", null, -1);
                    ShellController.Instance.ShowOsd("apps", "Закреплено: " + title, -1.0);
                }
            }
        }

        private void UpdateDockHoverPreview(DockAppItem hoveredClosest, bool dockActiveHover, bool popupOpen)
        {
            if (popupOpen || _isReorderingDockItem || _isExternalDragOver || IsBlockedByFullscreen() || _currentSlideY > 8.0)
            {
                HideDockHoverPreview();
                return;
            }

            bool cursorInsidePreview = false;
            if (_hoverPreviewHost != null && _hoverPreviewHost.IsVisible)
            {
                NativeMethods.POINT pt;
                NativeMethods.GetCursorPos(out pt);
                cursorInsidePreview = _hoverPreviewHost.ContainsScreenPoint(pt.X, pt.Y);
            }

            if (cursorInsidePreview)
            {
                _lastPreviewLeaveUtc = DateTime.UtcNow;
                return;
            }

            if (!dockActiveHover || hoveredClosest == null || !hoveredClosest.IsRunning || hoveredClosest.RootContainer == null)
            {
                _hoverDwellItem = null;
                if (_hoverPreviewHost != null && _hoverPreviewHost.IsVisible)
                {
                    if ((DateTime.UtcNow - _lastPreviewLeaveUtc).TotalMilliseconds > 220.0)
                    {
                        HideDockHoverPreview();
                    }
                }
                return;
            }

            _lastPreviewLeaveUtc = DateTime.UtcNow;

            if (hoveredClosest != _hoverDwellItem)
            {
                _hoverDwellItem = hoveredClosest;
                _hoverDwellStartUtc = DateTime.UtcNow;
                if (_hoverPreviewItem != hoveredClosest && _hoverPreviewHost != null && _hoverPreviewHost.IsVisible)
                {
                    HideDockHoverPreview();
                }
                return;
            }

            if (_hoverPreviewItem == hoveredClosest && _hoverPreviewHost != null && _hoverPreviewHost.IsVisible)
            {
                return;
            }

            if ((DateTime.UtcNow - _hoverDwellStartUtc).TotalMilliseconds < 380.0)
            {
                return;
            }

            List<OpenWindowEntry> wins = GetWindowsForDockItem(hoveredClosest);
            if (wins == null || wins.Count == 0)
            {
                HideDockHoverPreview();
                return;
            }

            double dpi = NativeMethods.GetDpiScale(this);
            if (dpi <= 0.1) dpi = 1.0;

            Point iconScreenPx = hoveredClosest.RootContainer.PointToScreen(new Point(0, 0));
            double iw = hoveredClosest.RootContainer.ActualWidth > 0 ? hoveredClosest.RootContainer.ActualWidth : BaseIconSize;
            double ih = hoveredClosest.RootContainer.ActualHeight > 0 ? hoveredClosest.RootContainer.ActualHeight : BaseIconSize;
            Rect anchorDip = new Rect(iconScreenPx.X / dpi, iconScreenPx.Y / dpi, iw, ih);

            if (_hoverPreviewHost == null)
            {
                _hoverPreviewHost = new DwmPreviewHostWindow(false);
            }
            _hoverPreviewItem = hoveredClosest;
            HideTooltipImmediately();
            _hoverPreviewHost.ShowForWindows(
                wins,
                anchorDip,
                delegate(OpenWindowEntry selected)
                {
                    HideDockHoverPreview();
                    if (selected == null || selected.Hwnd == IntPtr.Zero || !NativeMethods.IsWindow(selected.Hwnd)) return;
                    if (ShellController.Instance != null) ShellController.Instance.RevealWindowForActivation(selected.Hwnd);
                    NativeMethods.ForceForegroundWindow(selected.Hwnd);
                    if (ShellController.Instance != null) ShellController.Instance.NoteWindowActivated(selected.Pid, selected.Hwnd);
                },
                delegate(OpenWindowEntry toClose)
                {
                    if (toClose == null || toClose.Hwnd == IntPtr.Zero || !NativeMethods.IsWindow(toClose.Hwnd)) return;
                    NativeMethods.PostMessage(toClose.Hwnd, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
                    HideDockHoverPreview();
                    ScheduleDelayedRescan(260);
                },
                210.0,
                124.0,
                true);
        }

        private void HideDockHoverPreview()
        {
            _hoverPreviewItem = null;
            if (_hoverPreviewHost != null && _hoverPreviewHost.IsVisible)
            {
                _hoverPreviewHost.HidePreview();
            }
        }

        private void DisposeDockHoverPreview()
        {
            _hoverPreviewItem = null;
            if (_hoverPreviewHost != null)
            {
                try { _hoverPreviewHost.Close(); } catch { }
                _hoverPreviewHost = null;
            }
        }
    }
}
