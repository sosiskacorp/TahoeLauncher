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
    public partial class ShellController
    {
        private static BitmapSource ConvertHIconToCheckedBitmap(IntPtr hIcon, out bool hasContent, out bool isSmallPadded)
        {
            hasContent = false;
            isSmallPadded = false;
            if (hIcon == IntPtr.Zero) return null;
            try
            {
                BitmapSource src = Imaging.CreateBitmapSourceFromHIcon(
                    hIcon,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                if (src == null) return null;

                BitmapSource bgra = src;
                if (bgra.Format != PixelFormats.Bgra32 && bgra.Format != PixelFormats.Pbgra32)
                {
                    bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                }

                int w = bgra.PixelWidth;
                int h = bgra.PixelHeight;
                if (w <= 0 || h <= 0) return null;

                int stride = w * 4;
                byte[] pixels = new byte[h * stride];
                bgra.CopyPixels(pixels, stride, 0);

                int minX = w;
                int minY = h;
                int maxX = -1;
                int maxY = -1;
                for (int y = 0; y < h; y++)
                {
                    int rowOffset = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        byte alpha = pixels[rowOffset + (x * 4) + 3];
                        if (alpha > 10)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }

                if (maxX < 0 || maxY < 0)
                {
                    return null;
                }

                hasContent = true;
                if (w >= 128 && h >= 128)
                {
                    int contentW = maxX - minX + 1;
                    int contentH = maxY - minY + 1;
                    // Windows SHIL_JUMBO (256x256) pads legacy 16/32/48px icons into top-left or center box.
                    if ((maxX < 76 && maxY < 76) || (contentW <= 68 && contentH <= 68))
                    {
                        isSmallPadded = true;
                    }
                }

                if (!src.IsFrozen) src.Freeze();
                return src;
            }
            catch
            {
                return null;
            }
        }

        private static BitmapSource TryExtractFromShellImageList(int sysIconIndex, int shilSize, out bool isSmallPadded)
        {
            isSmallPadded = false;
            NativeMethods.IImageList imgList = null;
            IntPtr hIcon = IntPtr.Zero;
            try
            {
                Guid iid = NativeMethods.IID_IImageList;
                int hr = NativeMethods.SHGetImageList(shilSize, ref iid, out imgList);
                if (hr == 0 && imgList != null)
                {
                    hr = imgList.GetIcon(sysIconIndex, NativeMethods.ILD_TRANSPARENT, out hIcon);
                    if (hr == 0 && hIcon != IntPtr.Zero)
                    {
                        bool hasContent;
                        BitmapSource bmp = ConvertHIconToCheckedBitmap(hIcon, out hasContent, out isSmallPadded);
                        if (bmp != null && hasContent)
                        {
                            return bmp;
                        }
                    }
                }
            }
            catch { }
            finally
            {
                if (hIcon != IntPtr.Zero)
                {
                    try { NativeMethods.DestroyIcon(hIcon); } catch { }
                }
            }
            return null;
        }

        private static BitmapSource NormalizeToSquircleTileIfNeeded(BitmapSource rawIcon)
        {
            if (rawIcon == null) return null;
            bool shouldNormalize = ShellController.Instance == null ||
                                   ShellController.Instance.Config == null ||
                                   ShellController.Instance.Config.NormalizeWin32DockIcons;
            if (!shouldNormalize) return rawIcon;

            try
            {
                FormatConvertedBitmap bgra = new FormatConvertedBitmap(rawIcon, PixelFormats.Bgra32, null, 0);
                int w = bgra.PixelWidth;
                int h = bgra.PixelHeight;
                if (w < 24 || h < 24) return rawIcon;

                int stride = w * 4;
                byte[] pixels = new byte[h * stride];
                bgra.CopyPixels(pixels, stride, 0);

                // Measure interior opacity ratio and corner alpha to detect modern rounded-square tiles vs jagged shapes.
                int innerOpaque = 0;
                int innerTotal = 0;
                long sumR = 0, sumG = 0, sumB = 0;
                int x0 = (int)(w * 0.14);
                int x1 = (int)(w * 0.86);
                int y0 = (int)(h * 0.14);
                int y1 = (int)(h * 0.86);

                for (int y = y0; y < y1; y += 2)
                {
                    int row = y * stride;
                    for (int x = x0; x < x1; x += 2)
                    {
                        int p = row + x * 4;
                        byte a = pixels[p + 3];
                        innerTotal++;
                        if (a > 180)
                        {
                            innerOpaque++;
                            sumB += pixels[p];
                            sumG += pixels[p + 1];
                            sumR += pixels[p + 2];
                        }
                    }
                }

                if (innerTotal == 0 || innerOpaque == 0) return rawIcon;
                double fillRatio = (double)innerOpaque / (double)innerTotal;

                // Sample 4 extreme corners: modern full-bleed square or squircle icons usually have low corner alpha
                // and very high interior fill (>0.78). Leave those crisp icons untouched.
                int cornerOpaque = 0;
                int[] cxs = new int[] { 2, w - 3, 2, w - 3 };
                int[] cys = new int[] { 2, 2, h - 3, h - 3 };
                for (int c = 0; c < 4; c++)
                {
                    int cp = cys[c] * stride + cxs[c] * 4;
                    if (pixels[cp + 3] > 180) cornerOpaque++;
                }

                if (fillRatio >= 0.78 && cornerOpaque == 0)
                {
                    return rawIcon;
                }

                double avgR = (double)sumR / innerOpaque;
                double avgG = (double)sumG / innerOpaque;
                double avgB = (double)sumB / innerOpaque;

                // Softly blend average hue with clean frosted white/slate so jagged glyphs sit harmoniously.
                Color topColor = Color.FromRgb(
                    (byte)Math.Min(255, avgR * 0.22 + 238.0 * 0.78),
                    (byte)Math.Min(255, avgG * 0.22 + 240.0 * 0.78),
                    (byte)Math.Min(255, avgB * 0.22 + 246.0 * 0.78));
                Color botColor = Color.FromRgb(
                    (byte)Math.Min(255, avgR * 0.30 + 206.0 * 0.70),
                    (byte)Math.Min(255, avgG * 0.30 + 210.0 * 0.70),
                    (byte)Math.Min(255, avgB * 0.30 + 222.0 * 0.70));

                const int outSize = 128;
                const double tileInset = 6.0;
                const double tileSize = outSize - tileInset * 2.0; // 116
                const double tileRadius = tileSize * 0.2237;       // ~26px canonical squircle ratio

                DrawingVisual dv = new DrawingVisual();
                using (DrawingContext dc = dv.RenderOpen())
                {
                    Rect tileRect = new Rect(tileInset, tileInset, tileSize, tileSize);
                    LinearGradientBrush bgBrush = new LinearGradientBrush(topColor, botColor, new Point(0, 0), new Point(0, 1));
                    Pen rimPen = new Pen(new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)), 1.2);
                    Pen outerPen = new Pen(new SolidColorBrush(Color.FromArgb(42, 0, 0, 0)), 0.8);

                    dc.DrawRoundedRectangle(bgBrush, outerPen, tileRect, tileRadius, tileRadius);

                    Rect innerRimRect = new Rect(tileInset + 1.0, tileInset + 1.0, tileSize - 2.0, tileSize - 2.0);
                    dc.DrawRoundedRectangle(null, rimPen, innerRimRect, tileRadius - 1.0, tileRadius - 1.0);

                    double glyphSize = tileSize * 0.68;
                    double gx = (outSize - glyphSize) * 0.5;
                    double gy = (outSize - glyphSize) * 0.5;
                    dc.DrawImage(rawIcon, new Rect(gx, gy, glyphSize, glyphSize));
                }

                RenderTargetBitmap rtb = new RenderTargetBitmap(outSize, outSize, 96.0, 96.0, PixelFormats.Pbgra32);
                rtb.Render(dv);
                if (rtb.CanFreeze) rtb.Freeze();
                return rtb;
            }
            catch
            {
                return rawIcon;
            }
        }

        public ImageSource ExtractHighResIcon(string filePath, int iconIndex)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return null;
            string cacheKey = filePath + ":" + iconIndex.ToString(CultureInfo.InvariantCulture);
            lock (_iconLock)
            {
                ImageSource cached;
                if (_exeIconCache.TryGetValue(cacheKey, out cached)) return cached;
            }

            BitmapSource paddedFallback = null;

            // 1. Try SHDefExtractIconW(..., 256) first
            IntPtr hLarge = IntPtr.Zero;
            IntPtr hSmall = IntPtr.Zero;
            try
            {
                int hr = NativeMethods.SHDefExtractIconW(filePath, iconIndex, 0, out hLarge, out hSmall, 256);
                if (hr == 0 && hLarge != IntPtr.Zero)
                {
                    bool hasContent;
                    bool isSmallPadded;
                    BitmapSource src = ConvertHIconToCheckedBitmap(hLarge, out hasContent, out isSmallPadded);
                    if (src != null && hasContent)
                    {
                        if (!isSmallPadded)
                        {
                            BitmapSource norm = NormalizeToSquircleTileIfNeeded(src);
                            lock (_iconLock) { _exeIconCache[cacheKey] = norm; }
                            return norm;
                        }
                        paddedFallback = src;
                    }
                }
            }
            catch { }
            finally
            {
                if (hSmall != IntPtr.Zero) try { NativeMethods.DestroyIcon(hSmall); } catch { }
                if (hLarge != IntPtr.Zero) try { NativeMethods.DestroyIcon(hLarge); } catch { }
            }

            // 2. Try SHGetFileInfo(SHGFI_SYSICONINDEX) + SHGetImageList(SHIL_JUMBO -> SHIL_EXTRALARGE)
            try
            {
                NativeMethods.SHFILEINFO shfi = new NativeMethods.SHFILEINFO();
                IntPtr res = NativeMethods.SHGetFileInfo(
                    filePath,
                    0,
                    ref shfi,
                    (uint)Marshal.SizeOf(typeof(NativeMethods.SHFILEINFO)),
                    NativeMethods.SHGFI_SYSICONINDEX);
                if (shfi.hIcon != IntPtr.Zero)
                {
                    try { NativeMethods.DestroyIcon(shfi.hIcon); } catch { }
                }
                if (res != IntPtr.Zero && shfi.iIcon >= 0)
                {
                    bool jumboPadded;
                    BitmapSource jumbo = TryExtractFromShellImageList(shfi.iIcon, NativeMethods.SHIL_JUMBO, out jumboPadded);
                    if (jumbo != null && !jumboPadded)
                    {
                        BitmapSource norm = NormalizeToSquircleTileIfNeeded(jumbo);
                        lock (_iconLock) { _exeIconCache[cacheKey] = norm; }
                        return norm;
                    }
                    if (paddedFallback == null && jumbo != null) paddedFallback = jumbo;

                    bool extraPadded;
                    BitmapSource extraLarge = TryExtractFromShellImageList(shfi.iIcon, NativeMethods.SHIL_EXTRALARGE, out extraPadded);
                    if (extraLarge != null)
                    {
                        BitmapSource norm = NormalizeToSquircleTileIfNeeded(extraLarge);
                        lock (_iconLock) { _exeIconCache[cacheKey] = norm; }
                        return norm;
                    }
                }
            }
            catch { }

            // 3. Fallback to ExtractAssociatedIcon
            try
            {
                using (System.Drawing.Icon ico = System.Drawing.Icon.ExtractAssociatedIcon(filePath))
                {
                    if (ico != null)
                    {
                        BitmapSource raw = Imaging.CreateBitmapSourceFromHIcon(
                            ico.Handle,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                        if (!raw.IsFrozen) raw.Freeze();
                        BitmapSource norm = NormalizeToSquircleTileIfNeeded(raw);
                        lock (_iconLock) { _exeIconCache[cacheKey] = norm; }
                        return norm;
                    }
                }
            }
            catch { }

            if (paddedFallback != null)
            {
                lock (_iconLock) { _exeIconCache[cacheKey] = paddedFallback; }
                return paddedFallback;
            }

            return null;
        }

        public ImageSource ResolveDynamicIcon(string procName, uint pid)
        {
            string mapped = MapProcessToKnownIcon(procName);
            if (mapped != null)
            {
                return GetIcon(mapped);
            }

            if (!string.IsNullOrEmpty(procName))
            {
                lock (_iconLock)
                {
                    ImageSource cached;
                    if (_exeIconCache.TryGetValue(procName, out cached)) return cached;
                }
            }

            try
            {
                string exePath = NativeMethods.GetProcessImagePathSafe(pid);
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    ImageSource src = ExtractHighResIcon(exePath, 0);
                    if (src != null)
                    {
                        if (!string.IsNullOrEmpty(procName))
                        {
                            lock (_iconLock)
                            {
                                if (_exeIconCache.Count > 256) _exeIconCache.Clear();
                                _exeIconCache[procName] = src;
                            }
                        }
                        return src;
                    }
                }
            }
            catch { }

            return GetIcon("finder.png");
        }

        public static string MapProcessToKnownIcon(string pn)
        {
            if (string.IsNullOrEmpty(pn)) return null;
            pn = pn.Trim();
            if (pn.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                pn = pn.Substring(0, pn.Length - 4);
            }
            if (string.IsNullOrEmpty(pn)) return null;

            // Browsers
            if (string.Equals(pn, "chrome", StringComparison.OrdinalIgnoreCase)) return "chrome.png";
            if (string.Equals(pn, "msedge", StringComparison.OrdinalIgnoreCase)) return "edge.png";

            // AI & Editors / IDEs
            if (string.Equals(pn, "Antigravity", StringComparison.OrdinalIgnoreCase)) return "antigravity.png";
            if (string.Equals(pn, "OpenCode", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "opencode-cli", StringComparison.OrdinalIgnoreCase)) return "opencode.png";
            if (string.Equals(pn, "Code", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Code - Insiders", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Cursor", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Windsurf", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "rider64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "pycharm64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "idea64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "clion64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "webstorm64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "goland64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "datagrip64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "devenv", StringComparison.OrdinalIgnoreCase)) return "vscode.png";

            // Terminal & Shells
            if (string.Equals(pn, "WindowsTerminal", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "terminal", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "wt", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "powershell", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "pwsh", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "cmd", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "conhost", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "alacritty", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "wezterm-gui", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "mintty", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "tabby", StringComparison.OrdinalIgnoreCase)) return "terminal.png";

            // Messengers & Communication
            if (string.Equals(pn, "iMe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Telegram", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "AyuGram", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Kotatogram", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Unigram", StringComparison.OrdinalIgnoreCase)) return "telegram.png";
            if (string.Equals(pn, "Discord", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "DiscordCanary", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "DiscordPTB", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Vesktop", StringComparison.OrdinalIgnoreCase)) return "discord.png";

            // Media & Music
            if (string.Equals(pn, "Spotify", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "YandexMusic", StringComparison.OrdinalIgnoreCase) ||
                pn.IndexOf("Яндекс Музыка", StringComparison.OrdinalIgnoreCase) >= 0 ||
                string.Equals(pn, "AppleMusic", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Music.UI", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "foobar2000", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "AIMP", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "itunes", StringComparison.OrdinalIgnoreCase)) return "music.png";
            if (string.Equals(pn, "vlc", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "mpv", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "mpc-hc64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "PotPlayerMini64", StringComparison.OrdinalIgnoreCase)) return "vlc.png";

            // Photos & Preview / Snipping / PDF
            if (string.Equals(pn, "Photos", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Microsoft.Photos", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "PhotosApp", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "mspaint", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "paintdotnet", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "irfanview", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "i_view64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "xnviewmp", StringComparison.OrdinalIgnoreCase)) return "photos.png";
            if (string.Equals(pn, "SnippingTool", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "ScreenSketch", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "ScreenClippingHost", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "ShareX", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "flameshot", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Acrobat", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "AcroRd32", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "FoxitPDFReader", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "SumatraPDF", StringComparison.OrdinalIgnoreCase)) return "preview.png";

            // System & Utilities
            if (string.Equals(pn, "SystemSettings", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "control", StringComparison.OrdinalIgnoreCase)) return "settings.png";
            if (string.Equals(pn, "Taskmgr", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "perfmon", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "resmon", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "procexp64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "ProcessHacker", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "SystemInformer", StringComparison.OrdinalIgnoreCase)) return "activity-monitor.png";
            if (string.Equals(pn, "CalculatorApp", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "calc", StringComparison.OrdinalIgnoreCase) ||
                pn.IndexOf("calc", StringComparison.OrdinalIgnoreCase) >= 0) return "calculator.png";
            if (string.Equals(pn, "WinRAR", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "7zFM", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "7zG", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Bandizip", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "peazip", StringComparison.OrdinalIgnoreCase)) return "archive.png";
            if (string.Equals(pn, "wallpaper32", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "wallpaper64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "lively", StringComparison.OrdinalIgnoreCase)) return "wallpaper.png";

            // Notes, Calendar & Office
            if (string.Equals(pn, "notepad", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "notepad++", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Obsidian", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Notion", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "OneNote", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "ONENOTE", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Joplin", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Logseq", StringComparison.OrdinalIgnoreCase)) return "notes.png";
            if (string.Equals(pn, "olk", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "HxCalendar", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "HxCalendarAppImm", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "OUTLOOK", StringComparison.OrdinalIgnoreCase)) return "calendar.png";
            if (string.Equals(pn, "WINWORD", StringComparison.OrdinalIgnoreCase)) return "word.png";
            if (string.Equals(pn, "EXCEL", StringComparison.OrdinalIgnoreCase)) return "excel.png";
            if (string.Equals(pn, "POWERPNT", StringComparison.OrdinalIgnoreCase)) return "powerpoint.png";

            // DevOps & Databases & GPU
            if (string.Equals(pn, "Docker Desktop", StringComparison.OrdinalIgnoreCase)) return "docker.png";
            if (string.Equals(pn, "dbeaver", StringComparison.OrdinalIgnoreCase)) return "dbeaver.png";
            if (string.Equals(pn, "NVIDIA App", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "nvcontainer", StringComparison.OrdinalIgnoreCase)) return "nvidia.png";

            // Remote Desktop, Passwords, VPN
            if (string.Equals(pn, "AnyDesk", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "RustDesk", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "TeamViewer", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "mstsc", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "parsec", StringComparison.OrdinalIgnoreCase)) return "anydesk.png";
            if (string.Equals(pn, "KeePass", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "KeePassXC", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Bitwarden", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "1Password", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "LastPass", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "ProtonPass", StringComparison.OrdinalIgnoreCase)) return "passwords.png";
            if (string.Equals(pn, "WireGuard", StringComparison.OrdinalIgnoreCase) ||
                pn.StartsWith("Amnezia", StringComparison.OrdinalIgnoreCase) ||
                pn.StartsWith("AG_", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "tailscale", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "tailscale-ipn", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Hiddify", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "HiddifyNext", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "v2rayN", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Outline", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "openvpn-gui", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "nekoray", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "nekobox", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Clash Verge", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "clash-verge", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "ProtonVPN", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "NordVPN", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Windscribe", StringComparison.OrdinalIgnoreCase)) return "vpn.png";

            // Games & Launchers
            if (string.Equals(pn, "steam", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "steamwebhelper", StringComparison.OrdinalIgnoreCase)) return "steam.png";
            if (string.Equals(pn, "Minecraft", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "MinecraftLauncher", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "javaw", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "java", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "TLauncher", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "PrismLauncher", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Modrinth App", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "MultiMC", StringComparison.OrdinalIgnoreCase)) return "minecraft.png";
            if (string.Equals(pn, "EpicGamesLauncher", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Battle.net", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "RiotClient", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "RiotClientServices", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "RiotClientUx", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "FortniteClient-Win64-Shipping", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "EADesktop", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "upc", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "GOG Galaxy", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Playnite.DesktopApp", StringComparison.OrdinalIgnoreCase)) return "games.png";

            return null;
        }

        public static string ClassifyAppCategory(string title, string cmd, bool isGameShortcut)
        {
            if (isGameShortcut) return "Игры";
            string s = ((title ?? "") + " " + (cmd ?? "")).ToLowerInvariant();
            if (s.IndexOf("steam") >= 0 || s.IndexOf("epic games") >= 0 || s.IndexOf("minecraft") >= 0 ||
                s.IndexOf("curseforge") >= 0 || s.IndexOf("plutonium") >= 0 || s.IndexOf("vortex") >= 0 ||
                s.IndexOf("rockstar") >= 0 || s.IndexOf("riot") >= 0 || s.IndexOf("игры") >= 0 ||
                s.IndexOf("games") >= 0 || s.IndexOf("sidequest") >= 0 || s.IndexOf("rpcs3") >= 0)
            {
                return "Игры";
            }
            if (s.IndexOf("code") >= 0 || s.IndexOf("antigravity") >= 0 || s.IndexOf("opencode") >= 0 ||
                s.IndexOf("docker") >= 0 || s.IndexOf("dbeaver") >= 0 || s.IndexOf("git") >= 0 ||
                s.IndexOf("putty") >= 0 || s.IndexOf("winscp") >= 0 || s.IndexOf("filezilla") >= 0 ||
                s.IndexOf("npcap") >= 0 || s.IndexOf("wireshark") >= 0 || s.IndexOf("fiddler") >= 0 ||
                s.IndexOf("postman") >= 0 || s.IndexOf("терминал") >= 0 || s.IndexOf("wt.exe") >= 0 ||
                s.IndexOf("studio") >= 0 || s.IndexOf("vmware") >= 0 || s.IndexOf("virtualbox") >= 0 ||
                s.IndexOf("adb") >= 0 || s.IndexOf("sdk") >= 0)
            {
                return "Разработка";
            }
            if (s.IndexOf("chrome") >= 0 || s.IndexOf("edge") >= 0 || s.IndexOf("firefox") >= 0 ||
                s.IndexOf("browser") >= 0 || s.IndexOf("браузер") >= 0 || s.IndexOf("ime") >= 0 ||
                s.IndexOf("telegram") >= 0 || s.IndexOf("discord") >= 0 || s.IndexOf("vpn") >= 0 ||
                s.IndexOf("anydesk") >= 0 || s.IndexOf("rustdesk") >= 0 || s.IndexOf("teamviewer") >= 0 ||
                s.IndexOf("qbittorrent") >= 0 || s.IndexOf("torrserver") >= 0 || s.IndexOf("zoom") >= 0 ||
                s.IndexOf("skype") >= 0)
            {
                return "Интернет";
            }
            if (s.IndexOf("музыка") >= 0 || s.IndexOf("music") >= 0 || s.IndexOf("spotify") >= 0 ||
                s.IndexOf("vlc") >= 0 || s.IndexOf("obs") >= 0 || s.IndexOf("word") >= 0 ||
                s.IndexOf("excel") >= 0 || s.IndexOf("powerpoint") >= 0 || s.IndexOf("acrobat") >= 0 ||
                s.IndexOf("paint") >= 0 || s.IndexOf("photoshop") >= 0 || s.IndexOf("blender") >= 0 ||
                s.IndexOf("audacity") >= 0 || s.IndexOf("handbrake") >= 0 || s.IndexOf("kdenlive") >= 0)
            {
                return "Медиа и Офис";
            }
            if (s.IndexOf("проводник") >= 0 || s.IndexOf("параметры") >= 0 || s.IndexOf("диспетчер") >= 0 ||
                s.IndexOf("калькулятор") >= 0 || s.IndexOf("блокнот") >= 0 || s.IndexOf("winrar") >= 0 ||
                s.IndexOf("7-zip") >= 0 || s.IndexOf("ccleaner") >= 0 || s.IndexOf("treesize") >= 0 ||
                s.IndexOf("cpu-z") >= 0 || s.IndexOf("gpu-z") >= 0 || s.IndexOf("hwmonitor") >= 0 ||
                s.IndexOf("aida64") >= 0 || s.IndexOf("rufus") >= 0 || s.IndexOf("nvidia") >= 0)
            {
                return "Система";
            }
            return "Программы";
        }

        private void SetupCatalogWatchers()
        {
            _catalogDebounceTimer = new DispatcherTimer();
            _catalogDebounceTimer.Interval = TimeSpan.FromMilliseconds(600);
            _catalogDebounceTimer.Tick += delegate
            {
                _catalogDebounceTimer.Stop();
                RefreshInstalledAppsAsync(true);
            };

            string[] watchDirs = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            };

            foreach (string dir in watchDirs)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                try
                {
                    FileSystemWatcher fsw = new FileSystemWatcher(dir);
                    fsw.IncludeSubdirectories = true;
                    fsw.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite;
                    FileSystemEventHandler onFsChange = delegate(object s, FileSystemEventArgs e)
                    {
                        if (Application.Current != null && !Application.Current.Dispatcher.HasShutdownStarted)
                        {
                            Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                            {
                                _catalogDebounceTimer.Stop();
                                _catalogDebounceTimer.Start();
                            }));
                        }
                    };
                    RenamedEventHandler onFsRename = delegate(object s, RenamedEventArgs e)
                    {
                        if (Application.Current != null && !Application.Current.Dispatcher.HasShutdownStarted)
                        {
                            Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                            {
                                _catalogDebounceTimer.Stop();
                                _catalogDebounceTimer.Start();
                            }));
                        }
                    };
                    fsw.Created += onFsChange;
                    fsw.Deleted += onFsChange;
                    fsw.Changed += onFsChange;
                    fsw.Renamed += onFsRename;
                    fsw.EnableRaisingEvents = true;
                    _catalogWatchers.Add(fsw);
                }
                catch { }
            }

            _catalogVerifyTimer = new DispatcherTimer();
            _catalogVerifyTimer.Interval = TimeSpan.FromSeconds(120); // 2 min fallback, FileSystemWatcher handles live updates
            _catalogVerifyTimer.Tick += delegate
            {
                RefreshInstalledAppsAsync(true);
            };
            _catalogVerifyTimer.Start();
        }

        public void RefreshInstalledAppsAsync(bool notifyLaunchpad)
        {
            if (Interlocked.CompareExchange(ref _catalogRefreshing, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string newFp;
                    List<AppCatalogEntry> list = BuildInstalledAppsCatalog(out newFp);
                    if (list == null) return;

                    Dispatcher ui = Application.Current != null ? Application.Current.Dispatcher : null;
                    if (ui != null && !ui.HasShutdownStarted)
                    {
                        ui.BeginInvoke(new Action(delegate
                        {
                            if (newFp != _lastCatalogFingerprint)
                            {
                                _lastCatalogFingerprint = newFp;
                                InstalledApps = list;
                                if (notifyLaunchpad && Launchpad != null && Launchpad.IsVisible)
                                {
                                    Launchpad.OnCatalogUpdated();
                                }
                            }
                        }));
                    }
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref _catalogRefreshing, 0);
                }
            });
        }

        public bool RefreshInstalledApps()
        {
            string newFp;
            List<AppCatalogEntry> list = BuildInstalledAppsCatalog(out newFp);
            if (list != null && newFp != _lastCatalogFingerprint)
            {
                _lastCatalogFingerprint = newFp;
                InstalledApps = list;
                return true;
            }
            return false;
        }

        private List<AppCatalogEntry> BuildInstalledAppsCatalog(out string newFingerprint)
        {
            newFingerprint = _lastCatalogFingerprint;
            try
            {
                List<AppCatalogEntry> list = new List<AppCatalogEntry>();
                HashSet<string> seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> hiddenSet = new HashSet<string>(Config != null && Config.HiddenApps != null ? Config.HiddenApps : new List<string>(), StringComparer.OrdinalIgnoreCase);

                // 1. Core System Apps
                AddCoreApp(list, seenNames, hiddenSet, "Проводник", "explorer.exe", "", "finder.png", "Система");
                AddCoreApp(list, seenNames, hiddenSet, "Параметры", "explorer.exe", "ms-settings:", "settings.png", "Система");
                AddCoreApp(list, seenNames, hiddenSet, "Терминал", "wt.exe", "", "terminal.png", "Разработка");
                AddCoreApp(list, seenNames, hiddenSet, "Диспетчер задач", "taskmgr.exe", "", "activity-monitor.png", "Система");
                AddCoreApp(list, seenNames, hiddenSet, "Калькулятор", "calc.exe", "", "calculator.png", "Система");
                AddCoreApp(list, seenNames, hiddenSet, "Блокнот", "notepad.exe", "", "notes.png", "Система");

                // 2. Custom user-added apps from config.json
                if (Config != null && Config.CustomApps != null)
                {
                    for (int i = 0; i < Config.CustomApps.Count; i++)
                    {
                        CustomAppConfig ca = Config.CustomApps[i];
                        if (ca == null || string.IsNullOrEmpty(ca.Title) || string.IsNullOrEmpty(ca.Cmd)) continue;
                        if (hiddenSet.Contains(ca.Title) || seenNames.Contains(ca.Title)) continue;
                        seenNames.Add(ca.Title);
                        ImageSource ico = File.Exists(ca.Cmd) ? ExtractHighResIcon(ca.Cmd, 0) : null;
                        if (ico == null) ico = GetIcon("finder.png");
                        list.Add(new AppCatalogEntry
                        {
                            Title = ca.Title,
                            Cmd = ca.Cmd,
                            Args = ca.Args ?? "",
                            VerifyPath = ca.Cmd,
                            Category = !string.IsNullOrEmpty(ca.Category) ? ca.Category : ClassifyAppCategory(ca.Title, ca.Cmd, false),
                            IconSource = ico
                        });
                    }
                }

                // 3. Discover installed applications from Start Menu & Desktop
                List<string> lnkFiles = new List<string>();
                string commonStart = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
                string userStart = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

                if (!string.IsNullOrEmpty(userStart) && Directory.Exists(userStart))
                {
                    try { lnkFiles.AddRange(Directory.GetFiles(userStart, "*.lnk", SearchOption.AllDirectories)); } catch { }
                }
                if (!string.IsNullOrEmpty(commonStart) && Directory.Exists(commonStart))
                {
                    try { lnkFiles.AddRange(Directory.GetFiles(commonStart, "*.lnk", SearchOption.AllDirectories)); } catch { }
                }
                if (!string.IsNullOrEmpty(desktop) && Directory.Exists(desktop))
                {
                    try { lnkFiles.AddRange(Directory.GetFiles(desktop, "*.lnk", SearchOption.TopDirectoryOnly)); } catch { }
                    string[] deskSubfolders = new string[] { "Программы", "Игры" };
                    for (int i = 0; i < deskSubfolders.Length; i++)
                    {
                        string subDir = IOPath.Combine(desktop, deskSubfolders[i]);
                        if (Directory.Exists(subDir))
                        {
                            try { lnkFiles.AddRange(Directory.GetFiles(subDir, "*.lnk", SearchOption.TopDirectoryOnly)); } catch { }
                        }
                    }
                }

                string[] blacklistedFolders = new string[]
                {
                    "\\Administrative Tools\\", "\\System Tools\\", "\\Accessibility\\", "\\Accessories\\", "\\Startup\\",
                    "\\Windows Kits\\", "\\Visual Studio\\", "\\Visual Studio 2026\\", "\\Windows PowerShell\\",
                    "\\LibUSB-Win32\\", "\\x264vfw\\", "\\Java\\", "\\Node.js\\", "\\Python ", "\\SP Driver\\",
                    "\\Nefarius Software Solutions\\", "\\OpenVPN\\Shortcuts\\", "\\OpenVPN\\Utilities\\",
                    "\\Средства Microsoft Office\\", "\\Kernel stuff\\", "\\Trackers\\", "\\Seelen\\"
                };

                string[] blacklistedKeywords = new string[]
                {
                    "uninstall", "unins0", "uninst", "деинсталл", "удаление", "удалить", "setup", "install",
                    "msiexec", "rundll32", "help", "manual", "readme", "license", "website", "documentation",
                    "release notes", "справка", "руководство", "что нового", "написать", "reset ", "skinned",
                    "tutorial", "wizard", "configure", "update", "about ", "reload ", "stackbuilder", "pg_ctl",
                    "linguist", "acrodist", "wslsettings", "wsl.exe", "cmd.exe", "powershell", "ceregreset",
                    "kernelmodule", "pageant", "psftp", "puttygen", "appverif", "appcertui", "setlang", "msoev",
                    "ptm6500pushscan", "overwolflauncher", "administrative tools", "control.exe",
                    "(32-bit)", "(64-bit sse4-avx2)", "(x86)", "(wow)", "saves", "samples", "удаленного сканирования"
                };

                List<AppCatalogEntry> discovered = new List<AppCatalogEntry>();

                for (int i = 0; i < lnkFiles.Count; i++)
                {
                    string lnk = lnkFiles[i];
                    bool skipFolder = false;
                    for (int f = 0; f < blacklistedFolders.Length; f++)
                    {
                        if (lnk.IndexOf(blacklistedFolders[f], StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            skipFolder = true;
                            break;
                        }
                    }
                    if (skipFolder) continue;

                    string target, args, iconLoc;
                    int iconIdx;
                    string lnkDesc;
                    ShellLinkHelper.ResolveShortcut(lnk, out target, out args, out iconLoc, out iconIdx, out lnkDesc);

                    if (string.IsNullOrEmpty(target) || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!File.Exists(target))
                        continue;

                    string rawName = IOPath.GetFileNameWithoutExtension(lnk);
                    string exeName = IOPath.GetFileName(target);
                    string combined = (rawName + " " + exeName).ToLowerInvariant();

                    bool skipWord = false;
                    for (int w = 0; w < blacklistedKeywords.Length; w++)
                    {
                        string kw = blacklistedKeywords[w];
                        if (combined.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (kw == "overwolflauncher" && string.Equals(rawName, "CurseForge", StringComparison.OrdinalIgnoreCase))
                                continue;
                            skipWord = true;
                            break;
                        }
                    }
                    if (skipWord) continue;

                    string cleanName = Regex.Replace(rawName, @"\s*\((64|32)-?bit\)\s*", "", RegexOptions.IgnoreCase);
                    cleanName = Regex.Replace(cleanName, @"(\.exe)?\s*[-—]\s*ярлык$", "", RegexOptions.IgnoreCase).Trim();
                    if (string.Equals(cleanName, "TorrServer-windows-amd64", StringComparison.OrdinalIgnoreCase))
                        cleanName = "TorrServer";
                    else if (string.Equals(cleanName, "Hалогоплательщик ЮЛ", StringComparison.OrdinalIgnoreCase))
                        cleanName = "Налогоплательщик ЮЛ";
                    else if (cleanName.StartsWith("Приложение сканирования Pantum", StringComparison.OrdinalIgnoreCase))
                        cleanName = "Pantum Сканер";

                    if (hiddenSet.Contains(cleanName) || seenTargets.Contains(target) || seenNames.Contains(cleanName))
                        continue;

                    seenTargets.Add(target);
                    seenNames.Add(cleanName);

                    ImageSource iconSrc = null;
                    string exeBase = IOPath.GetFileNameWithoutExtension(target);
                    string knownPng = MapProcessToKnownIcon(exeBase);
                    if (knownPng != null)
                    {
                        iconSrc = GetIcon(knownPng);
                    }
                    if (iconSrc == null && !string.IsNullOrEmpty(iconLoc) && File.Exists(iconLoc))
                    {
                        iconSrc = ExtractHighResIcon(iconLoc, iconIdx);
                    }
                    if (iconSrc == null)
                    {
                        iconSrc = ExtractHighResIcon(target, 0);
                    }
                    if (iconSrc == null)
                    {
                        iconSrc = GetIcon("finder.png");
                    }

                    bool inGamesFolder = lnk.IndexOf("\\Игры\\", StringComparison.OrdinalIgnoreCase) >= 0;

                    discovered.Add(new AppCatalogEntry
                    {
                        Title = cleanName,
                        Cmd = target,
                        Args = args,
                        VerifyPath = target,
                        Category = ClassifyAppCategory(cleanName, target, inGamesFolder),
                        IconSource = iconSrc
                    });
                }

                // 4. Scan Steam / Epic Games .url shortcuts in Desktop & Desktop\Игры
                List<string> urlFiles = new List<string>();
                if (!string.IsNullOrEmpty(desktop) && Directory.Exists(desktop))
                {
                    try { urlFiles.AddRange(Directory.GetFiles(desktop, "*.url", SearchOption.TopDirectoryOnly)); } catch { }
                    string gamesDir = IOPath.Combine(desktop, "Игры");
                    if (Directory.Exists(gamesDir))
                    {
                        try { urlFiles.AddRange(Directory.GetFiles(gamesDir, "*.url", SearchOption.TopDirectoryOnly)); } catch { }
                    }
                }

                for (int i = 0; i < urlFiles.Count; i++)
                {
                    string urlFile = urlFiles[i];
                    string gameName = IOPath.GetFileNameWithoutExtension(urlFile).Trim();
                    if (hiddenSet.Contains(gameName) || seenNames.Contains(gameName)) continue;

                    string launchUrl = "";
                    string iconFile = "";
                    int iconIdx = 0;
                    try
                    {
                        string[] lines = File.ReadAllLines(urlFile);
                        for (int l = 0; l < lines.Length; l++)
                        {
                            string line = lines[l].Trim();
                            if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                                launchUrl = line.Substring(4).Trim();
                            else if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                                iconFile = line.Substring(9).Trim();
                            else if (line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase))
                                int.TryParse(line.Substring(10).Trim(), out iconIdx);
                        }
                    }
                    catch { }

                    if (string.IsNullOrEmpty(launchUrl)) continue;
                    bool isGameProtocol = launchUrl.StartsWith("steam://rungameid/", StringComparison.OrdinalIgnoreCase) ||
                                          launchUrl.StartsWith("com.epicgames.launcher://", StringComparison.OrdinalIgnoreCase);
                    if (!isGameProtocol) continue;
                    if (string.IsNullOrEmpty(iconFile) || !File.Exists(iconFile)) continue;

                    seenNames.Add(gameName);
                    ImageSource gameIcon = ExtractHighResIcon(iconFile, iconIdx);
                    if (gameIcon == null) gameIcon = GetIcon("games.png");

                    discovered.Add(new AppCatalogEntry
                    {
                        Title = gameName,
                        Cmd = urlFile,
                        Args = "",
                        VerifyPath = iconFile,
                        Category = "Игры",
                        IconSource = gameIcon
                    });
                }

                discovered.Sort(delegate(AppCatalogEntry a, AppCatalogEntry b)
                {
                    return string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
                });

                list.AddRange(discovered);

                StringBuilder fp = new StringBuilder();
                for (int i = 0; i < list.Count; i++)
                {
                    fp.Append(list[i].Title).Append('|').Append(list[i].Cmd).Append(';');
                }
                string newFp = fp.ToString();
                newFingerprint = newFp;
                return list;
            }
            catch { }
            return null;
        }

        private void AddCoreApp(List<AppCatalogEntry> list, HashSet<string> seenNames, HashSet<string> hiddenSet, string title, string cmd, string args, string iconPng, string category)
        {
            if (hiddenSet.Contains(title)) return;
            seenNames.Add(title);
            list.Add(new AppCatalogEntry
            {
                Title = title,
                Cmd = cmd,
                Args = args,
                VerifyPath = "",
                Category = category,
                IconSource = GetIcon(iconPng)
            });
        }

        public BitmapImage GetIcon(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) fileName = "finder.png";
            lock (_iconLock)
            {
                BitmapImage cached;
                if (_iconCache.TryGetValue(fileName, out cached)) return cached;
            }

            string fullPath = IOPath.Combine(IconsDir, fileName);
            if (!File.Exists(fullPath))
            {
                fullPath = IOPath.Combine(IconsDir, "finder.png");
            }
            if (File.Exists(fullPath))
            {
                try
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 160; // Decode near the largest on-screen size (Stage Manager/Window Switcher), ~4x less memory than 512px
                    bmp.UriSource = new Uri(fullPath, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();
                    lock (_iconLock) { _iconCache[fileName] = bmp; }
                    return bmp;
                }
                catch { }
            }
            return null;
        }

    }
}
