using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MacOSTahoe
{
    internal static class TrayIconHelper
    {
        private static readonly Guid ClsidCUIAutomation8 = new Guid("e22ad333-b25f-460c-83d0-0581107395c9");
        private static readonly Guid ClsidCUIAutomation = new Guid("ff48dba4-60ef-4201-aa87-54103eef594e");
        private static readonly Guid IidIUIAutomation = new Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee");
        private static readonly Guid IidIUIAutomationElement3 = new Guid("8471df34-aee0-4a01-a7de-7db9af12c296");
        private static readonly Guid IidIUIAutomationInvokePattern = new Guid("fb377fbe-8ea6-46d5-9c73-6499642d3059");

        private const int TreeScopeChildren = 2;
        private const int TreeScopeDescendants = 4;
        private const int UiaInvokePatternId = 10000;
        private const int SwShowNoActivate = 4;

        private const int VkLbutton = 0x01;
        private const int VkRbutton = 0x02;
        private const uint InputMouse = 0;
        private const uint MouseEventfLeftDown = 0x0002;
        private const uint MouseEventfLeftUp = 0x0004;
        private const uint MouseEventfRightDown = 0x0008;
        private const uint MouseEventfRightUp = 0x0010;

        private const uint WmUserSystray = 0x0401;
        private const int FyneSystrayUid = 100;
        private const int WmLbuttonUp = 0x0202;
        private const int WmRbuttonUp = 0x0205;

        public static volatile string LastDiagnostic = "";

        private static readonly string[] IgnoredTrayElements = new string[]
        {
            "показать скрытые значки",
            "show hidden icons",
            "переполнение",
            "overflow",
            "система",
            "system tray"
        };

        [StructLayout(LayoutKind.Sequential)]
        private struct TagRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TagPoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)]
            public MOUSEINPUT mi;
            [FieldOffset(0)]
            public KEYBDINPUT ki;
            [FieldOffset(0)]
            public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance(
            ref Guid rclsid,
            IntPtr pUnkOuter,
            uint dwClsContext,
            ref Guid riid,
            out IntPtr ppv);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
        private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int ElementFromHandleFn(IntPtr self, IntPtr hwnd, out IntPtr element);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateTrueConditionFn(IntPtr self, out IntPtr condition);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int FindAllFn(IntPtr self, int scope, IntPtr condition, out IntPtr elementArray);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetCurrentPatternFn(IntPtr self, int patternId, out IntPtr pattern);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetBstrFn(IntPtr self, out IntPtr bstr);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetBoundingRectFn(IntPtr self, out TagRect rect);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetClickablePointFn(IntPtr self, out TagPoint point, out int gotClickable);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetLengthFn(IntPtr self, out int length);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetElementFn(IntPtr self, int index, out IntPtr element);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int NoArgComFn(IntPtr self);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate bool EnumWindowsCallback(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsCallback lpEnumFunc, IntPtr lParam);

        public static int GetNativeInputStructSize()
        {
            return Marshal.SizeOf(typeof(INPUT));
        }

        public static bool IsDirectSystrayWindowClass(string className)
        {
            return string.Equals(className, "SystrayClass", StringComparison.Ordinal);
        }

        public static bool TryFindDirectSystrayWindow(IList<int> pids, string processName, out IntPtr targetHwnd, out uint targetPid)
        {
            targetHwnd = IntPtr.Zero;
            targetPid = 0;

            HashSet<int> candidatePids = new HashSet<int>();
            if (pids != null)
            {
                for (int i = 0; i < pids.Count; i++)
                {
                    if (pids[i] > 0) candidatePids.Add(pids[i]);
                }
            }

            if (!string.IsNullOrEmpty(processName))
            {
                try
                {
                    Process[] byName = Process.GetProcessesByName(processName);
                    for (int i = 0; i < byName.Length; i++)
                    {
                        try { candidatePids.Add(byName[i].Id); }
                        catch { }
                        finally { try { byName[i].Dispose(); } catch { } }
                    }
                }
                catch { }
            }

            IntPtr foundHwnd = IntPtr.Zero;
            uint foundPid = 0;

            NativeMethods.EnumWindowsProc enumCb = delegate(IntPtr hwnd, IntPtr lParam)
            {
                string cls = ReadWindowClass(hwnd);
                if (!IsDirectSystrayWindowClass(cls)) return true;

                uint winPid = 0;
                NativeMethods.GetWindowThreadProcessId(hwnd, out winPid);
                if (winPid == 0) return true;

                bool matched = candidatePids.Contains((int)winPid);
                if (!matched && !string.IsNullOrEmpty(processName))
                {
                    try
                    {
                        string imgPath = NativeMethods.GetProcessImagePathSafe(winPid);
                        if (!string.IsNullOrEmpty(imgPath))
                        {
                            string imgName = Path.GetFileNameWithoutExtension(imgPath);
                            if (string.Equals(imgName, processName, StringComparison.OrdinalIgnoreCase))
                            {
                                matched = true;
                            }
                        }
                    }
                    catch { }
                }

                if (matched)
                {
                    foundHwnd = hwnd;
                    foundPid = winPid;
                    return false;
                }

                return true;
            };

            NativeMethods.EnumWindows(enumCb, IntPtr.Zero);
            GC.KeepAlive(enumCb);

            targetHwnd = foundHwnd;
            targetPid = foundPid;
            return foundHwnd != IntPtr.Zero;
        }

        public static bool CanTriggerDirectTrayMenu(IList<int> pids, string processName)
        {
            IntPtr h;
            uint p;
            return TryFindDirectSystrayWindow(pids, processName, out h, out p);
        }

        public static bool IsDirectAfterburnerWindow(string className, string title)
        {
            return !string.IsNullOrEmpty(className) &&
                   !string.IsNullOrEmpty(title) &&
                   className.StartsWith("Afx:", StringComparison.Ordinal) &&
                   title.StartsWith("MSI Afterburner", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryFindDirectAfterburnerWindow(IList<int> pids, out IntPtr targetHwnd, out uint targetPid)
        {
            targetHwnd = IntPtr.Zero;
            targetPid = 0;

            HashSet<int> candidatePids = new HashSet<int>();
            if (pids != null)
            {
                for (int i = 0; i < pids.Count; i++)
                {
                    if (pids[i] > 0) candidatePids.Add(pids[i]);
                }
            }

            try
            {
                Process[] byName = Process.GetProcessesByName("MSIAfterburner");
                for (int i = 0; i < byName.Length; i++)
                {
                    try { candidatePids.Add(byName[i].Id); }
                    catch { }
                    finally { try { byName[i].Dispose(); } catch { } }
                }
            }
            catch { }

            IntPtr foundHwnd = IntPtr.Zero;
            uint foundPid = 0;

            NativeMethods.EnumWindowsProc enumCb = delegate(IntPtr hwnd, IntPtr lParam)
            {
                string cls = ReadWindowClass(hwnd);
                if (string.IsNullOrEmpty(cls) || !cls.StartsWith("Afx:", StringComparison.Ordinal)) return true;

                uint winPid = 0;
                NativeMethods.GetWindowThreadProcessId(hwnd, out winPid);
                if (winPid == 0) return true;

                bool matched = candidatePids.Contains((int)winPid);
                if (!matched)
                {
                    try
                    {
                        string imgPath = NativeMethods.GetProcessImagePathSafe(winPid);
                        if (!string.IsNullOrEmpty(imgPath))
                        {
                            string imgName = Path.GetFileNameWithoutExtension(imgPath);
                            if (string.Equals(imgName, "MSIAfterburner", StringComparison.OrdinalIgnoreCase))
                            {
                                matched = true;
                            }
                        }
                    }
                    catch { }
                }
                if (!matched) return true;

                string title = NativeMethods.GetWindowTextSafe(hwnd);
                if (IsDirectAfterburnerWindow(cls, title))
                {
                    foundHwnd = hwnd;
                    foundPid = winPid;
                    return false;
                }
                return true;
            };

            NativeMethods.EnumWindows(enumCb, IntPtr.Zero);
            GC.KeepAlive(enumCb);
            targetHwnd = foundHwnd;
            targetPid = foundPid;
            return foundHwnd != IntPtr.Zero;
        }

        public static void PreGrantForegroundForDirectTray(IList<int> pids, string processName)
        {
            try
            {
                NativeMethods.AllowSetForegroundWindow(-1);
            }
            catch { }
        }

        public static bool TryTriggerDirectTrayIcon(IList<int> pids, string processName, bool contextMenu)
        {
            if (string.Equals(processName, "MSIAfterburner", StringComparison.OrdinalIgnoreCase) &&
                NativeMethods.IsCurrentProcessElevated())
            {
                IntPtr abHwnd;
                uint abPid;
                if (TryFindDirectAfterburnerWindow(pids, out abHwnd, out abPid))
                {
                    WaitForMouseButtonsUp(400);
                    Thread.Sleep(30);
                    if (abPid != 0) NativeMethods.AllowSetForegroundWindow((int)abPid);
                    IntPtr abLParam = new IntPtr(contextMenu ? WmRbuttonUp : WmLbuttonUp);
                    if (PostMessageW(abHwnd, 0x8001 /* WM_APP + 1 */, IntPtr.Zero, abLParam))
                    {
                        LastDiagnostic = "direct:afterburner:0x" + abHwnd.ToInt64().ToString("X") + ":pid=" + abPid;
                        return true;
                    }
                }
            }

            IntPtr hwnd;
            uint pid;
            if (!TryFindDirectSystrayWindow(pids, processName, out hwnd, out pid))
            {
                LastDiagnostic = "direct:not-found";
                return false;
            }

            WaitForMouseButtonsUp(400);
            Thread.Sleep(30);

            if (pid != 0)
            {
                NativeMethods.AllowSetForegroundWindow((int)pid);
            }

            IntPtr lParam = new IntPtr(contextMenu ? WmRbuttonUp : WmLbuttonUp);
            bool posted = PostMessageW(hwnd, WmUserSystray, new IntPtr(FyneSystrayUid), lParam);
            if (posted)
            {
                LastDiagnostic = "direct:posted:0x" + hwnd.ToInt64().ToString("X") + ":pid=" + pid;
                return true;
            }

            int err = Marshal.GetLastWin32Error();
            LastDiagnostic = "direct:post-failed:err=" + err;
            return false;
        }

        private static Delegate GetVTableMethod(IntPtr comPtr, int slotIndex, Type delegateType)
        {
            IntPtr vtable = Marshal.ReadIntPtr(comPtr);
            IntPtr methodPtr = Marshal.ReadIntPtr(vtable, slotIndex * IntPtr.Size);
            return Marshal.GetDelegateForFunctionPointer(methodPtr, delegateType);
        }

        private static void SafeRelease(ref IntPtr ptr)
        {
            if (ptr != IntPtr.Zero)
            {
                try { Marshal.Release(ptr); }
                catch { }
                ptr = IntPtr.Zero;
            }
        }

        private static IntPtr CreateAutomationInstance()
        {
            Guid clsid8 = ClsidCUIAutomation8;
            Guid iid = IidIUIAutomation;
            IntPtr uia = IntPtr.Zero;
            const uint ClsctxInprocServer = 1;
            int hr = CoCreateInstance(ref clsid8, IntPtr.Zero, ClsctxInprocServer, ref iid, out uia);
            if (hr >= 0 && uia != IntPtr.Zero)
            {
                return uia;
            }

            SafeRelease(ref uia);
            Guid clsid = ClsidCUIAutomation;
            hr = CoCreateInstance(ref clsid, IntPtr.Zero, ClsctxInprocServer, ref iid, out uia);
            if (hr >= 0 && uia != IntPtr.Zero)
            {
                return uia;
            }

            SafeRelease(ref uia);
            return IntPtr.Zero;
        }

        public static bool ProbeComAvailable()
        {
            bool ok = false;
            Thread t = new Thread(delegate()
            {
                IntPtr uia = IntPtr.Zero;
                IntPtr cond = IntPtr.Zero;
                try
                {
                    uia = CreateAutomationInstance();
                    if (uia == IntPtr.Zero) return;
                    CreateTrueConditionFn createTrue = (CreateTrueConditionFn)GetVTableMethod(uia, 21, typeof(CreateTrueConditionFn));
                    int hr = createTrue(uia, out cond);
                    ok = (hr >= 0 && cond != IntPtr.Zero);
                }
                catch
                {
                    ok = false;
                }
                finally
                {
                    SafeRelease(ref cond);
                    SafeRelease(ref uia);
                }
            });
            t.SetApartmentState(ApartmentState.MTA);
            t.IsBackground = true;
            t.Start();
            t.Join(2000);
            return ok;
        }

        public static List<string> BuildTraySearchTerms(string processName, string displayName, string trayTooltip)
        {
            List<string> terms = new List<string>();
            AddUniqueTerm(terms, trayTooltip);

            if (!string.IsNullOrEmpty(trayTooltip))
            {
                int colonIdx = trayTooltip.IndexOf(':');
                if (colonIdx > 1)
                {
                    AddUniqueTerm(terms, trayTooltip.Substring(0, colonIdx).Trim());
                }
                int commaIdx = trayTooltip.IndexOf(',');
                if (commaIdx > 1)
                {
                    AddUniqueTerm(terms, trayTooltip.Substring(0, commaIdx).Trim());
                }
            }

            AddUniqueTerm(terms, displayName);

            if (!string.IsNullOrEmpty(processName))
            {
                string proc = processName.Trim();
                AddUniqueTerm(terms, proc);

                if (proc.EndsWith("-tray", StringComparison.OrdinalIgnoreCase) && proc.Length > 5)
                {
                    AddUniqueTerm(terms, proc.Substring(0, proc.Length - 5));
                }
                else if (proc.EndsWith("tray", StringComparison.OrdinalIgnoreCase) && proc.Length > 4)
                {
                    AddUniqueTerm(terms, proc.Substring(0, proc.Length - 4));
                }

                if (string.Equals(proc, "MSIAfterburner", StringComparison.OrdinalIgnoreCase))
                {
                    AddUniqueTerm(terms, "MSI Afterburner");
                    AddUniqueTerm(terms, "Afterburner");
                }
                else if (string.Equals(proc, "RTSS", StringComparison.OrdinalIgnoreCase))
                {
                    AddUniqueTerm(terms, "RivaTuner");
                }
            }

            return terms;
        }

        private static void AddUniqueTerm(List<string> terms, string candidate)
        {
            if (string.IsNullOrEmpty(candidate)) return;
            string trimmed = candidate.Trim();
            if (trimmed.Length < 2) return;

            for (int i = 0; i < terms.Count; i++)
            {
                if (string.Equals(terms[i], trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }
            terms.Add(trimmed);
        }

        public static bool IsOverflowChevronName(string name, string autoId, string className)
        {
            string lowerName = !string.IsNullOrEmpty(name) ? name.Trim().ToLowerInvariant() : "";
            if (lowerName.Contains("показать скрытые значки") ||
                lowerName.Contains("show hidden icons"))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(className) &&
                className.IndexOf("Chevron", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            if (string.Equals(autoId, "SystemTrayIcon", StringComparison.OrdinalIgnoreCase) &&
                (lowerName.Contains("скрыт") || lowerName.Contains("hidden") || lowerName.Contains("overflow")))
            {
                return true;
            }

            return false;
        }

        public static bool MatchesTrayIconName(string candidateName, string candidateAutoId, IList<string> searchTerms)
        {
            if (searchTerms == null || searchTerms.Count == 0) return false;

            string combined = ((candidateName ?? "") + " " + (candidateAutoId ?? "")).Trim();
            if (string.IsNullOrEmpty(combined)) return false;

            string lowerCombined = combined.ToLowerInvariant();
            for (int i = 0; i < IgnoredTrayElements.Length; i++)
            {
                if (lowerCombined == IgnoredTrayElements[i] ||
                    lowerCombined.StartsWith(IgnoredTrayElements[i] + " ", StringComparison.Ordinal))
                {
                    return false;
                }
            }

            for (int i = 0; i < searchTerms.Count; i++)
            {
                string term = searchTerms[i];
                if (string.IsNullOrEmpty(term)) continue;

                if (!string.IsNullOrEmpty(candidateName) &&
                    candidateName.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                if (!string.IsNullOrEmpty(candidateAutoId) &&
                    candidateAutoId.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static void WaitForMouseButtonsUp(int maxWaitMs)
        {
            int waited = 0;
            while (waited < maxWaitMs)
            {
                bool leftDown = (GetAsyncKeyState(VkLbutton) & 0x8000) != 0;
                bool rightDown = (GetAsyncKeyState(VkRbutton) & 0x8000) != 0;
                if (!leftDown && !rightDown) return;
                Thread.Sleep(20);
                waited += 20;
            }
        }

        private static void SendMouseClickAt(int x, int y, bool rightClick)
        {
            SetCursorPos(x, y);
            Thread.Sleep(35);

            int cbSize = Marshal.SizeOf(typeof(INPUT));
            INPUT[] down = new INPUT[1];
            down[0] = new INPUT();
            down[0].type = InputMouse;
            down[0].U.mi.dwFlags = rightClick ? MouseEventfRightDown : MouseEventfLeftDown;
            SendInput(1, down, cbSize);

            Thread.Sleep(25);

            INPUT[] up = new INPUT[1];
            up[0] = new INPUT();
            up[0].type = InputMouse;
            up[0].U.mi.dwFlags = rightClick ? MouseEventfRightUp : MouseEventfLeftUp;
            SendInput(1, up, cbSize);
        }

        private static bool IsOverflowVisible()
        {
            IntPtr xamlOverflow = NativeMethods.FindWindow("TopLevelWindowForOverflowXamlIsland", null);
            if (xamlOverflow != IntPtr.Zero && NativeMethods.IsWindowVisible(xamlOverflow)) return true;

            IntPtr classicOverflow = NativeMethods.FindWindow("NotifyIconOverflowWindow", null);
            if (classicOverflow != IntPtr.Zero && NativeMethods.IsWindowVisible(classicOverflow)) return true;

            return false;
        }

        private static bool IsPopupMenuVisible()
        {
            IntPtr menuWnd = NativeMethods.FindWindow("#32768", null);
            if (menuWnd != IntPtr.Zero && NativeMethods.IsWindowVisible(menuWnd)) return true;

            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                string cls = ReadWindowClass(fg);
                if (cls == "#32768" || cls == "Xaml_WindowedPopupClass")
                {
                    return true;
                }
            }
            return false;
        }

        private static string ReadWindowClass(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            StringBuilder sb = new StringBuilder(128);
            int len = NativeMethods.GetClassName(hwnd, sb, sb.Capacity);
            return len > 0 ? sb.ToString(0, len) : "";
        }

        private static bool TryGetElementClickPoint(IntPtr elem, out int cx, out int cy)
        {
            cx = 0;
            cy = 0;
            try
            {
                GetBoundingRectFn getRect = (GetBoundingRectFn)GetVTableMethod(elem, 43, typeof(GetBoundingRectFn));
                TagRect rc;
                int hr = getRect(elem, out rc);
                if (hr < 0) return false;

                int w = rc.Right - rc.Left;
                int h = rc.Bottom - rc.Top;
                if (w < 8 || h < 8 || w > 180 || h > 180) return false;

                try
                {
                    GetClickablePointFn getPt = (GetClickablePointFn)GetVTableMethod(elem, 84, typeof(GetClickablePointFn));
                    TagPoint pt;
                    int got = 0;
                    int hrPt = getPt(elem, out pt, out got);
                    if (hrPt >= 0 && got != 0 &&
                        pt.X >= rc.Left && pt.X <= rc.Right &&
                        pt.Y >= rc.Top && pt.Y <= rc.Bottom)
                    {
                        cx = pt.X;
                        cy = pt.Y;
                        return true;
                    }
                }
                catch { }

                cx = rc.Left + (w / 2);
                cy = rc.Top + (h / 2);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryOpenOverflowFlyout(IntPtr uia, IntPtr trueCond, IntPtr shellTray)
        {
            if (IsOverflowVisible()) return true;

            if (shellTray != IntPtr.Zero)
            {
                IntPtr rootElem = IntPtr.Zero;
                IntPtr elemArray = IntPtr.Zero;
                try
                {
                    ElementFromHandleFn fromHandle = (ElementFromHandleFn)GetVTableMethod(uia, 6, typeof(ElementFromHandleFn));
                    int hr = fromHandle(uia, shellTray, out rootElem);
                    if (hr >= 0 && rootElem != IntPtr.Zero)
                    {
                        FindAllFn findAll = (FindAllFn)GetVTableMethod(rootElem, 6, typeof(FindAllFn));
                        hr = findAll(rootElem, TreeScopeDescendants, trueCond, out elemArray);
                        if (hr >= 0 && elemArray != IntPtr.Zero)
                        {
                            GetLengthFn getLength = (GetLengthFn)GetVTableMethod(elemArray, 3, typeof(GetLengthFn));
                            int count = 0;
                            if (getLength(elemArray, out count) >= 0 && count > 0)
                            {
                                GetElementFn getElement = (GetElementFn)GetVTableMethod(elemArray, 4, typeof(GetElementFn));
                                for (int i = 0; i < count; i++)
                                {
                                    IntPtr child = IntPtr.Zero;
                                    try
                                    {
                                        if (getElement(elemArray, i, out child) < 0 || child == IntPtr.Zero) continue;

                                        string name = ReadElementBstr(child, 23);
                                        string autoId = ReadElementBstr(child, 29);
                                        string cls = ReadElementBstr(child, 30);
                                        if (!IsOverflowChevronName(name, autoId, cls)) continue;

                                        if (TryInvokePattern(child))
                                        {
                                            for (int w = 0; w < 220; w += 35)
                                            {
                                                if (IsOverflowVisible()) return true;
                                                Thread.Sleep(35);
                                            }
                                        }

                                        int cx, cy;
                                        if (TryGetElementClickPoint(child, out cx, out cy))
                                        {
                                            SendMouseClickAt(cx, cy, false);
                                            for (int w = 0; w < 260; w += 35)
                                            {
                                                if (IsOverflowVisible()) return true;
                                                Thread.Sleep(35);
                                            }
                                        }
                                    }
                                    finally
                                    {
                                        SafeRelease(ref child);
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    SafeRelease(ref elemArray);
                    SafeRelease(ref rootElem);
                }
            }

            if (!IsOverflowVisible())
            {
                NativeMethods.OpenNativeTrayOverflow();
                for (int w = 0; w < 500; w += 50)
                {
                    if (IsOverflowVisible()) return true;
                    Thread.Sleep(50);
                }
            }

            return IsOverflowVisible();
        }

        public static bool TryActivateTrayIcon(string processName, string displayName, string trayTooltip, bool contextMenu)
        {
            List<string> terms = BuildTraySearchTerms(processName, displayName, trayTooltip);
            if (terms.Count == 0)
            {
                LastDiagnostic = "no-terms";
                return false;
            }

            bool activated = false;
            bool timedOut = false;
            Thread worker = new Thread(delegate()
            {
                IntPtr uia = IntPtr.Zero;
                IntPtr trueCond = IntPtr.Zero;
                try
                {
                    WaitForMouseButtonsUp(400);
                    if (timedOut) return;

                    uia = CreateAutomationInstance();
                    if (uia == IntPtr.Zero)
                    {
                        LastDiagnostic = "no-uia";
                        return;
                    }

                    CreateTrueConditionFn createTrue = (CreateTrueConditionFn)GetVTableMethod(uia, 21, typeof(CreateTrueConditionFn));
                    int hr = createTrue(uia, out trueCond);
                    if (hr < 0 || trueCond == IntPtr.Zero)
                    {
                        LastDiagnostic = "no-cond";
                        return;
                    }
                    if (timedOut) return;

                    IntPtr shellTray = NativeMethods.FindWindow("Shell_TrayWnd", null);
                    if (shellTray != IntPtr.Zero && !NativeMethods.IsWindowVisible(shellTray))
                    {
                        NativeMethods.ShowWindow(shellTray, SwShowNoActivate);
                        Thread.Sleep(80);
                    }
                    if (timedOut) return;

                    // Pass 1: pinned icons directly on Shell_TrayWnd
                    if (shellTray != IntPtr.Zero)
                    {
                        if (SearchAndClickTrayElement(uia, trueCond, shellTray, TreeScopeDescendants, terms, contextMenu, "pinned"))
                        {
                            activated = true;
                            return;
                        }
                    }
                    if (timedOut) return;

                    // Pass 2: open Windows 11/10 overflow flyout cleanly and click the target icon
                    if (TryOpenOverflowFlyout(uia, trueCond, shellTray))
                    {
                        for (int elapsed = 0; elapsed < 600 && !timedOut; elapsed += 60)
                        {
                            IntPtr overflowIsland = NativeMethods.FindWindow("TopLevelWindowForOverflowXamlIsland", null);
                            if (overflowIsland != IntPtr.Zero && NativeMethods.IsWindowVisible(overflowIsland))
                            {
                                IntPtr bridgeHwnd = FindChildByClassPrefix(overflowIsland, "Windows.UI.Composition.DesktopWindowContentBridge");
                                if (bridgeHwnd != IntPtr.Zero && !timedOut &&
                                    SearchAndClickTrayElement(uia, trueCond, bridgeHwnd, TreeScopeDescendants, terms, contextMenu, "xaml-bridge"))
                                {
                                    activated = true;
                                    return;
                                }
                                if (!timedOut &&
                                    SearchAndClickTrayElement(uia, trueCond, overflowIsland, TreeScopeDescendants, terms, contextMenu, "xaml-island"))
                                {
                                    activated = true;
                                    return;
                                }
                            }

                            IntPtr classicOverflow = NativeMethods.FindWindow("NotifyIconOverflowWindow", null);
                            if (classicOverflow != IntPtr.Zero && NativeMethods.IsWindowVisible(classicOverflow))
                            {
                                if (!timedOut &&
                                    SearchAndClickTrayElement(uia, trueCond, classicOverflow, TreeScopeDescendants, terms, contextMenu, "classic-overflow"))
                                {
                                    activated = true;
                                    return;
                                }
                            }

                            Thread.Sleep(60);
                        }
                    }

                    LastDiagnostic = timedOut ? "timeout" : "not-found";
                }
                catch (Exception ex)
                {
                    LastDiagnostic = "err:" + ex.GetType().Name;
                    activated = false;
                }
                finally
                {
                    SafeRelease(ref trueCond);
                    SafeRelease(ref uia);
                }
            });

            worker.SetApartmentState(ApartmentState.MTA);
            worker.IsBackground = true;
            worker.Start();
            if (!worker.Join(5000))
            {
                timedOut = true;
                LastDiagnostic = "timeout";
                return false;
            }
            return activated;
        }

        private static IntPtr FindChildByClassPrefix(IntPtr parent, string prefix)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindowsCallback cb = delegate(IntPtr hwnd, IntPtr lp)
            {
                string cls = ReadWindowClass(hwnd);
                if (!string.IsNullOrEmpty(cls) &&
                    cls.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    found = hwnd;
                    return false;
                }
                return true;
            };
            EnumChildWindows(parent, cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return found;
        }

        private static bool SearchAndClickTrayElement(
            IntPtr uia,
            IntPtr trueCond,
            IntPtr rootHwnd,
            int scope,
            IList<string> terms,
            bool contextMenu,
            string stage)
        {
            IntPtr rootElem = IntPtr.Zero;
            IntPtr elemArray = IntPtr.Zero;
            try
            {
                ElementFromHandleFn fromHandle = (ElementFromHandleFn)GetVTableMethod(uia, 6, typeof(ElementFromHandleFn));
                int hr = fromHandle(uia, rootHwnd, out rootElem);
                if (hr < 0 || rootElem == IntPtr.Zero) return false;

                FindAllFn findAll = (FindAllFn)GetVTableMethod(rootElem, 6, typeof(FindAllFn));
                hr = findAll(rootElem, scope, trueCond, out elemArray);
                if (hr < 0 || elemArray == IntPtr.Zero)
                {
                    hr = findAll(rootElem, TreeScopeChildren, trueCond, out elemArray);
                    if (hr < 0 || elemArray == IntPtr.Zero) return false;
                }

                GetLengthFn getLength = (GetLengthFn)GetVTableMethod(elemArray, 3, typeof(GetLengthFn));
                int count = 0;
                hr = getLength(elemArray, out count);
                if (hr < 0 || count <= 0) return false;

                GetElementFn getElement = (GetElementFn)GetVTableMethod(elemArray, 4, typeof(GetElementFn));
                for (int i = 0; i < count; i++)
                {
                    IntPtr child = IntPtr.Zero;
                    try
                    {
                        hr = getElement(elemArray, i, out child);
                        if (hr < 0 || child == IntPtr.Zero) continue;

                        string name = ReadElementBstr(child, 23);
                        string autoId = ReadElementBstr(child, 29);
                        if (!MatchesTrayIconName(name, autoId, terms)) continue;

                        int cx, cy;
                        if (!TryGetElementClickPoint(child, out cx, out cy)) continue;

                        SendMouseClickAt(cx, cy, contextMenu);
                        Thread.Sleep(160);

                        if (contextMenu && !IsPopupMenuVisible())
                        {
                            Thread.Sleep(100);
                            if (!IsPopupMenuVisible())
                            {
                                TryShowContextMenu(child);
                            }
                        }

                        LastDiagnostic = "clicked:" + stage + "@" + cx + "," + cy;
                        return true;
                    }
                    finally
                    {
                        SafeRelease(ref child);
                    }
                }
            }
            catch
            {
                return false;
            }
            finally
            {
                SafeRelease(ref elemArray);
                SafeRelease(ref rootElem);
            }

            return false;
        }

        private static string ReadElementBstr(IntPtr elem, int slotIndex)
        {
            IntPtr bstr = IntPtr.Zero;
            try
            {
                GetBstrFn fn = (GetBstrFn)GetVTableMethod(elem, slotIndex, typeof(GetBstrFn));
                int hr = fn(elem, out bstr);
                if (hr >= 0 && bstr != IntPtr.Zero)
                {
                    return Marshal.PtrToStringBSTR(bstr) ?? "";
                }
            }
            catch { }
            finally
            {
                if (bstr != IntPtr.Zero)
                {
                    Marshal.FreeBSTR(bstr);
                }
            }
            return "";
        }

        private static bool TryShowContextMenu(IntPtr elem)
        {
            IntPtr elem3 = IntPtr.Zero;
            try
            {
                Guid iidElem3 = IidIUIAutomationElement3;
                int hr = Marshal.QueryInterface(elem, ref iidElem3, out elem3);
                if (hr >= 0 && elem3 != IntPtr.Zero)
                {
                    NoArgComFn showMenu = (NoArgComFn)GetVTableMethod(elem3, 91, typeof(NoArgComFn));
                    hr = showMenu(elem3);
                    if (hr >= 0) return true;
                }
            }
            catch { }
            finally
            {
                SafeRelease(ref elem3);
            }
            return false;
        }

        private static bool TryInvokePattern(IntPtr elem)
        {
            IntPtr pat = IntPtr.Zero;
            IntPtr invokePat = IntPtr.Zero;
            try
            {
                GetCurrentPatternFn getPat = (GetCurrentPatternFn)GetVTableMethod(elem, 16, typeof(GetCurrentPatternFn));
                int hr = getPat(elem, UiaInvokePatternId, out pat);
                if (hr < 0 || pat == IntPtr.Zero) return false;

                Guid iidInvoke = IidIUIAutomationInvokePattern;
                hr = Marshal.QueryInterface(pat, ref iidInvoke, out invokePat);
                if (hr < 0 || invokePat == IntPtr.Zero) return false;

                NoArgComFn invoke = (NoArgComFn)GetVTableMethod(invokePat, 3, typeof(NoArgComFn));
                hr = invoke(invokePat);
                return hr >= 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                SafeRelease(ref invokePat);
                SafeRelease(ref pat);
            }
        }
    }
}
