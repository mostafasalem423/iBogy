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
        private static bool _vcAioInstalledThisSession = false;

        internal static void ResetSessionInstallFlags()
        {
            _vcAioInstalledThisSession = false;
            OnlinePackageManager.ResetInstalledAppsCache();
        }

        private static void EnsureUsersModifyDir(string dir)
        {
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            try
            {
                SecurityIdentifier usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
                DirectorySecurity ds = Directory.GetAccessControl(dir);
                FileSystemAccessRule rule = new FileSystemAccessRule(
                    usersSid,
                    FileSystemRights.Modify,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow);
                ds.AddAccessRule(rule);
                Directory.SetAccessControl(dir, ds);
            }
            catch { }
        }

        public static string GetCanonicalAssistDir()
        {
            string sysRoot = Path.GetPathRoot(Environment.SystemDirectory);
            if (string.IsNullOrWhiteSpace(sysRoot)) sysRoot = "C:\\";
            string primary = Path.Combine(sysRoot, @"iBogy\iBogyAssist");
            try
            {
                EnsureUsersModifyDir(Path.Combine(sysRoot, "iBogy"));
                EnsureUsersModifyDir(primary);
                string probe = Path.Combine(primary, ".ibogy_wtest_" + Process.GetCurrentProcess().Id);
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return primary;
            }
            catch
            {
                string fb = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"iBogy\iBogyAssist");
                try { Directory.CreateDirectory(fb); } catch { }
                return fb;
            }
        }
        // =========================================================================
        // SERVICE HELPERS (Zero false WARN on already-healthy PPL services)
        // =========================================================================
        public static bool TestServiceMatchesMode(string name, string mode)
        {
            try
            {
                using (ServiceController sc = new ServiceController(name))
                {
                    ServiceStartMode st = sc.StartType;
                    if (mode == "Disabled") return st == ServiceStartMode.Disabled;
                    if (mode == "Manual") return st == ServiceStartMode.Manual;
                    if (mode == "Auto" || mode == "Delayed")
                    {
                        if (st != ServiceStartMode.Automatic) return false;
                        if (mode == "Delayed")
                        {
                            object del = NativeHelpers.GetRegValue(@"HKLM:\SYSTEM\CurrentControlSet\Services\" + name, "DelayedAutostart");
                            return del != null && Convert.ToInt32(del) == 1;
                        }
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static async Task<bool> SetServiceStartupAsync(string name, string mode)
        {
            try
            {
                using (ServiceController sc = new ServiceController(name))
                {
                    ServiceStartMode dummy = sc.StartType;
                }
            }
            catch { return false; }

            if (TestServiceMatchesMode(name, mode)) return true;

            string scMode = "demand";
            if (mode == "Auto") scMode = "auto";
            else if (mode == "Delayed") scMode = "delayed-auto";
            else if (mode == "Disabled") scMode = "disabled";

            ProcResult r = await NativeHelpers.RunProcessAsync("sc.exe", string.Format("config \"{0}\" start= {1}", name, scMode), 15, null, null, true);
            return r.ExitCode == 0;
        }

        public static bool StopServiceSafe(string name)
        {
            try
            {
                using (ServiceController sc = new ServiceController(name))
                {
                    if (sc.Status == ServiceControllerStatus.Stopped) return true;
                    sc.Stop();
                    sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20));
                    return true;
                }
            }
            catch { return false; }
        }

        public static bool StartServiceSafe(string name)
        {
            try
            {
                using (ServiceController sc = new ServiceController(name))
                {
                    if (sc.Status == ServiceControllerStatus.Running) return true;
                    sc.Start();
                    sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
                    return true;
                }
            }
            catch { return false; }
        }

        public static Task<bool> StopServiceSafeAsync(string name)
        {
            return Task.Run<bool>(() => StopServiceSafe(name));
        }

        public static Task<bool> StartServiceSafeAsync(string name)
        {
            return Task.Run<bool>(() => StartServiceSafe(name));
        }

        private static Task ExtractZipAsync(string zipPath, string destDir)
        {
            return Task.Run(() => System.IO.Compression.ZipFile.ExtractToDirectory(zipPath, destDir));
        }

        internal static Task<bool> WaitInternetAsync(int timeoutSec)
        {
            return Task.Run<bool>(() => NativeHelpers.WaitInternet(timeoutSec));
        }

        internal static bool IsAppxInstalledByPrefix(string pkgPrefix, out Version highestVer)
        {
            highestVer = new Version(0, 0, 0, 0);
            bool found = false;
            try
            {
                RegistryView view = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default;
                Tuple<RegistryHive, string>[] roots = new Tuple<RegistryHive, string>[]
                {
                    Tuple.Create(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Applications"),
                    Tuple.Create(RegistryHive.CurrentUser, @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages")
                };
                foreach (var rootPair in roots)
                {
                    try
                    {
                        using (RegistryKey baseKey = RegistryKey.OpenBaseKey(rootPair.Item1, rootPair.Item1 == RegistryHive.LocalMachine ? view : RegistryView.Default))
                        using (RegistryKey k = baseKey.OpenSubKey(rootPair.Item2, false))
                        {
                            if (k == null) continue;
                            foreach (string sub in k.GetSubKeyNames())
                            {
                                if (sub.StartsWith(pkgPrefix, StringComparison.OrdinalIgnoreCase))
                                {
                                    found = true;
                                    string[] parts = sub.Split('_');
                                    if (parts.Length >= 2)
                                    {
                                        Version v = NativeHelpers.ParseLooseVersion(parts[1]);
                                        if (v > highestVer) highestVer = v;
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return found;
        }

        private static Task<bool> IsMicrosoftStoreITunesInstalledAsync()
        {
            Version dummy;
            bool found = IsAppxInstalledByPrefix("AppleInc.iTunes_", out dummy);
            return Task.FromResult(found);
        }

        private static async Task<bool> RemoveMicrosoftStoreITunesAsync(AppLogger logger)
        {
            try
            {
                if (!await IsMicrosoftStoreITunesInstalledAsync()) return false;
                if (logger != null)
                {
                    logger.SetStatus("Removing conflicting Microsoft Store iTunes package ...");
                    logger.Info("Detected Microsoft Store iTunes (AppleInc.iTunes) which blocks Desktop iTunes & Apple Mobile Device Service — removing Store package cleanly...");
                }
                await NativeHelpers.RunPowerShellAsync(
                    "Get-AppxPackage -AllUsers -Name 'AppleInc.iTunes' -ErrorAction SilentlyContinue | ForEach-Object { try { Remove-AppxPackage -Package $_.PackageFullName -AllUsers -ErrorAction SilentlyContinue } catch {}; try { Remove-AppxPackage -Package $_.PackageFullName -ErrorAction SilentlyContinue } catch {} }; " +
                    "Get-AppxPackage -Name 'AppleInc.iTunes' -ErrorAction SilentlyContinue | ForEach-Object { try { Remove-AppxPackage -Package $_.PackageFullName -ErrorAction SilentlyContinue } catch {} }",
                    60, logger, "Removing Store iTunes");
                bool stillThere = await IsMicrosoftStoreITunesInstalledAsync();
                if (!stillThere && logger != null)
                    logger.Ok("Microsoft Store iTunes removed cleanly — Desktop iTunes & Apple Mobile Device Service can now install & run properly.");
                return !stillThere;
            }
            catch { return false; }
        }

        private class WinUpdateTempSnapshot
        {
            public bool HadNoAutoUpdate = false;
            public int PrevNoAutoUpdate = 0;
            public bool BitsWasDisabled = false;
            public bool WuWasDisabled = false;
        }

        private static async Task<WinUpdateTempSnapshot> EnsureWinUpdateTempAvailableAsync()
        {
            WinUpdateTempSnapshot snap = new WinUpdateTempSnapshot();
            try
            {
                string auPol = @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU";
                object prev = NativeHelpers.GetRegValue(auPol, "NoAutoUpdate");
                if (prev != null)
                {
                    snap.HadNoAutoUpdate = true;
                    try { snap.PrevNoAutoUpdate = Convert.ToInt32(prev); } catch { }
                    NativeHelpers.RemoveRegValue(auPol, "NoAutoUpdate");
                }
                string[] svcs = new string[] { "BITS", "wuauserv" };
                foreach (string s in svcs)
                {
                    try
                    {
                        bool wasDis = false;
                        using (ServiceController sc = new ServiceController(s))
                        {
                            wasDis = (sc.StartType == ServiceStartMode.Disabled);
                        }
                        if (wasDis)
                        {
                            if (s == "BITS") snap.BitsWasDisabled = true;
                            else snap.WuWasDisabled = true;
                            await SetServiceStartupAsync(s, "Manual");
                        }
                        await StartServiceSafeAsync(s);
                    }
                    catch { }
                }
            }
            catch { }
            return snap;
        }

        private static async Task RestoreWinUpdateTempStateAsync(WinUpdateTempSnapshot snap)
        {
            if (snap == null) return;
            try
            {
                if (snap.HadNoAutoUpdate)
                    NativeHelpers.SetRegDword(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate", snap.PrevNoAutoUpdate);
                if (snap.WuWasDisabled)
                {
                    await StopServiceSafeAsync("wuauserv");
                    await SetServiceStartupAsync("wuauserv", "Disabled");
                }
                if (snap.BitsWasDisabled)
                {
                    await StopServiceSafeAsync("BITS");
                    await SetServiceStartupAsync("BITS", "Disabled");
                }
            }
            catch { }
        }

        // =========================================================================
        // PRE-FLIGHT: .NET 3.5
        // =========================================================================
        public static Task ConfirmNetFx3Async(AppLogger logger)
        {
            return ConfirmNetFx3Async(logger, AppDomain.CurrentDomain.BaseDirectory);
        }

        public static async Task ConfirmNetFx3Async(AppLogger logger, string appDir)
        {
            string state = DiagnosticsService.GetNetFx3State();
            if (state == "Enabled")
            {
                logger.Ok(".NET Framework 3.5 (NetFx3) is already enabled.");
                return;
            }
            logger.Warn(".NET Framework 3.5 (NetFx3) is NOT enabled — enabling automatically via DISM...");

            // 1) Check offline SxS CAB sources first (USB/DVD/local sxs folder)
            string sxsDir = null;
            try
            {
                List<string> cands = new List<string>();
                if (!string.IsNullOrWhiteSpace(appDir))
                {
                    cands.Add(Path.Combine(appDir, "sxs"));
                    cands.Add(Path.Combine(appDir, @"Installers\sxs"));
                }
                foreach (DriveInfo di in DriveInfo.GetDrives())
                {
                    try { if (di.IsReady) cands.Add(Path.Combine(di.RootDirectory.FullName, @"sources\sxs")); } catch { }
                }
                foreach (string d in cands)
                {
                    if (Directory.Exists(d) && Directory.GetFiles(d, "*netfx3*.cab", SearchOption.TopDirectoryOnly).Length > 0)
                    {
                        sxsDir = d;
                        break;
                    }
                }
            }
            catch { }

            string dism = Path.Combine(Environment.SystemDirectory, "dism.exe");
            if (!string.IsNullOrEmpty(sxsDir))
            {
                logger.Info("Found offline .NET 3.5 source: " + sxsDir);
                ProcResult ro = await NativeHelpers.RunProcessAsync(
                    dism,
                    string.Format("/Online /Enable-Feature /FeatureName:NetFx3 /All /LimitAccess /Source:\"{0}\" /NoRestart", sxsDir),
                    1200, logger, "Enabling .NET 3.5 (Offline SxS)", true);
                if (ro.ExitCode == 0 || ro.ExitCode == 3010 || DiagnosticsService.GetNetFx3State() == "Enabled")
                {
                    logger.Ok(".NET Framework 3.5 enabled successfully (offline SxS).");
                    logger.AddResult(".NET Framework 3.5", "OK", "Enabled (Offline SxS)");
                    return;
                }
            }

            // 2) Online fallback via Windows Update
            WinUpdateTempSnapshot wuSnap = await EnsureWinUpdateTempAvailableAsync();
            try
            {
                ProcResult r = await NativeHelpers.RunProcessAsync(
                    dism,
                    "/Online /Enable-Feature /FeatureName:NetFx3 /All /NoRestart",
                    2400, logger, "Enabling .NET 3.5 (DISM)", true);
                if (r.ExitCode == 0 || r.ExitCode == 3010 || DiagnosticsService.GetNetFx3State() == "Enabled")
                {
                    logger.Ok(".NET Framework 3.5 enabled successfully.");
                    logger.AddResult(".NET Framework 3.5", "OK", "Enabled");
                }
                else
                {
                    logger.Warn(".NET Framework 3.5 could not be enabled (DISM exit " + r.ExitCode + "). Continuing.");
                    logger.AddResult(".NET Framework 3.5", "WARN", "DISM exit " + r.ExitCode);
                }
            }
            catch (Exception ex)
            {
                logger.Warn(".NET 3.5 check warning: " + ex.Message);
            }
            await RestoreWinUpdateTempStateAsync(wuSnap);
        }

        // =========================================================================
        // 1. RESTORE POINT
        // =========================================================================
        public static async Task CreateRestorePointAsync(AppLogger logger)
        {
            logger.SetStatus("Creating system restore point ...");
            string drive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            uint ret = 1u;
            string errMsg = "";
            await Task.Run(() =>
            {
                try
                {
                    using (ManagementClass mc = new ManagementClass(new ManagementScope(@"\\.\root\default"), new ManagementPath("SystemRestore"), null))
                    {
                        try
                        {
                            ManagementBaseObject enParams = mc.GetMethodParameters("Enable");
                            enParams["Drive"] = drive;
                            mc.InvokeMethod("Enable", enParams, null);
                        }
                        catch { }
                        ManagementBaseObject inParams = mc.GetMethodParameters("CreateRestorePoint");
                        inParams["Description"] = "iBogy_Optimizer_by_BOGY";
                        inParams["RestorePointType"] = 12; // MODIFY_SETTINGS
                        inParams["EventType"] = 100;       // BEGIN_SYSTEM_CHANGE
                        ManagementBaseObject outParams = mc.InvokeMethod("CreateRestorePoint", inParams, null);
                        if (outParams != null && outParams["ReturnValue"] != null)
                            ret = Convert.ToUInt32(outParams["ReturnValue"]);
                    }
                }
                catch (Exception ex) { errMsg = ex.Message; }
            });
            if (ret == 0u)
            {
                logger.Ok("System restore point created.");
                logger.AddResult("Restore point", "OK", "Created");
            }
            else
            {
                logger.Warn("Restore point not created (24h limit or System Protection disabled)" + (string.IsNullOrEmpty(errMsg) ? "." : (": " + errMsg)));
                logger.AddResult("Restore point", "WARN", "Skipped / 24h limit");
            }
        }

        // =========================================================================
        // 2. REPAIR BROKEN SERVICES (LTSC / MODDED WIN) + WINGET BOOTSTRAP
        // =========================================================================
        public static async Task<string> BootstrapWingetIfMissingAsync(string localDir, SystemProfile sp, AppLogger logger)
        {
            string wg = NativeHelpers.GetWingetPath();
            if (!string.IsNullOrEmpty(wg)) return wg;

            logger.Warn("winget is missing (common on Windows 10 LTSC / stripped builds) - bootstrapping...");
            logger.SetStatus("Bootstrapping winget (App Installer) for LTSC ...");

            // 1) Local offline msixbundle in Installers\
            if (!string.IsNullOrWhiteSpace(localDir) && Directory.Exists(localDir))
            {
                foreach (string f in Directory.GetFiles(localDir))
                {
                    string fn = Path.GetFileName(f);
                    if (Regex.IsMatch(fn, @"DesktopAppInstaller|winget", RegexOptions.IgnoreCase)
                        && Regex.IsMatch(Path.GetExtension(f), @"^\.(msixbundle|appxbundle)$", RegexOptions.IgnoreCase))
                    {
                        logger.Info("Installing local winget bundle: " + fn);
                        ProcResult pr = await NativeHelpers.RunPowerShellAsync("Add-AppxPackage -Path '" + f.Replace("'", "''") + "' -ErrorAction Stop", 300, logger, "Installing local winget");
                        wg = NativeHelpers.GetWingetPath();
                        if (!string.IsNullOrEmpty(wg))
                        {
                            logger.Ok("winget installed from local folder.");
                            logger.AddResult("Bootstrap winget (LTSC)", "OK", "Installed from local folder");
                            return wg;
                        }
                    }
                }
            }

            if (!await WaitInternetAsync(10))
            {
                logger.Warn("Offline: cannot download winget App Installer for LTSC.");
                logger.AddResult("Bootstrap winget (LTSC)", "SKIP", "Offline");
                return null;
            }

            // Ensure AppXSvc is enabled first
            try { await SetServiceStartupAsync("AppXSvc", "Manual"); await StartServiceSafeAsync("AppXSvc"); } catch { }

            string tmpDir = Path.Combine(Path.GetTempPath(), "iBogy_wg_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpDir);
            try
            {
                string arch = sp.Is64BitOS ? "x64" : "x86";
                string vcFile = Path.Combine(tmpDir, "Microsoft.VCLibs." + arch + ".14.00.Desktop.appx");
                if (await OnlinePackageManager.DownloadFileAsync("https://aka.ms/Microsoft.VCLibs." + arch + ".14.00.Desktop.appx", vcFile, "", logger, "VCLibs"))
                {
                    await NativeHelpers.RunPowerShellAsync("try { Add-AppxPackage -Path '" + vcFile.Replace("'", "''") + "' -ErrorAction Stop } catch {}", 120, logger, "Installing VCLibs");
                }

                string xamlZip = Path.Combine(tmpDir, "Microsoft.UI.Xaml.2.8.6.zip");
                string xamlDir = Path.Combine(tmpDir, "xaml");
                if (await OnlinePackageManager.DownloadFileAsync("https://www.nuget.org/api/v2/package/Microsoft.UI.Xaml/2.8.6", xamlZip, "", logger, "Microsoft.UI.Xaml 2.8"))
                {
                    try
                    {
                        await ExtractZipAsync(xamlZip, xamlDir);
                        string relDir = Path.Combine(xamlDir, @"tools\AppX\" + arch + @"\Release");
                        if (Directory.Exists(relDir))
                        {
                            string[] appxs = Directory.GetFiles(relDir, "*.appx");
                            if (appxs.Length > 0)
                                await NativeHelpers.RunPowerShellAsync("try { Add-AppxPackage -Path '" + appxs[0].Replace("'", "''") + "' -ErrorAction Stop } catch {}", 120, logger, "Installing UI.Xaml");
                        }
                    }
                    catch { }
                }

                string bundle = Path.Combine(tmpDir, "Microsoft.DesktopAppInstaller.msixbundle");
                if (await OnlinePackageManager.DownloadFileAsync("https://aka.ms/getwinget", bundle, "", logger, "winget App Installer"))
                {
                    await NativeHelpers.RunPowerShellAsync("Add-AppxPackage -Path '" + bundle.Replace("'", "''") + "' -ErrorAction Stop", 300, logger, "Installing winget");
                    await Task.Delay(2000);
                    wg = NativeHelpers.GetWingetPath();
                    if (!string.IsNullOrEmpty(wg))
                    {
                        logger.Ok("winget installed successfully (" + wg + ").");
                        logger.AddResult("Bootstrap winget (LTSC)", "OK", "Installed via Microsoft official package");
                        return wg;
                    }
                }
                logger.Warn("winget bootstrap completed but winget.exe not yet visible (relogin/restart may be needed).");
                logger.AddResult("Bootstrap winget (LTSC)", "WARN", "Relogin/restart may be required");
            }
            catch (Exception ex)
            {
                logger.Warn("winget bootstrap failed: " + ex.Message);
                logger.AddResult("Bootstrap winget (LTSC)", "WARN", ex.Message);
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
            return null;
        }

        // =========================================================================
        // 2B. RESET FORCED WINDOWS POLICIES (CLEAR "MANAGED BY YOUR ORGANIZATION")
        // =========================================================================
        public static Task ResetForcedWindowsPoliciesAsync(AppLogger logger)
        {
            return Task.Run(() =>
            {
                logger.SetStatus("Checking & resetting forced Windows policies ...");
                if (DiagnosticsService.IsDomainJoined())
                {
                    logger.Info("Active Directory domain-joined PC detected - skipping policy reset to preserve corporate GPOs.");
                    logger.AddResult("Reset Forced Policies", "SKIP", "Domain-joined PC");
                    logger.SetSubProgress(1.0);
                    return;
                }

                string[] policyKeys = new string[]
                {
                    // Notifications, CloudContent, Telemetry & Privacy banners
                    @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\CurrentVersion\PushNotifications",
                    @"HKCU:\Software\Policies\Microsoft\Windows\CurrentVersion\PushNotifications",
                    @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent",
                    @"HKCU:\Software\Policies\Microsoft\Windows\CloudContent",
                    @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection",
                    @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy",
                    @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\Personalization",
                    @"HKCU:\Software\Policies\Microsoft\Windows\Personalization",
                    @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\SettingSync",
                    @"HKCU:\Software\Policies\Microsoft\Windows\SettingSync",
                    @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\Backup",
                    @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\OneDrive",
                    @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Search",
                    // System, Explorer, Store, Update & Security restriction locks
                    @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate",
                    @"HKCU:\Software\Policies\Microsoft\Windows\WindowsUpdate",
                    @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\System",
                    @"HKCU:\Software\Policies\Microsoft\Windows\System",
                    @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\Explorer",
                    @"HKCU:\Software\Policies\Microsoft\Windows\Explorer",
                    @"HKLM:\SOFTWARE\Policies\Microsoft\WindowsStore",
                    @"HKCU:\Software\Policies\Microsoft\WindowsStore",
                    @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\Installer",
                    @"HKCU:\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer",
                    @"HKCU:\Software\Microsoft\Windows\CurrentVersion\Policies\System",
                    @"HKCU:\Software\Microsoft\Windows\CurrentVersion\Policies\ActiveDesktop",
                    @"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer"
                };

                int cleared = 0;
                for (int i = 0; i < policyKeys.Length; i++)
                {
                    if (NativeHelpers.DeleteRegKeyTreeSafe(policyKeys[i]))
                    {
                        cleared++;
                        logger.Ok("  Cleared forced policy key: " + policyKeys[i]);
                    }
                    logger.SetSubProgress(0.1 + 0.8 * ((double)(i + 1) / policyKeys.Length));
                }

                NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "DisableTaskMgr");
                NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "DisableRegistryTools");

                NativeHelpers.BroadcastSettingChange();
                if (cleared > 0)
                {
                    logger.Ok(string.Format("Reset {0} forced Windows policy key(s) back to clean stock Windows defaults (personal files & preferences untouched).", cleared));
                    logger.AddResult("Reset Forced Policies", "OK", string.Format("Cleared {0} policy key(s)", cleared));
                }
                else
                {
                    logger.Ok("No forced Windows policy locks found (already clean stock defaults).");
                    logger.AddResult("Reset Forced Policies", "OK", "Already clean stock");
                }
                logger.SetSubProgress(1.0);
            });
        }

        public static Task RepairBrokenServicesAsync(string installDir, SystemProfile sp, AppLogger logger)
        {
            return RepairBrokenServicesAsync(installDir, "", sp, logger, false);
        }

        public static async Task RepairBrokenServicesAsync(string installDir, string driveInstallersUrl, SystemProfile sp, AppLogger logger, bool includeStoreRepair)
        {
            logger.SetStatus("Repairing disabled / broken Windows services (LTSC / Modded Win) ...");

            // 1) Clear restrictive policies left by lite/modded ISOs
            try
            {
                NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\Installer", "DisableMSI");
                NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\System", "DisableCMD");
                NativeHelpers.RemoveRegValue(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Policies\System", "DisableRegistryTools");
                NativeHelpers.RemoveRegValue(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Policies\System", "DisableTaskMgr");
                NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Policies\Microsoft\WindowsStore", "RemoveWindowsStore");
                logger.Ok("Checked and cleared restrictive installer/system policies (if any).");
                logger.AddResult("Clear broken ISO policies", "OK", "Verified / cleared");
            }
            catch (Exception ex)
            {
                logger.Warn("Policy cleanup warning: " + ex.Message);
            }
            logger.SetSubProgress(0.15);

            // 2) Restore disabled core services (never breaks already-healthy services)
            Dictionary<string, string> core = new Dictionary<string, string>();
            core["msiserver"] = "Manual";
            core["TrustedInstaller"] = "Manual";
            core["AppXSvc"] = "Manual";
            core["InstallService"] = "Manual";
            core["ClipSVC"] = "Manual";
            core["LicenseManager"] = "Manual";
            core["CryptSvc"] = "Auto";
            core["wuauserv"] = "Manual";
            core["BITS"] = "Manual";
            core["UsoSvc"] = "Delayed";
            core["Dnscache"] = "Auto";
            core["NlaSvc"] = "Auto";
            core["netprofm"] = "Manual";
            core["Dhcp"] = "Auto";
            core["LanmanWorkstation"] = "Auto";
            core["w32time"] = "Manual";
            core["Audiosrv"] = "Auto";
            core["AudioEndpointBuilder"] = "Auto";
            core["Spooler"] = "Auto";
            core["PlugPlay"] = "Manual";
            core["DeviceInstall"] = "Manual";
            core["DsmSvc"] = "Manual";
            core["DeviceAssociationService"] = "Manual";
            core["ShellHWDetection"] = "Auto";
            core["WudfSvc"] = "Manual";
            core["BthServ"] = "Manual";
            core["EventLog"] = "Auto";
            core["Schedule"] = "Auto";
            core["Themes"] = "Auto";
            core["SystemEventsBroker"] = "Auto";
            core["TimeBrokerSvc"] = "Manual";
            core["CoreMessagingRegistrar"] = "Auto";
            core["StateRepository"] = "Manual";
            core["TokenBroker"] = "Manual";
            core["wlidsvc"] = "Manual";
            core["BFE"] = "Auto";
            core["mpssvc"] = "Auto";

            int repaired = 0, alreadyOk = 0, warnCnt = 0, idx = 0;
            foreach (KeyValuePair<string, string> kv in core)
            {
                idx++;
                try
                {
                    ServiceStartMode cur;
                    using (ServiceController sc = new ServiceController(kv.Key)) { cur = sc.StartType; }

                    if (cur != ServiceStartMode.Disabled)
                    {
                        alreadyOk++;
                    }
                    else
                    {
                        if (await SetServiceStartupAsync(kv.Key, kv.Value))
                        {
                            logger.Ok(string.Format("  Repaired disabled service '{0}' -> {1}.", kv.Key, kv.Value));
                            repaired++;
                            if (kv.Value == "Auto") await StartServiceSafeAsync(kv.Key);
                        }
                        else
                        {
                            try
                            {
                                int regVal = (kv.Value == "Auto" || kv.Value == "Delayed") ? 2 : 3;
                                NativeHelpers.SetRegDword(@"HKLM:\SYSTEM\CurrentControlSet\Services\" + kv.Key, "Start", regVal);
                                logger.Ok(string.Format("  Repaired '{0}' -> {1} (registry; restart applies).", kv.Key, kv.Value));
                                repaired++;
                            }
                            catch
                            {
                                logger.Warn("  Service '" + kv.Key + "' is Disabled and protected.");
                                warnCnt++;
                            }
                        }
                    }
                }
                catch { }
                logger.SetSubProgress(0.15 + 0.65 * ((double)idx / core.Count));
            }

            logger.Ok(string.Format("Core services check done: {0} repaired, {1} already healthy, {2} protected.", repaired, alreadyOk, warnCnt));
            logger.AddResult("Repair core services (LTSC/Modded)", (warnCnt > 0 && repaired == 0) ? "WARN" : "OK", string.Format("Repaired: {0}, Already OK: {1}", repaired, alreadyOk));

            logger.SetSubProgress(0.80);
            await ResetForcedWindowsPoliciesAsync(logger);

            logger.SetSubProgress(0.86);
            await EnsureTestModeOffAsync(logger);

            logger.SetSubProgress(0.91);
            if (string.IsNullOrEmpty(NativeHelpers.GetWingetPath()))
                await BootstrapWingetIfMissingAsync(installDir, sp, logger);

            if (includeStoreRepair && !DiagnosticsService.IsMicrosoftStoreInstalled())
            {
                logger.Info("Microsoft Store missing on Custom/LTSC Windows - installing/repairing automatically...");
                await InstallOrRepairMicrosoftStoreAsync(installDir, driveInstallersUrl, sp, logger);
            }
            logger.SetSubProgress(1.0);
        }

        // =========================================================================
        // 3. MANDATORY WIN11 UI + START MENU RECS OFF (WIDGETS UNTOUCHED) + POWER
        // =========================================================================
        public static void DisableStartMenuRecommendations(SystemProfile sp, AppLogger logger)
        {
            try
            {
                string adv = @"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
                string exp = @"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer";
                // Keep File Explorer Home -> Frequent Folders & Recent toggle intact without overwriting user's Start_TrackDocs preference
                NativeHelpers.SetRegDword(exp, "ShowRecent", 1);
                NativeHelpers.SetRegDword(exp, "ShowFrequent", 1);

                // Hide Start Menu tips / recommendations / cloud ads (preserves user Start Menu layout, File Explorer Recent Files, Default Apps & Widgets)
                NativeHelpers.SetRegDword(adv, "Start_IrisRecommendations", 0);

                string cdm = @"HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                NativeHelpers.SetRegDword(cdm, "SystemPaneSuggestionsEnabled", 0);
                NativeHelpers.SetRegDword(cdm, "SubscribedContent-338388Enabled", 0);

                logger.Ok("Start Menu ads/recommendations disabled (File Explorer Recent Files & Widgets preserved ON).");
                logger.AddResult("Start Menu recommendations", "OK", "Disabled (Recent Files & Widgets ON)");
            }
            catch (Exception ex)
            {
                logger.Warn("Start Menu recommendations tweak failed: " + ex.Message);
                logger.AddResult("Start Menu recommendations", "WARN", ex.Message);
            }
        }

        public static Task ApplyWin11MandatoryTweaksAsync(SystemProfile sp, AppLogger logger)
        {
            return Task.Run(() =>
            {
                if (!sp.IsWin11) return;
                logger.SetStatus("Applying mandatory Windows 11 UI tweaks (Classic Right-Click & Clock Seconds) ...");
                try
                {
                    Registry.SetValue(@"HKEY_CURRENT_USER\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "", "");
                    logger.Ok("Windows 11 classic right-click context menu enabled (mandatory on Win11).");
                    logger.AddResult("Win11 Classic Context Menu (Mandatory)", "OK", "Enabled");
                }
                catch (Exception ex)
                {
                    logger.Warn("Win11 Classic Context Menu failed: " + ex.Message);
                    logger.AddResult("Win11 Classic Context Menu (Mandatory)", "WARN", ex.Message);
                }
                logger.SetSubProgress(0.4);

                try
                {
                    string adv = @"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
                    NativeHelpers.SetRegDword(adv, "ShowSecondsInSystemClock", 1);
                    NativeHelpers.SetRegDword(adv, "ShowSystrayDateTimeValueName", 1);
                    NativeHelpers.SetRegDword(adv, "ShowClockInNotificationCenter", 1);
                    logger.Ok("Windows 11 taskbar clock seconds enabled (mandatory on Win11).");
                    logger.AddResult("Win11 Clock Seconds (Mandatory)", "OK", "Enabled");
                }
                catch (Exception ex)
                {
                    logger.Warn("Win11 Clock Seconds failed: " + ex.Message);
                    logger.AddResult("Win11 Clock Seconds (Mandatory)", "WARN", ex.Message);
                }
                logger.SetSubProgress(0.7);

                DisableStartMenuRecommendations(sp, logger);
                NativeHelpers.BroadcastSettingChange();
                NativeHelpers.NotifyShellAssociationRefresh();
                logger.Info("Win11 shell tweaks queued (Explorer refreshes once after setup completes).");
                logger.SetSubProgress(1.0);
            });
        }

        public static async Task ApplyDesktopPowerAndStartTweaksAsync(SystemProfile sp, AppLogger logger)
        {
            logger.SetStatus("Applying Start Menu & Desktop Power tweaks ...");
            if (!sp.IsWin11) DisableStartMenuRecommendations(sp, logger);
            logger.SetSubProgress(0.4);

            if (sp.IsLaptop)
            {
                logger.Info("Laptop / battery device detected - skipping Ultimate Performance power plan (Desktop only).");
                logger.AddResult("Ultimate Performance (Desktop only)", "SKIP", "Laptop detected");
                logger.SetSubProgress(1.0);
                return;
            }

            try
            {
                string ultGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";
                string guid = null;
                HashSet<string> listedGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                // 1) Query powercfg /list FIRST to see which power schemes are actually visible/activatable
                //    (Windows 10/11 Pro/Home keeps template e9a42b02-... hidden in Registry until duplicated;
                //     calling /setactive on the hidden template fails unless it is in powercfg /list!)
                ProcResult listR = await NativeHelpers.RunProcessAsync("powercfg.exe", "/list", 15, null, null, true);
                foreach (string line in listR.StdOut.Split('\n'))
                {
                    Match m = Regex.Match(line, @"[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}");
                    if (!m.Success) continue;
                    listedGuids.Add(m.Value);

                    if (guid == null && (line.IndexOf("Ultimate Performance", StringComparison.OrdinalIgnoreCase) >= 0
                        || line.IndexOf("الأداء الفائق", StringComparison.OrdinalIgnoreCase) >= 0
                        || string.Equals(m.Value, ultGuid, StringComparison.OrdinalIgnoreCase)))
                    {
                        guid = m.Value;
                    }
                }

                // 2) Language-independent registry check across ONLY visible/listed schemes
                //    (prevents creating duplicate plans on localized Windows while ignoring the un-activatable hidden template)
                if (string.IsNullOrEmpty(guid) && listedGuids.Count > 0)
                {
                    try
                    {
                        RegistryView view = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default;
                        using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                        using (RegistryKey schemes = root.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes", false))
                        {
                            if (schemes != null)
                            {
                                foreach (string sub in schemes.GetSubKeyNames())
                                {
                                    if (!listedGuids.Contains(sub)) continue;
                                    if (string.Equals(sub, ultGuid, StringComparison.OrdinalIgnoreCase)) { guid = sub; break; }
                                    using (RegistryKey sk = schemes.OpenSubKey(sub, false))
                                    {
                                        if (sk == null) continue;
                                        string fn = Convert.ToString(sk.GetValue("FriendlyName") ?? "");
                                        if (fn.IndexOf("powrprof.dll,-19", StringComparison.OrdinalIgnoreCase) >= 0
                                            || fn.IndexOf("Ultimate Performance", StringComparison.OrdinalIgnoreCase) >= 0
                                            || fn.IndexOf("الأداء الفائق", StringComparison.OrdinalIgnoreCase) >= 0)
                                        {
                                            guid = sub;
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }

                // 3) If no visible Ultimate Performance plan exists yet, duplicate Microsoft's built-in template
                if (string.IsNullOrEmpty(guid))
                {
                    ProcResult dup = await NativeHelpers.RunProcessAsync("powercfg.exe", "/duplicatescheme " + ultGuid, 15, null, null, true);
                    Match m = Regex.Match(dup.StdOut, @"[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}");
                    if (m.Success) guid = m.Value;
                }

                if (!string.IsNullOrEmpty(guid))
                {
                    ProcResult act = await NativeHelpers.RunProcessAsync("powercfg.exe", "/setactive " + guid, 15, null, null, true);
                    if (act.ExitCode != 0 && !string.Equals(guid, ultGuid, StringComparison.OrdinalIgnoreCase))
                    {
                        // Recovery attempt in case an existing custom/duplicated scheme was corrupted
                        ProcResult dup2 = await NativeHelpers.RunProcessAsync("powercfg.exe", "/duplicatescheme " + ultGuid, 15, null, null, true);
                        Match m2 = Regex.Match(dup2.StdOut, @"[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}");
                        if (m2.Success)
                        {
                            guid = m2.Value;
                            act = await NativeHelpers.RunProcessAsync("powercfg.exe", "/setactive " + guid, 15, null, null, true);
                        }
                    }
                    if (act.ExitCode == 0)
                    {
                        logger.Ok("Desktop detected - Ultimate Performance power plan enabled (" + guid + ").");
                        logger.AddResult("Ultimate Performance (Desktop only)", "OK", "Active (" + guid + ")");
                        await Task.Run(() => NativeHelpers.BroadcastSettingChange());
                        logger.SetSubProgress(1.0);
                        return;
                    }
                }
                ProcResult hp = await NativeHelpers.RunProcessAsync("powercfg.exe", "/setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", 15, null, null, true);
                if (hp.ExitCode == 0)
                {
                    logger.Warn("Ultimate Performance unavailable - enabled High Performance fallback.");
                    logger.AddResult("Ultimate Performance (Desktop only)", "WARN", "Fallback to High Performance");
                }
                else
                {
                    logger.Warn("Could not activate Ultimate Performance power plan (Modern Standby restriction).");
                    logger.AddResult("Ultimate Performance (Desktop only)", "WARN", "Unavailable");
                }
            }
            catch (Exception ex)
            {
                logger.Warn("Power plan error: " + ex.Message);
                logger.AddResult("Ultimate Performance (Desktop only)", "WARN", ex.Message);
            }
            await Task.Run(() => NativeHelpers.BroadcastSettingChange());
            logger.SetSubProgress(1.0);
        }

        // =========================================================================
        // 3B. RESTORE CLASSIC START MENU LIST (NO CATEGORY SQUARES / NO ADS)
        // =========================================================================
        public static async Task ApplyClassicStartMenuListAsync(AppLogger logger)
        {
            logger.SetStatus("Restoring clean Start Menu List layout (Pinned + A-Z List, no ads) ...");
            await Task.Run(() =>
            {
                try
                {
                    string startKey = @"HKCU:\Software\Microsoft\Windows\CurrentVersion\Start";
                    NativeHelpers.SetRegDword(startKey, "AllAppsViewMode", 2);   // 2 = Alphabetical A-Z List (0 = Category squares, 1 = Grid, 2 = List!)
                    NativeHelpers.SetRegDword(startKey, "ShowRecentList", 0);    // Hide Recently Added clutter
                    NativeHelpers.SetRegDword(startKey, "ShowFrequentList", 0);  // Hide Most Used clutter (keeps Pinned + All Apps A-Z list)

                    string adv = @"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
                    NativeHelpers.SetRegDword(adv, "Start_Layout", 1);               // More Pins
                    NativeHelpers.SetRegDword(adv, "Start_IrisRecommendations", 0);  // No Microsoft Start ads / tips
                    NativeHelpers.SetRegDword(adv, "Start_AccountNotifications", 0); // No account nag badges
                    NativeHelpers.SetRegDword(adv, "Start_TrackDocs", 1);            // Keep File Explorer Home -> Recent Files working (Win11 links both!)
                    NativeHelpers.SetRegDword(adv, "Start_TrackProgs", 0);           // Hide Most Used apps clutter

                    string cdm = @"HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    NativeHelpers.SetRegDword(cdm, "SystemPaneSuggestionsEnabled", 0);
                    NativeHelpers.SetRegDword(cdm, "SubscribedContent-338388Enabled", 0);
                    NativeHelpers.SetRegDword(cdm, "SubscribedContent-338389Enabled", 0);
                    NativeHelpers.SetRegDword(cdm, "SubscribedContent-353694Enabled", 0);
                    NativeHelpers.SetRegDword(cdm, "SubscribedContent-353696Enabled", 0);
                    NativeHelpers.SetRegDword(cdm, "SilentInstalledAppsEnabled", 0);

                    foreach (Process p in Process.GetProcessesByName("StartMenuExperienceHost"))
                    {
                        using (p) { try { p.Kill(); } catch { } }
                    }
                    NativeHelpers.BroadcastSettingChange();
                    logger.Ok("Start Menu set to clean A-Z List view (Pinned + All Apps List, Category squares & ads disabled).");
                    logger.AddResult("Classic Start Menu List", "OK", "A-Z List + No Ads");
                }
                catch (Exception ex)
                {
                    logger.Warn("Classic Start Menu layout warning: " + ex.Message);
                    logger.AddResult("Classic Start Menu List", "WARN", ex.Message);
                }
            });
            logger.SetSubProgress(1.0);
        }

        // =========================================================================
        // 3C. RESTORE CLASSIC VOLUME MIXER (WIN7/10 NATIVE + WIN11 CONTEXT SHORTCUT)
        // =========================================================================
        public static Task ApplyClassicVolumeMixerAsync(SystemProfile sp, AppLogger logger)
        {
            return Task.Run(() =>
            {
                logger.SetStatus("Restoring Classic Volume Mixer (Win7/10 style) ...");
                try
                {
                    NativeHelpers.SetRegDword(@"HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\MTCUVC", "EnableMtcUvc", 0);

                    if (sp != null && sp.IsWin11)
                    {
                        string sndVol = Path.Combine(Environment.SystemDirectory, "SndVol.exe");
                        string shellKey = @"HKCU:\Software\Classes\Directory\Background\shell\iBogyClassicVolumeMixer";
                        NativeHelpers.SetRegString(shellKey, "", "Classic Volume Mixer");
                        NativeHelpers.SetRegString(shellKey, "Icon", sndVol + ",0");
                        NativeHelpers.SetRegString(shellKey + @"\command", "", "\"" + sndVol + "\"");
                        NativeHelpers.BroadcastSettingChange();
                        logger.Ok("Classic Volume Mixer configured: EnableMtcUvc=0 applied + added native 'Classic Volume Mixer' (SndVol.exe) to Desktop right-click menu on Windows 11.");
                        logger.AddResult("Classic Volume Mixer", "OK", "Win11 Desktop menu + MTCUVC=0");
                    }
                    else
                    {
                        NativeHelpers.BroadcastSettingChange();
                        logger.Ok("Classic Windows 7/10 Volume Mixer restored on taskbar (EnableMtcUvc=0).");
                        logger.AddResult("Classic Volume Mixer", "OK", "Classic Win7/10 taskbar mixer");
                    }
                }
                catch (Exception ex)
                {
                    logger.Warn("Classic Volume Mixer warning: " + ex.Message);
                    logger.AddResult("Classic Volume Mixer", "WARN", ex.Message);
                }
                logger.SetSubProgress(1.0);
            });
        }

        // =========================================================================
        // 4. OPTIONAL: RENAME SYSTEM DRIVE (C:) TO "iBogy"
        // =========================================================================
        public static async Task RenameSystemDriveAsync(AppLogger logger)
        {
            logger.SetStatus("Renaming system drive (C:) label to iBogy ...");
            string root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            string driveSpec = root.TrimEnd('\\');
            bool needFallback = false;
            try
            {
                DriveInfo di = new DriveInfo(root);
                string oldLabel = "";
                try { oldLabel = di.VolumeLabel; } catch { }
                di.VolumeLabel = "iBogy";
                logger.Ok(string.Format("System drive {0} label changed from '{1}' to 'iBogy'.", driveSpec, string.IsNullOrEmpty(oldLabel) ? "(none)" : oldLabel));
                logger.AddResult("Rename C: drive to iBogy", "OK", "VolumeLabel = iBogy");
            }
            catch
            {
                needFallback = true;
            }
            if (needFallback)
            {
                try
                {
                    ProcResult r = await NativeHelpers.RunProcessAsync("label.exe", driveSpec + " iBogy", 15, null, null, true);
                    if (r.ExitCode == 0)
                    {
                        logger.Ok("System drive " + driveSpec + " renamed to 'iBogy' (via label.exe).");
                        logger.AddResult("Rename C: drive to iBogy", "OK", "VolumeLabel = iBogy");
                    }
                    else
                    {
                        logger.Warn("Could not rename " + driveSpec + " drive (exit " + r.ExitCode + ").");
                        logger.AddResult("Rename C: drive to iBogy", "WARN", "Exit " + r.ExitCode);
                    }
                }
                catch (Exception ex)
                {
                    logger.Warn("Rename C: drive failed: " + ex.Message);
                    logger.AddResult("Rename C: drive to iBogy", "WARN", ex.Message);
                }
            }
        }

        // =========================================================================
        // 5. EGYPT REGION, LANGUAGE, ARABIC (101) & CLOCK + SYNC TIME
        // =========================================================================
        public static async Task SyncTimeNowAsync(AppLogger logger)
        {
            logger.SetStatus("Syncing system clock (NTP) ...");
            try
            {
                NativeHelpers.SetRegDword(@"HKLM:\SYSTEM\CurrentControlSet\Services\tzautoupdate", "Start", 3);
                NativeHelpers.SetRegString(@"HKLM:\SYSTEM\CurrentControlSet\Services\W32Time\Parameters", "Type", "NTP");
                await SetServiceStartupAsync("w32time", "Manual");
                await StartServiceSafeAsync("w32time");
                await NativeHelpers.RunProcessAsync("w32tm.exe", "/config /manualpeerlist:time.windows.com,0x9 /syncfromflags:manual /update", 20, null, null, true);
                ProcResult r = await NativeHelpers.RunProcessAsync("w32tm.exe", "/resync /force", 20, null, null, true);
                if (r.ExitCode == 0)
                {
                    logger.Ok("System time synchronized with time.windows.com.");
                    logger.AddResult("Time sync", "OK", "Synchronized");
                }
                else
                {
                    logger.Warn("Time sync returned " + r.ExitCode + " (will auto-sync when online).");
                    logger.AddResult("Time sync", "WARN", "Exit " + r.ExitCode);
                }
            }
            catch (Exception ex)
            {
                logger.Warn("Time sync failed: " + ex.Message);
                logger.AddResult("Time sync", "WARN", ex.Message);
            }
        }

        public static async Task ApplyEgyptRegionLanguageClockAsync(bool setEgyptClock, bool setNonUnicode, bool addArabicKeyboard, AppLogger logger)
        {
            logger.SetStatus("Configuring Region, Clock & Arabic Legacy Support ...");

            // 1) Time Zone + NTP + Clock + Egypt Country (NEVER changes Windows Display Language or UWP app UI!)
            if (setEgyptClock)
            {
                try
                {
                    await NativeHelpers.RunProcessAsync("tzutil.exe", "/s \"Egypt Standard Time\"", 15, null, null, true);
                    NativeHelpers.SetRegDword(@"HKLM:\SYSTEM\CurrentControlSet\Services\tzautoupdate", "Start", 3);
                    NativeHelpers.SetRegString(@"HKLM:\SYSTEM\CurrentControlSet\Services\W32Time\Parameters", "Type", "NTP");
                    await SetServiceStartupAsync("w32time", "Manual");
                    await StartServiceSafeAsync("w32time");
                    if (await WaitInternetAsync(3))
                    {
                        await NativeHelpers.RunProcessAsync("w32tm.exe", "/config /update", 15, null, null, true);
                        await NativeHelpers.RunProcessAsync("w32tm.exe", "/resync /nowait", 15, null, null, true);
                    }
                    logger.Ok("Time zone set to (UTC+02:00) Cairo + Auto Time & Time Zone enabled.");
                    logger.AddResult("Time zone (Cairo) & NTP", "OK", "Egypt Standard Time");
                }
                catch (Exception ex) { logger.Warn("Time zone setup warning: " + ex.Message); }

                try
                {
                    string adv = @"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
                    NativeHelpers.SetRegDword(adv, "ShowSystrayDateTimeValueName", 1);
                    NativeHelpers.SetRegDword(adv, "ShowSecondsInSystemClock", 1);
                    NativeHelpers.SetRegDword(adv, "ShowClockInNotificationCenter", 1);
                    NativeHelpers.SetRegDword(adv, "ShowAdditionalCalendar", 0);
                    NativeHelpers.RemoveRegValue(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "HideClock");
                    NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "HideClock");

                    NativeHelpers.SetRegString(@"HKCU:\Control Panel\International\Geo", "Nation", "67");
                    NativeHelpers.SetRegString(@"HKCU:\Control Panel\International\Geo", "Name", "EG");
                    logger.Ok("Egypt region (GeoId=67) & taskbar clock seconds configured (Windows/App UI language untouched).");
                    logger.AddResult("Egypt Region & Clock", "OK", "Egypt (UI stays English)");
                }
                catch (Exception ex) { logger.Warn("Clock/region registry warning: " + ex.Message); }
            }
            logger.SetSubProgress(0.35);

            // 2) GeoId, optional Non-Unicode ar-EG (for legacy apps), optional Arabic 101 keyboard (never deletes existing languages, never flips Store apps to Arabic!)
            if (setEgyptClock || setNonUnicode || addArabicKeyboard)
            {
                StringBuilder ps = new StringBuilder();
                if (setEgyptClock)
                {
                    ps.AppendLine("try { Set-WinHomeLocation -GeoId 67 -ErrorAction Stop } catch {}");
                }
                if (addArabicKeyboard)
                {
                    ps.AppendLine(@"
try {
    $list = Get-WinUserLanguageList -ErrorAction Stop
    $hasAr = $false
    foreach ($item in $list) {
        if ($item.LanguageTag -like 'ar-*') { $hasAr = $true; break }
    }
    if (-not $hasAr) {
        $list.Add('ar-EG')
        $added = $list[$list.Count - 1]
        $added.InputMethodTips.Clear()
        [void]$added.InputMethodTips.Add('0C01:00000401')
        Set-WinUserLanguageList -LanguageList $list -Force -ErrorAction Stop
        Write-Output 'KB_ADDED'
    } else {
        Write-Output 'KB_ALREADY'
    }
} catch { Write-Output ('KB_ERR:' + $_.Exception.Message) }
");
                }
                if (setNonUnicode)
                {
                    ps.AppendLine(@"
try {
    if ((Get-WinSystemLocale -ErrorAction Stop).Name -ne 'ar-EG') {
        Set-WinSystemLocale -SystemLocale 'ar-EG' -ErrorAction Stop
        Write-Output 'LOCALE_SET'
    } else { Write-Output 'LOCALE_ALREADY' }
} catch { Write-Output ('LOCALE_ERR:' + $_.Exception.Message) }
try {
    if (Get-Command Copy-UserInternationalSettingsToSystem -ErrorAction SilentlyContinue) {
        Copy-UserInternationalSettingsToSystem -WelcomeScreen $true -NewUser $true -ErrorAction Stop
        Write-Output 'COPY_OK'
    }
} catch {}
");
                }

                ProcResult lr = await NativeHelpers.RunPowerShellAsync(ps.ToString(), 60, logger, "Applying Region & Arabic Settings");
                if (addArabicKeyboard)
                {
                    if (lr.StdOut.Contains("KB_ADDED"))
                    {
                        logger.Ok("Added Arabic (Egypt) [Arabic 101] keyboard at end of language list (existing languages & English app UI preserved).");
                        logger.AddResult("Arabic (101) Keyboard", "OK", "Added (UI language preserved)");
                    }
                    else if (lr.StdOut.Contains("KB_ALREADY"))
                    {
                        logger.Info("Arabic keyboard already present - existing language order preserved untouched.");
                        logger.AddResult("Arabic (101) Keyboard", "OK", "Already present");
                    }
                    else
                    {
                        logger.Warn("Arabic keyboard note: " + lr.CombinedOutput);
                        logger.AddResult("Arabic (101) Keyboard", "WARN", "Partial");
                    }
                }
                if (setNonUnicode)
                {
                    if (lr.StdOut.Contains("LOCALE_ALREADY"))
                    {
                        logger.Info("System locale (non-Unicode for legacy Arabic programs) already ar-EG.");
                        logger.AddResult("Non-Unicode Arabic Fix", "OK", "Already ar-EG");
                    }
                    else if (lr.StdOut.Contains("LOCALE_SET"))
                    {
                        logger.Ok("System locale (non-Unicode) set to ar-EG - fixes garbled Arabic in older apps (effective after restart).");
                        logger.AddResult("Non-Unicode Arabic Fix", "OK", "ar-EG (restart applies)");
                    }
                    else if (lr.StdOut.Contains("LOCALE_ERR:"))
                    {
                        logger.Warn("Non-Unicode locale warning: " + lr.CombinedOutput);
                        logger.AddResult("Non-Unicode Arabic Fix", "WARN", "Check log");
                    }
                }
            }

            await Task.Run(() => NativeHelpers.BroadcastSettingChange());
            logger.SetSubProgress(1.0);
        }

        // =========================================================================
        // 7. SYSTEM REPAIR (DISM + SFC)
        // =========================================================================
        private static async Task<ProcResult> RunProcessWithElapsedStatusAsync(string exe, string args, int timeoutSec, AppLogger logger, string title, string statusPrefix)
        {
            DateTime startUtc = DateTime.UtcNow;
            using (System.Threading.Timer timer = new System.Threading.Timer(_ =>
            {
                try
                {
                    TimeSpan el = DateTime.UtcNow - startUtc;
                    if (logger != null)
                        logger.SetStatus(string.Format("{0} ({1:00}:{2:00}) ...", statusPrefix, (int)el.TotalMinutes, el.Seconds));
                }
                catch { }
            }, null, 1000, 1000))
            {
                return await NativeHelpers.RunProcessAsync(exe, args, timeoutSec, logger, title, false);
            }
        }

        public static async Task RunSystemRepairAsync(AppLogger logger)
        {
            await EnsureTestModeOffAsync(logger);
            WinUpdateTempSnapshot wuSnap = await EnsureWinUpdateTempAvailableAsync();
            try
            {
                logger.SetStatus("Running DISM /RestoreHealth (00:00) ...");
                logger.Info("Running DISM /Online /Cleanup-Image /RestoreHealth (can take several minutes)...");
                try
                {
                    ProcResult r = await RunProcessWithElapsedStatusAsync(Path.Combine(Environment.SystemDirectory, "dism.exe"), "/Online /Cleanup-Image /RestoreHealth", 5400, logger, "DISM RestoreHealth", "Running DISM /RestoreHealth");
                    if (r.TimedOut) { logger.Warn("DISM timed out."); logger.AddResult("DISM RestoreHealth", "WARN", "Timed out"); }
                    else if (r.ExitCode == 0) { logger.Ok("DISM RestoreHealth completed successfully."); logger.AddResult("DISM RestoreHealth", "OK", "Exit code 0"); }
                    else { logger.Warn("DISM finished with exit code " + r.ExitCode); logger.AddResult("DISM RestoreHealth", "WARN", "Exit " + r.ExitCode); }
                }
                catch (Exception ex) { logger.Error("DISM failed: " + ex.Message); logger.AddResult("DISM RestoreHealth", "FAIL", ex.Message); }
                logger.SetSubProgress(0.5);

                logger.SetStatus("Running sfc /scannow (00:00) ...");
                logger.Info("Running sfc /scannow (can take several minutes)...");
                try
                {
                    ProcResult r = await RunProcessWithElapsedStatusAsync(Path.Combine(Environment.SystemDirectory, "sfc.exe"), "/scannow", 5400, logger, "SFC /scannow", "Running sfc /scannow");
                    if (r.TimedOut) { logger.Warn("SFC timed out."); logger.AddResult("SFC /scannow", "WARN", "Timed out"); }
                    else if (r.ExitCode == 0) { logger.Ok("SFC completed successfully."); logger.AddResult("SFC /scannow", "OK", "Exit code 0"); }
                    else { logger.Warn("SFC finished with exit code " + r.ExitCode); logger.AddResult("SFC /scannow", "WARN", "Exit " + r.ExitCode); }
                }
                catch (Exception ex) { logger.Error("SFC failed: " + ex.Message); logger.AddResult("SFC /scannow", "FAIL", ex.Message); }
                logger.SetSubProgress(1.0);
            }
            catch (Exception ex) { logger.Warn("System repair warning: " + ex.Message); }
            await RestoreWinUpdateTempStateAsync(wuSnap);
        }

        // Smart fast repair for Virus Rescue: runs SFC first (~1-2 min); only runs slow DISM (10-30 min) if SFC actually detects unfixable corruption!
        public static async Task RunSmartSystemRepairAsync(AppLogger logger)
        {
            await EnsureTestModeOffAsync(logger);
            WinUpdateTempSnapshot wuSnap = await EnsureWinUpdateTempAvailableAsync();
            long sfcCode = -1;
            try
            {
                logger.SetStatus("Running fast sfc /scannow check (00:00) ...");
                logger.Info("Running sfc /scannow first (skips slow 15-25 min DISM if Windows system files are already healthy)...");
                try
                {
                    ProcResult r = await RunProcessWithElapsedStatusAsync(Path.Combine(Environment.SystemDirectory, "sfc.exe"), "/scannow", 1800, logger, "SFC /scannow", "Running fast sfc /scannow check");
                    sfcCode = r.ExitCode;
                    if (r.TimedOut) { logger.Warn("SFC timed out."); logger.AddResult("SFC /scannow", "WARN", "Timed out"); }
                    else if (r.ExitCode == 0) { logger.Ok("SFC /scannow passed cleanly (0 errors) - skipping slow DISM RestoreHealth."); logger.AddResult("SFC /scannow", "OK", "Healthy (skipped slow DISM)"); }
                    else { logger.Warn("SFC returned exit code " + r.ExitCode + " - corruption detected, running DISM RestoreHealth now..."); logger.AddResult("SFC /scannow", "WARN", "Exit " + r.ExitCode); }
                }
                catch (Exception ex) { logger.Error("SFC failed: " + ex.Message); logger.AddResult("SFC /scannow", "FAIL", ex.Message); }
                logger.SetSubProgress(0.4);
            }
            catch (Exception ex) { logger.Warn("Smart system repair warning: " + ex.Message); }
            await RestoreWinUpdateTempStateAsync(wuSnap);

            if (sfcCode != 0)
            {
                await RunSystemRepairAsync(logger);
            }
            logger.SetSubProgress(1.0);
        }

        // =========================================================================
        // 16. INSTALL OR REPAIR MICROSOFT STORE (Policies + Services + Re-register + wsreset -i + LTSC Fallback)
        // =========================================================================
        public static async Task<bool> InstallOrRepairMicrosoftStoreAsync(string localDir, string driveInstallersFolderUrl, SystemProfile sp, AppLogger logger)
        {
            logger.SetStatus("Step 1/5: Clearing Microsoft Store block policies ...");
            try
            {
                NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Policies\Microsoft\WindowsStore", "RemoveWindowsStore");
                NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Policies\Microsoft\WindowsStore", "DisableStoreApps");
                NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Policies\Microsoft\WindowsStore", "AutoDownload");
                NativeHelpers.RemoveRegValue(@"HKCU:\Software\Policies\Microsoft\WindowsStore", "RemoveWindowsStore");
                NativeHelpers.RemoveRegValue(@"HKCU:\Software\Policies\Microsoft\WindowsStore", "DisableStoreApps");
                NativeHelpers.SetRegDword(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock", "AllowAllTrustedApps", 1);
                logger.Ok("Microsoft Store block policies cleared.");
            }
            catch (Exception ex) { logger.Warn("Store policy cleanup note: " + ex.Message); }
            logger.SetSubProgress(0.15);

            // Step 2: Ensure ALL required Microsoft Store services are enabled and running
            logger.SetStatus("Step 2/5: Enabling & starting Microsoft Store services ...");
            Dictionary<string, string> storeSvcs = new Dictionary<string, string>
            {
                { "wuauserv",        "Manual" },
                { "BITS",            "Manual" },
                { "CryptSvc",        "Auto" },
                { "AppXSvc",         "Manual" },
                { "InstallService",  "Manual" },
                { "ClipSVC",         "Manual" },
                { "LicenseManager",  "Manual" },
                { "TokenBroker",     "Manual" },
                { "StateRepository", "Manual" },
                { "wlidsvc",         "Manual" }
            };
            foreach (KeyValuePair<string, string> kv in storeSvcs)
            {
                try
                {
                    using (ServiceController sc = new ServiceController(kv.Key))
                    {
                        if (sc.StartType == ServiceStartMode.Disabled)
                            await SetServiceStartupAsync(kv.Key, kv.Value);
                    }
                    await StartServiceSafeAsync(kv.Key);
                }
                catch { }
            }
            logger.Ok("Core Microsoft Store & AppX services verified / started.");
            logger.SetSubProgress(0.32);

            // Step 3: Run PowerShell AppxPackage re-registration for WindowsStore + StorePurchaseApp + DesktopAppInstaller + Dependencies
            logger.SetStatus("Step 3/5: Re-registering Microsoft Store & Purchase packages ...");
            string psReReg = @"
$pkgs = @('*WindowsStore*', '*StorePurchaseApp*', '*DesktopAppInstaller*')
$foundStore = $false
foreach ($pat in $pkgs) {
    foreach ($p in @(Get-AppxPackage -AllUsers $pat -ErrorAction SilentlyContinue)) {
        if ($p.Name -like '*WindowsStore*') { $foundStore = $true }
        $xml = Join-Path $p.InstallLocation 'AppXManifest.xml'
        if (Test-Path -LiteralPath $xml) {
            try {
                Add-AppxPackage -DisableDevelopmentMode -Register $xml -ErrorAction Stop
                Write-Output ('REG_OK:' + $p.Name + ' ' + $p.Version)
            } catch {
                Write-Output ('REG_WARN:' + $p.Name + ' -> ' + $_.Exception.Message)
            }
        }
    }
}
if ($foundStore) { Write-Output 'STORE_PRESENT' } else { Write-Output 'STORE_MISSING' }
";
            ProcResult rr = await NativeHelpers.RunPowerShellAsync(psReReg, 180, logger, "Re-registering Microsoft Store");
            bool storePresent = rr.StdOut.Contains("STORE_PRESENT");
            foreach (string line in rr.StdOut.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith("REG_OK:")) logger.Ok("  Re-registered: " + line.Substring(7));
                else if (line.StartsWith("REG_WARN:")) logger.Warn("  Re-register note: " + line.Substring(9));
            }
            logger.SetSubProgress(0.55);

            // Step 4: If Store is present -> Reset Store cache cleanly; if MISSING (LTSC / X-Lite / stripped) -> run official Microsoft `wsreset -i`!
            if (storePresent)
            {
                logger.SetStatus("Step 4/5: Resetting Microsoft Store cache (Reset-AppxPackage) ...");
                string psReset = @"
try {
    Get-AppxPackage -Name '*WindowsStore*' | Reset-AppxPackage -ErrorAction Stop
    Write-Output 'RESET_OK'
} catch {
    Write-Output 'RESET_FALLBACK'
}
";
                ProcResult rst = await NativeHelpers.RunPowerShellAsync(psReset, 60, logger, "Resetting Store Cache");
                if (rst.StdOut.Contains("RESET_OK"))
                    logger.Ok("Microsoft Store cache & local app data cleanly reset.");
                else
                    logger.Info("Microsoft Store re-registered (Reset-AppxPackage unavailable on this OS build).");
            }
            else
            {
                logger.Warn("Microsoft Store package is NOT present on this Windows build (LTSC / X-Lite / removed).");
                if (await WaitInternetAsync(8))
                {
                    logger.SetStatus("Step 4/5: Installing Microsoft Store via official Microsoft wsreset -i ...");
                    logger.Info("Running official Microsoft command: wsreset.exe -i (downloads Microsoft Store from Microsoft servers)...");
                    try
                    {
                        using (Process wp = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wsreset.exe"), "-i") { UseShellExecute = false, CreateNoWindow = true }))
                        {
                        }
                    }
                    catch (Exception ex) { logger.Warn("wsreset -i launch warning: " + ex.Message); }

                    // Poll up to 75 seconds for Microsoft.WindowsStore package to appear
                    for (int sec = 0; sec < 75; sec += 5)
                    {
                        await Task.Delay(5000);
                        logger.SetStatus(string.Format("Step 4/5: Waiting for Microsoft Store installation via wsreset -i ({0}s / 75s) ...", sec + 5));
                        ProcResult chk = await NativeHelpers.RunPowerShellAsync("if (Get-AppxPackage -AllUsers '*WindowsStore*' -ErrorAction SilentlyContinue) { Write-Output 'FOUND' }", 15, null, null);
                        if (chk.StdOut.Contains("FOUND"))
                        {
                            storePresent = true;
                            logger.Ok("Microsoft Store installed successfully via official wsreset -i!");
                            break;
                        }
                    }
                }
                else
                {
                    logger.Warn("Offline: cannot download Microsoft Store via wsreset -i.");
                }
            }
            logger.SetSubProgress(0.80);

            // Step 5: Fallback for older Win10 LTSC (where wsreset -i isn't built-in) -> install Store AppxBundle from local Installers\ or Cloud Drive Installers!
            if (!storePresent)
            {
                logger.SetStatus("Step 5/5: Checking local / Cloud Drive Installers for offline Microsoft Store bundle ...");
                string storeBundle = null;
                string tmpStoreDir = null;

                if (!string.IsNullOrWhiteSpace(localDir) && Directory.Exists(localDir))
                {
                    foreach (string f in Directory.GetFiles(localDir))
                    {
                        if (Regex.IsMatch(Path.GetFileName(f), @"WindowsStore.*\.(appxbundle|msixbundle)$", RegexOptions.IgnoreCase))
                        { storeBundle = f; break; }
                    }
                }
                if (string.IsNullOrEmpty(storeBundle) && !string.IsNullOrWhiteSpace(driveInstallersFolderUrl) && await WaitInternetAsync(5))
                {
                    List<DriveFolderEntry> dFiles = await OnlinePackageManager.ListPublicDriveFolderAsync(driveInstallersFolderUrl, logger);
                    DriveFolderEntry sEntry = OnlinePackageManager.FindBestDriveFile(dFiles, @"WindowsStore.*\.(appxbundle|msixbundle)$");
                    if (sEntry != null)
                    {
                        tmpStoreDir = Path.Combine(Path.GetTempPath(), "iBogy_store_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                        Directory.CreateDirectory(tmpStoreDir);
                        string dl = Path.Combine(tmpStoreDir, sEntry.FileName);
                        if (await OnlinePackageManager.DownloadFileAsync(sEntry.DownloadUrl, dl, "", logger, "Microsoft Store Bundle"))
                            storeBundle = dl;
                    }
                }

                try
                {
                    if (!string.IsNullOrEmpty(storeBundle) && File.Exists(storeBundle))
                    {
                        // Install VCLibs + Microsoft.UI.Xaml 2.8 dependencies first if online (required by Store bundle on Win10/11 LTSC!)
                        if (await WaitInternetAsync(4))
                        {
                            string arch = (sp != null && sp.Is64BitOS) ? "x64" : "x86";
                            string depDir = Path.Combine(Path.GetTempPath(), "iBogy_storedeps_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                            try
                            {
                                Directory.CreateDirectory(depDir);
                                string vcTmp = Path.Combine(depDir, "Microsoft.VCLibs." + arch + ".14.00.Desktop.appx");
                                if (await OnlinePackageManager.DownloadFileAsync("https://aka.ms/Microsoft.VCLibs." + arch + ".14.00.Desktop.appx", vcTmp, "", logger, "VCLibs"))
                                    await NativeHelpers.RunPowerShellAsync("try { Add-AppxPackage -Path '" + vcTmp.Replace("'", "''") + "' -ErrorAction Stop } catch {}", 120, logger, "Installing VCLibs");

                                string xamlZip = Path.Combine(depDir, "Microsoft.UI.Xaml.2.8.6.zip");
                                string xamlOut = Path.Combine(depDir, "xaml");
                                if (await OnlinePackageManager.DownloadFileAsync("https://www.nuget.org/api/v2/package/Microsoft.UI.Xaml/2.8.6", xamlZip, "", logger, "Microsoft.UI.Xaml 2.8"))
                                {
                                    try
                                    {
                                        await ExtractZipAsync(xamlZip, xamlOut);
                                        string relDir = Path.Combine(xamlOut, @"tools\AppX\" + arch + @"\Release");
                                        if (Directory.Exists(relDir))
                                        {
                                            string[] appxs = Directory.GetFiles(relDir, "*.appx");
                                            if (appxs.Length > 0)
                                                await NativeHelpers.RunPowerShellAsync("try { Add-AppxPackage -Path '" + appxs[0].Replace("'", "''") + "' -ErrorAction Stop } catch {}", 120, logger, "Installing UI.Xaml 2.8");
                                        }
                                    }
                                    catch { }
                                }
                            }
                            finally { try { Directory.Delete(depDir, true); } catch { } }
                        }
                        ProcResult ins = await NativeHelpers.RunPowerShellAsync("Add-AppxPackage -Path '" + storeBundle.Replace("'", "''") + "' -ErrorAction Stop", 300, logger, "Installing Store Bundle");
                        if (ins.ExitCode == 0) storePresent = true;
                        else logger.Warn("Store bundle Add-AppxPackage returned exit " + ins.ExitCode + ": " + ins.CombinedOutput);
                    }
                }
                finally
                {
                    if (!string.IsNullOrEmpty(tmpStoreDir)) { try { Directory.Delete(tmpStoreDir, true); } catch { } }
                }
            }

            // Final live verification
            ProcResult finalChk = await NativeHelpers.RunPowerShellAsync(
                "$p = Get-AppxPackage -AllUsers '*WindowsStore*' -ErrorAction SilentlyContinue | Select-Object -First 1; if ($p) { Write-Output ('STORE_VER:' + $p.Version) } else { Write-Output 'STORE_NONE' }",
                20, null, null);

            string ver = "";
            foreach (string line in finalChk.StdOut.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                if (line.StartsWith("STORE_VER:")) ver = line.Substring(10).Trim();

            logger.SetSubProgress(1.0);
            if (!string.IsNullOrEmpty(ver))
            {
                logger.Ok("Microsoft Store verified & ready! (Version: " + ver + ")");
                logger.AddResult("Install / Repair Microsoft Store", "OK", "Version " + ver);
                return true;
            }
            logger.Warn("Microsoft Store could not be restored automatically on this stripped build (older Win10 LTSC 2019/2021 without wsreset -i needs Microsoft.WindowsStore.AppxBundle placed in Installers\\ or Drive Installers).");
            logger.AddResult("Install / Repair Microsoft Store", "WARN", "Not present after wsreset -i");
            return false;
        }

    }
}
