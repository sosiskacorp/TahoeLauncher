using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MacOSTahoe
{
    public class NowPlayingInfo
    {
        public string Title = "Музыка не играет";
        public string Artist = "Запустите Яндекс Музыку или плеер";
        public string Album = "";
        public string SourceApp = "Аудио";
        public ImageSource CoverImage = null;
        public int PositionSeconds = 0;
        public int DurationSeconds = 180; // default 3 min
        public bool IsPlaying = false;
        public bool HasActiveMedia = false;
    }

    public class NowPlayingManager
    {
        public static readonly NowPlayingManager Instance = new NowPlayingManager();

        public NowPlayingInfo CurrentInfo { get; private set; }
        public event Action MediaUpdated;

        private DispatcherTimer _uiTimer;
        private int _querying = 0;
        private DateTime _lastCoverModified = DateTime.MinValue;
        private long _lastCoverLength = -1;

        public NowPlayingManager()
        {
            CurrentInfo = new NowPlayingInfo();

            // Local 1-second UI timer for smooth progress ticks.
            // Started only while a media UI (Control Center / Sound menu) is visible:
            // every poll spawns powershell.exe, so background polling is pure waste.
            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0) };
            _uiTimer.Tick += OnUiTimerTick;
        }

        private int _activeViews = 0;

        /// <summary>Called by a window when its media UI becomes visible.</summary>
        public void Acquire()
        {
            _activeViews++;
            if (_activeViews == 1)
            {
                _uiTimer.Start();
                QueryMediaStateAsync();
            }
        }

        /// <summary>Called by a window when its media UI is hidden.</summary>
        public void Release()
        {
            if (_activeViews > 0) _activeViews--;
            if (_activeViews == 0)
            {
                _uiTimer.Stop();
            }
        }

        public void Stop()
        {
            _activeViews = 0;
            if (_uiTimer != null) _uiTimer.Stop();
        }

        private int _pollCounter = 0;
        private void OnUiTimerTick(object sender, EventArgs e)
        {
            if (CurrentInfo.IsPlaying && CurrentInfo.HasActiveMedia)
            {
                if (CurrentInfo.DurationSeconds > 0 && CurrentInfo.PositionSeconds < CurrentInfo.DurationSeconds)
                {
                    CurrentInfo.PositionSeconds++;
                }
                if (MediaUpdated != null) MediaUpdated();
            }

            _pollCounter++;
            if (_pollCounter >= 2) // Sync with GSMTC every 2 seconds
            {
                _pollCounter = 0;
                QueryMediaStateAsync();
            }
        }

        public void QueryMediaStateAsync()
        {
            if (Interlocked.CompareExchange(ref _querying, 1, 0) != 0) return;

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string scriptPath = GetScriptPath();
                    if (!File.Exists(scriptPath)) EnsureScriptExists(scriptPath);

                    string output;
                    int exitCode;
                    bool ok = NativeMethods.RunHiddenProcess(
                        "powershell.exe",
                        "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\" -Action Get",
                        4000, out output, out exitCode);

                    if (ok && !string.IsNullOrEmpty(output) && output.Contains("MEDIA_DATA|"))
                    {
                        ParseMediaDataLine(output);
                    }
                    else
                    {
                        FallbackScanProcessTitles();
                    }
                }
                catch
                {
                    FallbackScanProcessTitles();
                }
                finally
                {
                    Interlocked.Exchange(ref _querying, 0);
                }
            });
        }

        private void ParseMediaDataLine(string output)
        {
            try
            {
                string[] lines = output.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.StartsWith("MEDIA_DATA|"))
                    {
                        string[] parts = line.Split('|');
                        if (parts.Length >= 9)
                        {
                            string title = parts[1].Trim();
                            string artist = parts[2].Trim();
                            string album = parts[3].Trim();
                            string app = parts[4].Trim();
                            string status = parts[5].Trim();
                            int posSec = 0;
                            int endSec = 0;
                            int.TryParse(parts[6].Trim(), out posSec);
                            int.TryParse(parts[7].Trim(), out endSec);
                            bool hasThumb = (parts[8].Trim() == "1");

                            // App formatting
                            string sourceApp = "Медиаплеер";
                            if (app.Contains("yandex.desktop.music") || app.Contains("YandexMusic") || app.Contains("музык"))
                                sourceApp = "Яндекс Музыка";
                            else if (app.Contains("Spotify"))
                                sourceApp = "Spotify";
                            else if (app.Contains("chrome") || app.Contains("edge") || app.Contains("browser"))
                                sourceApp = "Браузер";
                            else if (!string.IsNullOrEmpty(app))
                                sourceApp = app;

                            bool isPlaying = (status.Equals("Playing", StringComparison.OrdinalIgnoreCase));

                            // Load cover if present
                            ImageSource cover = null;
                            if (hasThumb)
                            {
                                cover = TryLoadCoverImage();
                            }

                            // Update on UI thread
                            if (Application.Current != null && Application.Current.Dispatcher != null && !Application.Current.Dispatcher.HasShutdownStarted)
                            {
                                Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                                {
                                    CurrentInfo.HasActiveMedia = true;
                                    CurrentInfo.Title = string.IsNullOrEmpty(title) ? "Аудиотрек" : title;
                                    CurrentInfo.Artist = string.IsNullOrEmpty(artist) ? sourceApp : artist;
                                    CurrentInfo.Album = album;
                                    CurrentInfo.SourceApp = sourceApp;
                                    CurrentInfo.IsPlaying = isPlaying;
                                    if (posSec >= 0) CurrentInfo.PositionSeconds = posSec;
                                    if (endSec > 0) CurrentInfo.DurationSeconds = endSec;
                                    else CurrentInfo.DurationSeconds = 180;
                                    CurrentInfo.CoverImage = cover;

                                    if (MediaUpdated != null) MediaUpdated();
                                }));
                            }
                            return;
                        }
                    }
                }
            }
            catch { }
        }

        private ImageSource TryLoadCoverImage()
        {
            try
            {
                string thumbPath = Path.Combine(Path.GetTempPath(), "tahoe_cover.jpg");
                if (File.Exists(thumbPath))
                {
                    FileInfo fi = new FileInfo(thumbPath);
                    if (fi.Length > 0 && (fi.LastWriteTimeUtc != _lastCoverModified || fi.Length != _lastCoverLength || CurrentInfo.CoverImage == null))
                    {
                        _lastCoverModified = fi.LastWriteTimeUtc;
                        _lastCoverLength = fi.Length;
                        byte[] bytes = File.ReadAllBytes(thumbPath);
                        using (MemoryStream ms = new MemoryStream(bytes))
                        {
                            BitmapImage bmp = new BitmapImage();
                            bmp.BeginInit();
                            bmp.CacheOption = BitmapCacheOption.OnLoad;
                            bmp.StreamSource = ms;
                            bmp.EndInit();
                            bmp.Freeze();
                            return bmp;
                        }
                    }
                    else if (CurrentInfo.CoverImage != null)
                    {
                        return CurrentInfo.CoverImage;
                    }
                }
            }
            catch { }
            return null;
        }

        private void FallbackScanProcessTitles()
        {
            bool found = false;
            Process[] yandexProcs = null;
            try
            {
                yandexProcs = Process.GetProcessesByName("Яндекс Музыка");
                if (yandexProcs.Length == 0)
                {
                    yandexProcs = Process.GetProcessesByName("YandexMusic");
                }

                for (int i = 0; i < yandexProcs.Length; i++)
                {
                    string winTitle = yandexProcs[i].MainWindowTitle;
                    if (!string.IsNullOrEmpty(winTitle) && !string.Equals(winTitle, "Яндекс Музыка", StringComparison.OrdinalIgnoreCase))
                    {
                        SetFallbackTrack(winTitle, "Яндекс Музыка");
                        found = true;
                        break;
                    }
                }
            }
            catch { }
            finally
            {
                if (yandexProcs != null)
                {
                    for (int i = 0; i < yandexProcs.Length; i++)
                    {
                        try { if (yandexProcs[i] != null) yandexProcs[i].Dispose(); } catch { }
                    }
                }
            }

            if (!found)
            {
                if (Application.Current != null && Application.Current.Dispatcher != null && !Application.Current.Dispatcher.HasShutdownStarted)
                {
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        CurrentInfo.HasActiveMedia = false;
                        CurrentInfo.IsPlaying = false;
                        CurrentInfo.Title = "Музыка не играет";
                        CurrentInfo.Artist = "Запустите Яндекс Музыку или плеер";
                        CurrentInfo.Album = "";
                        CurrentInfo.SourceApp = "Аудио";
                        CurrentInfo.CoverImage = null;
                        CurrentInfo.PositionSeconds = 0;
                        CurrentInfo.DurationSeconds = 180;
                        if (MediaUpdated != null) MediaUpdated();
                    }));
                }
            }
        }

        private void SetFallbackTrack(string raw, string source)
        {
            string title = raw.Trim();
            string artist = source;
            if (title.Contains(" — "))
            {
                string[] parts = title.Split(new string[] { " — " }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                {
                    artist = parts[0].Trim();
                    title = parts[1].Trim();
                }
            }
            else if (title.Contains(" - "))
            {
                string[] parts = title.Split(new string[] { " - " }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                {
                    artist = parts[0].Trim();
                    title = parts[1].Trim();
                }
            }

            if (Application.Current != null && Application.Current.Dispatcher != null && !Application.Current.Dispatcher.HasShutdownStarted)
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                {
                    CurrentInfo.HasActiveMedia = true;
                    CurrentInfo.IsPlaying = true;
                    CurrentInfo.SourceApp = source;
                    CurrentInfo.Title = title;
                    CurrentInfo.Artist = artist;
                    CurrentInfo.CoverImage = null;
                    if (MediaUpdated != null) MediaUpdated();
                }));
            }
        }

        public void PlayPause()
        {
            if (CurrentInfo.IsPlaying)
            {
                Pause();
            }
            else
            {
                Play();
            }
        }

        public void Play()
        {
            CurrentInfo.IsPlaying = true;
            if (MediaUpdated != null) MediaUpdated();

            if (!CurrentInfo.HasActiveMedia)
            {
                NativeMethods.SelfKey(0xB3, 0);
                NativeMethods.SelfKey(0xB3, 2);
            }
            else
            {
                ExecuteActionAsync("Play");
            }
        }

        public void Pause()
        {
            CurrentInfo.IsPlaying = false;
            if (MediaUpdated != null) MediaUpdated();

            if (!CurrentInfo.HasActiveMedia)
            {
                NativeMethods.SelfKey(0xB3, 0);
                NativeMethods.SelfKey(0xB3, 2);
            }
            else
            {
                ExecuteActionAsync("Pause");
            }
        }

        public void NextTrack()
        {
            CurrentInfo.PositionSeconds = 0;
            if (MediaUpdated != null) MediaUpdated();

            if (!CurrentInfo.HasActiveMedia)
            {
                NativeMethods.SelfKey(0xB0, 0);
                NativeMethods.SelfKey(0xB0, 2);
            }
            else
            {
                ExecuteActionAsync("Next");
            }
        }

        public void PreviousTrack()
        {
            CurrentInfo.PositionSeconds = 0;
            if (MediaUpdated != null) MediaUpdated();

            if (!CurrentInfo.HasActiveMedia)
            {
                NativeMethods.SelfKey(0xB1, 0);
                NativeMethods.SelfKey(0xB1, 2);
            }
            else
            {
                ExecuteActionAsync("Prev");
            }
        }

        private void ExecuteActionAsync(string act)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string scriptPath = GetScriptPath();
                    if (!File.Exists(scriptPath)) EnsureScriptExists(scriptPath);
                    if (File.Exists(scriptPath))
                    {
                        string outStr;
                        int exitCode;
                        if (NativeMethods.RunHiddenProcess(
                                "powershell.exe",
                                "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\" -Action " + act,
                                4000, out outStr, out exitCode) &&
                            !string.IsNullOrEmpty(outStr) && outStr.Contains("MEDIA_DATA|"))
                        {
                            ParseMediaDataLine(outStr);
                        }
                    }
                }
                catch { }
            });
        }

        private static string GetScriptPath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(baseDir, "scripts", "GetMediaInfo.ps1");
        }

        private static void EnsureScriptExists(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                string code = @"param(
    [string]$Action = ""Get""
)
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | ? { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
function Await($winRtTask, $resultType) {
    $asTask = $asTaskGeneric.MakeGenericMethod($resultType)
    $netTask = $asTask.Invoke($null, @($winRtTask))
    $netTask.Wait(-1) | Out-Null
    $netTask.Result
}
function Clean-Field([string]$s) {
    if ([string]::IsNullOrEmpty($s)) { return """" }
    return ($s -replace '\|', '/' -replace '[\r\n]+', ' ').Trim()
}

[Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media, ContentType = WindowsRuntime] | Out-Null
$mgrType = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]
$op = $mgrType::RequestAsync()
$manager = Await $op $mgrType
$cur = $manager.GetCurrentSession()
if (-not $cur) {
    Write-Host ""NO_MEDIA""
    exit
}

try {
    if ($Action -eq ""Play"") {
        Await ($cur.TryPlayAsync()) ([bool]) | Out-Null
    } elseif ($Action -eq ""Pause"") {
        Await ($cur.TryPauseAsync()) ([bool]) | Out-Null
    } elseif ($Action -eq ""PlayPause"") {
        Await ($cur.TryTogglePlayPauseAsync()) ([bool]) | Out-Null
    } elseif ($Action -eq ""Next"") {
        Await ($cur.TrySkipNextAsync()) ([bool]) | Out-Null
        Start-Sleep -Milliseconds 100
    } elseif ($Action -eq ""Prev"") {
        Await ($cur.TrySkipPreviousAsync()) ([bool]) | Out-Null
        Start-Sleep -Milliseconds 100
    }
} catch { }

try {
    $mediaOp = $cur.TryGetMediaPropertiesAsync()
    $props = Await $mediaOp ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties])
} catch {
    Write-Host ""NO_MEDIA""
    exit
}
$playback = $cur.GetPlaybackInfo()
$timeline = $cur.GetTimelineProperties()

$hasThumb = ""0""
if ($props -and $props.Thumbnail) {
    $stream = $null
    $netStream = $null
    $fileStream = $null
    $tmpPath = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), ""tahoe_cover.jpg.tmp"")
    $thumbPath = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), ""tahoe_cover.jpg"")
    try {
        $streamOp = $props.Thumbnail.OpenReadAsync()
        $stream = Await $streamOp ([Windows.Storage.Streams.IRandomAccessStreamWithContentType])
        $m = ([System.IO.WindowsRuntimeStreamExtensions].GetMethods() | ? { $_.Name -eq 'AsStream' -and $_.GetParameters().Count -eq 1 })[0]
        $netStream = $m.Invoke($null, @($stream))
        $fileStream = [System.IO.File]::Create($tmpPath)
        $netStream.CopyTo($fileStream)
        $fileStream.Flush()
        $fileStream.Dispose()
        $fileStream = $null
        [System.IO.File]::Copy($tmpPath, $thumbPath, $true)
        $hasThumb = ""1""
    } catch { }
    finally {
        if ($fileStream) { try { $fileStream.Dispose() } catch {} }
        if ($netStream) { try { $netStream.Dispose() } catch {} }
        if ($stream) { try { $stream.Dispose() } catch {} }
        if (Test-Path $tmpPath) { Remove-Item $tmpPath -Force -ErrorAction SilentlyContinue }
    }
}

$posSec = [int]$timeline.Position.TotalSeconds
$endSec = [int]$timeline.EndTime.TotalSeconds
$status = $playback.PlaybackStatus.ToString()
$app = Clean-Field $cur.SourceAppUserModelId
$t = Clean-Field $props.Title
$ar = Clean-Field $props.Artist
$al = Clean-Field $props.AlbumTitle

Write-Host ""MEDIA_DATA|$t|$ar|$al|$app|$status|$posSec|$endSec|$hasThumb""
";
                File.WriteAllText(path, code, Encoding.UTF8);
            }
            catch { }
        }
    }
}
