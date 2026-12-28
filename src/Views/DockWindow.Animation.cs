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
        private static bool EvaluateBounce(double elapsed, bool fullBounce, out double offsetY, out double squashX, out double squashY)
        {
            if (elapsed < 0.0)
            {
                offsetY = 0.0;
                squashX = 1.0;
                squashY = 1.0;
                return false;
            }

            if (fullBounce)
            {
                if (elapsed >= 1.15)
                {
                    offsetY = 0.0;
                    squashX = 1.0;
                    squashY = 1.0;
                    return false;
                }
                if (elapsed < 0.06)
                {
                    double u = elapsed / 0.06;
                    double s = Math.Sin(Math.PI * u);
                    offsetY = 0.0;
                    squashX = 1.0 + 0.09 * s;
                    squashY = 1.0 - 0.10 * s;
                }
                else if (elapsed < 0.50)
                {
                    double u = (elapsed - 0.06) / 0.44;
                    offsetY = 26.0 * 4.0 * u * (1.0 - u);
                    double velFactor = Math.Abs(1.0 - 2.0 * u);
                    squashX = 1.0 - 0.045 * velFactor;
                    squashY = 1.0 + 0.055 * velFactor;
                }
                else if (elapsed < 0.60)
                {
                    double u = (elapsed - 0.50) / 0.10;
                    double s = Math.Sin(Math.PI * u);
                    offsetY = 0.0;
                    squashX = 1.0 + 0.095 * s;
                    squashY = 1.0 - 0.105 * s;
                }
                else if (elapsed < 0.94)
                {
                    double u = (elapsed - 0.60) / 0.34;
                    offsetY = 11.0 * 4.0 * u * (1.0 - u);
                    double velFactor = Math.Abs(1.0 - 2.0 * u);
                    squashX = 1.0 - 0.025 * velFactor;
                    squashY = 1.0 + 0.030 * velFactor;
                }
                else if (elapsed < 1.04)
                {
                    double u = (elapsed - 0.94) / 0.10;
                    double s = Math.Sin(Math.PI * u);
                    offsetY = 0.0;
                    squashX = 1.0 + 0.040 * s;
                    squashY = 1.0 - 0.045 * s;
                }
                else
                {
                    offsetY = 0.0;
                    squashX = 1.0;
                    squashY = 1.0;
                }
                return true;
            }
            else
            {
                if (elapsed >= 0.68)
                {
                    offsetY = 0.0;
                    squashX = 1.0;
                    squashY = 1.0;
                    return false;
                }
                if (elapsed < 0.05)
                {
                    double u = elapsed / 0.05;
                    double s = Math.Sin(Math.PI * u);
                    offsetY = 0.0;
                    squashX = 1.0 + 0.06 * s;
                    squashY = 1.0 - 0.07 * s;
                }
                else if (elapsed < 0.43)
                {
                    double u = (elapsed - 0.05) / 0.38;
                    offsetY = 14.0 * 4.0 * u * (1.0 - u);
                    double velFactor = Math.Abs(1.0 - 2.0 * u);
                    squashX = 1.0 - 0.030 * velFactor;
                    squashY = 1.0 + 0.035 * velFactor;
                }
                else if (elapsed < 0.52)
                {
                    double u = (elapsed - 0.43) / 0.09;
                    double s = Math.Sin(Math.PI * u);
                    offsetY = 0.0;
                    squashX = 1.0 + 0.050 * s;
                    squashY = 1.0 - 0.055 * s;
                }
                else
                {
                    offsetY = 0.0;
                    squashX = 1.0;
                    squashY = 1.0;
                }
                return true;
            }
        }

        private static void StepPressSpring(DockItemAnimState anim, double dt)
        {
            double stiffness = anim.IsPressed ? 540.0 : 380.0;
            double damping = anim.IsPressed ? 38.0 : 22.0;

            double remaining = Math.Min(dt, 0.05);
            while (remaining > 0.0)
            {
                double h = remaining > 0.008 ? 0.008 : remaining;
                double disp = anim.PressScale - anim.TargetPressScale;
                double accel = (-stiffness * disp) - (damping * anim.PressVelocity);
                anim.PressVelocity += accel * h;
                anim.PressScale += anim.PressVelocity * h;
                remaining -= h;
            }

            if (anim.PressScale < 0.80) anim.PressScale = 0.80;
            else if (anim.PressScale > 1.12) anim.PressScale = 1.12;

            if (!anim.IsPressed &&
                Math.Abs(anim.PressScale - 1.0) < 0.002 &&
                Math.Abs(anim.PressVelocity) < 0.015)
            {
                anim.PressScale = 1.0;
                anim.PressVelocity = 0.0;
            }
        }

        private void OnRenderFrame(object sender, EventArgs e)
        {
            if (IsBlockedByFullscreen())
            {
                CloseDockContextMenu();
                HideTooltipImmediately();
                _dockRevealedByMouse = false;
                _edgeHits = 0;
                StopRendering();
                if (IsVisible || Visibility == Visibility.Visible)
                {
                    try { Hide(); } catch { }
                }
                return;
            }

            if (ShellController.Instance == null || ShellController.Instance.DockItems == null)
            {
                StopRendering();
                return;
            }

            double now = ElapsedSeconds;
            double dt = now - _lastFrameTime;
            if (dt <= 0.0 || dt > 0.1) dt = 0.016;
            _lastFrameTime = now;

            NativeMethods.POINT pt;
            NativeMethods.GetCursorPos(out pt);

            PresentationSource src = PresentationSource.FromVisual(this);
            double dpiX = 1.0;
            double dpiY = 1.0;
            if (src != null && src.CompositionTarget != null)
            {
                dpiX = src.CompositionTarget.TransformToDevice.M11;
                dpiY = src.CompositionTarget.TransformToDevice.M22;
            }

            double cursorScreenX = pt.X / dpiX;
            double cursorScreenY = pt.Y / dpiY;

            if (_activeMonitor == null) _activeMonitor = ScreenHelper.GetPrimaryMonitor();
            double monLeft = _activeMonitor.BoundsDip.Left;
            double screenW = _activeMonitor.BoundsDip.Width;
            double screenH = _activeMonitor.BoundsDip.Bottom;

            double baseSize = BaseIconSize;
            double maxZoom = MaxIconZoom;

            double unmagnifiedRowWidth = 0.0;
            List<DockAppItem> items = ShellController.Instance.DockItems;
            for (int i = 0; i < items.Count; i++)
            {
                unmagnifiedRowWidth += items[i].IsSeparator ? 15.0 : (baseSize + ItemMarginX * 2.0);
            }
            double rowStartLeft = monLeft + (screenW - unmagnifiedRowWidth) / 2.0;

            bool cursorWithinHorizontalBounds = (cursorScreenX >= rowStartLeft - 45.0) &&
                                                (cursorScreenX <= rowStartLeft + unmagnifiedRowWidth + 45.0);

            bool screenshotUi = ShellController.IsScreenshotUiActive();
            if (screenshotUi || NativeMethods.IsCursorHidden())
            {
                // The snipping overlay or cursor-hidden game must stay clean: no reveal, slide away.
                _dockRevealedByMouse = false;
            }
            else if (!_fullscreenHidden)
            {
                if (cursorScreenY < screenH - 120.0 || !cursorWithinHorizontalBounds)
                {
                    _dockRevealedByMouse = false;
                }
            }

            bool popupOpen = (_dockContextMenuPopup != null && _dockContextMenuPopup.IsOpen);
            bool anyPressed = false;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].IsSeparator) continue;
                DockItemAnimState pressAnim;
                if (_animStates.TryGetValue(items[i], out pressAnim) && pressAnim.IsPressed)
                {
                    anyPressed = true;
                    break;
                }
            }

            if (screenshotUi ||
                (!_fullscreenHidden && ShellController.Instance.DockAutoHide && _activeWindowIsMaximized && !_dockRevealedByMouse && !popupOpen && !anyPressed && !_isReorderingDockItem && !_isExternalDragOver))
            {
                _targetSlideY = baseSize + 38.0;
            }
            else
            {
                _targetSlideY = 0.0;
            }

            double slideLerp = 1.0 - Math.Exp(-16.0 * dt);
            _currentSlideY += (_targetSlideY - _currentSlideY) * slideLerp;
            _dockSlideTransform.Y = _currentSlideY;

            bool dockActiveHover = !screenshotUi && !_isReorderingDockItem &&
                                   (_currentSlideY < 35.0) &&
                                   cursorWithinHorizontalBounds &&
                                   (cursorScreenY >= screenH - (baseSize + 48.0)) &&
                                   (cursorScreenY <= screenH);

            DockAppItem hoveredClosest = null;
            double closestDist = 9999.0;

            double zoomRadius = Math.Max(130.0, baseSize * 2.65);
            double totalShelfWidth = 24.0;
            double sizeLerp = 1.0 - Math.Exp(-24.0 * dt);
            double curBaseX = rowStartLeft;
            bool anyBounceActive = false;

            for (int i = 0; i < items.Count; i++)
            {
                DockAppItem item = items[i];
                if (item.IsSeparator)
                {
                    curBaseX += 15.0;
                    totalShelfWidth += 15.0;
                    continue;
                }

                DockItemAnimState anim = GetOrCreateAnimState(item);
                if (item.BounceStartTime != anim.LastSeenBounceStart)
                {
                    anim.LastSeenBounceStart = item.BounceStartTime;
                }

                double slotWidth = baseSize + ItemMarginX * 2.0;
                double baseCenterX = curBaseX + (slotWidth / 2.0);
                curBaseX += slotWidth;

                double dx = Math.Abs(cursorScreenX - baseCenterX);

                if (dockActiveHover && dx < zoomRadius)
                {
                    double norm = dx / zoomRadius;
                    double wave = (1.0 + Math.Cos(Math.PI * norm)) * 0.5;
                    wave = wave * wave;
                    item.TargetSize = baseSize + maxZoom * wave;
                    item.TargetLift = 10.0 * wave;

                    if (dx < closestDist && dx < Math.Max(32.0, slotWidth * 0.55))
                    {
                        closestDist = dx;
                        hoveredClosest = item;
                    }
                }
                else
                {
                    item.TargetSize = baseSize;
                    item.TargetLift = 0.0;
                }

                double bounceOffset;
                double squashX;
                double squashY;
                double bounceElapsed = now - item.BounceStartTime;
                if (EvaluateBounce(bounceElapsed, anim.LaunchFullBounce, out bounceOffset, out squashX, out squashY))
                {
                    anyBounceActive = true;
                }

                StepPressSpring(anim, dt);

                item.CurrentSize += (item.TargetSize - item.CurrentSize) * sizeLerp;
                if (!dockActiveHover && Math.Abs(item.CurrentSize - baseSize) < 0.08)
                {
                    item.CurrentSize = baseSize;
                }

                anim.HoverLift += (item.TargetLift - anim.HoverLift) * sizeLerp;
                if (!dockActiveHover && Math.Abs(anim.HoverLift) < 0.08)
                {
                    anim.HoverLift = 0.0;
                }

                item.CurrentLift = anim.HoverLift + bounceOffset;

                if (item.IconWrapper != null)
                {
                    item.IconWrapper.Width = item.CurrentSize;
                    item.IconWrapper.Height = item.CurrentSize;
                }
                if (item.IconScaleTransform != null)
                {
                    item.IconScaleTransform.ScaleX = anim.PressScale * squashX;
                    item.IconScaleTransform.ScaleY = anim.PressScale * squashY;
                }
                if (item.IconTranslateTransform != null && !_isReorderingDockItem)
                {
                    item.IconTranslateTransform.Y = -item.CurrentLift;
                }

                totalShelfWidth += item.CurrentSize + (ItemMarginX * 2.0);
            }

            double shelfW = Math.Max(200.0, totalShelfWidth);
            double shelfH = baseSize + 14;
            if (double.IsNaN(_glassShelf.Width) || Math.Abs(_glassShelf.Width - shelfW) > 0.35)
            {
                _glassShelf.Width = shelfW;
                if (_glassShelfShadow != null) _glassShelfShadow.Width = shelfW;
            }
            if (_glassShelf.Height != shelfH)
            {
                _glassShelf.Height = shelfH;
                if (_glassShelfShadow != null) _glassShelfShadow.Height = shelfH;
            }

            UpdateDockHoverPreview(hoveredClosest, dockActiveHover, popupOpen);

            // Smoothly gliding & fading tooltip bubble with downward pointer
            if (!_isReorderingDockItem && (_hoverPreviewHost == null || !_hoverPreviewHost.IsVisible) && hoveredClosest != null && hoveredClosest.RootContainer != null && dockActiveHover && !popupOpen)
            {
                if (_tooltipContainer.Visibility != Visibility.Visible)
                {
                    _tooltipContainer.Visibility = Visibility.Visible;
                }
                if (_tooltipPill != null && _tooltipPill.Visibility != Visibility.Visible)
                {
                    _tooltipPill.Visibility = Visibility.Visible;
                }

                string tipTitle = hoveredClosest.Name ?? "";
                if (!string.Equals(_lastTooltipText, tipTitle, StringComparison.Ordinal))
                {
                    _lastTooltipText = tipTitle;
                    _tooltipText.Text = tipTitle;
                    _tooltipContainer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    _tooltipContainer.UpdateLayout();
                }
                else if (_tooltipContainer.DesiredSize.Width <= 0)
                {
                    _tooltipContainer.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                }

                double tipW = _tooltipContainer.ActualWidth > 0 ? _tooltipContainer.ActualWidth : _tooltipContainer.DesiredSize.Width;
                double iconW = hoveredClosest.RootContainer.ActualWidth > 0 ? hoveredClosest.RootContainer.ActualWidth : hoveredClosest.CurrentSize;
                Point centerPt = hoveredClosest.RootContainer.TranslatePoint(new Point(iconW / 2.0, 0), _outerRoot);

                double desiredLeft = centerPt.X - (tipW / 2.0);
                double winW = ActualWidth > 0 ? ActualWidth : Width;
                double maxLeft = Math.Max(8.0, winW - tipW - 8.0);
                double clampedLeft = desiredLeft;
                if (clampedLeft < 8.0) clampedLeft = 8.0;
                else if (clampedLeft > maxLeft) clampedLeft = maxLeft;

                double pillBottom = 14.0 + hoveredClosest.CurrentSize + hoveredClosest.CurrentLift + 6.0;
                double targetY = -pillBottom;

                if (!_tooltipHasPos || _tooltipOpacity < 0.02)
                {
                    _tooltipCurrentX = clampedLeft;
                    _tooltipCurrentY = targetY + 5.0;
                    _tooltipHasPos = true;
                }
                else
                {
                    double tipLerp = 1.0 - Math.Exp(-24.0 * dt);
                    _tooltipCurrentX += (clampedLeft - _tooltipCurrentX) * tipLerp;
                    _tooltipCurrentY += (targetY - _tooltipCurrentY) * tipLerp;
                }

                double fadeInLerp = 1.0 - Math.Exp(-24.0 * dt);
                _tooltipOpacity += (1.0 - _tooltipOpacity) * fadeInLerp;
                if (_tooltipOpacity > 0.995) _tooltipOpacity = 1.0;

                _tooltipContainer.Opacity = _tooltipOpacity;
                _tooltipTransform.X = _tooltipCurrentX;
                _tooltipTransform.Y = _tooltipCurrentY;

                // Keep pointer aimed at the hovered icon when bubble is clamped near screen edge
                double pointerShift = desiredLeft - clampedLeft;
                double maxPointerShift = Math.Max(0.0, (tipW / 2.0) - 14.0);
                if (pointerShift < -maxPointerShift) pointerShift = -maxPointerShift;
                else if (pointerShift > maxPointerShift) pointerShift = maxPointerShift;
                _tooltipPointerTransform.X = pointerShift;
            }
            else if (_tooltipOpacity > 0.0)
            {
                double fadeOutLerp = 1.0 - Math.Exp(-20.0 * dt);
                _tooltipOpacity += (0.0 - _tooltipOpacity) * fadeOutLerp;
                _tooltipCurrentY += 4.0 * fadeOutLerp;
                _tooltipTransform.Y = _tooltipCurrentY;

                if (_tooltipOpacity <= 0.01)
                {
                    HideTooltipImmediately();
                }
                else
                {
                    _tooltipContainer.Opacity = _tooltipOpacity;
                }
            }

            // Idle check: if mouse is outside dock and all springs/bounces/tooltips settled, STOP rendering loop for 0% idle CPU
            bool anyActive = dockActiveHover || (Math.Abs(_currentSlideY - _targetSlideY) > 0.4);
            bool anyItemMoving = anyBounceActive || (_tooltipOpacity > 0.01);
            if (!anyItemMoving)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    DockAppItem it = items[i];
                    if (it.IsSeparator) continue;
                    DockItemAnimState anim = GetOrCreateAnimState(it);
                    if (Math.Abs(it.CurrentSize - baseSize) > 0.15 ||
                        Math.Abs(it.CurrentLift) > 0.15 ||
                        Math.Abs(anim.HoverLift) > 0.10 ||
                        anim.IsPressed ||
                        Math.Abs(anim.PressScale - 1.0) > 0.002 ||
                        Math.Abs(anim.PressVelocity) > 0.015)
                    {
                        anyItemMoving = true;
                        break;
                    }
                }
            }

            if (!anyActive && !anyItemMoving && !popupOpen)
            {
                _currentSlideY = _targetSlideY;
                _dockSlideTransform.Y = _currentSlideY;
                double idleShelfW = Math.Max(200.0, unmagnifiedRowWidth + 24.0);
                if (double.IsNaN(_glassShelf.Width) || Math.Abs(_glassShelf.Width - idleShelfW) > 0.5)
                {
                    _glassShelf.Width = idleShelfW;
                    if (_glassShelfShadow != null) _glassShelfShadow.Width = idleShelfW;
                }
                for (int i = 0; i < items.Count; i++)
                {
                    DockAppItem it = items[i];
                    it.CurrentSize = baseSize;
                    it.CurrentLift = 0.0;
                    if (it.IsSeparator) continue;

                    DockItemAnimState anim = GetOrCreateAnimState(it);
                    anim.HoverLift = 0.0;
                    anim.PressScale = 1.0;
                    anim.TargetPressScale = 1.0;
                    anim.PressVelocity = 0.0;
                    anim.IsPressed = false;

                    if (it.IconWrapper != null)
                    {
                        it.IconWrapper.Width = baseSize;
                        it.IconWrapper.Height = baseSize;
                    }
                    if (it.IconScaleTransform != null)
                    {
                        it.IconScaleTransform.ScaleX = 1.0;
                        it.IconScaleTransform.ScaleY = 1.0;
                    }
                    if (it.IconTranslateTransform != null)
                    {
                        it.IconTranslateTransform.Y = 0.0;
                    }
                }
                HideTooltipImmediately();
                StopRendering();
            }
        }

        private void OnScanRunningWindows(object sender, EventArgs e)
        {
            try
            {
                if (ShellController.Instance == null) return;
                if (IsBlockedByFullscreen())
                {
                    CloseDockContextMenu();
                    HideTooltipImmediately();
                    _dockRevealedByMouse = false;
                    _edgeHits = 0;
                    StopRendering();
                    if (IsVisible || Visibility == Visibility.Visible)
                    {
                        try { Hide(); } catch { }
                    }
                    return;
                }

                bool darkNow = LiquidGlassTheme.IsDarkMode;
                if (darkNow != _lastDarkMode)
                {
                    _lastDarkMode = darkNow;
                    ApplyDockThemeVisuals();
                }

                _scanCount++;
                if (_scanCount == 1 || (_scanCount % 2) == 0)
                {
                    ShellController.Instance.RefreshTrashIcon();
                }

                double now = ElapsedSeconds;
                Dictionary<string, IntPtr> procWindows = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, uint> procPids = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> procTitles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, int> procScores = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                IntPtr explorerFolderHwnd = IntPtr.Zero;
                uint selfPid = _selfPid;

                IntPtr fg = NativeMethods.GetForegroundWindow();
                bool fgMaximized = false;
                if (fg != IntPtr.Zero)
                {
                    string c = NativeMethods.GetClassNameSafe(fg);
                    uint fgPid = 0;
                    NativeMethods.GetWindowThreadProcessId(fg, out fgPid);

                    if (c == "Progman" || c == "WorkerW")
                    {
                        fgMaximized = false;
                    }
                    else
                    {
                        bool unusable = (c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") ||
                                        (fgPid != 0 && (fgPid == selfPid || ShellController.IsShellOverlayProcess(fgPid)));

                        // Keep the previous verdict for shell surfaces (Start, Search, the snipping
                        // overlay): otherwise the dock pops up over a maximized window and vanishes
                        // again as soon as the overlay closes.
                        fgMaximized = unusable ? _activeWindowIsMaximized
                            : (NativeMethods.IsOnPrimaryMonitor(fg) &&
                               (NativeMethods.IsZoomed(fg) || NativeMethods.CoversMonitorWorkArea(fg) || NativeMethods.CoversWholeMonitor(fg)));
                    }
                }
                if (fgMaximized != _activeWindowIsMaximized)
                {
                    _activeWindowIsMaximized = fgMaximized;
                    // The slide animation only runs while a render frame is scheduled. Without
                    // this the dock stayed on screen after a window became maximised while the
                    // pointer was elsewhere (no mouse move, no hover poll change).
                    if (!IsBlockedByFullscreen() && IsVisible)
                    {
                        EnsureRenderingActive();
                    }
                }

                NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    bool hiddenBySpaces = ShellController.Instance != null && ShellController.Instance.IsWindowHiddenBySpaces(hWnd);
                    if (!NativeMethods.IsWindowVisible(hWnd) && !hiddenBySpaces) return true;

                    if (!hiddenBySpaces)
                    {
                        int cloaked = 0;
                        NativeMethods.DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int));
                        if (cloaked != 0) return true;
                    }

                    int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                    bool toolWindow = (exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0;
                    bool noActivate = (exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0;
                    bool ownedWindow = NativeMethods.GetWindow(hWnd, 4) != IntPtr.Zero;
                    bool coversMon = NativeMethods.CoversWholeMonitor(hWnd);
                    // Same rule as Alt+Tab: tool/noactivate/owned windows stay hidden unless they really
                    // fill the monitor (games, borderless video players).
                    if ((toolWindow || noActivate || ownedWindow) && !coversMon) return true;

                    if (!NativeMethods.IsIconic(hWnd) && !coversMon)
                    {
                        NativeMethods.RECT wrc;
                        if (NativeMethods.GetWindowRect(hWnd, out wrc))
                        {
                            if (wrc.Right - wrc.Left < 40 || wrc.Bottom - wrc.Top < 40) return true;
                        }
                    }

                    string rawTitle = NativeMethods.GetWindowTextSafe(hWnd);

                    string cls = NativeMethods.GetClassNameSafe(hWnd);
                    if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" ||
                        cls == "Windows.UI.Core.CoreWindow" || cls == "CEF-OSC-WIDGET")
                        return true;

                    if (ShellController.IsIgnoredChromiumHelperWindow(cls, rawTitle, coversMon))
                        return true;

                    if (cls == "CabinetWClass" || cls == "ExploreWClass")
                    {
                        if (explorerFolderHwnd == IntPtr.Zero)
                            explorerFolderHwnd = hWnd;
                        return true;
                    }

                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                    if (pid == selfPid) return true;
                    pid = ShellController.ResolveHostedAppPid(hWnd, pid, cls);
                    if (pid == selfPid) return true;

                    string pn = NativeMethods.GetProcessNameSafe(pid);
                    if (string.IsNullOrEmpty(pn)) return true;
                    string winTitle = string.IsNullOrEmpty(rawTitle) ? pn : rawTitle;

                    if (string.Equals(pn, "seelen-ui", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "TextInputHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "SearchHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "ShellExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                    int score = (string.IsNullOrEmpty(rawTitle) ? 4 : 0) +
                                (hiddenBySpaces ? 2 : 0) +
                                (NativeMethods.IsIconic(hWnd) ? 1 : 0);
                    int prevScore;
                    if (!procWindows.ContainsKey(pn) || (procScores.TryGetValue(pn, out prevScore) && score < prevScore))
                    {
                        procWindows[pn] = hWnd;
                        procPids[pn] = pid;
                        procTitles[pn] = winTitle;
                        procScores[pn] = score;
                    }
                    return true;
                }, IntPtr.Zero);

                HashSet<string> claimedProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                List<DockAppItem> items = ShellController.Instance.DockItems;

                for (int i = 0; i < items.Count; i++)
                {
                    DockAppItem item = items[i];
                    if (item.IsSeparator || item.IsDynamic) continue;
                    if (item.IsTrash)
                    {
                        if (item.IconImage != null && !string.IsNullOrEmpty(item.IconFile))
                        {
                            BitmapImage expected = ShellController.Instance.GetIcon(item.IconFile);
                            if (expected != null && !object.ReferenceEquals(item.IconImage.Source, expected))
                            {
                                item.IconImage.Source = expected;
                            }
                        }
                        continue;
                    }
                    if (item.IsExplorer)
                    {
                        item.ActiveHwnd = explorerFolderHwnd;
                        item.IsRunning = (explorerFolderHwnd != IntPtr.Zero);
                        if (item.RunningDot != null)
                        {
                            item.RunningDot.Visibility = item.IsRunning ? Visibility.Visible : Visibility.Hidden;
                        }
                        claimedProcs.Add("explorer");
                        continue;
                    }

                    IntPtr matchedHwnd = IntPtr.Zero;
                    if (item.ProcessNames != null)
                    {
                        foreach (string pn in item.ProcessNames)
                        {
                            claimedProcs.Add(pn);
                            if (matchedHwnd == IntPtr.Zero && procWindows.TryGetValue(pn, out matchedHwnd))
                            {
                            }
                        }
                    }
                    item.ActiveHwnd = matchedHwnd;
                    item.IsRunning = (matchedHwnd != IntPtr.Zero);
                    if (item.RunningDot != null)
                    {
                        item.RunningDot.Visibility = item.IsRunning ? Visibility.Visible : Visibility.Hidden;
                    }
                }

                for (int i = items.Count - 1; i >= 0; i--)
                {
                    DockAppItem dyn = items[i];
                    if (!dyn.IsDynamic) continue;
                    string dynProc = dyn.ProcessNames[0];
                    IntPtr latestHwnd;
                    if (procWindows.TryGetValue(dynProc, out latestHwnd))
                    {
                        dyn.ActiveHwnd = latestHwnd;
                        claimedProcs.Add(dynProc);
                    }
                    else
                    {
                        _animStates.Remove(dyn);
                        _itemsPanel.Children.Remove(dyn.RootContainer);
                        items.RemoveAt(i);
                    }
                }

                int sepIndex = -1;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].IsSeparator)
                    {
                        sepIndex = i;
                        break;
                    }
                }
                if (sepIndex < 0) sepIndex = items.Count;

                foreach (KeyValuePair<string, IntPtr> kv in procWindows)
                {
                    string pn = kv.Key;
                    if (claimedProcs.Contains(pn)) continue;
                    if (items.Count >= 20) break;

                    uint pid = procPids[pn];
                    DockAppItem dynItem = new DockAppItem
                    {
                        Id = "dyn_" + pn,
                        Name = pn,
                        IconFile = ShellController.MapProcessToKnownIcon(pn) ?? "finder.png",
                        CustomImageSource = ShellController.Instance.ResolveDynamicIcon(pn, pid),
                        LaunchCommand = pn,
                        LaunchArgs = "",
                        ProcessNames = new string[] { pn },
                        IsPinned = false,
                        IsDynamic = true,
                        IsRunning = true,
                        ActiveHwnd = kv.Value
                    };

                    FrameworkElement elem = CreateDockItemElement(dynItem);
                    items.Insert(sepIndex, dynItem);
                    _itemsPanel.Children.Insert(sepIndex, elem);
                    sepIndex++;
                }
            }
            catch { }
        }
    }
}
