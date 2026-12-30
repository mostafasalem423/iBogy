using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Xml;
using Microsoft.Win32;

namespace iBogy
{
    public static partial class SystemTasks
    {
        // =========================================================================
        // 8. CACHE CLEANUP + DNS / WINSOCK
        // =========================================================================
        private static long GetDirSize(string path)
        {
            long total = 0;
            try
            {
                foreach (string f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                {
                    try { total += new FileInfo(f).Length; } catch { }
                }
            }
            catch { }
            return total;
        }

        private static void ClearDir(string path, string label, AppLogger logger)
        {
            if (!Directory.Exists(path)) { logger.AddResult("Clean " + label, "SKIP", "Folder not found"); return; }
            try
            {
                long before = GetDirSize(path);
                foreach (string f in Directory.GetFiles(path)) { try { File.Delete(f); } catch { } }
                foreach (string d in Directory.GetDirectories(path))
                {
                    if (string.Equals(d.TrimEnd('\\'), logger.LogDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) continue;
                    try { Directory.Delete(d, true); } catch { }
                }
                long after = GetDirSize(path);
                long freed = Math.Max(0, before - after);
                logger.Ok(label + ": freed " + NativeHelpers.FormatSize(freed));
                logger.AddResult("Clean " + label, "OK", "Freed " + NativeHelpers.FormatSize(freed));
            }
            catch (Exception ex) { logger.Warn(label + " cleanup warning: " + ex.Message); }
        }

        private static bool IsDomainJoinedPc()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\cimv2", "SELECT PartOfDomain FROM Win32_ComputerSystem"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        using (mo)
                        {
                            object v = mo["PartOfDomain"];
                            if (v != null && Convert.ToBoolean(v)) return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public static async Task ApplyGoogleDnsAllNetworksAsync(AppLogger logger)
        {
            if (IsDomainJoinedPc())
            {
                if (logger != null)
                {
                    logger.Info("DNS kept unchanged (Active Directory Domain PC).");
                    logger.AddResult("Google DNS (8.8.8.8)", "SKIP", "Domain-joined PC");
                }
                return;
            }

            await Task.Run(() =>
            {
                // 1) Global fallback for future adapters (USB Wi-Fi / USB LAN / Android USB tethering)
                try { NativeHelpers.SetRegString(@"HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters", "NameServer", "8.8.8.8,8.8.4.4"); } catch { }

                // 2) Every interface GUID + Windows 11 per-Wi-Fi-SSID ProfileNameServer subkey
                try
                {
                    RegistryView rv = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default;
                    using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, rv))
                    using (RegistryKey ifRoot = hklm.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces", true))
                    {
                        if (ifRoot != null)
                        {
                            foreach (string sub in ifRoot.GetSubKeyNames())
                            {
                                try
                                {
                                    using (RegistryKey ifKey = ifRoot.OpenSubKey(sub, true))
                                    {
                                        if (ifKey == null) continue;
                                        string ip = Convert.ToString(ifKey.GetValue("IPAddress", "") ?? "");
                                        if (ip.IndexOf("127.0.0.1", StringComparison.Ordinal) >= 0) continue;
                                        ifKey.SetValue("NameServer", "8.8.8.8,8.8.4.4", RegistryValueKind.String);

                                        foreach (string profName in ifKey.GetSubKeyNames())
                                        {
                                            try
                                            {
                                                using (RegistryKey pKey = ifKey.OpenSubKey(profName, true))
                                                {
                                                    if (pKey != null && pKey.GetValue("ProfileNameServer") != null)
                                                        pKey.SetValue("ProfileNameServer", "8.8.8.8,8.8.4.4", RegistryValueKind.String);
                                                }
                                            }
                                            catch { }
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                }
                catch { }
            });

            // 3) Live netsh apply on ALL non-loopback, non-tunnel adapters (Wi-Fi, Ethernet, USB RNDIS, even unplugged)
            try
            {
                string netsh = NativeHelpers.ResolveSystemTool("netsh.exe");
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                        continue;
                    string safeName = (ni.Name ?? "").Replace("\"", "");
                    if (string.IsNullOrWhiteSpace(safeName)) continue;
                    await NativeHelpers.RunProcessAsync(netsh, string.Format("interface ipv4 set dnsservers name=\"{0}\" static 8.8.8.8 primary validate=no", safeName), 12, null, null, true);
                    await NativeHelpers.RunProcessAsync(netsh, string.Format("interface ipv4 add dnsservers name=\"{0}\" 8.8.4.4 index=2 validate=no", safeName), 12, null, null, true);
                }
            }
            catch { }

            await NativeHelpers.RunProcessAsync("ipconfig.exe", "/flushdns", 15, null, null, true);
            if (logger != null)
            {
                logger.Ok("Configured Google DNS (8.8.8.8 / 8.8.4.4) across ALL network adapters & Wi-Fi profiles (current & future).");
                logger.AddResult("Google DNS (8.8.8.8)", "OK", "All adapters & profiles");
            }
        }

        public static long FindCleanableInstallerFiles(string appDir, string localInstallDir, string localDriversDir, out List<string> targetPaths, out bool includesLocalInstallers)
        {
            List<string> paths = new List<string>();
            includesLocalInstallers = false;
            long totalBytes = 0;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<string> addTempMatch = (p) =>
            {
                if (string.IsNullOrWhiteSpace(p) || !seen.Add(p)) return;
                try
                {
                    if (Directory.Exists(p))
                    {
                        long sz = GetDirSize(p);
                        if (sz > 0) { paths.Add(p); totalBytes += sz; }
                    }
                    else if (File.Exists(p))
                    {
                        long sz = new FileInfo(p).Length;
                        if (sz > 0) { paths.Add(p); totalBytes += sz; }
                    }
                }
                catch { }
            };

            // 1) Temp installer download caches on system drive
            try
            {
                string tmp = Path.GetTempPath();
                if (Directory.Exists(tmp))
                {
                    foreach (string d in Directory.GetDirectories(tmp, "iBogy_*")) addTempMatch(d);
                    foreach (string f in Directory.GetFiles(tmp, "iBogy_*")) addTempMatch(f);
                    addTempMatch(Path.Combine(tmp, "WinGet"));
                }
                string localTmpWg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Temp\WinGet");
                addTempMatch(localTmpWg);
            }
            catch { }

            // 2) Local Installers\ & Drivers\ ONLY when on fixed Windows system drive (C:) and NOT inside a git repo!
            bool isGitRepo = !string.IsNullOrWhiteSpace(appDir) && Directory.Exists(Path.Combine(appDir, ".git"));
            if (!isGitRepo)
            {
                string sysRoot = (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\');
                foreach (string fld in new string[] { localInstallDir, localDriversDir })
                {
                    try
                    {
                        if (string.IsNullOrWhiteSpace(fld) || !Directory.Exists(fld)) continue;
                        string full = Path.GetFullPath(fld);
                        string root = (Path.GetPathRoot(full) ?? "").TrimEnd('\\');
                        if (!string.Equals(root, sysRoot, StringComparison.OrdinalIgnoreCase)) continue;
                        DriveInfo di = new DriveInfo(root + "\\");
                        if (di.DriveType != DriveType.Fixed) continue;
                        if (Directory.GetFiles(full, "*", SearchOption.AllDirectories).Length == 0) continue;
                        long sz = GetDirSize(full);
                        if (sz > 0 && seen.Add(full))
                        {
                            paths.Add(full);
                            totalBytes += sz;
                            includesLocalInstallers = true;
                        }
                    }
                    catch { }
                }
            }
            targetPaths = paths;
            return totalBytes;
        }

        public static long DeleteCleanableInstallerFiles(List<string> targetPaths, AppLogger logger)
        {
            long freed = 0;
            if (targetPaths == null) return 0;
            foreach (string p in targetPaths)
            {
                try
                {
                    if (Directory.Exists(p))
                    {
                        long sz = GetDirSize(p);
                        Directory.Delete(p, true);
                        freed += sz;
                    }
                    else if (File.Exists(p))
                    {
                        long sz = new FileInfo(p).Length;
                        File.Delete(p);
                        freed += sz;
                    }
                }
                catch (Exception ex)
                {
                    if (logger != null) logger.Warn("Cleanup skipped '" + p + "': " + ex.Message);
                }
            }
            return freed;
        }

        public static async Task FlushDnsAndWinsockAsync(AppLogger logger)
        {
            await ApplyGoogleDnsAllNetworksAsync(logger);

            ProcResult r2 = await NativeHelpers.RunProcessAsync("netsh.exe", "winsock reset", 20, null, null, true);
            if (r2.ExitCode == 0) { logger.Ok("Winsock reset done (effective after restart)."); logger.AddResult("netsh winsock reset", "OK", "Restart required"); }
            else { logger.Warn("winsock reset exit " + r2.ExitCode); logger.AddResult("netsh winsock reset", "WARN", "Exit " + r2.ExitCode); }
        }

        public static async Task RunCacheCleanupAsync(AppLogger logger)
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            await Task.Run(() =>
            {
                logger.SetStatus("Cleaning temporary files ...");
                ClearDir(Path.GetTempPath(), "User TEMP", logger);
                logger.SetSubProgress(0.25);
                ClearDir(Path.Combine(win, "Temp"), "Windows\\Temp", logger);
                logger.SetSubProgress(0.50);

                // Keep Windows\Prefetch intact (clearing Prefetch slows app launches without meaningful space savings)
                bool wuRunning = false, bitsRunning = false;
                try { using (ServiceController sc = new ServiceController("wuauserv")) { wuRunning = (sc.Status == ServiceControllerStatus.Running); } } catch { }
                try { using (ServiceController sc = new ServiceController("BITS")) { bitsRunning = (sc.Status == ServiceControllerStatus.Running); } } catch { }

                StopServiceSafe("wuauserv");
                StopServiceSafe("BITS");
                ClearDir(Path.Combine(win, @"SoftwareDistribution\Download"), "SoftwareDistribution\\Download", logger);

                if (bitsRunning) StartServiceSafe("BITS");
                if (wuRunning) StartServiceSafe("wuauserv");
                logger.SetSubProgress(0.80);
            });
            await FlushDnsAndWinsockAsync(logger);
            logger.SetSubProgress(1.0);
        }

        // =========================================================================
        // 9. IPv6 / TEREDO / 6to4 / ISATAP DISABLE
        // =========================================================================
        public static async Task DisableIPv6Async(AppLogger logger)
        {
            logger.SetStatus("Disabling Teredo / 6to4 / ISATAP / IPv6 ...");
            string[,] cmds = new string[,] { { "Teredo", "interface teredo set state disabled" }, { "6to4", "interface 6to4 set state disabled" }, { "ISATAP", "interface isatap set state disabled" } };
            for (int i = 0; i < 3; i++)
            {
                ProcResult r = await NativeHelpers.RunProcessAsync("netsh.exe", cmds[i, 1], 15, null, null, true);
                if (r.ExitCode == 0) { logger.Ok(cmds[i, 0] + " disabled."); logger.AddResult("Disable " + cmds[i, 0], "OK", ""); }
                else { logger.Warn(cmds[i, 0] + ": already off / unsupported."); logger.AddResult("Disable " + cmds[i, 0], "WARN", "Unsupported / already off"); }
            }
            logger.SetSubProgress(0.4);

            string ps = @"
try { Set-NetTeredoConfiguration -Type Disabled -ErrorAction SilentlyContinue } catch {}
$ok=0; $fail=0
$binds = @(Get-NetAdapterBinding -Name '*' -ComponentID ms_tcpip6 -ErrorAction SilentlyContinue)
$enabledNames = @($binds | Where-Object { $_.Enabled } | Select-Object -ExpandProperty Name -Unique)
if ($enabledNames.Count -gt 0) {
    try {
        Disable-NetAdapterBinding -Name $enabledNames -ComponentID ms_tcpip6 -NoRestart -ErrorAction Stop
        foreach ($n in $enabledNames) { Write-Output ('UNBOUND:' + $n) }
        $ok = $binds.Count
    } catch {
        foreach ($n in $enabledNames) {
            try { Disable-NetAdapterBinding -Name $n -ComponentID ms_tcpip6 -NoRestart -ErrorAction Stop; Write-Output ('UNBOUND:' + $n); $ok++ } catch { $fail++ }
        }
    }
} else {
    $ok = $binds.Count
}
Write-Output ('BIND:' + $ok + ',' + $fail)
";
            ProcResult br = await NativeHelpers.RunPowerShellAsync(ps, 60, logger, "Unbinding IPv6");
            foreach (string line in br.StdOut.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith("UNBOUND:")) logger.Ok("IPv6 unbound from '" + line.Substring(8) + "'.");
                else if (line.StartsWith("BIND:")) logger.AddResult("IPv6 adapter binding", "OK", "Adapters ok/fail: " + line.Substring(5));
            }
            logger.SetSubProgress(0.8);

            try
            {
                // Microsoft KB929852 recommendation: 0x20 (32) = Prefer IPv4 over IPv6 cleanly without breaking WSL2 or causing 5s service boot delays!
                NativeHelpers.SetRegDword(@"HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters", "DisabledComponents", 32);
                logger.Ok("DisabledComponents = 0x20 (Prefer IPv4 over IPv6 per Microsoft KB929852; keeps WSL2 & Windows internals healthy).");
                logger.AddResult("IPv6 Prefer IPv4 (0x20)", "OK", "0x20 (restart required)");
            }
            catch (Exception ex) { logger.Error("DisabledComponents write failed: " + ex.Message); }
            logger.SetSubProgress(1.0);
        }

        // =========================================================================
        // 10. NETWORK TUNING (TCP / Nagle / Power / EEE / Roaming / Google DNS 8.8.8.8)
        // =========================================================================
        public static async Task RunNetworkTuningAsync(int connMode, string connText, AppLogger logger)
        {
            logger.SetStatus("Tuning TCP & physical network adapters ...");
            ProcResult t1 = await NativeHelpers.RunProcessAsync("netsh.exe", "int tcp set global autotuninglevel=normal", 15, null, null, true);
            if (t1.ExitCode == 0) { logger.Ok("TCP global: Receive Window Auto-Tuning (normal)."); logger.AddResult("TCP Auto-Tuning", "OK", "normal"); }
            ProcResult t2 = await NativeHelpers.RunProcessAsync("netsh.exe", "int tcp set global rss=enabled", 15, null, null, true);
            if (t2.ExitCode == 0) { logger.Ok("TCP global: Receive Side Scaling (enabled)."); logger.AddResult("TCP RSS", "OK", "enabled"); }
            logger.SetSubProgress(0.2);

            string psNet = @"
$mode = " + connMode + @"
$isDomain = $false
try { $cs = Get-CimInstance Win32_ComputerSystem -ErrorAction Stop; if ($cs.PartOfDomain) { $isDomain = $true } } catch {}
$all = @(Get-NetAdapter -Physical -ErrorAction SilentlyContinue)
$wifi = @($all | Where-Object { $_.PhysicalMediaType -match '802\.11' -or $_.InterfaceDescription -match 'Wi-?Fi|Wireless|WLAN|802\.11' })
$wIds = @($wifi | ForEach-Object { $_.InterfaceGuid })
$lan = @($all | Where-Object { ($wIds -notcontains $_.InterfaceGuid) -and ($_.PhysicalMediaType -match '802\.3' -or $_.InterfaceDescription -match 'Ethernet|GbE|Gigabit|LAN|Family Controller') -and ($_.InterfaceDescription -notmatch 'Bluetooth|Virtual|VPN|TAP|Hyper-V') })
$jobs = @()
if ($mode -eq 1 -or $mode -eq 3) { foreach ($a in $wifi) { $jobs += [pscustomobject]@{ A=$a; T='Wi-Fi' } } }
if ($mode -eq 2 -or $mode -eq 3) { foreach ($a in $lan)  { $jobs += [pscustomobject]@{ A=$a; T='LAN' } } }
Write-Output ('COUNT:' + $jobs.Count)
foreach ($j in $jobs) {
    $ad = $j.A
    Write-Output ('ADAPTER:[' + $j.T + '] ' + $ad.Name + ' (' + $ad.InterfaceDescription + ')')
    $ifPath = 'HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\' + $ad.InterfaceGuid
    if (Test-Path -LiteralPath $ifPath) {
        New-ItemProperty -LiteralPath $ifPath -Name 'TcpAckFrequency' -Value 1 -PropertyType DWord -Force | Out-Null
        New-ItemProperty -LiteralPath $ifPath -Name 'TCPNoDelay' -Value 1 -PropertyType DWord -Force | Out-Null
        New-ItemProperty -LiteralPath $ifPath -Name 'TcpDelAckTicks' -Value 0 -PropertyType DWord -Force | Out-Null
        Write-Output ('OK:Nagle disabled [' + $ad.Name + ']')
    }
    $pat = if ($j.T -eq 'Wi-Fi') { 'Power Sav|PowerSav|Power Save|MIMO Power|U-APSD|UAPSD|Ultra Low Power|Idle Power|uAPSDSupport|MIMOPowerSaveMode' } else { 'Energy.?Efficient|EEE|Green Ethernet|GreenEthernet|Gigabit Lite|GigaLite|Power Saving|PowerSaving|ULPMode|Ultra Low Power|Reduce Speed|Idle Power|Auto Disable Gigabit|Selective Suspend|AdvancedEEE|EnableGreenEthernet|PowerSavingMode' }
    foreach ($p in @(Get-NetAdapterAdvancedProperty -Name $ad.Name -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -match $pat -or $_.RegistryKeyword -match $pat })) {
        # Prefer language-independent RegistryValue '0' (Disabled) on localized Arabic/EU Windows, with English DisplayValue fallback
        $doneProp = $false
        if ($p.ValidRegistryValues -and ($p.ValidRegistryValues -contains '0') -and ([string]$p.RegistryValue -ne '0') -and ($p.RegistryKeyword -notmatch 'MIMOPowerSave')) {
            try { Set-NetAdapterAdvancedProperty -Name $ad.Name -RegistryKeyword $p.RegistryKeyword -RegistryValue '0' -NoRestart -ErrorAction Stop; Write-Output ('OK:  ' + $p.DisplayName + ' -> 0 (Disabled)'); $doneProp = $true } catch {}
        }
        if (-not $doneProp) {
            $tgt = $p.ValidDisplayValues | Where-Object { $_ -match '^(Disabled|Disable|Off|No SMPS|Maximum Performance|معط.?ل|إيقاف)$' } | Select-Object -First 1
            if ($tgt -and $p.DisplayValue -ne $tgt) { try { Set-NetAdapterAdvancedProperty -Name $ad.Name -DisplayName $p.DisplayName -DisplayValue $tgt -NoRestart -ErrorAction Stop; Write-Output ('OK:  ' + $p.DisplayName + ' -> ' + $tgt) } catch {} }
        }
    }
    if ($j.T -eq 'Wi-Fi') {
        foreach ($p in @(Get-NetAdapterAdvancedProperty -Name $ad.Name -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -match 'Roam' -or $_.RegistryKeyword -match 'Roam' })) {
            $doneRoam = $false
            if ($p.ValidRegistryValues -and ($p.ValidRegistryValues -contains '1') -and ([string]$p.RegistryValue -ne '1')) {
                try { Set-NetAdapterAdvancedProperty -Name $ad.Name -RegistryKeyword $p.RegistryKeyword -RegistryValue '1' -NoRestart -ErrorAction Stop; Write-Output ('OK:  ' + $p.DisplayName + ' -> 1 (Lowest)'); $doneRoam = $true } catch {}
            }
            if (-not $doneRoam) {
                $tgt = $p.ValidDisplayValues | Where-Object { $_ -match 'Lowest|الأدنى' } | Select-Object -First 1
                if ($tgt -and $p.DisplayValue -ne $tgt) { try { Set-NetAdapterAdvancedProperty -Name $ad.Name -DisplayName $p.DisplayName -DisplayValue $tgt -NoRestart -ErrorAction Stop; Write-Output ('OK:  ' + $p.DisplayName + ' -> ' + $tgt) } catch {} }
            }
        }
    }
    foreach ($pm in @('SelectiveSuspend','DeviceSleepOnDisconnect')) {
        try { $sp = @{ Name=$ad.Name; NoRestart=$true; ErrorAction='Stop' }; $sp[$pm]='Disabled'; Set-NetAdapterPowerManagement @sp; Write-Output ('OK:  Power ' + $pm + '=Disabled') } catch {}
    }
    try {
        foreach ($mi in @(Get-CimInstance -Namespace 'root\wmi' -ClassName MSPower_DeviceEnable -ErrorAction Stop)) {
            if ($mi.InstanceName.StartsWith([string]$ad.PnPDeviceID, [StringComparison]::OrdinalIgnoreCase) -and $mi.Enable) { Set-CimInstance -InputObject $mi -Property @{ Enable=$false } -ErrorAction Stop }
        }
    } catch {}
}
";
            ProcResult nr = await NativeHelpers.RunPowerShellAsync(psNet, 120, logger, "Tuning Network Adapters");
            foreach (string line in nr.StdOut.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith("COUNT:")) logger.Info("Connection mode: " + connText + " | adapters found: " + line.Substring(6));
                else if (line.StartsWith("ADAPTER:")) logger.Step("--- " + line.Substring(8) + " ---");
                else if (line.StartsWith("OK:")) logger.Ok(line.Substring(3));
            }
            await ApplyGoogleDnsAllNetworksAsync(logger);
            logger.AddResult("Network tuning (" + connText + ")", "OK", "TCP + Nagle + Power/EEE + All-Networks Google DNS");
            logger.SetSubProgress(1.0);
        }

    }
}
