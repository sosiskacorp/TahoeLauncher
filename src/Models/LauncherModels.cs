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
    public class DockItemConfig
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string IconFile { get; set; }
        public string LaunchCommand { get; set; }
        public string LaunchArgs { get; set; }
        public string[] ProcessNames { get; set; }
        public bool IsSeparator { get; set; }
        public bool IsTrash { get; set; }
        public bool IsAppsLauncher { get; set; }
        public bool IsDesktopFolder { get; set; }
        public bool IsDownloadsFolder { get; set; }
        public bool IsExplorer { get; set; }
        public bool IsWindowSwitcher { get; set; }
    }

    public class CustomAppConfig
    {
        public string Title { get; set; }
        public string Cmd { get; set; }
        public string Args { get; set; }
        public string Category { get; set; }
    }

    public class LauncherConfig
    {
        public bool ShowTopBar { get; set; }
        public bool ShowDock { get; set; }
        public bool ShowDesktopWidgets { get; set; }
        public bool HideWindowsTaskbar { get; set; }
        public bool DockAutoHide { get; set; }
        public bool InterceptWinKey { get; set; }
        public bool IsDarkMode { get; set; }
        public bool EnableStageManager { get; set; }
        public bool StageManagerAutoHide { get; set; }
        public bool StageManagerShowDesktopIcons { get; set; }
        public bool StageManagerGroupSameApp { get; set; }
        public bool StageManagerAutoCenter { get; set; }
        public List<string> Spaces { get; set; }
        public int CurrentSpaceIndex { get; set; }
        public List<string> SpaceWallpapers { get; set; }
        public Dictionary<string, int> AppSpaceAssignments { get; set; }
        public bool MissionControlGroupByApp { get; set; }
        public bool EnableHotCorners { get; set; }
        public string HotCornerTopLeft { get; set; }
        public string HotCornerTopRight { get; set; }
        public string HotCornerBottomLeft { get; set; }
        public string HotCornerBottomRight { get; set; }
        public double DockIconSize { get; set; }
        public double DockZoomRange { get; set; }
        public string QuickNoteText { get; set; }
        public List<string> FavoriteApps { get; set; }
        public List<string> HiddenApps { get; set; }
        public List<CustomAppConfig> CustomApps { get; set; }
        public List<DockItemConfig> PinnedDockItems { get; set; }
        public bool EnableDesktopStacks { get; set; }
        public string DesktopStackGroupBy { get; set; }
        public string DesktopSortMode { get; set; }
        public bool DesktopSortRightToLeft { get; set; }
        public bool DesktopAutoSort { get; set; }
        public bool EnableQuickLookSpace { get; set; }
        public bool EnableClipboardHistory { get; set; }
        public bool NightShiftEnabled { get; set; }
        public double NightShiftWarmth { get; set; }
        public bool FocusModeEnabled { get; set; }
        public bool ShowSecondaryTopBars { get; set; }
        public bool DockFollowsCursorMonitor { get; set; }
        public bool EnableGlobalAppMenu { get; set; }
        public bool EnableNotificationBanners { get; set; }
        public bool UseCompactKeySymbols { get; set; }
        public bool ShowTopBarMemory { get; set; }
        public bool ShowTopBarSpacePill { get; set; }
        public bool TransparentDesktopTopBar { get; set; }
        public bool CompactTopRightOsd { get; set; }
        public bool WidgetMonochromeWhenInactive { get; set; }
        public bool NormalizeWin32DockIcons { get; set; }
        public Dictionary<string, HotkeyBinding> Hotkeys { get; set; }

        public LauncherConfig()
        {
            ShowTopBar = true;
            ShowDock = true;
            ShowDesktopWidgets = true;
            HideWindowsTaskbar = true;
            DockAutoHide = true;
            InterceptWinKey = true;
            IsDarkMode = true;
            EnableStageManager = false;
            StageManagerAutoHide = false;
            StageManagerShowDesktopIcons = false;
            StageManagerGroupSameApp = true;
            StageManagerAutoCenter = false;
            Spaces = new List<string> { "Рабочий стол 1", "Рабочий стол 2" };
            CurrentSpaceIndex = 0;
            SpaceWallpapers = new List<string>();
            AppSpaceAssignments = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            MissionControlGroupByApp = false;
            EnableHotCorners = true;
            HotCornerTopLeft = "Mission Control";
            HotCornerTopRight = "Пункт управления";
            HotCornerBottomLeft = "Приложения";
            HotCornerBottomRight = "Рабочий стол";
            DockIconSize = 50.0;
            DockZoomRange = 26.0;
            QuickNoteText = "• Win — Все приложения\r\n• Alt+Пробел — Командный поиск\r\n• ПКМ по иконкам — Настройка Dock";
            FavoriteApps = new List<string>();
            HiddenApps = new List<string>();
            CustomApps = new List<CustomAppConfig>();
            PinnedDockItems = new List<DockItemConfig>();
            EnableDesktopStacks = false;
            DesktopStackGroupBy = "Kind";
            DesktopSortMode = "Kind";
            DesktopSortRightToLeft = true;
            DesktopAutoSort = false;
            EnableQuickLookSpace = true;
            EnableClipboardHistory = true;
            NightShiftEnabled = false;
            NightShiftWarmth = 0.45;
            FocusModeEnabled = false;
            ShowSecondaryTopBars = true;
            DockFollowsCursorMonitor = true;
            EnableGlobalAppMenu = true;
            EnableNotificationBanners = true;
            UseCompactKeySymbols = true;
            ShowTopBarMemory = false;
            ShowTopBarSpacePill = false;
            TransparentDesktopTopBar = true;
            CompactTopRightOsd = true;
            WidgetMonochromeWhenInactive = true;
            NormalizeWin32DockIcons = true;
            Hotkeys = CreateDefaultHotkeys();
        }

        public static Dictionary<string, HotkeyBinding> CreateDefaultHotkeys()
        {
            Dictionary<string, HotkeyBinding> map = new Dictionary<string, HotkeyBinding>(StringComparer.OrdinalIgnoreCase);
            map["Spotlight"]        = new HotkeyBinding(0x20 /* Space */, false, true,  false, false, true);  // Alt+Space
            map["MissionControl"]   = new HotkeyBinding(0x72 /* F3 */,    false, false, false, false, true);  // F3
            map["AppExpose"]        = new HotkeyBinding(0x28 /* Down */,  true,  true,  false, false, true);  // Ctrl+Alt+Down
            map["LauncherSettings"] = new HotkeyBinding(0x41 /* A */,     false, false, true,  true,  true);  // Win+Shift+A
            map["ClipboardHistory"] = new HotkeyBinding(0x56 /* V */,     true,  true,  false, false, true);  // Ctrl+Alt+V
            map["DesktopStacks"]    = new HotkeyBinding(0x53 /* S */,     true,  true,  false, false, true);  // Ctrl+Alt+S
            map["SortDesktop"]      = new HotkeyBinding(0x4F /* O */,     true,  true,  false, false, true);  // Ctrl+Alt+O
            map["BackgroundTasks"]  = new HotkeyBinding(0x42 /* B */,     false, false, false, true,  true);  // Win+B
            map["DockAutoHide"]     = new HotkeyBinding(0x44 /* D */,     false, true,  false, true,  true);  // Win+Alt+D
            map["ControlCenter"]    = new HotkeyBinding(0x43 /* C */,     true,  true,  false, false, false); // disabled by default
            map["FocusMode"]        = new HotkeyBinding(0x46 /* F */,     true,  true,  false, false, false); // disabled by default
            return map;
        }
    }

    public class HotkeyBinding
    {
        public int VkCode { get; set; }
        public bool Ctrl { get; set; }
        public bool Alt { get; set; }
        public bool Shift { get; set; }
        public bool Win { get; set; }
        public bool Enabled { get; set; }

        public HotkeyBinding()
        {
            Enabled = true;
        }

        public HotkeyBinding(int vkCode, bool ctrl, bool alt, bool shift, bool win, bool enabled)
        {
            VkCode = vkCode;
            Ctrl = ctrl;
            Alt = alt;
            Shift = shift;
            Win = win;
            Enabled = enabled;
        }

        public string ToDisplayString()
        {
            if (!Enabled || VkCode <= 0) return "Выкл";
            List<string> parts = new List<string>();
            if (Win) parts.Add("Win");
            if (Ctrl) parts.Add("Ctrl");
            if (Alt) parts.Add("Alt");
            if (Shift) parts.Add("Shift");
            parts.Add(FormatVkName(VkCode));
            return string.Join(" + ", parts.ToArray());
        }

        public static string FormatVkName(int vk)
        {
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F).ToString();
            if (vk == 0x20) return "Пробел";
            if (vk == 0x25) return "\u2190";
            if (vk == 0x26) return "\u2191";
            if (vk == 0x27) return "\u2192";
            if (vk == 0x28) return "\u2193";
            if (vk == 0xC0) return "~";
            if (vk == 0x09) return "Tab";
            if (vk == 0x0D) return "Enter";
            return "0x" + vk.ToString("X2");
        }
    }

    public class DockAppItem
    {
        public string Id;
        public string Name;
        public string IconFile;
        public string LaunchCommand;
        public string LaunchArgs;
        public string[] ProcessNames;
        public bool IsPinned;
        public bool IsSeparator;
        public bool IsTrash;
        public bool IsAppsLauncher;
        public bool IsDesktopFolder;
        public bool IsDownloadsFolder;
        public bool IsExplorer;
        public bool IsWindowSwitcher;
        public bool IsDynamic;
        public ImageSource CustomImageSource;

        public IntPtr ActiveHwnd;
        public bool IsRunning;

        // UI & physics state
        public Border RootContainer;
        public Grid IconWrapper;
        public Image IconImage;
        public ScaleTransform IconScaleTransform;
        public TranslateTransform IconTranslateTransform;
        public Border RunningDot;
        public double CurrentSize = 50.0;
        public double TargetSize = 50.0;
        public double CurrentLift = 0.0;
        public double TargetLift = 0.0;
        public double BounceStartTime = -100.0;
    }

    public class AppCatalogEntry
    {
        public string Title;
        public string Cmd;
        public string Args;
        public string VerifyPath;
        public string Category;
        public ImageSource IconSource;
    }

    public class OpenWindowEntry
    {
        public IntPtr Hwnd;
        public uint Pid;
        public string ProcessName;
        public string AppTitle;
        public string WindowTitle;
        public bool IsMinimized;
        public ImageSource Icon;
    }

    // =========================================================================
    // CORE SHELL & LAUNCHER CONTROLLER
    // =========================================================================

    public class StageGroup
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string ProcessName { get; set; }
        public List<OpenWindowEntry> Windows { get; set; }
        public ImageSource Icon { get; set; }

        public StageGroup()
        {
            Windows = new List<OpenWindowEntry>();
        }

        public bool HasHwnd(IntPtr hwnd)
        {
            if (Windows == null) return false;
            for (int i = 0; i < Windows.Count; i++)
            {
                if (Windows[i].Hwnd == hwnd) return true;
            }
            return false;
        }
    }
}