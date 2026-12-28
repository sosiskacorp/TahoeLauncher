using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace MacOSTahoe
{
    public sealed class GlobalMenuEntry
    {
        public string Label;
        public string Shortcut;
        public uint CommandId;
        public IntPtr SubMenuHandle;
        public int Position;
        public bool IsSeparator;
        public bool IsDisabled;
        public bool IsChecked;
    }

    public static class GlobalMenuHelper
    {
        private const uint MF_BYPOSITION = 0x00000400;
        private const uint MIIM_STATE = 0x00000001;
        private const uint MIIM_ID = 0x00000002;
        private const uint MIIM_SUBMENU = 0x00000004;
        private const uint MIIM_STRING = 0x00000040;
        private const uint MIIM_FTYPE = 0x00000100;
        private const uint MFT_SEPARATOR = 0x00000800;
        private const uint MFS_GRAYED = 0x00000003;
        private const uint MFS_CHECKED = 0x00000008;
        private const uint WM_INITMENUPOPUP = 0x0117;
        private const uint SMTO_ABORTIFHUNG = 0x0002;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MENUITEMINFO
        {
            public uint cbSize;
            public uint fMask;
            public uint fType;
            public uint fState;
            public uint wID;
            public IntPtr hSubMenu;
            public IntPtr hbmpChecked;
            public IntPtr hbmpUnchecked;
            public IntPtr dwItemData;
            public IntPtr dwTypeData;
            public uint cch;
            public IntPtr hbmpItem;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetMenu(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int GetMenuItemCount(IntPtr hMenu);

        [DllImport("user32.dll")]
        private static extern IntPtr GetSubMenu(IntPtr hMenu, int nPos);

        [DllImport("user32.dll")]
        private static extern uint GetMenuItemID(IntPtr hMenu, int nPos);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMenuItemInfoW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMenuItemInfo(IntPtr hMenu, uint uItem, [MarshalAs(UnmanagedType.Bool)] bool fByPosition, ref MENUITEMINFO lpmii);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMenuStringW")]
        private static extern int GetMenuString(IntPtr hMenu, uint uIDItem, StringBuilder lpString, int nMaxCount, uint uFlag);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        public static List<GlobalMenuEntry> ReadTopLevelMenus(IntPtr hwnd)
        {
            List<GlobalMenuEntry> result = new List<GlobalMenuEntry>();
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return result;

            try
            {
                IntPtr hMenu = GetMenu(hwnd);
                if (hMenu == IntPtr.Zero) return result;
                int count = GetMenuItemCount(hMenu);
                if (count <= 0 || count > 24) return result;

                int limit = Math.Min(count, 10);
                for (int i = 0; i < limit; i++)
                {
                    StringBuilder sb = new StringBuilder(128);
                    int len = GetMenuString(hMenu, (uint)i, sb, sb.Capacity, MF_BYPOSITION);
                    if (len <= 0) continue;
                    string label = CleanMnemonic(sb.ToString());
                    if (string.IsNullOrEmpty(label)) continue;

                    IntPtr sub = GetSubMenu(hMenu, i);
                    uint id = GetMenuItemID(hMenu, i);
                    if (sub == IntPtr.Zero && id == 0xFFFFFFFF) continue;

                    result.Add(new GlobalMenuEntry
                    {
                        Label = label,
                        Shortcut = "",
                        CommandId = id,
                        SubMenuHandle = sub,
                        Position = i,
                        IsSeparator = false,
                        IsDisabled = false,
                        IsChecked = false
                    });
                }
            }
            catch { }
            return result;
        }

        public static List<GlobalMenuEntry> ReadSubMenuItems(IntPtr hwnd, IntPtr hSubMenu, int menuPosition)
        {
            List<GlobalMenuEntry> result = new List<GlobalMenuEntry>();
            if (hSubMenu == IntPtr.Zero) return result;

            try
            {
                if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
                {
                    IntPtr unused;
                    SendMessageTimeout(hwnd, WM_INITMENUPOPUP, hSubMenu, new IntPtr(menuPosition), SMTO_ABORTIFHUNG, 60, out unused);
                }

                int count = GetMenuItemCount(hSubMenu);
                if (count <= 0) return result;
                int limit = Math.Min(count, 40);

                for (int i = 0; i < limit; i++)
                {
                    MENUITEMINFO mii = new MENUITEMINFO();
                    mii.cbSize = (uint)Marshal.SizeOf(typeof(MENUITEMINFO));
                    mii.fMask = MIIM_FTYPE | MIIM_STATE | MIIM_ID | MIIM_SUBMENU;
                    if (!GetMenuItemInfo(hSubMenu, (uint)i, true, ref mii)) continue;

                    if ((mii.fType & MFT_SEPARATOR) != 0)
                    {
                        result.Add(new GlobalMenuEntry { IsSeparator = true });
                        continue;
                    }

                    StringBuilder sb = new StringBuilder(256);
                    GetMenuString(hSubMenu, (uint)i, sb, sb.Capacity, MF_BYPOSITION);
                    string raw = sb.ToString();
                    if (string.IsNullOrEmpty(raw)) continue;

                    string label = raw;
                    string shortcut = "";
                    int tabIdx = raw.IndexOf('\t');
                    if (tabIdx >= 0)
                    {
                        label = raw.Substring(0, tabIdx);
                        shortcut = raw.Substring(tabIdx + 1).Trim();
                    }
                    label = CleanMnemonic(label);
                    if (string.IsNullOrEmpty(label)) continue;

                    result.Add(new GlobalMenuEntry
                    {
                        Label = label,
                        Shortcut = shortcut,
                        CommandId = mii.wID,
                        SubMenuHandle = mii.hSubMenu,
                        Position = i,
                        IsSeparator = false,
                        IsDisabled = (mii.fState & MFS_GRAYED) != 0,
                        IsChecked = (mii.fState & MFS_CHECKED) != 0
                    });
                }
            }
            catch { }
            return result;
        }

        public static void InvokeMenuCommand(IntPtr hwnd, uint cmdId)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd) || cmdId == 0 || cmdId == 0xFFFFFFFF) return;
            try
            {
                NativeMethods.ForceForegroundWindow(hwnd);
                NativeMethods.PostMessage(hwnd, NativeMethods.WM_COMMAND, new IntPtr((long)cmdId), IntPtr.Zero);
            }
            catch { }
        }

        private static string CleanMnemonic(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            StringBuilder sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                if (raw[i] == '&')
                {
                    if (i + 1 < raw.Length && raw[i + 1] == '&')
                    {
                        sb.Append('&');
                        i++;
                    }
                    continue;
                }
                sb.Append(raw[i]);
            }
            return sb.ToString().Trim();
        }
    }
}
