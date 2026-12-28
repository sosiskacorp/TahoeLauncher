using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace MacOSTahoe
{
    /// <summary>
    /// Samples the active desktop wallpaper into a cached, downsampled, blurred and
    /// gently saturated BitmapSource so rounded WPF panels (AllowsTransparency=true)
    /// display true frosted wallpaper vibrancy with 0% idle CPU and zero DWM black corners.
    /// </summary>
    public static class WallpaperVibrancyHelper
    {
        private static readonly object _cacheLock = new object();
        private static string _cachedKey;
        private static BitmapSource _cachedDark;
        private static BitmapSource _cachedLight;
        private static bool _hookedUserPref;

        public static void InvalidateCache()
        {
            lock (_cacheLock)
            {
                _cachedKey = null;
                _cachedDark = null;
                _cachedLight = null;
            }
        }

        private static void EnsureUserPreferenceHook()
        {
            if (_hookedUserPref) return;
            lock (_cacheLock)
            {
                if (_hookedUserPref) return;
                _hookedUserPref = true;
                try
                {
                    SystemEvents.UserPreferenceChanged += delegate(object sender, UserPreferenceChangedEventArgs e)
                    {
                        if (e.Category == UserPreferenceCategory.Desktop ||
                            e.Category == UserPreferenceCategory.General ||
                            e.Category == UserPreferenceCategory.Color)
                        {
                            InvalidateCache();
                        }
                    };
                }
                catch { }
            }
        }

        private static string ResolveWallpaperPath(bool darkMode)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", false))
                {
                    if (key != null)
                    {
                        string wp = key.GetValue("WallPaper") as string;
                        if (!string.IsNullOrEmpty(wp) && File.Exists(wp))
                        {
                            return wp;
                        }
                    }
                }
            }
            catch { }

            try
            {
                if (ShellController.Instance != null && !string.IsNullOrEmpty(ShellController.Instance.WallpapersDir))
                {
                    string fallback = IOPath.Combine(
                        ShellController.Instance.WallpapersDir,
                        darkMode ? "26-Tahoe-Dark-6K.jpg" : "26-Tahoe-Light-6K.jpg");
                    if (File.Exists(fallback)) return fallback;
                }
            }
            catch { }

            return null;
        }

        public static BitmapSource GetBlurredWallpaper(bool darkMode)
        {
            EnsureUserPreferenceHook();
            string path = ResolveWallpaperPath(darkMode);
            if (string.IsNullOrEmpty(path)) return null;

            long ticks = 0L;
            try
            {
                ticks = File.GetLastWriteTimeUtc(path).Ticks;
            }
            catch { }

            string key = path + "|" + ticks.ToString();

            lock (_cacheLock)
            {
                if (string.Equals(_cachedKey, key, StringComparison.OrdinalIgnoreCase))
                {
                    BitmapSource hit = darkMode ? _cachedDark : _cachedLight;
                    if (hit != null) return hit;
                }
                else
                {
                    _cachedKey = key;
                    _cachedDark = null;
                    _cachedLight = null;
                }
            }

            BitmapSource built = BuildBlurredBitmap(path, darkMode);
            if (built != null)
            {
                lock (_cacheLock)
                {
                    if (string.Equals(_cachedKey, key, StringComparison.OrdinalIgnoreCase))
                    {
                        if (darkMode) _cachedDark = built;
                        else _cachedLight = built;
                    }
                }
            }
            return built;
        }

        public static Brush CreateBackdropBrush(Rect screenDipRect, bool darkMode, double opacity)
        {
            BitmapSource bmp = GetBlurredWallpaper(darkMode);
            if (bmp == null)
            {
                return LiquidGlassTheme.CreateCardGlassBrush(true);
            }

            double screenW = SystemParameters.PrimaryScreenWidth;
            double screenH = SystemParameters.PrimaryScreenHeight;
            if (screenW <= 1.0) screenW = 1920.0;
            if (screenH <= 1.0) screenH = 1080.0;

            double vx = screenDipRect.X / screenW;
            double vy = screenDipRect.Y / screenH;
            double vw = screenDipRect.Width / screenW;
            double vh = screenDipRect.Height / screenH;

            if (double.IsNaN(vx) || double.IsInfinity(vx)) vx = 0.0;
            if (double.IsNaN(vy) || double.IsInfinity(vy)) vy = 0.0;
            if (double.IsNaN(vw) || double.IsInfinity(vw) || vw <= 0.01) vw = 0.25;
            if (double.IsNaN(vh) || double.IsInfinity(vh) || vh <= 0.01) vh = 0.25;

            if (vw > 1.0) vw = 1.0;
            if (vh > 1.0) vh = 1.0;
            if (vx < 0.0) vx = 0.0;
            if (vy < 0.0) vy = 0.0;
            if (vx + vw > 1.0) vx = 1.0 - vw;
            if (vy + vh > 1.0) vy = 1.0 - vh;

            double safeOpacity = opacity;
            if (safeOpacity < 0.1) safeOpacity = 0.1;
            if (safeOpacity > 1.0) safeOpacity = 1.0;

            ImageBrush brush = new ImageBrush(bmp);
            brush.Stretch = Stretch.Fill;
            brush.ViewboxUnits = BrushMappingMode.RelativeToBoundingBox;
            brush.Viewbox = new Rect(vx, vy, vw, vh);
            brush.Opacity = safeOpacity;
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.Linear);
            if (brush.CanFreeze) brush.Freeze();
            return brush;
        }

        public static Brush CreateBackdropBrushForElement(FrameworkElement element, bool darkMode, double opacity)
        {
            if (element == null)
            {
                return LiquidGlassTheme.CreateCardGlassBrush(true);
            }
            try
            {
                Window w = Window.GetWindow(element);
                double width = element.ActualWidth > 1.0 ? element.ActualWidth : (w != null && w.ActualWidth > 1.0 ? w.ActualWidth : 360.0);
                double height = element.ActualHeight > 1.0 ? element.ActualHeight : (w != null && w.ActualHeight > 1.0 ? w.ActualHeight : 240.0);

                if (element.IsLoaded && PresentationSource.FromVisual(element) != null)
                {
                    Point topLeftPx = element.PointToScreen(new Point(0.0, 0.0));
                    double dpi = w != null ? NativeMethods.GetDpiScale(w) : 1.0;
                    if (dpi <= 0.1) dpi = 1.0;
                    return CreateBackdropBrush(new Rect(topLeftPx.X / dpi, topLeftPx.Y / dpi, width, height), darkMode, opacity);
                }

                if (w != null)
                {
                    double lw = w.ActualWidth > 1.0 ? w.ActualWidth : (double.IsNaN(w.Width) ? width : w.Width);
                    double lh = w.ActualHeight > 1.0 ? w.ActualHeight : (double.IsNaN(w.Height) ? height : w.Height);
                    double lx = double.IsNaN(w.Left) ? (SystemParameters.PrimaryScreenWidth - lw) * 0.5 : w.Left;
                    double ly = double.IsNaN(w.Top) ? (SystemParameters.PrimaryScreenHeight - lh) * 0.5 : w.Top;
                    return CreateBackdropBrush(new Rect(lx, ly, lw, lh), darkMode, opacity);
                }
            }
            catch { }

            return CreateBackdropBrush(new Rect(
                (SystemParameters.PrimaryScreenWidth - 360.0) * 0.5,
                (SystemParameters.PrimaryScreenHeight - 240.0) * 0.5,
                360.0,
                240.0), darkMode, opacity);
        }

        private static BitmapSource BuildBlurredBitmap(string filePath, bool darkMode)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(filePath);
                BitmapImage img = new BitmapImage();
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    img.BeginInit();
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.DecodePixelWidth = 320;
                    img.StreamSource = ms;
                    img.EndInit();
                }
                if (img.CanFreeze) img.Freeze();

                FormatConvertedBitmap converted = new FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0);
                int w = converted.PixelWidth;
                int h = converted.PixelHeight;
                if (w <= 4 || h <= 4) return null;

                int stride = w * 4;
                byte[] src = new byte[h * stride];
                byte[] tmp = new byte[h * stride];
                converted.CopyPixels(src, stride, 0);

                // Two-pass separable box blur (radius 6) approximates a smooth Gaussian bokeh.
                const int radius = 6;
                BoxBlurHorizontal(src, tmp, w, h, stride, radius);
                BoxBlurVertical(tmp, src, w, h, stride, radius);
                BoxBlurHorizontal(src, tmp, w, h, stride, radius);
                BoxBlurVertical(tmp, src, w, h, stride, radius);

                // Subtle saturation boost (1.18x) + theme-adaptive glass veil.
                double sat = darkMode ? 1.18 : 1.10;
                double veilAlpha = darkMode ? 0.56 : 0.72;
                double invVeil = 1.0 - veilAlpha;
                double veilR = darkMode ? 18.0 : 246.0;
                double veilG = darkMode ? 22.0 : 248.0;
                double veilB = darkMode ? 32.0 : 252.0;

                int totalPixels = w * h;
                for (int i = 0; i < totalPixels; i++)
                {
                    int idx = i * 4;
                    double b = src[idx];
                    double g = src[idx + 1];
                    double r = src[idx + 2];

                    double luma = 0.2126 * r + 0.7152 * g + 0.0722 * b;
                    r = luma + (r - luma) * sat;
                    g = luma + (g - luma) * sat;
                    b = luma + (b - luma) * sat;

                    r = r * invVeil + veilR * veilAlpha;
                    g = g * invVeil + veilG * veilAlpha;
                    b = b * invVeil + veilB * veilAlpha;

                    src[idx] = ClampByte(b);
                    src[idx + 1] = ClampByte(g);
                    src[idx + 2] = ClampByte(r);
                    src[idx + 3] = 255;
                }

                BitmapSource result = BitmapSource.Create(w, h, 96.0, 96.0, PixelFormats.Bgra32, null, src, stride);
                if (result.CanFreeze) result.Freeze();
                return result;
            }
            catch
            {
                return null;
            }
        }

        private static byte ClampByte(double v)
        {
            if (v <= 0.0) return 0;
            if (v >= 255.0) return 255;
            return (byte)v;
        }

        private static void BoxBlurHorizontal(byte[] src, byte[] dst, int w, int h, int stride, int radius)
        {
            int window = radius * 2 + 1;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                int sumB = 0;
                int sumG = 0;
                int sumR = 0;

                for (int k = -radius; k <= radius; k++)
                {
                    int sx = k;
                    if (sx < 0) sx = 0;
                    else if (sx >= w) sx = w - 1;
                    int p = row + sx * 4;
                    sumB += src[p];
                    sumG += src[p + 1];
                    sumR += src[p + 2];
                }

                for (int x = 0; x < w; x++)
                {
                    int outP = row + x * 4;
                    dst[outP] = (byte)(sumB / window);
                    dst[outP + 1] = (byte)(sumG / window);
                    dst[outP + 2] = (byte)(sumR / window);
                    dst[outP + 3] = 255;

                    int removeX = x - radius;
                    if (removeX < 0) removeX = 0;
                    int addX = x + radius + 1;
                    if (addX >= w) addX = w - 1;

                    int remP = row + removeX * 4;
                    int addP = row + addX * 4;
                    sumB += src[addP] - src[remP];
                    sumG += src[addP + 1] - src[remP + 1];
                    sumR += src[addP + 2] - src[remP + 2];
                }
            }
        }

        private static void BoxBlurVertical(byte[] src, byte[] dst, int w, int h, int stride, int radius)
        {
            int window = radius * 2 + 1;
            for (int x = 0; x < w; x++)
            {
                int col = x * 4;
                int sumB = 0;
                int sumG = 0;
                int sumR = 0;

                for (int k = -radius; k <= radius; k++)
                {
                    int sy = k;
                    if (sy < 0) sy = 0;
                    else if (sy >= h) sy = h - 1;
                    int p = sy * stride + col;
                    sumB += src[p];
                    sumG += src[p + 1];
                    sumR += src[p + 2];
                }

                for (int y = 0; y < h; y++)
                {
                    int outP = y * stride + col;
                    dst[outP] = (byte)(sumB / window);
                    dst[outP + 1] = (byte)(sumG / window);
                    dst[outP + 2] = (byte)(sumR / window);
                    dst[outP + 3] = 255;

                    int removeY = y - radius;
                    if (removeY < 0) removeY = 0;
                    int addY = y + radius + 1;
                    if (addY >= h) addY = h - 1;

                    int remP = removeY * stride + col;
                    int addP = addY * stride + col;
                    sumB += src[addP] - src[remP];
                    sumG += src[addP + 1] - src[remP + 1];
                    sumR += src[addP + 2] - src[remP + 2];
                }
            }
        }
    }
}
