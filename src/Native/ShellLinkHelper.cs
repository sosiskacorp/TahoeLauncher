using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace MacOSTahoe
{
    public static class ShellLinkHelper
    {
        public static void ResolveShortcut(
            string lnkPath,
            out string target,
            out string args,
            out string iconPath,
            out int iconIndex,
            out string description)
        {
            target = "";
            args = "";
            iconPath = "";
            iconIndex = 0;
            description = "";
            if (string.IsNullOrEmpty(lnkPath) || !File.Exists(lnkPath)) return;

            NativeMethods.ShellLink link = null;
            try
            {
                link = new NativeMethods.ShellLink();
                IPersistFile pf = link as IPersistFile;
                if (pf == null) return;
                pf.Load(lnkPath, 0);

                NativeMethods.IShellLinkW sl = link as NativeMethods.IShellLinkW;
                if (sl == null) return;

                StringBuilder sbPath = new StringBuilder(520);
                sl.GetPath(sbPath, sbPath.Capacity, IntPtr.Zero, 0);
                target = sbPath.ToString();

                StringBuilder sbArgs = new StringBuilder(512);
                sl.GetArguments(sbArgs, sbArgs.Capacity);
                args = sbArgs.ToString();

                StringBuilder sbIcon = new StringBuilder(512);
                sl.GetIconLocation(sbIcon, sbIcon.Capacity, out iconIndex);
                iconPath = sbIcon.ToString();

                StringBuilder sbDesc = new StringBuilder(512);
                sl.GetDescription(sbDesc, sbDesc.Capacity);
                description = sbDesc.ToString();
            }
            catch { }
            finally
            {
                if (link != null)
                {
                    try { Marshal.FinalReleaseComObject(link); } catch { }
                }
            }
        }

        public static string ResolveShortcutTarget(string lnkPath)
        {
            string target;
            string args;
            string iconPath;
            int iconIndex;
            string desc;
            ResolveShortcut(lnkPath, out target, out args, out iconPath, out iconIndex, out desc);
            return target ?? "";
        }
    }
}
