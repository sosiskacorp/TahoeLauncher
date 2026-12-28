# ==============================================================================
# Tahoe Liquid Glass Launcher & Shell — Release Packaging Script
# ==============================================================================
$ErrorActionPreference = 'Stop'
$rootDir = Split-Path -Parent $PSScriptRoot
$version = 'v26.3.0'
$distDir = Join-Path $rootDir 'dist'
$stageDir = Join-Path $distDir "TahoeLauncher-$version-win-x64"
$zipPath = Join-Path $distDir "TahoeLauncher-$version-win-x64.zip"
$sumPath = Join-Path $distDir 'SHA256SUMS.txt'

Write-Host "Building release binary for $version..." -ForegroundColor Cyan
powershell -ExecutionPolicy Bypass -File (Join-Path $rootDir 'build.ps1')
if ($LASTEXITCODE -ne 0) { throw 'build.ps1 failed' }

$required = @('MacOSTahoe.exe', 'apply.ps1', 'revert.ps1', 'build.ps1', 'README.md', 'CHANGELOG.md', 'LICENSE', 'icons', 'icons_png', 'wallpapers')
foreach ($item in $required) {
    $full = Join-Path $rootDir $item
    if (-not (Test-Path -LiteralPath $full)) {
        throw "Required release item missing: $item"
    }
}

if (Test-Path -LiteralPath $distDir) {
    Remove-Item -LiteralPath $distDir -Recurse -Force
}
New-Item -ItemType Directory -Path $stageDir | Out-Null

foreach ($item in $required) {
    Copy-Item -LiteralPath (Join-Path $rootDir $item) -Destination (Join-Path $stageDir $item) -Recurse -Force
}
if (Test-Path -LiteralPath (Join-Path $rootDir 'scripts')) {
    Copy-Item -LiteralPath (Join-Path $rootDir 'scripts') -Destination (Join-Path $stageDir 'scripts') -Recurse -Force
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stageDir, $zipPath, [System.IO.Compression.CompressionLevel]::Optimal, $true)
Remove-Item -LiteralPath $stageDir -Recurse -Force

$exeHash = (Get-FileHash -LiteralPath (Join-Path $rootDir 'MacOSTahoe.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
$zipHash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$sums = @(
    "$exeHash  MacOSTahoe.exe",
    "$zipHash  $(Split-Path -Leaf $zipPath)"
)
[System.IO.File]::WriteAllLines($sumPath, $sums, (New-Object System.Text.UTF8Encoding($false)))

Write-Host "Packaged: $zipPath ($((Get-Item $zipPath).Length) bytes)" -ForegroundColor Green
Write-Host "Checksums: $sumPath" -ForegroundColor Green
