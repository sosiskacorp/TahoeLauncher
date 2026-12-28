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
    public partial class ShellController
    {
        public static ShellController Instance;
        public string BaseDir;
        public string IconsDir;
        public string WallpapersDir;
        public string ConfigPath;

        public LauncherConfig Config;

        public TopBarWindow TopBar;
        public DockWindow Dock;
        public DesktopWidgetsWindow DesktopWidgets;
        public SpotlightWindow Spotlight;
        public LaunchpadWindow Launchpad;
        public WindowSwitcherWindow WindowSwitcher;
        public LauncherSettingsWindow SettingsHub;
        public ControlCenterWindow ControlCenter;
        public CalendarWidgetWindow CalendarPopup;
        public NetworkMenuWindow NetworkMenu;
        public SoundMenuWindow SoundMenu;
        public NowPlayingPopoverWindow NowPlayingPopover;
        public AboutSystemWindow AboutWindow;
        public Window ScreenDimOverlay;
        public StageManagerWindow StageManager;
        public AppSwitcherWindow AppSwitcher;
        public SplitViewDividerWindow SplitViewDivider;
        public SplitViewPickerWindow SplitViewPicker;
        public BackgroundTasksWindow BackgroundTasks;
        public OsdHudWindow OsdHud;
        public DesktopStacksWindow DesktopStacks;
        public QuickLookWindow QuickLook;
        public volatile IntPtr QuickLookHwnd = IntPtr.Zero;
        public ClipboardHistoryWindow ClipboardHistory;
        public DockFolderPopup DockFolderPopup;
        public Window NightShiftOverlay;
        public NotificationBannerWindow NotificationBanner;
        public readonly List<SecondaryTopBarWindow> SecondaryTopBars = new List<SecondaryTopBarWindow>();
        public List<StageGroup> CurrentStageGroups = new List<StageGroup>();
        public StageGroup ActiveStageGroup = null;
        public List<List<IntPtr>> MergedStageWindows = new List<List<IntPtr>>();
        public bool IsStageDesktopRevealed = false;
        public readonly Dictionary<IntPtr, int> WindowSpaceMap = new Dictionary<IntPtr, int>();
        private sealed class HiddenSpaceWindow
        {
            public uint Pid;
            public bool Iconic;
        }
        private readonly Dictionary<IntPtr, HiddenSpaceWindow> _hiddenBySpaceManager = new Dictionary<IntPtr, HiddenSpaceWindow>();
        private readonly Dictionary<uint, bool> _gameProcessCache = new Dictionary<uint, bool>();
        private bool _spaceSwitchInProgress;
        private volatile bool _fullscreenUiHidden;
        private bool _desktopIconsHiddenByStacks = false;
        private static readonly Dictionary<IntPtr, uint> _hostedAppPidCache = new Dictionary<IntPtr, uint>();
        private IntPtr _activeFullscreenHwnd = IntPtr.Zero;
        private IntPtr _expandedFullscreenHwnd = IntPtr.Zero;
        private int _expandFullscreenAttempts = 0;
        /// <summary>
        /// False until the first ApplyModuleVisibility has run. Timers and the initial poll tick
        /// can fire while the shell windows are still being constructed; acting on fullscreen
        /// state at that point used to mark the UI as hidden before it was ever shown.
        /// </summary>
        private bool _shellReady;
        private DispatcherTimer _shellWatchdog;
        private readonly HashSet<IntPtr> _stageMinimizedWindows = new HashSet<IntPtr>();
        private readonly HashSet<IntPtr> _revealedStageWindows = new HashSet<IntPtr>();
        private readonly List<IntPtr> _showDesktopWindows = new List<IntPtr>();
        private readonly Dictionary<IntPtr, NativeMethods.RECT> _stageOriginalBounds = new Dictionary<IntPtr, NativeMethods.RECT>();
        private readonly object _configLock = new object();
        private readonly object _iconLock = new object();
        private int _catalogRefreshing = 0;
        private bool _autoSortInProgress = false;
        private DateTime _lastAutoSortUtc = DateTime.MinValue;
        private DispatcherTimer _nightShiftSaveTimer;
        private string _lastDockPopupId = "";
        private static readonly Brush _nightShiftTintBrush = LiquidGlassTheme.CreateFrozenBrush(Color.FromRgb(255, 206, 148));

        public ImageSource DefaultAppIcon
        {
            get { return GetIcon("finder.png"); }
        }

        /// <summary>Cached once: Process.GetCurrentProcess() leaks a handle on every call.</summary>
        public uint SelfPid { get; private set; }

        public IntPtr LastExternalForegroundHwnd = IntPtr.Zero;
        public string ActiveAppName = "Рабочий стол";
        public double SimulatedBrightness = 100.0;

        private Dictionary<string, BitmapImage> _iconCache = new Dictionary<string, BitmapImage>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, ImageSource> _exeIconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Pids of apps in most-recently-used order; drives the Alt+Tab ordering.</summary>
        private readonly List<uint> _appRecency = new List<uint>();

        /// <summary>
        /// Last window the user actually worked in, per app. Alt+Tab must activate that window
        /// and not whichever window of the process happens to come first in z-order.
        /// </summary>
        private readonly Dictionary<uint, IntPtr> _lastWindowByPid = new Dictionary<uint, IntPtr>();

        // Foreground tracking: a WinEvent hook with a short settle delay. The old 1 s poll
        // could record a background app that briefly grabbed the foreground (media apps do
        // this on track change), after which Alt+Tab kept proposing that app instead of the
        // one the user was actually working in.
        private NativeMethods.WinEventDelegate _fgHookProc;
        private IntPtr _fgHook = IntPtr.Zero;
        private DispatcherTimer _fgSettleTimer;
        private IntPtr _fgCandidate = IntPtr.Zero;

        // Chrome reveal inside a fullscreen app (macOS shows the menu bar / Dock when the
        // pointer rests against the top or bottom edge).
        private DispatcherTimer _fullscreenPollTimer;
        private DispatcherTimer _fsEdgeTimer;
        private bool _fsBarRevealed;
        private bool _fsDockRevealed;
        private bool _fsBarArmed;
        private bool _fsDockArmed;
        private int _fsBarEdgeDwell;
        private int _fsDockEdgeDwell;

        public List<DockAppItem> DockItems = new List<DockAppItem>();
        public List<AppCatalogEntry> InstalledApps = new List<AppCatalogEntry>();
        private string _lastCatalogFingerprint = "";
        private List<FileSystemWatcher> _catalogWatchers = new List<FileSystemWatcher>();
        private DispatcherTimer _catalogDebounceTimer;
        private DispatcherTimer _catalogVerifyTimer;

        public bool IsDarkMode
        {
            get { return Config != null ? Config.IsDarkMode : true; }
            set { if (Config != null) Config.IsDarkMode = value; }
        }

        public bool DockAutoHide
        {
            get { return Config != null ? Config.DockAutoHide : true; }
            set { if (Config != null) Config.DockAutoHide = value; }
        }

        /// <summary>Option+Cmd+D on macOS: flip Dock auto-hide and remember the choice.</summary>
        public void ToggleDockAutoHide()
        {
            DockAutoHide = !DockAutoHide;
            SaveConfig();
            if (Dock != null) Dock.SyncAutoHideState();
            if (ControlCenter != null && ControlCenter.IsVisible) ControlCenter.RefreshState();
            ShowOsd("dock", DockAutoHide ? "Автоскрытие Dock Вкл" : "Автоскрытие Dock Выкл", -1.0);
        }

        public void ToggleDesktopWidgets()
        {
            if (Config == null) return;
            Config.ShowDesktopWidgets = !Config.ShowDesktopWidgets;
            SaveConfig();
            ApplyModuleVisibility();
            if (ControlCenter != null && ControlCenter.IsVisible) ControlCenter.RefreshState();
        }

        public ShellController()
        {
            Instance = this;
            using (Process self = Process.GetCurrentProcess())
            {
                SelfPid = (uint)self.Id;
            }
            ResolveDirectories();
            LoadConfig();
            RefreshInstalledApps();
            if (Config.PinnedDockItems == null || Config.PinnedDockItems.Count == 0)
            {
                PopulateDefaultDockConfig();
                SaveConfig();
            }
            RebuildDockItemsFromConfig();
            SetupCatalogWatchers();
        }

        private void ResolveDirectories()
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            if (!string.IsNullOrEmpty(exeDir))
                exeDir = exeDir.TrimEnd('\\', '/');

            if (!string.IsNullOrEmpty(exeDir) && Directory.Exists(IOPath.Combine(exeDir, "icons_png")))
            {
                BaseDir = exeDir;
            }
            else if (!string.IsNullOrEmpty(exeDir) && Directory.Exists(IOPath.Combine(exeDir, "..\\icons_png")))
            {
                BaseDir = IOPath.GetFullPath(IOPath.Combine(exeDir, ".."));
            }
            else
            {
                BaseDir = exeDir;
            }

            IconsDir = Directory.Exists(IOPath.Combine(BaseDir, "icons_png")) ? IOPath.Combine(BaseDir, "icons_png") : IOPath.Combine(BaseDir, "icons");
            WallpapersDir = IOPath.Combine(BaseDir, "wallpapers");
            ConfigPath = IOPath.Combine(BaseDir, "config.json");
        }

        public void LoadConfig()
        {
            lock (_configLock)
            {
                string backupPath = ConfigPath + ".bak";
                string[] candidates = new string[] { ConfigPath, backupPath };
                for (int ci = 0; ci < candidates.Length; ci++)
                {
                    string candidate = candidates[ci];
                    try
                    {
                        if (!File.Exists(candidate)) continue;
                        FileInfo fi = new FileInfo(candidate);
                        if (fi.Length == 0) continue;

                        string json = File.ReadAllText(candidate, Encoding.UTF8);
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        LauncherConfig loaded = ser.Deserialize<LauncherConfig>(json);
                        if (loaded != null)
                        {
                            if (loaded.Spaces == null || loaded.Spaces.Count == 0)
                                loaded.Spaces = new List<string> { "Рабочий стол 1", "Рабочий стол 2" };
                            if (loaded.SpaceWallpapers == null)
                                loaded.SpaceWallpapers = new List<string>();
                            if (loaded.AppSpaceAssignments == null)
                                loaded.AppSpaceAssignments = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                            else
                                loaded.AppSpaceAssignments = new Dictionary<string, int>(loaded.AppSpaceAssignments, StringComparer.OrdinalIgnoreCase);

                            if (loaded.HotCornerTopLeft == null) loaded.HotCornerTopLeft = "Mission Control";
                            if (loaded.HotCornerTopRight == null) loaded.HotCornerTopRight = "Пункт управления";
                            if (loaded.HotCornerBottomLeft == null) loaded.HotCornerBottomLeft = "Приложения";
                            if (loaded.HotCornerBottomRight == null) loaded.HotCornerBottomRight = "Рабочий стол";

                            if (loaded.FavoriteApps == null) loaded.FavoriteApps = new List<string>();
                            if (loaded.HiddenApps == null) loaded.HiddenApps = new List<string>();
                            if (loaded.CustomApps == null) loaded.CustomApps = new List<CustomAppConfig>();
                            if (loaded.PinnedDockItems == null) loaded.PinnedDockItems = new List<DockItemConfig>();
                            if (loaded.DockIconSize < 36.0 || loaded.DockIconSize > 72.0) loaded.DockIconSize = 50.0;
                            if (loaded.DockZoomRange < 0.0 || loaded.DockZoomRange > 40.0) loaded.DockZoomRange = 26.0;
                            if (string.IsNullOrEmpty(loaded.DesktopStackGroupBy)) loaded.DesktopStackGroupBy = "Kind";
                            else loaded.DesktopStackGroupBy = string.Equals(loaded.DesktopStackGroupBy, "Date", StringComparison.OrdinalIgnoreCase) ? "Date" : "Kind";
                            if (string.IsNullOrEmpty(loaded.DesktopSortMode)) loaded.DesktopSortMode = "Kind";
                            else loaded.DesktopSortMode = NormalizeDesktopSortMode(loaded.DesktopSortMode);

                            if (json.IndexOf("\"DesktopSortRightToLeft\"", StringComparison.Ordinal) < 0)
                                loaded.DesktopSortRightToLeft = true;
                            if (json.IndexOf("\"EnableQuickLookSpace\"", StringComparison.Ordinal) < 0)
                                loaded.EnableQuickLookSpace = true;
                            if (json.IndexOf("\"EnableClipboardHistory\"", StringComparison.Ordinal) < 0)
                                loaded.EnableClipboardHistory = true;
                            if (json.IndexOf("\"ShowSecondaryTopBars\"", StringComparison.Ordinal) < 0)
                                loaded.ShowSecondaryTopBars = true;
                            if (json.IndexOf("\"DockFollowsCursorMonitor\"", StringComparison.Ordinal) < 0)
                                loaded.DockFollowsCursorMonitor = true;
                            if (json.IndexOf("\"EnableGlobalAppMenu\"", StringComparison.Ordinal) < 0)
                                loaded.EnableGlobalAppMenu = true;
                            if (json.IndexOf("\"EnableNotificationBanners\"", StringComparison.Ordinal) < 0)
                                loaded.EnableNotificationBanners = true;

                            Dictionary<string, HotkeyBinding> defaultHotkeys = LauncherConfig.CreateDefaultHotkeys();
                            if (loaded.Hotkeys == null)
                            {
                                loaded.Hotkeys = defaultHotkeys;
                            }
                            else
                            {
                                Dictionary<string, HotkeyBinding> norm = new Dictionary<string, HotkeyBinding>(StringComparer.OrdinalIgnoreCase);
                                foreach (KeyValuePair<string, HotkeyBinding> kvp in loaded.Hotkeys)
                                {
                                    if (!string.IsNullOrEmpty(kvp.Key) && kvp.Value != null)
                                        norm[kvp.Key] = kvp.Value;
                                }
                                foreach (KeyValuePair<string, HotkeyBinding> def in defaultHotkeys)
                                {
                                    if (!norm.ContainsKey(def.Key)) norm[def.Key] = def.Value;
                                }
                                loaded.Hotkeys = norm;
                            }

                            if (json.IndexOf("\"NightShiftWarmth\"", StringComparison.Ordinal) < 0 ||
                                double.IsNaN(loaded.NightShiftWarmth) ||
                                double.IsInfinity(loaded.NightShiftWarmth))
                            {
                                loaded.NightShiftWarmth = 0.45;
                            }
                            else
                            {
                                if (loaded.NightShiftWarmth < 0.1) loaded.NightShiftWarmth = 0.1;
                                if (loaded.NightShiftWarmth > 1.0) loaded.NightShiftWarmth = 1.0;
                            }

                            if (loaded.PinnedDockItems.Count > 0)
                            {
                                bool hasDownloads = false;
                                int desktopIdx = -1;
                                int trashIdx = -1;
                                for (int i = 0; i < loaded.PinnedDockItems.Count; i++)
                                {
                                    DockItemConfig item = loaded.PinnedDockItems[i];
                                    if (item == null) continue;
                                    if (item.IsDownloadsFolder || string.Equals(item.Id, "downloads", StringComparison.OrdinalIgnoreCase))
                                    {
                                        item.IsDownloadsFolder = true;
                                        hasDownloads = true;
                                        break;
                                    }
                                    if (item.IsDesktopFolder && desktopIdx < 0) desktopIdx = i;
                                    if (item.IsTrash && trashIdx < 0) trashIdx = i;
                                }
                                if (!hasDownloads)
                                {
                                    int insertIdx = loaded.PinnedDockItems.Count;
                                    if (desktopIdx >= 0) insertIdx = desktopIdx + 1;
                                    else if (trashIdx >= 0) insertIdx = trashIdx;
                                    loaded.PinnedDockItems.Insert(insertIdx, CreateDefaultDownloadsDockItem());
                                }
                            }

                            Config = loaded;
                            return;
                        }
                    }
                    catch { }
                }

                Config = new LauncherConfig();
            }
        }

        public void SaveConfig()
        {
            lock (_configLock)
            {
                string tmp = ConfigPath + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                string backup = ConfigPath + ".bak";
                try
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    string json = FormatJson(ser.Serialize(Config));
                    byte[] bytes = new UTF8Encoding(false).GetBytes(json);
                    using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                    {
                        fs.Write(bytes, 0, bytes.Length);
                        fs.Flush(true);
                    }
                    if (File.Exists(ConfigPath))
                    {
                        File.Replace(tmp, ConfigPath, backup, true);
                    }
                    else
                    {
                        File.Move(tmp, ConfigPath);
                    }
                }
                catch
                {
                    try
                    {
                        if (File.Exists(tmp)) File.Copy(tmp, ConfigPath, true);
                    }
                    catch { }
                }
                finally
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                }
            }
        }

        private static string FormatJson(string input)
        {
            if (string.IsNullOrEmpty(input)) return "{}";
            StringBuilder sb = new StringBuilder();
            int indent = 0;
            bool inQuotes = false;
            bool escaped = false;
            for (int i = 0; i < input.Length; i++)
            {
                char ch = input[i];
                if (inQuotes)
                {
                    sb.Append(ch);
                    if (escaped)
                    {
                        escaped = false;
                    }
                    else if (ch == '\\')
                    {
                        escaped = true;
                    }
                    else if (ch == '"')
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    if (ch == '"')
                    {
                        inQuotes = true;
                        sb.Append(ch);
                    }
                    else if (ch == '{' || ch == '[')
                    {
                        sb.Append(ch);
                        if (i + 1 < input.Length && ((ch == '{' && input[i + 1] == '}') || (ch == '[' && input[i + 1] == ']')))
                        {
                            sb.Append(input[i + 1]);
                            i++;
                        }
                        else
                        {
                            sb.Append("\r\n");
                            indent++;
                            sb.Append(new string(' ', indent * 2));
                        }
                    }
                    else if (ch == '}' || ch == ']')
                    {
                        sb.Append("\r\n");
                        indent = Math.Max(0, indent - 1);
                        sb.Append(new string(' ', indent * 2));
                        sb.Append(ch);
                    }
                    else if (ch == ',')
                    {
                        sb.Append(ch);
                        sb.Append("\r\n");
                        sb.Append(new string(' ', indent * 2));
                    }
                    else if (ch == ':')
                    {
                        sb.Append(": ");
                    }
                    else if (!char.IsWhiteSpace(ch))
                    {
                        sb.Append(ch);
                    }
                }
            }
            return sb.ToString();
        }

        private void PopulateDefaultDockConfig()
        {
            Config.PinnedDockItems.Clear();

            Config.PinnedDockItems.Add(new DockItemConfig
            {
                Id = "explorer",
                Name = "Проводник",
                IconFile = "finder.png",
                LaunchCommand = "explorer.exe",
                LaunchArgs = "",
                ProcessNames = new string[] { "explorer" },
                IsExplorer = true
            });

            Config.PinnedDockItems.Add(new DockItemConfig
            {
                Id = "apps",
                Name = "Приложения",
                IconFile = "launchpad.png",
                LaunchCommand = "@launchpad",
                LaunchArgs = "",
                ProcessNames = new string[0],
                IsAppsLauncher = true
            });

            Config.PinnedDockItems.Add(new DockItemConfig
            {
                Id = "windows_overview",
                Name = "Обзор окон",
                IconFile = "mission-control.png",
                LaunchCommand = "@windows",
                LaunchArgs = "",
                ProcessNames = new string[0],
                IsWindowSwitcher = true
            });

            string chromePath = ResolveCandidatePath(
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\Application\chrome.exe"),
                "chrome.exe");
            if (!string.IsNullOrEmpty(chromePath))
            {
                Config.PinnedDockItems.Add(new DockItemConfig
                {
                    Id = "chrome",
                    Name = "Google Chrome",
                    IconFile = "chrome.png",
                    LaunchCommand = chromePath,
                    LaunchArgs = "--profile-directory=\"Profile 1\"",
                    ProcessNames = new string[] { "chrome" }
                });
            }

            string agyPath = ResolveCandidatePath(
                IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\antigravity\Antigravity.exe"),
                "Antigravity.exe");
            if (!string.IsNullOrEmpty(agyPath) && File.Exists(agyPath))
            {
                Config.PinnedDockItems.Add(new DockItemConfig
                {
                    Id = "antigravity",
                    Name = "Antigravity",
                    IconFile = "antigravity.png",
                    LaunchCommand = agyPath,
                    LaunchArgs = "",
                    ProcessNames = new string[] { "Antigravity" }
                });
            }

            string openCodePath = ResolveCandidatePath(
                IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\ai.opencode.desktop\OpenCode.exe"),
                @"C:\Program Files\OpenCode\OpenCode.exe",
                "OpenCode.exe");
            if (!string.IsNullOrEmpty(openCodePath) && File.Exists(openCodePath))
            {
                Config.PinnedDockItems.Add(new DockItemConfig
                {
                    Id = "opencode",
                    Name = "OpenCode",
                    IconFile = "opencode.png",
                    LaunchCommand = openCodePath,
                    LaunchArgs = "",
                    ProcessNames = new string[] { "OpenCode", "opencode-cli" }
                });
            }

            string imePath = ResolveCandidatePath(
                IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"iMe\iMe.exe"),
                IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Telegram Desktop\Telegram.exe"),
                "iMe.exe");
            if (!string.IsNullOrEmpty(imePath) && File.Exists(imePath))
            {
                Config.PinnedDockItems.Add(new DockItemConfig
                {
                    Id = "ime",
                    Name = IOPath.GetFileNameWithoutExtension(imePath),
                    IconFile = "telegram.png",
                    LaunchCommand = imePath,
                    LaunchArgs = "",
                    ProcessNames = new string[] { "iMe", "Telegram" }
                });
            }

            string musicPath = ResolveCandidatePath(
                IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\YandexMusic\Яндекс Музыка.exe"),
                "Яндекс Музыка.exe");
            if (!string.IsNullOrEmpty(musicPath) && File.Exists(musicPath))
            {
                Config.PinnedDockItems.Add(new DockItemConfig
                {
                    Id = "music",
                    Name = "Яндекс Музыка",
                    IconFile = "music.png",
                    LaunchCommand = musicPath,
                    LaunchArgs = "",
                    ProcessNames = new string[] { "Яндекс Музыка" }
                });
            }

            string steamPath = ResolveCandidatePath(
                @"C:\Program Files (x86)\Steam\steam.exe",
                @"C:\Program Files\Steam\steam.exe",
                "steam.exe");
            if (!string.IsNullOrEmpty(steamPath) && File.Exists(steamPath))
            {
                Config.PinnedDockItems.Add(new DockItemConfig
                {
                    Id = "steam",
                    Name = "Steam",
                    IconFile = "steam.png",
                    LaunchCommand = steamPath,
                    LaunchArgs = "",
                    ProcessNames = new string[] { "steamwebhelper", "steam" }
                });
            }

            Config.PinnedDockItems.Add(new DockItemConfig
            {
                Id = "terminal",
                Name = "Терминал",
                IconFile = "terminal.png",
                LaunchCommand = "wt.exe",
                LaunchArgs = "",
                ProcessNames = new string[] { "WindowsTerminal", "powershell", "cmd" }
            });

            Config.PinnedDockItems.Add(new DockItemConfig
            {
                Id = "settings",
                Name = "Параметры",
                IconFile = "settings.png",
                LaunchCommand = "explorer.exe",
                LaunchArgs = "ms-settings:",
                ProcessNames = new string[] { "SystemSettings" }
            });

            Config.PinnedDockItems.Add(new DockItemConfig
            {
                Id = "sep1",
                IsSeparator = true
            });

            Config.PinnedDockItems.Add(new DockItemConfig
            {
                Id = "desktop",
                Name = "Папка Рабочий стол",
                IconFile = "desktop.png",
                LaunchCommand = "explorer.exe",
                LaunchArgs = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                ProcessNames = new string[0],
                IsDesktopFolder = true
            });

            Config.PinnedDockItems.Add(CreateDefaultDownloadsDockItem());

            Config.PinnedDockItems.Add(new DockItemConfig
            {
                Id = "trash",
                Name = "Корзина",
                IconFile = "trash.png",
                LaunchCommand = "explorer.exe",
                LaunchArgs = "shell:RecycleBinFolder",
                ProcessNames = new string[0],
                IsTrash = true
            });

            if (Config.FavoriteApps.Count == 0)
            {
                Config.FavoriteApps.Add("Проводник");
                Config.FavoriteApps.Add("Google Chrome");
                Config.FavoriteApps.Add("Antigravity");
                Config.FavoriteApps.Add("OpenCode");
                Config.FavoriteApps.Add("Терминал");
                Config.FavoriteApps.Add("Параметры");
            }
        }

        /// <summary>Creates the default built-in Downloads Dock stack item.</summary>
        private static DockItemConfig CreateDefaultDownloadsDockItem()
        {
            return new DockItemConfig
            {
                Id = "downloads",
                Name = "Загрузки",
                IconFile = "finder.png",
                LaunchCommand = "explorer.exe",
                LaunchArgs = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                ProcessNames = new string[0],
                IsDownloadsFolder = true
            };
        }

        private string ResolveCandidatePath(params string[] candidates)
        {
            List<AppCatalogEntry> apps = InstalledApps;
            for (int i = 0; i < candidates.Length; i++)
            {
                string c = candidates[i];
                if (string.IsNullOrEmpty(c)) continue;
                if (c.IndexOf('\\') >= 0 && File.Exists(c)) return c;
                if (apps != null)
                {
                    for (int j = 0; j < apps.Count; j++)
                    {
                        if (string.Equals(IOPath.GetFileName(apps[j].Cmd), c, StringComparison.OrdinalIgnoreCase))
                            return apps[j].Cmd;
                    }
                }
            }
            return "";
        }

        public bool IsFavoriteApp(string title)
        {
            for (int i = 0; i < Config.FavoriteApps.Count; i++)
            {
                if (string.Equals(Config.FavoriteApps[i], title, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public void ToggleFavoriteApp(string title)
        {
            for (int i = Config.FavoriteApps.Count - 1; i >= 0; i--)
            {
                if (string.Equals(Config.FavoriteApps[i], title, StringComparison.OrdinalIgnoreCase))
                {
                    Config.FavoriteApps.RemoveAt(i);
                    SaveConfig();
                    if (DesktopWidgets != null) DesktopWidgets.RefreshFavorites();
                    return;
                }
            }
            Config.FavoriteApps.Add(title);
            SaveConfig();
            if (DesktopWidgets != null) DesktopWidgets.RefreshFavorites();
        }

        public void HideAppFromCatalog(string title)
        {
            if (string.IsNullOrEmpty(title)) return;
            for (int i = 0; i < Config.HiddenApps.Count; i++)
            {
                if (string.Equals(Config.HiddenApps[i], title, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            Config.HiddenApps.Add(title);
            SaveConfig();
            RefreshInstalledApps();
            if (Launchpad != null && Launchpad.IsVisible) Launchpad.OnCatalogUpdated();
        }

        public bool IsElevatedAutostartEnabled()
        {
            return AutostartService.IsElevatedAutostartEnabled();
        }

        public bool SetElevatedAutostartEnabled(bool enable)
        {
            return AutostartService.SetElevatedAutostartEnabled(enable);
        }

        public bool IsAutostartEnabled()
        {
            return AutostartService.IsAutostartEnabled();
        }

        public void SetAutostartEnabled(bool enable)
        {
            AutostartService.SetAutostartEnabled(enable);
        }

        public void Start(string[] cliArgs)
        {
            // Spaces are owned by this shell. Windows' own virtual desktop switch cannot be
            // driven from here (this build ignores synthetic Win+Ctrl+Arrow), so the space
            // index must never be synced from the OS desktop index - only clamped to the list.
            if (Config.Spaces == null || Config.Spaces.Count == 0)
            {
                Config.Spaces = new List<string> { "Рабочий стол 1" };
            }
            if (Config.CurrentSpaceIndex < 0 || Config.CurrentSpaceIndex >= Config.Spaces.Count)
            {
                Config.CurrentSpaceIndex = 0;
                SaveConfig();
            }

            // Undo space hiding left behind by a crashed previous instance.
            RestorePersistedHiddenWindows();

            // Always active core shell
            TopBar = new TopBarWindow();
            Dock = new DockWindow();
            if (Config.ShowDesktopWidgets) DesktopWidgets = new DesktopWidgetsWindow();

            try
            {
                ClipboardHistory = new ClipboardHistoryWindow();
                if (Config == null || Config.EnableClipboardHistory)
                {
                    ClipboardHistory.StartListening();
                }
            }
            catch { }

            // Create the Alt+Tab HUD up front (window object + HWND, but not shown): building
            // it lazily inside the first key press added 40-80 ms to that press only, which
            // made the first Alt+Tab feel like it did not register.
            try
            {
                AppSwitcher = new AppSwitcherWindow();
                new WindowInteropHelper(AppSwitcher).EnsureHandle();
            }
            catch { }

            // Windows must not be draggable above the menu bar.
            if (Application.Current != null) WindowMoveConstraint.Install(Application.Current.Dispatcher);
            else WindowMoveConstraint.Install(Dispatcher.CurrentDispatcher);

            ApplyModuleVisibility();
            try
            {
                NowPlayingManager.Instance.Start();
            }
            catch { }
            try
            {
                DesktopOrganizer.StartDesktopWatchers(OnDesktopFilesystemChanged);
            }
            catch { }
            try
            {
                BrightnessHelper.InitializeAsync(delegate(int cur, bool hw)
                {
                    if (cur >= 0) SimulatedBrightness = cur;
                });
            }
            catch { }

            if (Config.EnableStageManager)
            {
                if (StageManager == null) StageManager = new StageManagerWindow();
                StageManager.StartPoll();
                StageManager.RefreshShelf();
                StageManager.Show();
            }

            if (cliArgs != null)
            {
                for (int i = 0; i < cliArgs.Length; i++)
                {
                    string a = cliArgs[i].ToLowerInvariant();
                    if (a == "--settings" || a == "-s") ShowLauncherSettings();
                    else if (a == "--launchpad" || a == "-l") ToggleLaunchpad();
                    else if (a == "--search" || a == "-q") ToggleSpotlight();
                    else if (a == "--windows" || a == "-w") ToggleWindowSwitcher();
                }
            }

            // Only now is the shell fully assembled: from here on the fullscreen poll and the
            // watchdog are allowed to touch the chrome.
            _shellReady = true;
            try { SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged; } catch { }
            StartShellWatchdog();
            InstallForegroundTracker();
            StartFullscreenPollTimer();
            SyncFullscreenUi();
        }

        private void StartFullscreenPollTimer()
        {
            if (_fullscreenPollTimer != null) return;
            try
            {
                Dispatcher ui = Application.Current != null ? Application.Current.Dispatcher : Dispatcher.CurrentDispatcher;
                _fullscreenPollTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, delegate
                {
                    SyncFullscreenUi();
                }, ui);
                _fullscreenPollTimer.Start();
            }
            catch { _fullscreenPollTimer = null; }
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            try
            {
                Dispatcher ui = Application.Current != null ? Application.Current.Dispatcher : null;
                if (ui == null || ui.HasShutdownStarted) return;
                ui.BeginInvoke(new Action(delegate
                {
                    try
                    {
                        if (TopBar != null) TopBar.UpdateDimensionsForScreen();
                        SyncSecondaryTopBars();
                        if (NotificationBanner != null) NotificationBanner.UpdatePosition();
                        if (Dock != null) Dock.UpdateDimensionsForScreen();
                        if (DesktopWidgets != null) DesktopWidgets.UpdateDimensionsForScreen();
                        if (DesktopStacks != null) DesktopStacks.UpdateDimensionsForScreen();
                        if (StageManager != null) StageManager.UpdateDimensionsForScreen();
                        if (OsdHud != null && OsdHud.IsVisible) OsdHud.UpdatePosition();
                        if (ScreenDimOverlay != null)
                        {
                            ScreenDimOverlay.Left = SystemParameters.VirtualScreenLeft;
                            ScreenDimOverlay.Top = SystemParameters.VirtualScreenTop;
                            ScreenDimOverlay.Width = SystemParameters.VirtualScreenWidth;
                            ScreenDimOverlay.Height = SystemParameters.VirtualScreenHeight;
                        }
                        ApplyNightShiftOverlay();
                        SyncFullscreenUi();
                    }
                    catch { }
                }));
            }
            catch { }
        }

        // ------------------------------------------------------------ foreground order
        /// <summary>
        /// Watches real foreground changes instead of sampling once per second, and only
        /// records an app once it has stayed in front for a moment. Transient focus grabs
        /// (notification popups, media apps reacting to a track change) no longer pollute the
        /// Alt+Tab order, which is what made the switcher propose the wrong app.
        /// </summary>
        private void InstallForegroundTracker()
        {
            if (_fgHook != IntPtr.Zero) return;
            try
            {
                Dispatcher ui = Application.Current != null ? Application.Current.Dispatcher : Dispatcher.CurrentDispatcher;
                _fgSettleTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(280), DispatcherPriority.Background, OnForegroundSettled, ui);
                _fgSettleTimer.Stop();

                _fgHookProc = new NativeMethods.WinEventDelegate(OnForegroundEvent);
                _fgHook = NativeMethods.SetWinEventHook(
                    NativeMethods.EVENT_SYSTEM_FOREGROUND,
                    NativeMethods.EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero,
                    _fgHookProc,
                    0,
                    0,
                    NativeMethods.WINEVENT_OUTOFCONTEXT);
            }
            catch { _fgHook = IntPtr.Zero; }
        }

        private void OnForegroundEvent(IntPtr hook, uint ev, IntPtr hwnd,
            int idObject, int idChild, uint thread, uint time)
        {
            if (ev != NativeMethods.EVENT_SYSTEM_FOREGROUND || hwnd == IntPtr.Zero) return;

            // Keep the "last real app" pointer fresh: fullscreen detection falls back to it
            // when one of the shell's own windows (menu bar, dock, HUD) holds the foreground.
            uint pid;
            NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
            if (pid != 0 && pid != SelfPid)
            {
                string cls = NativeMethods.GetClassNameSafe(hwnd);
                if (cls != "Shell_TrayWnd" && cls != "Shell_SecondaryTrayWnd" && cls != "CEF-OSC-WIDGET")
                {
                    LastExternalForegroundHwnd = hwnd;
                }
            }

            _fgCandidate = hwnd;
            // React to fullscreen changes immediately instead of waiting for the 1 s poll:
            // entering or leaving a fullscreen app must hide/show the chrome at once.
            Dispatcher ui = Application.Current != null ? Application.Current.Dispatcher : null;
            if (ui != null) ui.BeginInvoke(new Action(delegate { SyncFullscreenUi(); }));

            if (_fgSettleTimer == null) return;
            // Restart: only the window that is still in front 280 ms later counts as "used".
            _fgSettleTimer.Stop();
            _fgSettleTimer.Start();
        }

        private void OnForegroundSettled(object sender, EventArgs e)
        {
            if (_fgSettleTimer != null) _fgSettleTimer.Stop();
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg != _fgCandidate) return;
            NoteForegroundApp();
        }

        /// <summary>
        /// Records the app of the current foreground window if it is a real application.
        /// Safe to call at any time; duplicates only move the app to the front of the list.
        /// </summary>
        public void NoteForegroundApp()
        {
            try
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero) return;

                uint pid;
                NativeMethods.GetWindowThreadProcessId(fg, out pid);
                if (pid == 0 || pid == SelfPid) return;

                string cls = NativeMethods.GetClassNameSafe(fg);
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                    cls == "Shell_SecondaryTrayWnd" || cls == "ForegroundStaging")
                {
                    return;
                }
                if (IsShellOverlayProcess(pid)) return;

                // Minimised windows sit off-screen; they cannot really be in use.
                NativeMethods.RECT rc;
                if (NativeMethods.GetWindowRect(fg, out rc) && rc.Left <= -20000) return;

                pid = ResolveHostedAppPid(fg, pid, cls);
                if (_lastWindowByPid.Count > 128)
                {
                    List<uint> deadPids = new List<uint>();
                    foreach (KeyValuePair<uint, IntPtr> kv in _lastWindowByPid)
                    {
                        if (kv.Value == IntPtr.Zero || !NativeMethods.IsWindow(kv.Value))
                        {
                            deadPids.Add(kv.Key);
                        }
                    }
                    for (int i = 0; i < deadPids.Count; i++)
                    {
                        _lastWindowByPid.Remove(deadPids[i]);
                    }
                }
                _lastWindowByPid[pid] = fg;
                NoteAppUsed(pid);
            }
            catch { }
        }

        /// <summary>
        /// Re-creates the menu bar or the dock if their HWNDs are gone (Explorer restart, a
        /// broken appbar handshake, a stray Close). Without this the process keeps running with
        /// no chrome at all, which is unrecoverable without a restart.
        /// </summary>
        private void StartShellWatchdog()
        {
            if (_shellWatchdog != null) return;
            _shellWatchdog = new DispatcherTimer();
            _shellWatchdog.Interval = TimeSpan.FromSeconds(2.0);
            _shellWatchdog.Tick += delegate { EnsureShellWindows(); };
            _shellWatchdog.Start();
        }

        private void EnsureShellWindows()
        {
            if (!_shellReady) return;

            try
            {
                if (TopBar == null || (TopBar.EverLoaded && !TopBar.IsLoaded))
                {
                    if (TopBar != null)
                    {
                        try { TopBar.UnregisterAndRestoreWorkArea(); } catch { }
                        TopBar = null;
                    }
                    TopBar = new TopBarWindow();
                    if (!_fullscreenUiHidden && Config.ShowTopBar) TopBar.Show();
                }
            }
            catch { }

            try
            {
                if (Dock == null || (Dock.EverLoaded && !Dock.IsLoaded))
                {
                    Dock = new DockWindow();
                    if (!_fullscreenUiHidden && Config.ShowDock) Dock.Show();
                }
            }
            catch { }

            try
            {
                if (_fullscreenUiHidden)
                {
                    NativeMethods.HideNativeTaskbars(true);
                }
                else if (Config != null && Config.HideWindowsTaskbar && !TaskbarTemporarilyShown &&
                         NativeMethods.IsNativeTaskbarVisible())
                {
                    NativeMethods.HideNativeTaskbars();
                    if (TopBar != null && Config.ShowTopBar)
                    {
                        TopBar.EnforceWorkAreaPublic();
                    }
                }
            }
            catch { }
        }

        public void ApplyModuleVisibility()
        {
            if (_fullscreenUiHidden)
            {
                // A fullscreen app owns the screen: never resurrect our chrome over it.
                NativeMethods.HideNativeTaskbars(true);
                return;
            }
            if (TopBar != null)
            {
                if (Config.ShowTopBar && !TopBar.IsVisible) TopBar.Show();
                else if (!Config.ShowTopBar && TopBar.IsVisible) TopBar.Hide();
                TopBar.EnforceWorkAreaPublic();
            }
            if (Dock != null)
            {
                if (Config.ShowDock && !Dock.IsVisible) Dock.Show();
                else if (!Config.ShowDock && Dock.IsVisible) Dock.Hide();
            }
            if (Config.ShowDesktopWidgets && DesktopWidgets == null)
            {
                try { DesktopWidgets = new DesktopWidgetsWindow(); } catch { }
            }
            if (DesktopWidgets != null)
            {
                if (Config.ShowDesktopWidgets && !DesktopWidgets.IsVisible)
                {
                    DesktopWidgets.Show();
                    NativeMethods.SendWindowToBottom(DesktopWidgets);
                }
                else if (!Config.ShowDesktopWidgets && DesktopWidgets.IsVisible)
                {
                    DesktopWidgets.Hide();
                }
            }
            if (Config != null && Config.EnableDesktopStacks)
            {
                if (NativeMethods.AreDesktopIconsVisible())
                {
                    NativeMethods.SetDesktopIconsVisible(false);
                    _desktopIconsHiddenByStacks = true;
                }
                EnsureDesktopStacksWindow();
                if (DesktopStacks != null)
                {
                    if (!DesktopStacks.IsVisible)
                    {
                        DesktopStacks.Show();
                    }
                    else
                    {
                        DesktopStacks.RefreshStacks();
                    }
                    NativeMethods.SendWindowToBottom(DesktopStacks);
                }
            }
            else
            {
                if (DesktopStacks != null && DesktopStacks.IsVisible)
                {
                    DesktopStacks.Hide();
                }
                if (_desktopIconsHiddenByStacks)
                {
                    NativeMethods.SetDesktopIconsVisible(true);
                    _desktopIconsHiddenByStacks = false;
                }
            }
            ApplyNightShiftOverlay();
            SyncSecondaryTopBars();
            if (Config.HideWindowsTaskbar && !TaskbarTemporarilyShown)
                NativeMethods.HideNativeTaskbars();
            else if (!Config.HideWindowsTaskbar)
                NativeMethods.RestoreNativeTaskbars();
        }

        public bool IsCleanShutdown = false;
        public bool IsRestarting = false;
        public volatile bool TaskbarTemporarilyShown = false;

        public void ShutdownAndRestoreWindows()
        {
            ShutdownInternal(true);
        }

        public void ShutdownForRestart()
        {
            IsRestarting = true;
            ShutdownInternal(false);
        }

        public void RestartAsAdministrator()
        {
            if (NativeMethods.IsCurrentProcessElevated())
            {
                ShowOsd("shield", "Уже запущено от администратора", -1.0);
                return;
            }
            try
            {
                string exePath = Assembly.GetExecutingAssembly().Location;
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exePath;
                psi.Arguments = "--replace " + SelfPid.ToString(CultureInfo.InvariantCulture);
                if (File.Exists(exePath))
                {
                    string workDir = IOPath.GetDirectoryName(exePath);
                    if (!string.IsNullOrEmpty(workDir)) psi.WorkingDirectory = workDir;
                }
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                using (Process p = Process.Start(psi))
                {
                    if (p == null)
                    {
                        ShowOsd("shield", "Запуск от администратора отменён", -1.0);
                        return;
                    }
                }
                ShutdownForRestart();
            }
            catch
            {
                ShowOsd("shield", "Запуск от администратора отменён", -1.0);
            }
        }

        private void ShutdownInternal(bool restoreNativeShell)
        {
            IsCleanShutdown = true;
            try { SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; } catch { }
            try
            {
                if (_fgHook != IntPtr.Zero)
                {
                    NativeMethods.UnhookWinEvent(_fgHook);
                    _fgHook = IntPtr.Zero;
                }
            }
            catch { }
            try
            {
                if (_fgSettleTimer != null) _fgSettleTimer.Stop();
                if (_shellWatchdog != null) _shellWatchdog.Stop();
                if (_fullscreenPollTimer != null)
                {
                    _fullscreenPollTimer.Stop();
                    _fullscreenPollTimer = null;
                }
                if (_nightShiftSaveTimer != null && _nightShiftSaveTimer.IsEnabled)
                {
                    _nightShiftSaveTimer.Stop();
                    SaveConfig();
                }
                DesktopOrganizer.StopDesktopWatchers();
                if (ClipboardHistory != null)
                {
                    ClipboardHistory.StopListening();
                }
                StopFullscreenEdgeTimer();
                NowPlayingManager.Instance.Stop();
                if (_catalogDebounceTimer != null) _catalogDebounceTimer.Stop();
                if (_catalogVerifyTimer != null) _catalogVerifyTimer.Stop();
                foreach (FileSystemWatcher watcher in _catalogWatchers)
                {
                    try { watcher.EnableRaisingEvents = false; watcher.Dispose(); } catch { }
                }
                _catalogWatchers.Clear();
            }
            catch { }
            try
            {
                ExitSplitView();
                RestoreAllStageWindows();
                RestoreAllSpaceWindows();
                WindowMoveConstraint.Uninstall();
                if (OsdHud != null)
                {
                    OsdHud.CloseSafely();
                    OsdHud = null;
                }
                NightShiftHelper.RestoreAllMonitors();
                if (NightShiftOverlay != null)
                {
                    NightShiftOverlay.Close();
                    NightShiftOverlay = null;
                }
                if (NotificationBanner != null)
                {
                    try { NotificationBanner.Close(); } catch { }
                    NotificationBanner = null;
                }
                CloseSecondaryTopBars();
                NativeMethods.SetDesktopIconsVisible(true);
                if (TopBar != null) TopBar.UnregisterAndRestoreWorkArea();
                if (restoreNativeShell) NativeMethods.RestoreAllNativeShell();
                NativeMethods.ClearKeyboardModifiers();
            }
            catch { }
            if (Application.Current != null) Application.Current.Shutdown();
        }

        public void CloseAllPopups()
        {
            if (ControlCenter != null && ControlCenter.IsVisible) ControlCenter.HideAnimated();
            if (CalendarPopup != null && CalendarPopup.IsVisible) CalendarPopup.HideAnimated();
            if (NetworkMenu != null && NetworkMenu.IsVisible) NetworkMenu.HideAnimated();
            if (SoundMenu != null && SoundMenu.IsVisible) SoundMenu.HideAnimated();
            if (NowPlayingPopover != null && NowPlayingPopover.IsVisible) NowPlayingPopover.HideAnimated();
            if (Spotlight != null && Spotlight.IsVisible) Spotlight.HideAnimated();
            if (Launchpad != null && Launchpad.IsVisible) Launchpad.HideWithAnimation();
            if (WindowSwitcher != null && WindowSwitcher.IsVisible) WindowSwitcher.HideAnimated();
            if (AppSwitcher != null && AppSwitcher.IsVisible) AppSwitcher.HideAnimated();
            if (SplitViewPicker != null && SplitViewPicker.IsVisible) SplitViewPicker.Hide();
            if (BackgroundTasks != null && BackgroundTasks.IsVisible) BackgroundTasks.HideAnimated();
            if (QuickLook != null && QuickLook.IsVisible) QuickLook.HideAnimated();
            if (ClipboardHistory != null && ClipboardHistory.IsVisible) ClipboardHistory.HideAnimated();
            if (DockFolderPopup != null && DockFolderPopup.IsVisible) DockFolderPopup.HideAnimated();
            if (DesktopStacks != null) DesktopStacks.CloseExpandedStack();
            if (OsdHud != null && OsdHud.IsVisible) OsdHud.HideImmediately();
        }

        public void ToggleSpotlight()
        {
            if (Spotlight == null) Spotlight = new SpotlightWindow();
            if (Spotlight.IsVisible)
            {
                Spotlight.HideAnimated();
            }
            else
            {
                CloseAllPopups();
                Spotlight.ShowAnimated();
            }
        }

        public void ToggleLaunchpad()
        {
            if (Launchpad == null) Launchpad = new LaunchpadWindow();
            if (Launchpad.IsVisible)
            {
                Launchpad.HideWithAnimation();
            }
            else
            {
                CloseAllPopups();
                Launchpad.ShowWithAnimation();
            }
        }

        public void ToggleWindowSwitcher()
        {
            if (WindowSwitcher == null) WindowSwitcher = new WindowSwitcherWindow();
            if (WindowSwitcher.IsVisible)
            {
                WindowSwitcher.HideAnimated();
            }
            else
            {
                CloseAllPopups();
                WindowSwitcher.ShowAnimated();
            }
        }

        public void ShowAppSwitcher(bool backward)
        {
            ShowAppSwitcher(backward, false);
        }

        public void ShowAppSwitcher(bool backward, bool holdAltToCommit)
        {
            if (AppSwitcher == null) AppSwitcher = new AppSwitcherWindow();
            if (!AppSwitcher.IsVisible)
            {
                if (ControlCenter != null && ControlCenter.IsVisible) ControlCenter.HideAnimated();
                if (CalendarPopup != null && CalendarPopup.IsVisible) CalendarPopup.HideAnimated();
                if (NetworkMenu != null && NetworkMenu.IsVisible) NetworkMenu.HideAnimated();
                if (SoundMenu != null && SoundMenu.IsVisible) SoundMenu.HideAnimated();
                if (Spotlight != null && Spotlight.IsVisible) Spotlight.HideAnimated();
                if (Launchpad != null && Launchpad.IsVisible) Launchpad.HideWithAnimation();
                if (WindowSwitcher != null && WindowSwitcher.IsVisible) WindowSwitcher.HideAnimated();
                if (SplitViewPicker != null && SplitViewPicker.IsVisible) SplitViewPicker.Hide();
                if (BackgroundTasks != null && BackgroundTasks.IsVisible) BackgroundTasks.HideAnimated();
            }
            NoteForegroundApp(); // make sure the list starts with what the user is looking at
            if (holdAltToCommit && !AppSwitcher.IsVisible)
            {
                // Mask solo-Alt menu activation on the UI thread instead of synchronously inside WH_KEYBOARD_LL,
                // avoiding nested hook re-entrancy and LowLevelHooksTimeout stalls.
                NativeMethods.SelfKey(0xFF, 0);
                NativeMethods.SelfKey(0xFF, NativeMethods.KEYEVENTF_KEYUP);
            }
            AppSwitcher.ShowAndStep(backward, holdAltToCommit);
        }

        public void CommitAppSwitcher()
        {
            if (AppSwitcher != null && AppSwitcher.IsVisible)
            {
                AppSwitcher.CommitSelection();
            }
        }

        public void AppSwitcherQuit()
        {
            if (AppSwitcher != null && AppSwitcher.IsVisible)
            {
                AppSwitcher.QuitSelectedApp();
            }
        }

        public void AppSwitcherHide()
        {
            if (AppSwitcher != null && AppSwitcher.IsVisible)
            {
                AppSwitcher.HideSelectedApp();
            }
        }

        public void CancelAppSwitcher()
        {
            if (AppSwitcher != null && AppSwitcher.IsVisible)
            {
                AppSwitcher.Cancel();
            }
        }

        public void ToggleShowDesktop()
        {
            if (Config != null && Config.EnableStageManager && ActiveStageGroup != null)
            {
                HideActiveStageToDesktop();
                return;
            }

            try
            {
                if (_showDesktopWindows.Count > 0)
                {
                    bool anyRestorable = false;
                    for (int i = 0; i < _showDesktopWindows.Count; i++)
                    {
                        IntPtr h = _showDesktopWindows[i];
                        if (h != IntPtr.Zero && NativeMethods.IsWindow(h) && NativeMethods.IsIconic(h))
                        {
                            anyRestorable = true;
                            NativeMethods.ShowWindow(h, NativeMethods.SW_RESTORE);
                        }
                    }
                    _showDesktopWindows.Clear();
                    if (anyRestorable) return;
                }

                List<OpenWindowEntry> wins = GetOpenApplicationWindows();
                _showDesktopWindows.Clear();
                for (int i = 0; i < wins.Count; i++)
                {
                    OpenWindowEntry w = wins[i];
                    if (w.Hwnd == IntPtr.Zero || w.IsMinimized || IsWindowHiddenBySpaces(w.Hwnd)) continue;
                    _showDesktopWindows.Add(w.Hwnd);
                    NativeMethods.ShowWindow(w.Hwnd, NativeMethods.SW_SHOWMINNOACTIVE);
                }
            }
            catch { }
        }

        public void ExecuteHotCornerAction(string action)
        {
            if (string.IsNullOrEmpty(action)) return;
            string a = action.Trim();
            if (string.Equals(a, "Выкл", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "Ничего", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            if (string.Equals(a, "Mission Control", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "Обзор окон", StringComparison.OrdinalIgnoreCase))
            {
                ToggleWindowSwitcher();
            }
            else if (string.Equals(a, "Пункт управления", StringComparison.OrdinalIgnoreCase))
            {
                ToggleControlCenter();
            }
            else if (string.Equals(a, "Приложения", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(a, "Launchpad", StringComparison.OrdinalIgnoreCase))
            {
                ToggleLaunchpad();
            }
            else if (string.Equals(a, "Поиск", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(a, "Spotlight", StringComparison.OrdinalIgnoreCase))
            {
                ToggleSpotlight();
            }
            else if (string.Equals(a, "Рабочий стол", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(a, "Показать рабочий стол", StringComparison.OrdinalIgnoreCase))
            {
                ToggleShowDesktop();
            }
        }

        private DateTime _lastHotCornerTrigger = DateTime.MinValue;
        public void CheckHotCorners(int mouseX, int mouseY)
        {
            if (!Config.EnableHotCorners || _fullscreenUiHidden || NativeMethods.IsCursorHidden()) return;
            if ((DateTime.Now - _lastHotCornerTrigger).TotalMilliseconds < 1200) return;

            int left = 0, top = 0, right = 0, bottom = 0;
            NativeMethods.POINT pt;
            pt.X = mouseX;
            pt.Y = mouseY;
            NativeMethods.MONITORINFO mi = new NativeMethods.MONITORINFO();
            mi.cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFO));
            IntPtr monitor = NativeMethods.MonitorFromPoint(pt, 2 /* MONITOR_DEFAULTTONEAREST */);
            if (monitor != IntPtr.Zero && NativeMethods.GetMonitorInfo(monitor, ref mi))
            {
                left = mi.rcMonitor.Left;
                top = mi.rcMonitor.Top;
                right = mi.rcMonitor.Right;
                bottom = mi.rcMonitor.Bottom;
            }
            else
            {
                NativeMethods.RECT pr = NativeMethods.GetPrimaryMonitorRect();
                left = pr.Left;
                top = pr.Top;
                right = pr.Right;
                bottom = pr.Bottom;
            }
            if (right <= left || bottom <= top) return;

            if (mouseX <= left + 2 && mouseY <= top + 2)
            {
                _lastHotCornerTrigger = DateTime.Now;
                ExecuteHotCornerAction(Config.HotCornerTopLeft);
            }
            else if (mouseX >= right - 3 && mouseY <= top + 2)
            {
                _lastHotCornerTrigger = DateTime.Now;
                ExecuteHotCornerAction(Config.HotCornerTopRight);
            }
            else if (mouseX <= left + 2 && mouseY >= bottom - 3)
            {
                _lastHotCornerTrigger = DateTime.Now;
                ExecuteHotCornerAction(Config.HotCornerBottomLeft);
            }
            else if (mouseX >= right - 3 && mouseY >= bottom - 3)
            {
                _lastHotCornerTrigger = DateTime.Now;
                ExecuteHotCornerAction(Config.HotCornerBottomRight);
            }
        }

        public void ToggleAppExpose()
        {
            Config.MissionControlGroupByApp = true;
            ToggleWindowSwitcher();
        }

        public void ShowLauncherSettings()
        {
            CloseAllPopups();
            if (SettingsHub == null || !SettingsHub.IsLoaded)
            {
                SettingsHub = new LauncherSettingsWindow();
            }
            SettingsHub.RefreshAllTabs();
            SettingsHub.Show();
            SettingsHub.Activate();
        }

        public void ToggleBackgroundTasks()
        {
            if (BackgroundTasks == null) BackgroundTasks = new BackgroundTasksWindow();
            if (BackgroundTasks.IsVisible)
            {
                BackgroundTasks.HideAnimated();
            }
            else
            {
                CloseAllPopups();
                BackgroundTasks.ShowAnimated();
            }
        }


        public void ToggleNetworkMenu()
        {
            if (NetworkMenu == null) NetworkMenu = new NetworkMenuWindow();
            if (NetworkMenu.IsVisible)
            {
                NetworkMenu.HideAnimated();
            }
            else
            {
                CloseAllPopups();
                NetworkMenu.ShowAnimated();
            }
        }

        public void ToggleSoundMenu()
        {
            if (SoundMenu == null) SoundMenu = new SoundMenuWindow();
            if (SoundMenu.IsVisible)
            {
                SoundMenu.HideAnimated();
            }
            else
            {
                CloseAllPopups();
                SoundMenu.ShowAnimated();
            }
        }

        public void ToggleControlCenter()
        {
            if (ControlCenter == null) ControlCenter = new ControlCenterWindow();
            if (ControlCenter.IsVisible)
            {
                ControlCenter.HideAnimated();
            }
            else
            {
                CloseAllPopups();
                ControlCenter.ShowAnimated();
            }
        }

        public void ToggleNowPlayingPopover(double anchorCenterX = -1.0)
        {
            if (NowPlayingPopover == null) NowPlayingPopover = new NowPlayingPopoverWindow();
            if (NowPlayingPopover.IsVisible)
            {
                NowPlayingPopover.HideAnimated();
            }
            else
            {
                CloseAllPopups();
                NowPlayingPopover.ShowAnimated(anchorCenterX);
            }
        }

        public void ToggleCalendarPopup()
        {
            if (CalendarPopup == null) CalendarPopup = new CalendarWidgetWindow();
            if (CalendarPopup.IsVisible)
            {
                CalendarPopup.HideAnimated();
            }
            else
            {
                CloseAllPopups();
                CalendarPopup.ShowAnimated();
            }
        }

        public void ShowAboutSystem()
        {
            CloseAllPopups();
            if (AboutWindow == null || !AboutWindow.IsLoaded)
            {
                AboutWindow = new AboutSystemWindow();
            }
            AboutWindow.Show();
            AboutWindow.Activate();
        }

        private static void RefreshThemeTarget(IThemeRefreshable target)
        {
            if (target == null) return;
            try { target.ApplyThemeVisuals(); } catch { }
        }

        public void RefreshThemeVisuals()
        {
            try
            {
                Application app = Application.Current;
                Dispatcher disp = app != null ? app.Dispatcher : null;
                if (disp != null)
                {
                    if (disp.HasShutdownStarted) return;
                    if (!disp.CheckAccess())
                    {
                        disp.BeginInvoke(new Action(delegate { RefreshThemeVisualsOnUiThread(); }));
                        return;
                    }
                }
                RefreshThemeVisualsOnUiThread();
            }
            catch { }
        }

        private void RefreshThemeVisualsOnUiThread()
        {
            WallpaperVibrancyHelper.InvalidateCache();
            IThemeRefreshable[] simpleTargets = new IThemeRefreshable[]
            {
                TopBar,
                Dock,
                DesktopWidgets,
                Spotlight,
                WindowSwitcher,
                SplitViewDivider,
                SplitViewPicker,
                AppSwitcher,
                OsdHud,
                AboutWindow,
                DesktopStacks,
                QuickLook,
                ClipboardHistory,
                DockFolderPopup
            };
            for (int i = 0; i < simpleTargets.Length; i++)
            {
                RefreshThemeTarget(simpleTargets[i]);
            }
            for (int i = 0; i < SecondaryTopBars.Count; i++)
            {
                RefreshThemeTarget(SecondaryTopBars[i]);
            }
            RefreshThemeTarget(NotificationBanner);

            if (ControlCenter != null)
            {
                RefreshThemeTarget(ControlCenter);
                try { if (ControlCenter.IsVisible) ControlCenter.RefreshState(); } catch { }
            }
            if (SoundMenu != null)
            {
                RefreshThemeTarget(SoundMenu);
                try { if (SoundMenu.IsVisible) SoundMenu.RefreshState(); } catch { }
            }
            if (NowPlayingPopover != null)
            {
                RefreshThemeTarget(NowPlayingPopover);
                try { if (NowPlayingPopover.IsVisible) NowPlayingPopover.RefreshState(); } catch { }
            }
            if (NetworkMenu != null)
            {
                RefreshThemeTarget(NetworkMenu);
                try { if (NetworkMenu.IsVisible) NetworkMenu.RefreshState(); } catch { }
            }
            if (CalendarPopup != null)
            {
                RefreshThemeTarget(CalendarPopup);
                try { if (CalendarPopup.IsVisible) CalendarPopup.RefreshState(); } catch { }
            }
            if (Launchpad != null)
            {
                RefreshThemeTarget(Launchpad);
                try { if (Launchpad.IsVisible) Launchpad.OnCatalogUpdated(); } catch { }
            }
            if (StageManager != null)
            {
                RefreshThemeTarget(StageManager);
                try { if (StageManager.IsVisible) StageManager.RefreshShelf(); } catch { }
            }
            try
            {
                if (SettingsHub != null)
                {
                    if (SettingsHub.IsLoaded) SettingsHub.RefreshAllTabs();
                    else RefreshThemeTarget(SettingsHub);
                }
            }
            catch { }
            if (BackgroundTasks != null)
            {
                RefreshThemeTarget(BackgroundTasks);
                try { if (BackgroundTasks.IsVisible) BackgroundTasks.RefreshTasks(); } catch { }
            }
        }

        public void ToggleDarkMode()
        {
            IsDarkMode = !IsDarkMode;
            SaveConfig();
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", true))
                {
                    if (key != null)
                    {
                        int val = IsDarkMode ? 0 : 1;
                        key.SetValue("AppsUseLightTheme", val, RegistryValueKind.DWord);
                        key.SetValue("SystemUsesLightTheme", val, RegistryValueKind.DWord);
                    }
                }
                string wp = IOPath.Combine(WallpapersDir, IsDarkMode ? "26-Tahoe-Dark-6K.jpg" : "26-Tahoe-Light-6K.jpg");
                ApplyWallpaperFile(wp);
            }
            catch { }

            RefreshThemeVisuals();
            ShowOsd(IsDarkMode ? "moon" : "sun", IsDarkMode ? "Тёмная тема" : "Светлая тема", -1.0);
        }

        public void ShowOsd(string sfIconName, string title, double level01 = -1.0)
        {
            try
            {
                Application app = Application.Current;
                Dispatcher disp = app != null ? app.Dispatcher : null;
                if (disp != null)
                {
                    if (disp.HasShutdownStarted) return;
                    if (!disp.CheckAccess())
                    {
                        disp.BeginInvoke(new Action(delegate
                        {
                            ShowOsdOnUiThread(sfIconName, title, level01);
                        }));
                        return;
                    }
                }
                ShowOsdOnUiThread(sfIconName, title, level01);
            }
            catch { }
        }

        private void ShowOsdOnUiThread(string sfIconName, string title, double level01)
        {
            try
            {
                if (OsdHud == null) OsdHud = new OsdHudWindow();
                try
                {
                    OsdHud.ShowOsd(sfIconName, title, level01);
                }
                catch (InvalidOperationException)
                {
                    OsdHud = new OsdHudWindow();
                    OsdHud.ShowOsd(sfIconName, title, level01);
                }
            }
            catch { }
        }

        public void AdjustVolumeByDelta(double delta01)
        {
            try
            {
                if (double.IsNaN(delta01) || double.IsInfinity(delta01)) return;
                bool isMuted;
                int currentPct = AudioHelper.GetMasterVolume(out isMuted);
                int deltaPct = (int)Math.Round(delta01 * 100.0);
                if (delta01 > 0.0 && deltaPct == 0) deltaPct = 1;
                else if (delta01 < 0.0 && deltaPct == 0) deltaPct = -1;

                int targetPct = Math.Max(0, Math.Min(100, currentPct + deltaPct));
                if (deltaPct != 0)
                {
                    AudioHelper.SetMasterVolume(targetPct);
                }

                bool nowMuted;
                int actualPct = AudioHelper.GetMasterVolume(out nowMuted);
                double level01 = nowMuted ? 0.0 : (actualPct / 100.0);
                string iconName;
                if (nowMuted || actualPct <= 0) iconName = "volume-mute";
                else if (actualPct <= 35) iconName = "volume-low";
                else iconName = "volume";

                string label = nowMuted ? "Без звука" : ("Громкость " + actualPct.ToString(CultureInfo.InvariantCulture) + "%");
                if (SoundMenu != null && SoundMenu.IsVisible)
                {
                    try { SoundMenu.RefreshState(); } catch { }
                }
                if (ControlCenter != null && ControlCenter.IsVisible)
                {
                    try { ControlCenter.RefreshState(); } catch { }
                }
                ShowOsd(iconName, label, level01);
            }
            catch { }
        }

        public void LaunchScreenshotTool()
        {
            try
            {
                Application app = Application.Current;
                Dispatcher disp = app != null ? app.Dispatcher : null;
                if (disp != null && !disp.HasShutdownStarted)
                {
                    if (!disp.CheckAccess())
                    {
                        disp.BeginInvoke(new Action(delegate { LaunchScreenshotTool(); }));
                        return;
                    }
                    CloseAllPopups();
                    DispatcherTimer delayTimer = new DispatcherTimer();
                    delayTimer.Interval = TimeSpan.FromMilliseconds(220);
                    delayTimer.Tick += delegate
                    {
                        delayTimer.Stop();
                        NativeMethods.TakeRegionScreenshot();
                    };
                    delayTimer.Start();
                    return;
                }
                CloseAllPopups();
                NativeMethods.TakeRegionScreenshot();
            }
            catch { }
        }

        public void ApplyWallpaperFile(string wpPath)
        {
            if (string.IsNullOrEmpty(wpPath) || !File.Exists(wpPath)) return;
            try
            {
                using (RegistryKey dkey = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
                {
                    if (dkey != null)
                    {
                        dkey.SetValue("WallPaper", wpPath, RegistryValueKind.String);
                    }
                }
                NativeMethods.SystemParametersInfo(0x0014, 0, wpPath, 3);
                WallpaperVibrancyHelper.InvalidateCache();
            }
            catch { }
        }

        public void ShowNotification(string title, string message, string appName = "Tahoe", string sfIcon = "info", Action onClick = null, bool bypassFocus = false)
        {
            try
            {
                bool enabled = (Config == null || Config.EnableNotificationBanners);
                if (!enabled) return;
                bool silent = (Config != null && Config.FocusModeEnabled && !bypassFocus);

                Application app = Application.Current;
                Dispatcher disp = app != null ? app.Dispatcher : null;
                Action work = delegate
                {
                    if (NotificationBanner == null)
                    {
                        NotificationBanner = new NotificationBannerWindow();
                    }
                    NotificationBanner.EnqueueNotification(title, message, appName, sfIcon, onClick, silent);
                };
                if (disp != null && !disp.HasShutdownStarted && !disp.CheckAccess())
                {
                    disp.BeginInvoke(work);
                }
                else
                {
                    work();
                }
            }
            catch { }
        }

        public void SetBrightnessOverlay(double percent)
        {
            double minPct = BrightnessHelper.HasHardwareSupport ? 5.0 : 20.0;
            SimulatedBrightness = Math.Max(minPct, Math.Min(100.0, percent));

            BrightnessHelper.SetBrightnessAsync((int)Math.Round(SimulatedBrightness), delegate(bool hwApplied)
            {
                Application app = Application.Current;
                Dispatcher disp = app != null ? app.Dispatcher : null;
                Action updateFallback = delegate
                {
                    if (hwApplied)
                    {
                        if (ScreenDimOverlay != null && ScreenDimOverlay.IsVisible)
                            ScreenDimOverlay.Hide();
                        return;
                    }
                    ApplySoftwareDimOverlay(SimulatedBrightness);
                };
                if (disp != null && !disp.HasShutdownStarted)
                {
                    disp.BeginInvoke(updateFallback);
                }
            });
        }

        private void ApplySoftwareDimOverlay(double percent)
        {
            double clamped = Math.Max(20.0, Math.Min(100.0, percent));
            double dimOpacity = (100.0 - clamped) / 115.0;
            if (dimOpacity <= 0.02)
            {
                if (ScreenDimOverlay != null && ScreenDimOverlay.IsVisible)
                    ScreenDimOverlay.Hide();
                return;
            }
            if (ScreenDimOverlay == null)
            {
                ScreenDimOverlay = new Window();
                ScreenDimOverlay.WindowStyle = WindowStyle.None;
                ScreenDimOverlay.AllowsTransparency = true;
                ScreenDimOverlay.Background = Brushes.Black;
                ScreenDimOverlay.Topmost = true;
                ScreenDimOverlay.ShowInTaskbar = false;
                ScreenDimOverlay.IsHitTestVisible = false;
                ScreenDimOverlay.Left = SystemParameters.VirtualScreenLeft;
                ScreenDimOverlay.Top = SystemParameters.VirtualScreenTop;
                ScreenDimOverlay.Width = SystemParameters.VirtualScreenWidth;
                ScreenDimOverlay.Height = SystemParameters.VirtualScreenHeight;
                ScreenDimOverlay.SourceInitialized += delegate(object s, EventArgs e)
                {
                    WindowInteropHelper h = new WindowInteropHelper(ScreenDimOverlay);
                    int ex = NativeMethods.GetWindowLong(h.Handle, NativeMethods.GWL_EXSTYLE);
                    NativeMethods.SetWindowLong(h.Handle, NativeMethods.GWL_EXSTYLE,
                        ex | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT);
                };
            }
            ScreenDimOverlay.Opacity = dimOpacity;
            if (!ScreenDimOverlay.IsVisible) ScreenDimOverlay.Show();
        }

        public void SyncSecondaryTopBars()
        {
            try
            {
                bool want = Config != null && Config.ShowTopBar && Config.ShowSecondaryTopBars;
                if (!want)
                {
                    CloseSecondaryTopBars();
                    return;
                }
                List<ScreenInfo> secondaries = ScreenHelper.GetSecondaryMonitors();
                if (secondaries.Count == 0)
                {
                    CloseSecondaryTopBars();
                    return;
                }

                // Remove bars for disconnected monitors
                for (int i = SecondaryTopBars.Count - 1; i >= 0; i--)
                {
                    SecondaryTopBarWindow bar = SecondaryTopBars[i];
                    bool found = false;
                    for (int j = 0; j < secondaries.Count; j++)
                    {
                        if (secondaries[j].HMonitor == bar.MonitorHandle)
                        {
                            found = true;
                            bar.UpdateBoundsForMonitor(secondaries[j]);
                            break;
                        }
                    }
                    if (!found)
                    {
                        try { bar.Close(); } catch { }
                        SecondaryTopBars.RemoveAt(i);
                    }
                }

                // Add bars for newly connected monitors
                for (int j = 0; j < secondaries.Count; j++)
                {
                    ScreenInfo mon = secondaries[j];
                    bool exists = false;
                    for (int i = 0; i < SecondaryTopBars.Count; i++)
                    {
                        if (SecondaryTopBars[i].MonitorHandle == mon.HMonitor)
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (!exists)
                    {
                        SecondaryTopBarWindow newBar = new SecondaryTopBarWindow(mon);
                        SecondaryTopBars.Add(newBar);
                        if (!ScreenHelper.IsMonitorCoveredByFullscreen(mon.HMonitor))
                        {
                            newBar.Show();
                        }
                    }
                }
            }
            catch { }
        }

        private void CloseSecondaryTopBars()
        {
            for (int i = SecondaryTopBars.Count - 1; i >= 0; i--)
            {
                try { SecondaryTopBars[i].Close(); } catch { }
            }
            SecondaryTopBars.Clear();
        }

        // =====================================================================
        // DESKTOP STACKS, ORGANIZER, QUICK LOOK, CLIPBOARD, NIGHT SHIFT, FOCUS
        // =====================================================================

        private static string NormalizeDesktopSortMode(string mode)
        {
            if (string.IsNullOrEmpty(mode)) return "Kind";
            string m = mode.Trim();
            if (string.Equals(m, "Name", StringComparison.OrdinalIgnoreCase)) return "Name";
            if (string.Equals(m, "DateModified", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(m, "Date", StringComparison.OrdinalIgnoreCase))
            {
                return "DateModified";
            }
            if (string.Equals(m, "Size", StringComparison.OrdinalIgnoreCase)) return "Size";
            return "Kind";
        }

        private void EnsureDesktopStacksWindow()
        {
            if (DesktopStacks != null) return;
            try
            {
                DesktopStacks = new DesktopStacksWindow();
                DesktopStacks.IsVisibleChanged += delegate
                {
                    if (!IsCleanShutdown)
                    {
                        try { DesktopOrganizer.StartDesktopWatchers(OnDesktopFilesystemChanged); } catch { }
                    }
                };
            }
            catch
            {
                DesktopStacks = null;
            }
        }

        private void OnDesktopFilesystemChanged()
        {
            if (IsCleanShutdown) return;
            if (DesktopStacks != null && DesktopStacks.IsVisible && Config != null && Config.EnableDesktopStacks)
            {
                try { DesktopStacks.RefreshStacks(); } catch { }
            }
            if (Config != null && Config.DesktopAutoSort && !Config.EnableDesktopStacks && !_fullscreenUiHidden && !_autoSortInProgress)
            {
                if ((DateTime.UtcNow - _lastAutoSortUtc).TotalMilliseconds < 1500.0) return;
                _autoSortInProgress = true;
                try
                {
                    _lastAutoSortUtc = DateTime.UtcNow;
                    DesktopOrganizer.SortDesktopIcons(Config.DesktopSortMode, Config.DesktopSortRightToLeft, true);
                }
                catch { }
                finally
                {
                    _autoSortInProgress = false;
                }
            }
        }

        public void ApplyNightShiftOverlay()
        {
            try
            {
                Application app = Application.Current;
                Dispatcher disp = app != null ? app.Dispatcher : null;
                if (disp != null && !disp.HasShutdownStarted && !disp.CheckAccess())
                {
                    disp.BeginInvoke(new Action(delegate { ApplyNightShiftOverlayOnUiThread(); }));
                    return;
                }
                ApplyNightShiftOverlayOnUiThread();
            }
            catch { }
        }

        private void ApplyNightShiftOverlayOnUiThread()
        {
            try
            {
                if (Config == null || !Config.NightShiftEnabled)
                {
                    NightShiftHelper.RestoreAllMonitors();
                    if (NightShiftOverlay != null && NightShiftOverlay.IsVisible)
                    {
                        NightShiftOverlay.Hide();
                    }
                    return;
                }

                // Prefer native per-monitor hardware gamma ramp (natural warm white, spans all displays).
                bool hwApplied = NightShiftHelper.ApplyToAllMonitors(true);
                if (hwApplied)
                {
                    if (NightShiftOverlay != null && NightShiftOverlay.IsVisible)
                    {
                        NightShiftOverlay.Hide();
                    }
                    return;
                }

                // Subtle virtual-screen overlay fallback only if a monitor driver rejects gamma ramps (e.g. HDR).
                if (NightShiftOverlay == null)
                {
                    NightShiftOverlay = new Window();
                    NightShiftOverlay.Title = "Tahoe Night Shift";
                    NightShiftOverlay.WindowStyle = WindowStyle.None;
                    NightShiftOverlay.AllowsTransparency = true;
                    NightShiftOverlay.ResizeMode = ResizeMode.NoResize;
                    NightShiftOverlay.Background = _nightShiftTintBrush;
                    NightShiftOverlay.Topmost = true;
                    NightShiftOverlay.ShowInTaskbar = false;
                    NightShiftOverlay.ShowActivated = false;
                    NightShiftOverlay.Focusable = false;
                    NightShiftOverlay.IsHitTestVisible = false;
                    NightShiftOverlay.SourceInitialized += delegate(object s, EventArgs e)
                    {
                        if (NightShiftOverlay == null) return;
                        WindowInteropHelper h = new WindowInteropHelper(NightShiftOverlay);
                        if (h.Handle != IntPtr.Zero)
                        {
                            int ex = NativeMethods.GetWindowLong(h.Handle, NativeMethods.GWL_EXSTYLE);
                            NativeMethods.SetWindowLong(h.Handle, NativeMethods.GWL_EXSTYLE,
                                ex | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT);
                        }
                    };
                }

                NightShiftOverlay.Left = SystemParameters.VirtualScreenLeft;
                NightShiftOverlay.Top = SystemParameters.VirtualScreenTop;
                NightShiftOverlay.Width = SystemParameters.VirtualScreenWidth;
                NightShiftOverlay.Height = SystemParameters.VirtualScreenHeight;
                NightShiftOverlay.Opacity = 0.08;
                if (!NightShiftOverlay.IsVisible) NightShiftOverlay.Show();
            }
            catch { }
        }

        public void SortDesktop(string mode)
        {
            if (Config == null) return;
            string normalized = NormalizeDesktopSortMode(mode);
            Config.DesktopSortMode = normalized;
            SaveConfig();

            bool rtl = Config.DesktopSortRightToLeft;
            _autoSortInProgress = true;
            try
            {
                _lastAutoSortUtc = DateTime.UtcNow;
                DesktopOrganizer.SortDesktopIcons(normalized, rtl, true);
            }
            catch { }
            finally
            {
                _autoSortInProgress = false;
            }

            if (DesktopStacks != null && DesktopStacks.IsVisible)
            {
                try { DesktopStacks.RefreshStacks(); } catch { }
            }

            string label = "по типу";
            if (normalized == "Name") label = "по имени";
            else if (normalized == "DateModified") label = "по дате";
            else if (normalized == "Size") label = "по размеру";
            ShowOsd("desktop", "Рабочий стол отсортирован (" + label + ")", -1.0);
        }

        public void CleanUpDesktop()
        {
            bool rtl = (Config != null) ? Config.DesktopSortRightToLeft : true;
            _autoSortInProgress = true;
            try
            {
                _lastAutoSortUtc = DateTime.UtcNow;
                DesktopOrganizer.CleanUpDesktopGrid(rtl);
            }
            catch { }
            finally
            {
                _autoSortInProgress = false;
            }
            ShowOsd("desktop", "Сетка рабочего стола выровнена", -1.0);
        }

        public void ToggleDesktopStacks()
        {
            if (Config == null) return;
            Config.EnableDesktopStacks = !Config.EnableDesktopStacks;
            SaveConfig();
            ApplyModuleVisibility();
            if (ControlCenter != null && ControlCenter.IsVisible) ControlCenter.RefreshState();
            ShowOsd("desktop", Config.EnableDesktopStacks ? "Стопки рабочего стола Вкл" : "Стопки рабочего стола Выкл", -1.0);
        }

        public void SetDesktopStackGroupBy(string groupBy)
        {
            if (Config == null) return;
            string norm = string.Equals(groupBy, "Date", StringComparison.OrdinalIgnoreCase) ? "Date" : "Kind";
            Config.DesktopStackGroupBy = norm;
            SaveConfig();
            if (DesktopStacks != null && DesktopStacks.IsVisible)
            {
                DesktopStacks.RefreshStacks();
            }
        }

        public void SetDesktopAutoSort(bool enabled)
        {
            if (Config == null) return;
            Config.DesktopAutoSort = enabled;
            SaveConfig();
            if (enabled && !Config.EnableDesktopStacks && !_fullscreenUiHidden)
            {
                try { DesktopOrganizer.StartDesktopWatchers(OnDesktopFilesystemChanged); } catch { }
                SortDesktop(Config.DesktopSortMode);
            }
        }

        public void ShowQuickLook(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (QuickLook == null) QuickLook = new QuickLookWindow();
                try
                {
                    QuickLookHwnd = new WindowInteropHelper(QuickLook).EnsureHandle();
                }
                catch { }
                if (Spotlight != null && Spotlight.IsVisible) Spotlight.HideAnimated();
                if (Launchpad != null && Launchpad.IsVisible) Launchpad.HideWithAnimation();
                if (ControlCenter != null && ControlCenter.IsVisible) ControlCenter.HideAnimated();
                if (CalendarPopup != null && CalendarPopup.IsVisible) CalendarPopup.HideAnimated();
                if (NetworkMenu != null && NetworkMenu.IsVisible) NetworkMenu.HideAnimated();
                if (SoundMenu != null && SoundMenu.IsVisible) SoundMenu.HideAnimated();
                if (NowPlayingPopover != null && NowPlayingPopover.IsVisible) NowPlayingPopover.HideAnimated();
                if (WindowSwitcher != null && WindowSwitcher.IsVisible) WindowSwitcher.HideAnimated();
                if (BackgroundTasks != null && BackgroundTasks.IsVisible) BackgroundTasks.HideAnimated();
                if (DockFolderPopup != null && DockFolderPopup.IsVisible) DockFolderPopup.HideAnimated();
                if (DesktopStacks != null) DesktopStacks.CloseExpandedStack();
                QuickLook.ShowForPath(path);
            }
            catch { }
        }

        public void TriggerQuickLookFromActiveSurface()
        {
            try
            {
                if (QuickLookWindow.Active || (QuickLook != null && QuickLook.IsVisible))
                {
                    if (QuickLook != null) QuickLook.HideAnimated();
                    return;
                }
                if (_fullscreenUiHidden || Config == null || !Config.EnableQuickLookSpace) return;

                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero) return;

                string cls = NativeMethods.GetClassNameSafe(fg);

                string selectedPath = "";
                if (cls == "Progman" || cls == "WorkerW")
                {
                    selectedPath = DesktopOrganizer.GetSelectedDesktopFilePath();
                }
                else if (cls == "CabinetWClass" || cls == "ExploreWClass")
                {
                    selectedPath = QuickLookWindow.TryGetSelectedFileInExplorer(fg);
                }

                if (!string.IsNullOrEmpty(selectedPath))
                {
                    ShowQuickLook(selectedPath);
                }
            }
            catch { }
        }

        public void ToggleClipboardHistory()
        {
            if (Config != null && !Config.EnableClipboardHistory)
            {
                ShowOsd("note", "История буфера обмена отключена", -1.0);
                return;
            }
            if (ClipboardHistory == null)
            {
                ClipboardHistory = new ClipboardHistoryWindow();
                ClipboardHistory.StartListening();
            }
            if (ClipboardHistory.IsVisible)
            {
                ClipboardHistory.HideAnimated();
            }
            else
            {
                CloseAllPopups();
                ClipboardHistory.ToggleAnimated();
            }
        }

        public List<ClipboardHistoryItem> GetClipboardHistorySnapshot()
        {
            return (ClipboardHistory != null) ? ClipboardHistory.GetRecentItems() : new List<ClipboardHistoryItem>();
        }

        public void ToggleNightShift()
        {
            if (Config == null) return;
            Config.NightShiftEnabled = !Config.NightShiftEnabled;
            SaveConfig();
            ApplyNightShiftOverlay();
            if (ControlCenter != null && ControlCenter.IsVisible) ControlCenter.RefreshState();
            ShowOsd(Config.NightShiftEnabled ? "sun" : "moon", Config.NightShiftEnabled ? "Ночной свет Вкл" : "Ночной свет Выкл", -1.0);
        }

        public void SetNightShiftWarmth(double warmth01)
        {
            if (Config == null) return;
            if (double.IsNaN(warmth01) || double.IsInfinity(warmth01)) return;
            double clamped = warmth01;
            if (clamped < 0.1) clamped = 0.1;
            if (clamped > 1.0) clamped = 1.0;

            Config.NightShiftWarmth = clamped;
            if (Config.NightShiftEnabled)
            {
                ApplyNightShiftOverlay();
            }

            try
            {
                if (_nightShiftSaveTimer == null)
                {
                    _nightShiftSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                    _nightShiftSaveTimer.Tick += delegate
                    {
                        _nightShiftSaveTimer.Stop();
                        SaveConfig();
                    };
                }
                _nightShiftSaveTimer.Stop();
                _nightShiftSaveTimer.Start();
            }
            catch
            {
                SaveConfig();
            }
        }

        public void ToggleFocusMode()
        {
            if (Config == null) return;
            Config.FocusModeEnabled = !Config.FocusModeEnabled;
            SaveConfig();
            if (TopBar != null) TopBar.UpdateFocusIndicator();
            if (ControlCenter != null && ControlCenter.IsVisible) ControlCenter.RefreshState();
            ShowOsd("moon", Config.FocusModeEnabled ? "Фокус: Не беспокоить Вкл" : "Фокус: Не беспокоить Выкл", -1.0);
        }

    }

}
