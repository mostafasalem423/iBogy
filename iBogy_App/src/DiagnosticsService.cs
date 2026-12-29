using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace iBogy
{
    public class SystemProfile
    {
        public string OSCaption = "Microsoft Windows";
        public string OSEditionId = "";
        public string OSDisplayVer = "";
        public string OSUBR = "";
        public int OSBuild = 0;
        public bool IsWin11 = false;
        public bool Is64BitOS = false;
        public bool IsLTSC = false;
        public bool IsLaptop = false;
        public bool IsLowSpec = false;
        public string OSName = "Windows 10";
        public string OSTag = "Windows 10";
        public string DeviceType = "Desktop";
        public string PCModel = "Unknown";
        public string CpuShort = "Unknown";
        public double RamGb = 0.0;
        public bool HasStore = false;
        public bool HasWinget = false;
        public bool IsActivated = true;
        public bool ActivationChecked = false;
        public string DiagSummaryLine = "";
    }

    public static class DiagnosticsService
    {
        [DllImport("powrprof.dll", ExactSpelling = true)]
        private static extern uint PowerDeterminePlatformRoleEx(uint Version);

        private static int GetNativePlatformRole()
        {
            try
            {
                // Version 2 = POWER_PLATFORM_ROLE_V2 (Windows 8 / 10 / 11)
                uint role = PowerDeterminePlatformRoleEx(2);
                if (role == 2 || role == 8) return 2; // Mobile / Slate
                if (role == 1 || role == 3 || role == 4 || role == 5 || role == 7) return 1; // Desktop / Workstation / Server
            }
            catch { }
            return 0;
        }

        private static ManagementObjectSearcher CreateSafeSearcher(string query)
        {
            EnumerationOptions opts = new EnumerationOptions
            {
                Timeout = TimeSpan.FromSeconds(4),
                ReturnImmediately = true,
                Rewindable = false
            };
            return new ManagementObjectSearcher(new ManagementScope(@"\\.\root\cimv2"), new ObjectQuery(query), opts);
        }

        public static SystemProfile DetectBasicOS()
        {
            // Instant (<2 ms) Registry + PowerStatus detection so startup NEVER blocks on slow/damaged WMI!
            SystemProfile sp = new SystemProfile();
            sp.Is64BitOS = Environment.Is64BitOperatingSystem;
            sp.OSBuild = Environment.OSVersion.Version.Build;

            try
            {
                string cvKey = @"HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
                object pn = NativeHelpers.GetRegValue(cvKey, "ProductName");
                object cb = NativeHelpers.GetRegValue(cvKey, "CurrentBuildNumber") ?? NativeHelpers.GetRegValue(cvKey, "CurrentBuild");
                object ed = NativeHelpers.GetRegValue(cvKey, "EditionID");
                object dv = NativeHelpers.GetRegValue(cvKey, "DisplayVersion") ?? NativeHelpers.GetRegValue(cvKey, "ReleaseId");
                object ubr = NativeHelpers.GetRegValue(cvKey, "UBR");

                int b;
                if (cb != null && int.TryParse(Convert.ToString(cb), out b) && b > 0) sp.OSBuild = b;
                if (pn != null && !string.IsNullOrWhiteSpace(pn.ToString())) sp.OSCaption = pn.ToString().Trim();
                sp.OSEditionId = Convert.ToString(ed ?? "");
                sp.OSDisplayVer = Convert.ToString(dv ?? "");
                sp.OSUBR = Convert.ToString(ubr ?? "");
            }
            catch { }

            sp.IsWin11 = (sp.OSBuild >= 22000);
            if (sp.IsWin11 && sp.OSCaption.IndexOf("Windows 10", StringComparison.OrdinalIgnoreCase) >= 0)
                sp.OSCaption = Regex.Replace(sp.OSCaption, "Windows 10", "Windows 11", RegexOptions.IgnoreCase);

            sp.IsLTSC = Regex.IsMatch(sp.OSCaption, "LTSC|LTSB", RegexOptions.IgnoreCase)
                     || Regex.IsMatch(sp.OSEditionId, "EnterpriseS|IoTEnterpriseS", RegexOptions.IgnoreCase);
            sp.OSName = sp.IsWin11 ? "Windows 11" : "Windows 10";
            sp.OSTag = sp.IsLTSC ? (sp.OSName + " LTSC") : sp.OSName;

            int nativeRole = GetNativePlatformRole();
            if (nativeRole == 2)
            {
                sp.IsLaptop = true;
            }
            else if (nativeRole == 0)
            {
                try
                {
                    PowerStatus ps = SystemInformation.PowerStatus;
                    if (ps != null && (ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 && ps.BatteryChargeStatus != BatteryChargeStatus.Unknown)
                        sp.IsLaptop = true;
                }
                catch { }
            }
            sp.DeviceType = sp.IsLaptop ? "Laptop / Mobile" : "Desktop";
            return sp;
        }

        public static bool DetectLaptop()
        {
            // 1) Check physical SMBIOS Chassis & PCSystemType first so a Desktop Tower connected to an external USB UPS battery is NEVER misidentified as a Laptop!
            try
            {
                int[] mobile = new int[] { 8, 9, 10, 11, 14, 30, 31, 32 };
                int[] desktop = new int[] { 3, 4, 5, 6, 7, 13, 15, 16, 35 };
                using (ManagementObjectSearcher s = CreateSafeSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            ushort[] arr = o["ChassisTypes"] as ushort[];
                            if (arr != null)
                            {
                                foreach (ushort ct in arr)
                                {
                                    if (Array.IndexOf(mobile, (int)ct) >= 0) return true;
                                }
                                foreach (ushort ct in arr)
                                {
                                    if (Array.IndexOf(desktop, (int)ct) >= 0) return false;
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (ManagementObjectSearcher s = CreateSafeSearcher("SELECT PCSystemType FROM Win32_ComputerSystem"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            if (o["PCSystemType"] != null)
                            {
                                int pst = Convert.ToInt32(o["PCSystemType"]);
                                if (pst == 2 || pst == 8) return true;
                                if (pst == 1 || pst == 3 || pst == 4 || pst == 5 || pst == 7) return false;
                            }
                        }
                    }
                }
            }
            catch { }

            int nativeRole = GetNativePlatformRole();
            if (nativeRole == 2) return true;
            if (nativeRole == 1) return false;

            // 2) Fallback when SMBIOS / ACPI platform role is unspecified: check non-UPS batteries
            try
            {
                using (ManagementObjectSearcher s = CreateSafeSearcher("SELECT Name, Description FROM Win32_Battery"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            string nm = Convert.ToString(o["Name"] ?? "") + " " + Convert.ToString(o["Description"] ?? "");
                            if (Regex.IsMatch(nm, @"\bUPS\b|Uninterruptible", RegexOptions.IgnoreCase)) continue;
                            return true;
                        }
                    }
                }
            }
            catch { }

            try
            {
                PowerStatus ps = SystemInformation.PowerStatus;
                if (ps != null && (ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 && ps.BatteryChargeStatus != BatteryChargeStatus.Unknown)
                    return true;
            }
            catch { }
            return false;
        }

        public class AntivirusProductInfo
        {
            public string Name = "Windows Defender";
            public bool IsDefender = true;
            public string ExePath = "";
        }

        public static bool IsDomainJoined()
        {
            try
            {
                using (ManagementObjectSearcher s = CreateSafeSearcher("SELECT PartOfDomain FROM Win32_ComputerSystem"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            if (o["PartOfDomain"] != null && Convert.ToBoolean(o["PartOfDomain"]))
                                return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public static AntivirusProductInfo GetCurrentAntivirusInfo()
        {
            AntivirusProductInfo defenderInfo = new AntivirusProductInfo { Name = "Microsoft Defender Antivirus", IsDefender = true, ExePath = "" };
            try
            {
                EnumerationOptions opts = new EnumerationOptions
                {
                    Timeout = TimeSpan.FromSeconds(4),
                    ReturnImmediately = true,
                    Rewindable = false
                };
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(
                    new ManagementScope(@"\\.\root\SecurityCenter2"),
                    new ObjectQuery("SELECT displayName, productState, pathToSignedProductExe FROM AntiVirusProduct"), opts))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            string name = Convert.ToString(o["displayName"] ?? "").Trim();
                            if (string.IsNullOrEmpty(name)) continue;
                            bool isDef = (name.IndexOf("Windows Defender", StringComparison.OrdinalIgnoreCase) >= 0
                                       || name.IndexOf("Microsoft Defender", StringComparison.OrdinalIgnoreCase) >= 0);
                            uint state = 0;
                            if (o["productState"] != null) state = Convert.ToUInt32(o["productState"]);
                            bool active = ((state & 0x1000U) != 0);
                            string exePath = Convert.ToString(o["pathToSignedProductExe"] ?? "").Trim();
                            if (!isDef && active)
                            {
                                return new AntivirusProductInfo { Name = name, IsDefender = false, ExePath = exePath };
                            }
                        }
                    }
                }
            }
            catch { }
            return defenderInfo;
        }

        public static string GetActiveThirdPartyAntivirusName()
        {
            try
            {
                EnumerationOptions opts = new EnumerationOptions
                {
                    Timeout = TimeSpan.FromSeconds(4),
                    ReturnImmediately = true,
                    Rewindable = false
                };
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(new ManagementScope(@"\\.\root\SecurityCenter2"), new ObjectQuery("SELECT displayName, productState FROM AntiVirusProduct"), opts))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            string name = Convert.ToString(o["displayName"] ?? "").Trim();
                            if (string.IsNullOrEmpty(name)) continue;
                            if (name.IndexOf("Windows Defender", StringComparison.OrdinalIgnoreCase) >= 0
                                || name.IndexOf("Microsoft Defender", StringComparison.OrdinalIgnoreCase) >= 0)
                                continue;
                            if (o["productState"] != null)
                            {
                                uint state = Convert.ToUInt32(o["productState"]);
                                // Bitmask 0x1000 indicates Real-Time Protection is actively enabled in SecurityCenter2
                                if ((state & 0x1000U) != 0)
                                    return name;
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        public static bool IsMicrosoftStoreInstalled()
        {
            try
            {
                RegistryView view = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default;
                using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (RegistryKey apps = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Applications", false))
                {
                    if (apps != null)
                    {
                        foreach (string sub in apps.GetSubKeyNames())
                        {
                            if (sub.StartsWith("Microsoft.WindowsStore_", StringComparison.OrdinalIgnoreCase))
                                return true;
                        }
                    }
                }
            }
            catch { }
            try
            {
                string wa = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
                if (Directory.Exists(wa))
                    return Directory.GetDirectories(wa, "Microsoft.WindowsStore_*").Length > 0;
            }
            catch { }
            return false;
        }

        public static string GetLiveSecuritySummary()
        {
            string wu = "ON";
            try
            {
                using (ServiceController sc = new ServiceController("wuauserv"))
                {
                    if (sc.StartType == ServiceStartMode.Disabled) wu = "OFF";
                }
            }
            catch { }
            try
            {
                object pol = NativeHelpers.GetRegValue(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate");
                if (pol != null && Convert.ToInt32(pol) == 1) wu = "OFF";
            }
            catch { }

            string def = "ON";
            try
            {
                using (ServiceController sc = new ServiceController("WinDefend"))
                {
                    if (sc.Status != ServiceControllerStatus.Running) def = "OFF";
                }
            }
            catch { def = "OFF"; }
            try
            {
                object rtpPol = NativeHelpers.GetRegValue(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring");
                object rtpUsr = NativeHelpers.GetRegValue(@"HKLM:\SOFTWARE\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring");
                if ((rtpPol != null && Convert.ToInt32(rtpPol) == 1) || (rtpUsr != null && Convert.ToInt32(rtpUsr) == 1))
                    def = "OFF";
            }
            catch { }
            if (def == "OFF")
            {
                string thirdAv = GetActiveThirdPartyAntivirusName();
                if (!string.IsNullOrEmpty(thirdAv)) def = "ON";
            }

            return string.Format("WinUpdate: {0}  |  Defender: {1}", wu, def);
        }

        public static string GetNetFx3State()
        {
            try
            {
                object v = NativeHelpers.GetRegValue(@"HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v3.5", "Install");
                if (v != null && Convert.ToInt32(v) == 1) return "Enabled";
                return "Disabled";
            }
            catch { return "Unknown"; }
        }

        public static async Task CollectAndWriteProfileAsync(SystemProfile sp, AppLogger logger)
        {
            await Task.Run(async () =>
            {
                StringBuilder sb = new StringBuilder();
                string ts = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                sb.AppendLine("========================================================================");
                sb.AppendLine("  iBogy - WINDOWS 10 / 11 OPTIMIZER & SETUP TOOLKIT (DIAGNOSTICS LOG)");
                sb.AppendLine(string.Format("  Version: {0} ({1})   |   Timestamp: {2}", AppConfig.Version, AppConfig.Brand, ts));
                sb.AppendLine("========================================================================");

                // Refine OS Caption & Laptop detection asynchronously with 4s WMI timeout
                try
                {
                    using (ManagementObjectSearcher s = CreateSafeSearcher("SELECT Caption, BuildNumber FROM Win32_OperatingSystem"))
                    using (ManagementObjectCollection col = s.Get())
                    {
                        foreach (ManagementObject o in col)
                        {
                            using (o)
                            {
                                string cap = Convert.ToString(o["Caption"] ?? "").Trim();
                                if (!string.IsNullOrEmpty(cap)) sp.OSCaption = cap;
                                int b;
                                if (int.TryParse(Convert.ToString(o["BuildNumber"]), out b) && b > 0) sp.OSBuild = b;
                                break;
                            }
                        }
                    }
                    sp.IsWin11 = (sp.OSBuild >= 22000);
                    sp.IsLTSC = Regex.IsMatch(sp.OSCaption, "LTSC|LTSB", RegexOptions.IgnoreCase)
                             || Regex.IsMatch(sp.OSEditionId, "EnterpriseS|IoTEnterpriseS", RegexOptions.IgnoreCase);
                    sp.OSName = sp.IsWin11 ? "Windows 11" : "Windows 10";
                    sp.OSTag = sp.IsLTSC ? (sp.OSName + " LTSC") : sp.OSName;
                    sp.IsLaptop = DetectLaptop();
                    sp.DeviceType = sp.IsLaptop ? "Laptop / Mobile" : "Desktop";
                }
                catch { }

                // Activation check (safe: marks ActivationChecked=true ONLY when WMI Licensing service returns valid SKU row(s))
                string actState = "Unknown";
                try
                {
                    int rows = 0;
                    bool act = false;
                    using (ManagementObjectSearcher s = CreateSafeSearcher(
                        "SELECT LicenseStatus FROM SoftwareLicensingProduct WHERE PartialProductKey IS NOT NULL AND ApplicationId='55c92734-d682-4d71-983e-d6ec3f16059f'"))
                    using (ManagementObjectCollection col = s.Get())
                    {
                        foreach (ManagementObject o in col)
                        {
                            using (o)
                            {
                                rows++;
                                if (o["LicenseStatus"] != null && Convert.ToInt32(o["LicenseStatus"]) == 1) { act = true; break; }
                            }
                        }
                    }
                    if (rows == 0)
                    {
                        // Handle completely unactivated installs where no partial key is registered yet
                        using (ManagementObjectSearcher s2 = CreateSafeSearcher(
                            "SELECT LicenseStatus FROM SoftwareLicensingProduct WHERE ApplicationId='55c92734-d682-4d71-983e-d6ec3f16059f'"))
                        using (ManagementObjectCollection col2 = s2.Get())
                        {
                            foreach (ManagementObject o in col2)
                            {
                                using (o)
                                {
                                    rows++;
                                    if (o["LicenseStatus"] != null && Convert.ToInt32(o["LicenseStatus"]) == 1) { act = true; break; }
                                }
                            }
                        }
                    }
                    if (rows > 0)
                    {
                        sp.ActivationChecked = true;
                        sp.IsActivated = act;
                        actState = act ? "Activated" : "Not Activated";
                    }
                }
                catch { }

                string archStr = sp.Is64BitOS ? "64-bit" : "32-bit";
                string buildFull = string.IsNullOrEmpty(sp.OSUBR) ? sp.OSBuild.ToString() : (sp.OSBuild + "." + sp.OSUBR);
                string winType = sp.IsLTSC ? "LTSC / EnterpriseS" : "Standard";
                string nfxState = GetNetFx3State();

                sb.AppendLine("[OS]");
                sb.AppendLine("  Caption        : " + sp.OSCaption);
                sb.AppendLine(string.Format("  Edition / Type : {0} | {1} (IsLTSC={2}, IsWin11={3})", sp.OSEditionId, winType, sp.IsLTSC, sp.IsWin11));
                sb.AppendLine(string.Format("  Version/Build  : {0} (Build {1}) | {2} | .NET CLR {3}", sp.OSDisplayVer, buildFull, archStr, Environment.Version));
                sb.AppendLine("  Activation     : " + actState);
                sb.AppendLine("  .NET 3.5 State : " + nfxState);

                // Hardware
                string mobo = "Unknown";
                string cpuText = "Unknown";
                string ramText = "Unknown";
                List<string> gpuList = new List<string>();
                string driveText = "Unknown";
                string powerText = "Unknown";

                try
                {
                    using (ManagementObjectSearcher s = CreateSafeSearcher("SELECT Manufacturer, Model, TotalPhysicalMemory FROM Win32_ComputerSystem"))
                    using (ManagementObjectCollection col = s.Get())
                    {
                        foreach (ManagementObject o in col)
                        {
                            using (o)
                            {
                                string mf = Convert.ToString(o["Manufacturer"] ?? "").Trim();
                                string md = Convert.ToString(o["Model"] ?? "").Trim();
                                sp.PCModel = (mf + " - " + md).Trim(' ', '-');
                                if (o["TotalPhysicalMemory"] != null)
                                    sp.RamGb = Math.Round(Convert.ToDouble(o["TotalPhysicalMemory"]) / 1073741824.0, 1);
                                break;
                            }
                        }
                    }
                }
                catch { }

                try
                {
                    using (ManagementObjectSearcher s = CreateSafeSearcher("SELECT FreePhysicalMemory, TotalVisibleMemorySize FROM Win32_OperatingSystem"))
                    using (ManagementObjectCollection col = s.Get())
                    {
                        foreach (ManagementObject o in col)
                        {
                            using (o)
                            {
                                double freeGb = Math.Round(Convert.ToDouble(o["FreePhysicalMemory"]) / 1048576.0, 1);
                                if (sp.RamGb <= 0) sp.RamGb = Math.Round(Convert.ToDouble(o["TotalVisibleMemorySize"]) / 1048576.0, 1);
                                string tier = sp.RamGb <= 4.5 ? "Low-Spec" : (sp.RamGb <= 9.0 ? "Mid-Spec" : "High-Spec");
                                if (sp.RamGb <= 4.5) sp.IsLowSpec = true;
                                ramText = string.Format(CultureInfo.InvariantCulture, "{0:0.0} GB usable ({1:0.0} GB free) [{2}]", sp.RamGb, freeGb, tier);
                                break;
                            }
                        }
                    }
                }
                catch { ramText = sp.RamGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB"; }

                try
                {
                    using (ManagementObjectSearcher s = CreateSafeSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard"))
                    using (ManagementObjectCollection col = s.Get())
                    {
                        foreach (ManagementObject o in col)
                        {
                            using (o)
                            {
                                mobo = (Convert.ToString(o["Manufacturer"] ?? "") + " " + Convert.ToString(o["Product"] ?? "")).Trim();
                                break;
                            }
                        }
                    }
                }
                catch { }

                try
                {
                    using (ManagementObjectSearcher s = CreateSafeSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor"))
                    using (ManagementObjectCollection col = s.Get())
                    {
                        foreach (ManagementObject o in col)
                        {
                            using (o)
                            {
                                string nm = Convert.ToString(o["Name"] ?? "Unknown").Trim();
                                int cores = Convert.ToInt32(o["NumberOfCores"] ?? 0);
                                int threads = Convert.ToInt32(o["NumberOfLogicalProcessors"] ?? 0);
                                int mhz = Convert.ToInt32(o["MaxClockSpeed"] ?? 0);
                                if (cores > 0 && cores <= 2) sp.IsLowSpec = true;
                                sp.CpuShort = nm;
                                cpuText = string.Format(CultureInfo.InvariantCulture, "{0} ({1}C / {2}T @ {3} MHz)", nm, cores, threads, mhz);
                                break;
                            }
                        }
                    }
                }
                catch { }

                try
                {
                    using (ManagementObjectSearcher s = CreateSafeSearcher("SELECT Name, DriverVersion, AdapterRAM FROM Win32_VideoController"))
                    using (ManagementObjectCollection col = s.Get())
                    {
                        foreach (ManagementObject o in col)
                        {
                            using (o)
                            {
                                string nm = Convert.ToString(o["Name"] ?? "GPU").Trim();
                                string drv = Convert.ToString(o["DriverVersion"] ?? "").Trim();
                                string vram = "";
                                if (o["AdapterRAM"] != null)
                                {
                                    double vGb = Math.Round(Convert.ToDouble(o["AdapterRAM"]) / 1073741824.0, 1);
                                    if (vGb >= 0.5) vram = string.Format(CultureInfo.InvariantCulture, ", {0:0.0} GB", vGb);
                                }
                                gpuList.Add(string.Format("{0} (Driver {1}{2})", nm, drv, vram));
                            }
                        }
                    }
                }
                catch { }

                try
                {
                    string sysDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
                    DriveInfo di = new DriveInfo(sysDrive);
                    double totG = Math.Round(di.TotalSize / 1073741824.0, 1);
                    double freG = Math.Round(di.AvailableFreeSpace / 1073741824.0, 1);
                    string lbl = "";
                    try { lbl = di.VolumeLabel; } catch { }
                    driveText = string.Format("{0} [{1}] {2:0.0} GB total, {3:0.0} GB free", sysDrive.TrimEnd('\\'), string.IsNullOrEmpty(lbl) ? "No Label" : lbl, totG, freG);
                }
                catch { }

                try
                {
                    object schemeObj = NativeHelpers.GetRegValue(@"HKLM:\SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes", "ActivePowerScheme");
                    string guid = Convert.ToString(schemeObj ?? "").Trim().ToLowerInvariant();
                    if (!string.IsNullOrEmpty(guid))
                    {
                        string sName = "";
                        if (guid == "381b4222-f694-41f0-9685-ff5bb260df2e") sName = "Balanced";
                        else if (guid == "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c") sName = "High performance";
                        else if (guid == "a1841308-3541-4fab-bc81-f71556f20b4a") sName = "Power saver";
                        else if (guid == "e9a42b02-d5df-448d-aa00-03f14749eb61") sName = "Ultimate Performance";
                        else
                        {
                            object fnObj = NativeHelpers.GetRegValue(@"HKLM:\SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes\" + guid, "FriendlyName");
                            string fn = Convert.ToString(fnObj ?? "").Trim();
                            if (!string.IsNullOrEmpty(fn))
                            {
                                int comma = fn.LastIndexOf(',');
                                sName = comma >= 0 ? fn.Substring(comma + 1).Trim() : fn;
                            }
                        }
                        powerText = string.IsNullOrEmpty(sName) ? ("GUID: " + guid) : ("GUID: " + guid + " (" + sName + ")");
                    }
                }
                catch { }

                sb.AppendLine("[HARDWARE]");
                sb.AppendLine(string.Format("  PC / Model     : {0} ({1})", sp.PCModel, sp.DeviceType));
                sb.AppendLine("  Motherboard    : " + mobo);
                sb.AppendLine("  CPU            : " + cpuText);
                sb.AppendLine("  RAM            : " + ramText);
                sb.AppendLine("  GPU(s)         : " + (gpuList.Count > 0 ? string.Join(" | ", gpuList.ToArray()) : "Unknown"));
                sb.AppendLine("  System Drive   : " + driveText);
                sb.AppendLine("  Active Power   : " + powerText);

                // Network Adapters
                sb.AppendLine("[NETWORK ADAPTERS]");
                try
                {
                    int netCount = 0;
                    using (ManagementObjectSearcher s = CreateSafeSearcher("SELECT NetConnectionID, Name, NetConnectionStatus, Speed FROM Win32_NetworkAdapter WHERE PhysicalAdapter = True"))
                    using (ManagementObjectCollection col = s.Get())
                    {
                        foreach (ManagementObject o in col)
                        {
                            using (o)
                            {
                                string nid = Convert.ToString(o["NetConnectionID"] ?? "");
                                if (string.IsNullOrWhiteSpace(nid)) continue;
                                string nm = Convert.ToString(o["Name"] ?? "");
                                int stCode = o["NetConnectionStatus"] != null ? Convert.ToInt32(o["NetConnectionStatus"]) : -1;
                                string st = stCode == 2 ? "Connected" : (stCode == 7 ? "Disconnected" : "Status=" + stCode);
                                long spd = o["Speed"] != null ? Convert.ToInt64(o["Speed"]) : 0;
                                string spdStr = (stCode != 2 || spd <= 0 || spd > 1000000000000L) ? "N/A"
                                    : (spd >= 1000000000L ? ((spd / 1000000000L) + " Gbps") : (spd >= 1000000L ? ((spd / 1000000L) + " Mbps") : "0 bps"));
                                sb.AppendLine(string.Format("  - {0} | {1} | {2} | {3}", nid, nm, st, spdStr));
                                netCount++;
                            }
                        }
                    }
                    if (netCount == 0) sb.AppendLine("  (None detected)");
                }
                catch { sb.AppendLine("  (Network query unavailable)"); }

                // Windows Integrity / LTSC & Modded Pre-check (Registry AppxAllUserStore avoids WindowsApps ACL denial!)
                sp.HasStore = IsMicrosoftStoreInstalled();

                string wgPath = NativeHelpers.GetWingetPath();
                sp.HasWinget = !string.IsNullOrEmpty(wgPath);
                string wgInfo = "Missing (LTSC / App Installer not installed)";
                if (sp.HasWinget)
                {
                    wgInfo = "Present (" + wgPath + ")";
                }

                string tamperInfo = "N/A";
                try
                {
                    object tp = NativeHelpers.GetRegValue(@"HKLM:\SOFTWARE\Microsoft\Windows Defender\Features", "TamperProtection");
                    if (tp != null)
                    {
                        int iv = Convert.ToInt32(tp);
                        tamperInfo = (iv == 5 || iv == 1) ? "ON" : "OFF";
                    }
                }
                catch { }

                string secBoot = "Unknown";
                try
                {
                    object sbv = NativeHelpers.GetRegValue(@"HKLM:\SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");
                    if (sbv != null) secBoot = Convert.ToInt32(sbv) == 1 ? "ON" : "OFF";
                }
                catch { }

                string testSign = "OFF";
                try
                {
                    Tuple<bool, bool, bool> bcdFlags = await NativeHelpers.ReadBcdBootFlagsAsync();
                    if (bcdFlags.Item2) testSign = "ON";
                }
                catch { }

                string[] svcNames = new string[] { "wuauserv", "BITS", "UsoSvc", "CryptSvc", "msiserver", "TrustedInstaller", "AppXSvc", "WinDefend", "wscsvc", "Dnscache", "mpssvc", "Audiosrv", "Spooler", "w32time" };
                List<string> svcParts = new List<string>();
                int disabledCore = 0;
                foreach (string sn in svcNames)
                {
                    try
                    {
                        using (ServiceController sc = new ServiceController(sn))
                        {
                            ServiceControllerStatus st = sc.Status;
                            ServiceStartMode sm = sc.StartType;
                            svcParts.Add(string.Format("{0}={1}/{2}", sn, st, sm));
                            if (sm == ServiceStartMode.Disabled) disabledCore++;
                        }
                    }
                    catch { svcParts.Add(sn + "=MISSING"); }
                }

                sb.AppendLine("[WINDOWS INTEGRITY / LTSC & MOBILE TECH PRE-CHECK]");
                sb.AppendLine("  Microsoft Store: " + (sp.HasStore ? "Present" : "Missing (LTSC / Stripped)"));
                sb.AppendLine("  winget CLI     : " + wgInfo);
                sb.AppendLine("  Tamper Protect : " + tamperInfo);
                sb.AppendLine(string.Format("  Secure Boot    : {0}   |   Test Signing Mode: {1}", secBoot, testSign));
                sb.AppendLine(string.Format("  Disabled Core  : {0} of {1} checked core services disabled", disabledCore, svcNames.Length));
                sb.AppendLine("  Core Services  : " + string.Join(" | ", svcParts.ToArray()));
                sb.AppendLine("========================================================================");

                logger.WriteRawBlock(sb.ToString());
                sp.DiagSummaryLine = string.Format("PC: {0} ({1}) | CPU: {2} | RAM: {3:0.0} GB | OS: {4} Build {5} | Store={6} | winget={7}",
                    sp.PCModel, sp.DeviceType, sp.CpuShort, sp.RamGb, sp.OSTag, buildFull,
                    sp.HasStore ? "Yes" : "No", sp.HasWinget ? "Yes" : "No");
            });
        }
    }
}
