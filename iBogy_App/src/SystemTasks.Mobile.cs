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
        // 14. MOBILE TECHNICIAN TOOLS: SAMFW-STYLE SIGNATURE CHECK, AUTO-RESUME,
        //     MOBILE TOOLS DEFENDER EXCLUDER & DRIVERS ENGINE
        // =========================================================================
        public const string MobileResumeTaskName = "iBogy_ResumeMobileDrivers";

        public class DriverSigStatus
        {
            public bool IsDisabledActive = false;               // True right now in running kernel (F7 or active bcdedit) -> unsigned drivers allowed
            public bool BootedWithF7OrNoIntegrity = false;      // SamFw Line 1: DISABLE_INTEGRITY_CHECKS (Pass / Fail)
            public bool BcdNoIntegrityOn = false;               // SamFw Line 2: No integrity checks (Pass / Not set)
            public bool BcdLoadOptionsDisableIntegrity = false; // BCD loadoptions DISABLE_INTEGRITY_CHECKS
            public bool TestSigningOn = false;                  // SamFw Line 3: Test signing (Live OR BCD)
            public bool LiveTestSigningOn = false;              // Active right now in running kernel SystemStartOptions
            public bool BcdTestSigningOn = false;               // Stored in BCD store
            public bool SecureBootOn = false;
            public bool MemoryIntegrityHvciOn = false;          // Core Isolation HVCI (can block unsigned MTK/Checkm8 drivers)
            public string RawStartOptions = "";

            public bool IsCleanlyDisabledNow
            {
                get { return BootedWithF7OrNoIntegrity && !TestSigningOn; }
            }

            public bool IsBcdConfiguredCleanly
            {
                get { return BcdNoIntegrityOn && BcdLoadOptionsDisableIntegrity && !BcdTestSigningOn && !SecureBootOn; }
            }
        }

        public static bool IsSecureBootEnabled()
        {
            try
            {
                object v = NativeHelpers.GetRegValue(@"HKLM:\SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");
                return v != null && Convert.ToInt32(v) == 1;
            }
            catch { return false; }
        }

        public static bool IsMemoryIntegrityHvciEnabled()
        {
            try
            {
                object v = NativeHelpers.GetRegValue(@"HKLM:\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled");
                return v != null && Convert.ToInt32(v) == 1;
            }
            catch { return false; }
        }

        public static async Task<DriverSigStatus> CheckDriverSignatureStatusAsync()
        {
            DriverSigStatus st = new DriverSigStatus();
            st.SecureBootOn = IsSecureBootEnabled();
            st.MemoryIntegrityHvciOn = IsMemoryIntegrityHvciEnabled();

            // 1) Check live running Windows kernel boot flags (SamFw Line 1: DISABLE_INTEGRITY_CHECKS — detects BOTH F7 & bcdedit!)
            try
            {
                object optObj = NativeHelpers.GetRegValue(@"HKLM:\SYSTEM\CurrentControlSet\Control", "SystemStartOptions");
                if (optObj != null)
                {
                    st.RawStartOptions = optObj.ToString().Trim();
                    string upper = st.RawStartOptions.ToUpperInvariant();
                    if (upper.Contains("DISABLE_INTEGRITY_CHECKS"))
                        st.BootedWithF7OrNoIntegrity = true;
                    if (upper.Contains("TESTSIGNING"))
                    {
                        st.LiveTestSigningOn = true;
                        st.TestSigningOn = true;
                    }
                }
            }
            catch { }

            // 2) Check BCD store (100% language-independent: works on Arabic, English, French, German, etc. Windows!)
            try
            {
                Tuple<bool, bool, bool> bcdFlags = await NativeHelpers.ReadBcdBootFlagsAsync();
                if (bcdFlags.Item1) st.BcdNoIntegrityOn = true;
                if (bcdFlags.Item2) { st.BcdTestSigningOn = true; st.TestSigningOn = true; }
                if (bcdFlags.Item3) st.BcdLoadOptionsDisableIntegrity = true;
            }
            catch { }

            // Active right now in running session? (Either booted via F7 / DISABLE_INTEGRITY_CHECKS, OR running in TESTSIGNING)
            st.IsDisabledActive = st.BootedWithF7OrNoIntegrity || (st.LiveTestSigningOn && !st.SecureBootOn);
            return st;
        }

        public static void LogSamFwStyleDriverSigStatus(DriverSigStatus st, AppLogger logger)
        {
            if (st == null || logger == null) return;
            logger.Info("----- Driver Signature Enforcement Status (SamFw Check) -----");
            logger.Log("  DISABLE_INTEGRITY_CHECKS : " + (st.BootedWithF7OrNoIntegrity ? "Pass" : "Fail"), st.BootedWithF7OrNoIntegrity ? "OK" : "WARN");
            logger.Log("  No integrity checks (BCD): " + (st.BcdNoIntegrityOn ? "Pass (ON)" : "Not set"), st.BcdNoIntegrityOn ? "OK" : "INFO");
            logger.Log("  LoadOptions (BCD)        : " + (st.BcdLoadOptionsDisableIntegrity ? "DISABLE_INTEGRITY_CHECKS" : "Not set"), st.BcdLoadOptionsDisableIntegrity ? "OK" : "INFO");
            logger.Log("  Test signing             : " + (st.TestSigningOn ? "Yes (ON)" : "OFF"), st.TestSigningOn ? "WARN" : "OK");
            logger.Log("  UEFI Secure Boot         : " + (st.SecureBootOn ? "Enabled" : "Disabled"), st.SecureBootOn ? "WARN" : "OK");
            if (st.MemoryIntegrityHvciOn)
                logger.Warn("  Memory Integrity (HVCI)  : Enabled (turn OFF in Windows Security -> Core Isolation if unsigned MTK/iPhone drivers fail)");
            logger.Info("-------------------------------------------------------------");
        }

        public static async Task KillAdbAndFastbootAsync(AppLogger logger)
        {
            logger.SetStatus("Killing stuck ADB / Fastboot connections ...");
            int killed = 0;
            string[] procs = new string[] { "adb", "fastboot" };
            foreach (string pn in procs)
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(pn))
                    {
                        using (p) { try { p.Kill(); killed++; } catch { } }
                    }
                }
                catch { }
            }
            await Task.Delay(300);

            // Remove dead phantom ROOT\USB\* stub nodes stuck on Code 10 (e.g., unplugged AllWinner LiveSuit) — leaves DriverStore INF intact!
            int removedStubs = 0;
            try
            {
                List<string> stubIds = new List<string>();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT PNPDeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode = 10"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            string pnpId = Convert.ToString(o["PNPDeviceID"] ?? "").Trim();
                            if (pnpId.StartsWith(@"ROOT\USB\", StringComparison.OrdinalIgnoreCase))
                                stubIds.Add(pnpId);
                        }
                    }
                }
                string pnpExe = NativeHelpers.ResolveSystemTool("pnputil.exe");
                foreach (string id in stubIds)
                {
                    ProcResult rr = await NativeHelpers.RunProcessAsync(pnpExe, string.Format("/remove-device \"{0}\"", id), 20, logger, "Removing dead USB stub " + id, true);
                    if (rr.ExitCode == 0) removedStubs++;
                }
            }
            catch { }

            if (killed > 0 || removedStubs > 0)
            {
                logger.Ok(string.Format("Terminated {0} stuck ADB/Fastboot process(es) and cleaned {1} dead ROOT\\USB stub node(s). Ports are now free.", killed, removedStubs));
                logger.AddResult("Kill stuck ADB / Fastboot", "OK", killed + " proc(s), " + removedStubs + " stub(s) cleaned");
            }
            else
            {
                logger.Info("No running ADB / Fastboot processes or dead USB stubs found — ports are clean.");
                logger.AddResult("Kill stuck ADB / Fastboot", "OK", "Already clean");
            }
        }

        private static string FindAdbExePath()
        {
            try
            {
                string defaultPath = @"C:\platform-tools\adb.exe";
                if (File.Exists(defaultPath)) return defaultPath;
                string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (string d in pathEnv.Split(';'))
                {
                    if (string.IsNullOrWhiteSpace(d)) continue;
                    try
                    {
                        string cand = Path.Combine(d.Trim(), "adb.exe");
                        if (File.Exists(cand)) return cand;
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        public static async Task<Tuple<bool, string, string>> RunSchoolTabletSetupAsync(AppLogger logger)
        {
            if (logger != null)
                logger.SetStatus("Preparing School Tablet setup (ADB check) ...");

            string adb = FindAdbExePath();
            if (string.IsNullOrEmpty(adb))
            {
                bool online = await WaitInternetAsync(3);
                if (online)
                {
                    if (logger != null) logger.Info("ADB not found locally — installing Google Platform Tools ...");
                    await InstallGooglePlatformToolsDirectAsync(logger);
                    adb = FindAdbExePath();
                }
            }
            if (string.IsNullOrEmpty(adb))
            {
                string enErr = "ADB (adb.exe) was not found and could not be downloaded.\r\nConnect to the internet or install 'Google Android USB & ADB / Fastboot' from the Drivers Health Check first.";
                string arErr = "أداة الاتصال (adb.exe) غير موجودة وتعذّر تحميلها.\r\nاتصل بالإنترنت أو ثبّت تعريف Google Android USB & ADB من شاشة فحص التعريفات أولاً.";
                if (logger != null) logger.Warn("School Tablet aborted: adb.exe not found.");
                return Tuple.Create(false, enErr, arErr);
            }

            if (logger != null) logger.SetStatus("Starting ADB server & checking connected tablet ...");
            await NativeHelpers.RunProcessAsync(adb, "start-server", 25, null, null, true);
            ProcResult devRes = await NativeHelpers.RunProcessAsync(adb, "devices", 20, null, null, true);

            bool hasAuthorizedDevice = false;
            bool hasUnauthorizedDevice = false;
            bool pastHeader = false;
            foreach (string raw in (devRes.StdOut ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw.Trim();
                if (line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase))
                {
                    pastHeader = true;
                    continue;
                }
                if (!pastHeader) continue;
                string[] parts = Regex.Split(line, @"\s+");
                if (parts.Length >= 2)
                {
                    string st = parts[1].ToLowerInvariant();
                    if (st == "device") hasAuthorizedDevice = true;
                    else if (st == "unauthorized") hasUnauthorizedDevice = true;
                }
            }

            if (!hasAuthorizedDevice)
            {
                if (hasUnauthorizedDevice)
                {
                    if (logger != null) logger.Warn("School Tablet aborted: device is unauthorized.");
                    return Tuple.Create(
                        false,
                        "The tablet is connected, but USB Debugging is NOT authorized yet.\r\nLook at the tablet screen, check 'Always allow from this computer', tap 'Allow', and try again.",
                        "التابلت متصل بالكمبيوتر، لكن لم تتم الموافقة على تصحيح أخطاء USB بعد.\r\nافتح شاشة التابلت، علّم على «السماح دائماً من هذا الكمبيوتر»، واضغط «سماح»، ثم أعد المحاولة.");
                }
                if (logger != null) logger.Warn("School Tablet aborted: no ADB device connected.");
                return Tuple.Create(
                    false,
                    "No tablet detected via ADB.\r\nEnable USB Debugging on the tablet, plug in the USB cable, accept the authorization prompt, and try again.",
                    "لم يتم العثور على أي تابلت متصل عبر ADB.\r\nفعّل خيار تصحيح أخطاء USB من خيارات المطور، وصّل الكابل، ووافق على الرسالة ثم أعد المحاولة.");
            }

            string[] packages = new string[]
            {
                "com.samsung.android.app.updatecenter",
                "com.samsung.android.mapsagent",
                "com.samsung.android.rampart",
                "com.samsung.android.cidmanager",
                "com.samsung.android.knox.attestation",
                "com.samsung.android.sm.devicesecurity",
                "com.samsung.android.app.omcagent",
                "com.sec.android.app.samsungapps",
                "com.samsung.android.knox.analytics.uploader",
                "com.samsung.android.mdm",
                "com.samsung.android.knox.kpecore",
                "com.mygalaxy.service",
                "com.samsung.android.knox.containercore",
                "com.samsung.knox.securefolder",
                "com.wssyncmldm",
                "com.google.android.gms.supervision"
            };

            int removed = 0;
            int alreadyAbsent = 0;
            int failed = 0;

            for (int i = 0; i < packages.Length; i++)
            {
                string pkg = packages[i];
                if (logger != null)
                {
                    logger.SetStatus(string.Format("School Tablet [{0}/{1}]: Removing {2} ...", i + 1, packages.Length, pkg));
                    logger.SetSubProgress((double)(i + 1) / (packages.Length + 3));
                }
                ProcResult r = await NativeHelpers.RunProcessAsync(adb, "shell pm uninstall --user 0 " + pkg, 25, null, null, true);
                string combined = ((r.StdOut ?? "") + " " + (r.StdErr ?? "")).Trim();
                if (combined.IndexOf("Success", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    removed++;
                    if (logger != null) logger.Ok("  Removed: " + pkg);
                }
                else if (combined.IndexOf("not installed for 0", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         combined.IndexOf("Unknown package", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    alreadyAbsent++;
                    if (logger != null) logger.Info("  Already absent: " + pkg);
                }
                else
                {
                    failed++;
                    if (logger != null) logger.Warn("  Could not remove " + pkg + (string.IsNullOrEmpty(combined) ? "" : (" (" + combined + ")")));
                }
            }

            // Rename tablet to iBogy across global, secure & system settings
            if (logger != null) logger.SetStatus("Renaming tablet to iBogy ...");
            string[] renameCmds = new string[]
            {
                "shell settings put global device_name iBogy",
                "shell settings put secure bluetooth_name iBogy",
                "shell settings put system device_name iBogy"
            };
            int renameOk = 0;
            foreach (string cmd in renameCmds)
            {
                ProcResult rr = await NativeHelpers.RunProcessAsync(adb, cmd, 20, null, null, true);
                if (rr.ExitCode == 0) renameOk++;
            }
            if (logger != null)
            {
                logger.Ok(string.Format("School Tablet finished: {0} removed, {1} already absent, {2} skipped/failed | Renamed to iBogy ({3}/3 settings).", removed, alreadyAbsent, failed, renameOk));
                logger.AddResult("School Tablet Setup", failed == 0 ? "OK" : "WARN", removed + " removed, renamed iBogy");
                logger.SetSubProgress(1.0);
            }

            string enSummary = string.Format(
                "School Tablet setup completed!\r\n\r\n" +
                "- Packages removed: {0}\r\n" +
                "- Already absent: {1}\r\n" +
                "- Could not remove: {2}\r\n" +
                "- Device name set to 'iBogy': {3}/3 settings\r\n\r\n" +
                "Restart the tablet to apply all changes cleanly.",
                removed, alreadyAbsent, failed, renameOk);
            string arSummary = string.Format(
                "تم تنفيذ إعداد تابلت المدرسة بنجاح!\r\n\r\n" +
                "• حزم تم حذفها: {0}\r\n" +
                "• غير موجودة مسبقاً: {1}\r\n" +
                "• تعذّر حذفها: {2}\r\n" +
                "• تسمية التابلت باسم iBogy: تم ({3}/3 إعدادات)\r\n\r\n" +
                "أعد تشغيل التابلت لتطبيق التعديلات بالكامل.",
                removed, alreadyAbsent, failed, renameOk);

            return Tuple.Create(true, enSummary, arSummary);
        }

        // =========================================================================
        // 14b. FIX USB MODE-SWITCH / RE-ENUMERATION ON MODDED WINDOWS
        //      (MTK Preloader -> BROM -> DA, Qualcomm EDL 9008, iPhone DFU -> Exploit)
        // =========================================================================
        public static async Task<int> RepairMobileUsbReEnumerationServicesAsync(AppLogger logger)
        {
            logger.SetStatus("Repairing Windows USB Plug-and-Play & mode-switch services (MTK / iPhone / Qualcomm) ...");
            int fixedCount = 0;

            // 1) Critical PnP, Device Install, UMDF, UsbDk, LibUSB & Apple Mobile Device services
            //    Modded/Lite Windows builds (X-Lite, Ghost Spectre, Tiny11) frequently disable DeviceInstall / DsmSvc / WudfSvc / ShellHWDetection,
            //    causing phones to stall when switching USB PID/VID on the same cable (Preloader -> BROM -> DA, DFU -> Checkm8/Exploit)!
            Dictionary<string, Tuple<string, int, bool>> usbSvcs = new Dictionary<string, Tuple<string, int, bool>>
            {
                { "PlugPlay",                    Tuple.Create("Auto",   2, true)  },
                { "DeviceInstall",               Tuple.Create("Manual", 3, true)  },
                { "DsmSvc",                      Tuple.Create("Manual", 3, true)  },
                { "DeviceAssociationService",    Tuple.Create("Manual", 3, true)  },
                { "ShellHWDetection",            Tuple.Create("Auto",   2, true)  },
                { "BrokerInfrastructure",        Tuple.Create("Auto",   2, true)  },
                { "SystemEventsBroker",          Tuple.Create("Auto",   2, true)  },
                { "WudfPf",                      Tuple.Create("Manual", 3, false) },
                { "WUDFRd",                      Tuple.Create("Manual", 3, false) },
                { "WudfSvc",                     Tuple.Create("Manual", 3, true)  },
                { "WinUSB",                      Tuple.Create("Manual", 3, false) },
                { "USBSTOR",                     Tuple.Create("Manual", 3, false) },
                { "UsbDk",                       Tuple.Create("Auto",   2, true)  },
                { "libusb0",                     Tuple.Create("Manual", 3, false) },
                { "Apple Mobile Device Service", Tuple.Create("Auto",   2, true)  },
                { "Bonjour Service",             Tuple.Create("Auto",   2, true)  }
            };

            int idx = 0;
            foreach (KeyValuePair<string, Tuple<string, int, bool>> kv in usbSvcs)
            {
                idx++;
                string name = kv.Key;
                string mode = kv.Value.Item1;
                int regStart = kv.Value.Item2;
                bool shouldStart = kv.Value.Item3;
                try
                {
                    string regPath = @"HKLM:\SYSTEM\CurrentControlSet\Services\" + name;
                    if (!NativeHelpers.RegKeyExists(regPath)) continue;

                    object curStartObj = NativeHelpers.GetRegValue(regPath, "Start");
                    int curStart = (curStartObj != null) ? Convert.ToInt32(curStartObj) : -1;
                    if (curStart == 4) // 4 = Disabled!
                    {
                        bool okSc = await SetServiceStartupAsync(name, mode);
                        if (!okSc)
                        {
                            try { NativeHelpers.SetRegDword(regPath, "Start", regStart); okSc = true; } catch { }
                        }
                        if (okSc)
                        {
                            fixedCount++;
                            logger.Ok(string.Format("  Re-enabled disabled USB/PnP service '{0}' -> {1}.", name, mode));
                        }
                    }

                    if (shouldStart)
                    {
                        try
                        {
                            using (ServiceController sc = new ServiceController(name))
                            {
                                if (sc.Status != ServiceControllerStatus.Running && sc.StartType != ServiceStartMode.Disabled)
                                {
                                    if (await StartServiceSafeAsync(name))
                                    {
                                        fixedCount++;
                                        logger.Ok("  Started USB/PnP service: " + name);
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                }
                catch { }
                logger.SetSubProgress(0.45 * ((double)idx / usbSvcs.Count));
            }

            // 2) Restore automatic driver binding & remove DeviceInstall blocking policies (common on modded/debloated ISOs)
            try
            {
                object curSearch = NativeHelpers.GetRegValue(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\DriverSearching", "SearchOrderConfig");
                if (curSearch == null || Convert.ToInt32(curSearch) == 0)
                {
                    NativeHelpers.SetRegDword(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\DriverSearching", "SearchOrderConfig", 1);
                    fixedCount++;
                    logger.Ok("  Restored DriverSearching SearchOrderConfig = 1 (enables automatic INF binding on USB mode change).");
                }

                string[] restrictVals = new string[] { "DenyUnspecified", "DenyRemovableDevices", "DenyDeviceIDs", "DenyDeviceClasses", "DenyDeviceIDsRetroactive" };
                string restrictKey = @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeviceInstall\Restrictions";
                foreach (string rv in restrictVals)
                {
                    if (NativeHelpers.GetRegValue(restrictKey, rv) != null)
                    {
                        NativeHelpers.RemoveRegValue(restrictKey, rv);
                        fixedCount++;
                        logger.Ok("  Cleared DeviceInstall restriction policy: " + rv);
                    }
                }
                NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeviceInstall\Settings", "DisableDeviceInstall");
                NativeHelpers.SetRegDword(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Device Metadata", "PreventDeviceMetadataFromNetwork", 0);
            }
            catch (Exception ex) { logger.Warn("Driver binding policy note: " + ex.Message); }
            logger.SetSubProgress(0.65);

            // 3) Disable USB Selective Suspend & USB Hub Power Saving (prevents Preloader -> BROM -> DA & iPhone DFU/Checkm8 drops!)
            try
            {
                await NativeHelpers.RunProcessAsync("powercfg.exe", "/setacvalueindex SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0", 15, null, null, true);
                await NativeHelpers.RunProcessAsync("powercfg.exe", "/setdcvalueindex SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0", 15, null, null, true);
                await NativeHelpers.RunProcessAsync("powercfg.exe", "/setactive SCHEME_CURRENT", 15, null, null, true);
                NativeHelpers.SetRegDword(@"HKLM:\SYSTEM\CurrentControlSet\Services\USB", "DisableSelectiveSuspend", 1);
                logger.Ok("  Disabled Windows USB Selective Suspend (AC & DC) for rock-solid cable mode transitions.");
                fixedCount++;
            }
            catch (Exception ex) { logger.Warn("USB Selective Suspend note: " + ex.Message); }

            // Disable EnhancedPowerManagementEnabled / AllowIdleIrpInD3 on USB Root Hubs & Mobile USB entries (native Registry, zero PowerShell!)
            // 3) Disable USB selective suspend / EnhancedPowerManagement via instant native Registry API (zero PowerShell!)
            int usbPwrCnt = await Task.Run<int>(() =>
            {
                int cnt = 0;
                try
                {
                    RegistryView view = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default;
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (RegistryKey usbRoot = baseKey.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB", false))
                    {
                        if (usbRoot != null)
                        {
                            foreach (string devId in usbRoot.GetSubKeyNames())
                            {
                                using (RegistryKey devKey = usbRoot.OpenSubKey(devId, false))
                                {
                                    if (devKey == null) continue;
                                    foreach (string instId in devKey.GetSubKeyNames())
                                    {
                                        try
                                        {
                                            using (RegistryKey dp = devKey.OpenSubKey(instId + @"\Device Parameters", true))
                                            {
                                                if (dp == null) continue;
                                                foreach (string valName in new string[] { "EnhancedPowerManagementEnabled", "AllowIdleIrpInD3", "DeviceSelectiveSuspended" })
                                                {
                                                    object cur = dp.GetValue(valName);
                                                    if (cur != null && Convert.ToInt32(cur) != 0)
                                                    {
                                                        dp.SetValue(valName, 0, RegistryValueKind.DWord);
                                                        cnt++;
                                                    }
                                                }
                                            }
                                        }
                                        catch { }
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
                return cnt;
            });
            if (usbPwrCnt > 0)
            {
                fixedCount += usbPwrCnt;
                logger.Ok("  Disabled USB sleep / D3 idle power saving on " + usbPwrCnt + " USB device parameter(s).");
            }
            logger.SetSubProgress(0.88);

            // 4) Trigger immediate live PnP hardware rescan
            try
            {
                string pnp = Path.Combine(Environment.SystemDirectory, "pnputil.exe");
                await NativeHelpers.RunProcessAsync(pnp, "/scan-devices", 30, null, null, true);
                logger.Ok("  Triggered live Windows Plug-and-Play USB rescan (pnputil /scan-devices).");
            }
            catch { }

            logger.Ok(string.Format("Mobile USB Mode-Switch & Hot-Plug repair complete ({0} setting/service fix(es) applied).", fixedCount));
            logger.AddResult("Fix USB Mode-Switch & iPhone/MTK Services", "OK", fixedCount + " fix(es) applied");
            logger.SetSubProgress(1.0);
            return fixedCount;
        }

        // =========================================================================
        // 14b-2. FIX MTP (WINDOWS PORTABLE DEVICE / PHONE FILE TRANSFER REPAIR — v4.0 DEEP REBIND)
        // =========================================================================
        private static bool IsProtectedFlashingUsbId(string idText)
        {
            if (string.IsNullOrEmpty(idText)) return false;
            return idText.IndexOf("VID_0E8D&PID_0003", StringComparison.OrdinalIgnoreCase) >= 0 // MTK BROM
                || idText.IndexOf("VID_0E8D&PID_2000", StringComparison.OrdinalIgnoreCase) >= 0 // MTK Preloader
                || idText.IndexOf("VID_0E8D&PID_2001", StringComparison.OrdinalIgnoreCase) >= 0 // MTK DA
                || idText.IndexOf("VID_05C6&PID_9008", StringComparison.OrdinalIgnoreCase) >= 0 // Qualcomm EDL 9008
                || idText.IndexOf("VID_05C6&PID_900E", StringComparison.OrdinalIgnoreCase) >= 0 // Qualcomm Diag/Emergency
                || idText.IndexOf("VID_1782&PID_4D00", StringComparison.OrdinalIgnoreCase) >= 0 // SPD/Unisoc Download
                || idText.IndexOf("VID_12D1&PID_3609", StringComparison.OrdinalIgnoreCase) >= 0 // Huawei USB COM 1.0
                || idText.IndexOf("VID_2207&PID_350A", StringComparison.OrdinalIgnoreCase) >= 0 // Rockchip Maskrom
                || idText.IndexOf("VID_05AC&PID_1227", StringComparison.OrdinalIgnoreCase) >= 0 // Apple DFU
                || idText.IndexOf("VID_05AC&PID_1281", StringComparison.OrdinalIgnoreCase) >= 0;// Apple Recovery
        }

        private static bool MultiSzContainsMtpSignature(object raw)
        {
            string[] arr = raw as string[];
            if (arr == null && raw is string) arr = new string[] { (string)raw };
            if (arr == null) return false;
            foreach (string s in arr)
            {
                if (string.IsNullOrEmpty(s)) continue;
                if (s.IndexOf("MS_COMP_MTP", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    s.IndexOf("Class_06&SubClass_01&Prot_01", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    s.IndexOf("WPDBUSENUM", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        public static async Task<int> RepairMtpConnectionAsync(AppLogger logger)
        {
            if (logger != null)
                logger.SetStatus("Repairing MTP (Windows Portable Device) drivers, USB composite bindings & services ...");

            int fixes = 0;
            HashSet<string> rebindInstanceIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1) Clean WPD & USB Bus Class filters + clear RemovableStorageDevices policies + scan Enum\USB for hijacked MTP nodes
            await Task.Run(() =>
            {
                try
                {
                    bool hasWpdUpFltrSys = File.Exists(Path.Combine(Environment.SystemDirectory, @"drivers\WpdUpFltr.sys"));
                    const string wpdClassPath = @"SYSTEM\CurrentControlSet\Control\Class\{eec5ad98-8080-425f-922a-dabf3de3f69a}";
                    using (Microsoft.Win32.RegistryKey clsKey = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(wpdClassPath, true))
                    {
                        if (clsKey != null)
                        {
                            fixes += CleanMtpFilterMultiString(clsKey, "UpperFilters", hasWpdUpFltrSys ? "WpdUpFltr" : null, logger, "WPD Class");
                            fixes += CleanMtpFilterMultiString(clsKey, "LowerFilters", null, logger, "WPD Class");
                        }
                    }

                    // Also strip interfering bus-wide filter hooks on USB Controller / USB Device / Android USB classes
                    string[] usbClassGuids = new string[]
                    {
                        @"{36fc9e60-c465-11cf-8056-444553540000}",
                        @"{88bae032-5a81-49f0-bc3d-a4ff138216d6}",
                        @"{3f966bd9-fa04-4ec5-991c-d326973b5128}"
                    };
                    foreach (string cg in usbClassGuids)
                    {
                        try
                        {
                            using (Microsoft.Win32.RegistryKey uk = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + cg, true))
                            {
                                if (uk != null)
                                {
                                    fixes += CleanMtpFilterMultiString(uk, "UpperFilters", null, logger, "USB Class " + cg);
                                    fixes += CleanMtpFilterMultiString(uk, "LowerFilters", null, logger, "USB Class " + cg);
                                }
                            }
                        }
                        catch { }
                    }
                }
                catch (Exception ex)
                {
                    if (logger != null) logger.Warn("MTP Class registry check note: " + ex.Message);
                }

                // Clear Group Policy / debloater blocks on Portable Devices & driver auto-binding
                try
                {
                    NativeHelpers.SetRegDword(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\DriverSearching", "SearchOrderConfig", 1);
                    string remPol = @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\RemovableStorageDevices";
                    if (NativeHelpers.GetRegValue(remPol, "Deny_All") != null)
                    {
                        NativeHelpers.RemoveRegValue(remPol, "Deny_All");
                        fixes++;
                    }
                    string[] wpdPolGuids = new string[]
                    {
                        "{6AC27878-A6FA-4155-BA85-F98F491D4F33}",
                        "{F33FDC04-D1AC-4E8E-9A30-19BBD4B108AE}"
                    };
                    foreach (string pg in wpdPolGuids)
                    {
                        string pk = remPol + @"\" + pg;
                        foreach (string vn in new string[] { "Deny_Read", "Deny_Write", "Deny_Execute" })
                        {
                            if (NativeHelpers.GetRegValue(pk, vn) != null)
                            {
                                NativeHelpers.RemoveRegValue(pk, vn);
                                fixes++;
                            }
                        }
                    }
                }
                catch { }

                // 2) Deep Enum\USB scan: detect true MTP interfaces via CompatibleIDs/HardwareID (MS_COMP_MTP / Class_06&SubClass_01&Prot_01)
                //    even when hijacked by WinUSB / UsbDk / third-party drivers, plus check their USB Composite parent!
                HashSet<string> mtpRootVidPids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    const string usbRootPath = @"SYSTEM\CurrentControlSet\Enum\USB";
                    using (Microsoft.Win32.RegistryKey usbRoot = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(usbRootPath, false))
                    {
                        if (usbRoot != null)
                        {
                            string[] vidNames = usbRoot.GetSubKeyNames();
                            foreach (string vidName in vidNames)
                            {
                                if (IsProtectedFlashingUsbId(vidName)) continue;

                                try
                                {
                                    using (Microsoft.Win32.RegistryKey vidKey = usbRoot.OpenSubKey(vidName, false))
                                    {
                                        if (vidKey == null) continue;
                                        foreach (string instName in vidKey.GetSubKeyNames())
                                        {
                                            try
                                            {
                                                using (Microsoft.Win32.RegistryKey instKey = vidKey.OpenSubKey(instName, true))
                                                {
                                                    if (instKey == null) continue;
                                                    string classGuid = Convert.ToString(instKey.GetValue("ClassGUID", "") ?? "");
                                                    string service = Convert.ToString(instKey.GetValue("Service", "") ?? "");
                                                    string desc = Convert.ToString(instKey.GetValue("DeviceDesc", "") ?? "");
                                                    string friendly = Convert.ToString(instKey.GetValue("FriendlyName", "") ?? "");
                                                    bool hasMtpCompat = MultiSzContainsMtpSignature(instKey.GetValue("CompatibleIDs", null))
                                                                     || MultiSzContainsMtpSignature(instKey.GetValue("HardwareID", null));

                                                    bool isMtpDev = hasMtpCompat ||
                                                        string.Equals(classGuid, "{eec5ad98-8080-425f-922a-dabf3de3f69a}", StringComparison.OrdinalIgnoreCase) ||
                                                        string.Equals(service, "WUDFRd", StringComparison.OrdinalIgnoreCase) ||
                                                        string.Equals(service, "WUDFWpdMtp", StringComparison.OrdinalIgnoreCase) ||
                                                        desc.IndexOf("MTP", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                        friendly.IndexOf("MTP", StringComparison.OrdinalIgnoreCase) >= 0;

                                                    if (!isMtpDev) continue;

                                                    // Track composite parent VID&PID (e.g. VID_04E8&PID_6860&MI_00 -> VID_04E8&PID_6860)
                                                    int miIdx = vidName.IndexOf("&MI_", StringComparison.OrdinalIgnoreCase);
                                                    if (miIdx > 0)
                                                        mtpRootVidPids.Add(vidName.Substring(0, miIdx));

                                                    fixes += CleanMtpFilterMultiString(instKey, "UpperFilters", null, logger, vidName + "\\" + instName);
                                                    fixes += CleanMtpFilterMultiString(instKey, "LowerFilters", null, logger, vidName + "\\" + instName);

                                                    // If an MTP node is hijacked by a non-MTP driver service (e.g. WinUSB / filter / custom flashing service) or has empty service -> force PnP rebind!
                                                    bool healthyWpdService =
                                                        string.Equals(service, "WUDFRd", StringComparison.OrdinalIgnoreCase) ||
                                                        string.Equals(service, "WUDFWpdMtp", StringComparison.OrdinalIgnoreCase) ||
                                                        (!hasMtpCompat && string.Equals(service, "usbccgp", StringComparison.OrdinalIgnoreCase));

                                                    if (!healthyWpdService || !string.Equals(classGuid, "{eec5ad98-8080-425f-922a-dabf3de3f69a}", StringComparison.OrdinalIgnoreCase))
                                                    {
                                                        rebindInstanceIds.Add(@"USB\" + vidName + @"\" + instName);
                                                    }
                                                }
                                            }
                                            catch { }
                                        }
                                    }
                                }
                                catch { }
                            }

                            // Second pass: clean filters & check Service=="usbccgp" on Composite Parents of detected MTP MI_xx interfaces
                            foreach (string parentVidPid in mtpRootVidPids)
                            {
                                if (IsProtectedFlashingUsbId(parentVidPid)) continue;
                                try
                                {
                                    using (Microsoft.Win32.RegistryKey pVidKey = usbRoot.OpenSubKey(parentVidPid, false))
                                    {
                                        if (pVidKey == null) continue;
                                        foreach (string pInst in pVidKey.GetSubKeyNames())
                                        {
                                            try
                                            {
                                                using (Microsoft.Win32.RegistryKey pKey = pVidKey.OpenSubKey(pInst, true))
                                                {
                                                    if (pKey == null) continue;
                                                    fixes += CleanMtpFilterMultiString(pKey, "UpperFilters", null, logger, parentVidPid + "\\" + pInst);
                                                    fixes += CleanMtpFilterMultiString(pKey, "LowerFilters", null, logger, parentVidPid + "\\" + pInst);
                                                    string pSvc = Convert.ToString(pKey.GetValue("Service", "") ?? "");
                                                    if (!string.Equals(pSvc, "usbccgp", StringComparison.OrdinalIgnoreCase))
                                                    {
                                                        rebindInstanceIds.Add(@"USB\" + parentVidPid + @"\" + pInst);
                                                    }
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
                catch (Exception ex)
                {
                    if (logger != null) logger.Warn("MTP per-device registry scan note: " + ex.Message);
                }
            });
            if (logger != null) logger.SetSubProgress(0.30);

            // 3) Ensure kernel & user-mode MTP / UMDF / Composite USB drivers & services are NOT disabled
            string[] kernelDrvSvcs = new string[] { "WUDFRd", "WudfPf", "WpdUpFltr", "usbccgp", "WinUSB" };
            foreach (string kd in kernelDrvSvcs)
            {
                try
                {
                    string kp = @"HKLM:\SYSTEM\CurrentControlSet\Services\" + kd;
                    if (!NativeHelpers.RegKeyExists(kp)) continue;
                    object stObj = NativeHelpers.GetRegValue(kp, "Start");
                    if (stObj != null && Convert.ToInt32(stObj) == 4)
                    {
                        NativeHelpers.SetRegDword(kp, "Start", 3);
                        fixes++;
                        if (logger != null) logger.Ok("  Re-enabled kernel MTP/USB driver service: " + kd);
                    }
                }
                catch { }
            }

            string[] mtpSvcs = new string[] { "WudfSvc", "WpdBusEnum", "ShellHWDetection", "DsmSvc", "PlugPlay", "DeviceInstall", "DeviceAssociationService" };
            foreach (string svcName in mtpSvcs)
            {
                try
                {
                    if (!NativeHelpers.RegKeyExists(@"HKLM:\SYSTEM\CurrentControlSet\Services\" + svcName)) continue;
                    ServiceControllerStatus st; ServiceStartMode sm;
                    if (TryGetServiceState(svcName, out st, out sm))
                    {
                        if (sm == ServiceStartMode.Disabled)
                        {
                            string mode = (svcName == "PlugPlay" || svcName == "ShellHWDetection") ? "Auto" : "Manual";
                            if (await SetServiceStartupAsync(svcName, mode))
                            {
                                fixes++;
                                if (logger != null) logger.Ok("  Enabled MTP service '" + svcName + "' -> " + mode);
                            }
                        }
                        if (st != ServiceControllerStatus.Running)
                        {
                            if (await StartServiceSafeAsync(svcName))
                            {
                                fixes++;
                                if (logger != null) logger.Ok("  Started MTP service: " + svcName);
                            }
                        }
                    }
                }
                catch { }
            }
            if (logger != null) logger.SetSubProgress(0.50);

            // 4) Re-register official stock Windows WPD/MTP & USB Composite INFs first so DriverStore ranks them cleanly
            string pnp = Path.Combine(Environment.SystemDirectory, "pnputil.exe");
            string winInfDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF");
            foreach (string infName in new string[] { "wpdmtp.inf", "wpdcomp.inf", "wpdfs.inf", "usb.inf" })
            {
                string infPath = Path.Combine(winInfDir, infName);
                if (File.Exists(infPath))
                {
                    ProcResult infRes = await NativeHelpers.RunProcessAsync(pnp, string.Format("/add-driver \"{0}\" /install", infPath), 45, null, null, true);
                    if ((infRes.ExitCode == 0 || infRes.ExitCode == 259 || infRes.ExitCode == 3010) && infName == "wpdmtp.inf")
                    {
                        fixes++;
                        if (logger != null) logger.Ok("  Re-registered stock Windows MTP driver (wpdmtp.inf & wpdcomp.inf).");
                    }
                }
            }
            if (logger != null) logger.SetSubProgress(0.70);

            // 5) Query broken / hijacked MTP USB device bindings (read-only PowerShell), then reset them cleanly via pnputil from C#
            string psDeepRebind = @"
try {
    $pnpDevs = @(Get-PnpDevice -ErrorAction SilentlyContinue | Where-Object {
        $_.InstanceId -like 'USB\*' -and $_.InstanceId -notmatch 'VID_0E8D&PID_(0003|2000|2001)|VID_05C6&PID_(9008|900E)|VID_1782&PID_4D00|VID_12D1&PID_3609|VID_05AC&PID_(1227|1281)'
    })
    foreach ($d in $pnpDevs) {
        $compat = @((Get-PnpDeviceProperty -InstanceId $d.InstanceId -KeyName 'DEVPKEY_Device_CompatibleIds' -ErrorAction SilentlyContinue).Data) -join ' '
        $hwid   = @((Get-PnpDeviceProperty -InstanceId $d.InstanceId -KeyName 'DEVPKEY_Device_HardwareIds' -ErrorAction SilentlyContinue).Data) -join ' '
        $isMtp  = ($d.Class -eq 'WPD') -or ($d.FriendlyName -match '\bMTP\b') -or ($compat -match 'MS_COMP_MTP|Class_06&SubClass_01&Prot_01') -or ($hwid -match 'MS_COMP_MTP')
        if (-not $isMtp) { continue }

        $infProp = [string]((Get-PnpDeviceProperty -InstanceId $d.InstanceId -KeyName 'DEVPKEY_Device_DriverInfPath' -ErrorAction SilentlyContinue).Data)
        $provProp = [string]((Get-PnpDeviceProperty -InstanceId $d.InstanceId -KeyName 'DEVPKEY_Device_DriverProvider' -ErrorAction SilentlyContinue).Data)
        $hasError = ($d.Status -ne 'OK') -and ($d.Present -eq $true)
        $hijackedInf = ($infProp -like 'oem*.inf') -and ($provProp -notmatch 'Microsoft|Apple')

        if ($hasError -or $hijackedInf -or $d.Class -ne 'WPD') {
            Write-Output ('MTP_RESET:' + $d.InstanceId)
        }
    }
} catch {}
";
            try
            {
                ProcResult psr = await NativeHelpers.RunPowerShellAsync(psDeepRebind, 60, null, null);
                foreach (string line in (psr.StdOut ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (line.StartsWith("MTP_RESET:", StringComparison.Ordinal))
                    {
                        string id = line.Substring("MTP_RESET:".Length).Trim();
                        if (!string.IsNullOrEmpty(id)) rebindInstanceIds.Add(id);
                    }
                }
            }
            catch { }

            int nNodes = 0;
            foreach (string instId in rebindInstanceIds)
            {
                try
                {
                    ProcResult rm = await NativeHelpers.RunProcessAsync(pnp, string.Format("/remove-device \"{0}\"", instId), 20, null, null, true);
                    if (rm.ExitCode == 0) { fixes++; nNodes++; }
                }
                catch { }
            }
            if (nNodes > 0 && logger != null)
                logger.Ok("  Reset " + nNodes + " stuck MTP USB device node(s) for clean re-detection.");

            // 6) Final live Plug-and-Play hardware scan + re-install wpdmtp.inf onto newly enumerated phone nodes
            await NativeHelpers.RunProcessAsync(pnp, "/scan-devices", 30, null, null, true);
            string wpdMtpFinal = Path.Combine(winInfDir, "wpdmtp.inf");
            if (File.Exists(wpdMtpFinal))
                await NativeHelpers.RunProcessAsync(pnp, string.Format("/add-driver \"{0}\" /install", wpdMtpFinal), 45, null, null, true);

            if (logger != null)
            {
                logger.Ok(string.Format("Fix MTP complete ({0} repair(s) applied). Unplug & replug the phone cable (select File Transfer / MTP on phone screen if prompted).", fixes));
                logger.AddResult("Fix MTP", "OK", fixes + " fix(es) applied");
                logger.SetSubProgress(1.0);
            }
            return fixes;
        }

        private static int CleanMtpFilterMultiString(
            Microsoft.Win32.RegistryKey key,
            string valueName,
            string ensureEntry,
            AppLogger logger,
            string contextName)
        {
            if (key == null) return 0;
            try
            {
                object raw = key.GetValue(valueName, null);
                string[] existing = raw as string[];
                if (existing == null && raw is string)
                    existing = new string[] { (string)raw };

                List<string> cleaned = new List<string>();
                bool changed = false;

                if (existing != null)
                {
                    foreach (string s in existing)
                    {
                        string trimmed = (s ?? "").Trim();
                        if (string.IsNullOrEmpty(trimmed)) { changed = true; continue; }
                        if (trimmed.StartsWith("libusb", StringComparison.OrdinalIgnoreCase) ||
                            trimmed.StartsWith("UsbDk", StringComparison.OrdinalIgnoreCase))
                        {
                            changed = true;
                            continue;
                        }
                        bool dup = false;
                        foreach (string c in cleaned)
                        {
                            if (string.Equals(c, trimmed, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                        }
                        if (!dup) cleaned.Add(trimmed);
                    }
                }

                if (!string.IsNullOrEmpty(ensureEntry))
                {
                    bool hasEnsure = false;
                    foreach (string c in cleaned)
                    {
                        if (string.Equals(c, ensureEntry, StringComparison.OrdinalIgnoreCase)) { hasEnsure = true; break; }
                    }
                    if (!hasEnsure)
                    {
                        cleaned.Add(ensureEntry);
                        changed = true;
                    }
                }

                if (!changed) return 0;

                if (cleaned.Count == 0)
                    key.DeleteValue(valueName, false);
                else
                    key.SetValue(valueName, cleaned.ToArray(), Microsoft.Win32.RegistryValueKind.MultiString);

                if (logger != null)
                    logger.Ok(string.Format("  Cleaned interfering filter entry in {0} ({1}).", contextName, valueName));
                return 1;
            }
            catch { return 0; }
        }

        public static async Task<bool> RegisterOneTimeMobileResumeTaskAsync(string exePath, AppLogger logger)
        {
            try
            {
                string targetExe = exePath;
                if (string.IsNullOrWhiteSpace(targetExe) || !File.Exists(targetExe))
                    targetExe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrWhiteSpace(targetExe) || !File.Exists(targetExe)) return false;

                // Elevated one-time task on logon (self-deleted immediately when iBogy launches with --resume-mobile-drivers)
                string tr = string.Format("\\\"{0}\\\" --resume-mobile-drivers", targetExe);
                string args = string.Format("/create /tn \"{0}\" /tr \"{1}\" /sc ONLOGON /rl HIGHEST /f", MobileResumeTaskName, tr);
                ProcResult r = await NativeHelpers.RunProcessAsync("schtasks.exe", args, 15, null, null, true);
                if (r.ExitCode == 0)
                {
                    if (logger != null) logger.Ok("Registered one-time post-reboot resume task (" + MobileResumeTaskName + "). iBogy will reopen automatically once after restart.");
                    return true;
                }
                if (logger != null) logger.Warn("Could not register post-reboot resume task (exit " + r.ExitCode + "): " + r.CombinedOutput);
            }
            catch (Exception ex)
            {
                if (logger != null) logger.Warn("Resume task registration warning: " + ex.Message);
            }
            return false;
        }

        public static async Task ClearOneTimeMobileResumeTaskAsync(AppLogger logger)
        {
            try
            {
                ProcResult r = await NativeHelpers.RunProcessAsync("schtasks.exe", string.Format("/delete /tn \"{0}\" /f", MobileResumeTaskName), 15, null, null, true);
                if (r.ExitCode == 0 && logger != null)
                    logger.Info("Cleared one-time post-reboot resume task (" + MobileResumeTaskName + ") so normal future reboots stay clean.");
            }
            catch { }
        }

        public class MobileToolsExcludeResult
        {
            public List<string> AddedPaths = new List<string>();
            public List<string> AlreadyExcludedPaths = new List<string>();
            public List<string> FailedPaths = new List<string>();
            public int ScannedCandidates = 0;
        }

        public static async Task<MobileToolsExcludeResult> ExcludeKnownMobileToolsAsync(AppLogger logger)
        {
            MobileToolsExcludeResult res = new MobileToolsExcludeResult();
            logger.SetStatus("Scanning local drives for installed Mobile Software Tools ...");

            // Known mobile technician tool folder patterns (including all tools from shop setup + major flashing suites)
            string mobileToolPattern =
                @"^(" +
                @"dft[\s._-]*pro|" +
                @"eft[\s._-]*(pro|dongle|su)?|" +
                @"frp[\s._-]*file|" +
                @"idisk[\s._-]*cleaner|" +
                @"a\.?\s*ntool|" +
                @"samfw([\s._-]*tool)?|" +
                @"unlock[\s._-]*tool|" +
                @"samsung[\s._-]*tool|" +
                @"tsm[\s._-]*tool|" +
                @"(ihello[\s._-]*)?hfz|" +
                @"chimera([\s._-]*tool)?|" +
                @"hydra[\s._-]*(tool|dongle)?|" +
                @"umt|ultimate[\s._-]*multi[\s._-]*tool|" +
                @"miracle[\s._-]*(box|thunder|power|digital)|" +
                @"octo(plus|pus)([\s._-]*(box|suite|tool))?|" +
                @"z3x([\s._-]*(box|shell|tool))?|" +
                @"nck[\s._-]*(box|dongle|pro)|" +
                @"cm2|infinity[\s._-]*box|" +
                @"pandora[\s._-]*(box|tool)?|" +
                @"cheetah[\s._-]*tool|" +
                @"griffin[\s._-]*unlocker|" +
                @"tfm[\s._-]*tool|" +
                @"android[\s._-]*utility|" +
                @"borneo([\s._-]*schematics?)?|" +
                @"phoneboard|" +
                @"sp[\s._-]*flash[\s._-]*tool|" +
                @"miflash([\s._-]*(pro|tool))?|" +
                @"odin3?|" +
                @"qfil|" +
                @"gsm[\s._-]*(aladdin|shield|prime|tool)|" +
                @"sigma[\s._-]*(key|plus)|" +
                @"mrt[\s._-]*(key|dongle)|" +
                @"halabtech([\s._-]*tool)?|" +
                @"tr[\s._-]*tools|" +
                @"amt[\s._-]*tool|android[\s._-]*multi[\s._-]*tool|" +
                @"kg[\s._-]*killer" +
                @")(\b|[\s._-]|v?\d|$)";

            Regex toolRx = new Regex(mobileToolPattern, RegexOptions.IgnoreCase);

            // Common container directories where technicians keep mobile flashing tools
            string[] containerNames = new string[]
            {
                "Program Files", "Program Files (x86)", "Software", "Softwares", "Soft",
                "Programs", "Programes", "Tools", "Mobile", "Mobile Tools", "Mobile Software",
                "GSM", "Box", "Dongle", "Flashing", "Phone Tools", "Service"
            };

            HashSet<string> foundSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> foundList = new List<string>();

            Func<string, bool> hasBinary = folder =>
            {
                try
                {
                    foreach (string f in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
                    {
                        string ext = Path.GetExtension(f);
                        if (string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, ".dll", StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                }
                catch { }
                return false;
            };

            await Task.Run(() =>
            {
                try
                {
                    foreach (DriveInfo drv in DriveInfo.GetDrives())
                    {
                        if (drv.DriveType != DriveType.Fixed || !drv.IsReady) continue;
                        string root = drv.RootDirectory.FullName;

                        // Depth 1: X:\<Folder>
                        string[] topDirs = null;
                        try { topDirs = Directory.GetDirectories(root); } catch { }
                        if (topDirs == null) continue;

                        foreach (string dir in topDirs)
                        {
                            string name = Path.GetFileName(dir);
                            if (string.IsNullOrWhiteSpace(name)) continue;
                            res.ScannedCandidates++;

                            if (toolRx.IsMatch(name) && !IsDangerousDefenderExclusion("Path", dir) && hasBinary(dir))
                            {
                                if (foundSet.Add(dir)) foundList.Add(dir);
                            }

                            // Depth 2 inside common software containers (e.g. D:\Software\EFT Pro, C:\Program Files\ANTOOL)
                            bool isContainer = false;
                            foreach (string cn in containerNames)
                            {
                                if (string.Equals(name, cn, StringComparison.OrdinalIgnoreCase))
                                { isContainer = true; break; }
                            }
                            if (isContainer)
                            {
                                string[] subDirs = null;
                                try { subDirs = Directory.GetDirectories(dir); } catch { }
                                if (subDirs != null)
                                {
                                    foreach (string sub in subDirs)
                                    {
                                        string sn = Path.GetFileName(sub);
                                        if (string.IsNullOrWhiteSpace(sn)) continue;
                                        res.ScannedCandidates++;
                                        if (toolRx.IsMatch(sn) && !IsDangerousDefenderExclusion("Path", sub) && hasBinary(sub))
                                        {
                                            if (foundSet.Add(sub)) foundList.Add(sub);
                                        }
                                    }
                                }
                            }
                        }
                    }

                    // Also check current user's Desktop & Downloads 1-level folders for portable tools (e.g. EFT Pro extracted on Desktop)
                    string[] userContainers = new string[]
                    {
                        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
                    };
                    foreach (string uc in userContainers)
                    {
                        if (string.IsNullOrWhiteSpace(uc) || !Directory.Exists(uc)) continue;
                        string[] subs = null;
                        try { subs = Directory.GetDirectories(uc); } catch { }
                        if (subs == null) continue;
                        foreach (string sub in subs)
                        {
                            string sn = Path.GetFileName(sub);
                            if (string.IsNullOrWhiteSpace(sn)) continue;
                            res.ScannedCandidates++;
                            if (toolRx.IsMatch(sn) && !IsDangerousDefenderExclusion("Path", sub) && hasBinary(sub))
                            {
                                if (foundSet.Add(sub)) foundList.Add(sub);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (logger != null) logger.Warn("Mobile tools scan note: " + ex.Message);
                }
            });

            if (foundList.Count == 0)
            {
                if (logger != null)
                {
                    logger.Info("No known mobile software tool folders found on standard paths. Use 'Add Custom Tool Folder' for portable tools in custom locations.");
                    logger.AddResult("Auto-Exclude Mobile Tools", "SKIP", "None found in standard paths");
                }
                return res;
            }

            List<DefenderExclusionRecord> currentLive = await GetCurrentDefenderExclusionsAsync();
            for (int i = 0; i < foundList.Count; i++)
            {
                string path = foundList[i];
                if (logger != null)
                {
                    logger.SetStatus(string.Format("Excluding mobile tool [{0}/{1}]: {2} ...", i + 1, foundList.Count, Path.GetFileName(path)));
                    logger.SetSubProgress((double)(i + 1) / foundList.Count);
                }

                bool already = currentLive.Exists(x =>
                    string.Equals(x.Type, "Path", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(x.Value.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));

                if (already)
                {
                    res.AlreadyExcludedPaths.Add(path);
                    if (logger != null) logger.Info("  Already excluded: " + path);
                    continue;
                }

                bool ok = await RestoreDefenderExclusionAsync(new DefenderExclusionRecord
                {
                    Type = "Path",
                    Value = path,
                    Status = "Active",
                    IsDangerous = false
                }, logger);

                if (ok) res.AddedPaths.Add(path);
                else res.FailedPaths.Add(path);
            }

            if (logger != null)
            {
                string summary = string.Format("{0} added, {1} already excluded, {2} failed", res.AddedPaths.Count, res.AlreadyExcludedPaths.Count, res.FailedPaths.Count);
                logger.Ok("Mobile Software Tools exclusion scan finished: " + summary);
                logger.AddResult("Auto-Exclude Mobile Tools", res.FailedPaths.Count > 0 && res.AddedPaths.Count == 0 ? "WARN" : "OK", summary);
            }
            return res;
        }

        public static async Task<Tuple<bool, string>> AddCustomSafeFolderExclusionAsync(string folderPath, AppLogger logger)
        {
            if (string.IsNullOrWhiteSpace(folderPath))
                return Tuple.Create(false, "EMPTY");

            string clean = folderPath.Trim().TrimEnd('\\');
            if (Regex.IsMatch(clean, @"^[a-zA-Z]:$")) clean += "\\";

            if (IsDangerousDefenderExclusion("Path", clean))
            {
                if (logger != null) logger.Warn("Blocked unsafe exclusion path (whole drive / Windows / system folder): " + clean);
                return Tuple.Create(false, "UNSAFE");
            }

            bool ok = await RestoreDefenderExclusionAsync(new DefenderExclusionRecord
            {
                Type = "Path",
                Value = clean,
                Status = "Active",
                IsDangerous = false
            }, logger);

            return Tuple.Create(ok, ok ? "OK" : "ERROR");
        }

        /// <summary>
        /// Ensures Windows Test Mode (TESTSIGNING) is OFF without disturbing clean mobile driver integrity settings.
        /// Called automatically during Windows Services Repair and Windows System File Repair!
        /// </summary>
        public static async Task<bool> EnsureTestModeOffAsync(AppLogger logger)
        {
            try
            {
                DriverSigStatus st = await CheckDriverSignatureStatusAsync();
                if (st.SecureBootOn && !st.TestSigningOn)
                {
                    if (logger != null) logger.Ok("Windows Test Mode verified OFF (Secure Boot active).");
                    return true;
                }

                string bcd = NativeHelpers.ResolveSystemTool("bcdedit.exe");
                ProcResult r = await NativeHelpers.RunProcessAsync(bcd, "/set TESTSIGNING OFF", 15, null, null, true);
                if (r.ExitCode == 0)
                {
                    if (logger != null)
                    {
                        if (st.TestSigningOn)
                        {
                            logger.Ok("Disabled Windows Test Mode (bcdedit /set TESTSIGNING OFF — takes effect on next restart).");
                            logger.AddResult("Disable Windows Test Mode", "OK", "TESTSIGNING OFF (restart applies)");
                        }
                        else
                        {
                            logger.Ok("Windows Test Mode verified OFF (bcdedit /set TESTSIGNING OFF).");
                        }
                    }
                    return true;
                }

                if (st.TestSigningOn && logger != null)
                {
                    logger.Warn("Could not turn OFF Test Mode (exit " + r.ExitCode + "): " + r.CombinedOutput);
                    logger.AddResult("Disable Windows Test Mode", "WARN", "bcdedit exit " + r.ExitCode);
                }
                return !st.TestSigningOn;
            }
            catch (Exception ex)
            {
                if (logger != null) logger.Warn("Test Mode check note: " + ex.Message);
                return false;
            }
        }

        public static async Task<bool> DisableDriverSignatureEnforcementAsync(AppLogger logger)
        {
            logger.SetStatus("Configuring Driver Signature Enforcement (nointegritychecks=ON, loadoptions=DISABLE_INTEGRITY_CHECKS, TESTSIGNING=OFF) ...");
            string bcd = NativeHelpers.ResolveSystemTool("bcdedit.exe");

            // 1) Set complementary Windows Driver Signing policy keys (ignore unsigned warnings where applicable)
            try
            {
                NativeHelpers.SetRegDword(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows NT\Driver Signing", "BehaviorOnFailedVerify", 0);
                NativeHelpers.SetRegDword(@"HKCU:\Software\Policies\Microsoft\Windows NT\Driver Signing", "BehaviorOnFailedVerify", 0);
                NativeHelpers.SetRegDword(@"HKLM:\SOFTWARE\Microsoft\Driver Signing", "Policy", 0);
                logger.Ok("Windows Driver Signing policy set to allow unsigned mobile drivers.");
            }
            catch (Exception ex) { logger.Warn("Driver Signing policy registry note: " + ex.Message); }

            if (IsSecureBootEnabled())
            {
                // Still make sure Test Mode isn't left ON if somehow flagged
                try { await NativeHelpers.RunProcessAsync(bcd, "/set TESTSIGNING OFF", 15, null, null, true); } catch { }
                logger.Warn("UEFI Secure Boot is ON! Windows blocks permanent bcdedit /set nointegritychecks while Secure Boot is enabled.");
                logger.Info("Manual F7 Guide: Hold Shift + Restart -> Troubleshoot -> Advanced options -> Startup Settings -> Restart -> Press 7.");
                logger.AddResult("Disable Driver Signature", "WARN", "Secure Boot ON - use Advanced Startup F7");
                return false;
            }

            // 2) Apply the exact 3 bcdedit commands: disable driver signature cleanly while keeping Test Mode OFF!
            ProcResult r1 = await NativeHelpers.RunProcessAsync(bcd, "/set nointegritychecks ON", 15, null, null, true);
            ProcResult r2 = await NativeHelpers.RunProcessAsync(bcd, "/set loadoptions DISABLE_INTEGRITY_CHECKS", 15, null, null, true);
            ProcResult r3 = await NativeHelpers.RunProcessAsync(bcd, "/set TESTSIGNING OFF", 15, null, null, true);

            if (r1.ExitCode == 0 && r2.ExitCode == 0 && r3.ExitCode == 0)
            {
                logger.Ok("Applied exact 3 BCD commands: nointegritychecks ON + loadoptions DISABLE_INTEGRITY_CHECKS + TESTSIGNING OFF (Test Mode kept OFF; restart applies).");
                logger.AddResult("Disable Driver Signature", "OK", "nointegritychecks=ON, loadoptions=DISABLE_INTEGRITY_CHECKS, TESTSIGNING=OFF");
                return true;
            }

            logger.Warn(string.Format("bcdedit returned: nointegritychecks={0}, loadoptions={1}, TESTSIGNING={2}. {3} {4}",
                r1.ExitCode, r2.ExitCode, r3.ExitCode, r1.CombinedOutput, r2.CombinedOutput));
            logger.AddResult("Disable Driver Signature", "WARN", "bcdedit blocked (use Advanced Startup F7)");
            return false;
        }

        public static async Task<bool> TurnOffTestModeAsync(AppLogger logger)
        {
            logger.SetStatus("Turning OFF Test Mode & restoring default Windows Driver Signature Enforcement ...");
            string bcd = NativeHelpers.ResolveSystemTool("bcdedit.exe");

            ProcResult r1 = await NativeHelpers.RunProcessAsync(bcd, "/set TESTSIGNING OFF", 15, null, null, true);
            ProcResult r2 = await NativeHelpers.RunProcessAsync(bcd, "/set nointegritychecks OFF", 15, null, null, true);
            ProcResult r3 = await NativeHelpers.RunProcessAsync(bcd, "/deletevalue loadoptions", 15, null, null, true);

            // Also clean up Driver Signing policy overrides back to stock Windows defaults
            try
            {
                NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows NT\Driver Signing", "BehaviorOnFailedVerify");
                NativeHelpers.RemoveRegValue(@"HKCU:\Software\Policies\Microsoft\Windows NT\Driver Signing", "BehaviorOnFailedVerify");
                NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Microsoft\Driver Signing", "Policy");
            }
            catch { }

            if (r1.ExitCode == 0 && r2.ExitCode == 0)
            {
                logger.Ok("Test Mode turned OFF & default Driver Signature Enforcement restored (loadoptions cleaned=" + (r3.ExitCode == 0 ? "Yes" : "Already clean") + "; restart applies).");
                logger.AddResult("Restore Default Driver Protection", "OK", "TESTSIGNING=OFF, nointegritychecks=OFF, loadoptions cleared (restart applies)");
                return true;
            }
            logger.Warn(string.Format("Restore Default Driver Protection returned: TESTSIGNING={0}, nointegritychecks={1}, deletevalue loadoptions={2}. {3}",
                r1.ExitCode, r2.ExitCode, r3.ExitCode, r1.CombinedOutput));
            logger.AddResult("Restore Default Driver Protection", "WARN", "Check BIOS Secure Boot / Admin rights");
            return false;
        }

        public static int CountMobileDriverFiles(string driversDir)
        {
            if (string.IsNullOrWhiteSpace(driversDir) || !Directory.Exists(driversDir)) return 0;
            int cnt = 0;
            try
            {
                foreach (string f in Directory.EnumerateFiles(driversDir, "*.*", SearchOption.AllDirectories))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".inf" || ext == ".exe" || ext == ".msi" || ext == ".zip") cnt++;
                }
            }
            catch { }
            return cnt;
        }

        private static string DetectExeInstallerEngine(string filePath)
        {
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    int headLen = (int)Math.Min(fs.Length, 3 * 1024 * 1024);
                    byte[] headBuf = new byte[headLen];
                    fs.Read(headBuf, 0, headLen);

                    // Check Qualcomm custom MSI wrapper FIRST (its embedded MSI contains "InstallShield", so naive InstallShield detection sends invalid /s /v flags -> exit 1639!)
                    string headU16 = Encoding.Unicode.GetString(headBuf);
                    if (headU16.IndexOf("QualcommWindowsDriverInstaller.msi", StringComparison.OrdinalIgnoreCase) >= 0)
                        return "QualcommMSI";

                    string headTxt = Encoding.ASCII.GetString(headBuf);
                    if (headTxt.IndexOf("Inno Setup", StringComparison.OrdinalIgnoreCase) >= 0) return "Inno";
                    if (headTxt.IndexOf("Nullsoft", StringComparison.OrdinalIgnoreCase) >= 0) return "NSIS";
                    if (headTxt.IndexOf("InstallShield", StringComparison.OrdinalIgnoreCase) >= 0) return "InstallShield";
                    if (headTxt.IndexOf("WiX Toolset", StringComparison.OrdinalIgnoreCase) >= 0 || headTxt.IndexOf("WixBurn", StringComparison.OrdinalIgnoreCase) >= 0) return "WiX";

                    if (fs.Length > headLen)
                    {
                        int tailLen = (int)Math.Min(fs.Length, 512 * 1024);
                        fs.Seek(fs.Length - tailLen, SeekOrigin.Begin);
                        byte[] tailBuf = new byte[tailLen];
                        fs.Read(tailBuf, 0, tailLen);
                        string tailTxt = Encoding.ASCII.GetString(tailBuf);
                        if (tailTxt.IndexOf("Inno Setup", StringComparison.OrdinalIgnoreCase) >= 0) return "Inno";
                        if (tailTxt.IndexOf("Nullsoft", StringComparison.OrdinalIgnoreCase) >= 0) return "NSIS";
                        if (tailTxt.IndexOf("InstallShield", StringComparison.OrdinalIgnoreCase) >= 0) return "InstallShield";
                    }
                }
            }
            catch { }
            return "Unknown";
        }

        private static bool ShouldSkipInfForThisOs(string infPath, bool is64Bit)
        {
            string norm = infPath.Replace('/', '\\').ToLowerInvariant();
            string fn = Path.GetFileName(norm);
            if (is64Bit)
            {
                if (norm.Contains(@"\x86\") || norm.Contains(@"\i386\") || norm.Contains(@"\win32\")) return true;
            }
            else
            {
                if (norm.Contains(@"\x64\") || norm.Contains(@"\amd64\")) return true;
            }

            // Skip explicit legacy XP / 2K / Vista / Win7 INF filenames on Windows 10/11 (always fail unsigned on modern Windows)
            if (Regex.IsMatch(fn, @"_(2kxp|xp|xp64|vista|vista64|win7|win764|win2k)\.inf$", RegexOptions.IgnoreCase))
                return true;

            // Skip legacy XP / Vista / Win7 / Win8 / Win81 folders if a newer Win10 / Win11 sibling folder exists (e.g. Rockchip Driver Assistant)
            bool isOldOsFolder = norm.Contains(@"\xp\") || norm.Contains(@"\winxp\") || norm.Contains(@"\vista\") || norm.Contains(@"\win7\") || norm.Contains(@"\win2k\") || norm.Contains(@"\2000\");
            bool isWin8Folder = norm.Contains(@"\win8\") || norm.Contains(@"\win81\");
            if (isOldOsFolder || isWin8Folder)
            {
                try
                {
                    DirectoryInfo dir = Directory.GetParent(infPath);
                    DirectoryInfo parent = (dir != null) ? dir.Parent : null;
                    if (parent != null)
                    {
                        foreach (DirectoryInfo sib in parent.GetDirectories())
                        {
                            string sn = sib.Name.ToLowerInvariant();
                            if (isWin8Folder)
                            {
                                if (sn.Contains("win10") || sn.Contains("win11") || sn.Contains("w10"))
                                    return true;
                            }
                            else if (sn.Contains("win8") || sn.Contains("win10") || sn.Contains("win11") || sn.Contains("w10"))
                            {
                                return true;
                            }
                        }
                    }
                }
                catch { }
            }
            return false;
        }

        private static async Task<bool> InstallAppleITunesAndSupportFromExeAsync(string exePath, AppLogger logger)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return false;

            // Step 0: Remove conflicting Microsoft Store iTunes (AppleInc.iTunes) first — otherwise desktop iTunes fails with Error 1603 and Apple Mobile Device Service stays stopped!
            await RemoveMicrosoftStoreITunesAsync(logger);

            // Step 1: Launch Apple's official interactive setup wizard (visible window via UseShellExecute = true!)
            logger.SetStatus("Opening Apple iTunes Installer (complete Next -> Install -> Finish) ...");
            logger.Info("Launching official Apple iTunes interactive setup (" + Path.GetFileName(exePath) + ") ...");
            ProcResult ir = await NativeHelpers.RunInteractiveProcessAsync(exePath, "", 1800, logger, "Apple iTunes Setup (Interactive)");
            logger.Info("Apple iTunes interactive setup closed (exit " + ir.ExitCode + ").");

            // Step 2: Ensure Apple Mobile Device Service & Bonjour Service are Automatic & Running
            ServiceControllerStatus amdsSt; ServiceStartMode amdsSm;
            bool hasAmds = TryGetServiceState("Apple Mobile Device Service", out amdsSt, out amdsSm);

            // Fallback: if Apple Mobile Device Service is STILL missing after wizard, extract & install AppleMobileDeviceSupport64.msi cleanly
            if (!hasAmds)
            {
                string extDir = Path.Combine(Path.GetTempPath(), "iBogy_itunes_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    Directory.CreateDirectory(extDir);
                    logger.SetStatus("Installing Apple Mobile Device Support MSI ...");
                    bool extracted = await Task.Run<bool>(() =>
                    {
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo(exePath, "/extract");
                            psi.WorkingDirectory = extDir;
                            psi.UseShellExecute = false;
                            psi.CreateNoWindow = true;
                            using (Process p = Process.Start(psi))
                            {
                                if (p == null) return false;
                                if (!p.WaitForExit(180000)) { try { p.Kill(); } catch { } return false; }
                                return p.ExitCode == 0;
                            }
                        }
                        catch { return false; }
                    });
                    if (extracted)
                    {
                        string msiexec = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
                        foreach (string msi in Directory.GetFiles(extDir, "AppleMobileDeviceSupport*.msi", SearchOption.AllDirectories))
                        {
                            await NativeHelpers.RunProcessAsync(msiexec, string.Format("/i \"{0}\" /qb /norestart REBOOT=ReallySuppress", msi), 600, logger, Path.GetFileName(msi), false);
                        }
                    }
                }
                catch { }
                finally { try { Directory.Delete(extDir, true); } catch { } }
            }

            await SetServiceStartupAsync("Apple Mobile Device Service", "Auto");
            await NativeHelpers.RunProcessAsync("sc.exe", "start \"Apple Mobile Device Service\"", 20, null, null, true);
            bool startedAmds = await StartServiceSafeAsync("Apple Mobile Device Service");
            await SetServiceStartupAsync("Bonjour Service", "Auto");
            await StartServiceSafeAsync("Bonjour Service");
            return startedAmds || (ir.ExitCode == 0 || ir.ExitCode == 3010);
        }

        public static Task InstallMobileDriversFolderAsync(string driversDir, string onlinePackUrl, string onlineDriversFolderUrl, AppLogger logger)
        {
            return InstallMobileDriversFolderAsync(driversDir, onlinePackUrl, "", onlineDriversFolderUrl, logger);
        }

        public static async Task InstallMobileDriversFolderAsync(string driversDir, string onlinePackUrl, string onlineEftPackUrl, string onlineDriversFolderUrl, AppLogger logger)
        {
            DriverSigStatus sigSt = await CheckDriverSignatureStatusAsync();
            LogSamFwStyleDriverSigStatus(sigSt, logger);
            if (sigSt.IsCleanlyDisabledNow)
            {
                logger.Ok("Driver Signature Check (SamFw-style): ALREADY DISABLED cleanly (Test Mode OFF) — ready for unsigned mobile drivers!");
                logger.AddResult("Driver Signature Status", "OK", "Already Disabled (Test Mode OFF)");
            }
            else
            {
                if (sigSt.TestSigningOn)
                    logger.Info("Test Mode is currently ON — replacing with clean Driver Signature commands (TESTSIGNING OFF + loadoptions DISABLE_INTEGRITY_CHECKS)...");
                await DisableDriverSignatureEnforcementAsync(logger);
            }
            await RepairMobileUsbReEnumerationServicesAsync(logger);
            logger.SetSubProgress(0.10);

            // Delegate installation to the single consolidated 15-driver RepairMobileDriversAsync pipeline
            AppConfig drvCfg = new AppConfig
            {
                MobileDriversPackUrl = onlinePackUrl ?? "",
                MobileDriversEftPackUrl = onlineEftPackUrl ?? "",
                MobileDriversFolderUrl = onlineDriversFolderUrl ?? ""
            };
            List<MobileDriverHealthItem> health = await CheckAllMobileDriversHealthAsync();
            List<string> keysToRun = new List<string>();
            foreach (MobileDriverHealthItem item in health)
            {
                if (item.State != "OK" && item.IsPrimaryInFamily && item.Key != "win_usb_svcs")
                    keysToRun.Add(item.Key);
            }
            if (keysToRun.Count == 0)
            {
                foreach (MobileDriverHealthItem item in health)
                {
                    if (item.IsPrimaryInFamily && item.Key != "win_usb_svcs")
                        keysToRun.Add(item.Key);
                }
            }
            int done = await RepairMobileDriversAsync(keysToRun, driversDir, drvCfg, logger, false, true);
            logger.Ok(string.Format("Mobile Drivers setup finished ({0}/{1} families processed).", done, keysToRun.Count));
            logger.AddResult("Mobile Drivers Pack", done > 0 ? "OK" : "WARN", string.Format("{0}/{1} processed", done, keysToRun.Count));
            logger.SetSubProgress(1.0);
        }

        // =========================================================================
        // 14c. EFT-STYLE LIVE MOBILE DRIVERS HEALTH CHECKER & TARGETED AUTO-REPAIR
        // =========================================================================
        public class MobileDriverHealthItem
        {
            public string Key = "";
            public string Family = "";
            public bool IsPrimaryInFamily = true;
            public bool IsSigned = true;
            public string NameEn = "";
            public string NameAr = "";
            public string State = "MISSING"; // OK | WARN | MISSING
            public string DetailEn = "";
            public string DetailAr = "";
            public bool NeedsEftPack = false;
        }

        private class PnpDriverEntry
        {
            public string OriginalName = "";
            public string Provider = "";
            public string ClassName = "";
            public bool IsNonPhoneBus = false; // True for PCI / SCSI / Bluetooth / Wi-Fi / NVMe / Display / Printer drivers
        }

        private static bool IsNonPhoneInfOrClass(string origInf, string className, bool hasUsbBus, bool hasPciOrNonUsbBus)
        {
            string inf = (origInf ?? "").ToLowerInvariant();
            string cls = (className ?? "").ToLowerInvariant();

            // Explicitly reject Wi-Fi, Ethernet, Bluetooth, NVMe/Storage, Display, Audio, Printer, Monitor & generic USB Hub drivers
            if (Regex.IsMatch(cls, @"\b(net|bluetooth|scsiadapter|diskdrive|monitor|printer|media|hdc|display|audioendpoint|usb|usbhub)\b") && cls != "usbdevice")
            {
                // Note: some phone drivers register under "USB" class, so only exclude USB if INF is clearly a generic hub/controller
                if (cls != "usb") return true;
            }
            if (Regex.IsMatch(inf, @"(mtkwl|mtkbt|athw|qca|qcwlan|qcbt|netrtw|netwtw|rtwlan|secnvme|nvme|via_usb_hub|usbxhci|usbhub|btfilter|bth|wlan|wifi|monitor|print|audio|display)", RegexOptions.IgnoreCase))
                return true;
            if (!hasUsbBus && hasPciOrNonUsbBus)
                return true;
            return false;
        }

        private static async Task<List<PnpDriverEntry>> EnumerateThirdPartyDriversAsync()
        {
            List<PnpDriverEntry> list = new List<PnpDriverEntry>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1) Primary 100% language-independent Windows DriverDatabase Registry scan (works identically on Arabic, English, French, Turkish, Russian, etc. Windows in <70ms!)
            await Task.Run(() =>
            {
                try
                {
                    RegistryView view = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default;
                    using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (RegistryKey pkgs = root.OpenSubKey(@"SYSTEM\DriverDatabase\DriverPackages", false))
                    {
                        if (pkgs != null)
                        {
                            foreach (string pkgKey in pkgs.GetSubKeyNames())
                            {
                                try
                                {
                                    using (RegistryKey sk = pkgs.OpenSubKey(pkgKey, false))
                                    {
                                        if (sk == null) continue;
                                        string published = Convert.ToString(sk.GetValue("") ?? "");
                                        // Only 3rd-party OEM drivers (oem*.inf), matching pnputil /enum-drivers behavior
                                        if (!published.StartsWith("oem", StringComparison.OrdinalIgnoreCase)) continue;

                                        string orig = Convert.ToString(sk.GetValue("InfName") ?? "");
                                        if (string.IsNullOrWhiteSpace(orig))
                                        {
                                            int infIdx = pkgKey.IndexOf(".inf_", StringComparison.OrdinalIgnoreCase);
                                            orig = (infIdx > 0) ? pkgKey.Substring(0, infIdx + 4) : pkgKey;
                                        }
                                        string prov = Convert.ToString(sk.GetValue("Provider") ?? "");

                                        bool hasUsb = false, hasNonUsb = false;
                                        try
                                        {
                                            using (RegistryKey desc = sk.OpenSubKey("Descriptors", false))
                                            {
                                                if (desc != null)
                                                {
                                                    foreach (string bus in desc.GetSubKeyNames())
                                                    {
                                                        if (string.Equals(bus, "USB", StringComparison.OrdinalIgnoreCase)
                                                            || string.Equals(bus, "USBSTOR", StringComparison.OrdinalIgnoreCase)
                                                            || string.Equals(bus, "ROOT", StringComparison.OrdinalIgnoreCase))
                                                            hasUsb = true;
                                                        else if (string.Equals(bus, "PCI", StringComparison.OrdinalIgnoreCase)
                                                            || string.Equals(bus, "SCSI", StringComparison.OrdinalIgnoreCase)
                                                            || string.Equals(bus, "BTH", StringComparison.OrdinalIgnoreCase)
                                                            || string.Equals(bus, "BTHENUM", StringComparison.OrdinalIgnoreCase)
                                                            || string.Equals(bus, "HDAUDIO", StringComparison.OrdinalIgnoreCase)
                                                            || string.Equals(bus, "DISPLAY", StringComparison.OrdinalIgnoreCase)
                                                            || string.Equals(bus, "ACPI", StringComparison.OrdinalIgnoreCase))
                                                            hasNonUsb = true;
                                                    }
                                                }
                                            }
                                        }
                                        catch { }

                                        string dedup = orig + "|" + prov;
                                        if (seen.Add(dedup))
                                        {
                                            list.Add(new PnpDriverEntry
                                            {
                                                OriginalName = orig,
                                                Provider = prov,
                                                ClassName = "",
                                                IsNonPhoneBus = IsNonPhoneInfOrClass(orig, "", hasUsb, hasNonUsb)
                                            });
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                }
                catch { }

                // 1b) Scan ALL non-inbox 3rd-party INFs from DriverStore\FileRepository (15ms, zero pnputil spawn!)
                try
                {
                    string repoDir = Path.Combine(Environment.SystemDirectory, @"DriverStore\FileRepository");
                    if (Directory.Exists(repoDir))
                    {
                        foreach (string dir in Directory.GetDirectories(repoDir))
                        {
                            string folder = Path.GetFileName(dir);
                            int infIdx = folder.IndexOf(".inf_", StringComparison.OrdinalIgnoreCase);
                            if (infIdx <= 0) continue;
                            string orig = folder.Substring(0, infIdx + 4);
                            if (IsNonPhoneInfOrClass(orig, "", false, false)) continue;
                            string dedup = orig + "|FileRepo";
                            if (seen.Add(dedup))
                            {
                                list.Add(new PnpDriverEntry
                                {
                                    OriginalName = orig,
                                    Provider = "",
                                    ClassName = "",
                                    IsNonPhoneBus = false
                                });
                            }
                        }
                    }
                }
                catch { }
            });

            // 2) Fallback / supplement via pnputil /enum-drivers (English fallback if DriverDatabase was unavailable)
            if (list.Count == 0)
            {
                try
                {
                    ProcResult r = await NativeHelpers.RunProcessAsync(
                        Path.Combine(Environment.SystemDirectory, "pnputil.exe"),
                        "/enum-drivers", 25, null, null, true);

                    PnpDriverEntry cur = null;
                    foreach (string rawLine in (r.StdOut ?? "").Split(new char[] { '\r', '\n' }))
                    {
                        string line = rawLine.Trim();
                        if (string.IsNullOrEmpty(line))
                        {
                            if (cur != null && !string.IsNullOrEmpty(cur.OriginalName))
                            {
                                cur.IsNonPhoneBus = IsNonPhoneInfOrClass(cur.OriginalName, cur.ClassName, false, false);
                                list.Add(cur);
                            }
                            cur = null;
                            continue;
                        }
                        int colon = line.IndexOf(':');
                        if (colon <= 0) continue;
                        string k = line.Substring(0, colon).Trim();
                        string v = line.Substring(colon + 1).Trim();
                        if (cur == null) cur = new PnpDriverEntry();
                        if (k.IndexOf("Original Name", StringComparison.OrdinalIgnoreCase) >= 0) cur.OriginalName = v;
                        else if (k.IndexOf("Provider Name", StringComparison.OrdinalIgnoreCase) >= 0) cur.Provider = v;
                        else if (k.IndexOf("Class Name", StringComparison.OrdinalIgnoreCase) >= 0) cur.ClassName = v;
                        // Locale-agnostic fallback: capture any second *.inf line (non-oem*.inf) as OriginalName
                        else if (string.IsNullOrEmpty(cur.OriginalName) && v.EndsWith(".inf", StringComparison.OrdinalIgnoreCase) && !v.StartsWith("oem", StringComparison.OrdinalIgnoreCase))
                            cur.OriginalName = v;
                    }
                    if (cur != null && !string.IsNullOrEmpty(cur.OriginalName))
                    {
                        cur.IsNonPhoneBus = IsNonPhoneInfOrClass(cur.OriginalName, cur.ClassName, false, false);
                        list.Add(cur);
                    }
                }
                catch { }
            }
            return list;
        }

        private static List<string> MatchPnpDrivers(List<PnpDriverEntry> all, string regexPattern)
        {
            List<string> hits = new List<string>();
            if (all == null) return hits;
            Regex rx = new Regex(regexPattern, RegexOptions.IgnoreCase);
            foreach (PnpDriverEntry e in all)
            {
                if (e.IsNonPhoneBus) continue;
                string hay = (e.OriginalName ?? "") + " " + (e.Provider ?? "");
                if (rx.IsMatch(hay))
                {
                    if (!hits.Contains(e.OriginalName)) hits.Add(e.OriginalName);
                }
            }
            return hits;
        }

        private static List<string> MatchPnpOrigInf(List<PnpDriverEntry> all, string regexPattern)
        {
            List<string> hits = new List<string>();
            if (all == null) return hits;
            Regex rx = new Regex(regexPattern, RegexOptions.IgnoreCase);
            foreach (PnpDriverEntry e in all)
            {
                if (e.IsNonPhoneBus) continue;
                string orig = e.OriginalName ?? "";
                if (rx.IsMatch(orig))
                {
                    if (!hits.Contains(orig)) hits.Add(orig);
                }
            }
            return hits;
        }

        private static bool SysDriverFileExists(params string[] fileNames)
        {
            string dir = Path.Combine(Environment.SystemDirectory, "drivers");
            foreach (string fn in fileNames)
            {
                try { if (File.Exists(Path.Combine(dir, fn))) return true; } catch { }
            }
            return false;
        }

        private static bool TryGetServiceState(string serviceName, out ServiceControllerStatus status, out ServiceStartMode startMode)
        {
            status = ServiceControllerStatus.Stopped;
            startMode = ServiceStartMode.Disabled;
            try
            {
                using (ServiceController sc = new ServiceController(serviceName))
                {
                    status = sc.Status;
                    startMode = sc.StartType;
                    return true;
                }
            }
            catch { return false; }
        }

        private static async Task<HashSet<string>> QueryWingetUpgradableIdsAsync(string wg)
        {
            try
            {
                ProcResult r = await NativeHelpers.RunProcessAsync(wg, "upgrade --accept-source-agreements --disable-interactivity", 75, null, null, true);
                if (!r.TimedOut && !string.IsNullOrWhiteSpace(r.StdOut))
                    return UpdateAppsDialog.ParseWingetUpgradableIds(r.StdOut);
            }
            catch { }
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        private static List<string> FindMatchingUpgradableIds(List<string> pkgIds, HashSet<string> upgradableIds, string localDir)
        {
            List<string> hits = new List<string>();
            if (pkgIds == null || upgradableIds == null || upgradableIds.Count == 0) return hits;

            // Never auto-upgrade IDM (preserves user activation/patch)
            if (pkgIds.Contains("Tonec.InternetDownloadManager")) return hits;

            // Only auto-upgrade WinRAR if rarreg.key is available to restore registration right after upgrade
            if (pkgIds.Contains("RARLab.WinRAR"))
            {
                bool hasKey = (!string.IsNullOrWhiteSpace(localDir) && File.Exists(Path.Combine(localDir, "rarreg.key")))
                    || File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "rarreg.key"));
                if (!hasKey) return hits;
            }

            bool isPython = pkgIds.Any(id => id.StartsWith("Python.Python.3.", StringComparison.OrdinalIgnoreCase));
            bool isJava = pkgIds.Any(id => id.StartsWith("EclipseAdoptium.Temurin.", StringComparison.OrdinalIgnoreCase));

            foreach (string upId in upgradableIds)
            {
                if (isPython && upId.StartsWith("Python.Python.3.", StringComparison.OrdinalIgnoreCase)) hits.Add(upId);
                else if (isJava && upId.StartsWith("EclipseAdoptium.Temurin.", StringComparison.OrdinalIgnoreCase)) hits.Add(upId);
                else if (pkgIds.Any(pid => string.Equals(pid, upId, StringComparison.OrdinalIgnoreCase))) hits.Add(upId);
            }
            return hits;
        }

        internal static bool IsAdbExeAvailable()
        {
            return !string.IsNullOrEmpty(FindAdbExePath());
        }

        private static MobileDriverHealthItem MakeVersionedDriverItem(
            string key, string family, bool isPrimary, bool isSigned,
            string nameEn, string nameAr, bool installed, bool needsEft)
        {
            return new MobileDriverHealthItem
            {
                Key = key,
                Family = family,
                IsPrimaryInFamily = isPrimary,
                IsSigned = isSigned,
                NameEn = nameEn,
                NameAr = nameAr,
                State = installed ? "OK" : "MISSING",
                DetailEn = installed ? "Installed — click Open Setup to reinstall/run this version" : "Not installed — click Install Setup to launch installer",
                DetailAr = installed ? "مثبّت — اضغط فتح السيت أب لإعادة تثبيت هذا الإصدار" : "غير مثبّت — اضغط تثبيت لفتح ملف السيت أب",
                NeedsEftPack = needsEft
            };
        }

        private static List<Tuple<string, string, int>> QueryMobilePnpErrors()
        {
            List<Tuple<string, string, int>> errs = new List<Tuple<string, string, int>>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            int code = 0;
                            try { code = Convert.ToInt32(o["ConfigManagerErrorCode"]); } catch { }
                            if (code == 0 || code == 22) continue;
                            string id = Convert.ToString(o["PNPDeviceID"] ?? "").Trim();
                            string name = Convert.ToString(o["Name"] ?? "").Trim();
                            if (!string.IsNullOrEmpty(id)) errs.Add(Tuple.Create(id, name, code));
                        }
                    }
                }
            }
            catch { }
            return errs;
        }

        private static void ApplyMobilePnpErrorAnnotation(List<MobileDriverHealthItem> items)
        {
            List<Tuple<string, string, int>> errs = QueryMobilePnpErrors();
            if (errs.Count == 0) return;

            Dictionary<string, string> familyVidRx = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "mtk_core", @"(VID_0E8D|VID_22D9|MediaTek|Preloader|MTK)" },
                { "qualcomm_edl", @"(VID_05C6.*PID_9008|QDLoader|Qualcomm.*9008)" },
                { "qualcomm_diag", @"(VID_05C6.*PID_9091|Qualcomm.*DIAG)" },
                { "spd_modern", @"(VID_1782|Spreadtrum|Unisoc|SPRD)" },
                { "huawei", @"(VID_12D1|Huawei)" },
                { "samsung", @"(VID_04E8|Samsung)" },
                { "apple", @"(VID_05AC|Apple Mobile Device)" },
                { "allwinner", @"(VID_1F3A|AllWinner)" },
                { "motorola", @"(VID_22B8|Motorola)" }
            };

            foreach (MobileDriverHealthItem it in items)
            {
                string pat;
                if (!familyVidRx.TryGetValue(it.Key, out pat)) continue;
                Regex rx = new Regex(pat, RegexOptions.IgnoreCase);
                foreach (var e in errs)
                {
                    string hay = e.Item1 + " " + e.Item2;
                    if (!rx.IsMatch(hay)) continue;
                    bool isRootStub = e.Item1.StartsWith(@"ROOT\USB\", StringComparison.OrdinalIgnoreCase);
                    if (isRootStub && e.Item3 == 10 && it.State == "OK")
                    {
                        it.DetailEn += " (inactive ROOT\\USB Code 10 stub — click Fix Stuck Phone Port to clean)";
                        it.DetailAr += " (بورت ROOT\\USB غير نشط Code 10 — اضغط فك تعليقة المنفذ لتنظيفه)";
                    }
                    else if (!isRootStub)
                    {
                        it.State = "WARN";
                        string hintEn = e.Item3 == 52
                            ? "Code 52 (unsigned driver blocked — use Disable Signature / F7)"
                            : ("Device Manager Code " + e.Item3 + " — repair recommended");
                        string hintAr = e.Item3 == 52
                            ? "كود 52 (تعريف غير موقّع موقوف — استخدم F7 لتعطيل التوقيع)"
                            : ("كود خطأ " + e.Item3 + " في إدارة الأجهزة — يُنصح بالإصلاح");
                        it.DetailEn = hintEn;
                        it.DetailAr = hintAr;
                    }
                    break;
                }
            }
        }

        public static async Task<List<MobileDriverHealthItem>> CheckAllMobileDriversHealthAsync()
        {
            List<MobileDriverHealthItem> items = new List<MobileDriverHealthItem>();
            OnlinePackageManager.ClearCaches();
            List<PnpDriverEntry> pnp = await EnumerateThirdPartyDriversAsync();

            // --- Consolidated 13 Essential Mobile Tech Drivers (zero redundant v1..v6 noise!) ---

            // 1) MediaTek Core: VCOM / BROM / Preloader & META
            {
                bool mtkCoreOk = MatchPnpOrigInf(pnp, @"^(usbvcom|usbvcom_brom|mtk_usb.*|oplus.*|cdc-acm)\.inf$").Count > 0
                    || SysDriverFileExists("usbvcom.sys", "usbvcom_brom.sys", "mtk_usb.sys")
                    || OnlinePackageManager.TestInstalledName(@"(OPLUS.*Driver|QcomMtk|MediaTek.*(Preloader|SP.*Driver|USB))", "");
                items.Add(MakeVersionedDriverItem("mtk_core", "mtk", true, true,
                    "MediaTek VCOM / BROM / Preloader & META",
                    "تعريفات MediaTek الأساسية: VCOM / BROM / Preloader / META",
                    mtkCoreOk, true));
            }

            // 2) MediaTek Legacy Nokia Preloader Serial Port
            {
                bool mtkNokiaOk = OnlinePackageManager.TestInstalledName(@"(^USB Serial Port Driver|MTK_USB Serial)", "")
                    || MatchPnpOrigInf(pnp, @"^(mtk_usb_serial|ser2pl|nmwcd).*\.inf$").Count > 0;
                items.Add(MakeVersionedDriverItem("mtk_nokia", "mtk", false, false,
                    "MediaTek Legacy Nokia Preloader Serial Port",
                    "تعريف MediaTek نوكيا بورت القديم (Nokia Preloader)",
                    mtkNokiaOk, true));
            }

            // 3) Qualcomm HS-USB QDLoader 9008 (EDL)
            {
                bool qcEdlOk = MatchPnpOrigInf(pnp, @"^(qcusbser|qcser|qdbusb)\.inf$").Count > 0
                    || SysDriverFileExists("qcusbser.sys", "qcser.sys", "qdbusb.sys")
                    || OnlinePackageManager.TestInstalledName(@"QDLoader HS-USB Driver", "");
                items.Add(MakeVersionedDriverItem("qualcomm_edl", "qualcomm", true, true,
                    "Qualcomm HS-USB QDLoader 9008 (EDL)",
                    "تعريف كوالكوم الأساسي (QDLoader 9008 / EDL)",
                    qcEdlOk, true));
            }

            // 4) Qualcomm HS-USB Diagnostics / DIAG 9091
            {
                bool qcDiagOk = MatchPnpOrigInf(pnp, @"^(qcmdm|qcusbmdm|qcfilter|qud.*)\.inf$").Count > 0
                    || SysDriverFileExists("qcmdm.sys", "qcusbmdm.sys", "qcfilter.sys")
                    || OnlinePackageManager.TestInstalledName(@"(Qualcomm USB Drivers For Windows|QualcommDrivers)", "");
                items.Add(MakeVersionedDriverItem("qualcomm_diag", "qualcomm", false, true,
                    "Qualcomm HS-USB Diagnostics / DIAG 9091",
                    "تعريف وضع الدياج (Qualcomm DIAG 9091)",
                    qcDiagOk, true));
            }

            // 5) SPD / Unisoc Modern Devices (U2S Diag / VCOM)
            {
                bool spdModOk = MatchPnpOrigInf(pnp, @"^(sprdvcom|sprdvmdm|sprd_enum|u2s.*)\.inf$").Count > 0
                    || SysDriverFileExists("sprdvcom.sys", "sprdvmdm.sys");
                items.Add(MakeVersionedDriverItem("spd_modern", "spd", true, true,
                    "SPD / Unisoc Modern Devices (U2S Diag / VCOM)",
                    "تعريفات سبريد للأجهزة الحديثة (SPD / Unisoc)",
                    spdModOk, true));
            }

            // 6) SPD Legacy Devices & Nokia SPD (SCI Serial)
            {
                bool spdLegOk = MatchPnpOrigInf(pnp, @"^(rdavcom|sprdadb|sci.*usb2serial|sciusb2serial)\.inf$").Count > 0
                    || SysDriverFileExists("rdavcom.sys", "sciusb2serial.sys");
                items.Add(MakeVersionedDriverItem("spd_legacy", "spd", false, false,
                    "SPD Legacy Devices & Nokia SPD (SCI Serial)",
                    "تعريفات سبريد للأجهزة القديمة (SPD Legacy / Nokia)",
                    spdLegOk, true));
            }

            // 7) Huawei USB COM 1.0 & HiSuite USB Drivers
            {
                bool hwOk = MatchPnpOrigInf(pnp, @"^(hw_usbvcom|hw_quser|hw_goadb|hw_gohdb|ew_usbccgpfilter)\.inf$").Count > 0
                    || SysDriverFileExists("hw_usbvcom.sys", "hw_quusbmdm.sys", "ew_usbccgpfilter.sys")
                    || OnlinePackageManager.TestInstalledName(@"HiSuite", "");
                items.Add(MakeVersionedDriverItem("huawei", "huawei", true, true,
                    "Huawei USB COM 1.0 & HiSuite USB Drivers",
                    "تعريفات هواوي الأساسية (USB COM 1.0 & HDB)",
                    hwOk, true));
            }

            // 6) Samsung (Smart Switch USB)
            {
                bool ok = MatchPnpDrivers(pnp, @"(ssudbus|ssudmdm|ssudadb|ssudaoa|ss_conn_usb|ssusbdownload|ssadbus|sscdbus|ssecbus|ssbcbus|ssm_bus|sssdbus|secubus|samsung.*(mobile|android|modem|adb))").Count > 0
                    || SysDriverFileExists("ssudbus.sys", "ssudmdm.sys", "dg_ssudbus.sys")
                    || OnlinePackageManager.TestInstalledName(@"(SAMSUNG USB Driver|Smart Switch)", "");
                items.Add(new MobileDriverHealthItem
                {
                    Key = "samsung", Family = "samsung", IsPrimaryInFamily = true, IsSigned = true,
                    NameEn = "Samsung (Smart Switch USB Driver)",
                    NameAr = "سامسونج (Smart Switch)",
                    State = ok ? "OK" : "MISSING",
                    DetailEn = ok ? "Installed" : "Not installed",
                    DetailAr = ok ? "مثبّت وجاهز" : "غير مثبّت",
                    NeedsEftPack = true
                });
            }

            // 7) Apple iPhone (iTunes & Mobile Device Support)
            {
                bool hasDrv = MatchPnpDrivers(pnp, @"(usbaapl|appleusb|applekis|netaapl)").Count > 0 || SysDriverFileExists("usbaapl64.sys", "usbaapl.sys");
                ServiceControllerStatus amdsSt, bonjSt;
                ServiceStartMode amdsSm, bonjSm;
                bool hasAmds = TryGetServiceState("Apple Mobile Device Service", out amdsSt, out amdsSm);
                bool hasBonj = TryGetServiceState("Bonjour Service", out bonjSt, out bonjSm);
                bool hasSuite = OnlinePackageManager.TestInstalledName(@"(^iTunes|Apple Mobile Device Support|Apple Application Support)", "");
                bool hasStoreItunes = await IsMicrosoftStoreITunesInstalledAsync();

                string state, dEn, dAr;
                if (hasDrv && hasAmds && amdsSt == ServiceControllerStatus.Running && !hasStoreItunes)
                {
                    state = "OK";
                    dEn = (hasBonj && bonjSt == ServiceControllerStatus.Running)
                        ? "Installed — Apple Mobile Device & Bonjour running"
                        : "Installed — Apple Mobile Device Service running";
                    dAr = "مثبّت وخدمة أجهزة آبل شغالة";
                }
                else if (hasStoreItunes)
                {
                    state = "WARN";
                    dEn = "Microsoft Store iTunes conflicts with Desktop Apple Service — click Repair Now";
                    dAr = "نسخة آيتونز المتجر تتعارض مع خدمة آبل — اضغط إصلاح الآن";
                }
                else if (hasDrv || hasAmds || hasSuite)
                {
                    state = "WARN";
                    dEn = !hasAmds ? "Apple Mobile Device Service is missing" : "Apple Mobile Device Service is stopped";
                    dAr = !hasAmds ? "خدمة أجهزة آبل غير مثبّتة" : "خدمة أجهزة آبل متوقفة";
                }
                else
                {
                    state = "MISSING";
                    dEn = "Not installed";
                    dAr = "غير مثبّت";
                }
                items.Add(new MobileDriverHealthItem
                {
                    Key = "apple", Family = "apple", IsPrimaryInFamily = true, IsSigned = true,
                    NameEn = "Apple iPhone (iTunes 64-bit Support)",
                    NameAr = "آبل آيفون (iTunes وخدمات الدعم)",
                    State = state, DetailEn = dEn, DetailAr = dAr, NeedsEftPack = true
                });
            }

            // 8) LibUSB-Win32 Filter Driver (Microsoft WHQL Signed)
            {
                ServiceControllerStatus st; ServiceStartMode sm;
                bool ok = SysDriverFileExists("libusb0.sys") || TryGetServiceState("libusb0", out st, out sm) || OnlinePackageManager.TestInstalledName(@"LibUSB-Win32", "");
                items.Add(new MobileDriverHealthItem
                {
                    Key = "libusb", Family = "libusb", IsPrimaryInFamily = true, IsSigned = true,
                    NameEn = "LibUSB-Win32 Filter Driver",
                    NameAr = "تعريف فلتر التوصيل (LibUSB)",
                    State = ok ? "OK" : "MISSING",
                    DetailEn = ok ? "Installed" : "Not installed",
                    DetailAr = ok ? "مثبّت وجاهز" : "غير مثبّت",
                    NeedsEftPack = true
                });
            }

            // 9) UsbDk (MediaTek BROM Driver)
            {
                ServiceControllerStatus st; ServiceStartMode sm;
                bool svcOk = TryGetServiceState("UsbDk", out st, out sm);
                bool hasSys = SysDriverFileExists("UsbDk.sys");
                bool hasApp = OnlinePackageManager.TestInstalledName(@"UsbDk", "");
                string state = "MISSING", dEn = "Not installed", dAr = "غير مثبّت";
                if ((hasSys || svcOk || hasApp) && svcOk && sm == ServiceStartMode.Disabled)
                {
                    state = "WARN";
                    dEn = "Service is Disabled — click Repair Now";
                    dAr = "الخدمة معطّلة — اضغط إصلاح الآن";
                }
                else if (hasSys || svcOk || hasApp)
                {
                    state = "OK";
                    dEn = "Installed";
                    dAr = "مثبّت وجاهز";
                }
                items.Add(new MobileDriverHealthItem
                {
                    Key = "usbdk", Family = "usbdk", IsPrimaryInFamily = true, IsSigned = true,
                    NameEn = "UsbDk (MediaTek BROM Driver)",
                    NameAr = "تعريف بوت ميدياتك (UsbDk)",
                    State = state, DetailEn = dEn, DetailAr = dAr, NeedsEftPack = true
                });
            }

            // 10) AllWinner USB Driver
            {
                bool hasAw = MatchPnpOrigInf(pnp, @"^usbdrv\.inf$").Count > 0 || SysDriverFileExists("usbdrv_AMD64.sys", "usbdrv.sys");
                items.Add(new MobileDriverHealthItem
                {
                    Key = "allwinner", Family = "allwinner", IsPrimaryInFamily = true, IsSigned = false,
                    NameEn = "AllWinner USB Driver",
                    NameAr = "تعريف أول وينر (AllWinner)",
                    State = hasAw ? "OK" : "MISSING",
                    DetailEn = hasAw ? "Installed" : "Not installed",
                    DetailAr = hasAw ? "مثبّت وجاهز" : "غير مثبّت",
                    NeedsEftPack = true
                });
            }

            // 11) Google Android USB & ADB / Fastboot (now checks FileRepository -> ZERO false missing bug!)
            {
                bool hasInf = MatchPnpDrivers(pnp, @"(android_winusb|androidusb|google.*usb)").Count > 0;
                bool hasAdb = IsAdbExeAvailable();
                string state = (hasInf && hasAdb) ? "OK" : ((hasInf || hasAdb) ? "WARN" : "MISSING");
                string dEn = (hasInf && hasAdb)
                    ? "Installed (Google USB INF + ADB/Fastboot ready)"
                    : (hasInf ? "ADB / Fastboot tools missing" : (hasAdb ? "Google USB Driver INF missing" : "Not installed"));
                string dAr = (hasInf && hasAdb)
                    ? "مثبّت وجاهز (تعريف جوجل + أدوات ADB)"
                    : (hasInf ? "أدوات الاتصال السريع غير مثبّتة" : (hasAdb ? "تعريف جوجل أندرويد غير مثبّت" : "غير مثبّت"));
                items.Add(new MobileDriverHealthItem
                {
                    Key = "adb", Family = "adb", IsPrimaryInFamily = true, IsSigned = true,
                    NameEn = "Google Android USB & ADB / Fastboot",
                    NameAr = "تعريف جوجل أندرويد و ADB",
                    State = state, DetailEn = dEn, DetailAr = dAr, NeedsEftPack = false
                });
            }

            // 12) Motorola Mobile USB Driver
            {
                bool hasMoto = MatchPnpDrivers(pnp, @"motorola|motoandroid|motodrv|motousbnet|mdmmoto").Count > 0
                    || OnlinePackageManager.TestInstalledName(@"Motorola.*Driver", "");
                items.Add(new MobileDriverHealthItem
                {
                    Key = "motorola", Family = "motorola", IsPrimaryInFamily = true, IsSigned = true,
                    NameEn = "Motorola Mobile USB Driver",
                    NameAr = "تعريف موتورولا الرسمي",
                    State = hasMoto ? "OK" : "MISSING",
                    DetailEn = hasMoto ? "Installed" : "Not installed",
                    DetailAr = hasMoto ? "مثبّت وجاهز" : "غير مثبّت",
                    NeedsEftPack = false
                });
            }

            // 13) Windows USB Services
            {
                string[] svcs = new string[] { "PlugPlay", "DeviceInstall", "DsmSvc", "ShellHWDetection", "WudfSvc" };
                List<string> disabled = new List<string>();
                foreach (string s in svcs)
                {
                    ServiceControllerStatus st; ServiceStartMode sm;
                    if (TryGetServiceState(s, out st, out sm) && sm == ServiceStartMode.Disabled)
                        disabled.Add(s);
                }
                items.Add(new MobileDriverHealthItem
                {
                    Key = "win_usb_svcs", Family = "win_usb_svcs", IsPrimaryInFamily = true, IsSigned = true,
                    NameEn = "Windows USB Services",
                    NameAr = "خدمات منافذ التوصيل بالويندوز",
                    State = (disabled.Count == 0) ? "OK" : "WARN",
                    DetailEn = (disabled.Count == 0) ? "Running & Healthy" : ("Disabled: " + string.Join(", ", disabled.ToArray())),
                    DetailAr = (disabled.Count == 0) ? "تعمل بشكل سليم" : "توجد خدمات معطّلة",
                    NeedsEftPack = false
                });
            }

            ApplyMobilePnpErrorAnnotation(items);
            return items;
        }

        private static async Task<int> InstallInfSubfolderAsync(string folder, bool is64, AppLogger logger, string label)
        {
            int ok = 0;
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return 0;
            string pnp = Path.Combine(Environment.SystemDirectory, "pnputil.exe");
            foreach (string inf in Directory.EnumerateFiles(folder, "*.inf", SearchOption.AllDirectories))
            {
                if (ShouldSkipInfForThisOs(inf, is64)) continue;
                string fn = Path.GetFileName(inf);
                ProcResult r = await NativeHelpers.RunProcessAsync(pnp, string.Format("/add-driver \"{0}\" /install", inf), 120, logger, label + " " + fn, true);
                if (r.ExitCode == 0 || r.ExitCode == 259 || r.ExitCode == 3010)
                {
                    logger.Ok("  INF installed (" + label + "): " + fn);
                    ok++;
                }
                else
                {
                    logger.Warn("  INF warning (" + label + " / " + fn + ", exit " + r.ExitCode + ") — unsigned drivers need F7 Disable Signature.");
                }
            }
            return ok;
        }

        private static bool HasMergedDriversFolders(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return false;
            return Directory.Exists(Path.Combine(dir, "MediaTek_v1_QcomMtk"))
                && Directory.Exists(Path.Combine(dir, "Qualcomm_v3_EFT"))
                && Directory.Exists(Path.Combine(dir, "SPD_v1_R4.24.2705"));
        }

        private static bool CanWriteToDir(string dir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dir)) return false;
                Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".ibogy_wtest_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".tmp");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        private static async Task<string> EnsureMergedDriversReadyAsync(string localDriversDir, AppConfig cfg, bool online, AppLogger logger)
        {
            // 1) Already unpacked in local Drivers\ folder (instant 1ms!)
            if (HasMergedDriversFolders(localDriversDir))
                return localDriversDir;

            // 2) Already unpacked in persistent temp cache from earlier click in this session
            string tempCache = Path.Combine(Path.GetTempPath(), "iBogy_MergedDrivers_Cache");
            if (HasMergedDriversFolders(tempCache))
                return tempCache;

            string extractDest = CanWriteToDir(localDriversDir) ? localDriversDir : tempCache;
            Directory.CreateDirectory(extractDest);

            // 3) Local merged zip file already sitting in Drivers\
            string localMergedZip = (!string.IsNullOrWhiteSpace(localDriversDir) && Directory.Exists(localDriversDir))
                ? Path.Combine(localDriversDir, "iBogy_All_Mobile_Drivers.zip")
                : "";
            if (!string.IsNullOrEmpty(localMergedZip) && File.Exists(localMergedZip))
            {
                logger.SetStatus("Extracting local merged Mobile Drivers Pack ...");
                logger.SetDownloadProgress(-1, "Extracting iBogy_All_Mobile_Drivers.zip ...");
                try
                {
                    await ExtractZipAsync(localMergedZip, extractDest);
                    logger.SetDownloadProgress(100, "Merged Mobile Drivers Pack ready.");
                    if (HasMergedDriversFolders(extractDest)) return extractDest;
                }
                catch (Exception ex) { logger.Warn("Local merged pack extract error: " + ex.Message); }
            }

            // 4) Download unified iBogy_All_Mobile_Drivers.zip ONCE from Google Drive & extract into Drivers\ so future clicks open Setup instantly!
            if (online && cfg != null)
            {
                string dlUrl = cfg.MobileDriversPackUrl;
                if (string.IsNullOrWhiteSpace(dlUrl) && !string.IsNullOrWhiteSpace(cfg.MobileDriversFolderUrl))
                {
                    List<DriveFolderEntry> entries = await OnlinePackageManager.ListPublicDriveFolderAsync(cfg.MobileDriversFolderUrl, logger);
                    DriveFolderEntry hit = OnlinePackageManager.FindBestDriveFile(entries, @"^iBogy_All_Mobile_Drivers\.zip$");
                    if (hit == null) hit = OnlinePackageManager.FindBestDriveFile(entries, @"^Drivers\.zip$");
                    if (hit != null) dlUrl = hit.DownloadUrl;
                }

                if (!string.IsNullOrWhiteSpace(dlUrl))
                {
                    string dlZip = Path.Combine(Path.GetTempPath(), "iBogy_AllDrivers_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".zip");
                    try
                    {
                        logger.SetStatus("Downloading Merged Mobile Drivers Pack (one-time download) ...");
                        if (await OnlinePackageManager.DownloadFileAsync(dlUrl, dlZip, "", logger, "Merged Mobile Drivers Pack"))
                        {
                            logger.SetStatus("Extracting Merged Mobile Drivers Pack into Drivers\\ ...");
                            logger.SetDownloadProgress(-1, "Extracting Merged Mobile Drivers Pack ...");
                            await ExtractZipAsync(dlZip, extractDest);
                            logger.SetDownloadProgress(100, "Merged Mobile Drivers Pack extracted & cached.");
                            logger.Ok("Merged Mobile Drivers Pack ready in: " + extractDest);
                            return extractDest;
                        }
                    }
                    catch (Exception ex) { logger.Warn("Merged Drivers Pack download/extract error: " + ex.Message); }
                    finally { try { if (File.Exists(dlZip)) File.Delete(dlZip); } catch { } }
                }
            }

            // 5) Fallback to localDriversDir even if partially populated with legacy files
            if (!string.IsNullOrWhiteSpace(localDriversDir) && Directory.Exists(localDriversDir))
                return localDriversDir;
            return null;
        }

        private static string FindFirstMatchingFile(string root, string subFolder, params string[] patterns)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return null;
            List<string> searchDirs = new List<string>();
            if (!string.IsNullOrWhiteSpace(subFolder))
            {
                string sub = Path.Combine(root, subFolder);
                if (Directory.Exists(sub)) searchDirs.Add(sub);
            }
            searchDirs.Add(root);

            foreach (string dir in searchDirs)
            {
                foreach (string pat in patterns)
                {
                    try
                    {
                        foreach (string f in Directory.EnumerateFiles(dir, pat, SearchOption.AllDirectories))
                            return f;
                    }
                    catch { }
                }
            }
            return null;
        }

        private static Task<bool> LaunchInteractiveSetupAsync(string setupPath, string label, AppLogger logger)
        {
            return Task.Run(() =>
            {
                if (string.IsNullOrWhiteSpace(setupPath) || !File.Exists(setupPath))
                {
                    if (logger != null) logger.Warn(label + ": setup file not found.");
                    return false;
                }
                try
                {
                    string ext = Path.GetExtension(setupPath).ToLowerInvariant();
                    string fn = Path.GetFileName(setupPath);
                    if (logger != null)
                    {
                        logger.SetStatus("Opening Setup Wizard: " + label + " (" + fn + ") ...");
                        logger.Info("Launching interactive installer: " + setupPath);
                    }

                    ProcessStartInfo psi = new ProcessStartInfo();
                    if (ext == ".msi")
                    {
                        psi.FileName = NativeHelpers.ResolveSystemTool("msiexec.exe");
                        psi.Arguments = string.Format("/i \"{0}\"", setupPath);
                        psi.WorkingDirectory = Path.GetDirectoryName(setupPath);
                        psi.UseShellExecute = true;
                    }
                    else
                    {
                        psi.FileName = setupPath;
                        psi.WorkingDirectory = Path.GetDirectoryName(setupPath);
                        psi.UseShellExecute = true;
                    }

                    using (Process p = Process.Start(psi))
                    {
                        if (p == null) return false;
                        // Wait cleanly for the interactive Setup wizard to close (up to 15 minutes)
                        p.WaitForExit(900000);
                        int code = 0;
                        try { if (p.HasExited) code = p.ExitCode; } catch { }
                        if (logger != null)
                        {
                            if (code == 0 || code == 3010 || code == 1641 || code == 1638)
                                logger.Ok(label + " setup completed (" + fn + ").");
                            else
                                logger.Info(label + " setup closed (" + fn + ", exit " + code + ").");
                        }
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    if (logger != null) logger.Warn(label + " setup launch warning: " + ex.Message);
                    return false;
                }
            });
        }

        private static async Task<bool> RunDriverSetupAsync(string setupPath, string infFallbackDir, string label, bool silentMode, bool is64, AppLogger logger)
        {
            if (!silentMode)
                return await LaunchInteractiveSetupAsync(setupPath, label, logger);

            if (string.IsNullOrWhiteSpace(setupPath) || !File.Exists(setupPath))
            {
                if (!string.IsNullOrWhiteSpace(infFallbackDir) && Directory.Exists(infFallbackDir))
                    return await InstallInfSubfolderAsync(infFallbackDir, is64, logger, label) > 0;
                if (logger != null) logger.Warn(label + ": setup file not found.");
                return false;
            }

            string ext = Path.GetExtension(setupPath).ToLowerInvariant();
            string fn = Path.GetFileName(setupPath);
            if (logger != null)
            {
                logger.SetStatus("Silent Install: " + label + " (" + fn + ") ...");
                logger.Info("Running silent installer: " + setupPath);
            }

            try
            {
                if (ext == ".msi")
                {
                    ProcResult r = await NativeHelpers.RunProcessAsync(
                        NativeHelpers.ResolveSystemTool("msiexec.exe"),
                        string.Format("/i \"{0}\" /qn /norestart REBOOT=ReallySuppress", setupPath),
                        600, logger, label, false);
                    bool ok = (r.ExitCode == 0 || r.ExitCode == 3010 || r.ExitCode == 1641 || r.ExitCode == 1638);
                    if (ok && logger != null)
                        logger.Ok(label + " silent MSI completed (" + fn + ").");
                    else if (!ok && logger != null)
                        logger.Warn(label + " silent MSI failed (" + fn + ", exit " + r.ExitCode + ")" + (r.ExitCode == 1603 ? " — blocked or fatal MSI error (if unsigned driver, disable Driver Signature via F7 first)." : "."));
                    return ok;
                }

                string engine = DetectExeInstallerEngine(setupPath);
                if (engine == "Unknown")
                {
                    // Many driver packs bundle raw DriverSetup.exe / spinstall.exe / InstallUSBDrv.exe wrappers that ignore /S and pop UIs;
                    // install their valid .inf drivers directly via pnputil for true silent installation!
                    if (!string.IsNullOrWhiteSpace(infFallbackDir) && Directory.Exists(infFallbackDir))
                    {
                        int infOk = await InstallInfSubfolderAsync(infFallbackDir, is64, logger, label);
                        if (infOk > 0) return true;
                    }
                }

                string silentArgs = "/S";
                if (engine == "QualcommMSI") silentArgs = "/i /q REBOOT=ReallySuppress";
                else if (engine == "Inno") silentArgs = "/VERYSILENT /NORESTART /SUPPRESSMSGBOXES";
                else if (engine == "NSIS") silentArgs = "/S";
                else if (engine == "InstallShield") silentArgs = "/s /v\"/qn /norestart REBOOT=ReallySuppress\"";
                else if (engine == "WiX") silentArgs = "/quiet /norestart";

                DateTime t0 = DateTime.UtcNow;
                ProcResult res = await NativeHelpers.RunProcessAsync(setupPath, silentArgs, 600, logger, label, false);
                double sec = (DateTime.UtcNow - t0).TotalSeconds;

                if (engine == "Inno" && res.ExitCode == 1 && sec < 5.0)
                    res = await NativeHelpers.RunProcessAsync(setupPath, "/SILENT /NORESTART", 600, logger, label, false);

                if (res.ExitCode == 0 || res.ExitCode == 3010 || res.ExitCode == 1641 || res.ExitCode == 1638)
                {
                    if (logger != null) logger.Ok(label + " silent install completed (" + fn + ").");
                    return true;
                }

                if (!string.IsNullOrWhiteSpace(infFallbackDir) && Directory.Exists(infFallbackDir))
                {
                    if (await InstallInfSubfolderAsync(infFallbackDir, is64, logger, label) > 0)
                        return true;
                }

                // Final fallback: open wizard if silent flags were rejected by a custom GUI wrapper
                return await LaunchInteractiveSetupAsync(setupPath, label, logger);
            }
            catch (Exception ex)
            {
                if (logger != null) logger.Warn(label + " silent setup warning: " + ex.Message);
                return false;
            }
        }

        public static Task<int> RepairMobileDriversAsync(List<string> keysToFix, string localDriversDir, AppConfig cfg, AppLogger logger)
        {
            return RepairMobileDriversAsync(keysToFix, localDriversDir, cfg, logger, false, false);
        }

        public static Task<int> RepairMobileDriversAsync(List<string> keysToFix, string localDriversDir, AppConfig cfg, AppLogger logger, bool forceReinstall)
        {
            return RepairMobileDriversAsync(keysToFix, localDriversDir, cfg, logger, forceReinstall, false);
        }

        public static async Task<int> RepairMobileDriversAsync(List<string> keysToFix, string localDriversDir, AppConfig cfg, AppLogger logger, bool forceReinstall, bool silentMode)
        {
            if (keysToFix == null || keysToFix.Count == 0) return 0;
            bool is64 = Environment.Is64BitOperatingSystem;
            string wg = NativeHelpers.GetWingetPath();
            logger.SetProgressRange(0, 100);
            logger.SetProgress(2);
            logger.SetDownloadProgress(0, "");
            logger.SetStatus("Checking local Drivers\\ & network ...");
            bool online = await WaitInternetAsync(4);
            int fixedCount = 0;

            bool needsMergedPack = false;
            HashSet<string> mergedPackKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "mtk", "mtk_core", "mtk_nokia", "mtk_v1", "mtk_v2", "mtk_v3", "mtk_v4", "mtk_v5", "mtk_v6",
                "qualcomm", "qualcomm_edl", "qualcomm_diag", "qualcomm_v1", "qualcomm_v2", "qualcomm_v3",
                "spd", "spd_modern", "spd_legacy", "spd_v1", "spd_v2", "spd_v3",
                "huawei", "huawei_v2",
                "rockchip", "rockchip_v1", "rockchip_v2",
                "allwinner"
            };
            foreach (string rawKey in keysToFix)
            {
                string k = (rawKey ?? "").ToLowerInvariant();
                if (mergedPackKeys.Contains(k))
                {
                    needsMergedPack = true;
                    break;
                }
            }

            string packRoot = null;
            if (needsMergedPack)
            {
                packRoot = await EnsureMergedDriversReadyAsync(localDriversDir, cfg, online, logger);
            }
            else if (!string.IsNullOrWhiteSpace(localDriversDir) && Directory.Exists(localDriversDir))
            {
                // Still allow offline use of an already-present local Drivers\ folder without downloading the 505 MB pack!
                packRoot = localDriversDir;
            }

            int totalItems = Math.Max(1, keysToFix.Count);
            for (int i = 0; i < keysToFix.Count; i++)
            {
                string key = (keysToFix[i] ?? "").ToLowerInvariant();
                // Legacy aliases mapped cleanly to consolidated essential driver keys
                if (key == "mtk" || key == "mtk_v1" || key == "mtk_v2" || key == "mtk_v3" || key == "mtk_v5" || key == "mtk_v6") key = "mtk_core";
                else if (key == "mtk_v4") key = "mtk_nokia";
                else if (key == "qualcomm" || key == "qualcomm_v1" || key == "qualcomm_v3") key = "qualcomm_edl";
                else if (key == "qualcomm_v2") key = "qualcomm_diag";
                else if (key == "spd" || key == "spd_v1" || key == "spd_v2") key = "spd_modern";
                else if (key == "spd_v3") key = "spd_legacy";
                else if (key == "huawei_v1" || key == "huawei_v2") key = "huawei";
                else if (key == "rockchip") key = "rockchip_v2";

                int stepStartPct = (int)Math.Round(((double)i / totalItems) * 100.0);
                int stepEndPct   = (int)Math.Round(((double)(i + 1) / totalItems) * 100.0);
                logger.SetProgress(Math.Max(5, stepStartPct));
                logger.SetStatus(string.Format("[{0}/{1}] {2} {3} ... ({4}%)",
                    i + 1, totalItems, silentMode ? "Silent Install / Repair" : "Opening Setup / Repairing", key, Math.Max(5, stepStartPct)));

                Func<string, string> subDir = (rel) => string.IsNullOrEmpty(packRoot) ? "" : Path.Combine(packRoot, rel);

                if (key == "mtk_core")
                {
                    bool anyOk = false;
                    string sub5 = Path.Combine("MediaTek_v5_BROM", is64 ? "x64" : "x86");
                    string f5 = FindFirstMatchingFile(packRoot, sub5, "spinstall.exe");
                    if (!string.IsNullOrEmpty(f5) && await RunDriverSetupAsync(f5, subDir(sub5), "MediaTek VCOM / BROM (spinstall)", silentMode, is64, logger)) anyOk = true;
                    string f1 = FindFirstMatchingFile(packRoot, "MediaTek_v1_QcomMtk", "QcomMtk Driver Setup*.exe");
                    if (!string.IsNullOrEmpty(f1) && await RunDriverSetupAsync(f1, subDir("MediaTek_v1_QcomMtk"), "MediaTek Preloader / META (QcomMtk)", silentMode, is64, logger)) anyOk = true;
                    if (anyOk) fixedCount++;
                }
                else if (key == "mtk_nokia")
                {
                    string f = FindFirstMatchingFile(packRoot, "MediaTek_v4_Nokia_Serial",
                        is64 ? "MTK_USB Serial Port Driver x64.msi" : "MTK_USB Serial Port Driver x86.msi",
                        is64 ? "*x64*.msi" : "*x86*.msi");
                    if (await RunDriverSetupAsync(f, subDir("MediaTek_v4_Nokia_Serial"), "MediaTek Legacy Nokia Serial Port", silentMode, is64, logger)) fixedCount++;
                }
                else if (key == "qualcomm_edl")
                {
                    string f = FindFirstMatchingFile(packRoot, "Qualcomm_v1_QDLoader", "QDLoader*.exe");
                    if (await RunDriverSetupAsync(f, subDir("Qualcomm_v1_QDLoader"), "Qualcomm HS-USB QDLoader 9008 (EDL)", silentMode, is64, logger)) fixedCount++;
                }
                else if (key == "qualcomm_diag")
                {
                    string f = FindFirstMatchingFile(packRoot, "Qualcomm_v2_QUD", "qud.win.*.exe");
                    if (await RunDriverSetupAsync(f, subDir("Qualcomm_v2_QUD"), "Qualcomm Diagnostics / DIAG 9091 (QUD)", silentMode, is64, logger)) fixedCount++;
                }
                else if (key == "spd_modern")
                {
                    string f = FindFirstMatchingFile(packRoot, "SPD_v1_R4.24.2705", "DriverSetup.exe", is64 ? "DPInst64.exe" : "DPInst32.exe");
                    if (await RunDriverSetupAsync(f, subDir("SPD_v1_R4.24.2705"), "SPD / Unisoc Modern Devices", silentMode, is64, logger)) fixedCount++;
                }
                else if (key == "spd_legacy")
                {
                    string f = FindFirstMatchingFile(packRoot, "SPD_v3_Nokia", is64 ? "64install.exe" : "32install.exe");
                    if (await RunDriverSetupAsync(f, subDir("SPD_v3_Nokia"), "SPD Legacy / Nokia SPD", silentMode, is64, logger)) fixedCount++;
                }
                else if (key == "huawei")
                {
                    bool anyOk = false;
                    string f2 = FindFirstMatchingFile(packRoot, "Huawei_v2_COM1", "DriverSetup.exe", is64 ? "devsetup64.exe" : "devsetup32.exe");
                    if (!string.IsNullOrEmpty(f2) && await RunDriverSetupAsync(f2, subDir("Huawei_v2_COM1"), "Huawei USB COM 1.0", silentMode, is64, logger)) anyOk = true;
                    string f1 = FindFirstMatchingFile(packRoot, "Huawei_v1_HiSuite", "HiSuite*.exe");
                    if (!anyOk && !string.IsNullOrEmpty(f1) && await RunDriverSetupAsync(f1, subDir("Huawei_v1_HiSuite"), "Huawei HiSuite USB", silentMode, is64, logger)) anyOk = true;
                    if (anyOk) fixedCount++;
                }
                else if (key == "rockchip_v1")
                {
                    string f = FindFirstMatchingFile(packRoot, "Rockchip_v1_4.1", "DriverInstall.exe");
                    if (await RunDriverSetupAsync(f, subDir("Rockchip_v1_4.1"), "Rockchip v1 (Driver Assistant 4.1)", silentMode, is64, logger)) fixedCount++;
                }
                else if (key == "rockchip_v2")
                {
                    string f = FindFirstMatchingFile(packRoot, "Rockchip_v2_5.1.1", "DriverInstall.exe");
                    if (await RunDriverSetupAsync(f, subDir("Rockchip_v2_5.1.1"), "Rockchip v2 (Driver Assistant 5.1.1)", silentMode, is64, logger)) fixedCount++;
                }
                else if (key == "samsung")
                {
                    string f = FindFirstMatchingFile(packRoot, "Samsung_SmartSwitch", "*Smart*Switch*.exe");
                    if (!string.IsNullOrEmpty(f))
                    {
                        if (await RunDriverSetupAsync(f, subDir("Samsung_SmartSwitch"), "Samsung Smart Switch USB", silentMode, is64, logger)) fixedCount++;
                    }
                    else if (!string.IsNullOrEmpty(wg) && online)
                    {
                        string wArgs = "install --id Samsung.SmartSwitch --exact --source winget " + (silentMode ? "--silent" : "--interactive") + " --accept-package-agreements --accept-source-agreements";
                        ProcResult wr = await NativeHelpers.RunProcessAsync(wg, wArgs, 900, logger, "winget Samsung.SmartSwitch", false);
                        if (wr.ExitCode == 0 || wr.ExitCode == 3010 || wr.ExitCode == 2316632161L || wr.ExitCode == 2316632333L) fixedCount++;
                    }
                }
                else if (key == "apple")
                {
                    logger.Step("Installing / Repairing Apple iTunes Mobile Device Support ...");
                    await RemoveMicrosoftStoreITunesAsync(logger);
                    Version instVer = GetInstalledDesktopITunesVersion();
                    Tuple<string, Version> bestIt = await EnsureLatestAppleITunesInstallerAsync(packRoot, localDriversDir, online, is64, logger);
                    string f = bestIt.Item1;
                    Version fileVer = bestIt.Item2;
                    bool ok = false;

                    ServiceControllerStatus amdsSt0; ServiceStartMode amdsSm0;
                    bool hasAmds0 = TryGetServiceState("Apple Mobile Device Service", out amdsSt0, out amdsSm0);

                    // Smart guard: never launch an older/duplicate iTunes setup that triggers Apple's "newer version already installed" error!
                    if (instVer.Major >= 12 && hasAmds0 && (fileVer.Major == 0 || instVer >= fileVer) && !forceReinstall)
                    {
                        logger.Ok(string.Format("Apple iTunes v{0} is already up to date & Apple Mobile Device Service is present — skipping setup wizard!", instVer));
                        ok = true;
                    }
                    else if (instVer.Major >= 12 && hasAmds0 && fileVer.Major > 0 && instVer > fileVer)
                    {
                        logger.Ok(string.Format("Installed Apple iTunes v{0} is newer than local installer v{1} — skipping older installer to avoid Apple error!", instVer, fileVer));
                        ok = true;
                    }
                    else if (!string.IsNullOrEmpty(f) && File.Exists(f))
                    {
                        ok = silentMode
                            ? await InstallAppleITunesAndSupportFromExeAsync(f, logger)
                            : await LaunchInteractiveSetupAsync(f, "Apple iTunes Official Setup", logger);
                    }
                    await SetServiceStartupAsync("Apple Mobile Device Service", "Auto");
                    await StartServiceSafeAsync("Apple Mobile Device Service");
                    await SetServiceStartupAsync("Bonjour Service", "Auto");
                    await StartServiceSafeAsync("Bonjour Service");
                    if (ok) fixedCount++;
                }
                else if (key == "libusb")
                {
                    string f = FindFirstMatchingFile(packRoot, "LibUSB_Win32", "libusb*.exe");
                    bool ok = false;
                    if (!string.IsNullOrEmpty(f))
                    {
                        ok = await RunDriverSetupAsync(f, subDir("LibUSB_Win32"), "LibUSB-Win32 Filter Driver", silentMode, is64, logger);
                    }
                    else if (online)
                    {
                        string lTmp = Path.Combine(Path.GetTempPath(), "iBogy_libusb_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".exe");
                        try
                        {
                            if (await OnlinePackageManager.DownloadFileAsync("https://github.com/mcuee/libusb-win32/releases/download/release_1.4.0.2/libusb-win32-devel-filter-1.4.0.2.exe", lTmp, "", logger, "LibUSB-Win32 1.4.0.2"))
                                ok = await RunDriverSetupAsync(lTmp, "", "LibUSB-Win32 Filter Driver", silentMode, is64, logger);
                        }
                        finally { try { if (File.Exists(lTmp)) File.Delete(lTmp); } catch { } }
                    }
                    if (ok) fixedCount++;
                }
                else if (key == "usbdk")
                {
                    string f = FindFirstMatchingFile(packRoot, "UsbDk", is64 ? "*x64*.msi" : "*x86*.msi");
                    bool ok = false;
                    if (!string.IsNullOrEmpty(f))
                    {
                        ok = await RunDriverSetupAsync(f, subDir("UsbDk"), "UsbDk Driver", silentMode, is64, logger);
                    }
                    else if (!string.IsNullOrEmpty(wg) && online)
                    {
                        string wArgs = "install --id daynix.UsbDk --exact --source winget " + (silentMode ? "--silent" : "--interactive") + " --accept-package-agreements --accept-source-agreements";
                        ProcResult wr = await NativeHelpers.RunProcessAsync(wg, wArgs, 420, logger, "winget daynix.UsbDk", false);
                        if (wr.ExitCode == 0 || wr.ExitCode == 3010 || wr.ExitCode == 2316632161L || wr.ExitCode == 2316632333L) ok = true;
                    }
                    await SetServiceStartupAsync("UsbDk", "Auto");
                    await StartServiceSafeAsync("UsbDk");
                    if (ok) fixedCount++;
                }
                else if (key == "allwinner")
                {
                    string f = FindFirstMatchingFile(packRoot, "AllWinner", "InstallUSBDrv.exe", is64 ? "drvinstaller_X64.exe" : "drvinstaller_X86.exe");
                    if (await RunDriverSetupAsync(f, subDir("AllWinner"), "AllWinner USB Driver", silentMode, is64, logger)) fixedCount++;
                }
                else if (key == "adb")
                {
                    logger.Step("Installing / Repairing Google Android USB Driver & ADB / Fastboot ...");
                    bool okInf = false;
                    bool okAdb = IsAdbExeAvailable();

                    // 1) Official Google USB Driver INF (with local fallback from merged pack if offline!)
                    if (online)
                    {
                        string gTmp = Path.Combine(Path.GetTempPath(), "iBogy_gusb_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                        try
                        {
                            Directory.CreateDirectory(gTmp);
                            string gZip = Path.Combine(gTmp, "usb_driver_r13-windows.zip");
                            string gOut = Path.Combine(gTmp, "unpacked");
                            if (await OnlinePackageManager.DownloadFileAsync("https://dl.google.com/android/repository/usb_driver_r13-windows.zip", gZip, "", logger, "Google Android USB Driver"))
                            {
                                await ExtractZipAsync(gZip, gOut);
                                if (await InstallInfSubfolderAsync(gOut, is64, logger, "Google USB") > 0) okInf = true;
                            }
                        }
                        catch { }
                        finally { try { Directory.Delete(gTmp, true); } catch { } }
                    }
                    if (!okInf && !string.IsNullOrEmpty(packRoot))
                    {
                        string localAdbInfDir = Path.Combine(packRoot, @"Rockchip_v2_5.1.1\ADBDriver");
                        if (!Directory.Exists(localAdbInfDir)) localAdbInfDir = Path.Combine(packRoot, @"MediaTek_v6_OPPO\Adb\Win10");
                        if (Directory.Exists(localAdbInfDir) && await InstallInfSubfolderAsync(localAdbInfDir, is64, logger, "Android USB INF (Local)") > 0)
                            okInf = true;
                    }

                    // 2) Google Platform Tools (adb.exe / fastboot.exe -> C:\platform-tools + PATH)
                    if (online && (!okAdb || forceReinstall))
                    {
                        if (await InstallGooglePlatformToolsDirectAsync(logger)) okAdb = true;
                    }
                    if (okInf || okAdb) fixedCount++;
                }
                else if (key == "motorola")
                {
                    logger.Step("Launching Motorola Mobile USB Driver Setup ...");
                    if (!string.IsNullOrEmpty(wg) && online)
                    {
                        string wArgs = "install --id Motorola.MobileDrivers --exact --source winget " + (silentMode ? "--silent" : "--interactive") + " --accept-package-agreements --accept-source-agreements";
                        ProcResult wr = await NativeHelpers.RunProcessAsync(wg, wArgs, 600, logger, "winget Motorola.MobileDrivers", false);
                        if (wr.ExitCode == 0 || wr.ExitCode == 3010 || wr.ExitCode == 2316632161L || wr.ExitCode == 2316632333L) { logger.Ok("Motorola Driver setup finished."); fixedCount++; }
                        else logger.Warn("Motorola Driver winget returned exit " + wr.ExitCode);
                    }
                    else
                    {
                        logger.Warn("Motorola Driver requires internet and winget.");
                    }
                }
                else if (key == "win_usb_svcs")
                {
                    logger.Step("Repairing Windows USB Mode-Switch & PnP Hot-Plug Services ...");
                    await RepairMobileUsbReEnumerationServicesAsync(logger);
                    fixedCount++;
                }
                logger.SetProgress(stepEndPct);
            }

            logger.SetProgress(100);
            return fixedCount;
        }

        // =========================================================================
        // 16. AUTO-UPDATING APPLE ITUNES CHECKER (Prevents "Newer Version Installed")
        // =========================================================================
        public static Version GetInstalledDesktopITunesVersion()
        {
            Version best = new Version(0, 0, 0, 0);
            try
            {
                string[] exes = new string[]
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"iTunes\iTunes.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"iTunes\iTunes.exe")
                };
                foreach (string exe in exes)
                {
                    if (File.Exists(exe))
                    {
                        try
                        {
                            Version v = NativeHelpers.ParseLooseVersion(FileVersionInfo.GetVersionInfo(exe).FileVersion ?? "");
                            if (v > best) best = v;
                        }
                        catch { }
                    }
                }
                RegistryView[] views = Environment.Is64BitOperatingSystem
                    ? new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 }
                    : new RegistryView[] { RegistryView.Default };
                foreach (RegistryView rv in views)
                {
                    try
                    {
                        using (RegistryKey bk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, rv))
                        using (RegistryKey uk = bk.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", false))
                        {
                            if (uk == null) continue;
                            foreach (string sub in uk.GetSubKeyNames())
                            {
                                using (RegistryKey sk = uk.OpenSubKey(sub, false))
                                {
                                    if (sk == null) continue;
                                    string dn = Convert.ToString(sk.GetValue("DisplayName") ?? "");
                                    if (dn.Equals("iTunes", StringComparison.OrdinalIgnoreCase) || dn.StartsWith("iTunes ", StringComparison.OrdinalIgnoreCase))
                                    {
                                        Version v = NativeHelpers.ParseLooseVersion(Convert.ToString(sk.GetValue("DisplayVersion") ?? ""));
                                        if (v > best) best = v;
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return best;
        }

        public static Tuple<string, Version> FindHighestVersionLocalITunes(params string[] dirs)
        {
            string bestPath = "";
            Version bestVer = new Version(0, 0, 0, 0);
            foreach (string dir in dirs)
            {
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) continue;
                try
                {
                    foreach (string f in Directory.EnumerateFiles(dir, "*itunes*.exe", SearchOption.AllDirectories))
                    {
                        try
                        {
                            Version v = NativeHelpers.ParseLooseVersion(FileVersionInfo.GetVersionInfo(f).FileVersion ?? "");
                            if (v.Major == 0) v = NativeHelpers.ParseLooseVersion(Path.GetFileName(f));
                            if (string.IsNullOrEmpty(bestPath) || v > bestVer)
                            {
                                bestPath = f;
                                bestVer = v;
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return Tuple.Create(bestPath, bestVer);
        }

        public static async Task<Tuple<string, Version>> EnsureLatestAppleITunesInstallerAsync(string packRoot, string localDriversDir, bool online, bool is64, AppLogger logger)
        {
            string appDir = AppDomain.CurrentDomain.BaseDirectory;
            Tuple<string, Version> local = FindHighestVersionLocalITunes(
                packRoot,
                localDriversDir,
                Path.Combine(appDir, "Drivers"),
                Path.Combine(appDir, "Installers"));
            string bestPath = local.Item1;
            Version bestVer = local.Item2;
            long localLen = (!string.IsNullOrEmpty(bestPath) && File.Exists(bestPath)) ? new FileInfo(bestPath).Length : 0;

            if (!online) return Tuple.Create(bestPath, bestVer);

            string appleUrl = is64 ? "https://www.apple.com/itunes/download/win64" : "https://www.apple.com/itunes/download/win32";
            long remoteLen = await Task.Run<long>(() =>
            {
                try
                {
                    NativeHelpers.EnableModernTls();
                    System.Net.HttpWebRequest req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(appleUrl);
                    req.Method = "HEAD";
                    req.AllowAutoRedirect = true;
                    req.Timeout = 10000;
                    using (System.Net.HttpWebResponse resp = (System.Net.HttpWebResponse)req.GetResponse())
                    {
                        return resp.ContentLength;
                    }
                }
                catch { return -1L; }
            });

            bool needDownload = string.IsNullOrEmpty(bestPath) || (remoteLen > 0 && localLen != remoteLen);
            if (!needDownload) return Tuple.Create(bestPath, bestVer);

            string tmpFile = Path.Combine(Path.GetTempPath(), "iBogy_iTunes64Setup_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".exe");
            logger.Info(string.IsNullOrEmpty(bestPath)
                ? "Downloading latest official Apple iTunes setup from Apple..."
                : string.Format("Checking Apple for newer iTunes release (local: v{0})...", bestVer));
            if (await OnlinePackageManager.DownloadFileAsync(appleUrl, tmpFile, "", logger, "Apple iTunes Official Setup"))
            {
                Version dlVer = new Version(0, 0, 0, 0);
                try { dlVer = NativeHelpers.ParseLooseVersion(FileVersionInfo.GetVersionInfo(tmpFile).FileVersion ?? ""); } catch { }
                if (dlVer.Major >= 12 && (string.IsNullOrEmpty(bestPath) || dlVer >= bestVer))
                {
                    // Cache updated official iTunes installer into Drivers\Apple_iTunes\ so offline pack stays up to date!
                    string cacheTargetDir = !string.IsNullOrWhiteSpace(localDriversDir) && Directory.Exists(localDriversDir)
                        ? Path.Combine(localDriversDir, "Apple_iTunes")
                        : (Directory.Exists(Path.Combine(appDir, "Drivers")) ? Path.Combine(appDir, @"Drivers\Apple_iTunes") : "");
                    if (!string.IsNullOrEmpty(cacheTargetDir))
                    {
                        try
                        {
                            Directory.CreateDirectory(cacheTargetDir);
                            string cached = Path.Combine(cacheTargetDir, is64 ? "iTunes64Setup.exe" : "iTunesSetup.exe");
                            File.Copy(tmpFile, cached, true);
                            try { File.Delete(tmpFile); } catch { }
                            logger.Ok(string.Format("Saved latest Apple iTunes v{0} to {1}", dlVer, cached));
                            return Tuple.Create(cached, dlVer);
                        }
                        catch { }
                    }
                    return Tuple.Create(tmpFile, dlVer);
                }
                else
                {
                    try { File.Delete(tmpFile); } catch { }
                }
            }
            return Tuple.Create(bestPath, bestVer);
        }

    }
}
