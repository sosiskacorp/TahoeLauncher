using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Microsoft.Win32;

namespace MacOSTahoe
{
    public static class VirtualDesktopHelper
    {
        public static event Action DesktopChanged;
        private static readonly object _opLock = new object();

        private static void RaiseDesktopChanged()
        {
            Action handler = DesktopChanged;
            if (handler == null) return;
            try
            {
                if (Application.Current != null && Application.Current.Dispatcher != null && !Application.Current.Dispatcher.HasShutdownStarted)
                {
                    Application.Current.Dispatcher.BeginInvoke(handler);
                }
                else
                {
                    handler();
                }
            }
            catch { }
        }

        private static void SendWinCtrlKey(byte vk)
        {
            try
            {
                NativeMethods.SelfKey(0x5B, 0);
                NativeMethods.SelfKey(0x11, 0);
                NativeMethods.SelfKey(vk, 0);
                Thread.Sleep(50);
            }
            finally
            {
                NativeMethods.SelfKey(vk, NativeMethods.KEYEVENTF_KEYUP);
                NativeMethods.SelfKey(0x11, NativeMethods.KEYEVENTF_KEYUP);
                NativeMethods.SelfKey(0x5B, NativeMethods.KEYEVENTF_KEYUP);
            }
        }

        public static int GetDesktopCount()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops"))
                {
                    if (key != null)
                    {
                        byte[] ids = key.GetValue("VirtualDesktopIDs") as byte[];
                        if (ids != null && ids.Length >= 16)
                        {
                            return Math.Max(1, ids.Length / 16);
                        }
                    }
                }
            }
            catch { }
            return 1;
        }

        public static int GetCurrentDesktopIndex()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops"))
                {
                    if (key != null)
                    {
                        byte[] ids = key.GetValue("VirtualDesktopIDs") as byte[];
                        byte[] cur = key.GetValue("CurrentVirtualDesktop") as byte[];
                        if (ids != null && cur != null && ids.Length >= 16 && cur.Length == 16)
                        {
                            int count = ids.Length / 16;
                            for (int i = 0; i < count; i++)
                            {
                                bool match = true;
                                for (int b = 0; b < 16; b++)
                                {
                                    if (ids[i * 16 + b] != cur[b]) { match = false; break; }
                                }
                                if (match) return i;
                            }
                        }
                    }
                }
            }
            catch { }
            return 0;
        }

        public static List<string> GetDesktopNames()
        {
            List<string> list = new List<string>();
            try
            {
                int count = GetDesktopCount();
                for (int i = 0; i < count; i++)
                {
                    list.Add("Рабочий стол " + (i + 1).ToString());
                }
            }
            catch { }
            if (list.Count == 0) list.Add("Рабочий стол 1");
            return list;
        }

        public static void CreateNewDesktop()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (_opLock)
                {
                    SendWinCtrlKey(0x44); // Win + Ctrl + D
                    Thread.Sleep(300);
                }
                RaiseDesktopChanged();
            });
        }

        public static void CloseCurrentDesktop()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (_opLock)
                {
                    SendWinCtrlKey(0x73); // Win + Ctrl + F4
                    Thread.Sleep(300);
                }
                RaiseDesktopChanged();
            });
        }

        public static void SwitchToDesktop(int targetIndex)
        {
            if (targetIndex < 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (_opLock)
                {
                    int current = GetCurrentDesktopIndex();
                    int count = GetDesktopCount();

                    if (targetIndex >= count)
                    {
                        int toCreate = targetIndex - count + 1;
                        for (int i = 0; i < toCreate; i++)
                        {
                            SendWinCtrlKey(0x44);
                            Thread.Sleep(200);
                        }
                        RaiseDesktopChanged();
                        return;
                    }

                    if (targetIndex == current) return;

                    byte arrow = targetIndex > current ? (byte)0x27 : (byte)0x25;
                    int steps = Math.Abs(targetIndex - current);
                    for (int s = 0; s < steps; s++)
                    {
                        SendWinCtrlKey(arrow);
                        Thread.Sleep(150);
                    }
                    Thread.Sleep(200);
                }
                RaiseDesktopChanged();
            });
        }
    }
}
