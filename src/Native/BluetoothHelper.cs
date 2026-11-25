using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace MacOSTahoe
{
    public static class BluetoothHelper
    {
        public static bool IsBluetoothEnabled { get; private set; }
        public static bool HasBluetoothRadio { get; private set; }
        public static event Action StateChanged;

        private static int _initialized = 0;
        private static int _toggling = 0;

        static BluetoothHelper()
        {
            IsBluetoothEnabled = true; // optimistic until first radio poll completes
            HasBluetoothRadio = true;
        }

        public static void Initialize()
        {
            if (Interlocked.CompareExchange(ref _initialized, 1, 0) != 0) return;
            RefreshStateAsync();
        }

        public static void RefreshStateAsync()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string scriptPath = GetScriptPath();
                    if (!File.Exists(scriptPath)) EnsureScriptExists(scriptPath);

                    string outStr;
                    int exitCode;
                    bool ok = NativeMethods.RunHiddenProcess(
                        "powershell.exe",
                        "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\" -Kind Bluetooth -Action Get",
                        4500, out outStr, out exitCode);
                    if (!ok) return;

                    if (outStr.Contains("RADIO_NOT_FOUND"))
                    {
                        HasBluetoothRadio = false;
                        IsBluetoothEnabled = false;
                        if (StateChanged != null) StateChanged();
                        return;
                    }

                    // Output format: RADIO_STATE|Bluetooth|On or Off
                    if (outStr.Contains("RADIO_STATE|Bluetooth|"))
                    {
                        HasBluetoothRadio = true;
                        bool on = outStr.Contains("|On");
                        IsBluetoothEnabled = on;
                        if (StateChanged != null) StateChanged();
                    }
                }
                catch { }
            });
        }

        public static void ToggleBluetooth()
        {
            if (!HasBluetoothRadio) return;
            SetBluetoothEnabled(!IsBluetoothEnabled);
        }

        public static void SetBluetoothEnabled(bool enable)
        {
            if (!HasBluetoothRadio) return;
            if (Interlocked.CompareExchange(ref _toggling, 1, 0) != 0) return;
            IsBluetoothEnabled = enable;
            if (StateChanged != null) StateChanged();

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string scriptPath = GetScriptPath();
                    if (!File.Exists(scriptPath)) EnsureScriptExists(scriptPath);

                    string act = enable ? "On" : "Off";
                    string outStr;
                    int exitCode;
                    NativeMethods.RunHiddenProcess(
                        "powershell.exe",
                        "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\" -Kind Bluetooth -Action " + act,
                        5000, out outStr, out exitCode);
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref _toggling, 0);
                    RefreshStateAsync();
                }
            });
        }

        private static string GetScriptPath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(baseDir, "scripts", "SetRadio.ps1");
        }

        internal static readonly object RadioScriptLock = new object();

        private static void EnsureScriptExists(string path)
        {
            lock (RadioScriptLock)
            {
                try
                {
                    if (File.Exists(path)) return;
                    string dir = Path.GetDirectoryName(path);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                    string code = @"param(
    [string]$Kind = ""Bluetooth"",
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
[Windows.Devices.Radios.Radio, Windows.System.Devices, ContentType = WindowsRuntime] | Out-Null
$op = [Windows.Devices.Radios.Radio]::GetRadiosAsync()
$radios = Await $op ([System.Collections.Generic.IReadOnlyList[Windows.Devices.Radios.Radio]])
$r = @($radios | Where-Object { $_.Kind -eq $Kind }) | Select-Object -First 1
if (-not $r) {
    Write-Host ""RADIO_NOT_FOUND""
    exit
}

if ($Action -eq ""Get"") {
    Write-Host ""RADIO_STATE|$Kind|$($r.State)""
    exit
}

$targetState = $null
if ($Action -eq ""On"") {
    $targetState = [Windows.Devices.Radios.RadioState]::On
} elseif ($Action -eq ""Off"") {
    $targetState = [Windows.Devices.Radios.RadioState]::Off
} elseif ($Action -eq ""Toggle"") {
    if ($r.State -eq [Windows.Devices.Radios.RadioState]::On) {
        $targetState = [Windows.Devices.Radios.RadioState]::Off
    } else {
        $targetState = [Windows.Devices.Radios.RadioState]::On
    }
}

if ($targetState -ne $null) {
    $status = Await ($r.SetStateAsync($targetState)) ([Windows.Devices.Radios.RadioAccessStatus])
    Write-Host ""RADIO_STATE|$Kind|$targetState|$status""
}
";
                    string tmpPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    File.WriteAllText(tmpPath, code, Encoding.UTF8);
                    File.Copy(tmpPath, path, true);
                    try { File.Delete(tmpPath); } catch { }
                }
                catch { }
            }
        }
    }
}
