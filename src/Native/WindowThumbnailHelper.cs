using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacOSTahoe
{
    public static class WindowThumbnailHelper
    {
        private sealed class SnapshotEntry
        {
            public BitmapSource Image;
            public DateTime CapturedUtc;
            public long LastAccessTick;
        }

        private const int MaxCacheEntries = 48;
        private static readonly TimeSpan FreshDuration = TimeSpan.FromSeconds(2.0);
        private static readonly object _cacheLock = new object();
        private static readonly Dictionary<IntPtr, SnapshotEntry> _cache = new Dictionary<IntPtr, SnapshotEntry>();
        private static long _accessCounter = 0;

        public static BitmapSource CaptureWindowSnapshot(IntPtr hwnd, int maxWidth, int maxHeight)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd))
            {
                RemoveCached(hwnd);
                return null;
            }

            if (maxWidth <= 0) maxWidth = 272;
            if (maxHeight <= 0) maxHeight = 160;

            SnapshotEntry cached = null;
            lock (_cacheLock)
            {
                if (_cache.TryGetValue(hwnd, out cached))
                {
                    cached.LastAccessTick = ++_accessCounter;
                    if (NativeMethods.IsIconic(hwnd) || !NativeMethods.IsWindowVisible(hwnd))
                    {
                        return cached.Image;
                    }
                    if ((DateTime.UtcNow - cached.CapturedUtc) < FreshDuration)
                    {
                        return cached.Image;
                    }
                }
            }

            if (NativeMethods.IsIconic(hwnd) || !NativeMethods.IsWindowVisible(hwnd))
            {
                return cached != null ? cached.Image : null;
            }

            BitmapSource fresh = CaptureFreshBitmap(hwnd, maxWidth, maxHeight);
            if (fresh != null)
            {
                lock (_cacheLock)
                {
                    EvictIfNeeded();
                    _cache[hwnd] = new SnapshotEntry
                    {
                        Image = fresh,
                        CapturedUtc = DateTime.UtcNow,
                        LastAccessTick = ++_accessCounter
                    };
                }
                return fresh;
            }

            return cached != null ? cached.Image : null;
        }

        public static void PruneDeadWindows()
        {
            lock (_cacheLock)
            {
                List<IntPtr> dead = null;
                foreach (IntPtr hwnd in _cache.Keys)
                {
                    if (!NativeMethods.IsWindow(hwnd))
                    {
                        if (dead == null) dead = new List<IntPtr>();
                        dead.Add(hwnd);
                    }
                }
                if (dead != null)
                {
                    for (int i = 0; i < dead.Count; i++)
                    {
                        _cache.Remove(dead[i]);
                    }
                }
            }
        }

        public static void RemoveCached(IntPtr hwnd)
        {
            lock (_cacheLock)
            {
                _cache.Remove(hwnd);
            }
        }

        private static void EvictIfNeeded()
        {
            if (_cache.Count < MaxCacheEntries) return;
            IntPtr oldestKey = IntPtr.Zero;
            long oldestTick = long.MaxValue;
            foreach (KeyValuePair<IntPtr, SnapshotEntry> kvp in _cache)
            {
                if (!NativeMethods.IsWindow(kvp.Key))
                {
                    oldestKey = kvp.Key;
                    break;
                }
                if (kvp.Value.LastAccessTick < oldestTick)
                {
                    oldestTick = kvp.Value.LastAccessTick;
                    oldestKey = kvp.Key;
                }
            }
            if (oldestKey != IntPtr.Zero)
            {
                _cache.Remove(oldestKey);
            }
        }

        private static BitmapSource CaptureFreshBitmap(IntPtr hwnd, int maxWidth, int maxHeight)
        {
            NativeMethods.RECT r;
            if (!NativeMethods.GetWindowRect(hwnd, out r)) return null;
            int w = r.Right - r.Left;
            int h = r.Bottom - r.Top;
            if (w <= 20 || h <= 20 || w > 12000 || h > 8000) return null;

            IntPtr screenDc = IntPtr.Zero;
            IntPtr memDc = IntPtr.Zero;
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldObj = IntPtr.Zero;
            try
            {
                screenDc = NativeMethods.GetDC(IntPtr.Zero);
                if (screenDc == IntPtr.Zero) return null;

                memDc = NativeMethods.CreateCompatibleDC(screenDc);
                if (memDc == IntPtr.Zero) return null;

                hBitmap = NativeMethods.CreateCompatibleBitmap(screenDc, w, h);
                if (hBitmap == IntPtr.Zero) return null;

                oldObj = NativeMethods.SelectObject(memDc, hBitmap);
                bool ok = NativeMethods.PrintWindow(hwnd, memDc, NativeMethods.PW_RENDERFULLCONTENT);
                if (!ok)
                {
                    ok = NativeMethods.PrintWindow(hwnd, memDc, 0);
                }
                if (!ok) return null;

                BitmapSource raw = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                if (raw == null) return null;

                double scaleX = (double)maxWidth / (double)w;
                double scaleY = (double)maxHeight / (double)h;
                double scale = Math.Min(1.0, Math.Min(scaleX, scaleY));
                BitmapSource result;
                if (scale < 0.99)
                {
                    ScaleTransform st = new ScaleTransform(scale, scale);
                    if (st.CanFreeze) st.Freeze();
                    TransformedBitmap scaled = new TransformedBitmap(raw, st);
                    if (scaled.CanFreeze) scaled.Freeze();
                    result = scaled;
                }
                else
                {
                    if (raw.CanFreeze) raw.Freeze();
                    result = raw;
                }

                // Skip completely blank/transparent captures (black-zero frame).
                if (IsLikelyEmptyFrame(result)) return null;
                return result;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (oldObj != IntPtr.Zero && memDc != IntPtr.Zero) NativeMethods.SelectObject(memDc, oldObj);
                if (hBitmap != IntPtr.Zero) NativeMethods.DeleteObject(hBitmap);
                if (memDc != IntPtr.Zero) NativeMethods.DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private static bool IsLikelyEmptyFrame(BitmapSource bmp)
        {
            try
            {
                int w = bmp.PixelWidth;
                int h = bmp.PixelHeight;
                if (w < 4 || h < 4) return true;
                int stride = w * 4;
                byte[] sampleRow = new byte[stride];
                int[] ys = new int[] { h / 4, h / 2, (h * 3) / 4 };
                for (int ri = 0; ri < ys.Length; ri++)
                {
                    int y = ys[ri];
                    bmp.CopyPixels(new Int32Rect(0, y, w, 1), sampleRow, stride, 0);
                    int step = Math.Max(4, (w / 12) * 4);
                    for (int x = 0; x + 3 < stride; x += step)
                    {
                        if (sampleRow[x] > 2 || sampleRow[x + 1] > 2 || sampleRow[x + 2] > 2)
                        {
                            return false;
                        }
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
