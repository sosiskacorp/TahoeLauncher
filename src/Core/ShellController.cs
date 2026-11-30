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
    public class ShellController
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
        private readonly Dictionary<uint, string> _spaceProcNames = new Dictionary<uint, string>();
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
        private static readonly Brush _nightShiftTintBrush = CreateFrozenNightShiftBrush();

        private static Brush CreateFrozenNightShiftBrush()
        {
            SolidColorBrush b = new SolidColorBrush(Color.FromRgb(255, 206, 148));
            if (b.CanFreeze) b.Freeze();
            return b;
        }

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
            else if (!string.IsNullOrEmpty(exeDir) && (Directory.Exists(IOPath.Combine(exeDir, "icons_png")) || Directory.Exists(IOPath.Combine(exeDir, "icons"))))
            {
                BaseDir = exeDir;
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
                try
                {
                    if (File.Exists(ConfigPath))
                    {
                        string json = File.ReadAllText(ConfigPath, Encoding.UTF8);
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
                }
                catch { }

                Config = new LauncherConfig();
            }
        }

        public void SaveConfig()
        {
            lock (_configLock)
            {
                string tmp = ConfigPath + ".tmp";
                try
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    string json = FormatJson(ser.Serialize(Config));
                    File.WriteAllText(tmp, json, Encoding.UTF8);
                    if (File.Exists(ConfigPath))
                    {
                        File.Replace(tmp, ConfigPath, null, true);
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

        public void ResetDockToDefaults()
        {
            PopulateDefaultDockConfig();
            SaveConfig();
            RebuildDockItemsFromConfig();
        }

        public void RebuildDockItemsFromConfig()
        {
            DockItems.Clear();
            for (int i = 0; i < Config.PinnedDockItems.Count; i++)
            {
                DockItemConfig cfg = Config.PinnedDockItems[i];
                ImageSource customSrc = null;
                if (!cfg.IsSeparator && !string.IsNullOrEmpty(cfg.LaunchCommand) && cfg.LaunchCommand.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(cfg.IconFile) || cfg.IconFile == "finder.png")
                    {
                        string known = MapProcessToKnownIcon(IOPath.GetFileNameWithoutExtension(cfg.LaunchCommand));
                        if (known != null) cfg.IconFile = known;
                        else if (File.Exists(cfg.LaunchCommand)) customSrc = ExtractHighResIcon(cfg.LaunchCommand, 0);
                    }
                }
                DockItems.Add(new DockAppItem
                {
                    Id = cfg.Id ?? ("pin_" + i.ToString()),
                    Name = cfg.Name ?? "Приложение",
                    IconFile = cfg.IconFile ?? "finder.png",
                    CustomImageSource = customSrc,
                    LaunchCommand = cfg.LaunchCommand ?? "",
                    LaunchArgs = cfg.LaunchArgs ?? "",
                    ProcessNames = cfg.ProcessNames ?? new string[0],
                    IsPinned = true,
                    IsSeparator = cfg.IsSeparator,
                    IsTrash = cfg.IsTrash,
                    IsAppsLauncher = cfg.IsAppsLauncher,
                    IsDesktopFolder = cfg.IsDesktopFolder,
                    IsDownloadsFolder = cfg.IsDownloadsFolder,
                    IsExplorer = cfg.IsExplorer,
                    IsWindowSwitcher = cfg.IsWindowSwitcher,
                    CurrentSize = Config.DockIconSize,
                    TargetSize = Config.DockIconSize
                });
            }
            RefreshTrashIcon();
            if (Dock != null)
            {
                Dock.RebuildDockVisuals();
            }
        }

        public void RefreshTrashIcon()
        {
            try
            {
                if (DockItems == null) return;
                string targetTrashIcon = NativeMethods.IsTrashNotEmpty() ? "trash-full.png" : "trash.png";
                for (int i = 0; i < DockItems.Count; i++)
                {
                    DockAppItem item = DockItems[i];
                    if (item == null || !item.IsTrash) continue;
                    bool iconChanged = !string.Equals(item.IconFile, targetTrashIcon, StringComparison.OrdinalIgnoreCase);
                    bool needsSource = (item.IconImage != null && item.IconImage.Source == null);
                    if (iconChanged || needsSource)
                    {
                        item.IconFile = targetTrashIcon;
                        if (item.IconImage != null)
                        {
                            Image img = item.IconImage;
                            BitmapImage bmp = GetIcon(targetTrashIcon);
                            if (img.Dispatcher != null && !img.Dispatcher.CheckAccess())
                            {
                                img.Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    img.Source = bmp;
                                }));
                            }
                            else
                            {
                                img.Source = bmp;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        public bool IsAppPinnedInDock(string cmdOrTitle)
        {
            if (string.IsNullOrEmpty(cmdOrTitle)) return false;
            string exeName = IOPath.GetFileNameWithoutExtension(cmdOrTitle);
            for (int i = 0; i < Config.PinnedDockItems.Count; i++)
            {
                DockItemConfig c = Config.PinnedDockItems[i];
                if (c.IsSeparator) continue;
                if (string.Equals(c.Name, cmdOrTitle, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c.LaunchCommand, cmdOrTitle, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(exeName) && string.Equals(IOPath.GetFileNameWithoutExtension(c.LaunchCommand ?? ""), exeName, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }
            return false;
        }

        public void PinAppToDock(string title, string cmd, string args)
        {
            if (IsAppPinnedInDock(cmd) || IsAppPinnedInDock(title)) return;
            string exeBase = IOPath.GetFileNameWithoutExtension(cmd ?? title);
            string knownIcon = MapProcessToKnownIcon(exeBase) ?? "finder.png";

            int insertIdx = Config.PinnedDockItems.Count;
            for (int i = 0; i < Config.PinnedDockItems.Count; i++)
            {
                if (Config.PinnedDockItems[i].IsSeparator)
                {
                    insertIdx = i;
                    break;
                }
            }

            Config.PinnedDockItems.Insert(insertIdx, new DockItemConfig
            {
                Id = "pin_" + Guid.NewGuid().ToString("N").Substring(0, 6),
                Name = title,
                IconFile = knownIcon,
                LaunchCommand = cmd,
                LaunchArgs = args ?? "",
                ProcessNames = !string.IsNullOrEmpty(exeBase) ? new string[] { exeBase } : new string[0]
            });

            SaveConfig();
            RebuildDockItemsFromConfig();
        }

        public void UnpinAppFromDock(string cmdOrIdOrTitle)
        {
            if (string.IsNullOrEmpty(cmdOrIdOrTitle)) return;
            bool removed = false;
            for (int i = Config.PinnedDockItems.Count - 1; i >= 0; i--)
            {
                DockItemConfig c = Config.PinnedDockItems[i];
                if (c.IsSeparator || c.IsExplorer || c.IsAppsLauncher || c.IsTrash || c.IsDesktopFolder || c.IsDownloadsFolder) continue;
                if (!string.IsNullOrEmpty(c.Id) && string.Equals(c.Id, cmdOrIdOrTitle, StringComparison.OrdinalIgnoreCase))
                {
                    Config.PinnedDockItems.RemoveAt(i);
                    removed = true;
                    break;
                }
            }
            if (!removed)
            {
                for (int i = Config.PinnedDockItems.Count - 1; i >= 0; i--)
                {
                    DockItemConfig c = Config.PinnedDockItems[i];
                    if (c.IsSeparator || c.IsExplorer || c.IsAppsLauncher || c.IsTrash || c.IsDesktopFolder || c.IsDownloadsFolder) continue;
                    if (string.Equals(c.Name, cmdOrIdOrTitle, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrEmpty(c.LaunchCommand) &&
                         string.Equals(c.LaunchCommand, cmdOrIdOrTitle, StringComparison.OrdinalIgnoreCase)))
                    {
                        Config.PinnedDockItems.RemoveAt(i);
                        break;
                    }
                }
            }
            SaveConfig();
            RebuildDockItemsFromConfig();
        }

        public void MovePinnedDockItem(string id, int delta)
        {
            int idx = -1;
            int sepIdx = Config.PinnedDockItems.Count;
            for (int i = 0; i < Config.PinnedDockItems.Count; i++)
            {
                if (Config.PinnedDockItems[i].IsSeparator && sepIdx == Config.PinnedDockItems.Count)
                    sepIdx = i;
                if (string.Equals(Config.PinnedDockItems[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    idx = i;
            }
            if (idx < 0) return;
            int minIdx = (Config.PinnedDockItems.Count > 0 && Config.PinnedDockItems[0].IsExplorer) ? 1 : 0;
            int targetIdx = idx + delta;
            if (targetIdx < minIdx || targetIdx >= sepIdx) return;

            DockItemConfig item = Config.PinnedDockItems[idx];
            Config.PinnedDockItems.RemoveAt(idx);
            Config.PinnedDockItems.Insert(targetIdx, item);
            SaveConfig();
            RebuildDockItemsFromConfig();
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
            try
            {
                string stdout;
                int exitCode;
                return NativeMethods.RunHiddenProcess(
                    "schtasks.exe",
                    "/Query /TN \"TahoeLauncherAdmin\"",
                    3000,
                    out stdout,
                    out exitCode) && exitCode == 0;
            }
            catch { return false; }
        }

        public bool SetElevatedAutostartEnabled(bool enable)
        {
            try
            {
                string stdout;
                int exitCode;
                if (enable)
                {
                    if (!NativeMethods.IsCurrentProcessElevated()) return false;
                    string exePath = Assembly.GetExecutingAssembly().Location;
                    string taskArgs = "/Create /TN \"TahoeLauncherAdmin\" /TR \"\\\"" + exePath + "\\\"\" /SC ONLOGON /RL HIGHEST /F";
                    if (!NativeMethods.RunHiddenProcess("schtasks.exe", taskArgs, 5000, out stdout, out exitCode) || exitCode != 0)
                    {
                        return false;
                    }
                    try
                    {
                        using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                        {
                            if (rk != null)
                            {
                                rk.DeleteValue("macOS_Tahoe_Apply", false);
                                rk.DeleteValue("TahoeLauncher", false);
                            }
                        }
                    }
                    catch { }
                    return true;
                }
                else
                {
                    NativeMethods.RunHiddenProcess("schtasks.exe", "/Delete /TN \"TahoeLauncherAdmin\" /F", 5000, out stdout, out exitCode);
                    return true;
                }
            }
            catch { return false; }
        }

        public bool IsAutostartEnabled()
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    if (rk != null)
                    {
                        object v = rk.GetValue("macOS_Tahoe_Apply");
                        object v2 = rk.GetValue("TahoeLauncher");
                        if (v != null || v2 != null) return true;
                    }
                }
            }
            catch { }
            return IsElevatedAutostartEnabled();
        }

        public void SetAutostartEnabled(bool enable)
        {
            if (enable && NativeMethods.IsCurrentProcessElevated())
            {
                if (SetElevatedAutostartEnabled(true)) return;
            }
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (rk != null)
                    {
                        rk.DeleteValue("macOS_Tahoe_Apply", false);
                        if (enable)
                        {
                            string exePath = Assembly.GetExecutingAssembly().Location;
                            rk.SetValue("TahoeLauncher", "\"" + exePath + "\"");
                        }
                        else
                        {
                            rk.DeleteValue("TahoeLauncher", false);
                        }
                    }
                }
            }
            catch { }
            if (!enable && NativeMethods.IsCurrentProcessElevated())
            {
                SetElevatedAutostartEnabled(false);
            }
        }

        private static BitmapSource ConvertHIconToCheckedBitmap(IntPtr hIcon, out bool hasContent, out bool isSmallPadded)
        {
            hasContent = false;
            isSmallPadded = false;
            if (hIcon == IntPtr.Zero) return null;
            try
            {
                BitmapSource src = Imaging.CreateBitmapSourceFromHIcon(
                    hIcon,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                if (src == null) return null;

                BitmapSource bgra = src;
                if (bgra.Format != PixelFormats.Bgra32 && bgra.Format != PixelFormats.Pbgra32)
                {
                    bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
                }

                int w = bgra.PixelWidth;
                int h = bgra.PixelHeight;
                if (w <= 0 || h <= 0) return null;

                int stride = w * 4;
                byte[] pixels = new byte[h * stride];
                bgra.CopyPixels(pixels, stride, 0);

                int minX = w;
                int minY = h;
                int maxX = -1;
                int maxY = -1;
                for (int y = 0; y < h; y++)
                {
                    int rowOffset = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        byte alpha = pixels[rowOffset + (x * 4) + 3];
                        if (alpha > 10)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }

                if (maxX < 0 || maxY < 0)
                {
                    return null;
                }

                hasContent = true;
                if (w >= 128 && h >= 128)
                {
                    int contentW = maxX - minX + 1;
                    int contentH = maxY - minY + 1;
                    // Windows SHIL_JUMBO (256x256) pads legacy 16/32/48px icons into top-left or center box.
                    if ((maxX < 76 && maxY < 76) || (contentW <= 68 && contentH <= 68))
                    {
                        isSmallPadded = true;
                    }
                }

                if (!src.IsFrozen) src.Freeze();
                return src;
            }
            catch
            {
                return null;
            }
        }

        private static BitmapSource TryExtractFromShellImageList(int sysIconIndex, int shilSize, out bool isSmallPadded)
        {
            isSmallPadded = false;
            NativeMethods.IImageList imgList = null;
            IntPtr hIcon = IntPtr.Zero;
            try
            {
                Guid iid = NativeMethods.IID_IImageList;
                int hr = NativeMethods.SHGetImageList(shilSize, ref iid, out imgList);
                if (hr == 0 && imgList != null)
                {
                    hr = imgList.GetIcon(sysIconIndex, NativeMethods.ILD_TRANSPARENT, out hIcon);
                    if (hr == 0 && hIcon != IntPtr.Zero)
                    {
                        bool hasContent;
                        BitmapSource bmp = ConvertHIconToCheckedBitmap(hIcon, out hasContent, out isSmallPadded);
                        if (bmp != null && hasContent)
                        {
                            return bmp;
                        }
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

        public ImageSource ExtractHighResIcon(string filePath, int iconIndex)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return null;
            string cacheKey = filePath + ":" + iconIndex.ToString(CultureInfo.InvariantCulture);
            lock (_iconLock)
            {
                ImageSource cached;
                if (_exeIconCache.TryGetValue(cacheKey, out cached)) return cached;
            }

            BitmapSource paddedFallback = null;

            // 1. Try SHDefExtractIconW(..., 256) first
            IntPtr hLarge = IntPtr.Zero;
            IntPtr hSmall = IntPtr.Zero;
            try
            {
                int hr = NativeMethods.SHDefExtractIconW(filePath, iconIndex, 0, out hLarge, out hSmall, 256);
                if (hr == 0 && hLarge != IntPtr.Zero)
                {
                    bool hasContent;
                    bool isSmallPadded;
                    BitmapSource src = ConvertHIconToCheckedBitmap(hLarge, out hasContent, out isSmallPadded);
                    if (src != null && hasContent)
                    {
                        if (!isSmallPadded)
                        {
                            lock (_iconLock) { _exeIconCache[cacheKey] = src; }
                            return src;
                        }
                        paddedFallback = src;
                    }
                }
            }
            catch { }
            finally
            {
                if (hSmall != IntPtr.Zero) try { NativeMethods.DestroyIcon(hSmall); } catch { }
                if (hLarge != IntPtr.Zero) try { NativeMethods.DestroyIcon(hLarge); } catch { }
            }

            // 2. Try SHGetFileInfo(SHGFI_SYSICONINDEX) + SHGetImageList(SHIL_JUMBO -> SHIL_EXTRALARGE)
            try
            {
                NativeMethods.SHFILEINFO shfi = new NativeMethods.SHFILEINFO();
                IntPtr res = NativeMethods.SHGetFileInfo(
                    filePath,
                    0,
                    ref shfi,
                    (uint)Marshal.SizeOf(typeof(NativeMethods.SHFILEINFO)),
                    NativeMethods.SHGFI_SYSICONINDEX);
                if (shfi.hIcon != IntPtr.Zero)
                {
                    try { NativeMethods.DestroyIcon(shfi.hIcon); } catch { }
                }
                if (res != IntPtr.Zero && shfi.iIcon >= 0)
                {
                    bool jumboPadded;
                    BitmapSource jumbo = TryExtractFromShellImageList(shfi.iIcon, NativeMethods.SHIL_JUMBO, out jumboPadded);
                    if (jumbo != null && !jumboPadded)
                    {
                        lock (_iconLock) { _exeIconCache[cacheKey] = jumbo; }
                        return jumbo;
                    }
                    if (paddedFallback == null && jumbo != null) paddedFallback = jumbo;

                    bool extraPadded;
                    BitmapSource extraLarge = TryExtractFromShellImageList(shfi.iIcon, NativeMethods.SHIL_EXTRALARGE, out extraPadded);
                    if (extraLarge != null)
                    {
                        lock (_iconLock) { _exeIconCache[cacheKey] = extraLarge; }
                        return extraLarge;
                    }
                }
            }
            catch { }

            // 3. Fallback to ExtractAssociatedIcon
            try
            {
                using (System.Drawing.Icon ico = System.Drawing.Icon.ExtractAssociatedIcon(filePath))
                {
                    if (ico != null)
                    {
                        ImageSource src = Imaging.CreateBitmapSourceFromHIcon(
                            ico.Handle,
                            Int32Rect.Empty,
                            BitmapSizeOptions.FromEmptyOptions());
                        if (!src.IsFrozen) src.Freeze();
                        lock (_iconLock) { _exeIconCache[cacheKey] = src; }
                        return src;
                    }
                }
            }
            catch { }

            if (paddedFallback != null)
            {
                lock (_iconLock) { _exeIconCache[cacheKey] = paddedFallback; }
                return paddedFallback;
            }

            return null;
        }

        public ImageSource ResolveDynamicIcon(string procName, uint pid)
        {
            string mapped = MapProcessToKnownIcon(procName);
            if (mapped != null)
            {
                return GetIcon(mapped);
            }

            if (!string.IsNullOrEmpty(procName))
            {
                lock (_iconLock)
                {
                    ImageSource cached;
                    if (_exeIconCache.TryGetValue(procName, out cached)) return cached;
                }
            }

            try
            {
                string exePath = NativeMethods.GetProcessImagePathSafe(pid);
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    ImageSource src = ExtractHighResIcon(exePath, 0);
                    if (src != null)
                    {
                        if (!string.IsNullOrEmpty(procName))
                        {
                            lock (_iconLock)
                            {
                                if (_exeIconCache.Count > 256) _exeIconCache.Clear();
                                _exeIconCache[procName] = src;
                            }
                        }
                        return src;
                    }
                }
            }
            catch { }

            return GetIcon("finder.png");
        }

        public static string MapProcessToKnownIcon(string pn)
        {
            if (string.IsNullOrEmpty(pn)) return null;
            pn = pn.Trim();
            if (pn.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                pn = pn.Substring(0, pn.Length - 4);
            }
            if (string.IsNullOrEmpty(pn)) return null;

            // Browsers
            if (string.Equals(pn, "chrome", StringComparison.OrdinalIgnoreCase)) return "chrome.png";
            if (string.Equals(pn, "msedge", StringComparison.OrdinalIgnoreCase)) return "edge.png";

            // AI & Editors / IDEs
            if (string.Equals(pn, "Antigravity", StringComparison.OrdinalIgnoreCase)) return "antigravity.png";
            if (string.Equals(pn, "OpenCode", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "opencode-cli", StringComparison.OrdinalIgnoreCase)) return "opencode.png";
            if (string.Equals(pn, "Code", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Code - Insiders", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Cursor", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Windsurf", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "rider64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "pycharm64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "idea64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "clion64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "webstorm64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "goland64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "datagrip64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "devenv", StringComparison.OrdinalIgnoreCase)) return "vscode.png";

            // Terminal & Shells
            if (string.Equals(pn, "WindowsTerminal", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "terminal", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "wt", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "powershell", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "pwsh", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "cmd", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "conhost", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "alacritty", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "wezterm-gui", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "mintty", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "tabby", StringComparison.OrdinalIgnoreCase)) return "terminal.png";

            // Messengers & Communication
            if (string.Equals(pn, "iMe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Telegram", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "AyuGram", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Kotatogram", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Unigram", StringComparison.OrdinalIgnoreCase)) return "telegram.png";
            if (string.Equals(pn, "Discord", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "DiscordCanary", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "DiscordPTB", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Vesktop", StringComparison.OrdinalIgnoreCase)) return "discord.png";

            // Media & Music
            if (string.Equals(pn, "Spotify", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "YandexMusic", StringComparison.OrdinalIgnoreCase) ||
                pn.IndexOf("Яндекс Музыка", StringComparison.OrdinalIgnoreCase) >= 0 ||
                string.Equals(pn, "AppleMusic", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Music.UI", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "foobar2000", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "AIMP", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "itunes", StringComparison.OrdinalIgnoreCase)) return "music.png";
            if (string.Equals(pn, "vlc", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "mpv", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "mpc-hc64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "PotPlayerMini64", StringComparison.OrdinalIgnoreCase)) return "vlc.png";

            // Photos & Preview / Snipping / PDF
            if (string.Equals(pn, "Photos", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Microsoft.Photos", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "PhotosApp", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "mspaint", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "paintdotnet", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "irfanview", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "i_view64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "xnviewmp", StringComparison.OrdinalIgnoreCase)) return "photos.png";
            if (string.Equals(pn, "SnippingTool", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "ScreenSketch", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "ScreenClippingHost", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "ShareX", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "flameshot", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Acrobat", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "AcroRd32", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "FoxitPDFReader", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "SumatraPDF", StringComparison.OrdinalIgnoreCase)) return "preview.png";

            // System & Utilities
            if (string.Equals(pn, "SystemSettings", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "control", StringComparison.OrdinalIgnoreCase)) return "settings.png";
            if (string.Equals(pn, "Taskmgr", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "perfmon", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "resmon", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "procexp64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "ProcessHacker", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "SystemInformer", StringComparison.OrdinalIgnoreCase)) return "activity-monitor.png";
            if (string.Equals(pn, "CalculatorApp", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "calc", StringComparison.OrdinalIgnoreCase) ||
                pn.IndexOf("calc", StringComparison.OrdinalIgnoreCase) >= 0) return "calculator.png";
            if (string.Equals(pn, "WinRAR", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "7zFM", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "7zG", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Bandizip", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "peazip", StringComparison.OrdinalIgnoreCase)) return "archive.png";
            if (string.Equals(pn, "wallpaper32", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "wallpaper64", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "lively", StringComparison.OrdinalIgnoreCase)) return "wallpaper.png";

            // Notes, Calendar & Office
            if (string.Equals(pn, "notepad", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "notepad++", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Obsidian", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Notion", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "OneNote", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "ONENOTE", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Joplin", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Logseq", StringComparison.OrdinalIgnoreCase)) return "notes.png";
            if (string.Equals(pn, "olk", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "HxCalendar", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "HxCalendarAppImm", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "OUTLOOK", StringComparison.OrdinalIgnoreCase)) return "calendar.png";
            if (string.Equals(pn, "WINWORD", StringComparison.OrdinalIgnoreCase)) return "word.png";
            if (string.Equals(pn, "EXCEL", StringComparison.OrdinalIgnoreCase)) return "excel.png";
            if (string.Equals(pn, "POWERPNT", StringComparison.OrdinalIgnoreCase)) return "powerpoint.png";

            // DevOps & Databases & GPU
            if (string.Equals(pn, "Docker Desktop", StringComparison.OrdinalIgnoreCase)) return "docker.png";
            if (string.Equals(pn, "dbeaver", StringComparison.OrdinalIgnoreCase)) return "dbeaver.png";
            if (string.Equals(pn, "NVIDIA App", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "nvcontainer", StringComparison.OrdinalIgnoreCase)) return "nvidia.png";

            // Remote Desktop, Passwords, VPN
            if (string.Equals(pn, "AnyDesk", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "RustDesk", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "TeamViewer", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "mstsc", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "parsec", StringComparison.OrdinalIgnoreCase)) return "anydesk.png";
            if (string.Equals(pn, "KeePass", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "KeePassXC", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Bitwarden", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "1Password", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "LastPass", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "ProtonPass", StringComparison.OrdinalIgnoreCase)) return "passwords.png";
            if (string.Equals(pn, "WireGuard", StringComparison.OrdinalIgnoreCase) ||
                pn.StartsWith("Amnezia", StringComparison.OrdinalIgnoreCase) ||
                pn.StartsWith("AG_", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "tailscale", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "tailscale-ipn", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Hiddify", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "HiddifyNext", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "v2rayN", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Outline", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "openvpn-gui", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "nekoray", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "nekobox", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Clash Verge", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "clash-verge", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "ProtonVPN", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "NordVPN", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Windscribe", StringComparison.OrdinalIgnoreCase)) return "vpn.png";

            // Games & Launchers
            if (string.Equals(pn, "steam", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "steamwebhelper", StringComparison.OrdinalIgnoreCase)) return "steam.png";
            if (string.Equals(pn, "Minecraft", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "MinecraftLauncher", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "javaw", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "java", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "TLauncher", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "PrismLauncher", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Modrinth App", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "MultiMC", StringComparison.OrdinalIgnoreCase)) return "minecraft.png";
            if (string.Equals(pn, "EpicGamesLauncher", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Battle.net", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "RiotClient", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "RiotClientServices", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "RiotClientUx", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "FortniteClient-Win64-Shipping", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "EADesktop", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "upc", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "GOG Galaxy", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(pn, "Playnite.DesktopApp", StringComparison.OrdinalIgnoreCase)) return "games.png";

            return null;
        }

        public static string ClassifyAppCategory(string title, string cmd, bool isGameShortcut)
        {
            if (isGameShortcut) return "Игры";
            string s = ((title ?? "") + " " + (cmd ?? "")).ToLowerInvariant();
            if (s.IndexOf("steam") >= 0 || s.IndexOf("epic games") >= 0 || s.IndexOf("minecraft") >= 0 ||
                s.IndexOf("curseforge") >= 0 || s.IndexOf("plutonium") >= 0 || s.IndexOf("vortex") >= 0 ||
                s.IndexOf("rockstar") >= 0 || s.IndexOf("riot") >= 0 || s.IndexOf("игры") >= 0 ||
                s.IndexOf("games") >= 0 || s.IndexOf("sidequest") >= 0 || s.IndexOf("rpcs3") >= 0)
            {
                return "Игры";
            }
            if (s.IndexOf("code") >= 0 || s.IndexOf("antigravity") >= 0 || s.IndexOf("opencode") >= 0 ||
                s.IndexOf("docker") >= 0 || s.IndexOf("dbeaver") >= 0 || s.IndexOf("git") >= 0 ||
                s.IndexOf("putty") >= 0 || s.IndexOf("winscp") >= 0 || s.IndexOf("filezilla") >= 0 ||
                s.IndexOf("npcap") >= 0 || s.IndexOf("wireshark") >= 0 || s.IndexOf("fiddler") >= 0 ||
                s.IndexOf("postman") >= 0 || s.IndexOf("терминал") >= 0 || s.IndexOf("wt.exe") >= 0 ||
                s.IndexOf("studio") >= 0 || s.IndexOf("vmware") >= 0 || s.IndexOf("virtualbox") >= 0 ||
                s.IndexOf("adb") >= 0 || s.IndexOf("sdk") >= 0)
            {
                return "Разработка";
            }
            if (s.IndexOf("chrome") >= 0 || s.IndexOf("edge") >= 0 || s.IndexOf("firefox") >= 0 ||
                s.IndexOf("browser") >= 0 || s.IndexOf("браузер") >= 0 || s.IndexOf("ime") >= 0 ||
                s.IndexOf("telegram") >= 0 || s.IndexOf("discord") >= 0 || s.IndexOf("vpn") >= 0 ||
                s.IndexOf("anydesk") >= 0 || s.IndexOf("rustdesk") >= 0 || s.IndexOf("teamviewer") >= 0 ||
                s.IndexOf("qbittorrent") >= 0 || s.IndexOf("torrserver") >= 0 || s.IndexOf("zoom") >= 0 ||
                s.IndexOf("skype") >= 0)
            {
                return "Интернет";
            }
            if (s.IndexOf("музыка") >= 0 || s.IndexOf("music") >= 0 || s.IndexOf("spotify") >= 0 ||
                s.IndexOf("vlc") >= 0 || s.IndexOf("obs") >= 0 || s.IndexOf("word") >= 0 ||
                s.IndexOf("excel") >= 0 || s.IndexOf("powerpoint") >= 0 || s.IndexOf("acrobat") >= 0 ||
                s.IndexOf("paint") >= 0 || s.IndexOf("photoshop") >= 0 || s.IndexOf("blender") >= 0 ||
                s.IndexOf("audacity") >= 0 || s.IndexOf("handbrake") >= 0 || s.IndexOf("kdenlive") >= 0)
            {
                return "Медиа и Офис";
            }
            if (s.IndexOf("проводник") >= 0 || s.IndexOf("параметры") >= 0 || s.IndexOf("диспетчер") >= 0 ||
                s.IndexOf("калькулятор") >= 0 || s.IndexOf("блокнот") >= 0 || s.IndexOf("winrar") >= 0 ||
                s.IndexOf("7-zip") >= 0 || s.IndexOf("ccleaner") >= 0 || s.IndexOf("treesize") >= 0 ||
                s.IndexOf("cpu-z") >= 0 || s.IndexOf("gpu-z") >= 0 || s.IndexOf("hwmonitor") >= 0 ||
                s.IndexOf("aida64") >= 0 || s.IndexOf("rufus") >= 0 || s.IndexOf("nvidia") >= 0)
            {
                return "Система";
            }
            return "Программы";
        }

        private static void ResolveShortcutFile(string lnkPath, out string target, out string args, out string iconPath, out int iconIndex)
        {
            target = "";
            args = "";
            iconPath = "";
            iconIndex = 0;
            NativeMethods.ShellLink link = null;
            try
            {
                link = new NativeMethods.ShellLink();
                ((IPersistFile)link).Load(lnkPath, 0);
                NativeMethods.IShellLinkW sl = (NativeMethods.IShellLinkW)link;
                StringBuilder sbPath = new StringBuilder(512);
                sl.GetPath(sbPath, sbPath.Capacity, IntPtr.Zero, 0);
                target = sbPath.ToString();
                StringBuilder sbArgs = new StringBuilder(512);
                sl.GetArguments(sbArgs, sbArgs.Capacity);
                args = sbArgs.ToString();
                StringBuilder sbIcon = new StringBuilder(512);
                sl.GetIconLocation(sbIcon, sbIcon.Capacity, out iconIndex);
                iconPath = sbIcon.ToString();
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

        private void SetupCatalogWatchers()
        {
            _catalogDebounceTimer = new DispatcherTimer();
            _catalogDebounceTimer.Interval = TimeSpan.FromMilliseconds(600);
            _catalogDebounceTimer.Tick += delegate
            {
                _catalogDebounceTimer.Stop();
                RefreshInstalledAppsAsync(true);
            };

            string[] watchDirs = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            };

            foreach (string dir in watchDirs)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                try
                {
                    FileSystemWatcher fsw = new FileSystemWatcher(dir);
                    fsw.IncludeSubdirectories = true;
                    fsw.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite;
                    FileSystemEventHandler onFsChange = delegate(object s, FileSystemEventArgs e)
                    {
                        if (Application.Current != null && !Application.Current.Dispatcher.HasShutdownStarted)
                        {
                            Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                            {
                                _catalogDebounceTimer.Stop();
                                _catalogDebounceTimer.Start();
                            }));
                        }
                    };
                    RenamedEventHandler onFsRename = delegate(object s, RenamedEventArgs e)
                    {
                        if (Application.Current != null && !Application.Current.Dispatcher.HasShutdownStarted)
                        {
                            Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                            {
                                _catalogDebounceTimer.Stop();
                                _catalogDebounceTimer.Start();
                            }));
                        }
                    };
                    fsw.Created += onFsChange;
                    fsw.Deleted += onFsChange;
                    fsw.Changed += onFsChange;
                    fsw.Renamed += onFsRename;
                    fsw.EnableRaisingEvents = true;
                    _catalogWatchers.Add(fsw);
                }
                catch { }
            }

            _catalogVerifyTimer = new DispatcherTimer();
            _catalogVerifyTimer.Interval = TimeSpan.FromSeconds(120); // 2 min fallback, FileSystemWatcher handles live updates
            _catalogVerifyTimer.Tick += delegate
            {
                RefreshInstalledAppsAsync(true);
            };
            _catalogVerifyTimer.Start();
        }

        public void RefreshInstalledAppsAsync(bool notifyLaunchpad)
        {
            if (Interlocked.CompareExchange(ref _catalogRefreshing, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string newFp;
                    List<AppCatalogEntry> list = BuildInstalledAppsCatalog(out newFp);
                    if (list == null) return;

                    Dispatcher ui = Application.Current != null ? Application.Current.Dispatcher : null;
                    if (ui != null && !ui.HasShutdownStarted)
                    {
                        ui.BeginInvoke(new Action(delegate
                        {
                            if (newFp != _lastCatalogFingerprint)
                            {
                                _lastCatalogFingerprint = newFp;
                                InstalledApps = list;
                                if (notifyLaunchpad && Launchpad != null && Launchpad.IsVisible)
                                {
                                    Launchpad.OnCatalogUpdated();
                                }
                            }
                        }));
                    }
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref _catalogRefreshing, 0);
                }
            });
        }

        public bool RefreshInstalledApps()
        {
            string newFp;
            List<AppCatalogEntry> list = BuildInstalledAppsCatalog(out newFp);
            if (list != null && newFp != _lastCatalogFingerprint)
            {
                _lastCatalogFingerprint = newFp;
                InstalledApps = list;
                return true;
            }
            return false;
        }

        private List<AppCatalogEntry> BuildInstalledAppsCatalog(out string newFingerprint)
        {
            newFingerprint = _lastCatalogFingerprint;
            try
            {
                List<AppCatalogEntry> list = new List<AppCatalogEntry>();
                HashSet<string> seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> hiddenSet = new HashSet<string>(Config != null && Config.HiddenApps != null ? Config.HiddenApps : new List<string>(), StringComparer.OrdinalIgnoreCase);

                // 1. Core System Apps
                AddCoreApp(list, seenNames, hiddenSet, "Проводник", "explorer.exe", "", "finder.png", "Система");
                AddCoreApp(list, seenNames, hiddenSet, "Параметры", "explorer.exe", "ms-settings:", "settings.png", "Система");
                AddCoreApp(list, seenNames, hiddenSet, "Терминал", "wt.exe", "", "terminal.png", "Разработка");
                AddCoreApp(list, seenNames, hiddenSet, "Диспетчер задач", "taskmgr.exe", "", "activity-monitor.png", "Система");
                AddCoreApp(list, seenNames, hiddenSet, "Калькулятор", "calc.exe", "", "calculator.png", "Система");
                AddCoreApp(list, seenNames, hiddenSet, "Блокнот", "notepad.exe", "", "notes.png", "Система");

                // 2. Custom user-added apps from config.json
                if (Config != null && Config.CustomApps != null)
                {
                    for (int i = 0; i < Config.CustomApps.Count; i++)
                    {
                        CustomAppConfig ca = Config.CustomApps[i];
                        if (ca == null || string.IsNullOrEmpty(ca.Title) || string.IsNullOrEmpty(ca.Cmd)) continue;
                        if (hiddenSet.Contains(ca.Title) || seenNames.Contains(ca.Title)) continue;
                        seenNames.Add(ca.Title);
                        ImageSource ico = File.Exists(ca.Cmd) ? ExtractHighResIcon(ca.Cmd, 0) : null;
                        if (ico == null) ico = GetIcon("finder.png");
                        list.Add(new AppCatalogEntry
                        {
                            Title = ca.Title,
                            Cmd = ca.Cmd,
                            Args = ca.Args ?? "",
                            VerifyPath = ca.Cmd,
                            Category = !string.IsNullOrEmpty(ca.Category) ? ca.Category : ClassifyAppCategory(ca.Title, ca.Cmd, false),
                            IconSource = ico
                        });
                    }
                }

                // 3. Discover installed applications from Start Menu & Desktop
                List<string> lnkFiles = new List<string>();
                string commonStart = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
                string userStart = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

                if (!string.IsNullOrEmpty(userStart) && Directory.Exists(userStart))
                {
                    try { lnkFiles.AddRange(Directory.GetFiles(userStart, "*.lnk", SearchOption.AllDirectories)); } catch { }
                }
                if (!string.IsNullOrEmpty(commonStart) && Directory.Exists(commonStart))
                {
                    try { lnkFiles.AddRange(Directory.GetFiles(commonStart, "*.lnk", SearchOption.AllDirectories)); } catch { }
                }
                if (!string.IsNullOrEmpty(desktop) && Directory.Exists(desktop))
                {
                    try { lnkFiles.AddRange(Directory.GetFiles(desktop, "*.lnk", SearchOption.TopDirectoryOnly)); } catch { }
                    string[] deskSubfolders = new string[] { "Программы", "Игры" };
                    for (int i = 0; i < deskSubfolders.Length; i++)
                    {
                        string subDir = IOPath.Combine(desktop, deskSubfolders[i]);
                        if (Directory.Exists(subDir))
                        {
                            try { lnkFiles.AddRange(Directory.GetFiles(subDir, "*.lnk", SearchOption.TopDirectoryOnly)); } catch { }
                        }
                    }
                }

                string[] blacklistedFolders = new string[]
                {
                    "\\Administrative Tools\\", "\\System Tools\\", "\\Accessibility\\", "\\Accessories\\", "\\Startup\\",
                    "\\Windows Kits\\", "\\Visual Studio\\", "\\Visual Studio 2026\\", "\\Windows PowerShell\\",
                    "\\LibUSB-Win32\\", "\\x264vfw\\", "\\Java\\", "\\Node.js\\", "\\Python ", "\\SP Driver\\",
                    "\\Nefarius Software Solutions\\", "\\OpenVPN\\Shortcuts\\", "\\OpenVPN\\Utilities\\",
                    "\\Средства Microsoft Office\\", "\\Kernel stuff\\", "\\Trackers\\", "\\Seelen\\"
                };

                string[] blacklistedKeywords = new string[]
                {
                    "uninstall", "unins0", "uninst", "деинсталл", "удаление", "удалить", "setup", "install",
                    "msiexec", "rundll32", "help", "manual", "readme", "license", "website", "documentation",
                    "release notes", "справка", "руководство", "что нового", "написать", "reset ", "skinned",
                    "tutorial", "wizard", "configure", "update", "about ", "reload ", "stackbuilder", "pg_ctl",
                    "linguist", "acrodist", "wslsettings", "wsl.exe", "cmd.exe", "powershell", "ceregreset",
                    "kernelmodule", "pageant", "psftp", "puttygen", "appverif", "appcertui", "setlang", "msoev",
                    "ptm6500pushscan", "overwolflauncher", "administrative tools", "control.exe",
                    "(32-bit)", "(64-bit sse4-avx2)", "(x86)", "(wow)", "saves", "samples", "удаленного сканирования"
                };

                List<AppCatalogEntry> discovered = new List<AppCatalogEntry>();

                for (int i = 0; i < lnkFiles.Count; i++)
                {
                    string lnk = lnkFiles[i];
                    bool skipFolder = false;
                    for (int f = 0; f < blacklistedFolders.Length; f++)
                    {
                        if (lnk.IndexOf(blacklistedFolders[f], StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            skipFolder = true;
                            break;
                        }
                    }
                    if (skipFolder) continue;

                    string target, args, iconLoc;
                    int iconIdx;
                    ResolveShortcutFile(lnk, out target, out args, out iconLoc, out iconIdx);

                    if (string.IsNullOrEmpty(target) || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!File.Exists(target))
                        continue;

                    string rawName = IOPath.GetFileNameWithoutExtension(lnk);
                    string exeName = IOPath.GetFileName(target);
                    string combined = (rawName + " " + exeName).ToLowerInvariant();

                    bool skipWord = false;
                    for (int w = 0; w < blacklistedKeywords.Length; w++)
                    {
                        string kw = blacklistedKeywords[w];
                        if (combined.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (kw == "overwolflauncher" && string.Equals(rawName, "CurseForge", StringComparison.OrdinalIgnoreCase))
                                continue;
                            skipWord = true;
                            break;
                        }
                    }
                    if (skipWord) continue;

                    string cleanName = Regex.Replace(rawName, @"\s*\((64|32)-?bit\)\s*", "", RegexOptions.IgnoreCase);
                    cleanName = Regex.Replace(cleanName, @"(\.exe)?\s*[-—]\s*ярлык$", "", RegexOptions.IgnoreCase).Trim();
                    if (string.Equals(cleanName, "TorrServer-windows-amd64", StringComparison.OrdinalIgnoreCase))
                        cleanName = "TorrServer";
                    else if (string.Equals(cleanName, "Hалогоплательщик ЮЛ", StringComparison.OrdinalIgnoreCase))
                        cleanName = "Налогоплательщик ЮЛ";
                    else if (cleanName.StartsWith("Приложение сканирования Pantum", StringComparison.OrdinalIgnoreCase))
                        cleanName = "Pantum Сканер";

                    if (hiddenSet.Contains(cleanName) || seenTargets.Contains(target) || seenNames.Contains(cleanName))
                        continue;

                    seenTargets.Add(target);
                    seenNames.Add(cleanName);

                    ImageSource iconSrc = null;
                    string exeBase = IOPath.GetFileNameWithoutExtension(target);
                    string knownPng = MapProcessToKnownIcon(exeBase);
                    if (knownPng != null)
                    {
                        iconSrc = GetIcon(knownPng);
                    }
                    if (iconSrc == null && !string.IsNullOrEmpty(iconLoc) && File.Exists(iconLoc))
                    {
                        iconSrc = ExtractHighResIcon(iconLoc, iconIdx);
                    }
                    if (iconSrc == null)
                    {
                        iconSrc = ExtractHighResIcon(target, 0);
                    }
                    if (iconSrc == null)
                    {
                        iconSrc = GetIcon("finder.png");
                    }

                    bool inGamesFolder = lnk.IndexOf("\\Игры\\", StringComparison.OrdinalIgnoreCase) >= 0;

                    discovered.Add(new AppCatalogEntry
                    {
                        Title = cleanName,
                        Cmd = target,
                        Args = args,
                        VerifyPath = target,
                        Category = ClassifyAppCategory(cleanName, target, inGamesFolder),
                        IconSource = iconSrc
                    });
                }

                // 4. Scan Steam / Epic Games .url shortcuts in Desktop & Desktop\Игры
                List<string> urlFiles = new List<string>();
                if (!string.IsNullOrEmpty(desktop) && Directory.Exists(desktop))
                {
                    try { urlFiles.AddRange(Directory.GetFiles(desktop, "*.url", SearchOption.TopDirectoryOnly)); } catch { }
                    string gamesDir = IOPath.Combine(desktop, "Игры");
                    if (Directory.Exists(gamesDir))
                    {
                        try { urlFiles.AddRange(Directory.GetFiles(gamesDir, "*.url", SearchOption.TopDirectoryOnly)); } catch { }
                    }
                }

                for (int i = 0; i < urlFiles.Count; i++)
                {
                    string urlFile = urlFiles[i];
                    string gameName = IOPath.GetFileNameWithoutExtension(urlFile).Trim();
                    if (hiddenSet.Contains(gameName) || seenNames.Contains(gameName)) continue;

                    string launchUrl = "";
                    string iconFile = "";
                    int iconIdx = 0;
                    try
                    {
                        string[] lines = File.ReadAllLines(urlFile);
                        for (int l = 0; l < lines.Length; l++)
                        {
                            string line = lines[l].Trim();
                            if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                                launchUrl = line.Substring(4).Trim();
                            else if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                                iconFile = line.Substring(9).Trim();
                            else if (line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase))
                                int.TryParse(line.Substring(10).Trim(), out iconIdx);
                        }
                    }
                    catch { }

                    if (string.IsNullOrEmpty(launchUrl)) continue;
                    bool isGameProtocol = launchUrl.StartsWith("steam://rungameid/", StringComparison.OrdinalIgnoreCase) ||
                                          launchUrl.StartsWith("com.epicgames.launcher://", StringComparison.OrdinalIgnoreCase);
                    if (!isGameProtocol) continue;
                    if (string.IsNullOrEmpty(iconFile) || !File.Exists(iconFile)) continue;

                    seenNames.Add(gameName);
                    ImageSource gameIcon = ExtractHighResIcon(iconFile, iconIdx);
                    if (gameIcon == null) gameIcon = GetIcon("games.png");

                    discovered.Add(new AppCatalogEntry
                    {
                        Title = gameName,
                        Cmd = urlFile,
                        Args = "",
                        VerifyPath = iconFile,
                        Category = "Игры",
                        IconSource = gameIcon
                    });
                }

                discovered.Sort(delegate(AppCatalogEntry a, AppCatalogEntry b)
                {
                    return string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
                });

                list.AddRange(discovered);

                StringBuilder fp = new StringBuilder();
                for (int i = 0; i < list.Count; i++)
                {
                    fp.Append(list[i].Title).Append('|').Append(list[i].Cmd).Append(';');
                }
                string newFp = fp.ToString();
                newFingerprint = newFp;
                return list;
            }
            catch { }
            return null;
        }

        private void AddCoreApp(List<AppCatalogEntry> list, HashSet<string> seenNames, HashSet<string> hiddenSet, string title, string cmd, string args, string iconPng, string category)
        {
            if (hiddenSet.Contains(title)) return;
            seenNames.Add(title);
            list.Add(new AppCatalogEntry
            {
                Title = title,
                Cmd = cmd,
                Args = args,
                VerifyPath = "",
                Category = category,
                IconSource = GetIcon(iconPng)
            });
        }

        public BitmapImage GetIcon(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) fileName = "finder.png";
            lock (_iconLock)
            {
                BitmapImage cached;
                if (_iconCache.TryGetValue(fileName, out cached)) return cached;
            }

            string fullPath = IOPath.Combine(IconsDir, fileName);
            if (!File.Exists(fullPath))
            {
                fullPath = IOPath.Combine(IconsDir, "finder.png");
            }
            if (File.Exists(fullPath))
            {
                try
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 160; // Decode near the largest on-screen size (Stage Manager/Window Switcher), ~4x less memory than 512px
                    bmp.UriSource = new Uri(fullPath, UriKind.Absolute);
                    bmp.EndInit();
                    bmp.Freeze();
                    lock (_iconLock) { _iconCache[fileName] = bmp; }
                    return bmp;
                }
                catch { }
            }
            return null;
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
                StringBuilder sb = new StringBuilder(96);
                NativeMethods.GetClassName(hwnd, sb, sb.Capacity);
                string cls = sb.ToString();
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

                StringBuilder sb = new StringBuilder(128);
                NativeMethods.GetClassName(fg, sb, sb.Capacity);
                string cls = sb.ToString();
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

        public void ToggleStageManager()
        {
            if (StageManager == null) StageManager = new StageManagerWindow();
            Config.EnableStageManager = !Config.EnableStageManager;
            SaveConfig();
            if (Config.EnableStageManager)
            {
                StageManager.StartPoll();
                StageManager.RefreshShelf();
                StageManager.Show();
                if (ActiveStageGroup != null && ActiveStageGroup.Windows.Count > 0 && Config.StageManagerAutoCenter)
                {
                    CenterWindowOnStage(ActiveStageGroup.Windows[0].Hwnd);
                }
            }
            else
            {
                StageManager.StopPoll();
                StageManager.Hide();
                RestoreAllStageWindows();
            }
            if (ControlCenter != null && ControlCenter.IsVisible)
            {
                ControlCenter.RefreshState();
            }
        }

        public void RestoreAllStageWindows()
        {
            try
            {
                IsStageDesktopRevealed = false;
                ActiveStageGroup = null;
                MergedStageWindows.Clear();

                // 1. Restore all windows specifically minimized by Stage Manager
                foreach (IntPtr h in _stageMinimizedWindows)
                {
                    if (h != IntPtr.Zero && NativeMethods.IsWindow(h) && NativeMethods.IsIconic(h))
                    {
                        NativeMethods.ShowWindow(h, NativeMethods.SW_RESTORE);
                    }
                }
                _stageMinimizedWindows.Clear();

                foreach (IntPtr h in _revealedStageWindows)
                {
                    if (h != IntPtr.Zero && NativeMethods.IsWindow(h) && NativeMethods.IsIconic(h))
                    {
                        NativeMethods.ShowWindow(h, NativeMethods.SW_RESTORE);
                    }
                }
                _revealedStageWindows.Clear();

                // 2. Restore original bounds for windows resized/centered by Stage Manager
                foreach (KeyValuePair<IntPtr, NativeMethods.RECT> kv in _stageOriginalBounds)
                {
                    IntPtr h = kv.Key;
                    NativeMethods.RECT r = kv.Value;
                    if (h != IntPtr.Zero && NativeMethods.IsWindow(h))
                    {
                        int w = r.Right - r.Left;
                        int hgt = r.Bottom - r.Top;
                        if (w > 100 && hgt > 100)
                        {
                            NativeMethods.MoveWindow(h, r.Left, r.Top, w, hgt, true);
                        }
                    }
                }
                _stageOriginalBounds.Clear();
            }
            catch { }
        }

        public List<StageGroup> RefreshStageGroups()
        {
            List<OpenWindowEntry> openWins = GetOpenApplicationWindows();
            List<StageGroup> groups = new List<StageGroup>();

            for (int i = MergedStageWindows.Count - 1; i >= 0; i--)
            {
                List<IntPtr> list = MergedStageWindows[i];
                for (int j = list.Count - 1; j >= 0; j--)
                {
                    if (!NativeMethods.IsWindow(list[j])) list.RemoveAt(j);
                }
                if (list.Count <= 1) MergedStageWindows.RemoveAt(i);
            }

            HashSet<IntPtr> processed = new HashSet<IntPtr>();

            for (int i = 0; i < MergedStageWindows.Count; i++)
            {
                List<IntPtr> list = MergedStageWindows[i];
                StageGroup g = new StageGroup();
                g.Id = "merged_" + i.ToString();
                for (int j = 0; j < openWins.Count; j++)
                {
                    if (list.Contains(openWins[j].Hwnd))
                    {
                        g.Windows.Add(openWins[j]);
                        processed.Add(openWins[j].Hwnd);
                    }
                }
                if (g.Windows.Count > 0)
                {
                    g.Title = g.Windows[0].AppTitle;
                    g.ProcessName = g.Windows[0].ProcessName;
                    g.Icon = g.Windows[0].Icon != null ? g.Windows[0].Icon : DefaultAppIcon;
                    groups.Add(g);
                }
            }

            if (Config.StageManagerGroupSameApp)
            {
                Dictionary<string, StageGroup> byApp = new Dictionary<string, StageGroup>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < openWins.Count; i++)
                {
                    OpenWindowEntry w = openWins[i];
                    if (processed.Contains(w.Hwnd)) continue;

                    string key = !string.IsNullOrEmpty(w.ProcessName) ? w.ProcessName : w.AppTitle;
                    StageGroup g;
                    if (!byApp.TryGetValue(key, out g))
                    {
                        g = new StageGroup();
                        g.Id = "app_" + key;
                        g.Title = w.AppTitle;
                        g.ProcessName = w.ProcessName;
                        g.Icon = w.Icon != null ? w.Icon : DefaultAppIcon;
                        byApp[key] = g;
                        groups.Add(g);
                    }
                    g.Windows.Add(w);
                    processed.Add(w.Hwnd);
                }
            }
            else
            {
                for (int i = 0; i < openWins.Count; i++)
                {
                    OpenWindowEntry w = openWins[i];
                    if (processed.Contains(w.Hwnd)) continue;

                    StageGroup g = new StageGroup();
                    g.Id = "win_" + w.Hwnd.ToString();
                    g.Title = w.AppTitle;
                    g.ProcessName = w.ProcessName;
                    g.Icon = w.Icon != null ? w.Icon : DefaultAppIcon;
                    g.Windows.Add(w);
                    groups.Add(g);
                    processed.Add(w.Hwnd);
                }
            }

            IntPtr fg = NativeMethods.GetForegroundWindow();
            ActiveStageGroup = null;
            for (int i = 0; i < groups.Count; i++)
            {
                if (groups[i].HasHwnd(fg))
                {
                    ActiveStageGroup = groups[i];
                    break;
                }
            }

            CurrentStageGroups = groups;
            return groups;
        }

        public void SwitchToStageGroup(StageGroup target)
        {
            if (target == null) return;
            IsStageDesktopRevealed = false;

            for (int i = 0; i < CurrentStageGroups.Count; i++)
            {
                StageGroup other = CurrentStageGroups[i];
                if (other != target)
                {
                    for (int j = 0; j < other.Windows.Count; j++)
                    {
                        IntPtr h = other.Windows[j].Hwnd;
                        if (!target.HasHwnd(h) && NativeMethods.IsWindow(h))
                        {
                            if (!NativeMethods.IsIconic(h))
                            {
                                NativeMethods.RECT r;
                                if (NativeMethods.GetWindowRect(h, out r) && !_stageOriginalBounds.ContainsKey(h))
                                {
                                    _stageOriginalBounds[h] = r;
                                }
                                _stageMinimizedWindows.Add(h);
                                NativeMethods.ShowWindow(h, NativeMethods.SW_SHOWMINIMIZED);
                            }
                        }
                    }
                }
            }

            for (int i = 0; i < target.Windows.Count; i++)
            {
                IntPtr h = target.Windows[i].Hwnd;
                if (NativeMethods.IsWindow(h))
                {
                    NativeMethods.ForceForegroundWindow(h);
                }
            }

            if (Config.StageManagerAutoCenter && target.Windows.Count == 1)
            {
                CenterWindowOnStage(target.Windows[0].Hwnd);
            }

            ActiveStageGroup = target;
            if (StageManager != null) StageManager.RefreshShelf();
        }

        public void AddGroupToActiveStage(StageGroup group)
        {
            if (group == null) return;
            IsStageDesktopRevealed = false;

            if (ActiveStageGroup == null || ActiveStageGroup.Windows.Count == 0)
            {
                SwitchToStageGroup(group);
                return;
            }

            List<IntPtr> merged = null;
            for (int i = 0; i < MergedStageWindows.Count; i++)
            {
                if (MergedStageWindows[i].Contains(ActiveStageGroup.Windows[0].Hwnd))
                {
                    merged = MergedStageWindows[i];
                    break;
                }
            }
            if (merged == null)
            {
                merged = new List<IntPtr>();
                for (int i = 0; i < ActiveStageGroup.Windows.Count; i++)
                {
                    merged.Add(ActiveStageGroup.Windows[i].Hwnd);
                }
                MergedStageWindows.Add(merged);
            }

            for (int i = 0; i < group.Windows.Count; i++)
            {
                IntPtr h = group.Windows[i].Hwnd;
                if (!merged.Contains(h)) merged.Add(h);
                if (NativeMethods.IsWindow(h))
                {
                    NativeMethods.ForceForegroundWindow(h);
                }
            }

            RefreshStageGroups();
            if (StageManager != null) StageManager.RefreshShelf();
        }

        public void CycleStageGroupWindows(StageGroup group)
        {
            if (group == null || group.Windows.Count <= 1) return;
            OpenWindowEntry first = group.Windows[0];
            group.Windows.RemoveAt(0);
            group.Windows.Add(first);

            IntPtr topHwnd = group.Windows[0].Hwnd;
            if (NativeMethods.IsWindow(topHwnd))
            {
                if (NativeMethods.IsIconic(topHwnd)) NativeMethods.ShowWindow(topHwnd, NativeMethods.SW_RESTORE);
                NativeMethods.SetForegroundWindow(topHwnd);
                NativeMethods.SwitchToThisWindow(topHwnd, false);
            }
            if (StageManager != null) StageManager.RefreshShelf();
        }

        public void HideActiveStageToDesktop()
        {
            if (ActiveStageGroup == null) return;
            IsStageDesktopRevealed = !IsStageDesktopRevealed;

            if (IsStageDesktopRevealed)
            {
                _revealedStageWindows.Clear();
                for (int i = 0; i < ActiveStageGroup.Windows.Count; i++)
                {
                    IntPtr h = ActiveStageGroup.Windows[i].Hwnd;
                    if (NativeMethods.IsWindow(h) && !NativeMethods.IsIconic(h))
                    {
                        _revealedStageWindows.Add(h);
                        NativeMethods.ShowWindow(h, NativeMethods.SW_SHOWMINIMIZED);
                    }
                }
            }
            else
            {
                for (int i = 0; i < ActiveStageGroup.Windows.Count; i++)
                {
                    IntPtr h = ActiveStageGroup.Windows[i].Hwnd;
                    if (NativeMethods.IsWindow(h))
                    {
                        NativeMethods.ShowWindow(h, NativeMethods.SW_RESTORE);
                        NativeMethods.SetForegroundWindow(h);
                    }
                }
                _revealedStageWindows.Clear();
            }
            if (StageManager != null) StageManager.RefreshShelf();
        }

        public void CenterWindowOnStage(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd) || !Config.EnableStageManager) return;
            if (!Config.StageManagerAutoCenter) return;
            if (NativeMethods.IsZoomed(hwnd)) return;

            NativeMethods.RECT work = SnapHelper.GetPrimaryWorkAreaPixels();
            double dpi = NativeMethods.GetDpiScale(TopBar);
            int topPx = (Config.ShowTopBar && TopBar != null && work.Top == 0) ? (int)Math.Round(32.0 * dpi) : 0;
            int dockPx = (Config.ShowDock && !Config.DockAutoHide && Dock != null) ? (int)Math.Round(76.0 * dpi) : 0;
            int leftShelfPx = (!Config.StageManagerAutoHide) ? (int)Math.Round(148.0 * dpi) : 0;

            int workW = Math.Max(400, work.Right - work.Left);
            int workH = Math.Max(300, work.Bottom - work.Top);
            int usableW = Math.Max(400, workW - leftShelfPx);
            int usableH = Math.Max(300, workH - topPx - dockPx);

            NativeMethods.RECT r;
            if (NativeMethods.GetWindowRect(hwnd, out r))
            {
                if (!_stageOriginalBounds.ContainsKey(hwnd))
                {
                    _stageOriginalBounds[hwnd] = r;
                }
                int currentW = r.Right - r.Left;
                int currentH = r.Bottom - r.Top;

                int targetW = Math.Min(currentW, (int)(usableW * 0.92));
                int targetH = Math.Min(currentH, (int)(usableH * 0.94));
                if (targetW < 400) targetW = (int)(usableW * 0.78);
                if (targetH < 300) targetH = (int)(usableH * 0.84);

                int targetX = work.Left + leftShelfPx + (usableW - targetW) / 2;
                int targetY = work.Top + topPx + (usableH - targetH) / 2;

                NativeMethods.MoveWindow(hwnd, targetX, targetY, targetW, targetH, true);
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

        public void StartSplitViewWithPicker(IntPtr firstHwnd, bool isLeft)
        {
            if (firstHwnd == IntPtr.Zero || !NativeMethods.IsWindow(firstHwnd))
            {
                firstHwnd = LastExternalForegroundHwnd;
            }
            if (firstHwnd == IntPtr.Zero || !NativeMethods.IsWindow(firstHwnd)) return;

            RevealWindowForActivation(firstHwnd);
            if (NativeMethods.IsIconic(firstHwnd) || NativeMethods.IsZoomed(firstHwnd))
                NativeMethods.ShowWindow(firstHwnd, NativeMethods.SW_RESTORE);

            NativeMethods.RECT work = SnapHelper.GetPrimaryWorkAreaPixels();
            int totalW = Math.Max(400, work.Right - work.Left);
            int halfW = totalW / 2;
            int h = Math.Max(200, work.Bottom - work.Top);
            int x = isLeft ? work.Left : (work.Left + halfW);
            int w = isLeft ? halfW : (totalW - halfW);
            NativeMethods.MoveWindow(firstHwnd, x, work.Top, w, h, true);
            NativeMethods.ForceForegroundWindow(firstHwnd);

            if (SplitViewPicker == null) SplitViewPicker = new SplitViewPickerWindow();
            SplitViewPicker.ShowPicker(firstHwnd, isLeft);
        }

        public void EnterSplitView(IntPtr leftHwnd, IntPtr rightHwnd, double ratio)
        {
            if (SplitViewPicker != null && SplitViewPicker.IsVisible) SplitViewPicker.Hide();
            if (BackgroundTasks != null && BackgroundTasks.IsVisible) BackgroundTasks.Hide();
            if (leftHwnd == IntPtr.Zero || rightHwnd == IntPtr.Zero || leftHwnd == rightHwnd) return;

            if (SplitViewDivider == null) SplitViewDivider = new SplitViewDividerWindow();
            SplitViewDivider.StartSplitView(leftHwnd, rightHwnd, ratio);
        }

        public void ExitSplitView()
        {
            if (SplitViewPicker != null && SplitViewPicker.IsVisible) SplitViewPicker.Hide();
            if (BackgroundTasks != null && BackgroundTasks.IsVisible) BackgroundTasks.Hide();
            if (SplitViewDivider != null)
            {
                SplitViewDivider.StopSplitView();
            }
        }

        public void SnapActiveWindow(bool left)
        {
            if (left) SnapHelper.SnapLeft();
            else SnapHelper.SnapRight();
        }

        public void SnapActiveWindowRatio(bool left, double ratio)
        {
            if (left) SnapHelper.SnapLeft();
            else SnapHelper.SnapRight();
        }

        public void CreateNewSpace()
        {
            if (Config.Spaces == null) Config.Spaces = new List<string>();
            if (Config.SpaceWallpapers == null) Config.SpaceWallpapers = new List<string>();
            Config.Spaces.Add("Рабочий стол " + (Config.Spaces.Count + 1));
            Config.SpaceWallpapers.Add("");
            SaveConfig();
            SwitchToSpace(Config.Spaces.Count - 1);
        }

        public void SwitchToSpace(int index)
        {
            if (index < 0) index = 0;
            int spaceCount = (Config.Spaces != null && Config.Spaces.Count > 0) ? Config.Spaces.Count : 1;
            if (index >= spaceCount) return;

            int previous = Config.CurrentSpaceIndex;
            if (previous < 0 || previous >= spaceCount) previous = 0;
            if (previous == index) return;

            Config.CurrentSpaceIndex = index;
            SaveConfig();

            ApplySpaceVisibility(index, previous);

            if (Config.SpaceWallpapers != null && index < Config.SpaceWallpapers.Count)
            {
                string wp = Config.SpaceWallpapers[index];
                if (!string.IsNullOrEmpty(wp) && File.Exists(wp)) ApplyWallpaperFile(wp);
            }

            ShowOsd("spaces", "Пространство " + (index + 1).ToString(CultureInfo.InvariantCulture), -1.0);
        }

        // ------------------------------------------------------------------ spaces
        // Windows' virtual desktops cannot be driven from an app on this build: the OS
        // ignores synthetic Win+Ctrl+Arrow (verified with the shell stopped as well), and the
        // undocumented IVirtualDesktopManagerInternal interface changes on every build.
        // Spaces are therefore implemented here: every top-level window belongs to exactly one
        // space, and switching a space hides the windows of the other spaces.

        private static bool IsSpaceManagedClass(string cls)
        {
            switch (cls)
            {
                case "Progman":
                case "WorkerW":
                case "Shell_TrayWnd":
                case "Shell_SecondaryTrayWnd":
                case "Windows.UI.Core.CoreWindow":
                case "ApplicationManager_DesktopShellWindow":
                case "MultitaskingViewFrame":
                case "XamlExplorerHostIslandWindow":
                case "ForegroundStaging":
                case "TaskListThumbnailWnd":
                case "TahoeOverlayHost":
                    return true;
            }
            return false;
        }

        private string GetSpaceProcessName(uint pid)
        {
            string name;
            if (_spaceProcNames.TryGetValue(pid, out name)) return name;
            name = "";
            try
            {
                using (Process p = Process.GetProcessById((int)pid)) name = p.ProcessName;
            }
            catch { }
            if (_spaceProcNames.Count > 256) _spaceProcNames.Clear();
            _spaceProcNames[pid] = name;
            return name;
        }

        /// <summary>Shows every window this shell hid for a space (used on shutdown).</summary>
        public void RestoreAllSpaceWindows()
        {
            List<IntPtr> handles = new List<IntPtr>(_hiddenBySpaceManager.Keys);
            for (int i = 0; i < handles.Count; i++)
            {
                IntPtr h = handles[i];
                HiddenSpaceWindow state = _hiddenBySpaceManager[h];
                if (h == IntPtr.Zero || !NativeMethods.IsWindow(h)) continue;
                uint pid;
                NativeMethods.GetWindowThreadProcessId(h, out pid);
                if (pid == state.Pid)
                {
                    NativeMethods.ShowWindow(h,
                        state.Iconic ? NativeMethods.SW_SHOWMINNOACTIVE : NativeMethods.SW_SHOWNOACTIVATE);
                }
            }
            _hiddenBySpaceManager.Clear();
            WindowSpaceMap.Clear();
            PersistHiddenSpaceWindows();
        }

        private static string SpaceHiddenStatePath
        {
            get
            {
                return IOPath.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "TahoeShell", "space-hidden.txt");
            }
        }

        /// <summary>
        /// Window handles hidden by a space switch are written to disk so that a crash cannot
        /// leave the user's applications invisible: the next shell instance shows them again.
        /// </summary>
        private void PersistHiddenSpaceWindows()
        {
            try
            {
                string path = SpaceHiddenStatePath;
                if (_hiddenBySpaceManager.Count == 0)
                {
                    if (File.Exists(path)) File.Delete(path);
                    return;
                }
                string dir = IOPath.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) System.IO.Directory.CreateDirectory(dir);
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<IntPtr, HiddenSpaceWindow> kv in _hiddenBySpaceManager)
                {
                    sb.Append(kv.Key.ToInt64()).Append(';')
                      .Append(kv.Value.Pid).Append(';')
                      .Append(kv.Value.Iconic ? '1' : '0').Append('\n');
                }
                File.WriteAllText(path, sb.ToString());
            }
            catch { }
        }

        private void RestorePersistedHiddenWindows()
        {
            NativeMethods.RestorePersistedSpaceWindows();
        }

        /// <summary>True when the shell hid this window because it lives on another space.</summary>
        public bool IsWindowHiddenBySpaces(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            if (!NativeMethods.IsWindow(hwnd))
            {
                _hiddenBySpaceManager.Remove(hwnd);
                return false;
            }
            return _hiddenBySpaceManager.ContainsKey(hwnd);
        }

        /// <summary>
        /// Top-level windows of one process, in z-order, using the same inclusion rules as
        /// Alt+Tab. Used by Alt+` (Cmd+` on macOS) to cycle windows of the current app.
        /// </summary>
        public List<IntPtr> GetAppWindows(uint pid)
        {
            List<IntPtr> list = new List<IntPtr>();
            if (pid == 0) return list;

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!NativeMethods.IsWindowVisible(hWnd)) return true;

                int cloaked = 0;
                NativeMethods.DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int));
                if (cloaked != 0) return true;

                uint wpid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out wpid);
                if (wpid != pid) return true;

                int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                bool toolWindow = (exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0;
                bool ownedWindow = NativeMethods.GetWindow(hWnd, 4) != IntPtr.Zero;
                if ((toolWindow || ownedWindow) && !NativeMethods.CoversWholeMonitor(hWnd)) return true;

                StringBuilder sbClass = new StringBuilder(128);
                NativeMethods.GetClassName(hWnd, sbClass, sbClass.Capacity);
                string cls = sbClass.ToString();
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                    cls == "Shell_SecondaryTrayWnd" || cls == "Windows.UI.Core.CoreWindow" ||
                    cls == "ApplicationFrameWindow" || cls == "CEF-OSC-WIDGET")
                    return true;

                list.Add(hWnd);
                return true;
            }, IntPtr.Zero);

            return list;
        }

        /// <summary>
        /// Cmd+` / Cmd+Shift+` equivalent: bring the next (or previous) window of the *current*
        /// application to the front. Different from Alt+Tab, which switches between apps.
        /// </summary>
        public void CycleWindowsOfCurrentApp(bool backward)
        {
            try
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero) return;

                uint pid;
                NativeMethods.GetWindowThreadProcessId(fg, out pid);
                if (pid == 0 || pid == SelfPid) return;

                StringBuilder sbClass = new StringBuilder(128);
                NativeMethods.GetClassName(fg, sbClass, sbClass.Capacity);
                string cls = sbClass.ToString();
                // UWP frames and browser overlay surfaces do not expose sibling top-level
                // windows; there is nothing to cycle there.
                if (cls == "ApplicationFrameWindow" || cls == "Windows.UI.Core.CoreWindow" ||
                    cls == "CEF-OSC-WIDGET")
                    return;

                List<IntPtr> wins = GetAppWindows(pid);
                if (wins.Count < 2) return;

                int idx = wins.IndexOf(fg);
                int target;
                if (idx < 0) target = backward ? wins.Count - 1 : 0;
                else if (backward) target = (idx - 1 + wins.Count) % wins.Count;
                else target = (idx + 1) % wins.Count;

                IntPtr hwnd = wins[target];
                RevealWindowForActivation(hwnd);
                NativeMethods.ForceForegroundWindow(hwnd);
                NoteWindowActivated(pid, hwnd);
            }
            catch { }
        }

        /// <summary>
        /// Makes a window visible before it is activated: switches to its space when needed.
        /// Alt+Tab must be able to reach applications that live on another space.
        /// </summary>
        public void RevealWindowForActivation(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int space;
                if (WindowSpaceMap.TryGetValue(hwnd, out space) && space != Config.CurrentSpaceIndex)
                {
                    SwitchToSpace(space);
                }
                HiddenSpaceWindow state;
                if (_hiddenBySpaceManager.TryGetValue(hwnd, out state))
                {
                    _hiddenBySpaceManager.Remove(hwnd);
                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                    if (pid == state.Pid)
                    {
                        NativeMethods.ShowWindow(hwnd,
                            state.Iconic ? NativeMethods.SW_SHOWMINNOACTIVE : NativeMethods.SW_SHOWNOACTIVATE);
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// Hides the windows that do not belong to <paramref name="targetSpace"/> and brings back
        /// the ones that do. Windows seen for the first time are attributed to the space the user
        /// is leaving, i.e. the space they were opened on.
        /// </summary>
        public void ApplySpaceVisibility(int targetSpace, int previousSpace)
        {
            if (_spaceSwitchInProgress) return;
            _spaceSwitchInProgress = true;
            try
            {
                int selfPid = (int)SelfPid;

                NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    if (hWnd == IntPtr.Zero || !NativeMethods.IsWindow(hWnd)) return true;
                    if (NativeMethods.GetWindow(hWnd, 4) != IntPtr.Zero) return true; // owned popup

                    int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                    if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0) return true;

                    StringBuilder sbClass = new StringBuilder(128);
                    NativeMethods.GetClassName(hWnd, sbClass, sbClass.Capacity);
                    if (IsSpaceManagedClass(sbClass.ToString())) return true;

                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                    if ((int)pid == selfPid) return true;

                    int cloaked = 0;
                    NativeMethods.DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int));
                    if (cloaked != 0) return true;

                    bool visible = NativeMethods.IsWindowVisible(hWnd);
                    int space;
                    bool known = WindowSpaceMap.TryGetValue(hWnd, out space);
                    if (!known)
                    {
                        // Invisible windows we never hid may be tray/minimised helpers; leave them.
                        if (!visible) return true;
                        space = previousSpace;
                        WindowSpaceMap[hWnd] = space;
                    }

                    int pinned = GetAppSpaceAssignment(GetSpaceProcessName(pid));
                    if (pinned == -1)
                    {
                        space = targetSpace;
                        WindowSpaceMap[hWnd] = targetSpace;
                    }
                    else if (pinned >= 0 && pinned != space)
                    {
                        space = pinned;
                        WindowSpaceMap[hWnd] = space;
                    }

                    if (space == targetSpace)
                    {
                        HiddenSpaceWindow state;
                        if (_hiddenBySpaceManager.TryGetValue(hWnd, out state))
                        {
                            _hiddenBySpaceManager.Remove(hWnd);
                            if (state.Pid == pid)
                            {
                                NativeMethods.ShowWindow(hWnd,
                                    state.Iconic ? NativeMethods.SW_SHOWMINNOACTIVE : NativeMethods.SW_SHOWNOACTIVATE);
                            }
                        }
                    }
                    else if (visible && !_hiddenBySpaceManager.ContainsKey(hWnd))
                    {
                        _hiddenBySpaceManager[hWnd] = new HiddenSpaceWindow
                        {
                            Pid = pid,
                            Iconic = NativeMethods.IsIconic(hWnd)
                        };
                        NativeMethods.ShowWindow(hWnd, NativeMethods.SW_HIDE);
                    }
                    return true;
                }, IntPtr.Zero);

                if (WindowSpaceMap.Count > 64)
                {
                    List<IntPtr> dead = new List<IntPtr>();
                    foreach (IntPtr h in WindowSpaceMap.Keys)
                    {
                        if (!NativeMethods.IsWindow(h)) dead.Add(h);
                    }
                    for (int i = 0; i < dead.Count; i++) WindowSpaceMap.Remove(dead[i]);
                }
                if (_hiddenBySpaceManager.Count > 0)
                {
                    List<IntPtr> deadHidden = new List<IntPtr>();
                    foreach (IntPtr h in _hiddenBySpaceManager.Keys)
                    {
                        if (!NativeMethods.IsWindow(h)) deadHidden.Add(h);
                    }
                    for (int i = 0; i < deadHidden.Count; i++) _hiddenBySpaceManager.Remove(deadHidden[i]);
                }
            }
            catch { }
            finally
            {
                _spaceSwitchInProgress = false;
                PersistHiddenSpaceWindows();
            }
        }

        // -------------------------------------------------------------- fullscreen
        private static readonly HashSet<string> _nonGameFullscreenProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Browsers
            "chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi",
            "browser", "waterfox", "librewolf", "arc", "zen", "floorp", "thorium", "chromium",
            // Media players / viewers
            "vlc", "mpv", "mpc-hc", "mpc-hc64", "mpc-be", "mpc-be64",
            "potplayermini", "potplayermini64", "wmplayer", "microsoft.media.player",
            "video.ui", "photos", "photosapp", "irfanview", "i_view64", "xnviewmp",
            "nomacs", "imageglass", "kodi", "plex", "stremio", "jellyfinmediaplayer",
            // Productivity / IDEs / Terminals / Remote Desktop / Comms / Launchers
            "explorer", "antigravity", "code", "code - insiders", "cursor", "windsurf",
            "opencode", "devenv", "rider64", "idea64", "pycharm64", "webstorm64", "clion64",
            "windowsterminal", "powershell", "pwsh", "cmd", "alacritty", "wezterm-gui", "kitty",
            "powerpnt", "winword", "excel", "acrobat", "acrord32", "sumatrapdf", "foxitpdfreader",
            "notion", "obsidian", "figma", "photoshop", "premiere", "afterfx", "blender", "obs64",
            "mstsc", "anydesk", "teamviewer", "parsec", "rustdesk", "moonlight",
            "ime", "telegram", "discord", "slack", "teams", "zoom",
            "spotify", "яндекс музыка",
            "steam", "epicgameslauncher", "battlenet", "eadesktop", "upc", "galaxyclient"
        };

        private static readonly HashSet<string> _gameWindowClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "UnrealWindow", "LaunchUnrealUWindowsClient", "UnityWndClass", "SDL_app", "GLFW30",
            "CryENGINE", "grcWindow", "RiotWindowClass", "WINDOWSCLIENT", "LWJGL",
            "Godot_Engine", "Valve001", "Source2", "Direct3DWindowClass", "Frostbite",
            "CreationEngine", "REEngine", "Snowdrop", "idTech", "Anvil"
        };

        private static readonly string[] _gameExeMarkers = new string[]
        {
            "-win64-shipping", "-win32-shipping", "_shipping", "-shipping",
            "_dx11", "_dx12", "_vulkan", "minecraft", "robloxplayerbeta"
        };

        private static readonly string[] _gamePathMarkers = new string[]
        {
            @"\steamapps\", @"\epic games\", @"\riot games\", @"\battle.net\",
            @"\ubisoft", @"\ea games\", @"\origin games\", @"\gog galaxy\", @"\gog games\",
            @"\xboxgames\", @"\games\", @"\game\", @"\binaries\win64\", @"\binaries\win32\",
            @"\wargaming", @"\hoyoverse", @"\mihoyo", @"\rockstar games\", @"\bethesda",
            @"\activision", @"\blizzard", @"\minecraft", @"\roblox", @"\itch\",
            @"\scskiller\", @"\gameloop", @"\bluestacks", @"\ldplayer"
        };

        private static readonly string[] _gameRuntimeEntries = new string[]
        {
            "UnityPlayer.dll", "GameAssembly.dll", "steam_api64.dll", "steam_api.dll",
            "EOSSDK-Win64-Shipping.dll", "EOSSDK-Win32-Shipping.dll",
            "nvngx_dlss.dll", "nvngx_dlssg.dll", "bink2w64.dll",
            "fmod.dll", "fmodstudio.dll", "fmod64.dll", "dstorage.dll",
            "OpenVR_api.dll", "PhysX3_x64.dll", "PhysX_64.dll", "sl.interposer.dll",
            "EasyAntiCheat", "BattlEye"
        };

        private static bool IsKnownNonGameFullscreenProcess(string procName)
        {
            if (string.IsNullOrEmpty(procName)) return false;
            string clean = procName.Trim();
            if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                clean = clean.Substring(0, clean.Length - 4);
            }
            return _nonGameFullscreenProcs.Contains(clean);
        }

        private static bool HasGameRuntimeMarkers(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return false;
            try
            {
                string dir = IOPath.GetDirectoryName(exePath);
                string parentDir = !string.IsNullOrEmpty(dir) ? IOPath.GetDirectoryName(dir) : null;
                string[] dirs = new string[] { dir, parentDir };
                for (int d = 0; d < dirs.Length; d++)
                {
                    string checkDir = dirs[d];
                    if (string.IsNullOrEmpty(checkDir)) continue;
                    for (int i = 0; i < _gameRuntimeEntries.Length; i++)
                    {
                        string candidate = IOPath.Combine(checkDir, _gameRuntimeEntries[i]);
                        if (File.Exists(candidate) || Directory.Exists(candidate))
                        {
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        private bool IsGameWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return false;
            try
            {
                StringBuilder sbClass = new StringBuilder(128);
                NativeMethods.GetClassName(hwnd, sbClass, sbClass.Capacity);
                string cls = sbClass.ToString();
                if (IsSpaceManagedClass(cls)) return false;

                uint pid = 0;
                NativeMethods.GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0 || pid == SelfPid) return false;
                pid = ResolveHostedAppPid(hwnd, pid, cls);
                if (pid == 0 || pid == SelfPid) return false;

                bool cached;
                if (_gameProcessCache.TryGetValue(pid, out cached))
                {
                    return cached;
                }

                string pn = NativeMethods.GetProcessNameSafe(pid);
                if (IsKnownNonGameFullscreenProcess(pn))
                {
                    if (_gameProcessCache.Count > 256) _gameProcessCache.Clear();
                    _gameProcessCache[pid] = false;
                    return false;
                }

                bool detectedGame = !string.IsNullOrEmpty(cls) && _gameWindowClasses.Contains(cls);

                if (!detectedGame && !string.IsNullOrEmpty(pn))
                {
                    string lowerPn = pn.ToLowerInvariant();
                    for (int i = 0; i < _gameExeMarkers.Length; i++)
                    {
                        if (lowerPn.IndexOf(_gameExeMarkers[i], StringComparison.Ordinal) >= 0)
                        {
                            detectedGame = true;
                            break;
                        }
                    }
                }

                string exePath = "";
                if (!detectedGame)
                {
                    exePath = NativeMethods.GetProcessImagePathSafe(pid);
                    if (!string.IsNullOrEmpty(exePath))
                    {
                        string lowerPath = exePath.ToLowerInvariant();
                        for (int i = 0; i < _gamePathMarkers.Length; i++)
                        {
                            if (lowerPath.IndexOf(_gamePathMarkers[i], StringComparison.Ordinal) >= 0)
                            {
                                detectedGame = true;
                                break;
                            }
                        }
                        if (!detectedGame && HasGameRuntimeMarkers(exePath))
                        {
                            detectedGame = true;
                        }
                    }
                }

                // Only true when matched by game window class, exe/path marker, or runtime DLLs.
                // Never treat arbitrary unlisted apps as games (fixes Alt+Tab fullscreen lockout).
                bool isGame = detectedGame;
                if (_gameProcessCache.Count > 256) _gameProcessCache.Clear();
                _gameProcessCache[pid] = isGame;
                return isGame;
            }
            catch
            {
                return false;
            }
        }

        private bool ShouldSuppressFullscreenEdgeReveal()
        {
            try
            {
                NativeMethods.QUERY_USER_NOTIFICATION_STATE quns;
                if (NativeMethods.SHQueryUserNotificationState(out quns) == 0 &&
                    quns == NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN)
                {
                    return true;
                }

                if (NativeMethods.IsCursorHidden())
                {
                    return true;
                }

                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg != IntPtr.Zero)
                {
                    uint pid = 0;
                    NativeMethods.GetWindowThreadProcessId(fg, out pid);
                    if (pid == SelfPid)
                    {
                        IntPtr prev = LastExternalForegroundHwnd;
                        if (prev != IntPtr.Zero && NativeMethods.IsWindow(prev) &&
                            NativeMethods.IsWindowVisible(prev) && !NativeMethods.IsIconic(prev))
                        {
                            fg = prev;
                        }
                        else
                        {
                            fg = IntPtr.Zero;
                        }
                    }
                }
                if (fg != IntPtr.Zero)
                {
                    return IsGameWindow(fg);
                }
                if (_activeFullscreenHwnd != IntPtr.Zero && NativeMethods.IsWindow(_activeFullscreenHwnd) &&
                    IsGameWindow(_activeFullscreenHwnd))
                {
                    return true;
                }
            }
            catch { }
            return false;
        }

        private bool IsActiveFullscreenGameStillCoveringPrimary()
        {
            IntPtr prev = _activeFullscreenHwnd;
            if (prev == IntPtr.Zero || !NativeMethods.IsWindow(prev)) return false;
            if (!NativeMethods.IsWindowVisible(prev) || NativeMethods.IsIconic(prev)) return false;
            return NativeMethods.IsOnPrimaryMonitor(prev) && NativeMethods.CoversWholeMonitor(prev);
        }

        /// <summary>
        /// True when the foreground window is a real fullscreen app (borderless, F11, UWP, or
        /// Direct3D exclusive), not a normal maximised window and not one of the shell's own or
        /// diagnostic/overlay windows.
        /// </summary>
        public bool IsFullscreenAppActive()
        {
            try
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;

                uint pid;
                NativeMethods.GetWindowThreadProcessId(fg, out pid);

                // Our own popups (app switcher, menus) sit on top but must not end fullscreen
                // mode; judge by the last real foreground window instead.
                if (pid == SelfPid)
                {
                    IntPtr prev = LastExternalForegroundHwnd;
                    if (prev == IntPtr.Zero || !NativeMethods.IsWindow(prev) ||
                        !NativeMethods.IsWindowVisible(prev) || NativeMethods.IsIconic(prev)) return false;
                    fg = prev;
                    NativeMethods.GetWindowThreadProcessId(fg, out pid);
                }

                if ((int)pid == (int)SelfPid) return false;
                if (!NativeMethods.IsWindowVisible(fg) || NativeMethods.IsIconic(fg)) return false;

                StringBuilder sbClass = new StringBuilder(128);
                NativeMethods.GetClassName(fg, sbClass, sbClass.Capacity);
                string cls = sbClass.ToString();
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                    cls == "Shell_SecondaryTrayWnd" || cls == "XamlExplorerHostIslandWindow" ||
                    cls == "MultitaskingViewFrame" || cls == "ForegroundStaging")
                {
                    return false;
                }

                // Shell surfaces (snipping overlay, Start, Search, IME) cover the screen without
                // being apps; treating them as fullscreen apps made the UI vanish mid-screenshot.
                // However, if a primary-monitor fullscreen game is already active, keep it hidden.
                if (IsShellOverlayProcess(pid) || IsScreenshotUiActive())
                {
                    return _fullscreenUiHidden && IsActiveFullscreenGameStillCoveringPrimary();
                }

                if (!NativeMethods.IsOnPrimaryMonitor(fg))
                {
                    return _fullscreenUiHidden && IsActiveFullscreenGameStillCoveringPrimary();
                }

                // Direct3D/Vulkan exclusive fullscreen (QUNS_RUNNING_D3D_FULL_SCREEN ONLY;
                // do NOT trigger on QUNS_BUSY which has false positives on desktop/Steam/UWP).
                NativeMethods.QUERY_USER_NOTIFICATION_STATE quns;
                if (NativeMethods.SHQueryUserNotificationState(out quns) == 0 &&
                    quns == NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN)
                {
                    _activeFullscreenHwnd = fg;
                    return true;
                }

                int style = NativeMethods.GetWindowLong(fg, NativeMethods.GWL_STYLE);
                bool hasCaption = (style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION;
                bool hasThickFrame = (style & NativeMethods.WS_THICKFRAME) != 0;
                bool isZoomed = NativeMethods.IsZoomed(fg);

                NativeMethods.RECT rc;
                if (!NativeMethods.GetWindowRect(fg, out rc)) return false;

                NativeMethods.RECT visRc = rc;
                NativeMethods.RECT dwmRc;
                if (NativeMethods.DwmGetWindowAttribute(
                        fg, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out dwmRc,
                        Marshal.SizeOf(typeof(NativeMethods.RECT))) == 0 &&
                    dwmRc.Right > dwmRc.Left && dwmRc.Bottom > dwmRc.Top)
                {
                    visRc = dwmRc;
                }

                IntPtr mon = NativeMethods.MonitorFromWindow(fg, NativeMethods.MONITOR_DEFAULTTONEAREST);
                NativeMethods.MONITORINFO mi = new NativeMethods.MONITORINFO();
                mi.cbSize = Marshal.SizeOf(mi);
                if (mon == IntPtr.Zero || !NativeMethods.GetMonitorInfo(mon, ref mi)) return false;

                // Covers the whole monitor (with 2 px DWM/DPI rounding tolerance): borderless,
                // F11 browser/video, UWP, or exclusive fullscreen. Checked before the owner test
                // because games commonly use a hidden owner window to stay off the taskbar.
                bool coversMonitor =
                    (rc.Left <= mi.rcMonitor.Left + 2 && rc.Top <= mi.rcMonitor.Top + 2 &&
                     rc.Right >= mi.rcMonitor.Right - 2 && rc.Bottom >= mi.rcMonitor.Bottom - 2) ||
                    (visRc.Left <= mi.rcMonitor.Left + 2 && visRc.Top <= mi.rcMonitor.Top + 2 &&
                     visRc.Right >= mi.rcMonitor.Right - 2 && visRc.Bottom >= mi.rcMonitor.Bottom - 2);
                if (coversMonitor)
                {
                    // Guard: if we switched away from a fullscreen game to a different normal
                    // maximized captioned app while rcWork temporarily matched rcMonitor, exit fullscreen.
                    if (_fullscreenUiHidden && isZoomed && hasCaption && fg != _activeFullscreenHwnd && !IsGameWindow(fg))
                    {
                        return false;
                    }
                    _activeFullscreenHwnd = fg;
                    return true;
                }

                // Normal maximized desktop windows (including custom-chrome Chromium/Electron apps
                // with WS_THICKFRAME) should keep TopBar visible.
                if (isZoomed && (hasCaption || hasThickFrame))
                {
                    return false;
                }

                // Owned windows are dialogs/popups; they never count as fullscreen apps.
                if (NativeMethods.GetWindow(fg, 4) != IntPtr.Zero) return false;

                // A captionless fullscreen app (borderless / F11 / YouTube / VLC / Unreal Engine)
                // clamped or shifted to the work area while our top bar reserved 28 px.
                bool coversWork =
                    (rc.Left <= mi.rcWork.Left + 2 && rc.Top <= mi.rcWork.Top + 2 &&
                     rc.Right >= mi.rcWork.Right - 2 && rc.Bottom >= mi.rcWork.Bottom - 2) ||
                    (visRc.Left <= mi.rcWork.Left + 2 && visRc.Top <= mi.rcWork.Top + 2 &&
                     visRc.Right >= mi.rcWork.Right - 2 && visRc.Bottom >= mi.rcWork.Bottom - 2);
                if (!hasCaption && (!isZoomed || !hasThickFrame) && coversWork)
                {
                    _activeFullscreenHwnd = fg;
                    return true;
                }

                // Fallback for non-zoomed borderless windows without thick frame filling work area.
                if (!hasThickFrame && !isZoomed && coversWork)
                {
                    _activeFullscreenHwnd = fg;
                    return true;
                }

                return false;
            }
            catch
            {
                return false;
            }
        }

        private void ExpandClampedFullscreenWindow()
        {
            try
            {
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero) return;

                uint pid;
                NativeMethods.GetWindowThreadProcessId(fg, out pid);
                if (pid == SelfPid)
                {
                    IntPtr prev = LastExternalForegroundHwnd;
                    if (prev == IntPtr.Zero || !NativeMethods.IsWindow(prev) ||
                        !NativeMethods.IsWindowVisible(prev) || NativeMethods.IsIconic(prev)) return;
                    fg = prev;
                    NativeMethods.GetWindowThreadProcessId(fg, out pid);
                }

                if ((int)pid == (int)SelfPid) return;
                if (!NativeMethods.IsWindowVisible(fg) || NativeMethods.IsIconic(fg)) return;

                StringBuilder sbClass = new StringBuilder(128);
                NativeMethods.GetClassName(fg, sbClass, sbClass.Capacity);
                string cls = sbClass.ToString();
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" ||
                    cls == "Shell_SecondaryTrayWnd" || cls == "XamlExplorerHostIslandWindow" ||
                    cls == "MultitaskingViewFrame" || cls == "ForegroundStaging")
                {
                    return;
                }
                if (IsShellOverlayProcess(pid) || IsScreenshotUiActive()) return;
                if (!NativeMethods.IsOnPrimaryMonitor(fg)) return;

                IntPtr mon = NativeMethods.MonitorFromWindow(fg, NativeMethods.MONITOR_DEFAULTTONEAREST);
                NativeMethods.MONITORINFO mi = new NativeMethods.MONITORINFO();
                mi.cbSize = Marshal.SizeOf(mi);
                if (mon == IntPtr.Zero || !NativeMethods.GetMonitorInfo(mon, ref mi)) return;

                NativeMethods.RECT rc;
                if (!NativeMethods.GetWindowRect(fg, out rc)) return;

                // Already fits the full monitor cleanly (not shifted down or missing the top strip).
                if (rc.Left <= mi.rcMonitor.Left + 1 && rc.Top <= mi.rcMonitor.Top + 1 &&
                    rc.Right >= mi.rcMonitor.Right - 1 && rc.Bottom >= mi.rcMonitor.Bottom - 1 &&
                    rc.Bottom <= mi.rcMonitor.Bottom + 4)
                {
                    return;
                }

                int style = NativeMethods.GetWindowLong(fg, NativeMethods.GWL_STYLE);
                bool hasCaption = (style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION;
                bool hasThickFrame = (style & NativeMethods.WS_THICKFRAME) != 0;
                bool needsBoundsAdjust = (rc.Top > mi.rcMonitor.Top + 1 || rc.Bottom < mi.rcMonitor.Bottom - 1 ||
                                          rc.Left > mi.rcMonitor.Left + 1 || rc.Right < mi.rcMonitor.Right - 1);
                if (!needsBoundsAdjust) return;
                if (hasCaption && hasThickFrame && fg != _activeFullscreenHwnd) return;

                if (fg != _expandedFullscreenHwnd)
                {
                    _expandedFullscreenHwnd = fg;
                    _expandFullscreenAttempts = 0;
                }
                if (_expandFullscreenAttempts >= 4) return;
                _expandFullscreenAttempts++;

                NativeMethods.SetFullMonitorWorkAreaNonBlocking();

                int monW = mi.rcMonitor.Right - mi.rcMonitor.Left;
                int monH = mi.rcMonitor.Bottom - mi.rcMonitor.Top;
                NativeMethods.SetWindowPos(fg, IntPtr.Zero, mi.rcMonitor.Left, mi.rcMonitor.Top, monW, monH,
                    NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);

                NativeMethods.RECT afterRc;
                if (NativeMethods.GetWindowRect(fg, out afterRc))
                {
                    bool stillClamped = (afterRc.Top > mi.rcMonitor.Top + 2 || afterRc.Bottom < mi.rcMonitor.Bottom - 2);
                    if (stillClamped && NativeMethods.IsZoomed(fg))
                    {
                        NativeMethods.ShowWindow(fg, NativeMethods.SW_SHOWNORMAL);
                        NativeMethods.SetWindowPos(fg, IntPtr.Zero, mi.rcMonitor.Left, mi.rcMonitor.Top, monW, monH,
                            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);
                    }
                    else if (stillClamped)
                    {
                        NativeMethods.MoveWindow(fg, mi.rcMonitor.Left, mi.rcMonitor.Top, monW, monH, true);
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// Hides the top bar, native taskbar, dock, widgets, and Stage Manager while a fullscreen
        /// app is in the foreground and brings them back afterwards. Driven both by foreground
        /// WinEvents and a fast 250 ms poll (catching in-place F11 / YouTube / video fullscreen).
        /// </summary>
        public void SyncFullscreenUi()
        {
            if (!_shellReady) return;
            bool fullscreen = IsFullscreenAppActive();
            if (fullscreen == _fullscreenUiHidden)
            {
                if (_fullscreenUiHidden)
                {
                    // Re-enforce hiding the native Windows taskbar if Explorer resurrected it
                    // during a fullscreen game/video, keep work area full, expand any clamped game
                    // window, and keep widgets/Stage Manager/SplitViewDivider hidden.
                    NativeMethods.HideNativeTaskbars(true);
                    NativeMethods.SetFullMonitorWorkAreaNonBlocking();
                    ExpandClampedFullscreenWindow();
                    if (ShouldSuppressFullscreenEdgeReveal())
                    {
                        _fsBarEdgeDwell = 0;
                        _fsDockEdgeDwell = 0;
                        _fsBarArmed = false;
                        _fsDockArmed = false;
                        SetFullscreenEdgeReveal(false, false);
                    }
                    try
                    {
                        if (DesktopWidgets != null && DesktopWidgets.IsVisible) DesktopWidgets.Hide();
                        if (DesktopStacks != null && DesktopStacks.IsVisible) DesktopStacks.Hide();
                        if (QuickLook != null && QuickLook.IsVisible) QuickLook.HideAnimated();
                        if (ClipboardHistory != null && ClipboardHistory.IsVisible) ClipboardHistory.HideAnimated();
                        if (DockFolderPopup != null && DockFolderPopup.IsVisible) DockFolderPopup.HideAnimated();
                        if (NowPlayingPopover != null && NowPlayingPopover.IsVisible) NowPlayingPopover.HideAnimated();
                        if (StageManager != null && StageManager.IsVisible) StageManager.Hide();
                        if (SplitViewDivider != null && SplitViewDivider.IsVisible) SplitViewDivider.Hide();
                    }
                    catch { }
                }
                return;
            }

            if (fullscreen)
            {
                _fullscreenUiHidden = true;
                BackgroundTasksWindow.StopTrayAutoHideWatcher();
                TaskbarTemporarilyShown = false;
                CloseAllPopups();
                try
                {
                    if (Dock != null) Dock.SetFullscreenHidden(true);
                    if (TopBar != null) TopBar.SuspendForFullscreen();
                    if (DesktopWidgets != null && DesktopWidgets.IsVisible) DesktopWidgets.Hide();
                    if (DesktopStacks != null && DesktopStacks.IsVisible) DesktopStacks.Hide();
                    if (StageManager != null && StageManager.IsVisible) StageManager.Hide();
                    if (SplitViewDivider != null && SplitViewDivider.IsVisible) SplitViewDivider.Hide();
                    NativeMethods.HideNativeTaskbars(true);
                    NativeMethods.SetFullMonitorWorkAreaNonBlocking();
                    ExpandClampedFullscreenWindow();
                }
                catch { }
                StartFullscreenEdgeTimer();
            }
            else
            {
                StopFullscreenEdgeTimer();
                _fullscreenUiHidden = false;
                _activeFullscreenHwnd = IntPtr.Zero;
                _expandedFullscreenHwnd = IntPtr.Zero;
                _expandFullscreenAttempts = 0;
                try
                {
                    if (TopBar != null) TopBar.ResumeFromFullscreen();
                    if (Dock != null) Dock.SetFullscreenHidden(false);
                }
                catch { }
                ApplyModuleVisibility();
                try
                {
                    DesktopOrganizer.StartDesktopWatchers(OnDesktopFilesystemChanged);
                }
                catch { }
                try
                {
                    if (Config != null && Config.EnableStageManager && StageManager != null && !StageManager.IsVisible)
                    {
                        StageManager.RefreshShelf();
                        StageManager.Show();
                    }
                }
                catch { }
                try
                {
                    if (SplitViewDivider != null && !SplitViewDivider.IsVisible &&
                        SplitViewDivider.LeftHwnd != IntPtr.Zero && SplitViewDivider.RightHwnd != IntPtr.Zero &&
                        NativeMethods.IsWindow(SplitViewDivider.LeftHwnd) && NativeMethods.IsWindow(SplitViewDivider.RightHwnd))
                    {
                        SplitViewDivider.Show();
                    }
                }
                catch { }
            }
        }

        // ------------------------------------------------- fullscreen edge reveal
        /// <summary>
        /// A fullscreen app hides the menu bar and the Dock, but macOS brings them back when the
        /// pointer rests against the top or bottom edge of the screen (~360 ms dwell prevents
        /// accidental triggers during games or video scrubber interaction).
        /// </summary>
        private void StartFullscreenEdgeTimer()
        {
            if (_fsEdgeTimer != null) return;
            try
            {
                // Arm an edge only if the pointer is not already parked on it. Otherwise a
                // cursor left at the bottom of the screen before the app went fullscreen would
                // reveal the dock immediately and it would look like the dock never hid.
                NativeMethods.POINT pt = new NativeMethods.POINT();
                NativeMethods.RECT mon = NativeMethods.GetPrimaryMonitorRect();
                bool haveCursor = (mon.Bottom > mon.Top) && NativeMethods.GetCursorPos(out pt);
                _fsBarArmed = haveCursor && pt.Y > mon.Top + 60;
                _fsDockArmed = haveCursor && pt.Y < mon.Bottom - 190;
                _fsBarRevealed = false;
                _fsDockRevealed = false;
                _fsBarEdgeDwell = 0;
                _fsDockEdgeDwell = 0;

                Dispatcher ui = Application.Current != null ? Application.Current.Dispatcher : Dispatcher.CurrentDispatcher;
                _fsEdgeTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(120), DispatcherPriority.Background, OnFullscreenEdgeTick, ui);
            }
            catch { _fsEdgeTimer = null; }
        }

        private void StopFullscreenEdgeTimer()
        {
            if (_fsEdgeTimer != null)
            {
                _fsEdgeTimer.Stop();
                _fsEdgeTimer = null;
            }
            SetFullscreenEdgeReveal(false, false);
            _fsBarArmed = false;
            _fsDockArmed = false;
            _fsBarEdgeDwell = 0;
            _fsDockEdgeDwell = 0;
        }

        private void SetFullscreenEdgeReveal(bool bar, bool dock)
        {
            if (bar != _fsBarRevealed)
            {
                _fsBarRevealed = bar;
                try { if (TopBar != null) TopBar.SetFullscreenEdgeRevealed(bar); }
                catch { }
            }
            if (dock != _fsDockRevealed)
            {
                _fsDockRevealed = dock;
                try { if (Dock != null) Dock.SetFullscreenEdgeRevealed(dock); }
                catch { }
            }
        }

        private void OnFullscreenEdgeTick(object sender, EventArgs e)
        {
            if (!_fullscreenUiHidden)
            {
                StopFullscreenEdgeTimer();
                return;
            }

            // Never interrupt fullscreen games (exclusive, borderless, or hidden-cursor)
            // with top/bottom edge-reveal chrome.
            if (ShouldSuppressFullscreenEdgeReveal())
            {
                _fsBarEdgeDwell = 0;
                _fsDockEdgeDwell = 0;
                _fsBarArmed = false;
                _fsDockArmed = false;
                SetFullscreenEdgeReveal(false, false);
                return;
            }

            NativeMethods.POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;
            NativeMethods.RECT mon = NativeMethods.GetPrimaryMonitorRect();
            if (mon.Bottom <= mon.Top || mon.Right <= mon.Left) return;

            bool onPrimaryX = pt.X >= mon.Left && pt.X <= mon.Right;

            // Re-arm an edge once the pointer has left its zone, so the next approach works.
            if (!_fsBarArmed && pt.Y > mon.Top + 60) _fsBarArmed = true;
            if (!_fsDockArmed && pt.Y < mon.Bottom - 190) _fsDockArmed = true;

            bool menuOpen = TopBar != null && TopBar.HasOpenMenu;
            bool wantBar;
            if (menuOpen)
            {
                wantBar = true;
            }
            else if (_fsBarRevealed)
            {
                wantBar = onPrimaryX && pt.Y <= mon.Top + 60;
                if (!wantBar) _fsBarEdgeDwell = 0;
            }
            else if (onPrimaryX && _fsBarArmed && pt.Y <= mon.Top + 1)
            {
                _fsBarEdgeDwell++;
                wantBar = (_fsBarEdgeDwell >= 3); // ~360 ms dwell
            }
            else
            {
                _fsBarEdgeDwell = 0;
                wantBar = false;
            }

            bool dockMenuOpen = Dock != null && Dock.HasOpenContextMenu;
            bool wantDock;
            if (dockMenuOpen)
            {
                wantDock = true;
            }
            else if (_fsDockRevealed)
            {
                wantDock = onPrimaryX && pt.Y >= mon.Bottom - 190;
                if (!wantDock) _fsDockEdgeDwell = 0;
            }
            else if (onPrimaryX && _fsDockArmed && pt.Y >= mon.Bottom - 1)
            {
                _fsDockEdgeDwell++;
                wantDock = (_fsDockEdgeDwell >= 3); // ~360 ms dwell
            }
            else
            {
                _fsDockEdgeDwell = 0;
                wantDock = false;
            }

            // The Alt+Tab panel is a separate window; do not fight it for the edges.
            if (AppSwitcher != null && AppSwitcher.IsVisible)
            {
                wantBar = false;
                wantDock = false;
                _fsBarEdgeDwell = 0;
                _fsDockEdgeDwell = 0;
            }

            SetFullscreenEdgeReveal(wantBar, wantDock);
        }

        public bool IsFullscreenUiHidden
        {
            get { return _fullscreenUiHidden; }
        }

        public void SetSpaceWallpaper(int spaceIndex, string wpPath)
        {
            if (Config.SpaceWallpapers == null) Config.SpaceWallpapers = new List<string>();
            while (Config.SpaceWallpapers.Count <= spaceIndex) Config.SpaceWallpapers.Add("");
            Config.SpaceWallpapers[spaceIndex] = wpPath;
            SaveConfig();
            if (spaceIndex == Config.CurrentSpaceIndex && File.Exists(wpPath)) ApplyWallpaperFile(wpPath);
        }

        public void MoveWindowToSpace(IntPtr hwnd, int targetSpaceIndex)
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd)) return;
            int spaceCount = (Config.Spaces != null && Config.Spaces.Count > 0) ? Config.Spaces.Count : 1;
            if (targetSpaceIndex < 0) targetSpaceIndex = 0;
            if (targetSpaceIndex >= spaceCount) return;

            WindowSpaceMap[hwnd] = targetSpaceIndex;
            if (Config.CurrentSpaceIndex != targetSpaceIndex)
            {
                SwitchToSpace(targetSpaceIndex);
            }
            else
            {
                ApplySpaceVisibility(Config.CurrentSpaceIndex, Config.CurrentSpaceIndex);
            }
            RevealWindowForActivation(hwnd);
            NativeMethods.ForceForegroundWindow(hwnd);
        }

        public void AssignAppToSpace(string appName, int spaceIndex)
        {
            if (string.IsNullOrEmpty(appName)) return;
            if (Config.AppSpaceAssignments == null)
                Config.AppSpaceAssignments = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Config.AppSpaceAssignments[appName] = spaceIndex;
            SaveConfig();
        }

        /// <summary>
        /// Returns -2 when no space assignment exists for the app, -1 for All Spaces,
        /// or a 0-based space index when pinned to a specific desktop space.
        /// </summary>
        public int GetAppSpaceAssignment(string appName)
        {
            if (string.IsNullOrEmpty(appName) || Config.AppSpaceAssignments == null) return -2;
            int s;
            if (Config.AppSpaceAssignments.TryGetValue(appName, out s)) return s;
            return -2;
        }

        public void ClearAppSpaceAssignment(string appName)
        {
            if (string.IsNullOrEmpty(appName) || Config.AppSpaceAssignments == null) return;
            Config.AppSpaceAssignments.Remove(appName);
            SaveConfig();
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

        public void CloseSpace(int index)
        {
            if (Config.Spaces == null || Config.Spaces.Count <= 1 || index < 0 || index >= Config.Spaces.Count) return;

            int fallbackSpace = Math.Max(0, index - 1);
            List<IntPtr> keys = new List<IntPtr>(WindowSpaceMap.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                IntPtr h = keys[i];
                if (WindowSpaceMap[h] == index)
                {
                    WindowSpaceMap[h] = fallbackSpace;
                }
                else if (WindowSpaceMap[h] > index)
                {
                    WindowSpaceMap[h]--;
                }
            }

            if (Config.AppSpaceAssignments != null)
            {
                List<string> appKeys = new List<string>(Config.AppSpaceAssignments.Keys);
                for (int i = 0; i < appKeys.Count; i++)
                {
                    string k = appKeys[i];
                    int s = Config.AppSpaceAssignments[k];
                    if (s == index) Config.AppSpaceAssignments[k] = fallbackSpace;
                    else if (s > index) Config.AppSpaceAssignments[k] = s - 1;
                }
            }

            Config.Spaces.RemoveAt(index);
            if (Config.SpaceWallpapers != null && index < Config.SpaceWallpapers.Count)
            {
                Config.SpaceWallpapers.RemoveAt(index);
            }
            if (Config.CurrentSpaceIndex >= Config.Spaces.Count)
                Config.CurrentSpaceIndex = Config.Spaces.Count - 1;
            SaveConfig();

            SwitchToSpace(Config.CurrentSpaceIndex);
            // Windows of the removed space fell back to another index: refresh visibility even
            // when the current space index itself did not change.
            ApplySpaceVisibility(Config.CurrentSpaceIndex, Config.CurrentSpaceIndex);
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

        private static void InvokeWindowThemeRefresh(Window win)
        {
            if (win == null) return;
            try
            {
                Type t = win.GetType();
                MethodInfo m = t.GetMethod("ApplyThemeVisuals", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (m == null)
                {
                    m = t.GetMethod("ApplyTheme", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
                if (m != null)
                {
                    m.Invoke(win, null);
                }
            }
            catch { }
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
            try { if (TopBar != null) InvokeWindowThemeRefresh(TopBar); } catch { }
            try { if (Dock != null) Dock.ApplyThemeVisuals(); } catch { }
            try { if (DesktopWidgets != null) InvokeWindowThemeRefresh(DesktopWidgets); } catch { }
            try
            {
                if (ControlCenter != null)
                {
                    ControlCenter.ApplyThemeVisuals();
                    if (ControlCenter.IsVisible) ControlCenter.RefreshState();
                }
            }
            catch { }
            try
            {
                if (SoundMenu != null)
                {
                    SoundMenu.ApplyThemeVisuals();
                    if (SoundMenu.IsVisible) SoundMenu.RefreshState();
                }
            }
            catch { }
            try
            {
                if (NowPlayingPopover != null)
                {
                    NowPlayingPopover.ApplyThemeVisuals();
                    if (NowPlayingPopover.IsVisible) NowPlayingPopover.RefreshState();
                }
            }
            catch { }
            try
            {
                if (NetworkMenu != null)
                {
                    NetworkMenu.ApplyThemeVisuals();
                    if (NetworkMenu.IsVisible) NetworkMenu.RefreshState();
                }
            }
            catch { }
            try
            {
                if (CalendarPopup != null)
                {
                    CalendarPopup.ApplyThemeVisuals();
                    if (CalendarPopup.IsVisible) CalendarPopup.RefreshState();
                }
            }
            catch { }
            try { if (Spotlight != null) InvokeWindowThemeRefresh(Spotlight); } catch { }
            try
            {
                if (Launchpad != null)
                {
                    InvokeWindowThemeRefresh(Launchpad);
                    if (Launchpad.IsVisible) Launchpad.OnCatalogUpdated();
                }
            }
            catch { }
            try { if (WindowSwitcher != null) InvokeWindowThemeRefresh(WindowSwitcher); } catch { }
            try
            {
                if (StageManager != null)
                {
                    InvokeWindowThemeRefresh(StageManager);
                    if (StageManager.IsVisible) StageManager.RefreshShelf();
                }
            }
            catch { }
            try { if (SplitViewDivider != null) SplitViewDivider.ApplyThemeVisuals(); } catch { }
            try { if (SplitViewPicker != null) InvokeWindowThemeRefresh(SplitViewPicker); } catch { }
            try { if (AppSwitcher != null) AppSwitcher.ApplyThemeVisuals(); } catch { }
            try { if (OsdHud != null) OsdHud.ApplyThemeVisuals(); } catch { }
            try
            {
                if (SettingsHub != null)
                {
                    if (SettingsHub.IsLoaded) SettingsHub.RefreshAllTabs();
                    else InvokeWindowThemeRefresh(SettingsHub);
                }
            }
            catch { }
            try
            {
                if (AboutWindow != null)
                {
                    InvokeWindowThemeRefresh(AboutWindow);
                }
            }
            catch { }
            try
            {
                if (BackgroundTasks != null)
                {
                    InvokeWindowThemeRefresh(BackgroundTasks);
                    if (BackgroundTasks.IsVisible) BackgroundTasks.RefreshTasks();
                }
            }
            catch { }
            try { if (DesktopStacks != null) DesktopStacks.ApplyThemeVisuals(); } catch { }
            try { if (QuickLook != null) QuickLook.ApplyThemeVisuals(); } catch { }
            try { if (ClipboardHistory != null) ClipboardHistory.ApplyThemeVisuals(); } catch { }
            try { if (DockFolderPopup != null) DockFolderPopup.ApplyThemeVisuals(); } catch { }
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
            }
            catch { }
        }

        public void SetBrightnessOverlay(double percent)
        {
            SimulatedBrightness = Math.Max(20.0, Math.Min(100.0, percent));
            double dimOpacity = (100.0 - SimulatedBrightness) / 115.0;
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
                ScreenDimOverlay.Left = 0;
                ScreenDimOverlay.Top = 0;
                ScreenDimOverlay.Width = SystemParameters.PrimaryScreenWidth;
                ScreenDimOverlay.Height = SystemParameters.PrimaryScreenHeight;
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

                StringBuilder sbCls = new StringBuilder(64);
                NativeMethods.GetClassName(fg, sbCls, sbCls.Capacity);
                string cls = sbCls.ToString();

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

        public void ShowDockFolderPopup(DockAppItem item, FrameworkElement anchor)
        {
            if (item == null) return;

            string folderPath = "";
            if (item.IsDesktopFolder)
            {
                folderPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            }
            else if (item.IsDownloadsFolder)
            {
                folderPath = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            }
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath))
            {
                if (!string.IsNullOrEmpty(item.LaunchArgs) && Directory.Exists(item.LaunchArgs))
                {
                    folderPath = item.LaunchArgs;
                }
            }

            string itemId = item.Id ?? "";
            if (DockFolderPopup != null && DockFolderPopup.IsVisible &&
                string.Equals(_lastDockPopupId, itemId, StringComparison.OrdinalIgnoreCase))
            {
                DockFolderPopup.HideAnimated();
                return;
            }

            Rect anchorRect = Rect.Empty;
            if (anchor != null && anchor.IsLoaded)
            {
                try
                {
                    Point tlPx = anchor.PointToScreen(new Point(0.0, 0.0));
                    double aw = anchor.ActualWidth > 0.0 ? anchor.ActualWidth : 50.0;
                    double ah = anchor.ActualHeight > 0.0 ? anchor.ActualHeight : 50.0;
                    PresentationSource src = PresentationSource.FromVisual(anchor);
                    double dpiX = 1.0;
                    double dpiY = 1.0;
                    if (src != null && src.CompositionTarget != null)
                    {
                        dpiX = src.CompositionTarget.TransformToDevice.M11;
                        dpiY = src.CompositionTarget.TransformToDevice.M22;
                    }
                    else
                    {
                        NativeMethods.GetPrimaryDpiScale(out dpiX, out dpiY);
                    }
                    if (dpiX <= 0.1 || double.IsNaN(dpiX)) dpiX = 1.0;
                    if (dpiY <= 0.1 || double.IsNaN(dpiY)) dpiY = 1.0;
                    anchorRect = new Rect(tlPx.X / dpiX, tlPx.Y / dpiY, aw, ah);
                }
                catch
                {
                    anchorRect = Rect.Empty;
                }
            }

            if (DockFolderPopup == null) DockFolderPopup = new DockFolderPopup();
            CloseAllPopups();
            _lastDockPopupId = itemId;
            string title = !string.IsNullOrEmpty(item.Name) ? item.Name : "Папка";
            DockFolderPopup.ShowForFolder(title, folderPath, anchorRect);
        }

        /// <summary>
        /// True for shell and system surfaces that are drawn fullscreen but are not applications:
        /// the snipping overlay, Start, Search, the IME window, the lock screen. They must never
        /// make the shell think a fullscreen app is running, otherwise taking a screenshot would
        /// remove the menu bar reservation and resize every window mid-capture.
        /// </summary>
        public static bool IsShellOverlayProcess(uint pid)
        {
            string pn = NativeMethods.GetProcessNameSafe(pid);
            if (string.IsNullOrEmpty(pn)) return false;
            return pn.Equals("ScreenClippingHost", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("SnippingTool", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("SnippingToolOverlay", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("ScreenSketch", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("TextInputHost", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("ShellExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("SearchHost", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                   pn.Equals("LockApp", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// True while the Snipping Tool (Win+Shift+S) region picker owns the screen. The dock
        /// must not slide up over the picker or steal clicks from the selection area.
        /// </summary>
        public static bool IsScreenshotUiActive()
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            uint pid;
            NativeMethods.GetWindowThreadProcessId(fg, out pid);
            if (pid == 0) return false;
            string pn = NativeMethods.GetProcessNameSafe(pid);
            if (string.IsNullOrEmpty(pn)) return false;
            bool clippingProcess =
                pn.Equals("ScreenClippingHost", StringComparison.OrdinalIgnoreCase) ||
                pn.Equals("SnippingTool", StringComparison.OrdinalIgnoreCase) ||
                pn.Equals("SnippingToolOverlay", StringComparison.OrdinalIgnoreCase) ||
                pn.Equals("ScreenSketch", StringComparison.OrdinalIgnoreCase);
            if (!clippingProcess) return false;

            // Only the fullscreen region picker counts. The Snipping Tool editor is a normal
            // window: blocking the dock while the user edits a capture was pure annoyance.
            return NativeMethods.CoversWholeMonitor(fg);
        }

        /// <summary>
        /// Records the app the user is looking at, so Alt+Tab can order and preselect apps by
        /// real usage instead of guessing from the window z-order.
        /// </summary>
        public void NoteAppUsed(uint pid)
        {
            if (pid == 0) return;
            lock (_appRecency)
            {
                _appRecency.Remove(pid);
                _appRecency.Insert(0, pid);
                if (_appRecency.Count > 48) _appRecency.RemoveRange(40, _appRecency.Count - 40);
            }
        }

        /// <summary>
        /// Immediately updates per-PID window history and external foreground tracking alongside
        /// MRU recency when the shell explicitly activates a window (e.g. via Alt+Tab or Cmd+`).
        /// </summary>
        public void NoteWindowActivated(uint pid, IntPtr hwnd)
        {
            if (hwnd != IntPtr.Zero && NativeMethods.IsWindow(hwnd))
            {
                if (pid != 0) _lastWindowByPid[pid] = hwnd;
                if (pid != 0 && pid != SelfPid) LastExternalForegroundHwnd = hwnd;
            }
            NoteAppUsed(pid);
        }

        /// <summary>0 for the app in use, larger for older apps, int.MaxValue when unknown.</summary>
        public int GetAppRecencyRank(uint pid)
        {
            lock (_appRecency)
            {
                int i = _appRecency.IndexOf(pid);
                return i < 0 ? int.MaxValue : i;
            }
        }

        /// <summary>
        /// A UWP application draws inside an ApplicationFrameWindow that belongs to
        /// ApplicationFrameHost.exe. The app the user thinks of (Settings, Photos, ...) is the
        /// hosted CoreWindow, so resolve its pid for Alt+Tab ordering, icons and names.
        /// </summary>
        public static uint ResolveHostedAppPid(IntPtr hWnd, uint pid, string cls)
        {
            if (!string.Equals(cls, "ApplicationFrameWindow", StringComparison.OrdinalIgnoreCase)) return pid;
            try
            {
                IntPtr child = NativeMethods.FindWindowEx(hWnd, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
                if (child != IntPtr.Zero)
                {
                    uint cpid;
                    NativeMethods.GetWindowThreadProcessId(child, out cpid);
                    if (cpid != 0)
                    {
                        lock (_hostedAppPidCache)
                        {
                            if (_hostedAppPidCache.Count > 128) _hostedAppPidCache.Clear();
                            _hostedAppPidCache[hWnd] = cpid;
                        }
                        return cpid;
                    }
                }
                lock (_hostedAppPidCache)
                {
                    uint cachedPid;
                    if (_hostedAppPidCache.TryGetValue(hWnd, out cachedPid) && cachedPid != 0)
                    {
                        return cachedPid;
                    }
                }
            }
            catch { }
            return pid;
        }

        /// <summary>
        /// All visible (or space-managed) top-level application windows in Z-order.
        /// Used by Mission Control and Stage Manager so multi-window apps appear properly.
        /// </summary>
        public List<OpenWindowEntry> GetOpenApplicationWindows()
        {
            List<OpenWindowEntry> result = new List<OpenWindowEntry>();
            uint selfPid = SelfPid;

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                bool hiddenBySpaces = IsWindowHiddenBySpaces(hWnd);
                if (!NativeMethods.IsWindowVisible(hWnd) && !hiddenBySpaces) return true;

                if (!hiddenBySpaces)
                {
                    int cloaked = 0;
                    NativeMethods.DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int));
                    if (cloaked != 0) return true;
                }

                int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                bool toolWindow = (exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0;
                bool noActivate = (exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0;
                bool ownedWindow = NativeMethods.GetWindow(hWnd, 4) != IntPtr.Zero;
                bool coversMon = NativeMethods.CoversWholeMonitor(hWnd);
                if ((toolWindow || noActivate || ownedWindow) && !coversMon) return true;

                if (!NativeMethods.IsIconic(hWnd) && !coversMon)
                {
                    NativeMethods.RECT rc;
                    if (NativeMethods.GetWindowRect(hWnd, out rc))
                    {
                        if (rc.Right - rc.Left < 40 || rc.Bottom - rc.Top < 40) return true;
                    }
                }

                uint pid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                if (pid == 0 || pid == selfPid) return true;
                if (IsShellOverlayProcess(pid)) return true;

                StringBuilder sbClass = new StringBuilder(128);
                NativeMethods.GetClassName(hWnd, sbClass, sbClass.Capacity);
                string cls = sbClass.ToString();
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" ||
                    cls == "Windows.UI.Core.CoreWindow" || cls == "CEF-OSC-WIDGET")
                    return true;

                pid = ResolveHostedAppPid(hWnd, pid, cls);
                if (pid == selfPid) return true;

                try
                {
                    string pn = NativeMethods.GetProcessNameSafe(pid);
                    if (string.IsNullOrEmpty(pn)) return true;
                    if (string.Equals(pn, "seelen-ui", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "TextInputHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "SearchHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "ShellExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pn, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    bool isAppFrameHost = string.Equals(pn, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase);
                    string rawTitle = NativeMethods.GetWindowTextSafe(hWnd);
                    if (IsIgnoredChromiumHelperWindow(cls, rawTitle, coversMon))
                    {
                        return true;
                    }
                    string winTitle = rawTitle;
                    if (isAppFrameHost &&
                        (!string.Equals(cls, "ApplicationFrameWindow", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(winTitle)))
                    {
                        return true;
                    }
                    if (string.IsNullOrEmpty(winTitle)) winTitle = pn;

                    bool isExplorerWindow = (cls == "CabinetWClass" || cls == "ExploreWClass");
                    ImageSource icon = isExplorerWindow ? GetIcon("finder.png") : ResolveDynamicIcon(pn, pid);

                    result.Add(new OpenWindowEntry
                    {
                        Hwnd = hWnd,
                        Pid = pid,
                        ProcessName = pn,
                        AppTitle = isExplorerWindow ? "Проводник" : (isAppFrameHost ? winTitle : pn),
                        WindowTitle = winTitle,
                        IsMinimized = NativeMethods.IsIconic(hWnd),
                        Icon = icon
                    });
                }
                catch { }
                return true;
            }, IntPtr.Zero);

            return result;
        }

        /// <summary>
        /// One entry per running application PID, selecting the best active/most-recent window.
        /// Used by the Cmd+Tab / Alt+Tab App Switcher.
        /// </summary>
        public List<OpenWindowEntry> GetOpenAppsForSwitcher()
        {
            List<OpenWindowEntry> all = GetOpenApplicationWindows();
            List<string> order = new List<string>();
            Dictionary<string, OpenWindowEntry> byKey = new Dictionary<string, OpenWindowEntry>(StringComparer.Ordinal);
            Dictionary<string, int> scores = new Dictionary<string, int>(StringComparer.Ordinal);
            int currentSpace = Config.CurrentSpaceIndex;

            for (int i = 0; i < all.Count; i++)
            {
                OpenWindowEntry entry = all[i];
                bool hiddenBySpaces = IsWindowHiddenBySpaces(entry.Hwnd);
                int score = hiddenBySpaces ? 2 : 0;
                if (entry.IsMinimized) score += 1;
                int space;
                if (!hiddenBySpaces && WindowSpaceMap.TryGetValue(entry.Hwnd, out space) && space != currentSpace)
                {
                    score += 1;
                }

                IntPtr lastForPid;
                bool isLastWindow = _lastWindowByPid.TryGetValue(entry.Pid, out lastForPid) && lastForPid == entry.Hwnd;
                score = score * 2 + (isLastWindow ? 0 : 1);

                string groupKey = string.Equals(entry.ProcessName, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)
                    ? ("uwp:" + entry.Hwnd.ToInt64().ToString(CultureInfo.InvariantCulture))
                    : ("pid:" + entry.Pid.ToString(CultureInfo.InvariantCulture));

                int existingScore;
                if (!byKey.ContainsKey(groupKey))
                {
                    order.Add(groupKey);
                    byKey[groupKey] = entry;
                    scores[groupKey] = score;
                }
                else if (scores.TryGetValue(groupKey, out existingScore) && score < existingScore)
                {
                    byKey[groupKey] = entry;
                    scores[groupKey] = score;
                }
            }

            List<OpenWindowEntry> result = new List<OpenWindowEntry>(order.Count);
            for (int i = 0; i < order.Count; i++) result.Add(byKey[order[i]]);
            return result;
        }

        public static bool IsIgnoredChromiumHelperWindow(string cls, string rawTitle, bool coversMon)
        {
            return !coversMon &&
                   string.IsNullOrEmpty(rawTitle) &&
                   string.Equals(cls, "Chrome_WidgetWin_0", StringComparison.OrdinalIgnoreCase);
        }

        private IntPtr GetEffectiveForegroundWindow()
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg != IntPtr.Zero)
            {
                uint pid = 0;
                NativeMethods.GetWindowThreadProcessId(fg, out pid);
                if (pid == SelfPid &&
                    LastExternalForegroundHwnd != IntPtr.Zero &&
                    NativeMethods.IsWindow(LastExternalForegroundHwnd) &&
                    NativeMethods.IsWindowVisible(LastExternalForegroundHwnd) &&
                    !NativeMethods.IsIconic(LastExternalForegroundHwnd))
                {
                    return LastExternalForegroundHwnd;
                }
            }
            return fg;
        }

        // Rapid repeat clicks on the same dock icon (double-click habit) must not undo the
        // previous click, and a slow-starting app must not be launched twice.
        private IntPtr _dockLastClickHwnd = IntPtr.Zero;
        private DateTime _dockLastClickAt = DateTime.MinValue;
        private readonly Dictionary<string, DateTime> _dockLastLaunchAt =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        public void LaunchOrFocusDockItem(DockAppItem item)
        {
            if (item == null || item.IsSeparator) return;

            if (Dock != null)
            {
                item.BounceStartTime = Dock.ElapsedSeconds;
            }

            if (item.IsAppsLauncher || string.Equals(item.LaunchCommand, "@launchpad", StringComparison.OrdinalIgnoreCase))
            {
                ToggleLaunchpad();
                return;
            }

            if (item.IsWindowSwitcher || string.Equals(item.LaunchCommand, "@windows", StringComparison.OrdinalIgnoreCase))
            {
                ToggleWindowSwitcher();
                return;
            }

            if (item.IsTrash || item.IsDesktopFolder || item.IsDownloadsFolder)
            {
                RunProcess(item.LaunchCommand, item.LaunchArgs);
                return;
            }

            // Resolve the window at click time instead of trusting item.ActiveHwnd: the dock
            // refreshes it every 1.5 s, so the cached handle can point at a window that is
            // minimised, hidden on another space or already closed, or at an untitled helper.
            IntPtr rawFg = NativeMethods.GetForegroundWindow();
            bool ownPopupFocused = false;
            if (rawFg != IntPtr.Zero)
            {
                uint rawFgPid = 0;
                NativeMethods.GetWindowThreadProcessId(rawFg, out rawFgPid);
                ownPopupFocused = (rawFgPid == SelfPid);
            }

            IntPtr target = ResolveDockItemWindow(item);
            if (target != IntPtr.Zero)
            {
                item.ActiveHwnd = target;
                if (ownPopupFocused)
                {
                    CloseAllPopups();
                    _dockLastClickHwnd = target;
                    _dockLastClickAt = DateTime.Now;
                    ActivateDockTargetWindow(item, target);
                    return;
                }

                IntPtr effectiveFg = GetEffectiveForegroundWindow();
                IntPtr fgRootOwner = (effectiveFg != IntPtr.Zero)
                    ? NativeMethods.GetAncestor(effectiveFg, NativeMethods.GA_ROOTOWNER)
                    : IntPtr.Zero;
                bool isTargetForeground = (effectiveFg == target) ||
                                          (fgRootOwner != IntPtr.Zero && fgRootOwner == target);
                bool repeatClick = _dockLastClickHwnd == target &&
                                   (DateTime.Now - _dockLastClickAt).TotalMilliseconds <= 400.0;

                if (isTargetForeground && !NativeMethods.IsIconic(target))
                {
                    if (repeatClick)
                    {
                        _dockLastClickAt = DateTime.MinValue;
                    }
                    else
                    {
                        _dockLastClickHwnd = IntPtr.Zero;
                        _dockLastClickAt = DateTime.MinValue;
                        bool minimized = NativeMethods.TryMinimizeWindow(target);
                        if (!minimized && effectiveFg != IntPtr.Zero && effectiveFg != target && fgRootOwner == target)
                        {
                            minimized = NativeMethods.TryMinimizeWindow(effectiveFg);
                        }
                        if (!minimized && !NativeMethods.IsCurrentProcessElevated())
                        {
                            uint mpid = 0;
                            NativeMethods.GetWindowThreadProcessId(target, out mpid);
                            if (mpid != 0)
                            {
                                StringBuilder mcls = new StringBuilder(96);
                                NativeMethods.GetClassName(target, mcls, mcls.Capacity);
                                mpid = ResolveHostedAppPid(target, mpid, mcls.ToString());
                                if (mpid != 0 && NativeMethods.IsProcessElevated(mpid))
                                {
                                    string label = !string.IsNullOrEmpty(item.Name) ? item.Name : "Приложение";
                                    ShowOsd("shield", label + ": окно от админа — перезапустите Tahoe от админа", -1.0);
                                }
                            }
                        }
                    }
                }
                else
                {
                    _dockLastClickHwnd = target;
                    _dockLastClickAt = DateTime.Now;
                    ActivateDockTargetWindow(item, target);
                }
                return;
            }

            // Fallback: check if application is already running and find its window
            if (item.ProcessNames != null && item.ProcessNames.Length > 0)
            {
                for (int p = 0; p < item.ProcessNames.Length; p++)
                {
                    IntPtr foundWnd = FindProcessWindow(item.ProcessNames[p]);
                    if (foundWnd != IntPtr.Zero)
                    {
                        item.ActiveHwnd = foundWnd;
                        ActivateDockTargetWindow(item, foundWnd);
                        return;
                    }
                }
            }

            item.ActiveHwnd = IntPtr.Zero;
            item.IsRunning = false;

            // Slow starters (Electron) take seconds to show a window; a repeated click must not
            // start a second copy of the app.
            string launchKey = item.Id ?? item.LaunchCommand;
            DateTime lastLaunch;
            if (!string.IsNullOrEmpty(launchKey) &&
                _dockLastLaunchAt.TryGetValue(launchKey, out lastLaunch) &&
                (DateTime.Now - lastLaunch).TotalSeconds < 2.0)
            {
                return;
            }
            if (!string.IsNullOrEmpty(launchKey)) _dockLastLaunchAt[launchKey] = DateTime.Now;
            if (item.ProcessNames != null)
            {
                for (int p = 0; p < item.ProcessNames.Length; p++)
                {
                    if (string.Equals(item.ProcessNames[p], "steam", StringComparison.OrdinalIgnoreCase))
                    {
                        Process[] st = Process.GetProcessesByName("steam");
                        bool steamAlive = st != null && st.Length > 0;
                        if (st != null)
                        {
                            for (int si = 0; si < st.Length; si++) { try { st[si].Dispose(); } catch { } }
                        }
                        if (steamAlive)
                        {
                            RunProcess("steam://open/main", "");
                            return;
                        }
                    }
                }
            }
            RunProcess(item.LaunchCommand, item.LaunchArgs);
        }

        private void ActivateDockTargetWindow(DockAppItem item, IntPtr target)
        {
            RevealWindowForActivation(target);
            bool activated = NativeMethods.TryForceForegroundWindow(target);
            uint tpid = 0;
            NativeMethods.GetWindowThreadProcessId(target, out tpid);
            if (tpid != 0)
            {
                StringBuilder tcls = new StringBuilder(96);
                NativeMethods.GetClassName(target, tcls, tcls.Capacity);
                tpid = ResolveHostedAppPid(target, tpid, tcls.ToString());
                if (!activated && !NativeMethods.IsCurrentProcessElevated() &&
                    tpid != 0 && NativeMethods.IsProcessElevated(tpid))
                {
                    string label = (item != null && !string.IsNullOrEmpty(item.Name)) ? item.Name : "Приложение";
                    ShowOsd("shield", label + ": окно от админа — перезапустите Tahoe от админа", -1.0);
                }
                if (tpid != 0 && tpid != SelfPid)
                {
                    NoteWindowActivated(tpid, target);
                }
            }
        }

        private bool TryInspectDockCandidate(IntPtr hWnd, DockAppItem item, out uint resolvedPid, out bool isSpaceHidden, out bool isIconic, out bool hasTitle)
        {
            resolvedPid = 0;
            isSpaceHidden = false;
            isIconic = false;
            hasTitle = false;

            if (hWnd == IntPtr.Zero || !NativeMethods.IsWindow(hWnd)) return false;

            isSpaceHidden = IsWindowHiddenBySpaces(hWnd);
            bool visible = NativeMethods.IsWindowVisible(hWnd);
            isIconic = NativeMethods.IsIconic(hWnd);
            // Never return invisible background/helper windows (e.g. Chrome background service/IME).
            if (!visible && !isSpaceHidden) return false;

            if (!isSpaceHidden)
            {
                int cloaked = 0;
                NativeMethods.DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int));
                if (cloaked != 0) return false;
            }

            bool coversMon = NativeMethods.CoversWholeMonitor(hWnd);
            if (NativeMethods.GetWindow(hWnd, 4) != IntPtr.Zero && !coversMon) return false;

            int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
            if (((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0 ||
                 (exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0) && !coversMon)
            {
                return false;
            }

            if (!isIconic && !isSpaceHidden && !coversMon)
            {
                NativeMethods.RECT rc;
                if (NativeMethods.GetWindowRect(hWnd, out rc))
                {
                    if (rc.Right - rc.Left < 40 || rc.Bottom - rc.Top < 40) return false;
                }
            }

            StringBuilder cls = new StringBuilder(96);
            NativeMethods.GetClassName(hWnd, cls, cls.Capacity);
            string c = cls.ToString();
            if (IsSpaceManagedClass(c) || c == "CEF-OSC-WIDGET") return false;
            if (item != null && item.IsExplorer && c != "CabinetWClass" && c != "ExploreWClass") return false;

            uint pid;
            NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
            if (pid == 0 || pid == SelfPid) return false;
            pid = ResolveHostedAppPid(hWnd, pid, c);
            if (pid == 0 || pid == SelfPid) return false;

            if (item != null && !item.IsExplorer && item.ProcessNames != null && item.ProcessNames.Length > 0)
            {
                string pn = NativeMethods.GetProcessNameSafe(pid);
                if (string.IsNullOrEmpty(pn)) return false;
                bool match = false;
                for (int i = 0; i < item.ProcessNames.Length; i++)
                {
                    if (string.Equals(pn, item.ProcessNames[i], StringComparison.OrdinalIgnoreCase))
                    {
                        match = true;
                        break;
                    }
                }
                if (!match) return false;
            }

            string rawTitle = NativeMethods.GetWindowTextSafe(hWnd);
            if (IsIgnoredChromiumHelperWindow(c, rawTitle, coversMon)) return false;

            hasTitle = !string.IsNullOrEmpty(rawTitle);
            resolvedPid = pid;
            return true;
        }

        /// <summary>
        /// Finds the window a dock icon should activate, right now. Prefers titled visible
        /// windows (and the most recently used window for the process), then minimised or
        /// space-hidden ones, never invisible background/helper windows.
        /// </summary>
        public IntPtr ResolveDockItemWindow(DockAppItem item)
        {
            if (item == null) return IntPtr.Zero;

            IntPtr effectiveFg = GetEffectiveForegroundWindow();
            if (effectiveFg != IntPtr.Zero)
            {
                uint fgPid;
                bool fgSpaceHidden;
                bool fgIconic;
                bool fgHasTitle;
                if (TryInspectDockCandidate(effectiveFg, item, out fgPid, out fgSpaceHidden, out fgIconic, out fgHasTitle))
                {
                    return effectiveFg;
                }
                IntPtr rootOwner = NativeMethods.GetAncestor(effectiveFg, NativeMethods.GA_ROOTOWNER);
                if (rootOwner != IntPtr.Zero && rootOwner != effectiveFg &&
                    TryInspectDockCandidate(rootOwner, item, out fgPid, out fgSpaceHidden, out fgIconic, out fgHasTitle))
                {
                    return rootOwner;
                }
            }

            uint cachedPid;
            bool cachedSpaceHidden;
            bool cachedIconic;
            bool cachedHasTitle;
            IntPtr cached = item.ActiveHwnd;
            if (cached != IntPtr.Zero &&
                TryInspectDockCandidate(cached, item, out cachedPid, out cachedSpaceHidden, out cachedIconic, out cachedHasTitle) &&
                cachedHasTitle && !cachedSpaceHidden && !cachedIconic)
            {
                IntPtr mruForPid;
                if (!_lastWindowByPid.TryGetValue(cachedPid, out mruForPid) || mruForPid == cached || !NativeMethods.IsWindow(mruForPid))
                {
                    return cached;
                }
            }

            string[] names = item.ProcessNames;
            if (!item.IsExplorer && (names == null || names.Length == 0)) return IntPtr.Zero;

            IntPtr bestHwnd = IntPtr.Zero;
            int bestScore = int.MaxValue;

            try
            {
                NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    uint pid;
                    bool isSpaceHidden;
                    bool isIconic;
                    bool hasTitle;
                    if (!TryInspectDockCandidate(hWnd, item, out pid, out isSpaceHidden, out isIconic, out hasTitle))
                    {
                        return true;
                    }

                    int rank;
                    if (hasTitle)
                    {
                        if (!isSpaceHidden && !isIconic) rank = 0;
                        else if (isIconic && !isSpaceHidden) rank = 1;
                        else rank = 2;
                    }
                    else
                    {
                        if (!isSpaceHidden && !isIconic) rank = 3;
                        else if (isIconic && !isSpaceHidden) rank = 4;
                        else rank = 5;
                    }

                    IntPtr lastForPid;
                    bool isLastWindow = _lastWindowByPid.TryGetValue(pid, out lastForPid) && lastForPid == hWnd;
                    int score = rank * 2 + (isLastWindow ? 0 : 1);

                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestHwnd = hWnd;
                        if (score == 0) return false;
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }

            return bestHwnd;
        }

        public static void RunProcess(string cmd, string args)
        {
            RunProcessEx(cmd, args, false);
        }

        public static IntPtr FindProcessWindow(string processName)
        {
            if (string.IsNullOrEmpty(processName)) return IntPtr.Zero;
            IntPtr foundTitled = IntPtr.Zero;
            IntPtr foundUntitled = IntPtr.Zero;
            uint selfPid = Instance != null ? Instance.SelfPid : 0;
            try
            {
                NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lp)
                {
                    if (hWnd == IntPtr.Zero || !NativeMethods.IsWindow(hWnd)) return true;
                    bool hiddenBySpace = Instance != null && Instance.IsWindowHiddenBySpaces(hWnd);
                    if (!NativeMethods.IsWindowVisible(hWnd) && !hiddenBySpace) return true;

                    if (!hiddenBySpace)
                    {
                        int cloaked = 0;
                        NativeMethods.DwmGetWindowAttribute(hWnd, 14, out cloaked, sizeof(int));
                        if (cloaked != 0) return true;
                    }

                    bool coversMon = NativeMethods.CoversWholeMonitor(hWnd);
                    if (NativeMethods.GetWindow(hWnd, 4) != IntPtr.Zero && !coversMon) return true;

                    int exStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_EXSTYLE);
                    bool toolWindow = (exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0;
                    bool noActivate = (exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0;
                    if ((toolWindow || noActivate) && !coversMon) return true;

                    bool isIconic = NativeMethods.IsIconic(hWnd);
                    if (!isIconic && !hiddenBySpace && !coversMon)
                    {
                        NativeMethods.RECT rc;
                        if (NativeMethods.GetWindowRect(hWnd, out rc))
                        {
                            if (rc.Right - rc.Left < 40 || rc.Bottom - rc.Top < 40) return true;
                        }
                    }

                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                    if (pid == 0 || (selfPid != 0 && pid == selfPid)) return true;

                    StringBuilder cls = new StringBuilder(96);
                    NativeMethods.GetClassName(hWnd, cls, cls.Capacity);
                    string clsName = cls.ToString();
                    if (IsSpaceManagedClass(clsName) || clsName == "CEF-OSC-WIDGET") return true;

                    pid = ResolveHostedAppPid(hWnd, pid, clsName);
                    if (pid == 0 || (selfPid != 0 && pid == selfPid)) return true;

                    string pn = NativeMethods.GetProcessNameSafe(pid);
                    if (string.IsNullOrEmpty(pn) || !string.Equals(pn, processName, StringComparison.OrdinalIgnoreCase)) return true;

                    string rawTitle = NativeMethods.GetWindowTextSafe(hWnd);
                    if (IsIgnoredChromiumHelperWindow(clsName, rawTitle, coversMon)) return true;

                    if (!string.IsNullOrEmpty(rawTitle))
                    {
                        foundTitled = hWnd;
                        return false;
                    }
                    if (foundUntitled == IntPtr.Zero) foundUntitled = hWnd;
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return foundTitled != IntPtr.Zero ? foundTitled : foundUntitled;
        }

        public static void RunProcessEx(string cmd, string args, bool asAdmin)
        {
            try
            {
                if (string.IsNullOrEmpty(cmd)) return;
                if (string.Equals(cmd, "@launchpad", StringComparison.OrdinalIgnoreCase))
                {
                    if (Instance != null) Instance.ToggleLaunchpad();
                    return;
                }
                if (string.Equals(cmd, "@windows", StringComparison.OrdinalIgnoreCase))
                {
                    if (Instance != null) Instance.ToggleWindowSwitcher();
                    return;
                }
                if (string.Equals(cmd, "@settings", StringComparison.OrdinalIgnoreCase))
                {
                    if (Instance != null) Instance.ShowLauncherSettings();
                    return;
                }

                if (cmd.IndexOf('\\') >= 0 && !File.Exists(cmd) && Instance != null)
                {
                    string exeName = IOPath.GetFileName(cmd);
                    for (int i = 0; i < Instance.InstalledApps.Count; i++)
                    {
                        AppCatalogEntry entry = Instance.InstalledApps[i];
                        if (string.Equals(IOPath.GetFileName(entry.Cmd), exeName, StringComparison.OrdinalIgnoreCase))
                        {
                            cmd = entry.Cmd;
                            if (string.IsNullOrEmpty(args)) args = entry.Args;
                            break;
                        }
                    }
                }
                string workDir = "";
                bool fileExists = File.Exists(cmd);
                if (fileExists)
                {
                    workDir = IOPath.GetDirectoryName(cmd) ?? "";
                }
                if (!asAdmin && NativeMethods.IsCurrentProcessElevated())
                {
                    if (NativeMethods.TryShellExecuteViaExplorer(cmd, args, workDir))
                    {
                        return;
                    }
                }
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = cmd;
                if (!string.IsNullOrEmpty(args)) psi.Arguments = args;
                if (!string.IsNullOrEmpty(workDir)) psi.WorkingDirectory = workDir;
                psi.UseShellExecute = true;
                if (asAdmin) psi.Verb = "runas";
                try
                {
                    using (Process p = Process.Start(psi)) { }
                }
                catch
                {
                    if (!asAdmin && fileExists)
                    {
                        ProcessStartInfo directPsi = new ProcessStartInfo();
                        directPsi.FileName = cmd;
                        if (!string.IsNullOrEmpty(args)) directPsi.Arguments = args;
                        if (!string.IsNullOrEmpty(workDir)) directPsi.WorkingDirectory = workDir;
                        directPsi.UseShellExecute = false;
                        using (Process p = Process.Start(directPsi)) { }
                    }
                }
            }
            catch { }
        }

        public static void OpenFileLocation(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (File.Exists(path))
                {
                    RunProcess("explorer.exe", "/select,\"" + path + "\"");
                }
                else if (Directory.Exists(path))
                {
                    RunProcess("explorer.exe", "\"" + path + "\"");
                }
            }
            catch { }
        }
    }

}
