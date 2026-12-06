using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacOSTahoe
{
    public static class ShellIconHelper
    {
        public static BitmapSource ExtractShellIcon(string path, params int[] shilSizes)
        {
            if (string.IsNullOrEmpty(path)) return null;

            NativeMethods.IImageList imgList = null;
            IntPtr hIcon = IntPtr.Zero;
            try
            {
                NativeMethods.SHFILEINFO shfi = new NativeMethods.SHFILEINFO();
                IntPtr res = NativeMethods.SHGetFileInfo(
                    path,
                    0,
                    ref shfi,
                    (uint)Marshal.SizeOf(typeof(NativeMethods.SHFILEINFO)),
                    NativeMethods.SHGFI_SYSICONINDEX);

                if (shfi.hIcon != IntPtr.Zero)
                {
                    try { NativeMethods.DestroyIcon(shfi.hIcon); } catch { }
                    shfi.hIcon = IntPtr.Zero;
                }

                if (res != IntPtr.Zero && shfi.iIcon >= 0 && shilSizes != null && shilSizes.Length > 0)
                {
                    Guid iid = NativeMethods.IID_IImageList;
                    for (int i = 0; i < shilSizes.Length; i++)
                    {
                        imgList = null;
                        if (NativeMethods.SHGetImageList(shilSizes[i], ref iid, out imgList) == 0 && imgList != null)
                        {
                            if (imgList.GetIcon(shfi.iIcon, NativeMethods.ILD_TRANSPARENT, out hIcon) == 0 && hIcon != IntPtr.Zero)
                            {
                                BitmapSource bmp = Imaging.CreateBitmapSourceFromHIcon(
                                    hIcon,
                                    Int32Rect.Empty,
                                    BitmapSizeOptions.FromEmptyOptions());
                                if (bmp != null)
                                {
                                    if (bmp.CanFreeze) bmp.Freeze();
                                    return bmp;
                                }
                            }
                        }
                        if (hIcon != IntPtr.Zero)
                        {
                            try { NativeMethods.DestroyIcon(hIcon); } catch { }
                            hIcon = IntPtr.Zero;
                        }
                    }
                }

                NativeMethods.SHFILEINFO shfiIcon = new NativeMethods.SHFILEINFO();
                IntPtr iconRes = NativeMethods.SHGetFileInfo(
                    path,
                    0,
                    ref shfiIcon,
                    (uint)Marshal.SizeOf(typeof(NativeMethods.SHFILEINFO)),
                    NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON);
                if (iconRes != IntPtr.Zero && shfiIcon.hIcon != IntPtr.Zero)
                {
                    try
                    {
                        BitmapSource bmp = Imaging.CreateBitmapSourceFromHIcon(
                            shfiIcon.hIcon,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                        if (bmp != null)
                        {
                            if (bmp.CanFreeze) bmp.Freeze();
                            return bmp;
                        }
                    }
                    finally
                    {
                        try { NativeMethods.DestroyIcon(shfiIcon.hIcon); } catch { }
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
    }
}
