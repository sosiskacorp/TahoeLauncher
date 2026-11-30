using System;
using System.Collections.Generic;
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
        private const int SwHide = 0;
        private const int SwShow = 5;
        private const uint ClsctxInprocServer = 1;

        private static readonly string[] IgnoredTrayElements = new string[]
        {
            "показать скрытые значки",
            "show hidden icons",
            "переполнение",
            "overflow",
            "система",
            "system tray"
        };

        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance(
            ref Guid rclsid,
            IntPtr pUnkOuter,
            uint dwClsContext,
            ref Guid riid,
            out IntPtr ppv);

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
        private delegate int GetLengthFn(IntPtr self, out int length);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetElementFn(IntPtr self, int index, out IntPtr element);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int NoArgComFn(IntPtr self);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate bool EnumWindowsCallback(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsCallback lpEnumFunc, IntPtr lParam);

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

        public static bool TryActivateTrayIcon(string processName, string displayName, string trayTooltip, bool contextMenu)
        {
            List<string> terms = BuildTraySearchTerms(processName, displayName, trayTooltip);
            if (terms.Count == 0) return false;

            bool activated = false;
            Thread worker = new Thread(delegate()
            {
                IntPtr uia = IntPtr.Zero;
                IntPtr trueCond = IntPtr.Zero;
                try
                {
                    uia = CreateAutomationInstance();
                    if (uia == IntPtr.Zero) return;

                    CreateTrueConditionFn createTrue = (CreateTrueConditionFn)GetVTableMethod(uia, 21, typeof(CreateTrueConditionFn));
                    int hr = createTrue(uia, out trueCond);
                    if (hr < 0 || trueCond == IntPtr.Zero) return;

                    // 1. Check visible Shell_TrayWnd icons first (user may have pinned the tray icon)
                    IntPtr shellTray = NativeMethods.FindWindow("Shell_TrayWnd", null);
                    if (shellTray != IntPtr.Zero)
                    {
                        if (SearchAndActivateWindow(uia, trueCond, shellTray, TreeScopeDescendants, terms, contextMenu))
                        {
                            activated = true;
                            return;
                        }
                    }

                    // 2. Check Windows 11 XAML overflow island: briefly show it so Explorer materializes the icon elements
                    IntPtr overflowIsland = NativeMethods.FindWindow("TopLevelWindowForOverflowXamlIsland", null);
                    if (overflowIsland != IntPtr.Zero)
                    {
                        bool wasVisible = NativeMethods.IsWindowVisible(overflowIsland);
                        try
                        {
                            if (!wasVisible)
                            {
                                NativeMethods.ShowWindowAsync(overflowIsland, SwShow);
                                Thread.Sleep(85);
                            }

                            IntPtr bridgeHwnd = FindChildByClassPrefix(overflowIsland, "Windows.UI.Composition.DesktopWindowContentBridge");
                            IntPtr targetRoot = bridgeHwnd != IntPtr.Zero ? bridgeHwnd : overflowIsland;

                            if (SearchAndActivateWindow(uia, trueCond, targetRoot, TreeScopeDescendants, terms, contextMenu))
                            {
                                activated = true;
                            }
                            else if (!wasVisible)
                            {
                                Thread.Sleep(120);
                                if (SearchAndActivateWindow(uia, trueCond, targetRoot, TreeScopeDescendants, terms, contextMenu))
                                {
                                    activated = true;
                                }
                                else if (targetRoot != overflowIsland &&
                                         SearchAndActivateWindow(uia, trueCond, overflowIsland, TreeScopeDescendants, terms, contextMenu))
                                {
                                    activated = true;
                                }
                            }
                        }
                        finally
                        {
                            if (!wasVisible)
                            {
                                NativeMethods.ShowWindowAsync(overflowIsland, SwHide);
                            }
                        }

                        if (activated) return;
                    }

                    // 3. Fallback for classic NotifyIconOverflowWindow
                    IntPtr classicOverflow = NativeMethods.FindWindow("NotifyIconOverflowWindow", null);
                    if (classicOverflow != IntPtr.Zero)
                    {
                        bool wasVisible = NativeMethods.IsWindowVisible(classicOverflow);
                        try
                        {
                            if (!wasVisible)
                            {
                                NativeMethods.ShowWindowAsync(classicOverflow, SwShow);
                                Thread.Sleep(80);
                            }

                            if (SearchAndActivateWindow(uia, trueCond, classicOverflow, TreeScopeDescendants, terms, contextMenu))
                            {
                                activated = true;
                            }
                        }
                        finally
                        {
                            if (!wasVisible)
                            {
                                NativeMethods.ShowWindowAsync(classicOverflow, SwHide);
                            }
                        }
                    }
                }
                catch
                {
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
            worker.Join(3500);
            return activated;
        }

        private static IntPtr FindChildByClassPrefix(IntPtr parent, string prefix)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindowsCallback cb = delegate(IntPtr hwnd, IntPtr lp)
            {
                StringBuilder sb = new StringBuilder(256);
                int len = NativeMethods.GetClassName(hwnd, sb, sb.Capacity);
                string cls = len > 0 ? sb.ToString(0, len) : "";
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

        private static bool SearchAndActivateWindow(
            IntPtr uia,
            IntPtr trueCond,
            IntPtr rootHwnd,
            int scope,
            IList<string> terms,
            bool contextMenu)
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

                        if (ActivateElement(child, contextMenu))
                        {
                            Thread.Sleep(140);
                            return true;
                        }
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

        private static bool ActivateElement(IntPtr elem, bool preferContextMenu)
        {
            if (preferContextMenu)
            {
                if (TryShowContextMenu(elem)) return true;
                return TryInvokePattern(elem);
            }
            else
            {
                if (TryInvokePattern(elem)) return true;
                return TryShowContextMenu(elem);
            }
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
