# ==============================================================================
# Tahoe Liquid Glass Launcher & Shell — Automated Build & STA Verification Suite
# ==============================================================================
$ErrorActionPreference = 'Stop'
$rootDir = Split-Path -Parent $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpfDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'
$exePath = Join-Path $rootDir 'MacOSTahoe.exe'

Write-Host '[1/3] Running strict C# 5.0 compile check (/warn:4 /warnaserror+)...' -ForegroundColor Cyan
$srcFiles = (Get-ChildItem -Path (Join-Path $rootDir 'src') -Recurse -Filter *.cs).FullName
$tmpOut = Join-Path $env:TEMP 'tahoe_verify_strict.exe'
try {
    & $csc /nologo /target:winexe /warn:4 /warnaserror+ /codepage:65001 /utf8output "/out:$tmpOut" `
        "/r:$wpfDir\PresentationCore.dll" `
        "/r:$wpfDir\PresentationFramework.dll" `
        "/r:$wpfDir\WindowsBase.dll" `
        /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Xaml.dll `
        /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Drawing.dll `
        /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Data.dll `
        /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Xml.dll `
        /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Web.Extensions.dll `
        /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Management.dll `
        /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.IO.Compression.dll `
        /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.IO.Compression.FileSystem.dll `
        $srcFiles
    if ($LASTEXITCODE -ne 0) {
        throw "Strict compilation failed with exit code $LASTEXITCODE"
    }
    Write-Host 'STRICT_COMPILE_OK=True' -ForegroundColor Green
}
finally {
    Remove-Item -LiteralPath $tmpOut -ErrorAction SilentlyContinue
}

if (-not (Test-Path -LiteralPath $exePath)) {
    throw "Missing binary at $exePath. Run build.ps1 first."
}

Write-Host '[2/3] Running STA regression tests against MacOSTahoe.exe...' -ForegroundColor Cyan
$staScript = @'
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase, System.IO.Compression, System.IO.Compression.FileSystem

$exe = 'EXE_PATH_TOKEN'
$root = 'ROOT_DIR_TOKEN'
$asm = [System.Reflection.Assembly]::LoadFrom($exe)

# 1. IThemeRefreshable contract & invocation across all windows/controls
$tITheme = [MacOSTahoe.IThemeRefreshable]
$themeTypes = @(
    'AboutSystemWindow', 'AppSwitcherWindow', 'BackgroundTasksWindow', 'CalendarWidgetWindow',
    'ClipboardHistoryWindow', 'ControlCenterWindow', 'DesktopStacksWindow', 'DesktopWidgetsWindow',
    'DockFolderPopup', 'DockWindow', 'LauncherSettingsWindow', 'LaunchpadWindow',
    'NetworkMenuWindow', 'NowPlayingPopoverWindow', 'OsdHudWindow', 'QuickLookWindow',
    'SoundMenuWindow', 'SplitViewDividerWindow', 'SplitViewPickerWindow', 'SpotlightWindow',
    'StageManagerWindow', 'TopBarWindow', 'WindowSwitcherWindow',
    'NotificationBannerWindow', 'InteractiveMediaScrubber', 'SessionSwitcherBadge'
)

$sc = New-Object MacOSTahoe.ShellController
[MacOSTahoe.ShellController]::Instance = $sc
$sc.BaseDir = $root
$sc.IconsDir = Join-Path $root 'icons_png'
$sc.WallpapersDir = Join-Path $root 'wallpapers'
$sc.Config = New-Object MacOSTahoe.LauncherConfig
$sc.LoadConfig()
$sc.IsCleanShutdown = $true

foreach ($name in $themeTypes) {
    $tp = $asm.GetType("MacOSTahoe.$name")
    if ($null -eq $tp) { throw "Missing type $name" }
    if (-not $tITheme.IsAssignableFrom($tp)) { throw "$name does not implement IThemeRefreshable" }
    $inst = [Activator]::CreateInstance($tp)
    ([MacOSTahoe.IThemeRefreshable]$inst).ApplyThemeVisuals()
    if ($inst -is [System.Windows.Window]) { $inst.Close() }
}
$secBar = New-Object MacOSTahoe.SecondaryTopBarWindow([MacOSTahoe.ScreenHelper]::GetPrimaryMonitor())
$secBar.ApplyThemeVisuals()
$secBar.Close()
$dwmHost = New-Object MacOSTahoe.DwmPreviewHostWindow($true)
$dwmHost.ApplyThemeVisuals()
$dwmHost.HidePreview()
$dwmHost.Close()
Write-Host ("THEME_OK=" + ($themeTypes.Count + 2))

# 2. ScreenHelper
$mons = [MacOSTahoe.ScreenHelper]::GetAllMonitors()
$actMon = [MacOSTahoe.ScreenHelper]::GetActiveMonitor()
if ($mons.Count -lt 1 -or $null -eq $actMon) { throw 'ScreenHelper returned no monitors' }
Write-Host "SCREEN_OK=$($mons.Count) ACTIVE=$($actMon.BoundsDip.Width)x$($actMon.BoundsDip.Height)"

# 3. WindowThumbnailHelper & NativeMethods
$emptyCls = [MacOSTahoe.NativeMethods]::GetClassNameSafe([IntPtr]::Zero)
if ($emptyCls -ne '') { throw 'GetClassNameSafe failed for zero handle' }
[MacOSTahoe.WindowThumbnailHelper]::PruneDeadWindows()
Write-Host 'WIN32_THUMB_OK=True'

# 4. BrightnessHelper, PowerHelper, GlobalMenuHelper, WinRtPdfHelper
$bat = [MacOSTahoe.PowerHelper]::GetStatus()
$null = [MacOSTahoe.GlobalMenuHelper]::ReadTopLevelMenus([IntPtr]::Zero)
$pdfAvail = [MacOSTahoe.WinRtPdfHelper]::IsAvailable()
$null = [MacOSTahoe.BrightnessHelper]::HasHardwareSupport
Write-Host "HW_OK=True HAS_BAT=$($bat.HasBattery) PDF_WINRT=$pdfAvail"

# 5. Spotlight 2.0: fuzzy, RU<->EN layout, currency, frecency
$ru = [MacOSTahoe.SpotlightWindow]::ConvertKeyboardLayout('ghbdtn')
$expectedRu = [string]([char]0x043F) + [char]0x0440 + [char]0x0438 + [char]0x0432 + [char]0x0435 + [char]0x0442
if ($ru -ne $expectedRu) { throw "Layout conversion failed: $ru" }
$yo = [MacOSTahoe.SpotlightWindow]::ConvertKeyboardLayout([string][char]96)
if ($yo -ne [string][char]0x0451) { throw "Yo conversion failed: $yo" }
$fz = [MacOSTahoe.SpotlightWindow]::ComputeFuzzyScore('Telegram', 'tlgrm', '')
if ($fz -ge 100) { throw "Fuzzy score too high: $fz" }
$cur = [MacOSTahoe.SpotlightWindow]::TryBuildCurrencyResult('100 usd to rub')
if ($null -eq $cur -or -not $cur.HeroValue.EndsWith('RUB')) { throw 'Currency converter failed' }
$oleHits = [MacOSTahoe.SpotlightWindow]::QueryWindowsSearchIndex('explorer', 3)
Write-Host "SPOTLIGHT_OK=True RU=$ru FUZZY=$fz CUR=$($cur.HeroValue) SEARCH_HITS=$($oleHits.Count)"

# 6. Quick Look 2.0: Markdown, Syntax Highlighting, ZIP preview
$mdDoc = [MacOSTahoe.QuickLookWindow]::BuildMarkdownDocument("# Title`n- item **bold**", $true)
$codeDoc = [MacOSTahoe.QuickLookWindow]::BuildHighlightedCodeDocument('public class Test { return 42; }', $true)
if ($mdDoc.Blocks.Count -lt 2 -or $codeDoc.Blocks.Count -lt 1) { throw 'QuickLook FlowDocument generation failed' }
$tmpZip = Join-Path $env:TEMP 'tahoe_ql_test.zip'
try {
    if (Test-Path $tmpZip) { Remove-Item $tmpZip -Force }
    $za = [System.IO.Compression.ZipFile]::Open($tmpZip, [System.IO.Compression.ZipArchiveMode]::Create)
    $entry = $za.CreateEntry('folder/hello.txt')
    $sw = New-Object System.IO.StreamWriter($entry.Open())
    $sw.Write('hello world')
    $sw.Dispose()
    $za.Dispose()
    $ql = New-Object MacOSTahoe.QuickLookWindow
    $ql.ShowForPath($tmpZip)
    $ql.Close()
} finally {
    Remove-Item $tmpZip -ErrorAction SilentlyContinue
}
Write-Host 'QUICKLOOK_OK=True'

# 7. Atomic config save + .bak recovery
$tmpCfgDir = Join-Path $env:TEMP ('tahoe_cfg_test_' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $tmpCfgDir | Out-Null
try {
    $scTest = New-Object MacOSTahoe.ShellController
    $scTest.ConfigPath = Join-Path $tmpCfgDir 'config.json'
    $scTest.Config = New-Object MacOSTahoe.LauncherConfig
    $scTest.Config.QuickNoteText = 'ORIGINAL_NOTE'
    $scTest.SaveConfig()
    $scTest.Config.QuickNoteText = 'UPDATED_NOTE'
    $scTest.SaveConfig()
    if (-not (Test-Path ($scTest.ConfigPath + '.bak'))) { throw 'Missing config.json.bak' }
    # Corrupt primary config.json and verify automatic recovery from .bak
    [System.IO.File]::WriteAllText($scTest.ConfigPath, '{BROKEN_JSON', [System.Text.Encoding]::UTF8)
    $scTest.LoadConfig()
    if ($scTest.Config.QuickNoteText -ne 'ORIGINAL_NOTE') { throw "Backup recovery failed: '$($scTest.Config.QuickNoteText)'" }
} finally {
    Remove-Item -LiteralPath $tmpCfgDir -Recurse -Force -ErrorAction SilentlyContinue
}
Write-Host 'ATOMIC_CONFIG_OK=True'

# 8. Customizable Hotkeys & BackgroundTasks scan
$defs = [MacOSTahoe.LauncherConfig]::CreateDefaultHotkeys()
if ($defs.Count -lt 9) { throw 'Default hotkeys incomplete' }
$bg = New-Object MacOSTahoe.BackgroundTasksWindow
$bg.RefreshTasks()
$bg.Close()
Write-Host "HOTKEYS_OK=$($defs.Count) BG_OK=True"

# 9. ShellIconHelper & ShellLinkHelper & AutostartService
$ico = [MacOSTahoe.ShellIconHelper]::ExtractShellIcon('C:\Windows\explorer.exe', [int[]]@(4, 2))
if ($null -eq $ico -or -not $ico.IsFrozen) { throw 'ShellIconHelper failed' }
$null = [MacOSTahoe.AutostartService]::IsAutostartEnabled()
Write-Host "HELPERS_OK=True ICON=$($ico.PixelWidth)x$($ico.PixelHeight)"

# 10. Liquid Glass 2.0 Redesign: WallpaperVibrancyHelper, Shortcut Symbols, Traffic Lights & Zero-Brand-Leak Audit
$wpDark = [MacOSTahoe.WallpaperVibrancyHelper]::GetBlurredWallpaper($true)
$wpLight = [MacOSTahoe.WallpaperVibrancyHelper]::GetBlurredWallpaper($false)
$wpBrush = [MacOSTahoe.WallpaperVibrancyHelper]::CreateBackdropBrush([System.Windows.Rect]::new(100, 100, 320, 240), $true, 0.92)
if ($null -eq $wpBrush -or -not $wpBrush.IsFrozen) { throw 'WallpaperVibrancyHelper.CreateBackdropBrush failed' }
$scCompact = [MacOSTahoe.LiquidGlassTheme]::FormatShortcutHint('Ctrl+Alt+Space', $true)
$scFull = [MacOSTahoe.LiquidGlassTheme]::FormatShortcutHint('Ctrl+Alt+Space', $false)
if ($scCompact -ne ([string][char]0x2303 + [char]0x2325 + [char]0x2423) -or $scFull -ne 'Ctrl+Alt+Space') {
    throw "FormatShortcutHint mismatch: compact='$scCompact' full='$scFull'"
}
$tl = [MacOSTahoe.LiquidGlassTheme]::CreateTrafficLights({ }, $null, $null)
if ($null -eq $tl -or $tl.Children.Count -ne 3) { throw 'CreateTrafficLights failed' }
$leaks = Get-ChildItem -Path (Join-Path $root 'src\Views') -Filter *.cs | ForEach-Object {
    Select-String -Path $_.FullName -Pattern '"[^"]*(macOS|About This Mac|Apple)[^"]*"' -CaseSensitive:$false
} | Where-Object { $_.Line -notmatch 'MacOSTahoe|macOS\.exe|apple\.png|MacOS\b' }
if ($leaks.Count -gt 0) {
    throw ("User-visible restricted branding strings found in src/Views: " + ($leaks | ForEach-Object { "$($_.Filename):$($_.LineNumber)" } -join ', '))
}
Write-Host ("REDESIGN_OK=True WP_DARK=" + ($null -ne $wpDark) + " WP_LIGHT=" + ($null -ne $wpLight) + " LEAKS=0")
'@
$staScript = $staScript.Replace('EXE_PATH_TOKEN', $exePath).Replace('ROOT_DIR_TOKEN', $rootDir)
$tmpSta = Join-Path $env:TEMP 'tahoe_verify_sta.ps1'
[System.IO.File]::WriteAllText($tmpSta, $staScript, (New-Object System.Text.UTF8Encoding($false)))
try {
    powershell -NoProfile -STA -ExecutionPolicy Bypass -File $tmpSta
    if ($LASTEXITCODE -ne 0) { throw "STA regression suite failed with exit code $LASTEXITCODE" }
} finally {
    Remove-Item -LiteralPath $tmpSta -ErrorAction SilentlyContinue
}

Write-Host '[3/3] Checking protected assets...' -ForegroundColor Cyan
$assetDiff = git -C $rootDir diff -- icons icons_png wallpapers
if ($assetDiff) {
    throw "Protected assets modified: $assetDiff"
}
Write-Host 'ALL_VERIFY_CHECKS_PASSED=True' -ForegroundColor Green
