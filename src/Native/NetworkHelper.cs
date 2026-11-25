using System;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace MacOSTahoe
{
    public enum NetworkKind
    {
        Disconnected,
        Ethernet,
        WiFi,
        Other
    }

    public class NetworkStatusInfo
    {
        public NetworkKind Kind = NetworkKind.Disconnected;
        public string InterfaceName = "Сеть";
        public string ConnectionTitle = "Нет подключения";
        public string IpAddress = "";
        public string Speed = "";
        public bool IsConnected = false;
        public string Ssid = "";
        public string SignalStrength = "";
        public bool IsWifiEnabled = true;
        public bool HasWifiRadio = true;
    }

    public static class NetworkHelper
    {
        public static bool IsWifiEnabled { get; private set; }
        public static bool HasWifiRadio { get; private set; }
        public static event Action WifiStateChanged;
        public static event Action StatusUpdated;

        private static int _initialized = 0;
        private static int _toggling = 0;
        private static int _statusRefreshing = 0;
        private static volatile NetworkStatusInfo _cachedStatus = new NetworkStatusInfo();

        public static NetworkStatusInfo CachedStatus
        {
            get { return _cachedStatus; }
        }

        static NetworkHelper()
        {
            IsWifiEnabled = true;
            HasWifiRadio = true;
        }

        public static void Initialize()
        {
            if (Interlocked.CompareExchange(ref _initialized, 1, 0) != 0) return;
            try
            {
                NetworkChange.NetworkAddressChanged += delegate { RefreshStatusAsync(); };
                NetworkChange.NetworkAvailabilityChanged += delegate { RefreshStatusAsync(); };
            }
            catch { }
            RefreshWifiStateAsync();
            RefreshStatusAsync();
        }

        public static void RefreshStatusAsync()
        {
            if (Interlocked.CompareExchange(ref _statusRefreshing, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    NetworkStatusInfo info = GetCurrentStatus();
                    _cachedStatus = info;
                    if (StatusUpdated != null) StatusUpdated();
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref _statusRefreshing, 0);
                }
            });
        }

        public static void RefreshWifiStateAsync()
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
                        "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\" -Kind WiFi -Action Get",
                        4500, out outStr, out exitCode);
                    if (!ok) return;

                    if (outStr.Contains("RADIO_NOT_FOUND"))
                    {
                        HasWifiRadio = false;
                        IsWifiEnabled = false;
                        if (WifiStateChanged != null) WifiStateChanged();
                        RefreshStatusAsync();
                        return;
                    }

                    if (outStr.Contains("RADIO_STATE|WiFi|"))
                    {
                        HasWifiRadio = true;
                        bool on = outStr.Contains("|On");
                        IsWifiEnabled = on;
                        if (WifiStateChanged != null) WifiStateChanged();
                        RefreshStatusAsync();
                    }
                }
                catch { }
            });
        }

        public static void ToggleWifi()
        {
            if (!HasWifiRadio) return;
            SetWifiEnabled(!IsWifiEnabled);
        }

        public static void SetWifiEnabled(bool enable)
        {
            if (!HasWifiRadio) return;
            if (Interlocked.CompareExchange(ref _toggling, 1, 0) != 0) return;
            IsWifiEnabled = enable;
            if (WifiStateChanged != null) WifiStateChanged();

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
                        "-NoProfile -ExecutionPolicy Bypass -File \"" + scriptPath + "\" -Kind WiFi -Action " + act,
                        5000, out outStr, out exitCode);
                }
                catch { }
                finally
                {
                    Interlocked.Exchange(ref _toggling, 0);
                    RefreshWifiStateAsync();
                }
            });
        }

        private static bool IsVirtualOrTunnelAdapter(NetworkInterface ni)
        {
            if (ni == null) return true;
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel ||
                ni.NetworkInterfaceType == NetworkInterfaceType.Ppp)
                return true;

            string text = ((ni.Name ?? "") + " " + (ni.Description ?? "")).ToLower();
            return text.Contains("vethernet") || text.Contains("hyper-v") || text.Contains("virtual") ||
                   text.Contains("vmware") || text.Contains("virtualbox") || text.Contains("wsl") ||
                   text.Contains("docker") || text.Contains("loopback") || text.Contains("teredo") ||
                   text.Contains("isatap") || text.Contains("parsec") || text.Contains("tailscale") ||
                   text.Contains("wireguard") || text.Contains("wintun") || text.Contains("tap-windows") ||
                   text.Contains("openvpn") || text.Contains("zerotier") || text.Contains("hamachi") ||
                   text.Contains("radmin") || text.Contains("km-test");
        }

        public static NetworkStatusInfo GetCurrentStatus()
        {
            NetworkStatusInfo info = new NetworkStatusInfo();
            info.IsWifiEnabled = IsWifiEnabled;
            info.HasWifiRadio = HasWifiRadio;
            try
            {
                NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();
                NetworkInterface active = null;

                // 1. Prefer operational physical Ethernet interface
                for (int i = 0; i < interfaces.Length; i++)
                {
                    NetworkInterface ni = interfaces[i];
                    if (ni.OperationalStatus == OperationalStatus.Up && !IsVirtualOrTunnelAdapter(ni))
                    {
                        string desc = (ni.Description ?? "").ToLower();
                        if (ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                            ni.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet ||
                            desc.Contains("ethernet") || desc.Contains("pcie") ||
                            desc.Contains("realtek") || desc.Contains("intel(r) ethernet"))
                        {
                            active = ni;
                            info.Kind = NetworkKind.Ethernet;
                            break;
                        }
                    }
                }

                // 2. If no active Ethernet, check for operational Wi-Fi
                if (active == null)
                {
                    for (int i = 0; i < interfaces.Length; i++)
                    {
                        NetworkInterface ni = interfaces[i];
                        if (ni.OperationalStatus == OperationalStatus.Up && !IsVirtualOrTunnelAdapter(ni))
                        {
                            string desc = (ni.Description ?? "").ToLower();
                            if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ||
                                desc.Contains("wi-fi") || desc.Contains("wireless"))
                            {
                                active = ni;
                                info.Kind = NetworkKind.WiFi;
                                break;
                            }
                        }
                    }
                }

                // 3. Fallback to any operational non-virtual interface
                if (active == null)
                {
                    for (int i = 0; i < interfaces.Length; i++)
                    {
                        NetworkInterface ni = interfaces[i];
                        if (ni.OperationalStatus == OperationalStatus.Up && !IsVirtualOrTunnelAdapter(ni))
                        {
                            active = ni;
                            info.Kind = NetworkKind.Other;
                            break;
                        }
                    }
                }

                if (active != null)
                {
                    info.IsConnected = true;
                    info.InterfaceName = active.Name;
                    if (info.Kind == NetworkKind.Ethernet)
                    {
                        info.ConnectionTitle = "Проводная сеть (Ethernet)";
                    }
                    else if (info.Kind == NetworkKind.WiFi)
                    {
                        string ssid;
                        string signal;
                        GetWifiDetails(out ssid, out signal);
                        info.Ssid = ssid;
                        info.SignalStrength = signal;
                        info.ConnectionTitle = !string.IsNullOrEmpty(info.Ssid) ? ("Wi-Fi: " + info.Ssid) : "Беспроводная сеть (Wi-Fi)";
                    }
                    else
                    {
                        info.ConnectionTitle = active.Name;
                    }

                    // Speed
                    long spd = active.Speed;
                    if (spd >= 1000000000) info.Speed = (spd / 1000000000) + " Гбит/с";
                    else if (spd >= 1000000) info.Speed = (spd / 1000000) + " Мбит/с";
                    else if (spd > 0) info.Speed = (spd / 1000) + " Кбит/с";

                    // IPv4
                    try
                    {
                        IPInterfaceProperties ipProps = active.GetIPProperties();
                        foreach (UnicastIPAddressInformation uip in ipProps.UnicastAddresses)
                        {
                            if (uip.Address.AddressFamily == AddressFamily.InterNetwork)
                            {
                                info.IpAddress = uip.Address.ToString();
                                break;
                            }
                        }
                    }
                    catch { }
                }
                else
                {
                    info.ConnectionTitle = (HasWifiRadio && !IsWifiEnabled) ? "Wi-Fi выключен" : "Сеть отключена";
                }
            }
            catch { }
            _cachedStatus = info;
            return info;
        }

        public static void GetWifiDetails(out string ssid, out string signal)
        {
            ssid = "";
            signal = "";
            try
            {
                Encoding oem;
                try { oem = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
                catch { oem = Encoding.GetEncoding(866); }

                string output;
                int exitCode;
                if (NativeMethods.RunHiddenProcess("netsh", "wlan show interfaces", 1500, oem, out output, out exitCode) &&
                    !string.IsNullOrEmpty(output))
                {
                    string[] lines = output.Split('\n');
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.StartsWith("SSID") && !line.StartsWith("SSID BSSID"))
                        {
                            int colon = line.IndexOf(':');
                            if (colon >= 0 && colon + 1 < line.Length)
                            {
                                string s = line.Substring(colon + 1).Trim();
                                if (!string.IsNullOrEmpty(s) && string.IsNullOrEmpty(ssid)) ssid = s;
                            }
                        }
                        else if (line.StartsWith("Сигнал") || line.StartsWith("Signal"))
                        {
                            int colon = line.IndexOf(':');
                            if (colon >= 0 && colon + 1 < line.Length)
                            {
                                signal = line.Substring(colon + 1).Trim();
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private static string GetScriptPath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(baseDir, "scripts", "SetRadio.ps1");
        }

        private static void EnsureScriptExists(string path)
        {
            lock (BluetoothHelper.RadioScriptLock)
            {
                try
                {
                    if (File.Exists(path)) return;
                    string dir = Path.GetDirectoryName(path);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                    string code = @"param(
    [string]$Kind = ""WiFi"",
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
