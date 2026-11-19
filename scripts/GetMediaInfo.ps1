param(
    [string]$Action = "Get"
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
    if ([string]::IsNullOrEmpty($s)) { return "" }
    return ($s -replace '\|', '/' -replace '[\r\n]+', ' ').Trim()
}

[Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media, ContentType = WindowsRuntime] | Out-Null
$mgrType = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager]
$op = $mgrType::RequestAsync()
$manager = Await $op $mgrType
$cur = $manager.GetCurrentSession()
if (-not $cur) {
    Write-Host "NO_MEDIA"
    exit
}

try {
    if ($Action -eq "Play") {
        Await ($cur.TryPlayAsync()) ([bool]) | Out-Null
    } elseif ($Action -eq "Pause") {
        Await ($cur.TryPauseAsync()) ([bool]) | Out-Null
    } elseif ($Action -eq "PlayPause") {
        Await ($cur.TryTogglePlayPauseAsync()) ([bool]) | Out-Null
    } elseif ($Action -eq "Next") {
        Await ($cur.TrySkipNextAsync()) ([bool]) | Out-Null
        Start-Sleep -Milliseconds 100
    } elseif ($Action -eq "Prev") {
        Await ($cur.TrySkipPreviousAsync()) ([bool]) | Out-Null
        Start-Sleep -Milliseconds 100
    }
} catch { }

try {
    $mediaOp = $cur.TryGetMediaPropertiesAsync()
    $props = Await $mediaOp ([Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties])
} catch {
    Write-Host "NO_MEDIA"
    exit
}
$playback = $cur.GetPlaybackInfo()
$timeline = $cur.GetTimelineProperties()

$hasThumb = "0"
if ($props -and $props.Thumbnail) {
    $stream = $null
    $netStream = $null
    $fileStream = $null
    $tmpPath = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), "tahoe_cover.jpg.tmp")
    $thumbPath = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), "tahoe_cover.jpg")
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
        $hasThumb = "1"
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

Write-Host "MEDIA_DATA|$t|$ar|$al|$app|$status|$posSec|$endSec|$hasThumb"
