using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace MacOSTahoe
{
    public static class ClipboardUtil
    {
        public static bool CopyTextSafe(string text)
        {
            if (text == null) return false;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    Clipboard.SetText(text);
                    return true;
                }
                catch (COMException)
                {
                    if (attempt < 2)
                    {
                        Thread.Sleep(25);
                    }
                }
                catch
                {
                    return false;
                }
            }
            return false;
        }
    }
}
