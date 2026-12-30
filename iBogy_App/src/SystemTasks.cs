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
    public static class SystemTasks
    {
        private static bool _vcAioInstalledThisSession = false;

        internal static void ResetSessionInstallFlags()
        {
            _vcAioInstalledThisSession = false;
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

        private static bool IsAppxInstalledByPrefix(string pkgPrefix, out Version highestVer)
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
        // 6. REMOVE DEBLOAT APPS (Strictly protects Snipping, Recorder, Paint, Phone Link, Widgets!)
        // =========================================================================
        public static async Task RemoveDebloatAppsAsync(AppLogger logger)
        {
            logger.SetStatus("Removing OneDrive & bloatware apps (keeping protected tools) ...");

            // 1) OneDrive uninstall (checks System32, SysWOW64, Program Files & per-user AppData for Win10/11 24H2+)
            try
            {
                foreach (Process p in Process.GetProcessesByName("OneDrive")) { using (p) { try { p.Kill(); } catch { } } }
                await Task.Delay(500);
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                List<string> odPaths = new List<string>
                {
                    Path.Combine(win, @"SysWOW64\OneDriveSetup.exe"),
                    Path.Combine(win, @"System32\OneDriveSetup.exe")
                };
                string[] odSearchRoots = new string[]
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft OneDrive"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\OneDrive")
                };
                foreach (string sr in odSearchRoots)
                {
                    try
                    {
                        if (!Directory.Exists(sr)) continue;
                        foreach (string f in Directory.EnumerateFiles(sr, "OneDriveSetup.exe", SearchOption.AllDirectories))
                            odPaths.Add(f);
                    }
                    catch { }
                }
                bool ranOd = false;
                HashSet<string> seenOd = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string od in odPaths)
                {
                    if (File.Exists(od) && seenOd.Add(od))
                    {
                        logger.Info("Running OneDrive uninstaller (" + od + ") ...");
                        ProcResult r = await NativeHelpers.RunProcessAsync(od, "/uninstall", 300, logger, "Removing OneDrive", false);
                        if (!r.TimedOut) ranOd = true;
                    }
                }
                NativeHelpers.RemoveRegValue(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Run", "OneDrive");
                NativeHelpers.RemoveRegValue(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Run", "OneDriveSetup");
                if (NativeHelpers.RegKeyExists(@"HKCU:\Software\Classes\CLSID\{018D5C66-4533-4307-9B53-224DE2ED1FE6}"))
                    NativeHelpers.SetRegDword(@"HKCU:\Software\Classes\CLSID\{018D5C66-4533-4307-9B53-224DE2ED1FE6}", "System.IsPinnedToNameSpaceTree", 0);
                logger.Ok(ranOd ? "OneDrive uninstalled cleanly (zero forced Policies keys)." : "OneDrive already absent.");
                logger.AddResult("Remove OneDrive", "OK", ranOd ? "Uninstalled cleanly" : "Already absent");
                NativeHelpers.NotifyShellAssociationRefresh();
            }
            catch (Exception ex)
            {
                logger.Warn("OneDrive removal warning: " + ex.Message);
                logger.AddResult("Remove OneDrive", "WARN", ex.Message);
            }
            logger.SetSubProgress(0.30);

            // 3) Remove Bloatware Appx & Provisioned packages with strict allowlist guard
            string psDebloat = @"
$protected = '(?i)(ScreenSketch|SnippingTool|SoundRecorder|Paint|YourPhone|PhoneLink|WebExperience|Client\.CBS|WindowsStore|DesktopAppInstaller|WindowsCalculator|Windows\.Photos|WindowsCamera|WindowsNotepad|WindowsTerminal|HEVC|SecHealthUI|VP9VideoExtensions|WebpImageExtension|AV1VideoExtension|RawImageExtension|MPEG2VideoExtension)'
$patterns = @(
    'Microsoft.BingNews','Microsoft.BingWeather','Microsoft.BingFinance','Microsoft.BingSports','Microsoft.BingSearch',
    'Microsoft.SkypeApp','Microsoft.GetHelp','Microsoft.Getstarted','Microsoft.MicrosoftOfficeHub',
    'Microsoft.People','Microsoft.Todos','Microsoft.WindowsFeedbackHub',
    'Microsoft.WindowsMaps','Microsoft.ZuneVideo','Microsoft.549981C3F5F10','Microsoft.MixedReality.Portal',
    'Microsoft.Microsoft3DViewer','Microsoft.3DBuilder','Microsoft.Print3D','Microsoft.Office.OneNote',
    'Microsoft.OneConnect','Microsoft.Wallet','Microsoft.PowerAutomateDesktop','MicrosoftCorporationII.QuickAssist',
    'MicrosoftCorporationII.MicrosoftFamily','Microsoft.WindowsCommunicationsApps','Microsoft.OutlookForWindows',
    'Clipchamp.Clipchamp','Microsoft.Clipchamp','Microsoft.Copilot','Microsoft.Teams','MSTeams',
    'Microsoft.WindowsMeetNow','Microsoft.Messaging','Microsoft.Whiteboard','Microsoft.OneDriveSync',
    '*WindowsBackup*','*LinkedIn*','*SpotifyAB.SpotifyMusic*','*Disney*','*Netflix*','*PrimeVideo*',
    '*TikTok*','*Instagram*','*Facebook*','*CandyCrush*','*BubbleWitch*','*king.com*','*McAfee*'
)
$rA = 0; $rP = 0
foreach ($pkg in @(Get-AppxPackage -AllUsers -ErrorAction SilentlyContinue)) {
    if ($pkg.Name -match $protected) { continue }
    $hit = $false; foreach ($pt in $patterns) { if ($pkg.Name -like $pt) { $hit = $true; break } }
    if (-not $hit) { continue }
    try { Remove-AppxPackage -Package $pkg.PackageFullName -AllUsers -ErrorAction Stop; Write-Output ('REMOVED_APPX:' + $pkg.Name); $rA++ }
    catch { try { Remove-AppxPackage -Package $pkg.PackageFullName -ErrorAction Stop; Write-Output ('REMOVED_APPX:' + $pkg.Name); $rA++ } catch {} }
}
foreach ($prov in @(Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue)) {
    if (($prov.DisplayName -match $protected) -or ($prov.PackageName -match $protected)) { continue }
    $hit = $false; foreach ($pt in $patterns) { if (($prov.DisplayName -like $pt) -or ($prov.PackageName -like ('*' + $pt.Trim('*') + '*'))) { $hit = $true; break } }
    if (-not $hit) { continue }
    try { Remove-AppxProvisionedPackage -Online -PackageName $prov.PackageName -ErrorAction Stop | Out-Null; Write-Output ('REMOVED_PROV:' + $prov.DisplayName); $rP++ } catch {}
}
Write-Output ('SUMMARY:' + $rA + ',' + $rP)
";
            ProcResult res = await NativeHelpers.RunPowerShellAsync(psDebloat, 600, logger, "Removing Bloatware Apps");
            int remA = 0, remP = 0;
            foreach (string line in res.StdOut.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith("REMOVED_APPX:")) logger.Ok("  Removed Appx: " + line.Substring(13));
                else if (line.StartsWith("REMOVED_PROV:")) logger.Ok("  Removed Provisioned: " + line.Substring(13));
                else if (line.StartsWith("SUMMARY:"))
                {
                    string[] sp = line.Substring(8).Split(',');
                    if (sp.Length == 2) { int.TryParse(sp[0], out remA); int.TryParse(sp[1], out remP); }
                }
            }
            logger.Ok(string.Format("Debloat complete: removed {0} installed & {1} provisioned apps (Protected: Snipping Tool, Sound Recorder, Paint, Phone Link, Widgets).", remA, remP));
            logger.AddResult("Remove Debloat Apps", "OK", string.Format("Removed {0} apps, {1} provisioned", remA, remP));
            logger.SetSubProgress(1.0);
        }

        // =========================================================================
        // 6B. INTERACTIVE DEBLOAT SELECTOR ENGINE (LIST ALL APPS + OPTIONAL DEEP CLEAN)
        // =========================================================================
        public class InstalledBloatItem
        {
            public string DisplayName = "";
            public string PackageName = "";
            public string PackageFullName = "";
            public string PackageFamilyName = "";
            public string InstallLocation = "";
            public string ExeIconPath = "";
            public bool IsOneDrive = false;
            public bool IsProtected = false;
            public bool RecommendedRemove = false;
        }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAppxShellItem
        {
            void BindToHandler(IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid bhid, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IntPtr ppv);
            void GetParent(out IAppxShellItem ppsi);
            void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IAppxShellItem psi, uint hint, out int piOrder);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(string pszPath, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IAppxShellItem ppv);

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHLoadIndirectString(string pszSource, StringBuilder pszOutBuf, int cchOutBuf, IntPtr ppvReserved);

        internal static void ReadAppxManifestMeta(string installLoc, out string appId, out string mfDisp, out string mfLogo)
        {
            appId = ""; mfDisp = ""; mfLogo = "";
            try
            {
                if (string.IsNullOrWhiteSpace(installLoc)) return;
                string mf = Path.Combine(installLoc, "AppxManifest.xml");
                if (!File.Exists(mf)) return;
                XmlDocument doc = new XmlDocument();
                doc.Load(mf);
                XmlNodeList dn = doc.GetElementsByTagName("DisplayName");
                if (dn.Count > 0) mfDisp = (dn[0].InnerText ?? "").Trim();
                XmlNodeList lg = doc.GetElementsByTagName("Logo");
                if (lg.Count > 0) mfLogo = (lg[0].InnerText ?? "").Trim();
                XmlNodeList apps = doc.GetElementsByTagName("Application");
                if (apps.Count > 0 && apps[0].Attributes != null && apps[0].Attributes["Id"] != null)
                    appId = apps[0].Attributes["Id"].Value;
            }
            catch { }
        }

        private static string ResolveFriendlyAppxName(string pkgName, string pkgFull, string pkgFamily, string installLoc)
        {
            string appId, mfDisp, mfLogo;
            ReadAppxManifestMeta(installLoc, out appId, out mfDisp, out mfLogo);

            string disp = "";
            if (!string.IsNullOrEmpty(appId) && !string.IsNullOrEmpty(pkgFamily))
            {
                try
                {
                    IAppxShellItem item;
                    Guid iid = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
                    if (SHCreateItemFromParsingName(@"shell:AppsFolder\" + pkgFamily + "!" + appId, IntPtr.Zero, iid, out item) == 0 && item != null)
                    {
                        try { item.GetDisplayName(0, out disp); } catch { }
                        try { Marshal.ReleaseComObject(item); } catch { }
                    }
                }
                catch { }
            }

            if (string.IsNullOrWhiteSpace(disp) && !string.IsNullOrWhiteSpace(mfDisp))
            {
                if (mfDisp.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
                {
                    string resKey = mfDisp.Substring("ms-resource:".Length).TrimStart('/');
                    StringBuilder sb = new StringBuilder(512);
                    string[] tries = new string[]
                    {
                        "@{" + pkgFull + "?" + mfDisp + "}",
                        "@{" + pkgFull + "?ms-resource://" + pkgName + "/Resources/" + resKey + "}",
                        "@{" + pkgFull + "?ms-resource://" + pkgName + "/" + resKey + "}"
                    };
                    foreach (string t in tries)
                    {
                        try
                        {
                            sb.Clear();
                            if (SHLoadIndirectString(t, sb, sb.Capacity, IntPtr.Zero) == 0 && sb.Length > 0)
                            {
                                disp = sb.ToString().Trim();
                                break;
                            }
                        }
                        catch { }
                    }
                }
                else
                {
                    disp = mfDisp;
                }
            }

            // Reject unresolved resource keys or generic placeholder names
            if (string.IsNullOrWhiteSpace(disp)
                || disp.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)
                || disp.Equals("DesktopPackageMetadata", StringComparison.OrdinalIgnoreCase)
                || disp.Equals("App", StringComparison.OrdinalIgnoreCase))
            {
                string cleaned = pkgName
                    .Replace("MicrosoftCorporationII.", "")
                    .Replace("MicrosoftWindows.", "")
                    .Replace("Microsoft.", "")
                    .Replace("Clipchamp.Clipchamp", "Clipchamp Video Editor")
                    .Replace("SpotifyAB.SpotifyMusic", "Spotify Music");
                int dot = cleaned.IndexOf('.');
                if (dot > 0 && cleaned.Substring(0, dot).Length > 6 && Regex.IsMatch(cleaned.Substring(0, dot), @"^[0-9A-Fa-f]+$"))
                    cleaned = cleaned.Substring(dot + 1);
                cleaned = Regex.Replace(cleaned, @"(?<=[a-z])(?=[A-Z])", " ").Replace("_", " ").Trim();
                disp = string.IsNullOrWhiteSpace(cleaned) ? pkgName : cleaned;
            }
            return disp.Trim();
        }

        public static bool IsOneDriveInstalled(out string exeIconPath)
        {
            exeIconPath = "";
            string odLocal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\OneDrive\OneDrive.exe");
            string odProg = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft OneDrive\OneDrive.exe");
            string odProg86 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft OneDrive\OneDrive.exe");
            if (File.Exists(odLocal)) { exeIconPath = odLocal; return true; }
            if (File.Exists(odProg)) { exeIconPath = odProg; return true; }
            if (File.Exists(odProg86)) { exeIconPath = odProg86; return true; }
            // Check real active Uninstall registry entries (NEVER treat System32\OneDriveSetup.exe stub alone as installed!)
            bool hasUninst = NativeHelpers.RegKeyExists(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\OneDriveSetup.exe")
                || NativeHelpers.RegKeyExists(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\OneDriveSetup.exe")
                || NativeHelpers.RegKeyExists(@"HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\OneDriveSetup.exe");
            if (hasUninst)
            {
                string stub = Path.Combine(Environment.SystemDirectory, "OneDriveSetup.exe");
                exeIconPath = File.Exists(stub) ? stub : "";
                return true;
            }
            return false;
        }

        public static async Task<List<InstalledBloatItem>> GetInstalledRemovableAppsAsync()
        {
            List<InstalledBloatItem> list = new List<InstalledBloatItem>();

            string odIcon;
            if (IsOneDriveInstalled(out odIcon))
            {
                list.Add(new InstalledBloatItem
                {
                    DisplayName = "Microsoft OneDrive (Desktop Sync)",
                    PackageName = "Microsoft.OneDrive",
                    PackageFullName = "ONEDRIVE_SPECIAL",
                    ExeIconPath = odIcon,
                    IsOneDrive = true,
                    IsProtected = false,
                    RecommendedRemove = true
                });
            }

            string psList = @"
$sysCore = '(?i)^(Microsoft\.UI\.|Microsoft\.VCLibs|Microsoft\.NET\.|Microsoft\.WindowsAppRuntime|Microsoft\.Services\.Store|Microsoft\.DirectX|Microsoft\.Advertising|Microsoft\.Win32WebViewHost|Microsoft\.AAD\.|Microsoft\.AccountsControl|Microsoft\.AsyncTextService|Microsoft\.BioEnrollment|Microsoft\.CredDialogHost|Microsoft\.ECApp|Microsoft\.LockApp|Microsoft\.MicrosoftEdgeDevToolsClient|Microsoft\.WinJS|windows\.immersivecontrolpanel|Windows\.PrintDialog|Windows\.CBSPreview|Microsoft\.Windows\.ShellExperienceHost|Microsoft\.Windows\.StartMenuExperienceHost|Microsoft\.Windows\.Search|Microsoft\.Windows\.CloudExperienceHost|Microsoft\.Windows\.ContentDeliveryManager|Microsoft\.Windows\.OOBENetwork|Microsoft\.Windows\.PeopleExperienceHost|Microsoft\.Windows\.PinningConfirmationDialog|Microsoft\.Windows\.AssignedAccessLockApp|Microsoft\.Windows\.CapturePicker|Microsoft\.Windows\.Apprep\.ChxApp|Microsoft\.Windows\.CallingShellApp|Microsoft\.Windows\.ParentalControls|Microsoft\.Windows\.XGpuEjectDialog|Microsoft\.XboxGameCallableUI|MicrosoftWindows\.Client\.|MicrosoftWindows\.UndockedDevKit|NcsiUwpApp|InputApp|F46D4000-FDDE-4D4C-8E4E-|WinRAR\.ShellExtension|MicrosoftCorporationII\.WinAppRuntime|Microsoft\.Winget\.Source|Microsoft\.WidgetsPlatformRuntime|Microsoft\.StartExperiencesApp|Microsoft\.ApplicationCompatibilityEnhancements)'
$protected = '(?i)(ScreenSketch|SnippingTool|SoundRecorder|Paint|YourPhone|PhoneLink|WebExperience|WindowsStore|DesktopAppInstaller|WindowsCalculator|Windows\.Photos|WindowsCamera|WindowsNotepad|WindowsTerminal|HEVC|SecHealthUI|VP9VideoExtensions|WebpImageExtension|AV1VideoExtension|RawImageExtension|MPEG2VideoExtension|StorePurchaseApp|AVCEncoderVideoExtension|WebMediaExtensions|AMDRadeonSoftware|AdvancedMicroDevicesInc|RealtekAudioControl|RealtekSemiconductor|NVIDIAControlPanel|NVIDIACorp|IntelGraphics|DolbyLaboratories|WavesAudio)'
$bloat = '(?i)(BingNews|BingWeather|BingFinance|BingSports|BingSearch|SkypeApp|GetHelp|Getstarted|MicrosoftOfficeHub|Microsoft\.People|Microsoft\.Todos|FeedbackHub|WindowsMaps|ZuneVideo|549981C3F5F10|MixedReality|3DViewer|3DBuilder|Print3D|OneNote|OneConnect|Microsoft\.Wallet|PowerAutomateDesktop|QuickAssist|MicrosoftFamily|WindowsCommunicationsApps|OutlookForWindows|Clipchamp|Copilot|MSTeams|Microsoft\.Teams|MeetNow|Microsoft\.Messaging|Whiteboard|OneDriveSync|WindowsBackup|LinkedIn|Spotify|Disney|Netflix|PrimeVideo|TikTok|Instagram|Facebook|CandyCrush|BubbleWitch|king\.com|McAfee)'
$seen = @{}
$allPkgs = New-Object System.Collections.ArrayList
foreach ($p in @(Get-AppxPackage -ErrorAction SilentlyContinue)) { [void]$allPkgs.Add($p) }
foreach ($p in @(Get-AppxPackage -AllUsers -ErrorAction SilentlyContinue)) {
    $hasInst = $false
    if ($p.PackageUserInformation) {
        foreach ($ui in $p.PackageUserInformation) {
            if ([string]$ui.InstallState -eq 'Installed') { $hasInst = $true; break }
        }
    }
    if ($hasInst) { [void]$allPkgs.Add($p) }
}
foreach ($p in @($allPkgs | Sort-Object Name)) {
    if ($p.IsFramework -or $p.NonRemovable) { continue }
    if ($p.Name -match $sysCore) { continue }
    if ([string]::IsNullOrWhiteSpace($p.InstallLocation) -or -not (Test-Path -LiteralPath $p.InstallLocation)) { continue }
    if ($seen.ContainsKey($p.Name)) { continue }
    $seen[$p.Name] = $true
    $isProt = ($p.Name -match $protected)
    $isRec  = ((-not $isProt) -and ($p.Name -match $bloat))
    Write-Output ('APP|' + $p.Name + '|' + $p.PackageFullName + '|' + $p.PackageFamilyName + '|' + $(if ($isProt) { '1' } else { '0' }) + '|' + $(if ($isRec) { '1' } else { '0' }) + '|' + $p.InstallLocation)
}
";
            ProcResult r = await NativeHelpers.RunPowerShellAsync(psList, 60, null, null);
            foreach (string line in r.StdOut.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!line.StartsWith("APP|")) continue;
                string[] parts = line.Split(new char[] { '|' }, 7);
                if (parts.Length < 6) continue;
                string pkgName = parts[1].Trim();
                string fullName = parts[2].Trim();
                string familyName = parts[3].Trim();
                bool isProt = parts[4] == "1";
                bool isRec = parts[5] == "1";
                string installLoc = parts.Length >= 7 ? parts[6].Trim() : "";

                string friendly = ResolveFriendlyAppxName(pkgName, fullName, familyName, installLoc);

                list.Add(new InstalledBloatItem
                {
                    DisplayName = friendly,
                    PackageName = pkgName,
                    PackageFullName = fullName,
                    PackageFamilyName = familyName,
                    InstallLocation = installLoc,
                    IsOneDrive = false,
                    IsProtected = isProt,
                    RecommendedRemove = isRec
                });
            }

            list.Sort((a, b) =>
            {
                int ra = a.RecommendedRemove ? 0 : (a.IsProtected ? 2 : 1);
                int rb = b.RecommendedRemove ? 0 : (b.IsProtected ? 2 : 1);
                if (ra != rb) return ra.CompareTo(rb);
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        public static async Task RemoveSelectedAppsAsync(List<InstalledBloatItem> selected, bool deepClean, AppLogger logger)
        {
            if (selected == null || selected.Count == 0) return;
            logger.SetStatus(deepClean ? "Deep cleaning selected apps & preventing reinstall ..." : "Removing selected Windows apps ...");

            int okCount = 0, provCount = 0;
            bool removeOneDrive = false;
            List<string> pkgNames = new List<string>();
            foreach (InstalledBloatItem it in selected)
            {
                if (it.IsOneDrive) removeOneDrive = true;
                else if (!string.IsNullOrWhiteSpace(it.PackageName)) pkgNames.Add(it.PackageName);
            }

            if (removeOneDrive)
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName("OneDrive")) { using (p) { try { p.Kill(); } catch { } } }
                    string[] odCands = new string[]
                    {
                        Path.Combine(Environment.SystemDirectory, "OneDriveSetup.exe"),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"SysWOW64\OneDriveSetup.exe")
                    };
                    foreach (string od in odCands)
                    {
                        if (File.Exists(od))
                        {
                            await NativeHelpers.RunProcessAsync(od, "/uninstall", 300, logger, "Removing OneDrive", false);
                            break;
                        }
                    }
                    NativeHelpers.RemoveRegValue(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Run", "OneDrive");
                    NativeHelpers.RemoveRegValue(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Run", "OneDriveSetup");
                    NativeHelpers.DeleteRegKeyTreeSafe(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\OneDriveSetup.exe");
                    NativeHelpers.DeleteRegKeyTreeSafe(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\OneDriveSetup.exe");
                    NativeHelpers.DeleteRegKeyTreeSafe(@"HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\OneDriveSetup.exe");
                    if (NativeHelpers.RegKeyExists(@"HKCU:\Software\Classes\CLSID\{018D5C66-4533-4307-9B53-224DE2ED1FE6}"))
                        NativeHelpers.SetRegDword(@"HKCU:\Software\Classes\CLSID\{018D5C66-4533-4307-9B53-224DE2ED1FE6}", "System.IsPinnedToNameSpaceTree", 0);
                    try
                    {
                        string odLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "OneDrive.lnk");
                        if (File.Exists(odLnk)) File.Delete(odLnk);
                    }
                    catch { }

                    if (deepClean)
                    {
                        string[] odDirs = new string[]
                        {
                            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\OneDrive"),
                            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft OneDrive")
                        };
                        foreach (string d in odDirs)
                        {
                            try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch { }
                        }
                        NativeHelpers.DeleteRegKeyTreeSafe(@"HKCU:\Software\Microsoft\OneDrive");
                        NativeHelpers.DeleteRegKeyTreeSafe(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\OneDrive");
                    }
                    okCount++;
                    logger.Ok("Removed Microsoft OneDrive" + (deepClean ? " (Deep Clean complete)." : "."));
                    NativeHelpers.NotifyShellAssociationRefresh();
                }
                catch (Exception ex) { logger.Warn("OneDrive removal warning: " + ex.Message); }
            }
            logger.SetSubProgress(0.25);

            if (pkgNames.Count > 0)
            {
                StringBuilder ps = new StringBuilder();
                ps.AppendLine("$targets = @(");
                for (int i = 0; i < pkgNames.Count; i++)
                {
                    string safe = pkgNames[i].Replace("'", "''");
                    ps.Append("  '").Append(safe).Append(i < pkgNames.Count - 1 ? "'," : "'").AppendLine();
                }
                ps.AppendLine(")");
                ps.AppendLine("$rA = 0; $rP = 0");
                ps.AppendLine("foreach ($t in $targets) {");
                ps.AppendLine("  foreach ($pkg in @(Get-AppxPackage -AllUsers -Name $t -ErrorAction SilentlyContinue)) {");
                ps.AppendLine("    try { Remove-AppxPackage -Package $pkg.PackageFullName -AllUsers -ErrorAction Stop; Write-Output ('REMOVED_APPX:' + $pkg.Name); $rA++ }");
                ps.AppendLine("    catch { try { Remove-AppxPackage -Package $pkg.PackageFullName -ErrorAction Stop; Write-Output ('REMOVED_APPX:' + $pkg.Name); $rA++ } catch {} }");
                ps.AppendLine("  }");
                if (deepClean)
                {
                    ps.AppendLine("  foreach ($prov in @(Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -eq $t -or $_.PackageName -like ($t + '_*') })) {");
                    ps.AppendLine("    try { Remove-AppxProvisionedPackage -Online -PackageName $prov.PackageName -ErrorAction Stop | Out-Null; Write-Output ('REMOVED_PROV:' + $prov.DisplayName); $rP++ } catch {}");
                    ps.AppendLine("  }");
                }
                ps.AppendLine("}");
                ps.AppendLine("Write-Output ('SUMMARY:' + $rA + ',' + $rP)");

                ProcResult res = await NativeHelpers.RunPowerShellAsync(ps.ToString(), 480, logger, deepClean ? "Deep Cleaning Selected Apps" : "Removing Selected Apps");
                foreach (string line in res.StdOut.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (line.StartsWith("REMOVED_APPX:")) logger.Ok("  Removed app: " + line.Substring(13));
                    else if (line.StartsWith("REMOVED_PROV:")) logger.Ok("  Removed provisioned package: " + line.Substring(13));
                    else if (line.StartsWith("SUMMARY:"))
                    {
                        string[] sp = line.Substring(8).Split(',');
                        int a, p;
                        if (sp.Length == 2 && int.TryParse(sp[0], out a) && int.TryParse(sp[1], out p)) { okCount += a; provCount += p; }
                    }
                }

                if (deepClean)
                {
                    string cdm = @"HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    NativeHelpers.SetRegDword(cdm, "SilentInstalledAppsEnabled", 0);
                    NativeHelpers.SetRegDword(cdm, "ContentDeliveryAllowed", 0);
                    NativeHelpers.SetRegDword(cdm, "OemPreInstalledAppsEnabled", 0);
                    NativeHelpers.SetRegDword(cdm, "PreInstalledAppsEnabled", 0);
                    NativeHelpers.SetRegDword(cdm, "PreInstalledAppsEverEnabled", 0);
                }
            }

            logger.Ok(string.Format("Interactive Debloat finished: removed {0} app(s){1}.", okCount, deepClean ? string.Format(" + {0} provisioned package(s) (Deep Clean)", provCount) : ""));
            logger.AddResult("Interactive Debloat", "OK", string.Format("Removed {0} app(s){1}", okCount, deepClean ? " (Deep Clean)" : ""));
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

        // =========================================================================
        // 11. LOCAL + ONLINE MANIFEST INSTALLER RUNNER
        // =========================================================================
        public static void CopyWinRarKeyIfPresent(string dir, AppLogger logger)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dir)) return;
                string src = Path.Combine(dir, "rarreg.key");
                if (!File.Exists(src)) return;

                string[] cands = new string[]
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WinRAR"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "WinRAR")
                };
                string target = null;
                foreach (string c in cands) { if (Directory.Exists(c)) { target = c; break; } }
                if (target == null)
                {
                    string regPath = Convert.ToString(NativeHelpers.GetRegValue(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\WinRAR.exe", "Path") ?? "");
                    if (!string.IsNullOrEmpty(regPath) && Directory.Exists(regPath)) target = regPath;
                }
                if (target != null)
                {
                    File.Copy(src, Path.Combine(target, "rarreg.key"), true);
                    logger.Ok("Copied rarreg.key to '" + target + "'.");
                    logger.AddResult("WinRAR rarreg.key", "OK", target);
                }
            }
            catch (Exception ex) { logger.Warn("Could not copy rarreg.key: " + ex.Message); }
        }

        private static async Task InstallDirectXAsync(string name, string filePath, AppLogger logger)
        {
            if (OnlinePackageManager.TestDirectXInstalled())
            {
                logger.Info(name + ": DirectX June 2010 DLLs already present - skipped.");
                logger.AddResult("Install " + name, "SKIP", "Already installed");
                return;
            }
            logger.SetStatus("Installing " + name + " ...");
            logger.Info("Installing " + name + " ...");

            if (string.Equals(Path.GetFileName(filePath), "DXSETUP.exe", StringComparison.OrdinalIgnoreCase))
            {
                ProcResult drDirect = await NativeHelpers.RunProcessAsync(filePath, "/silent", 900, logger, "Installing DirectX (Full Folder)", false);
                if (drDirect.ExitCode == 0 || drDirect.ExitCode == 3010 || OnlinePackageManager.TestDirectXInstalled())
                {
                    logger.Ok(name + " installed.");
                    logger.AddResult("Install " + name, "OK", "Full Folder DXSETUP");
                    return;
                }
                logger.Warn(name + ": DXSETUP exit code " + drDirect.ExitCode + ".");
                logger.AddResult("Install " + name, "WARN", "Exit " + drDirect.ExitCode);
                return;
            }

            if (Path.GetFileName(filePath).IndexOf("redist", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string tmp = Path.Combine(Path.GetTempPath(), "iBogy_dx_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(tmp);
                try
                {
                    await NativeHelpers.RunProcessAsync(filePath, string.Format("/Q /T:\"{0}\"", tmp), 300, logger, "Extracting DirectX", false);
                    string dxSetup = Path.Combine(tmp, "DXSETUP.exe");
                    if (File.Exists(dxSetup))
                    {
                        ProcResult dr = await NativeHelpers.RunProcessAsync(dxSetup, "/silent", 900, logger, "Installing DirectX", false);
                        if (dr.ExitCode == 0 || dr.ExitCode == 3010 || OnlinePackageManager.TestDirectXInstalled())
                        {
                            logger.Ok(name + " installed.");
                            logger.AddResult("Install " + name, "OK", "Offline redist");
                            return;
                        }
                    }
                }
                finally { try { Directory.Delete(tmp, true); } catch { } }
            }

            ProcResult r = await NativeHelpers.RunProcessAsync(filePath, "/Q", 900, logger, "Installing " + name, false);
            if ((r.ExitCode == 0 || r.ExitCode == 3010) && OnlinePackageManager.TestDirectXInstalled())
            {
                logger.Ok(name + " installed.");
                logger.AddResult("Install " + name, "OK", "dxwebsetup");
                return;
            }
            if (OnlinePackageManager.TestDirectXInstalled())
            {
                logger.Ok(name + " verified present.");
                logger.AddResult("Install " + name, "OK", "Verified DLLs");
                return;
            }
            logger.Warn(name + ": exit code " + r.ExitCode + ".");
            logger.AddResult("Install " + name, "WARN", "Exit " + r.ExitCode);
        }

        private static async Task<bool> InstallDirectXOfficialOnlineAsync(List<DriveFolderEntry> driveFiles, string localDir, bool forceRun, AppLogger logger)
        {
            if (!forceRun && OnlinePackageManager.TestDirectXInstalled())
            {
                if (logger != null)
                {
                    logger.Info("DirectX End-User Runtime (June 2010 DLLs): already installed - skipped.");
                    logger.AddResult("Install DirectX End-User Runtime", "SKIP", "Already installed");
                }
                return true;
            }

            // 1) Local offline folder first if present on USB flash drive
            if (!string.IsNullOrWhiteSpace(localDir) && Directory.Exists(localDir))
            {
                string[] localFiles = Directory.GetFiles(localDir, "*.exe");
                Array.Sort(localFiles, StringComparer.OrdinalIgnoreCase);
                foreach (string lf in localFiles)
                {
                    string fn = Path.GetFileName(lf);
                    if (Regex.IsMatch(fn, @"^directx.*redist.*\.exe$", RegexOptions.IgnoreCase))
                    {
                        await InstallDirectXAsync("DirectX End-User Runtime", lf, logger);
                        if (OnlinePackageManager.TestDirectXInstalled()) return true;
                    }
                }
                foreach (string lf in localFiles)
                {
                    string fn = Path.GetFileName(lf);
                    if (Regex.IsMatch(fn, @"^dxwebsetup.*\.exe$", RegexOptions.IgnoreCase))
                    {
                        await InstallDirectXAsync("DirectX End-User Runtime", lf, logger);
                        if (OnlinePackageManager.TestDirectXInstalled()) return true;
                    }
                }
            }

            // 2) Official Microsoft DirectX June 2010 Web Installer (never winget's empty UWP Appx!)
            if (await WaitInternetAsync(6))
            {
                string msUrl = "https://download.microsoft.com/download/1/7/1/1718CCC4-6315-4D8E-9543-8E28A4E18C4C/dxwebsetup.exe";
                string tmpWeb = Path.Combine(Path.GetTempPath(), "iBogy_dxweb_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".exe");
                try
                {
                    if (await OnlinePackageManager.DownloadFileAsync(msUrl, tmpWeb, "", logger, "DirectX End-User Runtime (Microsoft Official)"))
                    {
                        ProcResult wr = await NativeHelpers.RunProcessAsync(tmpWeb, "/Q", 900, logger, "Installing DirectX Runtime DLLs", false);
                        if (OnlinePackageManager.TestDirectXInstalled())
                        {
                            if (logger != null)
                            {
                                logger.Ok("DirectX End-User Runtime (d3dx9_43 / xinput1_3) installed cleanly from Microsoft.");
                                logger.AddResult("Install DirectX End-User Runtime", "OK", "Microsoft Official dxwebsetup");
                            }
                            return true;
                        }
                        if (logger != null) logger.Warn("Microsoft dxwebsetup finished (exit " + wr.ExitCode + ") without legacy DLLs — checking Cloud Drive backup...");
                    }
                }
                catch (Exception ex) { if (logger != null) logger.Warn("DirectX official installer note: " + ex.Message); }
                finally { try { File.Delete(tmpWeb); } catch { } }

                // 3) Cloud Drive backup fallback (prefers full offline redist if uploaded, else dxwebsetup.exe)
                if (driveFiles != null && driveFiles.Count > 0)
                {
                    DriveFolderEntry hit = OnlinePackageManager.FindBestDriveFile(driveFiles, @"^directx.*redist.*\.exe$");
                    if (hit == null) hit = OnlinePackageManager.FindBestDriveFile(driveFiles, @"^dxwebsetup.*\.exe$");
                    if (hit != null)
                    {
                        string tmpDir = Path.Combine(Path.GetTempPath(), "iBogy_dxfb_" + Guid.NewGuid().ToString("N").Substring(0, 6));
                        Directory.CreateDirectory(tmpDir);
                        try
                        {
                            string dl = Path.Combine(tmpDir, hit.FileName);
                            if (await OnlinePackageManager.DownloadFileAsync(hit.DownloadUrl, dl, "", logger, "DirectX (Cloud Drive Backup)"))
                            {
                                await InstallDirectXAsync("DirectX End-User Runtime", dl, logger);
                                if (OnlinePackageManager.TestDirectXInstalled()) return true;
                            }
                        }
                        finally { try { Directory.Delete(tmpDir, true); } catch { } }
                    }
                }
            }

            if (logger != null)
            {
                logger.Warn("DirectX End-User Runtime could not be installed.");
                logger.AddResult("Install DirectX End-User Runtime", "WARN", "Check internet");
            }
            return false;
        }

        private static async Task InstallHevcAsync(string dir, AppLogger logger)
        {
            int curOsBuild = Environment.OSVersion.Version.Build;
            string ps = @"
$osBuild = " + curOsBuild + @"
$files = @(Get-ChildItem -LiteralPath '" + dir.Replace("'", "''") + @"' -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -match 'hevc' -and $_.Extension -match '^\.(appx|appxbundle|msix|msixbundle)$' })
if ($files.Count -eq 0) { Write-Output 'NONE'; exit 0 }
$cands = @()
foreach ($f in $files) {
    $m = [regex]::Match($f.Name, '(\d+)[._-](\d+)[._-](\d+)[._-](\d+)')
    $v = New-Object System.Version(0,0,0,0)
    if ($m.Success) { $v = New-Object System.Version([int]$m.Groups[1].Value,[int]$m.Groups[2].Value,[int]$m.Groups[3].Value,[int]$m.Groups[4].Value) }
    if ($osBuild -lt 26200 -and $v -ge (New-Object System.Version(2,5,0,0))) { continue }
    $cands += [pscustomobject]@{ File=$f; Version=$v }
}
if ($cands.Count -eq 0) { Write-Output 'NONE'; exit 0 }
$cands = @($cands | Sort-Object Version -Descending)
$latest = $cands[0]
foreach ($p in @(Get-AppxPackage -Name '*HEVCVideoExtension*' -ErrorAction SilentlyContinue)) {
    if ([version]$p.Version -ge $latest.Version) { Write-Output ('SKIP:' + $p.Version); exit 0 }
}
foreach ($c in $cands) {
    try { Add-AppxPackage -Path $c.File.FullName -ErrorAction Stop; Write-Output ('OK:' + $c.File.Name); exit 0 } catch {}
}
Write-Output 'FAIL'
";
            ProcResult r = await NativeHelpers.RunPowerShellAsync(ps, 300, logger, "Installing HEVC Extension");
            string o = r.StdOut.Trim();
            if (o.Contains("SKIP:")) { logger.Info("HEVC Video Extension already installed - skipped."); logger.AddResult("Install HEVC Video Extension", "SKIP", "Already installed"); }
            else if (o.Contains("OK:")) { logger.Ok("HEVC Video Extension installed."); logger.AddResult("Install HEVC Video Extension", "OK", ""); }
            else if (o.Contains("NONE")) { logger.AddResult("Install HEVC Video Extension", "SKIP", "No compatible bundle"); }
            else { logger.Warn("HEVC Video Extension failed."); logger.AddResult("Install HEVC Video Extension", "WARN", "Failed"); }
        }

        private static async Task ExecuteInstallerBinaryAsync(string name, string filePath, string type, string args, bool isWinRar, string localDir, AppLogger logger)
        {
            if (type.Equals("DirectX", StringComparison.OrdinalIgnoreCase)) { await InstallDirectXAsync(name, filePath, logger); return; }
            if (type.Equals("PlatformTools", StringComparison.OrdinalIgnoreCase)) { await InstallPlatformToolsFromZipAsync(filePath, logger); return; }
            if (type.Equals("Appx", StringComparison.OrdinalIgnoreCase))
            {
                logger.SetStatus("Installing " + name + " ...");
                ProcResult ar = await NativeHelpers.RunPowerShellAsync("Add-AppxPackage -Path '" + filePath.Replace("'", "''") + "' -ErrorAction Stop", 600, logger, "Installing " + name);
                if (ar.ExitCode == 0) { logger.Ok(name + " installed."); logger.AddResult("Install " + name, "OK", ""); }
                else { logger.Warn(name + " Appx warning."); logger.AddResult("Install " + name, "WARN", "Appx exit " + ar.ExitCode); }
                return;
            }

            logger.SetStatus("Installing " + name + " ...");
            string fn = Path.GetFileName(filePath);
            string disp = name.IndexOf(fn, StringComparison.OrdinalIgnoreCase) >= 0 ? name : (name + " (" + fn + ")");
            logger.Info("Installing " + disp + " ...");

            ProcResult r;
            if (type.Equals("Msi", StringComparison.OrdinalIgnoreCase))
                r = await NativeHelpers.RunProcessAsync(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), string.Format("/i \"{0}\" {1}", filePath, args), 1200, logger, "Installing " + name, false);
            else
                r = await NativeHelpers.RunProcessAsync(filePath, args, 1200, logger, "Installing " + name, false);

            OnlinePackageManager.ClearCaches();
            if (r.TimedOut) { logger.Warn(name + ": timed out."); logger.AddResult("Install " + name, "WARN", "Timed out"); }
            else if (r.ExitCode == 0)
            {
                logger.Ok(name + " installed."); logger.AddResult("Install " + name, "OK", "");
                if (isWinRar) CopyWinRarKeyIfPresent(localDir, logger);
                if (fn.IndexOf("VisualCppRedist_AIO", StringComparison.OrdinalIgnoreCase) >= 0) _vcAioInstalledThisSession = true;
            }
            else if (r.ExitCode == 3010 || r.ExitCode == 1641)
            {
                logger.Ok(name + " installed (restart required)."); logger.AddResult("Install " + name, "OK", "Restart required");
                if (isWinRar) CopyWinRarKeyIfPresent(localDir, logger);
                if (fn.IndexOf("VisualCppRedist_AIO", StringComparison.OrdinalIgnoreCase) >= 0) _vcAioInstalledThisSession = true;
            }
            else if (r.ExitCode == 1638 || r.ExitCode == 2147944038L) { logger.Info(name + ": same/newer version present."); logger.AddResult("Install " + name, "SKIP", "Newer version present"); if (isWinRar) CopyWinRarKeyIfPresent(localDir, logger); }
            else { logger.Warn(name + ": exit code " + r.ExitCode); logger.AddResult("Install " + name, "WARN", "Exit " + r.ExitCode); }
        }

        public static Task RunLocalInstallsAsync(string dir, AppLogger logger)
        {
            return RunLocalInstallsAsync(dir, false, logger);
        }

        public static async Task RunLocalInstallsAsync(string dir, bool includeDevTools, AppLogger logger)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                logger.Info("Local Installers folder not present - skipping offline folder scan.");
                logger.AddResult("Local installers", "SKIP", "Folder not found");
                logger.SetSubProgress(1.0);
                return;
            }
            List<LocalInstallItem> items = await Task.Run(() => OnlinePackageManager.BuildLocalInstallPlan(dir, includeDevTools));
            if (items.Count == 0)
            {
                logger.Info("No installers found in local folder.");
                logger.AddResult("Local installers", "SKIP", "Empty folder");
                logger.SetSubProgress(1.0);
                return;
            }
            logger.Info(string.Format("Local scan found {0} installer packages in '{1}'.", items.Count, dir));

            for (int i = 0; i < items.Count; i++)
            {
                logger.SetSubProgress((double)i / items.Count);
                LocalInstallItem it = items[i];
                try
                {
                    if (it.Type == "Hevc") { await InstallHevcAsync(dir, logger); continue; }
                    string path = Path.Combine(dir, it.File);
                    if (!File.Exists(path)) { logger.AddResult("Install " + it.Name, "SKIP", "Missing file"); continue; }

                    bool already = false;
                    if (it.Detect != null) already = it.Detect();
                    if (!already && it.Type == "Msi") already = OnlinePackageManager.TestMsiInstalled(path);

                    if (already)
                    {
                        logger.Info(it.Name + ": already up-to-date - skipped.");
                        logger.AddResult("Install " + it.Name, "SKIP", "Already installed");
                        if (it.IsWinRar) CopyWinRarKeyIfPresent(dir, logger);
                        continue;
                    }
                    await ExecuteInstallerBinaryAsync(it.Name, path, it.Type, it.Args, it.IsWinRar, dir, logger);
                }
                catch (Exception ex)
                {
                    logger.Error(it.Name + ": " + ex.Message);
                    logger.AddResult("Install " + it.Name, "FAIL", ex.Message);
                }
            }
            logger.SetSubProgress(1.0);
        }

        private static async Task InstallCloudDriveHevcAsync(List<DriveFolderEntry> driveFiles, AppLogger logger)
        {
            if (driveFiles == null || driveFiles.Count == 0) return;
            int curOsBuild = Environment.OSVersion.Version.Build;

            // Pick best OS-compatible HEVC bundle from Drive (2.5.48+ for Win11 26200+, 2.4.x for Win10 & older Win11!)
            List<DriveFolderEntry> compat = new List<DriveFolderEntry>();
            foreach (DriveFolderEntry df in driveFiles)
            {
                if (!Regex.IsMatch(df.FileName, @"hevc.*\.(appx|appxbundle|msix|msixbundle)$", RegexOptions.IgnoreCase)) continue;
                Version fv = NativeHelpers.ParseLooseVersion(df.FileName);
                if (curOsBuild < 26200 && fv >= new Version(2, 5, 0)) continue;
                compat.Add(df);
            }
            if (compat.Count == 0)
            {
                logger.Info("No OS-compatible HEVC Store bundle in Cloud Drive for Build " + curOsBuild + " (covered by VLC).");
                logger.AddResult("Cloud HEVC Video Extension", "SKIP", "Covered by VLC");
                return;
            }
            compat.Sort((a, b) => NativeHelpers.ParseLooseVersion(b.FileName).CompareTo(NativeHelpers.ParseLooseVersion(a.FileName)));
            Version highestVer = NativeHelpers.ParseLooseVersion(compat[0].FileName);
            Version curV;
            if (IsAppxInstalledByPrefix("Microsoft.HEVCVideoExtension_", out curV) && curV.Major > 0 && curV >= highestVer)
            {
                logger.Info("HEVC Video Extension: already installed (" + curV + " >= " + highestVer + ") - skipped cloud download.");
                logger.AddResult("Cloud HEVC Video Extension", "SKIP", "Already installed (" + curV + ")");
                return;
            }

            string tmpDir = Path.Combine(Path.GetTempPath(), "iBogy_hevc_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpDir);
            bool installed = false;
            bool triedVcLibs = false;
            long lastExit = 1;
            try
            {
                for (int idx = 0; idx < compat.Count; idx++)
                {
                    DriveFolderEntry hevc = compat[idx];
                    string dlPath = Path.Combine(tmpDir, hevc.FileName);
                    logger.Info("Downloading HEVC Video Extension (" + hevc.FileName + ") from iBogy Cloud Drive...");
                    if (!await OnlinePackageManager.DownloadFileAsync(hevc.DownloadUrl, dlPath, "", logger, "HEVC Video Extension"))
                        continue;

                    ProcResult ar = await NativeHelpers.RunPowerShellAsync("Add-AppxPackage -Path '" + dlPath.Replace("'", "''") + "' -ErrorAction Stop", 300, logger, "Installing HEVC Extension");
                    lastExit = ar.ExitCode;
                    if (ar.ExitCode == 0)
                    {
                        logger.Ok("HEVC Video Extension installed from iBogy Cloud Drive (" + hevc.FileName + ").");
                        logger.AddResult("Cloud HEVC Video Extension", "OK", hevc.FileName);
                        installed = true;
                        break;
                    }

                    // Ensure Microsoft.VCLibs.140.00.UWPDesktop/Desktop once if missing (common Win10 reason for Exit 1)
                    if (!triedVcLibs)
                    {
                        triedVcLibs = true;
                        try
                        {
                            ProcResult vcChk = await NativeHelpers.RunPowerShellAsync("if (Get-AppxPackage -Name '*VCLibs.140.00*' -ErrorAction SilentlyContinue) { 'HAS' } else { 'MISS' }", 20, null, null);
                            if (vcChk.StdOut.IndexOf("MISS", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                string vcPath = Path.Combine(tmpDir, "Microsoft.VCLibs.x64.14.00.Desktop.appx");
                                logger.Info("Installing prerequisite Microsoft.VCLibs.140.00 for HEVC Extension...");
                                if (await OnlinePackageManager.DownloadFileAsync("https://aka.ms/Microsoft.VCLibs.x64.14.00.Desktop.appx", vcPath, "", logger, "VCLibs 14.00"))
                                {
                                    await NativeHelpers.RunPowerShellAsync("Add-AppxPackage -Path '" + vcPath.Replace("'", "''") + "' -ErrorAction SilentlyContinue", 120, logger, "Installing VCLibs");
                                    ProcResult retry = await NativeHelpers.RunPowerShellAsync("Add-AppxPackage -Path '" + dlPath.Replace("'", "''") + "' -ErrorAction Stop", 300, logger, "Retrying HEVC Extension");
                                    lastExit = retry.ExitCode;
                                    if (retry.ExitCode == 0)
                                    {
                                        logger.Ok("HEVC Video Extension installed after VCLibs (" + hevc.FileName + ").");
                                        logger.AddResult("Cloud HEVC Video Extension", "OK", hevc.FileName);
                                        installed = true;
                                        break;
                                    }
                                }
                            }
                        }
                        catch { }
                    }

                    if (idx + 1 < compat.Count)
                        logger.Info("HEVC bundle " + hevc.FileName + " returned exit " + lastExit + "; trying fallback bundle " + compat[idx + 1].FileName + "...");
                }

                if (!installed)
                {
                    logger.Warn("HEVC Video Extension Appx install returned " + lastExit + ".");
                    logger.AddResult("Cloud HEVC Video Extension", "WARN", "Exit " + lastExit);
                }
            }
            catch (Exception ex) { logger.Warn("Cloud HEVC install note: " + ex.Message); }
            finally { try { Directory.Delete(tmpDir, true); } catch { } }
        }

        private static async Task<bool> InstallDotNetDirectAsync(List<string> wingetIds, string arch, AppLogger logger)
        {
            if (wingetIds == null || wingetIds.Count == 0) return false;
            string effectiveArch = string.Equals(arch, "x86", StringComparison.OrdinalIgnoreCase)
                ? "x86"
                : (Environment.Is64BitOperatingSystem ? "x64" : "x86");
            foreach (string id in wingetIds)
            {
                Match md = Regex.Match(id ?? "", @"^Microsoft\.DotNet\.DesktopRuntime\.(\d+)$", RegexOptions.IgnoreCase);
                if (md.Success)
                {
                    string maj = md.Groups[1].Value;
                    string url = string.Format("https://aka.ms/dotnet/{0}.0/windowsdesktop-runtime-win-{1}.exe", maj, effectiveArch);
                    string tmp = Path.Combine(Path.GetTempPath(), string.Format("iBogy_dotnet{0}_{1}_{2}.exe", maj, effectiveArch, Guid.NewGuid().ToString("N").Substring(0, 6)));
                    try
                    {
                        if (await OnlinePackageManager.DownloadFileAsync(url, tmp, "", logger, ".NET Desktop Runtime " + maj + " (" + effectiveArch + ")"))
                        {
                            ProcResult r = await NativeHelpers.RunProcessAsync(tmp, "/install /quiet /norestart", 480, logger, ".NET Desktop Runtime " + maj + " (" + effectiveArch + ")", true);
                            if (r.ExitCode == 0 || r.ExitCode == 3010 || r.ExitCode == 1638) return true;
                        }
                    }
                    finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
                }
                Match ms = Regex.Match(id ?? "", @"^Microsoft\.DotNet\.SDK\.(\d+)$", RegexOptions.IgnoreCase);
                if (ms.Success)
                {
                    string maj = ms.Groups[1].Value;
                    string url = string.Format("https://aka.ms/dotnet/{0}.0/dotnet-sdk-win-{1}.exe", maj, effectiveArch);
                    string tmp = Path.Combine(Path.GetTempPath(), string.Format("iBogy_dotnetsdk{0}_{1}_{2}.exe", maj, effectiveArch, Guid.NewGuid().ToString("N").Substring(0, 6)));
                    try
                    {
                        if (await OnlinePackageManager.DownloadFileAsync(url, tmp, "", logger, ".NET SDK " + maj + " (" + effectiveArch + ")"))
                        {
                            ProcResult r = await NativeHelpers.RunProcessAsync(tmp, "/install /quiet /norestart", 600, logger, ".NET SDK " + maj + " (" + effectiveArch + ")", true);
                            if (r.ExitCode == 0 || r.ExitCode == 3010 || r.ExitCode == 1638) return true;
                        }
                    }
                    finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
                }
            }
            return false;
        }

        private static bool MapWingetToDriveFallback(string pkgName, List<string> wingetIds, string arch, out string fileRegex, out string instType, out string silentArgs, out bool isWinRar)
        {
            fileRegex = null; instType = "Exe"; silentArgs = "/S"; isWinRar = false;
            string all = (pkgName ?? "") + " " + string.Join(" ", wingetIds.ToArray());
            bool wantX86 = string.Equals(arch, "x86", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(pkgName ?? "", @"\(x86\)|\bx86\b", RegexOptions.IgnoreCase);
            string archPat = wantX86 ? @".*win-?x86" : @"(?!.*win-?x86).*";

            if (Regex.IsMatch(all, @"Google\.Chrome", RegexOptions.IgnoreCase)) { fileRegex = @"^(ChromeSetup.*\.(exe|msi)|(?:Google)?ChromeStandalone.*\.(exe|msi))$"; silentArgs = "/silent /install"; return true; }
            if (Regex.IsMatch(all, @"7zip\.7zip", RegexOptions.IgnoreCase)) { fileRegex = @"^7z.*\.exe$"; silentArgs = "/S"; return true; }
            if (Regex.IsMatch(all, @"VideoLAN\.VLC", RegexOptions.IgnoreCase)) { fileRegex = @"^vlc.*\.exe$"; silentArgs = "/S"; return true; }
            if (Regex.IsMatch(all, @"UltraViewer", RegexOptions.IgnoreCase)) { fileRegex = @"^UltraViewer.*\.exe$"; silentArgs = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-"; return true; }
            if (Regex.IsMatch(all, @"WinRAR", RegexOptions.IgnoreCase)) { fileRegex = @"^winrar.*\.exe$"; silentArgs = "/S"; isWinRar = true; return true; }
            if (Regex.IsMatch(all, @"InternetDownloadManager|\bIDM\b", RegexOptions.IgnoreCase)) { fileRegex = @"^idman.*\.exe$"; silentArgs = "/skipdlgs"; return true; }
            if (Regex.IsMatch(all, @"EdgeWebView2", RegexOptions.IgnoreCase)) { fileRegex = @"^(MS_EdgeWebview2|MicrosoftEdgeWeb[Vv]iew2).*\.exe$"; silentArgs = "/silent /install"; return true; }
            if (Regex.IsMatch(all, @"Microsoft\.DirectX", RegexOptions.IgnoreCase)) { fileRegex = @"^(directx.*redist|dxwebsetup).*\.exe$"; instType = "DirectX"; silentArgs = "/Q"; return true; }
            if (Regex.IsMatch(all, @"DesktopRuntime\.5\b", RegexOptions.IgnoreCase)) { fileRegex = @"^windowsdesktop-runtime-5\." + archPat + @"\.exe$"; silentArgs = "/install /quiet /norestart"; return true; }
            if (Regex.IsMatch(all, @"DesktopRuntime\.6\b", RegexOptions.IgnoreCase)) { fileRegex = @"^windowsdesktop-runtime-6\." + archPat + @"\.exe$"; silentArgs = "/install /quiet /norestart"; return true; }
            if (Regex.IsMatch(all, @"DesktopRuntime\.7\b", RegexOptions.IgnoreCase)) { fileRegex = @"^windowsdesktop-runtime-7\." + archPat + @"\.exe$"; silentArgs = "/install /quiet /norestart"; return true; }
            if (Regex.IsMatch(all, @"DesktopRuntime\.8\b", RegexOptions.IgnoreCase)) { fileRegex = @"^windowsdesktop-runtime-8\." + archPat + @"\.exe$"; silentArgs = "/install /quiet /norestart"; return true; }
            if (Regex.IsMatch(all, @"DesktopRuntime\.9\b", RegexOptions.IgnoreCase)) { fileRegex = @"^windowsdesktop-runtime-9\." + archPat + @"\.exe$"; silentArgs = "/install /quiet /norestart"; return true; }
            if (Regex.IsMatch(all, @"DesktopRuntime\.10\b", RegexOptions.IgnoreCase)) { fileRegex = @"^windowsdesktop-runtime-10\." + archPat + @"\.exe$"; silentArgs = "/install /quiet /norestart"; return true; }
            if (Regex.IsMatch(all, @"DotNet\.SDK\.10\b", RegexOptions.IgnoreCase)) { fileRegex = @"^dotnet-sdk-10\..*\.exe$"; silentArgs = "/install /quiet /norestart"; return true; }
            if (Regex.IsMatch(all, @"DotNet\.SDK\.11\b", RegexOptions.IgnoreCase)) { fileRegex = @"^dotnet-sdk-11\..*\.exe$"; silentArgs = "/install /quiet /norestart"; return true; }
            if (Regex.IsMatch(all, @"Git\.Git\b", RegexOptions.IgnoreCase)) { fileRegex = @"^Git-.*\.exe$"; silentArgs = "/VERYSILENT /NORESTART /NOCANCEL /SP-"; return true; }
            if (Regex.IsMatch(all, @"GitHub\.cli\b", RegexOptions.IgnoreCase)) { fileRegex = @"^gh_.*\.msi$"; instType = "Msi"; silentArgs = "/qn /norestart"; return true; }
            if (Regex.IsMatch(all, @"PhysXLegacy", RegexOptions.IgnoreCase)) { fileRegex = @"^PhysX.*Legacy.*\.msi$"; instType = "Msi"; silentArgs = "/qn /norestart"; return true; }
            if (Regex.IsMatch(all, @"Nvidia\.PhysX\b", RegexOptions.IgnoreCase)) { fileRegex = @"^PhysX(?!.*Legacy).*\.exe$"; silentArgs = "/s"; return true; }
            if (Regex.IsMatch(all, @"AccessDatabaseEngine", RegexOptions.IgnoreCase)) { fileRegex = @"^AccessDatabaseEngine.*\.exe$"; silentArgs = "/quiet"; return true; }
            if (Regex.IsMatch(all, @"MSXML\.6\b", RegexOptions.IgnoreCase)) { fileRegex = @"^msxml6.*\.msi$"; instType = "Msi"; silentArgs = "/qn /norestart"; return true; }
            if (Regex.IsMatch(all, @"MSXML", RegexOptions.IgnoreCase)) { fileRegex = @"^msxml(?!6).*\.msi$"; instType = "Msi"; silentArgs = "/qn /norestart"; return true; }
            if (Regex.IsMatch(all, @"MySQL\.ODBC\.51", RegexOptions.IgnoreCase)) { fileRegex = @"^MySql(?!.*connector).*\.msi$"; instType = "Msi"; silentArgs = "/qn /norestart"; return true; }
            if (Regex.IsMatch(all, @"MySQLConnectorODBC", RegexOptions.IgnoreCase)) { fileRegex = @"^mysql-connector-odbc.*\.(msi|exe)$"; instType = "Msi"; silentArgs = "/qn /norestart"; return true; }
            if (Regex.IsMatch(all, @"VSTORuntime", RegexOptions.IgnoreCase)) { if (_vcAioInstalledThisSession) return false; fileRegex = @"^VisualCppRedist_AIO.*\.exe$"; silentArgs = "/aiT /gm2"; return true; }
            if (Regex.IsMatch(all, @"Python\.Python", RegexOptions.IgnoreCase)) { fileRegex = @"^python-3\..*\.exe$"; silentArgs = "/quiet InstallAllUsers=1 PrependPath=1"; return true; }
            if (Regex.IsMatch(all, @"Temurin|Java", RegexOptions.IgnoreCase)) { fileRegex = @"^(OpenJDK|jdk|jre).*\.(msi|exe)$"; silentArgs = "/qn /norestart"; return true; }
            if (Regex.IsMatch(all, @"NodeJS", RegexOptions.IgnoreCase)) { fileRegex = @"^node-v.*\.(msi|exe)$"; silentArgs = "/qn /norestart"; return true; }
            if (Regex.IsMatch(all, @"VCRedist\.", RegexOptions.IgnoreCase)) { fileRegex = @"^VisualCppRedist_AIO.*\.exe$"; silentArgs = "/ai /gm2"; return true; }
            return false;
        }

        private static async Task<bool> TryInstallFromDriveFallbackAsync(string pkgName, List<string> wingetIds, string arch, List<DriveFolderEntry> driveFiles, string localDir, AppLogger logger)
        {
            string regex, instType, args; bool isWinRar;
            if (!MapWingetToDriveFallback(pkgName, wingetIds, arch, out regex, out instType, out args, out isWinRar)) return false;

            // Always check localDir (Installers\ on USB/PC) FIRST before downloading from Google Drive!
            if (!string.IsNullOrWhiteSpace(localDir) && Directory.Exists(localDir))
            {
                FileInfo localHit = new DirectoryInfo(localDir).GetFiles()
                    .Where(f => Regex.IsMatch(f.Name, regex, RegexOptions.IgnoreCase))
                    .OrderByDescending(f => NativeHelpers.ParseLooseVersion(f.Name))
                    .FirstOrDefault();
                if (localHit != null)
                {
                    string lType = localHit.Extension.Equals(".msi", StringComparison.OrdinalIgnoreCase) ? "Msi" : instType;
                    string lArgs = lType == "Msi" ? "/qn /norestart" : args;
                    await ExecuteInstallerBinaryAsync(pkgName + " (Local)", localHit.FullName, lType, lArgs, isWinRar, localDir, logger);
                    return true;
                }
            }
            if (driveFiles == null || driveFiles.Count == 0) return false;

            DriveFolderEntry hit = OnlinePackageManager.FindBestDriveFile(driveFiles, regex);
            if (hit == null) return false;

            if (hit.FileName.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)) { instType = "Msi"; args = "/qn /norestart"; }
            else if (Regex.IsMatch(hit.FileName, @"\.(appx|appxbundle|msix|msixbundle)$", RegexOptions.IgnoreCase)) { instType = "Appx"; }

            string tmpDir = Path.Combine(Path.GetTempPath(), "iBogy_fb_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmpDir);
            try
            {
                string dlPath = Path.Combine(tmpDir, hit.FileName);
                logger.Info(pkgName + ": official link unavailable - downloading backup from iBogy Drive Installers (" + hit.FileName + ")...");
                if (await OnlinePackageManager.DownloadFileAsync(hit.DownloadUrl, dlPath, "", logger, pkgName + " (Drive Backup)"))
                {
                    await ExecuteInstallerBinaryAsync(pkgName + " (Drive Backup)", dlPath, instType, args, isWinRar, localDir, logger);
                    return true;
                }
            }
            catch (Exception ex) { logger.Warn("Drive backup fallback error for " + pkgName + ": " + ex.Message); }
            finally { try { Directory.Delete(tmpDir, true); } catch { } }
            return false;
        }

        public static async Task RunOnlineManifestInstallsAsync(string manifestUrl, string driveInstallersFolderUrl, string appDir, string localDir, AppLogger logger)
        {
            bool online = await WaitInternetAsync(10);
            List<DriveFolderEntry> driveFiles = new List<DriveFolderEntry>();
            if (online && !string.IsNullOrWhiteSpace(driveInstallersFolderUrl))
            {
                logger.SetStatus("Checking iBogy Cloud Drive Installers folder (HEVC & Cloud Extras) ...");
                driveFiles = await OnlinePackageManager.ListPublicDriveFolderAsync(driveInstallersFolderUrl, logger);

                // If no explicit manifestUrl was set, auto-load manifest.json if dropped inside the Drive Installers folder!
                if (string.IsNullOrWhiteSpace(manifestUrl))
                {
                    DriveFolderEntry mEntry = OnlinePackageManager.FindBestDriveFile(driveFiles, @"^manifest\.json$");
                    if (mEntry != null) manifestUrl = mEntry.DownloadUrl;
                }

                // Auto-install latest HEVC Video Extension directly from iBogy Cloud Drive (if not already present!)
                await InstallCloudDriveHevcAsync(driveFiles, logger);
            }
            logger.SetSubProgress(0.30);

            List<OnlineManifestPackage> pkgs = await OnlinePackageManager.LoadOnlineManifestAsync(manifestUrl, appDir, logger);
            if (pkgs.Count == 0)
            {
                logger.Info("Cloud Extras checked (official sources & Drive Installers fallback ready).");
                logger.SetSubProgress(1.0);
                return;
            }
            if (!online)
            {
                logger.Warn("Offline - skipping online manifest downloads.");
                logger.AddResult("Online manifest packages", "SKIP", "Offline");
                logger.SetSubProgress(1.0);
                return;
            }

            string cacheDir = Path.Combine(Path.GetTempPath(), "iBogy_dl_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(cacheDir);
            string wg = NativeHelpers.GetWingetPath();
            try
            {
                for (int i = 0; i < pkgs.Count; i++)
                {
                    logger.SetSubProgress((double)i / pkgs.Count);
                    OnlineManifestPackage pkg = pkgs[i];
                    try
                    {
                        if (!string.IsNullOrWhiteSpace(pkg.DetectNameRegex) && OnlinePackageManager.TestInstalledName(pkg.DetectNameRegex, pkg.MinVersion))
                        {
                            logger.Info(pkg.Name + ": already installed - skipped download.");
                            logger.AddResult("Online " + pkg.Name, "SKIP", "Already installed");
                            continue;
                        }

                        // Hybrid check: if local folder already has the exact file, use it offline!
                        if (!string.IsNullOrWhiteSpace(localDir) && !string.IsNullOrWhiteSpace(pkg.FileName))
                        {
                            string localFile = Path.Combine(localDir, pkg.FileName);
                            if (File.Exists(localFile))
                            {
                                logger.Info(pkg.Name + ": found locally in Installers\\ - using offline copy.");
                                await ExecuteInstallerBinaryAsync(pkg.Name, localFile, pkg.Type, pkg.Args, pkg.IsWinRar, localDir, logger);
                                continue;
                            }
                        }

                        bool downloaded = false;
                        string fn = string.IsNullOrWhiteSpace(pkg.FileName) ? ("pkg_" + i + ".exe") : pkg.FileName;
                        string dlPath = Path.Combine(cacheDir, fn);

                        if (!string.IsNullOrWhiteSpace(pkg.Url))
                            downloaded = await OnlinePackageManager.DownloadFileAsync(pkg.Url, dlPath, pkg.Sha256, logger, pkg.Name);
                        if (!downloaded && !string.IsNullOrWhiteSpace(pkg.FallbackUrl))
                            downloaded = await OnlinePackageManager.DownloadFileAsync(pkg.FallbackUrl, dlPath, pkg.Sha256, logger, pkg.Name + " (fallback)");

                        if (downloaded && File.Exists(dlPath))
                        {
                            await ExecuteInstallerBinaryAsync(pkg.Name, dlPath, pkg.Type, pkg.Args, pkg.IsWinRar, localDir, logger);
                            try { File.Delete(dlPath); } catch { }
                        }
                        else if (!string.IsNullOrWhiteSpace(pkg.WingetId) && !string.IsNullOrEmpty(wg))
                        {
                            logger.Info(pkg.Name + ": falling back to winget (" + pkg.WingetId + ") ...");
                            ProcResult wr = await NativeHelpers.RunProcessAsync(wg,
                                string.Format("install --id {0} --exact --source winget --silent --accept-package-agreements --accept-source-agreements", pkg.WingetId),
                                1500, logger, "winget " + pkg.WingetId, true);
                            if (wr.ExitCode == 0 || wr.ExitCode == 3010 || wr.ExitCode == 2316632161L || wr.ExitCode == 2316632107L || wr.ExitCode == 2316632110L)
                            {
                                logger.Ok(pkg.Name + " -> OK [winget: " + pkg.WingetId + "]");
                                logger.AddResult("Online " + pkg.Name, "OK", "winget fallback");
                            }
                            else
                            {
                                logger.Warn(pkg.Name + ": winget fallback exit " + wr.ExitCode);
                                logger.AddResult("Online " + pkg.Name, "WARN", "Exit " + wr.ExitCode);
                            }
                        }
                        else
                        {
                            logger.Warn(pkg.Name + ": download failed and no winget fallback.");
                            logger.AddResult("Online " + pkg.Name, "WARN", "Download failed");
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.Error("Online " + pkg.Name + ": " + ex.Message);
                        logger.AddResult("Online " + pkg.Name, "FAIL", ex.Message);
                    }
                }
            }
            finally
            {
                try { Directory.Delete(cacheDir, true); } catch { }
            }
            logger.SetSubProgress(1.0);
        }

        // =========================================================================
        // 12. WINGET SDKS & RUNTIMES (Semantic Version Sort + Node.js LTS)
        // =========================================================================
        internal static async Task<List<string>> DiscoverLatestWingetIdsAsync(string wg, string queryPrefix, string regexId, string[] fallbacks)
        {
            List<string> result = new List<string>();
            try
            {
                ProcResult r = await NativeHelpers.RunProcessAsync(wg, "search --id " + queryPrefix + " --source winget --accept-source-agreements", 35, null, null, true);
                if (!r.TimedOut && !string.IsNullOrWhiteSpace(r.StdOut))
                {
                    HashSet<string> uniq = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (Match m in Regex.Matches(r.StdOut, regexId)) uniq.Add(m.Value);
                    List<string> found = new List<string>(uniq);
                    if (found.Count > 0)
                    {
                        // True semantic Version sort: 3.15 > 3.14 > ... > 3.9!
                        found.Sort((a, b) => NativeHelpers.ParseLooseVersion(b).CompareTo(NativeHelpers.ParseLooseVersion(a)));
                        result.AddRange(found);
                    }
                }
            }
            catch { }
            foreach (string fb in fallbacks) { if (!result.Contains(fb)) result.Add(fb); }
            return result;
        }

        internal static async Task<bool> InstallPlatformToolsFromZipAsync(string zipPath, AppLogger logger)
        {
            string dest = @"C:\platform-tools";
            string adbExe = Path.Combine(dest, "adb.exe");
            if (File.Exists(adbExe))
            {
                await Task.Run(() => EnsureFolderInSystemPath(dest));
                if (logger != null) logger.Ok("Android Platform Tools (ADB/Fastboot): already present at " + dest);
                return true;
            }
            string tmpOut = Path.Combine(Path.GetTempPath(), "iBogy_ptout_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                await ExtractZipAsync(zipPath, tmpOut);
                string srcPt = Path.Combine(tmpOut, "platform-tools");
                if (!Directory.Exists(srcPt)) srcPt = tmpOut;
                Directory.CreateDirectory(dest);
                foreach (string f in Directory.GetFiles(srcPt, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(srcPt.Length).TrimStart('\\');
                    string dstFile = Path.Combine(dest, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dstFile));
                    File.Copy(f, dstFile, true);
                }
                EnsureFolderInSystemPath(dest);
                if (File.Exists(adbExe))
                {
                    if (logger != null)
                    {
                        logger.Ok("Android Platform Tools installed offline from ZIP to " + dest + " & added to PATH.");
                        logger.AddResult("Install Android Platform Tools", "OK", "Offline ZIP");
                    }
                    return true;
                }
            }
            catch (Exception ex) { if (logger != null) logger.Warn("Offline Platform Tools note: " + ex.Message); }
            finally { try { Directory.Delete(tmpOut, true); } catch { } }
            return false;
        }

        private static async Task<bool> InstallGooglePlatformToolsDirectAsync(AppLogger logger)
        {
            string dest = @"C:\platform-tools";
            string adbExe = Path.Combine(dest, "adb.exe");
            if (File.Exists(adbExe))
            {
                await Task.Run(() => EnsureFolderInSystemPath(dest));
                if (logger != null) logger.Ok("Android Platform Tools (ADB/Fastboot): already present at " + dest);
                return true;
            }
            if (!await WaitInternetAsync(5)) return false;
            string tmpZip = Path.Combine(Path.GetTempPath(), "iBogy_pt_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".zip");
            try
            {
                if (await OnlinePackageManager.DownloadFileAsync("https://dl.google.com/android/repository/platform-tools-latest-windows.zip", tmpZip, "", logger, "Google Platform Tools (ADB)"))
                    return await InstallPlatformToolsFromZipAsync(tmpZip, logger);
            }
            catch (Exception ex) { if (logger != null) logger.Warn("Direct Platform Tools note: " + ex.Message); }
            finally { try { File.Delete(tmpZip); } catch { } }
            return false;
        }

        private static void EnsureFolderInSystemPath(string folder)
        {
            try
            {
                // Preserve REG_EXPAND_SZ (ExpandString) AND unexpanded %SystemRoot% / %ProgramFiles% tokens!
                RegistryView view = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default;
                using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (RegistryKey k = root.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", true))
                {
                    if (k == null) return;
                    string cur = Convert.ToString(k.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) ?? "");
                    bool has = false;
                    foreach (string part in cur.Split(';'))
                    {
                        if (string.Equals(part.Trim().TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                        { has = true; break; }
                    }
                    if (!has)
                    {
                        string next = string.IsNullOrEmpty(cur) ? folder : (cur.TrimEnd(';') + ";" + folder);
                        k.SetValue("Path", next, RegistryValueKind.ExpandString);
                        NativeHelpers.BroadcastEnvironmentChange();
                    }
                }
            }
            catch { }
        }

        private static async Task<bool> InstallGoogleChromeDirectAsync(AppLogger logger)
        {
            if (!await WaitInternetAsync(5)) return false;
            string url = Environment.Is64BitOperatingSystem
                ? "https://dl.google.com/dl/chrome/install/googlechromestandaloneenterprise64.msi"
                : "https://dl.google.com/dl/chrome/install/googlechromestandaloneenterprise.msi";
            string tmpMsi = Path.Combine(Path.GetTempPath(), "iBogy_chrome_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".msi");
            try
            {
                if (logger != null) logger.Info("Google Chrome: winget hash/source mismatch — falling back to official Google standalone MSI...");
                if (await OnlinePackageManager.DownloadFileAsync(url, tmpMsi, "", logger, "Google Chrome (Official MSI)"))
                {
                    ProcResult r = await NativeHelpers.RunProcessAsync(
                        Path.Combine(Environment.SystemDirectory, "msiexec.exe"),
                        string.Format("/i \"{0}\" /qn /norestart", tmpMsi),
                        600, logger, "Google Chrome Official MSI", false);
                    if (r.ExitCode == 0 || r.ExitCode == 3010 || r.ExitCode == 1638)
                    {
                        if (logger != null) logger.Ok("Google Chrome installed cleanly via official dl.google.com MSI.");
                        return true;
                    }
                }
            }
            catch (Exception ex) { if (logger != null) logger.Warn("Google Chrome direct MSI note: " + ex.Message); }
            finally { try { File.Delete(tmpMsi); } catch { } }
            return false;
        }

        private static async Task<bool> InstallVisualCpp2008DirectAsync(bool is64, AppLogger logger)
        {
            if (!await WaitInternetAsync(5)) return false;
            string url = is64
                ? "https://download.microsoft.com/download/5/D/8/5D8C65CB-C849-4025-8E95-C3966CAFD8AE/vcredist_x64.exe"
                : "https://download.microsoft.com/download/5/D/8/5D8C65CB-C849-4025-8E95-C3966CAFD8AE/vcredist_x86.exe";
            string tag = is64 ? "Visual C++ 2008 x64" : "Visual C++ 2008 x86";
            string tmpExe = Path.Combine(Path.GetTempPath(), "iBogy_vc2008_" + (is64 ? "x64_" : "x86_") + Guid.NewGuid().ToString("N").Substring(0, 6) + ".exe");
            try
            {
                if (await OnlinePackageManager.DownloadFileAsync(url, tmpExe, "", logger, tag + " (Microsoft Official)"))
                {
                    ProcResult r = await NativeHelpers.RunProcessAsync(tmpExe, "/q", 300, logger, tag + " Direct Force-Repair", false);
                    if (r.ExitCode == 0 || r.ExitCode == 3010)
                    {
                        if (logger != null) logger.Ok(tag + ": force-repaired directly via official Microsoft installer.");
                        return true;
                    }
                }
            }
            catch (Exception ex) { if (logger != null) logger.Warn(tag + " direct repair note: " + ex.Message); }
            finally { try { File.Delete(tmpExe); } catch { } }
            return false;
        }

        private static async Task<Tuple<bool, long, string>> ForceInstallOrRepairWingetIdAsync(string wg, string id, string arch, bool forceMode, AppLogger logger)
        {
            string a = string.Format("install --id {0} --exact --source winget --silent --accept-package-agreements --accept-source-agreements", id);
            if (forceMode) a += " --force";
            if (!string.IsNullOrEmpty(arch)) a += " --architecture " + arch;

            ProcResult r = await NativeHelpers.RunProcessAsync(wg, a, 1500, logger, "winget " + id, true);
            if (r.TimedOut) return Tuple.Create(false, r.ExitCode, "timed out");
            if (r.ExitCode == 0 || r.ExitCode == 3010)
                return Tuple.Create(true, r.ExitCode, id + (forceMode ? " (force-installed)" : ""));

            // On 64-bit Windows, winget sometimes skips x86 .NET runtimes as "already installed" when x64 exists — force side-by-side x86!
            if (!forceMode && string.Equals(arch, "x86", StringComparison.OrdinalIgnoreCase) && Environment.Is64BitOperatingSystem
                && (r.ExitCode == 2316632107L || r.ExitCode == 2316632161L || r.ExitCode == 2316632333L)
                && !IsCommonRuntimeAlreadyInstalledFast(id, "x86"))
            {
                ProcResult rf = await NativeHelpers.RunProcessAsync(wg, a + " --force", 1500, logger, "winget " + id + " (x86)", true);
                if (!rf.TimedOut && (rf.ExitCode == 0 || rf.ExitCode == 3010))
                    return Tuple.Create(true, rf.ExitCode, id + " (x86 side-by-side)");
            }

            // If winget reports "already installed" (2316632333 / 0x8A15010D) while forcing old/core SDKs -> try native `winget repair`!
            if (r.ExitCode == 2316632333L || (forceMode && (r.ExitCode == 2316632161L || r.ExitCode == 2316632107L || r.ExitCode == 2316632110L)))
            {
                if (forceMode)
                {
                    string repArgs = string.Format("repair --id {0} --exact --source winget --silent --accept-package-agreements --accept-source-agreements", id);
                    ProcResult rr = await NativeHelpers.RunProcessAsync(wg, repArgs, 1200, logger, "winget repair " + id, true);
                    if (rr.ExitCode == 0 || rr.ExitCode == 3010)
                        return Tuple.Create(true, rr.ExitCode, id + " (repaired)");

                    // Direct official Microsoft installer fallback for VC++ 2008 x86 / x64 (where winget refuses overwrite!)
                    if (string.Equals(id, "Microsoft.VCRedist.2008.x86", StringComparison.OrdinalIgnoreCase) && await InstallVisualCpp2008DirectAsync(false, logger))
                        return Tuple.Create(true, 0L, "Microsoft Official Direct EXE (repaired)");
                    if (string.Equals(id, "Microsoft.VCRedist.2008.x64", StringComparison.OrdinalIgnoreCase) && await InstallVisualCpp2008DirectAsync(true, logger))
                        return Tuple.Create(true, 0L, "Microsoft Official Direct EXE (repaired)");
                }
                return Tuple.Create(true, r.ExitCode, id + " (already installed / verified)");
            }

            if (r.ExitCode == 2316632161L || r.ExitCode == 2316632107L || r.ExitCode == 2316632110L)
                return Tuple.Create(true, r.ExitCode, id + " (already installed / up-to-date)");

            // Direct official Google Platform Tools ZIP fallback (fixes admin-context error 2316632189 / 0x8A15007D!)
            if (string.Equals(id, "Google.PlatformTools", StringComparison.OrdinalIgnoreCase) && await InstallGooglePlatformToolsDirectAsync(logger))
                return Tuple.Create(true, 0L, "dl.google.com (C:\\platform-tools)");

            return Tuple.Create(false, r.ExitCode, "exit " + r.ExitCode);
        }

        private static async Task<bool> InstallVstoRuntimeDirectAsync(AppLogger logger)
        {
            if (!await WaitInternetAsync(5)) return false;
            string url = "https://aka.ms/vs/17/release/vstor_redist.exe";
            string tmpExe = Path.Combine(Path.GetTempPath(), "iBogy_vsto_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".exe");
            try
            {
                if (await OnlinePackageManager.DownloadFileAsync(url, tmpExe, "", logger, "Microsoft VSTO Runtime (Official)"))
                {
                    ProcResult r = await NativeHelpers.RunProcessAsync(tmpExe, "/q /norestart", 600, logger, "Installing VSTO Runtime", false);
                    OnlinePackageManager.ClearCaches();
                    if (r.ExitCode == 0 || r.ExitCode == 3010 || OnlinePackageManager.TestVstoInstalled())
                    {
                        if (logger != null) logger.Ok("Microsoft VSTO Runtime installed cleanly.");
                        return true;
                    }
                }
            }
            catch (Exception ex) { if (logger != null) logger.Warn("VSTO direct installer note: " + ex.Message); }
            finally { try { File.Delete(tmpExe); } catch { } }
            return false;
        }

        private static async Task<bool> InstallIdmDirectAsync(AppLogger logger)
        {
            if (!await WaitInternetAsync(5)) return false;
            string url = "https://download.internetdownloadmanager.com/idman643build20.exe";
            string tmpExe = Path.Combine(Path.GetTempPath(), "iBogy_idm_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".exe");
            try
            {
                if (await OnlinePackageManager.DownloadFileAsync(url, tmpExe, "", logger, "Internet Download Manager (Official)"))
                {
                    ProcResult r = await NativeHelpers.RunProcessAsync(tmpExe, "/skipdlgs", 600, logger, "Installing IDM", false);
                    OnlinePackageManager.ClearCaches();
                    if (r.ExitCode == 0 || r.ExitCode == 3010 || OnlinePackageManager.TestIdmInstalled())
                    {
                        if (logger != null) logger.Ok("Internet Download Manager installed via official Tonec installer.");
                        return true;
                    }
                }
            }
            catch (Exception ex) { if (logger != null) logger.Warn("IDM direct installer note: " + ex.Message); }
            finally { try { File.Delete(tmpExe); } catch { } }
            return false;
        }

        private static string ComputeFileSha256Hex(string filePath)
        {
            try
            {
                if (!File.Exists(filePath)) return "";
                using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                using (FileStream fs = File.OpenRead(filePath))
                {
                    byte[] hash = sha.ComputeHash(fs);
                    StringBuilder sb = new StringBuilder(hash.Length * 2);
                    for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return ""; }
        }

        private static bool HasPeHeader(string filePath)
        {
            try
            {
                using (FileStream fs = File.OpenRead(filePath))
                {
                    if (fs.Length < 20480) return false;
                    return fs.ReadByte() == 0x4D && fs.ReadByte() == 0x5A; // MZ
                }
            }
            catch { return false; }
        }

        private static async Task<string> FetchRemoteSha256Async(string shaUrl)
        {
            try
            {
                NativeHelpers.EnableModernTls();
                using (System.Net.Http.HttpClientHandler handler = new System.Net.Http.HttpClientHandler { AllowAutoRedirect = true })
                using (System.Net.Http.HttpClient http = new System.Net.Http.HttpClient(handler))
                {
                    http.Timeout = TimeSpan.FromSeconds(6);
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("iBogy/" + AppConfig.Version);
                    string text = await http.GetStringAsync(shaUrl);
                    Match m = Regex.Match(text ?? "", @"\b([0-9a-fA-F]{64})\b");
                    if (m.Success) return m.Groups[1].Value.ToLowerInvariant();
                }
            }
            catch { }
            return "";
        }

        private static void StopRunningAssistProcesses()
        {
            foreach (string procName in new string[] { "iBogyAssist", "iBogyKeyFix" })
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(procName))
                    {
                        using (p)
                        {
                            try { p.Kill(); p.WaitForExit(3000); } catch { }
                        }
                    }
                }
                catch { }
            }
        }

        public static async Task<bool> InstallOrLaunchAssistAsync(AppConfig config, string appDir, bool enableStartup, bool silentTray, AppLogger logger)
        {
            string avName = "Microsoft Defender Antivirus";
            try { avName = DiagnosticsService.GetCurrentAntivirusInfo().Name; } catch { }
            int osBuild = Environment.OSVersion.Version.Build;
            string osLabel = (osBuild >= 22000 ? "Windows 11" : "Windows 10") + " Build " + osBuild;

            try
            {
                string baseDir = !string.IsNullOrEmpty(appDir) ? appDir : AppDomain.CurrentDomain.BaseDirectory;
                string canonDir = GetCanonicalAssistDir();
                string targetExe = Path.Combine(canonDir, "iBogyAssist.exe");
                string seedExe = Path.Combine(baseDir, "iBogyAssist.exe");
                string downloadsExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "iBogyAssist.exe");

                // Migrate existing settings (.ini) from beside iBogy.exe into canonical folder on first relocation
                try
                {
                    string canonIni = Path.Combine(canonDir, "iBogyAssist.ini");
                    if (!File.Exists(canonIni))
                    {
                        string srcIni = Path.Combine(baseDir, "iBogyAssist.ini");
                        if (!File.Exists(srcIni)) srcIni = Path.Combine(baseDir, "iBogyKeyFix.ini");
                        if (File.Exists(srcIni)) File.Copy(srcIni, canonIni, false);
                    }
                }
                catch { }

                // Seed canonical EXE from local USB / side-by-side copy if missing or newer
                if (File.Exists(seedExe) && new FileInfo(seedExe).Length > 20480
                    && !string.Equals(Path.GetFullPath(seedExe), Path.GetFullPath(targetExe), StringComparison.OrdinalIgnoreCase))
                {
                    bool needSeed = !File.Exists(targetExe) || new FileInfo(targetExe).Length <= 20480;
                    if (!needSeed)
                    {
                        string sVer = "", tVer = "";
                        try { sVer = FileVersionInfo.GetVersionInfo(seedExe).FileVersion ?? ""; } catch { }
                        try { tVer = FileVersionInfo.GetVersionInfo(targetExe).FileVersion ?? ""; } catch { }
                        if (!string.IsNullOrWhiteSpace(sVer) && !string.IsNullOrWhiteSpace(tVer) && UpdateService.CompareVersions(sVer, tVer) > 0)
                            needSeed = true;
                        else if (string.Equals(sVer, tVer, StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(ComputeFileSha256Hex(seedExe), ComputeFileSha256Hex(targetExe), StringComparison.OrdinalIgnoreCase)
                            && File.GetLastWriteTimeUtc(seedExe) >= File.GetLastWriteTimeUtc(targetExe))
                            needSeed = true;
                    }
                    if (needSeed)
                    {
                        StopRunningAssistProcesses();
                        for (int a = 0; a < 8; a++)
                        {
                            try { File.Copy(seedExe, targetExe, true); break; }
                            catch { System.Threading.Thread.Sleep(250); }
                        }
                    }
                }

                if ((!File.Exists(targetExe) || new FileInfo(targetExe).Length <= 10240)
                    && File.Exists(downloadsExe) && new FileInfo(downloadsExe).Length > 10240)
                {
                    targetExe = downloadsExe;
                }

                string repo = (config != null && !string.IsNullOrWhiteSpace(config.GitHubRepoUrl))
                    ? config.GitHubRepoUrl.Trim().TrimEnd('/')
                    : "https://github.com/mostafasalem423/iBogy";
                string dlUrl = repo + "/releases/latest/download/iBogyAssist.exe";
                string shaUrl = repo + "/releases/latest/download/iBogyAssist.exe.sha256";

                bool hasLocal = File.Exists(targetExe) && new FileInfo(targetExe).Length > 20480;
                string localSha = hasLocal ? ComputeFileSha256Hex(targetExe) : "";
                string localVer = "";
                if (hasLocal)
                {
                    try { localVer = FileVersionInfo.GetVersionInfo(targetExe).FileVersion ?? ""; } catch { }
                }
                string remoteSha = "";

                bool online = await WaitInternetAsync(hasLocal ? 3 : 6);
                if (online)
                    remoteSha = await FetchRemoteSha256Async(shaUrl);

                bool needDownload = !hasLocal || (!string.IsNullOrEmpty(remoteSha) && !string.Equals(localSha, remoteSha, StringComparison.OrdinalIgnoreCase));
                if (needDownload && hasLocal && online && !string.IsNullOrWhiteSpace(localVer))
                {
                    try
                    {
                        UpdateCheckResult rel = await UpdateService.CheckForUpdateAsync(config, null);
                        if (rel != null && rel.Success && !string.IsNullOrWhiteSpace(rel.LatestVersion)
                            && UpdateService.CompareVersions(localVer, rel.LatestVersion) > 0)
                        {
                            needDownload = false;
                            if (logger != null) logger.Info("Keeping newer local iBOGY Assist v" + localVer + " (latest release is v" + rel.LatestVersion + ").");
                        }
                    }
                    catch { }
                }
                if (needDownload)
                {
                    if (!online)
                    {
                        if (!hasLocal)
                        {
                            if (logger != null) logger.Warn("iBOGY Assist: offline and iBogyAssist.exe is not next to iBogy.exe.");
                            return false;
                        }
                    }
                    else
                    {
                        if (logger != null)
                        {
                            if (hasLocal) logger.Info("Updating iBOGY Assist to latest version (SHA-256 mismatch)...");
                            else logger.Info("Downloading official iBOGY Assist from GitHub Releases...");
                        }

                        string tempNew = targetExe + ".new";
                        bool downloaded = await OnlinePackageManager.DownloadFileAsync(dlUrl, tempNew, "", logger, "iBOGY Assist");
                        if (downloaded && !File.Exists(tempNew))
                        {
                            if (logger != null)
                            {
                                logger.Warn("[AV_BLOCK] Antivirus=" + avName + " | OS=" + osLabel + " | Target=iBogyAssist.exe | Reason=FileRemovedAfterDownload");
                                logger.AddResult("iBOGY Assist", "WARN", "AV_BLOCK:" + avName + ":Removed");
                            }
                            if (!hasLocal) return false;
                        }
                        else if (!downloaded || !File.Exists(tempNew) || new FileInfo(tempNew).Length <= 20480)
                        {
                            try { if (File.Exists(tempNew)) File.Delete(tempNew); } catch { }
                            try { Directory.CreateDirectory(Path.GetDirectoryName(downloadsExe)); } catch { }
                            tempNew = downloadsExe + ".new";
                            downloaded = await OnlinePackageManager.DownloadFileAsync(dlUrl, tempNew, "", logger, "iBOGY Assist");
                            if (downloaded && File.Exists(tempNew)) targetExe = downloadsExe;
                        }

                        if (downloaded && File.Exists(tempNew) && HasPeHeader(tempNew))
                        {
                            string newSha = ComputeFileSha256Hex(tempNew);
                            string newVer = "";
                            try { newVer = FileVersionInfo.GetVersionInfo(tempNew).FileVersion ?? ""; } catch { }
                            bool wouldDowngrade = hasLocal && !string.IsNullOrWhiteSpace(localVer) && !string.IsNullOrWhiteSpace(newVer)
                                && UpdateService.CompareVersions(localVer, newVer) > 0;
                            if (wouldDowngrade)
                            {
                                try { if (File.Exists(tempNew)) File.Delete(tempNew); } catch { }
                                if (logger != null) logger.Info("Skipped older iBOGY Assist download (v" + newVer + " < local v" + localVer + ").");
                            }
                            else if (string.IsNullOrEmpty(remoteSha) || string.Equals(newSha, remoteSha, StringComparison.OrdinalIgnoreCase))
                            {
                                StopRunningAssistProcesses();
                                bool replaced = false;
                                for (int attempt = 0; attempt < 10; attempt++)
                                {
                                    try
                                    {
                                        File.Copy(tempNew, targetExe, true);
                                        replaced = true;
                                        break;
                                    }
                                    catch { System.Threading.Thread.Sleep(250); }
                                }
                                try { if (File.Exists(tempNew)) File.Delete(tempNew); } catch { }
                                if (replaced)
                                {
                                    hasLocal = true;
                                    localSha = newSha;
                                    if (logger != null) logger.Ok("Updated iBOGY Assist to latest verified build (SHA256=" + (newSha.Length >= 8 ? newSha.Substring(0, 8) : newSha) + ").");
                                }
                                else if (logger != null) logger.Warn("Could not overwrite running iBogyAssist.exe — launching existing copy.");
                            }
                            else
                            {
                                try { if (File.Exists(tempNew)) File.Delete(tempNew); } catch { }
                                if (logger != null) logger.Warn("iBOGY Assist download SHA-256 mismatch — keeping existing file.");
                            }
                        }
                        else
                        {
                            try { if (File.Exists(tempNew)) File.Delete(tempNew); } catch { }
                            if (!hasLocal)
                            {
                                if (logger != null) logger.Warn("Could not download iBogyAssist.exe from GitHub Releases.");
                                return false;
                            }
                        }
                    }
                }

                if (!File.Exists(targetExe)) return false;
                if (string.IsNullOrEmpty(localSha)) localSha = ComputeFileSha256Hex(targetExe);
                string shortSha = localSha.Length >= 8 ? localSha.Substring(0, 8) : "unknown";
                string fileVer = "";
                try { fileVer = FileVersionInfo.GetVersionInfo(targetExe).FileVersion ?? ""; } catch { }

                StopRunningAssistProcesses();
                string launchArgs = enableStartup ? "--autostart-on" : "";
                if (silentTray) launchArgs = (launchArgs + " --silent").Trim();
                Process.Start(new ProcessStartInfo(targetExe, launchArgs) { UseShellExecute = true });
                if (logger != null)
                {
                    logger.Ok("iBOGY Assist installed to '" + Path.GetDirectoryName(targetExe) + "' (v" + fileVer + ", SHA256=" + shortSha + ")" + (enableStartup ? " + auto-starts with Windows." : "."));
                    logger.AddResult("iBOGY Assist", "OK", "Active v" + fileVer + " (" + shortSha + ")");
                }
                return true;
            }
            catch (System.ComponentModel.Win32Exception wex)
            {
                if (wex.NativeErrorCode == 225 || wex.NativeErrorCode == 226)
                {
                    if (logger != null)
                    {
                        logger.Warn("[AV_BLOCK] Antivirus=" + avName + " | OS=" + osLabel + " | Target=iBogyAssist.exe | Win32Error=" + wex.NativeErrorCode);
                        logger.AddResult("iBOGY Assist", "WARN", "AV_BLOCK:" + avName + ":Err" + wex.NativeErrorCode);
                    }
                }
                else
                {
                    if (logger != null) logger.Warn("iBOGY Assist launch error (" + wex.NativeErrorCode + "): " + wex.Message);
                }
                return false;
            }
            catch (Exception ex)
            {
                if (logger != null) logger.Warn("iBOGY Assist launch warning: " + ex.Message);
                return false;
            }
        }

        private static bool IsCommonRuntimeAlreadyInstalledFast(string wingetId, string arch)
        {
            if (string.IsNullOrEmpty(wingetId)) return false;
            bool isX86 = string.Equals(arch, "x86", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(wingetId, "Microsoft.DotNet.DesktopRuntime.5", StringComparison.OrdinalIgnoreCase))
                return isX86 ? OnlinePackageManager.TestDotnetRuntimeX86("Microsoft.WindowsDesktop.App", "5.0.0") : OnlinePackageManager.TestDotnetRuntime("Microsoft.WindowsDesktop.App", "5.0.0");
            if (string.Equals(wingetId, "Microsoft.DotNet.DesktopRuntime.6", StringComparison.OrdinalIgnoreCase))
                return isX86 ? OnlinePackageManager.TestDotnetRuntimeX86("Microsoft.WindowsDesktop.App", "6.0.0") : OnlinePackageManager.TestDotnetRuntime("Microsoft.WindowsDesktop.App", "6.0.0");
            if (string.Equals(wingetId, "Microsoft.DotNet.DesktopRuntime.7", StringComparison.OrdinalIgnoreCase))
                return isX86 ? OnlinePackageManager.TestDotnetRuntimeX86("Microsoft.WindowsDesktop.App", "7.0.0") : OnlinePackageManager.TestDotnetRuntime("Microsoft.WindowsDesktop.App", "7.0.0");
            if (string.Equals(wingetId, "Microsoft.DotNet.DesktopRuntime.8", StringComparison.OrdinalIgnoreCase))
                return isX86 ? OnlinePackageManager.TestDotnetRuntimeX86("Microsoft.WindowsDesktop.App", "8.0.0") : OnlinePackageManager.TestDotnetRuntime("Microsoft.WindowsDesktop.App", "8.0.0");
            if (string.Equals(wingetId, "Microsoft.DotNet.DesktopRuntime.9", StringComparison.OrdinalIgnoreCase))
                return isX86 ? OnlinePackageManager.TestDotnetRuntimeX86("Microsoft.WindowsDesktop.App", "9.0.0") : OnlinePackageManager.TestDotnetRuntime("Microsoft.WindowsDesktop.App", "9.0.0");
            if (string.Equals(wingetId, "Microsoft.DotNet.DesktopRuntime.10", StringComparison.OrdinalIgnoreCase))
                return isX86 ? OnlinePackageManager.TestDotnetRuntimeX86("Microsoft.WindowsDesktop.App", "10.0.0") : OnlinePackageManager.TestDotnetRuntime("Microsoft.WindowsDesktop.App", "10.0.0");
            if (string.Equals(wingetId, "Microsoft.DotNet.SDK.10", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestDotnetSdk("10.0.0");
            if (string.Equals(wingetId, "Microsoft.DotNet.SDK.11", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestDotnetSdk("11.0.0");
            if (string.Equals(wingetId, "Git.Git", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestGitInstalled();
            if (string.Equals(wingetId, "GitHub.cli", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestGitHubCliInstalled();
            if (string.Equals(wingetId, "Microsoft.DirectX", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestDirectXInstalled();
            if (string.Equals(wingetId, "Microsoft.VSTORuntime", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestVstoInstalled();
            if (string.Equals(wingetId, "Tonec.InternetDownloadManager", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestIdmInstalled();
            if (string.Equals(wingetId, "Microsoft.MSXML.6", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestMsxml6Installed();
            if (string.Equals(wingetId, "MySQL.ODBC.51", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestMySqlOdbc51Installed();
            if (string.Equals(wingetId, "Oracle.MySQLConnectorODBC", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestMySqlOdbcModernInstalled();
            if (string.Equals(wingetId, "Microsoft.EdgeWebView2Runtime", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestInstalledName(@"^Microsoft Edge WebView2 Runtime", "")
                    || NativeHelpers.RegKeyExists(@"HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}");
            if (string.Equals(wingetId, "Google.PlatformTools", StringComparison.OrdinalIgnoreCase))
                return IsAdbExeAvailable();

            // Fast local check for all 12 Visual C++ Redists (2005..2022 x86/x64)
            if (wingetId.StartsWith("Microsoft.VCRedist.", StringComparison.OrdinalIgnoreCase))
            {
                bool is64 = wingetId.EndsWith(".x64", StringComparison.OrdinalIgnoreCase);
                string archRx = is64 ? @"(?:x64|64-bit)" : @"(?:x86|32-bit|\b2005 Redistributable$)";
                if (wingetId.IndexOf(".2005.", StringComparison.OrdinalIgnoreCase) >= 0)
                    return OnlinePackageManager.TestInstalledName(is64 ? @"Visual C\+\+ 2005.*\(x64\)" : @"Visual C\+\+ 2005 Redistributable(?!.*x64)", "");
                if (wingetId.IndexOf(".2008.", StringComparison.OrdinalIgnoreCase) >= 0)
                    return OnlinePackageManager.TestInstalledName(@"Visual C\+\+ 2008.*" + archRx, "");
                if (wingetId.IndexOf(".2010.", StringComparison.OrdinalIgnoreCase) >= 0)
                    return OnlinePackageManager.TestInstalledName(@"Visual C\+\+ 2010.*" + archRx, "");
                if (wingetId.IndexOf(".2012.", StringComparison.OrdinalIgnoreCase) >= 0)
                    return OnlinePackageManager.TestInstalledName(@"Visual C\+\+ 2012.*" + archRx, "");
                if (wingetId.IndexOf(".2013.", StringComparison.OrdinalIgnoreCase) >= 0)
                    return OnlinePackageManager.TestInstalledName(@"Visual C\+\+ 2013.*" + archRx, "");
                if (wingetId.IndexOf(".2015+.", StringComparison.OrdinalIgnoreCase) >= 0)
                    return OnlinePackageManager.TestVc2015PlusInstalled(is64);
            }

            // Fast local check for essential desktop apps & DevTools (allows clean SKIP across multi-ID lists!)
            if (string.Equals(wingetId, "OpenJS.NodeJS.LTS", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestInstalledName(@"^Node\.js\b", "");
            if (wingetId.StartsWith("Python.Python.3.", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestInstalledName(@"^Python 3\.\d+", "");
            if (wingetId.StartsWith("EclipseAdoptium.Temurin.", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestInstalledName(@"(?:Temurin|OpenJDK|Java.*Development Kit)", "");
            if (string.Equals(wingetId, "Google.Chrome", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestInstalledName(@"^Google Chrome$", "")
                    || File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"))
                    || File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe"));
            if (string.Equals(wingetId, "7zip.7zip", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestInstalledName(@"^7-Zip\b", "");
            if (string.Equals(wingetId, "VideoLAN.VLC", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestInstalledName(@"^VLC media player\b", "");
            if (string.Equals(wingetId, "DucFabulous.UltraViewer", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestInstalledName(@"^UltraViewer\b", "");
            if (string.Equals(wingetId, "RARLab.WinRAR", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestInstalledName(@"^WinRAR\b", "");
            if (string.Equals(wingetId, "Nvidia.PhysX", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestInstalledName(@"NVIDIA PhysX System Software", "");
            if (string.Equals(wingetId, "Nvidia.PhysXLegacy", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestInstalledName(@"NVIDIA PhysX.*Legacy", "");
            if (string.Equals(wingetId, "Microsoft.AccessDatabaseEngine.2016", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestInstalledName(@"^Microsoft Access database engine", "");
            if (string.Equals(wingetId, "Microsoft.MSXML.4", StringComparison.OrdinalIgnoreCase))
                return OnlinePackageManager.TestInstalledName(@"MSXML 4\.0", "");

            return false;
        }

        public static Task RunWingetSdkInstallsAsync(string localDir, string driveInstallersFolderUrl, SystemProfile sp, AppLogger logger)
        {
            return RunWingetSdkInstallsAsync(localDir, driveInstallersFolderUrl, sp, false, logger);
        }

        private static async Task<bool> InstallVcRedistAioFromGitHubAsync(AppLogger logger)
        {
            string url = "https://github.com/abbodi1406/vcredist/releases/latest/download/VisualCppRedist_AIO_x86_x64.exe";
            string tmpExe = Path.Combine(Path.GetTempPath(), "iBogy_VisualCppRedist_AIO.exe");
            try
            {
                if (logger != null) logger.Info("Downloading latest Visual C++ AIO (2005-2022 + VSTO) directly from abbodi1406/vcredist on GitHub...");
                if (await OnlinePackageManager.DownloadFileAsync(url, tmpExe, "", logger, "Visual C++ AIO (GitHub Latest)"))
                {
                    ProcResult r = await NativeHelpers.RunProcessAsync(tmpExe, "/ai /gm2", 600, logger, "Installing Visual C++ AIO (2005-2022 x86/x64)", false);
                    if (r.ExitCode == 0 || r.ExitCode == 3010)
                    {
                        if (logger != null)
                        {
                            logger.Ok("Visual C++ AIO (abbodi1406/vcredist latest) installed all runtimes cleanly.");
                            logger.AddResult("Visual C++ 2005-2022 AIO (GitHub)", "OK", "abbodi1406/vcredist latest");
                        }
                        return true;
                    }
                    if (logger != null) logger.Warn("Visual C++ AIO exited with code " + r.ExitCode + " — falling back to individual winget packages.");
                }
            }
            catch (Exception ex) { if (logger != null) logger.Warn("Visual C++ AIO GitHub download note: " + ex.Message); }
            finally { try { File.Delete(tmpExe); } catch { } }
            return false;
        }

        public static async Task RunWingetSdkInstallsAsync(string localDir, string driveInstallersFolderUrl, SystemProfile sp, bool includeDevTools, AppLogger logger)
        {
            OnlinePackageManager.ClearCaches();
            string wg = NativeHelpers.GetWingetPath();
            if (string.IsNullOrEmpty(wg))
                wg = await BootstrapWingetIfMissingAsync(localDir, sp, logger);

            bool hasLocalFiles = (!string.IsNullOrWhiteSpace(localDir) && Directory.Exists(localDir) && Directory.GetFiles(localDir).Length > 0);
            if (!await WaitInternetAsync(hasLocalFiles ? 3 : 15))
            {
                logger.Warn("No internet connection - skipping winget packages.");
                logger.AddResult("winget packages", "SKIP", "Offline");
                logger.SetSubProgress(1.0);
                return;
            }

            // Load Google Drive backup Installers index once (used automatically if winget is unavailable or any official link fails!)
            List<DriveFolderEntry> driveBackups = new List<DriveFolderEntry>();
            if (!string.IsNullOrWhiteSpace(driveInstallersFolderUrl))
                driveBackups = await OnlinePackageManager.ListPublicDriveFolderAsync(driveInstallersFolderUrl, null);

            bool hasWinget = !string.IsNullOrEmpty(wg);
            if (!hasWinget)
            {
                logger.Warn("winget not available on this OS build - using official direct links & Cloud Drive backup fallbacks.");
                logger.AddResult("winget CLI", "WARN", "Using direct & Drive fallbacks");
            }

            string osArch = sp.Is64BitOS ? "x64" : "x86";
            // Tuple: DisplayName, WingetIds, Arch, ForceInstall (Normal Mode = FALSE so already-installed packages skip cleanly; Virus Rescue uses Force=TRUE!)
            List<Tuple<string, List<string>, string, bool>> pkgs = new List<Tuple<string, List<string>, string, bool>>();

            // Fast All-in-One Visual C++ 2005-2026 + VSTO via official open-source abbodi1406/vcredist GitHub Releases (skip if local AIO already ran this session!)
            bool needAnyVc = !_vcAioInstalledThisSession;
            if (needAnyVc)
            {
                needAnyVc = false;
                string[] checkVcYears = new string[] { "2005", "2008", "2010", "2012", "2013", "2015+" };
                foreach (string yr in checkVcYears)
                {
                    if (!IsCommonRuntimeAlreadyInstalledFast("Microsoft.VCRedist." + yr + ".x86", "")
                        || (sp.Is64BitOS && !IsCommonRuntimeAlreadyInstalledFast("Microsoft.VCRedist." + yr + ".x64", "")))
                    {
                        needAnyVc = true;
                        break;
                    }
                }
            }
            bool vcAioDone = _vcAioInstalledThisSession;
            if (needAnyVc)
            {
                vcAioDone = await InstallVcRedistAioFromGitHubAsync(logger);
                if (vcAioDone) _vcAioInstalledThisSession = true;
            }

            // Core everyday app & game support runtimes (Visual C++ 2005..2022, .NET Desktop 5..10, DirectX, WebView2 — Normal mode, no unnecessary --force!)
            if (!vcAioDone)
            {
                string[] years = new string[] { "2005", "2008", "2010", "2012", "2013", "2015+" };
                foreach (string yr in years)
                {
                    string disp = yr == "2015+" ? "2015-2022" : yr;
                    pkgs.Add(Tuple.Create("Visual C++ " + disp + " x86", new List<string> { "Microsoft.VCRedist." + yr + ".x86" }, "", false));
                    if (sp.Is64BitOS)
                        pkgs.Add(Tuple.Create("Visual C++ " + disp + " x64", new List<string> { "Microsoft.VCRedist." + yr + ".x64" }, "", false));
                }
            }
            pkgs.Add(Tuple.Create(".NET Desktop Runtime 5", new List<string> { "Microsoft.DotNet.DesktopRuntime.5" }, "", false));
            pkgs.Add(Tuple.Create(".NET Desktop Runtime 6", new List<string> { "Microsoft.DotNet.DesktopRuntime.6" }, "", false));
            pkgs.Add(Tuple.Create(".NET Desktop Runtime 7", new List<string> { "Microsoft.DotNet.DesktopRuntime.7" }, "", false));
            pkgs.Add(Tuple.Create(".NET Desktop Runtime 8", new List<string> { "Microsoft.DotNet.DesktopRuntime.8" }, "", false));
            pkgs.Add(Tuple.Create(".NET Desktop Runtime 9", new List<string> { "Microsoft.DotNet.DesktopRuntime.9" }, "", false));
            pkgs.Add(Tuple.Create(".NET Desktop Runtime 10", new List<string> { "Microsoft.DotNet.DesktopRuntime.10" }, "", false));
            if (sp.Is64BitOS)
            {
                pkgs.Add(Tuple.Create(".NET Desktop Runtime 5 (x86)", new List<string> { "Microsoft.DotNet.DesktopRuntime.5" }, "x86", false));
                pkgs.Add(Tuple.Create(".NET Desktop Runtime 6 (x86)", new List<string> { "Microsoft.DotNet.DesktopRuntime.6" }, "x86", false));
                pkgs.Add(Tuple.Create(".NET Desktop Runtime 7 (x86)", new List<string> { "Microsoft.DotNet.DesktopRuntime.7" }, "x86", false));
                pkgs.Add(Tuple.Create(".NET Desktop Runtime 8 (x86)", new List<string> { "Microsoft.DotNet.DesktopRuntime.8" }, "x86", false));
                pkgs.Add(Tuple.Create(".NET Desktop Runtime 9 (x86)", new List<string> { "Microsoft.DotNet.DesktopRuntime.9" }, "x86", false));
                pkgs.Add(Tuple.Create(".NET Desktop Runtime 10 (x86)", new List<string> { "Microsoft.DotNet.DesktopRuntime.10" }, "x86", false));
            }
            pkgs.Add(Tuple.Create("Microsoft VSTO Office Runtime", new List<string> { "Microsoft.VSTORuntime" }, "", false));
            pkgs.Add(Tuple.Create("Microsoft Edge WebView2", new List<string> { "Microsoft.EdgeWebView2Runtime" }, "", false));

            // Install genuine DirectX June 2010 Runtime DLLs directly (never winget's empty UWP Appx!)
            await InstallDirectXOfficialOnlineAsync(driveBackups, localDir, false, logger);

            // Optional Developer Tools (.NET SDK 10 + 11, Git, GitHub CLI, Python, Java JDK, Node.js LTS, ADB) — ONLY installed when user checks Developer Tools!
            if (includeDevTools)
            {
                List<string> pyIds = hasWinget
                    ? await DiscoverLatestWingetIdsAsync(wg, "Python.Python.3.", @"Python\.Python\.3\.\d+", new string[] { "Python.Python.3.15", "Python.Python.3.14", "Python.Python.3.13", "Python.Python.3.12" })
                    : new List<string> { "Python.Python.3.14" };
                List<string> javaIds = hasWinget
                    ? await DiscoverLatestWingetIdsAsync(wg, "EclipseAdoptium.Temurin.", @"EclipseAdoptium\.Temurin\.\d+\.JDK", new string[] { "EclipseAdoptium.Temurin.27.JDK", "EclipseAdoptium.Temurin.25.JDK", "EclipseAdoptium.Temurin.21.JDK" })
                    : new List<string> { "EclipseAdoptium.Temurin.25.JDK" };
                pkgs.Add(Tuple.Create(".NET SDK 10", new List<string> { "Microsoft.DotNet.SDK.10" }, "", false));
                pkgs.Add(Tuple.Create(".NET SDK 11", new List<string> { "Microsoft.DotNet.SDK.11" }, "", false));
                pkgs.Add(Tuple.Create("Git (Official)", new List<string> { "Git.Git" }, "", false));
                pkgs.Add(Tuple.Create("GitHub CLI (gh)", new List<string> { "GitHub.cli" }, "", false));
                pkgs.Add(Tuple.Create("Python Latest (" + osArch + ")", pyIds, osArch, false));
                pkgs.Add(Tuple.Create("Java JDK Latest (" + osArch + ")", javaIds, osArch, false));
                pkgs.Add(Tuple.Create("Node.js LTS", new List<string> { "OpenJS.NodeJS.LTS" }, "", false));
                pkgs.Add(Tuple.Create("Android Platform Tools", new List<string> { "Google.PlatformTools" }, "", false));
            }
            else
            {
                logger.Info("Developer Tools (.NET SDK 10/11, Git, Python, Java JDK, Node.js) not selected - skipped.");
            }

            // Per-app hybrid mode: ALWAYS include essential desktop apps & database/XML drivers online + Cloud Drive fallback!
            pkgs.Add(Tuple.Create("Google Chrome", new List<string> { "Google.Chrome" }, "", false));
            pkgs.Add(Tuple.Create("7-Zip (GitHub Official)", new List<string> { "7zip.7zip" }, "", false));
            pkgs.Add(Tuple.Create("VLC media player", new List<string> { "VideoLAN.VLC" }, "", false));
            pkgs.Add(Tuple.Create("UltraViewer", new List<string> { "DucFabulous.UltraViewer" }, "", false));
            pkgs.Add(Tuple.Create("WinRAR (Official)", new List<string> { "RARLab.WinRAR" }, "", false));
            pkgs.Add(Tuple.Create("Internet Download Manager (IDM)", new List<string> { "Tonec.InternetDownloadManager" }, "", false));
            pkgs.Add(Tuple.Create("NVIDIA PhysX", new List<string> { "Nvidia.PhysX" }, "", false));
            pkgs.Add(Tuple.Create("NVIDIA PhysX Legacy", new List<string> { "Nvidia.PhysXLegacy" }, "", false));
            pkgs.Add(Tuple.Create("Microsoft Access Database Engine", new List<string> { "Microsoft.AccessDatabaseEngine.2016" }, "", false));
            pkgs.Add(Tuple.Create("Microsoft MSXML 4.0", new List<string> { "Microsoft.MSXML.4" }, "", false));
            pkgs.Add(Tuple.Create("Microsoft MSXML 6.0", new List<string> { "Microsoft.MSXML.6" }, "", false));
            // Install modern MySQL Connector/ODBC (64-bit) BEFORE legacy 5.1 (32-bit) so both coexist cleanly!
            pkgs.Add(Tuple.Create("MySQL Connector/ODBC Latest", new List<string> { "Oracle.MySQLConnectorODBC" }, "", false));
            pkgs.Add(Tuple.Create("MySQL Connector/ODBC 5.1 (32-bit)", new List<string> { "MySQL.ODBC.51" }, "", false));

            // Pre-scan available upgrades once so outdated preinstalled managed apps (Chrome, Python, .NET SDK, etc.) update automatically!
            HashSet<string> upgradableIds = hasWinget ? await QueryWingetUpgradableIdsAsync(wg) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < pkgs.Count; i++)
            {
                logger.SetSubProgress((double)i / pkgs.Count);
                Tuple<string, List<string>, string, bool> p = pkgs[i];
                bool isWinRarPkg = (p.Item2.Count == 1 && string.Equals(p.Item2[0], "RARLab.WinRAR", StringComparison.OrdinalIgnoreCase));
                bool isDriveOnlyLegacy = (p.Item2.Count == 1 && (
                    string.Equals(p.Item2[0], "MySQL.ODBC.51", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.Item2[0], "Microsoft.MSXML.6", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.Item2[0], "Microsoft.VSTORuntime", StringComparison.OrdinalIgnoreCase)));
                try
                {
                    // Upgrade outdated installed managed packages automatically (never touch IDM activation, and only WinRAR when rarreg.key is present!)
                    List<string> toUpgrade = (!p.Item4 && hasWinget && !isDriveOnlyLegacy)
                        ? FindMatchingUpgradableIds(p.Item2, upgradableIds, localDir)
                        : new List<string>();
                    if (toUpgrade.Count > 0)
                    {
                        logger.SetStatus("Updating " + p.Item1 + " to latest version...");
                        logger.Info("winget: updating installed " + p.Item1 + " (" + string.Join(", ", toUpgrade.ToArray()) + ") ...");
                        bool anyUpOk = false;
                        long lastUpCode = -1;
                        foreach (string uid in toUpgrade)
                        {
                            string uArgs = string.Format("upgrade --id \"{0}\" -e --source winget --silent --accept-package-agreements --accept-source-agreements --disable-interactivity", uid);
                            if (!string.IsNullOrEmpty(p.Item3)) uArgs += " --architecture " + p.Item3;
                            ProcResult ur = await NativeHelpers.RunProcessAsync(wg, uArgs, 1200, logger, "Updating " + p.Item1, true);
                            lastUpCode = ur.ExitCode;
                            if (!ur.TimedOut && (ur.ExitCode == 0 || ur.ExitCode == 3010 || ur.ExitCode == 1641 || ur.ExitCode == 2316632107L || ur.ExitCode == 2316632161L))
                                anyUpOk = true;
                        }
                        if (anyUpOk)
                        {
                            logger.Ok("winget: " + p.Item1 + " updated to latest version.");
                            logger.AddResult("Update " + p.Item1, "OK", "Upgraded to latest");
                            OnlinePackageManager.ClearCaches();
                            if (isWinRarPkg)
                            {
                                CopyWinRarKeyIfPresent(localDir, logger);
                                CopyWinRarKeyIfPresent(AppDomain.CurrentDomain.BaseDirectory, logger);
                            }
                        }
                        else
                        {
                            logger.Warn("winget: could not update " + p.Item1 + " (exit " + lastUpCode + ").");
                            logger.AddResult("Update " + p.Item1, "WARN", "exit " + lastUpCode);
                        }
                        continue;
                    }

                    // Fast local skip in Normal Mode when already installed & up-to-date (supports multi-ID DevTools too!)
                    if (!p.Item4 && p.Item2.Count > 0 && p.Item2.Exists(cid => IsCommonRuntimeAlreadyInstalledFast(cid, p.Item3)))
                    {
                        logger.Info("winget: " + p.Item1 + " -> already installed - skipped.");
                        logger.AddResult("Install " + p.Item1, "SKIP", "Already installed");
                        if (isWinRarPkg)
                        {
                            CopyWinRarKeyIfPresent(localDir, logger);
                            CopyWinRarKeyIfPresent(AppDomain.CurrentDomain.BaseDirectory, logger);
                        }
                        continue;
                    }

                    logger.SetStatus("Installing / verifying " + p.Item1 + " ...");
                    bool ok = false; long lastCode = -1; string note = "";
                    if (hasWinget && !isDriveOnlyLegacy)
                    {
                        foreach (string id in p.Item2)
                        {
                            try
                            {
                                Tuple<bool, long, string> res = await ForceInstallOrRepairWingetIdAsync(wg, id, p.Item3, p.Item4, logger);
                                lastCode = res.Item2;
                                note = res.Item3;
                                if (res.Item1) { ok = true; break; }
                            }
                            catch (Exception ex) { note = ex.Message; }
                        }
                    }
                    if (!ok)
                    {
                        // Direct official fallbacks whenever winget is missing, package is direct/Drive, or winget returns a transient hash error
                        if (p.Item2.Contains("Google.PlatformTools") && await InstallGooglePlatformToolsDirectAsync(logger))
                        { ok = true; note = "dl.google.com (C:\\platform-tools)"; }
                        else if (p.Item2.Contains("Google.Chrome") && await InstallGoogleChromeDirectAsync(logger))
                        { ok = true; note = "dl.google.com (Official MSI)"; }
                        else if (p.Item2.Contains("Microsoft.VSTORuntime") && await InstallVstoRuntimeDirectAsync(logger))
                        { ok = true; note = "aka.ms (Microsoft Official VSTO)"; }
                        else if (p.Item2.Contains("Tonec.InternetDownloadManager") && await InstallIdmDirectAsync(logger))
                        { ok = true; note = "internetdownloadmanager.com (Official)"; }
                        else if (p.Item2.Contains("Microsoft.VCRedist.2008.x86") && await InstallVisualCpp2008DirectAsync(false, logger))
                        { ok = true; note = "Microsoft Direct EXE"; }
                        else if (p.Item2.Contains("Microsoft.VCRedist.2008.x64") && await InstallVisualCpp2008DirectAsync(true, logger))
                        { ok = true; note = "Microsoft Direct EXE"; }
                        else if (await InstallDotNetDirectAsync(p.Item2, p.Item3, logger))
                        { ok = true; note = "aka.ms (Microsoft Official .NET)"; }
                    }

                    if (ok)
                    {
                        logger.Ok("winget: " + p.Item1 + " -> OK [" + note + "]");
                        logger.AddResult("Install " + p.Item1, "OK", note);
                        if (p.Item2.Contains("Oracle.MySQLConnectorODBC")) OnlinePackageManager.ClearCaches();
                        if (isWinRarPkg)
                        {
                            CopyWinRarKeyIfPresent(localDir, logger);
                            CopyWinRarKeyIfPresent(AppDomain.CurrentDomain.BaseDirectory, logger);
                        }
                    }
                    else
                    {
                        bool fbOk = await TryInstallFromDriveFallbackAsync(p.Item1, p.Item2, p.Item3, driveBackups, localDir, logger);
                        if (!fbOk)
                        {
                            string detail = (!string.IsNullOrWhiteSpace(note) && !note.Trim().StartsWith("exit ", StringComparison.OrdinalIgnoreCase)) ? (" " + note.Trim()) : "";
                            string why = hasWinget ? ("exit " + lastCode + detail) : "winget missing & no Drive backup file";
                            logger.Warn("winget: " + p.Item1 + " -> not installed (" + why.Trim() + ")");
                            logger.AddResult("Install " + p.Item1, hasWinget ? "WARN" : "SKIP", hasWinget ? ("exit " + lastCode) : "winget unavailable");
                        }
                        else if (isWinRarPkg)
                        {
                            CopyWinRarKeyIfPresent(localDir, logger);
                            CopyWinRarKeyIfPresent(AppDomain.CurrentDomain.BaseDirectory, logger);
                        }
                    }
                }
                catch (Exception ex)
                {
                    logger.Error("winget: " + p.Item1 + " -> " + ex.Message);
                    logger.AddResult("Install " + p.Item1, "FAIL", ex.Message);
                }
            }
            OnlinePackageManager.ClearCaches();
            logger.SetSubProgress(1.0);
        }

        public static async Task RunWingetUpgradeAllAsync(AppLogger logger)
        {
            string wg = NativeHelpers.GetWingetPath();
            if (string.IsNullOrEmpty(wg)) { logger.Warn("winget not found on this PC."); return; }
            if (!await WaitInternetAsync(8)) { logger.Warn("No internet connection."); return; }
            logger.SetStatus("Running winget upgrade --all ...");
            logger.Step("Updating all installed apps via winget (may take several minutes)...");
            ProcResult r = await NativeHelpers.RunProcessAsync(wg, "upgrade --all --source winget --silent --accept-package-agreements --accept-source-agreements --include-unknown", 3600, logger, "winget upgrade --all", true);
            if (r.TimedOut) logger.Warn("winget upgrade timed out.");
            else logger.Ok("winget upgrade --all finished (exit " + r.ExitCode + ").");
        }

        // =========================================================================
        // 13. WINDOWS UPDATE & DEFENDER (3-Way: Keep | Enable | Disable)
        // =========================================================================
        public static async Task SetWindowsUpdateStateAsync(bool enable, AppLogger logger)
        {
            string wuPol = @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";
            string auPol = wuPol + @"\AU";

            if (enable)
            {
                try
                {
                    NativeHelpers.RemoveRegValue(auPol, "NoAutoUpdate");
                    NativeHelpers.RemoveRegValue(auPol, "AUOptions");
                    NativeHelpers.RemoveRegValue(auPol, "NoAutoRebootWithLoggedOnUsers");
                    NativeHelpers.RemoveRegValue(wuPol, "DoNotConnectToWindowsUpdateInternetLocations");
                    NativeHelpers.RemoveRegValue(wuPol, "DisableWindowsUpdateAccess");
                    logger.Ok("Windows Update policies cleared (updates enabled).");
                    logger.AddResult("Windows Update registry", "OK", "Policies cleared");
                }
                catch (Exception ex) { logger.Error("WU registry restore failed: " + ex.Message); }

                Dictionary<string, string> defs = new Dictionary<string, string> { { "wuauserv", "Manual" }, { "UsoSvc", "Delayed" }, { "BITS", "Manual" }, { "WaaSMedicSvc", "Manual" }, { "dosvc", "Manual" } };
                foreach (KeyValuePair<string, string> kv in defs)
                {
                    try
                    {
                        ServiceStartMode cur;
                        using (ServiceController sc = new ServiceController(kv.Key)) { cur = sc.StartType; }
                        if (TestServiceMatchesMode(kv.Key, kv.Value) || (kv.Key == "BITS" && cur != ServiceStartMode.Disabled))
                        {
                            string modeLabel = (kv.Key == "BITS" && !TestServiceMatchesMode(kv.Key, kv.Value)) ? cur.ToString() : kv.Value;
                            logger.Ok(string.Format("Service '{0}' already {1}.", kv.Key, modeLabel));
                            logger.AddResult("Service " + kv.Key, "OK", "Already " + modeLabel);
                        }
                        else if (await SetServiceStartupAsync(kv.Key, kv.Value))
                        {
                            logger.Ok(string.Format("Service '{0}' restored ({1}).", kv.Key, kv.Value));
                            logger.AddResult("Service " + kv.Key, "OK", "Restored (" + kv.Value + ")");
                        }
                        else if (cur != ServiceStartMode.Disabled)
                        {
                            logger.Ok(string.Format("Service '{0}' is Windows-protected and healthy ({1}).", kv.Key, cur));
                            logger.AddResult("Service " + kv.Key, "OK", "Healthy (" + cur + ")");
                        }
                        else
                        {
                            logger.Warn("Service '" + kv.Key + "' is protected - unchanged.");
                            logger.AddResult("Service " + kv.Key, "WARN", "Protected");
                        }
                    }
                    catch { }
                }
                await StartServiceSafeAsync("BITS"); await StartServiceSafeAsync("wuauserv"); await StartServiceSafeAsync("UsoSvc");
            }
            else
            {
                try
                {
                    NativeHelpers.SetRegDword(auPol, "NoAutoUpdate", 1);
                    NativeHelpers.SetRegDword(auPol, "AUOptions", 1);
                    NativeHelpers.SetRegDword(auPol, "NoAutoRebootWithLoggedOnUsers", 1);
                    logger.Ok("Automatic updates blocked via registry policy.");
                    logger.AddResult("Windows Update registry", "OK", "NoAutoUpdate=1");
                }
                catch (Exception ex) { logger.Error("WU policy failed: " + ex.Message); }

                string[] names = new string[] { "wuauserv", "UsoSvc", "WaaSMedicSvc", "BITS" };
                foreach (string n in names)
                {
                    bool stopped = await StopServiceSafeAsync(n);
                    bool dis = await SetServiceStartupAsync(n, "Disabled");
                    if (dis) { logger.Ok("Service '" + n + "' disabled (stopped=" + stopped + ")."); logger.AddResult("Service " + n, "OK", "Disabled"); }
                    else { logger.Warn("Service '" + n + "' is protected (registry policy still applies)."); logger.AddResult("Service " + n, "WARN", "Protected"); }
                }
            }
        }

        public static void ClearDefenderBlockingPolicyValues()
        {
            string polRoot = @"HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender";
            string polRtp  = polRoot + @"\Real-Time Protection";
            NativeHelpers.RemoveRegValue(polRoot, "DisableAntiSpyware");
            NativeHelpers.RemoveRegValue(polRoot, "DisableAntiVirus");
            NativeHelpers.RemoveRegValue(polRoot, "DisableRoutinelyTakingAction");
            NativeHelpers.RemoveRegValue(polRoot, "ServiceKeepAlive");
            NativeHelpers.RemoveRegValue(polRoot + @"\UX Configuration", "Notification_Suppress");
            NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Microsoft\Windows Defender", "DisableAntiSpyware");
            string[] rtpVals = new string[] { "DisableRealtimeMonitoring", "DisableBehaviorMonitoring", "DisableOnAccessProtection", "DisableIOAVProtection", "DisableScriptScanning" };
            foreach (string v in rtpVals) NativeHelpers.RemoveRegValue(polRtp, v);
        }

        public static Task SetDefenderStateAsync(bool enable, AppLogger logger)
        {
            return SetDefenderStateAsync(enable, logger, false);
        }

        public static async Task SetDefenderStateAsync(bool enable, AppLogger logger, bool forceRepair)
        {
            if (!enable)
            {
                try { Process.Start(new ProcessStartInfo("windowsdefender://threatsettings") { UseShellExecute = true }); }
                catch { try { Process.Start(new ProcessStartInfo("ms-settings:windowsdefender") { UseShellExecute = true }); } catch { } }
                logger.Ok("Opened official Windows Security settings.");
                logger.AddResult("Windows Security Settings", "OK", "Opened Official UI");
                return;
            }

            if (!forceRepair)
            {
                DefenderHealthStatus dh = await CheckWindowsDefenderHealthAsync();
                if (dh.IsHealthy)
                {
                    logger.Ok(!string.IsNullOrEmpty(dh.ThirdPartyAvName)
                        ? ("Antivirus already active (" + dh.ThirdPartyAvName + ") - untouched.")
                        : "Windows Defender is already active and healthy - untouched.");
                    logger.AddResult("Antivirus protection", "OK", "Already active");
                    if (!IsWindowsFirewallAllProfilesOn())
                        await SetWindowsFirewallStateAsync(true, logger);
                    return;
                }
            }

            try
            {
                ClearDefenderBlockingPolicyValues();
                logger.Ok("Defender blocking policies cleared.");
                logger.AddResult("Defender policies", "OK", "Cleared");
            }
            catch (Exception ex) { logger.Error("Defender policy error: " + ex.Message); }

            Dictionary<string, string> defs = new Dictionary<string, string> { { "WinDefend", "Auto" }, { "WdNisSvc", "Manual" }, { "Sense", "Manual" } };
            bool hasDef = false;
            foreach (KeyValuePair<string, string> kv in defs)
            {
                try
                {
                    ServiceStartMode cur;
                    using (ServiceController sc = new ServiceController(kv.Key)) { cur = sc.StartType; }
                    hasDef = true;
                    if (TestServiceMatchesMode(kv.Key, kv.Value))
                    {
                        logger.Ok(string.Format("Service '{0}' already {1}.", kv.Key, kv.Value));
                        logger.AddResult("Service " + kv.Key, "OK", "Already " + kv.Value);
                    }
                    else if (await SetServiceStartupAsync(kv.Key, kv.Value))
                    {
                        logger.Ok("Service '" + kv.Key + "' restored.");
                        logger.AddResult("Service " + kv.Key, "OK", "Restored");
                    }
                    else if (cur != ServiceStartMode.Disabled)
                    {
                        logger.Ok(string.Format("Service '{0}' is Windows-protected and healthy ({1}).", kv.Key, cur));
                        logger.AddResult("Service " + kv.Key, "OK", "Healthy (" + cur + ")");
                    }
                    else { logger.Warn("Service '" + kv.Key + "' protected."); logger.AddResult("Service " + kv.Key, "WARN", "Protected"); }
                    await StartServiceSafeAsync(kv.Key);
                }
                catch { }
            }

            if (!hasDef)
            {
                logger.Info("Windows Defender not present on this OS (stripped/LTSC) - skipped.");
                logger.AddResult("Defender real-time protection", "SKIP", "Not present");
            }
            else
            {
                string wmiErr;
                bool okRtp = TrySetDefenderPreferenceWmi("DisableRealtimeMonitoring", false, out wmiErr);
                if (okRtp) { logger.Ok("Real-time protection enabled."); logger.AddResult("Defender real-time protection", "OK", "Enabled"); }
                else { logger.Warn("Defender preference note: " + wmiErr); logger.AddResult("Defender real-time protection", "WARN", "Restart may be needed"); }
            }

            // Also turn Windows Firewall ON across ALL profiles (Domain, Private, Public)!
            await SetWindowsFirewallStateAsync(true, logger);
        }

        public static bool IsWindowsFirewallAllProfilesOn()
        {
            try
            {
                string[] profiles = new string[] { "DomainProfile", "StandardProfile", "PublicProfile" };
                foreach (string pr in profiles)
                {
                    object v = NativeHelpers.GetRegValue(@"HKLM:\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\" + pr, "EnableFirewall");
                    if (v != null && Convert.ToInt32(v) == 0) return false;
                }
                using (ServiceController sc = new ServiceController("mpssvc"))
                {
                    if (sc.Status != ServiceControllerStatus.Running) return false;
                }
                return true;
            }
            catch { return false; }
        }

        public static async Task<bool> SetWindowsFirewallStateAsync(bool enable, AppLogger logger)
        {
            if (!enable)
            {
                logger.SetStatus("Opening official Windows Firewall settings ...");
                try
                {
                    Process.Start(new ProcessStartInfo("windowsdefender://network") { UseShellExecute = true });
                    logger.Ok("Opened official Windows Security -> Firewall & network protection settings.");
                    logger.AddResult("Windows Firewall Settings", "OK", "Opened Official UI");
                    return true;
                }
                catch
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo("wf.msc") { UseShellExecute = true });
                        logger.Ok("Opened Windows Defender Firewall management console (wf.msc).");
                        logger.AddResult("Windows Firewall Settings", "OK", "Opened wf.msc");
                        return true;
                    }
                    catch (Exception ex)
                    {
                        logger.Warn("Could not open Windows Firewall settings: " + ex.Message);
                        logger.AddResult("Windows Firewall Settings", "WARN", "Open manually");
                        return false;
                    }
                }
            }

            logger.SetStatus("Enabling Windows Firewall (Domain, Private & Public profiles) ...");
            try
            {
                // Clear any Group Policy keys that force Firewall OFF on modded/infected PCs
                string[] polProfiles = new string[] { "DomainProfile", "StandardProfile", "PublicProfile" };
                foreach (string pr in polProfiles)
                {
                    NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Policies\Microsoft\WindowsFirewall\" + pr, "EnableFirewall");
                    NativeHelpers.SetRegDword(@"HKLM:\SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\" + pr, "EnableFirewall", 1);
                }
                await SetServiceStartupAsync("BFE", "Auto");
                await SetServiceStartupAsync("mpssvc", "Auto");
                await StartServiceSafeAsync("BFE");
                await StartServiceSafeAsync("mpssvc");

                ProcResult nr = await NativeHelpers.RunProcessAsync("netsh.exe", "advfirewall set allprofiles state on", 20, null, null, true);
                await NativeHelpers.RunPowerShellAsync("try { Set-NetFirewallProfile -Profile Domain,Private,Public -Enabled $true -ErrorAction Stop } catch {}", 25, null, null);

                bool ok = (nr.ExitCode == 0) || IsWindowsFirewallAllProfilesOn();
                if (ok)
                {
                    logger.Ok("Windows Firewall ENABLED cleanly across Domain, Private & Public profiles.");
                    logger.AddResult("Windows Firewall", "OK", "Enabled (All Profiles)");
                }
                else
                {
                    logger.Warn("Windows Firewall enable returned exit " + nr.ExitCode + ": " + nr.CombinedOutput);
                    logger.AddResult("Windows Firewall", "WARN", "Exit " + nr.ExitCode);
                }
                return ok;
            }
            catch (Exception ex)
            {
                logger.Warn("Windows Firewall error: " + ex.Message);
                logger.AddResult("Windows Firewall", "WARN", ex.Message);
                return false;
            }
        }

        public static async Task ApplyUpdateAndDefenderPolicyAsync(SetupOptions opt, AppLogger logger)
        {
            if (opt.WUMode == "Keep") { logger.Info("Windows Update: Keep Current - untouched."); logger.AddResult("Windows Update", "SKIP", "Keep Current"); }
            else await SetWindowsUpdateStateAsync(opt.WUMode == "Enable", logger);
            logger.SetSubProgress(0.5);

            if (opt.DefMode == "Keep") { logger.Info("Windows Defender: Keep Current - untouched."); logger.AddResult("Windows Defender", "SKIP", "Keep Current"); }
            else await SetDefenderStateAsync(opt.DefMode == "Enable", logger);
            logger.SetSubProgress(1.0);
        }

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
            if (killed > 0)
            {
                logger.Ok(string.Format("Terminated {0} stuck ADB / Fastboot process(es). Ports are now free.", killed));
                logger.AddResult("Kill stuck ADB / Fastboot", "OK", killed + " process(es) killed");
            }
            else
            {
                logger.Info("No running ADB / Fastboot processes found — ports are clean.");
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

        private static bool ShouldSkipMsiForThisOs(string msiPath, bool is64Bit)
        {
            string fn = Path.GetFileName(msiPath).ToLowerInvariant();
            if (is64Bit)
            {
                if (Regex.IsMatch(fn, @"[\s._-](x86|i386|win32)\.msi$", RegexOptions.IgnoreCase)) return true;
            }
            else
            {
                if (Regex.IsMatch(fn, @"[\s._-](x64|amd64)\.msi$", RegexOptions.IgnoreCase)) return true;
            }
            // Deduplicate Nokia MTK_x64.msi when identical MTK_USB Serial Port Driver x64.msi exists in same folder
            if (fn == "mtk_x64.msi" || fn == "mtk_x86.msi")
            {
                string dir = Path.GetDirectoryName(msiPath);
                string peer = Path.Combine(dir, is64Bit ? "MTK_USB Serial Port Driver x64.msi" : "MTK_USB Serial Port Driver x86.msi");
                if (File.Exists(peer)) return true;
            }
            return false;
        }

        private static bool FolderTreeHasInf(string folderPath)
        {
            try
            {
                foreach (string f in Directory.EnumerateFiles(folderPath, "*.inf", SearchOption.AllDirectories))
                    return true;
            }
            catch { }
            return false;
        }

        private static string FindUninstallExeForApp(string displayNameRegex, string excludeRegex)
        {
            string[] roots = new string[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            };
            RegistryKey[] hives = new RegistryKey[] { Registry.LocalMachine, Registry.CurrentUser };
            foreach (RegistryKey hive in hives)
            {
                foreach (string root in roots)
                {
                    try
                    {
                        using (RegistryKey rk = hive.OpenSubKey(root))
                        {
                            if (rk == null) continue;
                            foreach (string sub in rk.GetSubKeyNames())
                            {
                                try
                                {
                                    using (RegistryKey sk = rk.OpenSubKey(sub))
                                    {
                                        if (sk == null) continue;
                                        string dn = Convert.ToString(sk.GetValue("DisplayName") ?? "");
                                        if (string.IsNullOrWhiteSpace(dn)) continue;
                                        if (!Regex.IsMatch(dn, displayNameRegex, RegexOptions.IgnoreCase)) continue;
                                        if (!string.IsNullOrEmpty(excludeRegex) && Regex.IsMatch(dn, excludeRegex, RegexOptions.IgnoreCase)) continue;
                                        string u = Convert.ToString(sk.GetValue("QuietUninstallString") ?? sk.GetValue("UninstallString") ?? "").Trim();
                                        if (!string.IsNullOrEmpty(u)) return u;
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }
            }
            return null;
        }

        private static async Task InstallAndUninstallHiSuiteForDriversAsync(string localHiSuiteExe, string wg, AppLogger logger)
        {
            logger.SetStatus("Huawei USB Drivers: installing HiSuite silently, then removing HiSuite app (keeping drivers) ...");
            bool installedOk = false;

            if (!string.IsNullOrEmpty(localHiSuiteExe) && File.Exists(localHiSuiteExe))
            {
                logger.Info("Installing local Huawei HiSuite (" + Path.GetFileName(localHiSuiteExe) + ") silently (/S) to register Huawei USB drivers...");
                ProcResult r = await NativeHelpers.RunProcessAsync(localHiSuiteExe, "/S", 600, logger, "Huawei HiSuite (Drivers)", false);
                installedOk = (r.ExitCode == 0 || r.ExitCode == 3010);
            }
            else if (!string.IsNullOrEmpty(wg) && await WaitInternetAsync(5))
            {
                logger.Info("Installing official Huawei HiSuite EXE via winget (Huawei.HiSuite) to register Huawei USB drivers...");
                ProcResult wr = await NativeHelpers.RunProcessAsync(wg,
                    "install --id Huawei.HiSuite --exact --source winget --silent --accept-package-agreements --accept-source-agreements",
                    900, logger, "winget Huawei.HiSuite", true);
                installedOk = (wr.ExitCode == 0 || wr.ExitCode == 3010 || wr.ExitCode == 2316632161L || wr.ExitCode == 2316632107L);
            }
            else
            {
                logger.Info("Huawei HiSuite: no local installer and offline/no winget - skipped.");
                logger.AddResult("Huawei USB Drivers (via HiSuite)", "SKIP", "Offline / no installer");
                return;
            }

            // Confirm HiSuite is installed (gives background USB driver registration a brief moment to finish)
            await Task.Delay(4000);
            string uninstCmd = FindUninstallExeForApp(@"HiSuite", @"Driver");
            string[] knownUninst = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"HiSuite\uninst.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"HiSuite\Uninstall.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"HiSuite\uninst.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"HiSuite\Uninstall.exe")
            };
            string foundUninstExe = null;
            foreach (string p in knownUninst) { if (File.Exists(p)) { foundUninstExe = p; break; } }

            if (!installedOk && string.IsNullOrEmpty(uninstCmd) && string.IsNullOrEmpty(foundUninstExe))
            {
                logger.Warn("Huawei HiSuite installation did not complete cleanly - skipping auto-uninstall.");
                logger.AddResult("Huawei USB Drivers (via HiSuite)", "WARN", "Install failed");
                return;
            }

            logger.Ok("Huawei HiSuite installed & Huawei USB drivers registered. Now uninstalling HiSuite app cleanly (keeping USB drivers)...");
            logger.SetStatus("Uninstalling HiSuite app (keeping Huawei USB Drivers) ...");

            // Close HiSuite if it auto-launched
            foreach (Process p in Process.GetProcessesByName("HiSuite")) { using (p) { try { p.Kill(); } catch { } } }
            await Task.Delay(800);

            bool removed = false;
            if (!string.IsNullOrEmpty(foundUninstExe))
            {
                ProcResult ur = await NativeHelpers.RunProcessAsync(foundUninstExe, "/S", 300, logger, "Removing HiSuite App", false);
                if (ur.ExitCode == 0) removed = true;
            }
            else if (!string.IsNullOrEmpty(uninstCmd))
            {
                string exePart = uninstCmd.Trim('"');
                if (File.Exists(exePart))
                {
                    ProcResult ur = await NativeHelpers.RunProcessAsync(exePart, "/S", 300, logger, "Removing HiSuite App", false);
                    if (ur.ExitCode == 0) removed = true;
                }
            }

            if (!removed && !string.IsNullOrEmpty(wg))
            {
                ProcResult wu = await NativeHelpers.RunProcessAsync(wg,
                    "uninstall --id Huawei.HiSuite --exact --silent --accept-source-agreements",
                    300, logger, "winget uninstall HiSuite", true);
                if (wu.ExitCode == 0) removed = true;
            }

            if (removed)
            {
                logger.Ok("Huawei USB Drivers kept & HiSuite desktop app cleanly uninstalled!");
                logger.AddResult("Huawei USB Drivers (via HiSuite)", "OK", "Drivers installed; HiSuite app removed");
            }
            else
            {
                logger.Warn("Huawei USB Drivers installed, but HiSuite app could not be uninstalled silently (can remove HiSuite from Control Panel).");
                logger.AddResult("Huawei USB Drivers (via HiSuite)", "WARN", "Drivers OK; manual HiSuite uninstall");
            }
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
            bool is64 = Environment.Is64BitOperatingSystem;
            string pnp = Path.Combine(Environment.SystemDirectory, "pnputil.exe");
            string wg = NativeHelpers.GetWingetPath();
            bool online = await WaitInternetAsync(6);

            // Step 0: SamFw-style live check + ensure USB Mode-Switch / PnP services are healthy (fixes modded Windows Preloader->BROM->DA & iPhone exploits!)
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
            logger.SetSubProgress(0.08);

            // Step 1: Install Official Online Mobile Drivers & Tools (Google ADB, Google USB Driver, LibUSB-Win32 [EFT], UsbDk, Motorola)
            if (online)
            {
                // 1a) Google Android USB Driver (official direct zip from dl.google.com -> pnputil)
                string gTmp = Path.Combine(Path.GetTempPath(), "iBogy_gusb_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    Directory.CreateDirectory(gTmp);
                    string gZip = Path.Combine(gTmp, "usb_driver_r13-windows.zip");
                    string gOut = Path.Combine(gTmp, "unpacked");
                    logger.SetStatus("Downloading Official Google Android USB Driver ...");
                    if (await OnlinePackageManager.DownloadFileAsync("https://dl.google.com/android/repository/usb_driver_r13-windows.zip", gZip, "", logger, "Google Android USB Driver"))
                    {
                        await ExtractZipAsync(gZip, gOut);
                        foreach (string inf in Directory.EnumerateFiles(gOut, "*.inf", SearchOption.AllDirectories))
                        {
                            ProcResult gr = await NativeHelpers.RunProcessAsync(pnp, string.Format("/add-driver \"{0}\" /install", inf), 120, logger, "Google USB INF", true);
                            if (gr.ExitCode == 0 || gr.ExitCode == 259 || gr.ExitCode == 3010)
                            {
                                logger.Ok("Mobile Driver (Official): Google Android USB Driver (" + Path.GetFileName(inf) + ") -> OK");
                                logger.AddResult("Mobile Google Android USB Driver", "OK", "dl.google.com");
                            }
                        }
                    }
                }
                catch (Exception ex) { logger.Warn("Google Android USB Driver note: " + ex.Message); }
                finally { try { Directory.Delete(gTmp, true); } catch { } }

                // 1b) Official Winget Mobile Packages: Google ADB/Fastboot, LibUSB-Win32 (EFT Filter Driver!), UsbDk, Motorola
                if (!string.IsNullOrEmpty(wg))
                {
                    string[,] officialMob = new string[,]
                    {
                        { "Android Platform Tools (Google ADB/Fastboot)", "Google.PlatformTools" },
                        { "LibUSB-Win32 Filter Driver (EFT / MTK)",       "mcuee.libusb-win32" },
                        { "UsbDk Driver (MTK / BROM / UnlockTool)",       "daynix.UsbDk" },
                        { "Motorola Mobile USB Drivers",                  "Motorola.MobileDrivers" }
                    };
                    for (int m = 0; m < officialMob.GetLength(0); m++)
                    {
                        string lbl = officialMob[m, 0];
                        string id = officialMob[m, 1];
                        logger.SetStatus("Installing " + lbl + " ...");
                        try
                        {
                            ProcResult wr = await NativeHelpers.RunProcessAsync(wg,
                                string.Format("install --id {0} --exact --source winget --silent --accept-package-agreements --accept-source-agreements", id),
                                600, logger, "winget " + id, true);
                            if (wr.ExitCode == 0 || wr.ExitCode == 3010 || wr.ExitCode == 2316632161L || wr.ExitCode == 2316632107L || wr.ExitCode == 2316632110L || wr.ExitCode == 2316632333L)
                            {
                                logger.Ok("Mobile Driver (Official): " + lbl + " -> OK");
                                logger.AddResult("Mobile " + lbl, "OK", id);
                            }
                            else if (id == "Google.PlatformTools" && await InstallGooglePlatformToolsDirectAsync(logger))
                            {
                                logger.AddResult("Mobile " + lbl, "OK", "dl.google.com (C:\\platform-tools)");
                            }
                            else if (id == "mcuee.libusb-win32")
                            {
                                // Direct GitHub release fallback for LibUSB-Win32 (EFT filter driver)
                                string lTmp = Path.Combine(Path.GetTempPath(), "iBogy_libusb_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".exe");
                                try
                                {
                                    if (await OnlinePackageManager.DownloadFileAsync("https://github.com/mcuee/libusb-win32/releases/download/release_1.4.0.2/libusb-win32-devel-filter-1.4.0.2.exe", lTmp, "", logger, "LibUSB-Win32 1.4.0.2"))
                                    {
                                        ProcResult lr = await NativeHelpers.RunProcessAsync(lTmp, "/VERYSILENT /NORESTART /SUPPRESSMSGBOXES", 300, logger, "LibUSB-Win32", false);
                                        if (lr.ExitCode == 0 || lr.ExitCode == 3010) { logger.Ok("Mobile Driver (GitHub): LibUSB-Win32 -> OK"); logger.AddResult("Mobile LibUSB-Win32", "OK", "GitHub Official"); }
                                    }
                                }
                                finally { try { File.Delete(lTmp); } catch { } }
                            }
                        }
                        catch { }
                    }
                }
            }
            logger.SetSubProgress(0.28);

            // Step 2: Locate local Drivers\ folder (or download Online MobileDriversPackUrl ZIP if local Drivers\ has no files)
            string workDir = driversDir;
            string tempExtractDir = null;
            bool hasLocalFiles = CountMobileDriverFiles(driversDir) > 0;
            if (!hasLocalFiles && online && (!string.IsNullOrWhiteSpace(onlinePackUrl) || !string.IsNullOrWhiteSpace(onlineDriversFolderUrl)))
            {
                tempExtractDir = Path.Combine(Path.GetTempPath(), "iBogy_mobdrv_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(tempExtractDir);
                string zipPath = Path.Combine(tempExtractDir, "iBogy_Mobile_Drivers.zip");
                string unpacked = Path.Combine(tempExtractDir, "unpacked");
                logger.Info("Downloading online Mobile Software Drivers pack ...");
                bool dlOk = !string.IsNullOrWhiteSpace(onlinePackUrl) && await OnlinePackageManager.DownloadFileAsync(onlinePackUrl, zipPath, "", logger, "Mobile Drivers Pack");
                if (!dlOk && !string.IsNullOrWhiteSpace(onlineDriversFolderUrl))
                {
                    List<DriveFolderEntry> drvEntries = await OnlinePackageManager.ListPublicDriveFolderAsync(onlineDriversFolderUrl, logger);
                    // Prefer primary Drivers.zip (do NOT let ParseLooseVersion pick "Drivers 2.zip" ahead of "Drivers.zip"!)
                    DriveFolderEntry drvZip = OnlinePackageManager.FindBestDriveFile(drvEntries, @"^Drivers\.zip$")
                        ?? OnlinePackageManager.FindBestDriveFile(drvEntries, @"^(?!.*drivers\s*2).*\.zip$")
                        ?? OnlinePackageManager.FindBestDriveFile(drvEntries, @"\.zip$");
                    if (drvZip != null)
                        dlOk = await OnlinePackageManager.DownloadFileAsync(drvZip.DownloadUrl, zipPath, "", logger, "Mobile Drivers (" + drvZip.FileName + ")");
                }
                if (dlOk)
                {
                    try
                    {
                        logger.SetStatus("Extracting Mobile Drivers pack ...");
                        await ExtractZipAsync(zipPath, unpacked);
                        workDir = unpacked;
                        hasLocalFiles = CountMobileDriverFiles(workDir) > 0;
                    }
                    catch (Exception ex) { logger.Warn("Could not extract Mobile Drivers ZIP: " + ex.Message); }
                }
            }
            logger.SetSubProgress(0.36);

            // Find local EXEs for iTunes, Samsung Smart Switch, and Huawei HiSuite (so we prefer offline copy if present, else official winget EXE - NEVER Store!)
            string localITunes = null, localSmartSwitch = null, localHiSuite = null;
            if (hasLocalFiles && Directory.Exists(workDir))
            {
                try
                {
                    foreach (string f in Directory.EnumerateFiles(workDir, "*.exe", SearchOption.AllDirectories))
                    {
                        string fn = Path.GetFileName(f);
                        if (Regex.IsMatch(fn, @"^itunes.*\.exe$", RegexOptions.IgnoreCase)) localITunes = f;
                        else if (Regex.IsMatch(fn, @"smart\.?switch.*\.exe$", RegexOptions.IgnoreCase)) localSmartSwitch = f;
                        else if (Regex.IsMatch(fn, @"hisuite.*\.exe$", RegexOptions.IgnoreCase)) localHiSuite = f;
                    }
                }
                catch { }
            }

            // Step 3: Official Phone Suites (EXE ONLY — NEVER Microsoft Store!): Apple iTunes, Samsung Smart Switch, Huawei HiSuite (install -> uninstall app!)
            // 3a) Apple iTunes + Apple Mobile Device Support (Auto-checks Apple for latest version, caches it in Drivers\Apple_iTunes\, prevents "newer version" error!)
            await RemoveMicrosoftStoreITunesAsync(logger);
            ServiceControllerStatus chkAmdsSt; ServiceStartMode chkAmdsSm;
            bool hasAmdsAlready = TryGetServiceState("Apple Mobile Device Service", out chkAmdsSt, out chkAmdsSm);
            Version instItVer = GetInstalledDesktopITunesVersion();
            Tuple<string, Version> latestItInfo = await EnsureLatestAppleITunesInstallerAsync(workDir, driversDir, online, is64, logger);
            if (!string.IsNullOrEmpty(latestItInfo.Item1)) localITunes = latestItInfo.Item1;
            Version fileItVer = latestItInfo.Item2;
            bool amdsAlreadyRunning = false;
            if (instItVer.Major >= 12 && hasAmdsAlready && (fileItVer.Major == 0 || instItVer >= fileItVer))
            {
                await SetServiceStartupAsync("Apple Mobile Device Service", "Auto");
                await StartServiceSafeAsync("Apple Mobile Device Service");
                await SetServiceStartupAsync("Bonjour Service", "Auto");
                await StartServiceSafeAsync("Bonjour Service");
                if (TryGetServiceState("Apple Mobile Device Service", out chkAmdsSt, out chkAmdsSm) && chkAmdsSt == ServiceControllerStatus.Running)
                {
                    amdsAlreadyRunning = true;
                    logger.Info(string.Format("Apple iTunes v{0} & Apple Mobile Device Support: already up to date and running.", instItVer));
                    logger.AddResult("Mobile Apple iTunes (EXE)", "SKIP", "Up to date (v" + instItVer + ")");
                }
            }
            if (!amdsAlreadyRunning)
            {
                if (!string.IsNullOrEmpty(localITunes))
                {
                    logger.SetStatus("Opening Apple iTunes Installer (Local Official EXE) ...");
                    bool itOk = await InstallAppleITunesAndSupportFromExeAsync(localITunes, logger);
                    OnlinePackageManager.ClearCaches();
                    if (itOk || (TryGetServiceState("Apple Mobile Device Service", out chkAmdsSt, out chkAmdsSm) && chkAmdsSt == ServiceControllerStatus.Running))
                    {
                        logger.Ok("Mobile Suite: Apple iTunes & Mobile Device Support -> OK");
                        logger.AddResult("Mobile Apple iTunes (EXE)", "OK", Path.GetFileName(localITunes));
                    }
                    else if (!string.IsNullOrEmpty(wg) && online)
                    {
                        logger.Info("Local iTunes setup incomplete - opening official winget Apple.iTunes wizard...");
                        ProcResult wr = await NativeHelpers.RunProcessAsync(wg, "install --id Apple.iTunes --exact --source winget --interactive --accept-package-agreements --accept-source-agreements", 1200, logger, "winget Apple.iTunes (Interactive)", false);
                        if (wr.ExitCode == 0 || wr.ExitCode == 3010 || wr.ExitCode == 2316632161L || wr.ExitCode == 2316632333L) { logger.Ok("Mobile Suite: Apple iTunes (Official EXE) -> OK"); logger.AddResult("Mobile Apple iTunes (EXE)", "OK", "Apple.iTunes"); }
                    }
                }
                else if (online)
                {
                    string dlTmp = Path.Combine(Path.GetTempPath(), "iBogy_iTunes64Setup_" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".exe");
                    bool itOk = false;
                    try
                    {
                        string itUrl = is64 ? "https://www.apple.com/itunes/download/win64" : "https://www.apple.com/itunes/download/win32";
                        logger.SetStatus("Downloading Official Apple iTunes Setup ...");
                        if (await OnlinePackageManager.DownloadFileAsync(itUrl, dlTmp, "", logger, "Apple iTunes Official EXE"))
                            itOk = await InstallAppleITunesAndSupportFromExeAsync(dlTmp, logger);
                    }
                    finally { try { File.Delete(dlTmp); } catch { } }

                    if (!itOk && !string.IsNullOrEmpty(wg))
                    {
                        logger.SetStatus("Opening Apple iTunes Installer (Official EXE via winget) ...");
                        ProcResult wr = await NativeHelpers.RunProcessAsync(wg, "install --id Apple.iTunes --exact --source winget --interactive --accept-package-agreements --accept-source-agreements", 1200, logger, "winget Apple.iTunes (Interactive)", false);
                        if (wr.ExitCode == 0 || wr.ExitCode == 3010 || wr.ExitCode == 2316632161L || wr.ExitCode == 2316632107L || wr.ExitCode == 2316632333L) itOk = true;
                    }
                    if (itOk) { logger.Ok("Mobile Suite: Apple iTunes & Mobile Device Support -> OK"); logger.AddResult("Mobile Apple iTunes (EXE)", "OK", "Apple Official EXE"); }
                }
            }
            logger.SetSubProgress(0.45);

            // 3b) Samsung Smart Switch (Official Interactive EXE — includes full Samsung USB Drivers & shows license cleanly)
            if (OnlinePackageManager.TestInstalledName(@"(SAMSUNG USB Driver|Smart Switch)", ""))
            {
                logger.Info("Samsung USB Drivers / Smart Switch: already installed - skipped.");
                logger.AddResult("Mobile Samsung Smart Switch (EXE)", "SKIP", "Already installed");
            }
            else if (!string.IsNullOrEmpty(localSmartSwitch))
            {
                logger.SetStatus("Opening Samsung Smart Switch Installer (complete Next -> Install) ...");
                logger.Info("Launching official Samsung Smart Switch installer (" + Path.GetFileName(localSmartSwitch) + ")...");
                ProcResult sr = await NativeHelpers.RunInteractiveProcessAsync(localSmartSwitch, "", 900, logger, "Samsung Smart Switch (Interactive)");
                OnlinePackageManager.ClearCaches();
                if (sr.ExitCode == 0 || sr.ExitCode == 3010 || OnlinePackageManager.TestInstalledName(@"(SAMSUNG USB Driver|Smart Switch)", ""))
                {
                    logger.Ok("Mobile Suite: Samsung Smart Switch (Local EXE) -> OK");
                    logger.AddResult("Mobile Samsung Smart Switch (EXE)", "OK", Path.GetFileName(localSmartSwitch));
                }
                else if (!string.IsNullOrEmpty(wg) && online)
                {
                    ProcResult wr = await NativeHelpers.RunProcessAsync(wg, "install --id Samsung.SmartSwitch --exact --source winget --interactive --accept-package-agreements --accept-source-agreements", 900, logger, "winget Samsung.SmartSwitch", false);
                    if (wr.ExitCode == 0 || wr.ExitCode == 3010 || wr.ExitCode == 2316632161L || wr.ExitCode == 2316632333L) { logger.Ok("Mobile Suite: Samsung Smart Switch (Official EXE) -> OK"); logger.AddResult("Mobile Samsung Smart Switch (EXE)", "OK", "Samsung.SmartSwitch"); }
                }
            }
            else if (!string.IsNullOrEmpty(wg) && online)
            {
                logger.SetStatus("Opening Samsung Smart Switch Installer (Official EXE via winget) ...");
                ProcResult wr = await NativeHelpers.RunProcessAsync(wg, "install --id Samsung.SmartSwitch --exact --source winget --interactive --accept-package-agreements --accept-source-agreements", 900, logger, "winget Samsung.SmartSwitch", false);
                if (wr.ExitCode == 0 || wr.ExitCode == 3010 || wr.ExitCode == 2316632161L || wr.ExitCode == 2316632107L || wr.ExitCode == 2316632333L)
                {
                    logger.Ok("Mobile Suite: Samsung Smart Switch (Official EXE) -> OK");
                    logger.AddResult("Mobile Samsung Smart Switch (EXE)", "OK", "Samsung.SmartSwitch (EXE)");
                }
            }
            logger.SetSubProgress(0.54);

            // 3c) Huawei HiSuite (Special Rule: install silently -> keep Huawei USB Drivers -> uninstall HiSuite app!)
            await InstallAndUninstallHiSuiteForDriversAsync(localHiSuite, wg, logger);
            logger.SetSubProgress(0.62);

            // Step 4: Custom Chipset Drivers in Drivers\ (QcomMtk, Qualcomm 9008/QUD, SPD/Unisoc, Rockchip ZIPs, EFT Drivers 2 pack)
            string nestedZipDir = null;
            string eftExtractDir = null;
            try
            {
                if ((!hasLocalFiles || !Directory.Exists(workDir)) && string.IsNullOrWhiteSpace(onlineEftPackUrl))
                {
                    logger.Info("Official Online Mobile Suites & Drivers complete. (Drop Qualcomm/MTK/SPD/Rockchip packs into Drivers\\ or set MobileDriversPackUrl for custom chipset drivers.)");
                    logger.AddResult("Custom Chipset Drivers Pack", "SKIP", "No custom local/online pack");
                    logger.SetSubProgress(1.0);
                    return;
                }

                // Extract any nested .zip archives inside workDir FIRST (e.g. local Drivers 2.zip or Rockchip.zip) so we never re-download Drivers 2.zip unnecessarily!
                List<string> scanRoots = new List<string>();
                if (hasLocalFiles && Directory.Exists(workDir)) scanRoots.Add(workDir);
                try
                {
                    if (hasLocalFiles && Directory.Exists(workDir))
                    {
                        string[] zips = Directory.GetFiles(workDir, "*.zip", SearchOption.TopDirectoryOnly);
                        if (zips.Length > 0)
                        {
                            nestedZipDir = Path.Combine(Path.GetTempPath(), "iBogy_drvzips_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                            Directory.CreateDirectory(nestedZipDir);
                            foreach (string zp in zips)
                            {
                                string baseName = Path.GetFileNameWithoutExtension(zp);
                                if (Directory.Exists(Path.Combine(workDir, baseName)))
                                {
                                    logger.Info("  Skipping duplicate archive '" + Path.GetFileName(zp) + "' (folder already extracted).");
                                    continue;
                                }
                                try
                                {
                                    string dst = Path.Combine(nestedZipDir, baseName);
                                    await ExtractZipAsync(zp, dst);
                                    scanRoots.Add(dst);
                                    logger.Info("  Extracted driver archive: " + Path.GetFileName(zp));
                                }
                                catch (Exception ex) { logger.Warn("  Could not extract " + Path.GetFileName(zp) + ": " + ex.Message); }
                            }
                        }
                    }

                    // Check ALL scanRoots (including newly extracted local ZIPs!) before downloading EFT Drivers 2.zip from Drive
                    bool hasLocalMtkSetup = false;
                    foreach (string sr in scanRoots)
                    {
                        if (!Directory.Exists(sr)) continue;
                        try
                        {
                            foreach (string mf in Directory.EnumerateFiles(sr, "MTK_Driver_Setup.exe", SearchOption.AllDirectories))
                            { hasLocalMtkSetup = true; break; }
                        }
                        catch { }
                        if (hasLocalMtkSetup) break;
                    }

                    if (!hasLocalMtkSetup && online && !string.IsNullOrWhiteSpace(onlineEftPackUrl))
                    {
                        eftExtractDir = Path.Combine(Path.GetTempPath(), "iBogy_eftdrv_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                        Directory.CreateDirectory(eftExtractDir);
                        string eftZip = Path.Combine(eftExtractDir, "Drivers2_EFT.zip");
                        string eftUnpacked = Path.Combine(eftExtractDir, "unpacked");
                        logger.SetStatus("Downloading EFT Mobile Drivers Pack (MediaTek, Huawei COM, SPD, UsbDk) ...");
                        logger.Info("Downloading EFT Mobile Drivers Pack (Drivers 2.zip) ...");
                        if (await OnlinePackageManager.DownloadFileAsync(onlineEftPackUrl, eftZip, "", logger, "EFT Drivers Pack"))
                        {
                            try
                            {
                                await ExtractZipAsync(eftZip, eftUnpacked);
                                scanRoots.Add(eftUnpacked);
                                logger.Ok("Extracted EFT Mobile Drivers Pack (Drivers 2.zip) cleanly.");
                            }
                            catch (Exception ex) { logger.Warn("Could not extract Drivers 2.zip: " + ex.Message); }
                        }
                    }
                }
                catch { }

                List<string> infs = new List<string>();
                HashSet<string> seenInfHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                List<string> setups = new List<string>();
                string dangerousExePattern = @"(uninstall|uninst|remove|dpinst|rkdrvpreinst|driversetup|driverinstall|drvinstaller|installusbdrv|devsetup32|devsetup64|32install|64install|visualcppredist|vcredist)";
                string handledSuitePattern = @"^(itunes|smart\.?switch|hisuite)";

                foreach (string root in scanRoots)
                {
                    try
                    {
                        foreach (string f in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
                        {
                            string ext = Path.GetExtension(f).ToLowerInvariant();
                            string fn = Path.GetFileName(f);
                            if (ext == ".inf")
                            {
                                if (ShouldSkipInfForThisOs(f, is64)) continue;
                                // Deduplicate identical INF files across nested driver packs by SHA-256 so the same INF isn't run 4x
                                string h = "";
                                try
                                {
                                    using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                                    using (FileStream fs = File.OpenRead(f))
                                        h = BitConverter.ToString(sha.ComputeHash(fs));
                                }
                                catch { }
                                if (!string.IsNullOrEmpty(h) && !seenInfHashes.Add(h)) continue;
                                infs.Add(f);
                            }
                            else if (ext == ".exe" || ext == ".msi")
                            {
                                if (Regex.IsMatch(fn, handledSuitePattern, RegexOptions.IgnoreCase)) continue;
                                if (Regex.IsMatch(fn, dangerousExePattern, RegexOptions.IgnoreCase)) continue;
                                if (ext == ".msi" && ShouldSkipMsiForThisOs(f, is64)) continue;

                                // Never run helper EXEs sitting inside an INF driver folder (e.g. SPD_Driver / Rockchip / Huawei / AW) — pnputil installs their INFs cleanly!
                                string dirOfExe = Path.GetDirectoryName(f);
                                if (!string.Equals(dirOfExe.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && FolderTreeHasInf(dirOfExe))
                                    continue;

                                setups.Add(f);
                            }
                        }
                    }
                    catch { }
                }

                int total = infs.Count + setups.Count;
                logger.Info(string.Format("Custom Chipset Drivers found: {0} OS-matched INF(s) & {1} silent setup installer(s).", infs.Count, setups.Count));
                int okCnt = 0, warnCnt = 0, done = 0;

                // 4a) Install OS-matched INF drivers cleanly via pnputil
                foreach (string inf in infs)
                {
                    done++;
                    string fn = Path.GetFileName(inf);
                    logger.SetStatus(string.Format("Installing INF driver [{0}/{1}]: {2} ...", done, total, fn));
                    try
                    {
                        ProcResult r = await NativeHelpers.RunProcessAsync(pnp, string.Format("/add-driver \"{0}\" /install", inf), 120, logger, "INF " + fn, true);
                        if (r.ExitCode == 0 || r.ExitCode == 259 || r.ExitCode == 3010) { logger.Ok("  INF Driver installed: " + fn); okCnt++; }
                        else { logger.Warn("  INF Driver warning (" + fn + ", exit " + r.ExitCode + ") - unsigned drivers need F7 Disable Driver Signature."); warnCnt++; }
                    }
                    catch (Exception ex) { logger.Warn("  INF Driver error (" + fn + "): " + ex.Message); warnCnt++; }
                    logger.SetSubProgress(0.62 + 0.38 * ((double)done / Math.Max(1, total)));
                }

                // 4b) Install chipset EXE/MSI setups using auto-detected silent switches (with smart deduplication & fallback)
                bool hasNewerQud11 = false;
                bool installedNewerQcomMtk = false;
                foreach (string s in setups)
                {
                    if (Regex.IsMatch(Path.GetFileName(s), @"^qud\.win\.1\.[1-9]", RegexOptions.IgnoreCase))
                        hasNewerQud11 = true;
                }

                foreach (string setup in setups)
                {
                    done++;
                    string fn = Path.GetFileName(setup);
                    string ext = Path.GetExtension(setup).ToLowerInvariant();
                    logger.SetStatus(string.Format("Installing chipset driver [{0}/{1}]: {2} ...", done, total, fn));
                    try
                    {
                        // Skip superseded 2014 QDLoader 1.0 or duplicate QualcommDrivers.exe when newer WHQL QUD 1.1+ is in the same pack
                        if (hasNewerQud11 && Regex.IsMatch(fn, @"^(QDLoader\s+HS-USB\s+Driver|QualcommDrivers\.exe$)", RegexOptions.IgnoreCase))
                        {
                            logger.Info("  Skipping legacy '" + fn + "' (superseded by newer QUD 1.1+ driver in pack; avoids Test Mode watermark).");
                            okCnt++;
                            logger.SetSubProgress(0.62 + 0.38 * ((double)done / Math.Max(1, total)));
                            continue;
                        }

                        // Skip legacy MTK_Driver_Setup.exe (blocks silently for 600s) & older MTK Serial MSI once modern QcomMtk 4.x succeeded
                        if (installedNewerQcomMtk && Regex.IsMatch(fn, @"^(MTK_Driver_Setup\.exe|MTK_USB\s+Serial\s+Port\s+Driver.*\.msi)$", RegexOptions.IgnoreCase))
                        {
                            logger.Info("  Skipping legacy '" + fn + "' in batch mode (already covered by QcomMtk 4.x; still available interactively in Drivers Hub).");
                            okCnt++;
                            logger.SetSubProgress(0.62 + 0.38 * ((double)done / Math.Max(1, total)));
                            continue;
                        }

                        ProcResult r;
                        if (ext == ".msi")
                        {
                            r = await NativeHelpers.RunProcessAsync(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), string.Format("/i \"{0}\" /qn /norestart REBOOT=ReallySuppress", setup), 600, logger, "Driver " + fn, false);
                        }
                        else
                        {
                            string engine = DetectExeInstallerEngine(setup);
                            string innoLog = null;
                            string silentArgs = "/S";
                            if (engine == "QualcommMSI")
                            {
                                // Qualcomm Setup.exe custom wrapper parses: /i (install), /q (-> /qn), and PROP=VALUE directly for msiexec!
                                silentArgs = "/i /q REBOOT=ReallySuppress";
                            }
                            else if (engine == "Inno")
                            {
                                innoLog = Path.Combine(Path.GetTempPath(), "iBogy_inno_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".log");
                                silentArgs = string.Format("/VERYSILENT /NORESTART /SUPPRESSMSGBOXES /LOG=\"{0}\"", innoLog);
                            }
                            else if (engine == "NSIS") silentArgs = "/S";
                            else if (engine == "InstallShield") silentArgs = "/s /v\"/qn /norestart REBOOT=ReallySuppress\"";
                            else if (engine == "WiX") silentArgs = "/quiet /norestart";

                            logger.Info(string.Format("  Running {0} [Engine={1}, Silent={2}] ...", fn, engine, silentArgs));
                            DateTime t0 = DateTime.UtcNow;
                            r = await NativeHelpers.RunProcessAsync(setup, silentArgs, 600, logger, "Driver " + fn, false);
                            double elapsedSec = (DateTime.UtcNow - t0).TotalSeconds;

                            // Inno Setup exit 1 fallback: check Inno log, handle legacy OPPO preloader already covered by 4.x, or retry with /SILENT (no /SUPPRESSMSGBOXES)
                            if (engine == "Inno" && r.ExitCode != 0 && r.ExitCode != 3010 && r.ExitCode != 1641)
                            {
                                string innoDiag = "";
                                try
                                {
                                    if (!string.IsNullOrEmpty(innoLog) && File.Exists(innoLog))
                                    {
                                        string[] lines = File.ReadAllLines(innoLog);
                                        for (int li = Math.Max(0, lines.Length - 6); li < lines.Length; li++)
                                        {
                                            if (!string.IsNullOrWhiteSpace(lines[li])) innoDiag += lines[li].Trim() + " | ";
                                        }
                                    }
                                }
                                catch { }

                                if (installedNewerQcomMtk && Regex.IsMatch(fn, @"QcomMtk.*preloader", RegexOptions.IgnoreCase))
                                {
                                    logger.Info("  Legacy '" + fn + "' skipped/covered (newer OPLUS QcomMtk Driver already installed cleanly)." + (string.IsNullOrEmpty(innoDiag) ? "" : (" Detail: " + innoDiag)));
                                    r.ExitCode = 0;
                                }
                                else if (r.ExitCode == 1 && elapsedSec < 5.0)
                                {
                                    logger.Info("  " + fn + " returned Inno exit 1 with /SUPPRESSMSGBOXES" + (string.IsNullOrEmpty(innoDiag) ? "" : (" [" + innoDiag.TrimEnd(' ', '|') + "]")) + " - retrying with /SILENT /NORESTART ...");
                                    r = await NativeHelpers.RunProcessAsync(setup, "/SILENT /NORESTART", 600, logger, "Driver " + fn, false);
                                }
                            }
                            if (!string.IsNullOrEmpty(innoLog)) { try { File.Delete(innoLog); } catch { } }

                            // InstallShield Script setups return -3 (4294967293 unsigned) when no .iss response file exists -> cleanly open normal Next/Install wizard!
                            if (r.ExitCode != 0 && r.ExitCode != 3010 && r.ExitCode != 1641 && (r.ExitCode == 4294967293L || (engine == "InstallShield" && (r.ExitCode == 1639 || elapsedSec < 4.0))))
                            {
                                logger.Info("  " + fn + " requires interactive wizard (Next/Install) - opening installer window...");
                                r = await NativeHelpers.RunProcessAsync(setup, "", 900, logger, "Interactive " + fn, false);
                            }
                        }

                        bool alreadyCovered = false;
                        if (ext == ".msi" && r.ExitCode == 1603)
                        {
                            if (Regex.IsMatch(fn, @"usbdk", RegexOptions.IgnoreCase) && OnlinePackageManager.TestInstalledName(@"UsbDk", ""))
                                alreadyCovered = true;
                            else if (Regex.IsMatch(fn, @"MTK.*Serial", RegexOptions.IgnoreCase) && OnlinePackageManager.TestInstalledName(@"(MediaTek|MTK|QcomMtk)", ""))
                                alreadyCovered = true;
                        }
                        else if (r.ExitCode == 8 && Regex.IsMatch(fn, @"^SAMSUNG", RegexOptions.IgnoreCase) && OnlinePackageManager.TestInstalledName(@"(SAMSUNG USB Driver|Smart Switch)", ""))
                        {
                            alreadyCovered = true;
                        }

                        if (r.ExitCode == 0 || r.ExitCode == 3010 || r.ExitCode == 1641 || (ext == ".msi" && r.ExitCode == 1638) || alreadyCovered)
                        {
                            logger.Ok(alreadyCovered ? ("  Chipset driver already installed / covered: " + fn) : ("  Chipset driver installed: " + fn));
                            okCnt++;
                            if (Regex.IsMatch(fn, @"QcomMtk\s+Driver\s+Setup\s+[2-9]\.", RegexOptions.IgnoreCase))
                                installedNewerQcomMtk = true;
                        }
                        else { logger.Warn("  Chipset driver finished (" + fn + ", exit " + r.ExitCode + ")."); warnCnt++; }
                    }
                    catch (Exception ex) { logger.Warn("  Chipset driver error (" + fn + "): " + ex.Message); warnCnt++; }
                    logger.SetSubProgress(0.62 + 0.38 * ((double)done / Math.Max(1, total)));
                }

                logger.Ok(string.Format("Custom Chipset Drivers complete: {0} OK, {1} warnings.", okCnt, warnCnt));
                logger.AddResult("Custom Chipset Drivers Pack", (warnCnt > 0 && okCnt == 0) ? "WARN" : "OK", string.Format("{0} installed, {1} warnings", okCnt, warnCnt));
            }
            finally
            {
                if (!string.IsNullOrEmpty(eftExtractDir)) { try { Directory.Delete(eftExtractDir, true); } catch { } }
                if (!string.IsNullOrEmpty(nestedZipDir)) { try { Directory.Delete(nestedZipDir, true); } catch { } }
                if (!string.IsNullOrEmpty(tempExtractDir)) { try { Directory.Delete(tempExtractDir, true); } catch { } }
            }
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
        // 15. VIRUS RESCUE & WINDOWS REPAIR (Defender Deep Repair + Quick Scan + DLL/SDK Repair)
        // =========================================================================
        public class DefenderExclusionRecord
        {
            public string Type = "Path";      // Path | Extension | Process | IP
            public string Value = "";
            public string Status = "Active";  // Removed | NotRemoved | Active
            public bool IsDangerous = false;  // True = malware-style blanket/system exclusion; False = specific user app/game
            public string LastUpdated = "";
        }

        public class VirusScanReport
        {
            public bool DefenderOperational = false;
            public bool DefenderBinariesMissing = false;
            public int IfeoHijacksCleaned = 0;
            public int SuspiciousExclusionsCleaned = 0;
            public int UserExclusionsRemoved = 0;
            public int ExclusionsNotRemoved = 0;
            public int UserExclusionsKept = 0;
            public List<DefenderExclusionRecord> ExclusionsSnapshot = new List<DefenderExclusionRecord>();
            public int ThreatsDetected = 0;
            public bool SevereMalwareFound = false;
            public List<string> ThreatNames = new List<string>();
        }

        public static bool IsDangerousDefenderExclusion(string type, string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string v = value.Trim();

            if (string.Equals(type, "Extension", StringComparison.OrdinalIgnoreCase))
            {
                string ext = v.TrimStart('.').ToLowerInvariant();
                if (ext == "*") return true;
                string[] badExts = new string[] { "exe", "dll", "bat", "cmd", "ps1", "vbs", "vbe", "js", "jse", "scr", "pif", "com", "msi", "msp", "hta", "jar", "wsf", "wsh", "lnk", "reg", "sys", "drv" };
                return Array.IndexOf(badExts, ext) >= 0;
            }

            if (string.Equals(type, "Process", StringComparison.OrdinalIgnoreCase))
            {
                string proc = v.ToLowerInvariant();
                if (proc == "*" || proc.Contains("*")) return true;
                try { proc = Path.GetFileName(proc); } catch { }
                string[] badProcs = new string[]
                {
                    "powershell.exe", "pwsh.exe", "cmd.exe", "wscript.exe", "cscript.exe", "mshta.exe",
                    "rundll32.exe", "regsvr32.exe", "svchost.exe", "explorer.exe", "conhost.exe",
                    "msiexec.exe", "bitsadmin.exe", "certutil.exe", "schtasks.exe", "taskhostw.exe",
                    "wmic.exe", "msbuild.exe", "installutil.exe", "regasm.exe", "vbc.exe", "csc.exe",
                    "reg.exe", "net.exe", "sc.exe"
                };
                return Array.IndexOf(badProcs, proc) >= 0;
            }

            if (string.Equals(type, "IP", StringComparison.OrdinalIgnoreCase))
            {
                return v == "*" || v == "0.0.0.0" || v == "0.0.0.0/0" || v == "::/0";
            }

            // Path classification: flag whole drives, system/Windows roots, user roots, Temp, AppData, Startup, wildcards — KEEP specific App/Game subfolders!
            string norm = v.Replace('/', '\\').TrimEnd('\\');
            if (norm.Contains("*") || norm.Contains("?")) return true;
            if (Regex.IsMatch(norm, @"%(temp|tmp|appdata|localappdata|userprofile|windir|systemroot|programdata|public)%", RegexOptions.IgnoreCase)) return true;
            if (Regex.IsMatch(norm, @"^[a-zA-Z]:$")) return true; // Whole drive root like C:\ or D:\
            if (norm.Length <= 2) return true;

            // Entire Windows / System / ProgramData / Program Files root (NOT specific app subfolders inside Program Files!)
            if (Regex.IsMatch(norm, @"^[a-zA-Z]:\\windows(\\(system32|syswow64|temp|tasks|fonts|debug|web|inf))?$", RegexOptions.IgnoreCase)) return true;
            if (Regex.IsMatch(norm, @"^[a-zA-Z]:\\programdata(\\(microsoft)?)?$", RegexOptions.IgnoreCase)) return true;
            if (Regex.IsMatch(norm, @"^[a-zA-Z]:\\program files( \(x86\))?$", RegexOptions.IgnoreCase)) return true;
            if (Regex.IsMatch(norm, @"^[a-zA-Z]:\\users(\\(public|default|[^\\]+(\\?(appdata|appdata\\local|appdata\\roaming|appdata\\local\\temp|desktop|downloads|documents|startup))?))?$", RegexOptions.IgnoreCase)) return true;
            if (Regex.IsMatch(norm, @"\\appdata\\local\\temp(\\|$)", RegexOptions.IgnoreCase)) return true;
            if (Regex.IsMatch(norm, @"\\start menu\\programs\\startup(\\|$)", RegexOptions.IgnoreCase)) return true;
            if (Regex.IsMatch(norm, @"^[a-zA-Z]:\\(temp|tmp|\$recycle\.bin|system volume information)$", RegexOptions.IgnoreCase)) return true;

            return false;
        }

        private static string GetExclusionBackupPath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "iBogy");
            try { Directory.CreateDirectory(dir); } catch { }
            return Path.Combine(dir, "defender_exclusions_backup.json");
        }

        public static List<DefenderExclusionRecord> LoadExclusionBackup()
        {
            List<DefenderExclusionRecord> list = new List<DefenderExclusionRecord>();
            try
            {
                string path = GetExclusionBackupPath();
                if (!File.Exists(path)) return list;
                string json = File.ReadAllText(path, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                System.Collections.IEnumerable arr = ser.DeserializeObject(json) as System.Collections.IEnumerable;
                if (arr == null) return list;
                foreach (object o in arr)
                {
                    Dictionary<string, object> m = o as Dictionary<string, object>;
                    if (m == null) continue;
                    DefenderExclusionRecord r = new DefenderExclusionRecord();
                    object v;
                    if (m.TryGetValue("Type", out v) && v != null) r.Type = v.ToString();
                    if (m.TryGetValue("Value", out v) && v != null) r.Value = v.ToString();
                    if (m.TryGetValue("Status", out v) && v != null) r.Status = v.ToString();
                    if (m.TryGetValue("LastUpdated", out v) && v != null) r.LastUpdated = v.ToString();
                    if (!string.IsNullOrWhiteSpace(r.Value)) list.Add(r);
                }
            }
            catch { }
            return list;
        }

        public static void SaveExclusionBackup(List<DefenderExclusionRecord> items)
        {
            try
            {
                string path = GetExclusionBackupPath();
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(items ?? new List<DefenderExclusionRecord>());
                File.WriteAllText(path, json, Encoding.UTF8);
            }
            catch { }
        }

        private static void MergeIntoExclusionBackup(List<DefenderExclusionRecord> updates)
        {
            if (updates == null || updates.Count == 0) return;
            List<DefenderExclusionRecord> existing = LoadExclusionBackup();
            string ts = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            foreach (DefenderExclusionRecord u in updates)
            {
                u.LastUpdated = ts;
                DefenderExclusionRecord match = existing.Find(x =>
                    string.Equals(x.Type, u.Type, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(x.Value, u.Value, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    match.Status = u.Status;
                    match.LastUpdated = ts;
                }
                else
                {
                    existing.Add(u);
                }
            }
            SaveExclusionBackup(existing);
        }

        private static bool TrySetDefenderPreferenceWmi(string propertyName, object value, out string error)
        {
            error = "";
            try
            {
                using (ManagementClass mpClass = new ManagementClass(@"\\.\ROOT\Microsoft\Windows\Defender:MSFT_MpPreference"))
                {
                    ManagementBaseObject inParams = mpClass.GetMethodParameters("Set");
                    inParams[propertyName] = value;
                    mpClass.InvokeMethod("Set", inParams, null);
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool TryModifyDefenderExclusionWmi(string methodName, string type, string[] values, out string error)
        {
            error = "";
            if (values == null || values.Length == 0) return true;
            try
            {
                string prop = "ExclusionPath";
                if (string.Equals(type, "Extension", StringComparison.OrdinalIgnoreCase)) prop = "ExclusionExtension";
                else if (string.Equals(type, "Process", StringComparison.OrdinalIgnoreCase)) prop = "ExclusionProcess";
                else if (string.Equals(type, "IP", StringComparison.OrdinalIgnoreCase)) prop = "ExclusionIpAddress";

                using (ManagementClass mpClass = new ManagementClass(@"\\.\ROOT\Microsoft\Windows\Defender:MSFT_MpPreference"))
                {
                    ManagementBaseObject inParams = mpClass.GetMethodParameters(methodName);
                    inParams[prop] = values;
                    mpClass.InvokeMethod(methodName, inParams, null);
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static Task<List<DefenderExclusionRecord>> GetCurrentDefenderExclusionsAsync()
        {
            return Task.Run<List<DefenderExclusionRecord>>(() =>
            {
                List<DefenderExclusionRecord> live = new List<DefenderExclusionRecord>();
                string nowStr = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                try
                {
                    ManagementScope scope = new ManagementScope(@"\\.\ROOT\Microsoft\Windows\Defender");
                    scope.Connect();
                    SelectQuery q = new SelectQuery("SELECT ExclusionPath, ExclusionExtension, ExclusionProcess, ExclusionIpAddress FROM MSFT_MpPreference");
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, q))
                    {
                        foreach (ManagementObject obj in s.Get())
                        {
                            Tuple<string, string>[] cols = new Tuple<string, string>[]
                            {
                                Tuple.Create("ExclusionPath", "Path"),
                                Tuple.Create("ExclusionExtension", "Extension"),
                                Tuple.Create("ExclusionProcess", "Process"),
                                Tuple.Create("ExclusionIpAddress", "IP")
                            };
                            foreach (var col in cols)
                            {
                                string[] arr = obj[col.Item1] as string[];
                                if (arr == null) continue;
                                foreach (string val in arr)
                                {
                                    if (!string.IsNullOrWhiteSpace(val))
                                    {
                                        live.Add(new DefenderExclusionRecord
                                        {
                                            Type = col.Item2,
                                            Value = val.Trim(),
                                            Status = "Active",
                                            LastUpdated = nowStr
                                        });
                                    }
                                }
                            }
                            break;
                        }
                    }
                }
                catch { }
                return live;
            });
        }

        public static async Task<List<DefenderExclusionRecord>> GetCombinedDefenderExclusionsViewAsync()
        {
            List<DefenderExclusionRecord> live = await GetCurrentDefenderExclusionsAsync();
            List<DefenderExclusionRecord> backup = LoadExclusionBackup();
            List<DefenderExclusionRecord> merged = new List<DefenderExclusionRecord>();

            // 1) First add all items from backup, reconciling their real live status!
            foreach (DefenderExclusionRecord b in backup)
            {
                bool isLiveNow = live.Exists(x =>
                    string.Equals(x.Type, b.Type, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(x.Value, b.Value, StringComparison.OrdinalIgnoreCase));

                string resolvedStatus = isLiveNow
                    ? (b.Status == "NotRemoved" ? "NotRemoved" : "Active")
                    : "Removed";

                merged.Add(new DefenderExclusionRecord
                {
                    Type = b.Type,
                    Value = b.Value,
                    Status = resolvedStatus,
                    IsDangerous = IsDangerousDefenderExclusion(b.Type, b.Value),
                    LastUpdated = b.LastUpdated
                });
            }

            // 2) Add any currently active Defender exclusions not yet in backup
            foreach (DefenderExclusionRecord l in live)
            {
                l.IsDangerous = IsDangerousDefenderExclusion(l.Type, l.Value);
                bool exists = merged.Exists(x =>
                    string.Equals(x.Type, l.Type, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(x.Value, l.Value, StringComparison.OrdinalIgnoreCase));
                if (!exists) merged.Add(l);
            }

            // Sort: Active Dangerous first -> Removed -> NotRemoved -> Active App/Game
            merged.Sort((a, b) =>
            {
                int ra = (a.Status == "Active" && a.IsDangerous) ? 0 : (a.Status == "Removed" ? 1 : (a.Status == "NotRemoved" ? 2 : 3));
                int rb = (b.Status == "Active" && b.IsDangerous) ? 0 : (b.Status == "Removed" ? 1 : (b.Status == "NotRemoved" ? 2 : 3));
                int cmp = ra.CompareTo(rb);
                if (cmp != 0) return cmp;
                return string.Compare(a.Value, b.Value, StringComparison.OrdinalIgnoreCase);
            });
            return merged;
        }

        public static Task<bool> RestoreDefenderExclusionAsync(DefenderExclusionRecord rec, AppLogger logger)
        {
            return Task.Run<bool>(() =>
            {
                if (rec == null || string.IsNullOrWhiteSpace(rec.Value)) return false;
                string err;
                bool ok = TryModifyDefenderExclusionWmi("Add", rec.Type, new string[] { rec.Value }, out err);
                if (ok)
                {
                    MergeIntoExclusionBackup(new List<DefenderExclusionRecord> { new DefenderExclusionRecord { Type = rec.Type, Value = rec.Value, Status = "Active" } });
                    if (logger != null) logger.Ok(string.Format("Restored Defender {0} exclusion: {1}", rec.Type, rec.Value));
                }
                else if (logger != null)
                {
                    logger.Warn(string.Format("Could not restore Defender {0} exclusion ({1}): {2}", rec.Type, rec.Value, err));
                }
                return ok;
            });
        }

        public static Task<bool> RemoveDefenderExclusionAsync(DefenderExclusionRecord rec, AppLogger logger)
        {
            return Task.Run<bool>(() =>
            {
                if (rec == null || string.IsNullOrWhiteSpace(rec.Value)) return false;
                string err;
                bool ok = TryModifyDefenderExclusionWmi("Remove", rec.Type, new string[] { rec.Value }, out err);
                if (ok)
                {
                    MergeIntoExclusionBackup(new List<DefenderExclusionRecord> { new DefenderExclusionRecord { Type = rec.Type, Value = rec.Value, Status = "Removed" } });
                    if (logger != null) logger.Ok(string.Format("Removed Defender {0} exclusion: {1}", rec.Type, rec.Value));
                }
                else
                {
                    MergeIntoExclusionBackup(new List<DefenderExclusionRecord> { new DefenderExclusionRecord { Type = rec.Type, Value = rec.Value, Status = "NotRemoved" } });
                    if (logger != null) logger.Warn(string.Format("Could not remove Defender {0} exclusion ({1}): {2}", rec.Type, rec.Value, err));
                }
                return ok;
            });
        }

        public static Task<Tuple<int, int>> RemoveDefenderExclusionsBatchAsync(List<DefenderExclusionRecord> items, AppLogger logger)
        {
            return Task.Run<Tuple<int, int>>(() =>
            {
                int okCnt = 0, failCnt = 0;
                if (items == null || items.Count == 0) return Tuple.Create(0, 0);

                List<DefenderExclusionRecord> backupUpdates = new List<DefenderExclusionRecord>();
                foreach (DefenderExclusionRecord rec in items)
                {
                    if (rec == null || string.IsNullOrWhiteSpace(rec.Value)) continue;
                    string err;
                    bool ok = TryModifyDefenderExclusionWmi("Remove", rec.Type, new string[] { rec.Value }, out err);
                    rec.Status = ok ? "Removed" : "NotRemoved";
                    backupUpdates.Add(rec);
                    if (ok)
                    {
                        okCnt++;
                        if (logger != null)
                            logger.Ok(string.Format("  Removed {0} {1} exclusion: {2}", rec.IsDangerous ? "DANGEROUS" : "App/Game", rec.Type, rec.Value));
                    }
                    else
                    {
                        failCnt++;
                        if (logger != null)
                            logger.Warn(string.Format("  Could not remove {0} exclusion: {1} ({2})", rec.Type, rec.Value, err));
                    }
                }
                if (backupUpdates.Count > 0) MergeIntoExclusionBackup(backupUpdates);
                return Tuple.Create(okCnt, failCnt);
            });
        }

        public static Task<Tuple<int, int>> RestoreDefenderExclusionsBatchAsync(List<DefenderExclusionRecord> items, AppLogger logger)
        {
            return Task.Run<Tuple<int, int>>(() =>
            {
                int okCnt = 0, failCnt = 0;
                if (items == null || items.Count == 0) return Tuple.Create(0, 0);

                List<DefenderExclusionRecord> backupUpdates = new List<DefenderExclusionRecord>();
                foreach (DefenderExclusionRecord rec in items)
                {
                    if (rec == null || string.IsNullOrWhiteSpace(rec.Value)) continue;
                    string err;
                    bool ok = TryModifyDefenderExclusionWmi("Add", rec.Type, new string[] { rec.Value }, out err);
                    if (ok)
                    {
                        okCnt++;
                        rec.Status = "Active";
                        backupUpdates.Add(rec);
                        if (logger != null)
                            logger.Ok(string.Format("  Restored Defender {0} exclusion: {1}", rec.Type, rec.Value));
                    }
                    else
                    {
                        failCnt++;
                        if (logger != null)
                            logger.Warn(string.Format("  Could not restore {0} exclusion: {1} ({2})", rec.Type, rec.Value, err));
                    }
                }
                if (backupUpdates.Count > 0) MergeIntoExclusionBackup(backupUpdates);
                return Tuple.Create(okCnt, failCnt);
            });
        }

        public class DefenderHealthStatus
        {
            public bool IsHealthy = false;
            public bool ServiceMissing = false;
            public bool RealTimeOff = false;
            public string ThirdPartyAvName = "";
            public string Detail = "";
        }

        public static Task<DefenderHealthStatus> CheckWindowsDefenderHealthAsync()
        {
            return Task.Run<DefenderHealthStatus>(() =>
            {
            DefenderHealthStatus st = new DefenderHealthStatus();
            try
            {
                // First check if a healthy 3rd-party antivirus (Kaspersky, ESET, Bitdefender, Avast, etc.) is actively protecting Windows!
                string thirdAv = DiagnosticsService.GetActiveThirdPartyAntivirusName();

                bool svcRunning = false;
                try
                {
                    using (ServiceController sc = new ServiceController("WinDefend"))
                    {
                        if (sc.StartType == ServiceStartMode.Disabled)
                        {
                            if (!string.IsNullOrEmpty(thirdAv))
                            {
                                st.IsHealthy = true;
                                st.ThirdPartyAvName = thirdAv;
                                st.Detail = "Protected by " + thirdAv;
                                return st;
                            }
                            st.Detail = "WinDefend service is Disabled";
                            return st;
                        }
                        svcRunning = (sc.Status == ServiceControllerStatus.Running);
                    }
                }
                catch
                {
                    if (!string.IsNullOrEmpty(thirdAv))
                    {
                        st.IsHealthy = true;
                        st.ThirdPartyAvName = thirdAv;
                        st.Detail = "Protected by " + thirdAv;
                        return st;
                    }
                    st.ServiceMissing = true;
                    st.Detail = "WinDefend service not found (stripped/modded build)";
                    return st;
                }

                if (!svcRunning)
                {
                    if (!string.IsNullOrEmpty(thirdAv))
                    {
                        st.IsHealthy = true;
                        st.ThirdPartyAvName = thirdAv;
                        st.Detail = "Protected by " + thirdAv;
                        return st;
                    }
                    st.Detail = "WinDefend service is Stopped";
                    return st;
                }

                object polDis = NativeHelpers.GetRegValue(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware");
                object polRtp = NativeHelpers.GetRegValue(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring");
                if ((polDis != null && Convert.ToInt32(polDis) == 1) || (polRtp != null && Convert.ToInt32(polRtp) == 1))
                {
                    if (!string.IsNullOrEmpty(thirdAv))
                    {
                        st.IsHealthy = true;
                        st.ThirdPartyAvName = thirdAv;
                        st.Detail = "Protected by " + thirdAv;
                        return st;
                    }
                    st.RealTimeOff = true;
                    st.Detail = "Defender disabled by Registry policy";
                    return st;
                }

                bool avEnabled = false, rtpEnabled = false;
                string wmiErr = "";
                try
                {
                    ManagementScope scope = new ManagementScope(@"\\.\ROOT\Microsoft\Windows\Defender");
                    scope.Connect();
                    SelectQuery q = new SelectQuery("SELECT AntivirusEnabled, RealTimeProtectionEnabled FROM MSFT_MpComputerStatus");
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, q))
                    {
                        foreach (ManagementObject obj in s.Get())
                        {
                            avEnabled = obj["AntivirusEnabled"] != null && Convert.ToBoolean(obj["AntivirusEnabled"]);
                            rtpEnabled = obj["RealTimeProtectionEnabled"] != null && Convert.ToBoolean(obj["RealTimeProtectionEnabled"]);
                            break;
                        }
                    }
                }
                catch (Exception ex) { wmiErr = ex.Message; }

                if (avEnabled && rtpEnabled)
                {
                    st.IsHealthy = true;
                    st.Detail = "Active and Real-Time Protection ON";
                    return st;
                }
                if (!string.IsNullOrEmpty(thirdAv))
                {
                    st.IsHealthy = true;
                    st.ThirdPartyAvName = thirdAv;
                    st.Detail = "Protected by " + thirdAv;
                    return st;
                }
                st.RealTimeOff = true;
                st.Detail = string.IsNullOrWhiteSpace(wmiErr)
                    ? string.Format("Real-Time Protection is OFF (AV={0}, RTP={1})", avEnabled, rtpEnabled)
                    : wmiErr;
            }
            catch (Exception ex)
            {
                st.Detail = ex.Message;
            }
            return st;
            });
        }

        public static string GetMpCmdRunPath()
        {
            try
            {
                string pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
                string platRoot = Path.Combine(pd, @"Microsoft\Windows Defender\Platform");
                if (Directory.Exists(platRoot))
                {
                    string[] dirs = Directory.GetDirectories(platRoot);
                    Array.Sort(dirs, (a, b) => string.Compare(b, a, StringComparison.OrdinalIgnoreCase));
                    foreach (string d in dirs)
                    {
                        string cand = Path.Combine(d, "MpCmdRun.exe");
                        if (File.Exists(cand)) return cand;
                    }
                }
                string pf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Windows Defender\MpCmdRun.exe");
                if (File.Exists(pf)) return pf;
            }
            catch { }
            return null;
        }

        public static Task<VirusScanReport> ForceRestoreUpdateDefenderAndQuickScanAsync(AppLogger logger)
        {
            return ForceRestoreUpdateDefenderAndQuickScanAsync(logger, false);
        }

        public static async Task<VirusScanReport> ForceRestoreUpdateDefenderAndQuickScanAsync(AppLogger logger, bool removeAllExclusions)
        {
            VirusScanReport rep = new VirusScanReport();

            // --- Step A: Clean Malware IFEO Debugger Hijacks (Virut / Sality / Trojan sabotage) ---
            logger.SetStatus("Checking for malware IFEO hijacks & security sabotage ...");
            string[] guardedExes = new string[]
            {
                "MsMpEng.exe", "MpCmdRun.exe", "NisSrv.exe", "SecurityHealthService.exe", "SecurityHealthSystray.exe",
                "taskmgr.exe", "regedit.exe", "cmd.exe", "powershell.exe", "rstrui.exe", "msconfig.exe", "sfc.exe", "dism.exe"
            };
            foreach (string exeName in guardedExes)
            {
                string ifeoPath = @"HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\" + exeName;
                object dbg = NativeHelpers.GetRegValue(ifeoPath, "Debugger");
                if (dbg != null && !string.IsNullOrWhiteSpace(dbg.ToString()))
                {
                    NativeHelpers.RemoveRegValue(ifeoPath, "Debugger");
                    rep.IfeoHijacksCleaned++;
                    logger.Warn("  Removed malware IFEO hijack on '" + exeName + "' (was: " + dbg.ToString() + ")");
                }
            }
            if (rep.IfeoHijacksCleaned > 0)
                logger.AddResult("Remove malware IFEO hijacks", "WARN", rep.IfeoHijacksCleaned + " hijacks removed");
            else
                logger.Ok("No malware IFEO debugger hijacks found.");

            // Clear policy locks that malware uses to disable TaskMgr / Regedit / CMD / Defender
            NativeHelpers.RemoveRegValue(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Policies\System", "DisableTaskMgr");
            NativeHelpers.RemoveRegValue(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Policies\System", "DisableRegistryTools");
            NativeHelpers.RemoveRegValue(@"HKLM:\SOFTWARE\Policies\Microsoft\Windows\System", "DisableCMD");
            logger.SetSubProgress(0.10);

            // --- Step B: Force-Enable Windows Update FIRST ---
            logger.SetStatus("Checking & force-enabling Windows Update ...");
            await SetWindowsUpdateStateAsync(true, logger);
            string[] wuExtra = new string[] { "CryptSvc", "TrustedInstaller", "msiserver" };
            foreach (string s in wuExtra)
            {
                await SetServiceStartupAsync(s, s == "CryptSvc" ? "Auto" : "Manual");
                await StartServiceSafeAsync(s);
            }
            logger.SetSubProgress(0.22);

            // --- Step C: Deep Windows Defender & SecurityHealth Repair (also recovers X-Lite / partially disabled Defender) ---
            logger.SetStatus("Checking & repairing Windows Defender (including X-Lite partial removals) ...");

            // Remove all Defender disable policies (shared helper)
            ClearDefenderBlockingPolicyValues();

            // Restore Defender kernel filter drivers + services (also writes registry Start if sc.exe blocked on modded builds)
            Dictionary<string, Tuple<string, int>> defDriversAndSvcs = new Dictionary<string, Tuple<string, int>>
            {
                { "WdFilter",              Tuple.Create("Auto", 0) },    // Boot mini-filter
                { "WdBoot",                Tuple.Create("Auto", 0) },    // Boot driver
                { "WdNisDrv",              Tuple.Create("Manual", 3) },
                { "WinDefend",             Tuple.Create("Auto", 2) },
                { "WdNisSvc",              Tuple.Create("Manual", 3) },
                { "SecurityHealthService", Tuple.Create("Manual", 3) },
                { "wscsvc",                Tuple.Create("Delayed", 2) }, // Security Center
                { "BFE",                   Tuple.Create("Auto", 2) },
                { "mpssvc",                Tuple.Create("Auto", 2) }
            };
            foreach (KeyValuePair<string, Tuple<string, int>> kv in defDriversAndSvcs)
            {
                try
                {
                    string regSvc = @"HKLM:\SYSTEM\CurrentControlSet\Services\" + kv.Key;
                    if (NativeHelpers.RegKeyExists(regSvc))
                    {
                        object curStart = NativeHelpers.GetRegValue(regSvc, "Start");
                        if (curStart != null && Convert.ToInt32(curStart) == 4) // 4 = Disabled!
                        {
                            bool okSc = await SetServiceStartupAsync(kv.Key, kv.Value.Item1);
                            if (!okSc)
                            {
                                try { NativeHelpers.SetRegDword(regSvc, "Start", kv.Value.Item2); } catch { }
                            }
                            logger.Ok("  Restored disabled security service/driver: " + kv.Key);
                        }
                    }
                }
                catch { }
            }

            // Try DISM Enable-Feature for Windows-Defender (helps X-Lite builds where feature was toggled off)
            string mpCmd = GetMpCmdRunPath();
            if (string.IsNullOrEmpty(mpCmd))
            {
                logger.Warn("Windows Defender binaries not found - attempting DISM feature restore (X-Lite / stripped recovery)...");
                await NativeHelpers.RunProcessAsync(
                    Path.Combine(Environment.SystemDirectory, "dism.exe"),
                    "/Online /Enable-Feature /FeatureName:Windows-Defender /All /NoRestart",
                    600, logger, "Restoring Defender Feature (DISM)", true);
                mpCmd = GetMpCmdRunPath();
            }

            // Re-register Windows Security UI (Microsoft.SecHealthUI) if missing/corrupt on X-Lite
            string psSecUi = @"
try {
    Get-AppxPackage -AllUsers Microsoft.SecHealthUI -ErrorAction SilentlyContinue | ForEach-Object {
        Add-AppxPackage -DisableDevelopmentMode -Register ($_.InstallLocation + '\AppXManifest.xml') -ErrorAction SilentlyContinue
    }
    Write-Output 'SECUI_OK'
} catch {}
";
            await NativeHelpers.RunPowerShellAsync(psSecUi, 60, logger, "Repairing Windows Security UI");

            // Start services & force Defender preferences ON
            await StartServiceSafeAsync("BFE");
            await StartServiceSafeAsync("mpssvc");
            await StartServiceSafeAsync("wscsvc");
            await StartServiceSafeAsync("SecurityHealthService");
            await StartServiceSafeAsync("WinDefend");
            await StartServiceSafeAsync("WdNisSvc");
            await SetDefenderStateAsync(true, logger, true);
            logger.SetSubProgress(0.40);

            // Exclusions Handling:
            // - Virus Rescue (removeAllExclusions == true): removes EVERY Windows Defender exclusion (both dangerous AND apps/games) so malware cannot hide in ANY excluded folder,
            //   while saving a complete categorized backup so the user can review & restore trusted apps/games afterwards!
            // - Normal Setup (removeAllExclusions == false): auto-removes dangerous malware-style exclusions only, keeping user app/game folders untouched & reviewable.
            logger.SetStatus(removeAllExclusions
                ? "Virus Rescue: Removing ALL Windows Defender exclusions (backing up apps/games for review) ..."
                : "Auditing Windows Defender exclusions (removing dangerous only, keeping apps/games) ...");

            List<DefenderExclusionRecord> liveExcls = await GetCurrentDefenderExclusionsAsync();
            foreach (DefenderExclusionRecord exItem in liveExcls)
                exItem.IsDangerous = IsDangerousDefenderExclusion(exItem.Type, exItem.Value);

            if (liveExcls.Count > 0)
            {
                if (removeAllExclusions)
                {
                    logger.Info(string.Format("Virus Rescue: Found {0} Defender exclusion(s) — removing ALL for a zero-blind-spot scan (full backup saved for easy restore)...", liveExcls.Count));
                    await RemoveDefenderExclusionsBatchAsync(liveExcls, logger);
                    foreach (DefenderExclusionRecord exItem in liveExcls)
                    {
                        rep.ExclusionsSnapshot.Add(exItem);
                        if (exItem.Status == "Removed")
                        {
                            if (exItem.IsDangerous) rep.SuspiciousExclusionsCleaned++;
                            else rep.UserExclusionsRemoved++;
                        }
                        else
                        {
                            rep.ExclusionsNotRemoved++;
                        }
                    }
                    string detail = string.Format("{0} dangerous removed, {1} apps/games removed (restorable), {2} not removed",
                        rep.SuspiciousExclusionsCleaned, rep.UserExclusionsRemoved, rep.ExclusionsNotRemoved);
                    logger.Ok("Virus Rescue exclusions sweep: " + detail);
                    logger.AddResult("Remove ALL Defender exclusions (Virus Rescue)", rep.ExclusionsNotRemoved > 0 ? "WARN" : "OK", detail);
                }
                else
                {
                    List<DefenderExclusionRecord> toRemove = new List<DefenderExclusionRecord>();
                    List<DefenderExclusionRecord> toKeep = new List<DefenderExclusionRecord>();
                    foreach (DefenderExclusionRecord exItem in liveExcls)
                    {
                        if (exItem.IsDangerous) toRemove.Add(exItem);
                        else toKeep.Add(exItem);
                    }
                    if (toRemove.Count > 0)
                        await RemoveDefenderExclusionsBatchAsync(toRemove, logger);
                    foreach (DefenderExclusionRecord rItem in toRemove)
                    {
                        rep.ExclusionsSnapshot.Add(rItem);
                        if (rItem.Status == "Removed") rep.SuspiciousExclusionsCleaned++;
                        else rep.ExclusionsNotRemoved++;
                    }
                    foreach (DefenderExclusionRecord kItem in toKeep)
                    {
                        kItem.Status = "Active";
                        rep.UserExclusionsKept++;
                        rep.ExclusionsSnapshot.Add(kItem);
                        logger.Info(string.Format("  Kept user App/Game {0} exclusion (reviewable in Defender Exclusions): {1}", kItem.Type, kItem.Value));
                    }
                    if (toKeep.Count > 0) MergeIntoExclusionBackup(toKeep);
                    string detail = string.Format("{0} dangerous removed, {1} not removed, {2} user apps/games kept",
                        rep.SuspiciousExclusionsCleaned, rep.ExclusionsNotRemoved, rep.UserExclusionsKept);
                    logger.Ok("Defender exclusions audit: " + detail);
                    logger.AddResult("Smart Defender exclusions audit", rep.ExclusionsNotRemoved > 0 ? "WARN" : "OK", detail);
                }
            }
            else
            {
                logger.Ok("No Windows Defender exclusions were present.");
            }

            mpCmd = GetMpCmdRunPath();
            if (string.IsNullOrEmpty(mpCmd))
            {
                rep.DefenderBinariesMissing = true;
                rep.DefenderOperational = false;
                logger.Error("Windows Defender engine (MpCmdRun.exe) is completely stripped from this custom Windows ISO (e.g. hard-stripped X-Lite).");
                logger.Warn("Cannot run Defender Quick Scan on this build. Recommendation: run DISM/SFC repair or clean-install stock Windows 10/11.");
                logger.AddResult("Windows Defender Quick Scan", "WARN", "Defender binaries stripped from OS");
                logger.SetSubProgress(1.0);
                return rep;
            }

            // --- Step D: Update Defender Virus Signatures ---
            if (await WaitInternetAsync(5))
            {
                logger.SetStatus("Updating Windows Defender virus signatures ...");
                logger.Info("Updating Windows Defender signatures (MpCmdRun -SignatureUpdate) ...");
                ProcResult sigR = await NativeHelpers.RunProcessAsync(mpCmd, "-SignatureUpdate", 300, logger, "Updating Defender Signatures", true);
                if (sigR.ExitCode == 0) { logger.Ok("Windows Defender signatures updated."); logger.AddResult("Defender signature update", "OK", "Up-to-date"); }
                else { logger.Warn("Signature update returned " + sigR.ExitCode + " (continuing scan with existing definitions)."); }
            }
            logger.SetSubProgress(0.55);

            // --- Step E: Run Windows Defender Quick Scan & Auto-Remediation ---
            long scanStartUtcTicks = DateTime.UtcNow.AddSeconds(-15).Ticks;
            bool scanFinishedClean = false;
            string scanCleanDetail = "0 threats detected";

            logger.SetStatus("Running Windows Defender Quick Scan ...");
            logger.Info("Running Windows Defender Quick Scan (MpCmdRun -Scan -ScanType 1) ...");
            ProcResult scanR = await NativeHelpers.RunProcessAsync(mpCmd, "-Scan -ScanType 1", 1800, logger, "Defender Quick Scan", true);
            rep.DefenderOperational = true;

            if (scanR.ExitCode == 0)
            {
                logger.Ok("Windows Defender Quick Scan finished: no active threats reported by Quick Scan.");
                scanFinishedClean = true;
            }
            else if (scanR.ExitCode == 2)
            {
                logger.Warn("Windows Defender Quick Scan DETECTED THREATS (exit code 2)!");
                rep.ThreatsDetected = Math.Max(1, rep.ThreatsDetected);
            }
            else
            {
                logger.Warn("MpCmdRun Quick Scan returned exit " + scanR.ExitCode + " - trying native WMI Quick Scan fallback...");
                string wmiScanErr = "";
                bool wmiScanOk = await Task.Run<bool>(() =>
                {
                    try
                    {
                        using (ManagementClass mpScan = new ManagementClass(@"\\.\ROOT\Microsoft\Windows\Defender:MSFT_MpScan"))
                        {
                            ManagementBaseObject inParams = mpScan.GetMethodParameters("Start");
                            inParams["ScanType"] = (byte)1; // QuickScan
                            mpScan.InvokeMethod("Start", inParams, null);
                            return true;
                        }
                    }
                    catch (Exception ex) { wmiScanErr = ex.Message; return false; }
                });
                if (wmiScanOk)
                {
                    logger.Ok("Windows Defender Quick Scan completed via native WMI fallback.");
                    scanFinishedClean = true;
                    scanCleanDetail = "0 threats (WMI QuickScan fallback)";
                }
                else
                {
                    logger.Warn("WMI Quick Scan fallback note: " + wmiScanErr);
                }
            }
            logger.SetSubProgress(0.85);

            // Query ONLY threats detected during THIS scan (since scanStartUtcTicks) or still currently active (IsActive == true) via native WMI!
            DateTime cutoffUtc = new DateTime(scanStartUtcTicks, DateTimeKind.Utc);
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\ROOT\Microsoft\Windows\Defender");
                scope.Connect();
                Dictionary<string, string> threatMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> resList = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int activeCount = 0;
                int detCount = 0;

                using (ManagementObjectSearcher ts = new ManagementObjectSearcher(scope, new SelectQuery("SELECT ThreatID, ThreatName, IsActive FROM MSFT_MpThreat")))
                {
                    foreach (ManagementObject t in ts.Get())
                    {
                        string tid = t["ThreatID"] != null ? Convert.ToString(t["ThreatID"]) : "";
                        string tname = t["ThreatName"] != null ? Convert.ToString(t["ThreatName"]) : "";
                        bool isAct = t["IsActive"] != null && Convert.ToBoolean(t["IsActive"]);
                        if (!string.IsNullOrEmpty(tid) && !string.IsNullOrEmpty(tname)) threatMap[tid] = tname;
                        if (isAct)
                        {
                            activeCount++;
                            if (!string.IsNullOrEmpty(tname)) names.Add(tname);
                        }
                    }
                }

                using (ManagementObjectSearcher ds = new ManagementObjectSearcher(scope, new SelectQuery("SELECT ThreatID, InitialDetectionTime, Resources FROM MSFT_MpThreatDetection")))
                {
                    foreach (ManagementObject d in ds.Get())
                    {
                        string rawTime = d["InitialDetectionTime"] != null ? Convert.ToString(d["InitialDetectionTime"]) : "";
                        DateTime dtUtc;
                        bool inWindow = false;
                        if (!string.IsNullOrEmpty(rawTime))
                        {
                            try { dtUtc = ManagementDateTimeConverter.ToDateTime(rawTime).ToUniversalTime(); inWindow = (dtUtc >= cutoffUtc); }
                            catch { }
                        }
                        if (!inWindow) continue;
                        detCount++;
                        string tid = d["ThreatID"] != null ? Convert.ToString(d["ThreatID"]) : "";
                        string mapped;
                        if (!string.IsNullOrEmpty(tid) && threatMap.TryGetValue(tid, out mapped)) names.Add(mapped);
                        string[] resArr = d["Resources"] as string[];
                        if (resArr != null)
                        {
                            foreach (string rs in resArr) { if (!string.IsNullOrWhiteSpace(rs)) resList.Add(rs.Trim()); }
                        }
                    }
                }

                int totalThreats = Math.Max(detCount, activeCount);
                if (totalThreats > rep.ThreatsDetected) rep.ThreatsDetected = totalThreats;
                foreach (string tn in names)
                {
                    rep.ThreatNames.Add(tn);
                    logger.Warn("  Detected threat: " + tn);
                    if (Regex.IsMatch(tn, @"Virut|Sality|Ramnit|Neshta|Virgo|Expiro|Ransom|Rootkit|Bootkit|FileInfector", RegexOptions.IgnoreCase))
                        rep.SevereMalwareFound = true;
                }
                foreach (string rs in resList)
                {
                    logger.Warn("  Affected item: " + rs);
                }
            }
            catch { }

            if (rep.ThreatsDetected > 0)
            {
                logger.Warn(string.Format("Total active/current-scan threats detected: {0} (Severe file-infector: {1})", rep.ThreatsDetected, rep.SevereMalwareFound));
                logger.AddResult("Defender Quick Scan", "WARN", rep.ThreatsDetected + " threat(s) detected & processed");
            }
            else if (scanFinishedClean)
            {
                logger.AddResult("Defender Quick Scan", "OK", scanCleanDetail);
            }
            else
            {
                logger.AddResult("Defender Quick Scan", "WARN", "Exit " + scanR.ExitCode);
            }
            logger.SetSubProgress(1.0);
            return rep;
        }

        // Reinstalls / force-repairs ONLY core runtime DLLs & SDKs (VC++, DirectX, .NET, Python, Java, Node, WebView2) to replace virus-corrupted DLLs!
        public static async Task RepairAndReinstallCoreSdksAndRuntimesAsync(string localDir, SystemProfile sp, AppLogger logger)
        {
            logger.SetStatus("Repairing / reinstalling core SDKs & Runtime DLLs (VC++, DirectX, .NET, Python, Java, Node) ...");

            // 1) Ensure .NET Framework 3.5 is intact
            await ConfirmNetFx3Async(logger);

            string wg = NativeHelpers.GetWingetPath();
            if (string.IsNullOrEmpty(wg))
                wg = await BootstrapWingetIfMissingAsync(localDir, sp, logger);

            // 2) Repair DirectX runtime DLLs first via genuine Microsoft dxwebsetup / offline redist (never winget's empty UWP Appx!)
            await InstallDirectXOfficialOnlineAsync(null, localDir, true, logger);
            logger.SetSubProgress(0.12);

            if (string.IsNullOrEmpty(wg) || !await WaitInternetAsync(10))
            {
                logger.Warn("Offline or winget unavailable - falling back to local SDK/Runtime installers if present.");
                if (!string.IsNullOrWhiteSpace(localDir) && Directory.Exists(localDir))
                    await RunLocalInstallsAsync(localDir, logger);
                logger.SetSubProgress(1.0);
                return;
            }

            // 3) Virus Rescue FORCE-REPAIR: always force-reinstall core runtime DLLs (VC++ 2005-2022, .NET Desktop 5/6/7/8, WebView2),
            //    and force-repair Developer SDKs (.NET SDK, Python, Java, Node.js, ADB) ONLY if already installed on this PC!
            string osArch = sp.Is64BitOS ? "x64" : "x86";
            OnlinePackageManager.ClearCaches();
            bool hasDotNetSdk10 = OnlinePackageManager.TestDotnetSdk("10.0.0");
            bool hasPython      = OnlinePackageManager.TestInstalledName(@"^Python\s+3\.", "");
            bool hasJava        = OnlinePackageManager.TestInstalledName(@"(Temurin|OpenJDK|Java.*Development Kit|Java\s+\d+)", "");
            bool hasNode        = OnlinePackageManager.TestInstalledName(@"^Node\.js", "");
            bool hasAdb         = IsAdbExeAvailable();

            List<Tuple<string, List<string>, string, bool>> repairPkgs = new List<Tuple<string, List<string>, string, bool>>();
            string[] years = new string[] { "2005", "2008", "2010", "2012", "2013", "2015+" };
            foreach (string yr in years)
            {
                string disp = yr == "2015+" ? "2015-2022" : yr;
                repairPkgs.Add(Tuple.Create("Visual C++ " + disp + " x86", new List<string> { "Microsoft.VCRedist." + yr + ".x86" }, "", true));
                if (sp.Is64BitOS)
                    repairPkgs.Add(Tuple.Create("Visual C++ " + disp + " x64", new List<string> { "Microsoft.VCRedist." + yr + ".x64" }, "", true));
            }
            repairPkgs.Add(Tuple.Create(".NET Desktop Runtime 5", new List<string> { "Microsoft.DotNet.DesktopRuntime.5" }, "", true));
            repairPkgs.Add(Tuple.Create(".NET Desktop Runtime 6", new List<string> { "Microsoft.DotNet.DesktopRuntime.6" }, "", true));
            repairPkgs.Add(Tuple.Create(".NET Desktop Runtime 7", new List<string> { "Microsoft.DotNet.DesktopRuntime.7" }, "", true));
            repairPkgs.Add(Tuple.Create(".NET Desktop Runtime 8", new List<string> { "Microsoft.DotNet.DesktopRuntime.8" }, "", true));
            repairPkgs.Add(Tuple.Create(".NET Desktop Runtime 9", new List<string> { "Microsoft.DotNet.DesktopRuntime.9" }, "", true));
            repairPkgs.Add(Tuple.Create(".NET Desktop Runtime 10", new List<string> { "Microsoft.DotNet.DesktopRuntime.10" }, "", true));
            repairPkgs.Add(Tuple.Create("Microsoft Edge WebView2", new List<string> { "Microsoft.EdgeWebView2Runtime" }, "", true));

            if (hasDotNetSdk10)
                repairPkgs.Add(Tuple.Create(".NET SDK 10", new List<string> { "Microsoft.DotNet.SDK.10" }, "", true));
            if (hasPython)
            {
                List<string> pyIds = await DiscoverLatestWingetIdsAsync(wg, "Python.Python.3.", @"Python\.Python\.3\.\d+", new string[] { "Python.Python.3.15", "Python.Python.3.14", "Python.Python.3.13" });
                repairPkgs.Add(Tuple.Create("Python Latest (" + osArch + ")", pyIds, osArch, true));
            }
            if (hasJava)
            {
                List<string> javaIds = await DiscoverLatestWingetIdsAsync(wg, "EclipseAdoptium.Temurin.", @"EclipseAdoptium\.Temurin\.\d+\.JDK", new string[] { "EclipseAdoptium.Temurin.27.JDK", "EclipseAdoptium.Temurin.25.JDK", "EclipseAdoptium.Temurin.21.JDK" });
                repairPkgs.Add(Tuple.Create("Java JDK Latest (" + osArch + ")", javaIds, osArch, true));
            }
            if (hasNode)
                repairPkgs.Add(Tuple.Create("Node.js LTS", new List<string> { "OpenJS.NodeJS.LTS" }, "", true));
            if (hasAdb)
                repairPkgs.Add(Tuple.Create("Android Platform Tools", new List<string> { "Google.PlatformTools" }, "", true));

            for (int i = 0; i < repairPkgs.Count; i++)
            {
                logger.SetSubProgress(0.12 + 0.88 * ((double)i / repairPkgs.Count));
                Tuple<string, List<string>, string, bool> p = repairPkgs[i];
                try
                {
                    logger.SetStatus("Force-Repairing / Installing " + p.Item1 + " ...");
                    bool ok = false; long lastCode = -1; string note = "";
                    foreach (string id in p.Item2)
                    {
                        try
                        {
                            Tuple<bool, long, string> res = await ForceInstallOrRepairWingetIdAsync(wg, id, p.Item3, p.Item4, logger);
                            lastCode = res.Item2;
                            note = res.Item3;
                            if (res.Item1) { ok = true; break; }
                        }
                        catch (Exception ex) { note = ex.Message; }
                    }
                    if (!ok && p.Item2.Contains("Google.PlatformTools") && await InstallGooglePlatformToolsDirectAsync(logger))
                    { ok = true; note = "dl.google.com (C:\\platform-tools)"; }
                    if (ok) { logger.Ok("SDK/DLL Repair: " + p.Item1 + " -> OK [" + note + "]"); logger.AddResult("Repair " + p.Item1, "OK", note); }
                    else { logger.Warn("SDK/DLL Repair: " + p.Item1 + " -> exit " + lastCode); logger.AddResult("Repair " + p.Item1, "WARN", "exit " + lastCode); }
                }
                catch (Exception ex) { logger.Error("SDK/DLL Repair " + p.Item1 + ": " + ex.Message); }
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

        // =========================================================================
        // 17. DEEP UNINSTALLER ENGINE (Desktop Programs + Orphan Leftover Caches)
        // =========================================================================
        public enum DeepUninstallKind
        {
            InstalledProgram,
            BrokenRegistryLeftover,
            OrphanFolderCache
        }

        public class DeepUninstallItem
        {
            public string Key = "";
            public string DisplayName = "";
            public string Publisher = "";
            public string Version = "";
            public string InstallLocation = "";
            public string UninstallString = "";
            public string QuietUninstallString = "";
            public string IconSourcePath = "";
            public string RegistryKeyPath = "";
            public bool IsHklm = true;
            public bool IsWow64 = false;
            public bool IsMsi = false;
            public string MsiProductCode = "";
            public DeepUninstallKind Kind = DeepUninstallKind.InstalledProgram;
            public long EstimatedBytes = 0;
            public List<string> DetectedPaths = new List<string>();
        }

        private static readonly HashSet<string> _protectedFolderNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "windows", "windowsapps", "modifiablewindowsapps", "common files", "internet explorer",
            "reference assemblies", "msbuild", "dotnet", "package cache", "packages", "temp", "tmp",
            "d3dscache", "connecteddevicesplatform", "comms", "publishers", "virtualstore", "programs",
            "crashdumps", "squirreltemp", "cef", "microsoft", "microsoft one drive", "microsoft onedrive",
            "windows defender", "windows mail", "windows media player", "windows nt", "windows photo viewer",
            "windows portable devices", "windows security", "windowspowershell", "windows sidebar",
            "nvidia", "nvidia corporation", "amd", "ati", "ati technologies", "intel", "realtek",
            "gigabyte", "asus", "dell", "hp", "hewlett-packard", "lenovo", "acer", "msi",
            "google", "mozilla firefox", "bravesoftware", "apple", "apple inc", "apple computer", "bonjour",
            "samsung", "huawei", "platform-tools", "ibogy", "antigravity", "steam", "epic games",
            "riot games", "ubisoft", "discord", "telegram desktop", "whatsapp", "git", "nodejs",
            "java", "eclipse adoptium", "mysql", "winrar", "7-zip", "videolan", "tonec", "ultraviewer",
            "system32", "syswow64", "driverstore", "uninstall information", "installshield installation information",
            "history", "cache", "fontcache", "iconcache", "start menu", "desktop", "documents", "downloads",
            "openal", "vulkanrt", "chocolatey", "scoop", "nuget", "npm", "npm-cache", "pip", "yarn", "pnpm",
            "downloaded installations", "backup", "backups", "fontconfig", "easyanticheat", "battleye",
            "rockstar games", "ubisoft game launcher", "ea desktop", "electronic arts",
            "goldberg socialclub emu saves", "renpy", "pc manager store"
        };

        private static bool IsSafeProtectedFolderName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length <= 2) return true;
            if (_protectedFolderNames.Contains(name.Trim())) return true;
            if (Regex.IsMatch(name, @"^(Microsoft|Windows|NVIDIA|AMD|Intel|Realtek|GIGABYTE|Python|iBogy|Antigravity|EpicGames|Adobe|OneDrive|Edge|Chrome)", RegexOptions.IgnoreCase))
                return true;
            return false;
        }

        private static string ExtractExePathFromCommand(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return "";
            string c = Environment.ExpandEnvironmentVariables(cmd.Trim());
            if (c.StartsWith("\""))
            {
                int end = c.IndexOf('"', 1);
                if (end > 1) return c.Substring(1, end - 1).Trim();
            }
            Match m = Regex.Match(c, @"^([A-Za-z]:\\[^""]*?\.(?:exe|bat|cmd|msi))(?:\s|,|$)", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value.Trim();
            return "";
        }

        private static long CalcFolderBytesCapped(string dir, int maxFiles)
        {
            long sum = 0;
            int count = 0;
            try
            {
                Stack<Tuple<string, int>> st = new Stack<Tuple<string, int>>();
                st.Push(Tuple.Create(dir, 0));
                while (st.Count > 0 && count < maxFiles)
                {
                    Tuple<string, int> cur = st.Pop();
                    if (cur.Item2 > 4) continue;
                    string[] files = null;
                    try { files = Directory.GetFiles(cur.Item1); } catch { continue; }
                    foreach (string f in files)
                    {
                        count++;
                        try { sum += new FileInfo(f).Length; } catch { }
                        if (count >= maxFiles) break;
                    }
                    if (cur.Item2 < 4)
                    {
                        try
                        {
                            foreach (string sub in Directory.GetDirectories(cur.Item1))
                                st.Push(Tuple.Create(sub, cur.Item2 + 1));
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return sum;
        }

        private static bool FolderContainsAnyExe(string dir)
        {
            try
            {
                Stack<Tuple<string, int>> st = new Stack<Tuple<string, int>>();
                st.Push(Tuple.Create(dir, 0));
                int scanned = 0;
                while (st.Count > 0 && scanned < 400)
                {
                    Tuple<string, int> cur = st.Pop();
                    string[] files = null;
                    try { files = Directory.GetFiles(cur.Item1); } catch { continue; }
                    foreach (string f in files)
                    {
                        scanned++;
                        if (f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return true;
                        if (scanned >= 400) break;
                    }
                    if (cur.Item2 < 3)
                    {
                        try
                        {
                            foreach (string sub in Directory.GetDirectories(cur.Item1))
                                st.Push(Tuple.Create(sub, cur.Item2 + 1));
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool FolderLooksLikeGameSaves(string dir)
        {
            try
            {
                Stack<Tuple<string, int>> st = new Stack<Tuple<string, int>>();
                st.Push(Tuple.Create(dir, 0));
                int scanned = 0;
                while (st.Count > 0 && scanned < 250)
                {
                    Tuple<string, int> cur = st.Pop();
                    string[] files = null;
                    try { files = Directory.GetFiles(cur.Item1); } catch { continue; }
                    foreach (string f in files)
                    {
                        scanned++;
                        string fn = Path.GetFileName(f);
                        if (fn.EndsWith(".sav", StringComparison.OrdinalIgnoreCase) ||
                            fn.EndsWith(".save", StringComparison.OrdinalIgnoreCase))
                            return true;
                        if (scanned >= 250) break;
                    }
                    if (cur.Item2 < 2)
                    {
                        try
                        {
                            foreach (string sub in Directory.GetDirectories(cur.Item1))
                            {
                                string sn = Path.GetFileName(sub);
                                if (sn.Equals("Saves", StringComparison.OrdinalIgnoreCase) ||
                                    sn.Equals("SaveGames", StringComparison.OrdinalIgnoreCase) ||
                                    sn.StartsWith("Save", StringComparison.OrdinalIgnoreCase))
                                    return true;
                                st.Push(Tuple.Create(sub, cur.Item2 + 1));
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return false;
        }

        private static string NormalizeToken(string s)
        {
            return Regex.Replace((s ?? "").ToLowerInvariant(), @"[^a-z0-9]", "");
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        private static string QueryProcessPathSafe(int pid)
        {
            const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
            IntPtr hProc = IntPtr.Zero;
            try
            {
                hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (hProc == IntPtr.Zero) return null;
                StringBuilder sb = new StringBuilder(1024);
                uint sz = (uint)sb.Capacity;
                if (QueryFullProcessImageName(hProc, 0, sb, ref sz) && sz > 0)
                    return sb.ToString();
            }
            catch { }
            finally
            {
                if (hProc != IntPtr.Zero) { try { CloseHandle(hProc); } catch { } }
            }
            return null;
        }

        public static Task<List<DeepUninstallItem>> ScanDesktopProgramsAndLeftoversAsync()
        {
            return Task.Run<List<DeepUninstallItem>>(() =>
            {
                List<DeepUninstallItem> result = new List<DeepUninstallItem>();
                HashSet<string> seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> knownTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                HashSet<string> knownDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                // Collect running process paths so we never mark an active app folder as orphan
                HashSet<string> runningDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    foreach (Process p in Process.GetProcesses())
                    {
                        using (p)
                        {
                            try
                            {
                                string fn = QueryProcessPathSafe(p.Id);
                                if (!string.IsNullOrEmpty(fn))
                                {
                                    runningDirs.Add(Path.GetDirectoryName(fn));
                                    knownTokens.Add(NormalizeToken(Path.GetFileNameWithoutExtension(fn)));
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }

                // 1) Enumerate Uninstall Registry (HKLM64, HKLM32, HKCU)
                Tuple<RegistryHive, RegistryView, bool, bool>[] roots = new Tuple<RegistryHive, RegistryView, bool, bool>[]
                {
                    Tuple.Create(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default, true, false),
                    Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry32, true, true),
                    Tuple.Create(RegistryHive.CurrentUser, RegistryView.Default, false, false)
                };
                Regex hideRuntimeRx = new Regex(
                    @"^(Microsoft Visual C\+\+ \d+|Microsoft \.NET |Windows Software Development Kit|Microsoft Windows Desktop Runtime|Update for |Security Update |Hotfix for |Office \d+ Click-to-Run (Licensing|Extensibility)|Microsoft ASP\.NET)",
                    RegexOptions.IgnoreCase);

                foreach (var rt in roots)
                {
                    try
                    {
                        using (RegistryKey bk = RegistryKey.OpenBaseKey(rt.Item1, rt.Item2))
                        using (RegistryKey uk = bk.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", false))
                        {
                            if (uk == null) continue;
                            foreach (string subName in uk.GetSubKeyNames())
                            {
                                try
                                {
                                    using (RegistryKey sk = uk.OpenSubKey(subName, false))
                                    {
                                        if (sk == null) continue;
                                        string dn = Convert.ToString(sk.GetValue("DisplayName") ?? "").Trim();
                                        if (string.IsNullOrEmpty(dn)) continue;
                                        object scObj = sk.GetValue("SystemComponent");
                                        if (scObj != null && Convert.ToInt32(scObj) == 1) continue;
                                        if (!string.IsNullOrEmpty(Convert.ToString(sk.GetValue("ParentKeyName") ?? ""))) continue;
                                        string relType = Convert.ToString(sk.GetValue("ReleaseType") ?? "");
                                        if (Regex.IsMatch(relType, @"^(Security Update|Update|Hotfix)$", RegexOptions.IgnoreCase)) continue;
                                        if (Regex.IsMatch(dn, @"\bKB\d{6,}\b", RegexOptions.IgnoreCase)) continue;

                                        string pub = Convert.ToString(sk.GetValue("Publisher") ?? "").Trim();
                                        string ver = Convert.ToString(sk.GetValue("DisplayVersion") ?? "").Trim();
                                        string instLoc = Environment.ExpandEnvironmentVariables(Convert.ToString(sk.GetValue("InstallLocation") ?? "").Trim().Trim('"'));
                                        string uninst = Convert.ToString(sk.GetValue("UninstallString") ?? "").Trim();
                                        string qUninst = Convert.ToString(sk.GetValue("QuietUninstallString") ?? "").Trim();
                                        string dIcon = Convert.ToString(sk.GetValue("DisplayIcon") ?? "").Trim();
                                        string ntName = NormalizeToken(dn);
                                        if (ntName.Length >= 3) knownTokens.Add(ntName);
                                        string ntPub = NormalizeToken(pub);
                                        if (ntPub.Length >= 4) knownTokens.Add(ntPub);
                                        if (!string.IsNullOrEmpty(instLoc)) knownDirs.Add(instLoc.TrimEnd('\\'));

                                        if (hideRuntimeRx.IsMatch(dn)) continue;
                                        if (string.IsNullOrEmpty(uninst) && string.IsNullOrEmpty(qUninst)) continue;

                                        string dedup = dn + "|" + ver;
                                        if (!seenNames.Add(dedup)) continue;

                                        string msiCode = "";
                                        bool isMsi = false;
                                        Match mm = Regex.Match(subName, @"^\{[0-9A-Fa-f\-]{36}\}$");
                                        if (mm.Success) { isMsi = true; msiCode = subName; }
                                        else
                                        {
                                            Match um = Regex.Match(uninst, @"msiexec(\.exe)?\s+/[IxX]\s*(\{[0-9A-Fa-f\-]{36}\})", RegexOptions.IgnoreCase);
                                            if (um.Success) { isMsi = true; msiCode = um.Groups[2].Value; }
                                        }

                                        string uninstExe = ExtractExePathFromCommand(uninst);
                                        string iconPath = dIcon;
                                        int comma = iconPath.LastIndexOf(',');
                                        if (comma > 0) iconPath = iconPath.Substring(0, comma).Trim().Trim('"');
                                        if (!File.Exists(iconPath)) iconPath = File.Exists(uninstExe) ? uninstExe : "";

                                        bool dirExists = !string.IsNullOrEmpty(instLoc) && Directory.Exists(instLoc);
                                        bool uninstExists = isMsi || (!string.IsNullOrEmpty(uninstExe) && File.Exists(uninstExe));
                                        long estBytes = 0;
                                        object estObj = sk.GetValue("EstimatedSize");
                                        if (estObj != null) { try { estBytes = Convert.ToInt64(estObj) * 1024L; } catch { } }

                                        DeepUninstallKind kind = (!dirExists && !uninstExists)
                                            ? DeepUninstallKind.BrokenRegistryLeftover
                                            : DeepUninstallKind.InstalledProgram;

                                        string hivePrefix = rt.Item3 ? (rt.Item4 ? @"HKLM:\SOFTWARE\WOW6432Node" : @"HKLM:\SOFTWARE") : @"HKCU:\SOFTWARE";
                                        DeepUninstallItem item = new DeepUninstallItem
                                        {
                                            Key = "REG|" + (rt.Item3 ? "LM" : "CU") + (rt.Item4 ? "32|" : "64|") + subName,
                                            DisplayName = dn,
                                            Publisher = pub,
                                            Version = ver,
                                            InstallLocation = instLoc,
                                            UninstallString = uninst,
                                            QuietUninstallString = qUninst,
                                            IconSourcePath = iconPath,
                                            RegistryKeyPath = hivePrefix + @"\Microsoft\Windows\CurrentVersion\Uninstall\" + subName,
                                            IsHklm = rt.Item3,
                                            IsWow64 = rt.Item4,
                                            IsMsi = isMsi,
                                            MsiProductCode = msiCode,
                                            Kind = kind,
                                            EstimatedBytes = estBytes
                                        };
                                        if (kind == DeepUninstallKind.BrokenRegistryLeftover)
                                            item.DetectedPaths = FindLeftoverPathsForApp(item);
                                        result.Add(item);
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }

                // Also seed knownTokens from Start Menu .lnk shortcuts & LocalAppData\Packages
                try
                {
                    string[] smRoots = new string[]
                    {
                        Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
                        Environment.GetFolderPath(Environment.SpecialFolder.StartMenu)
                    };
                    foreach (string sm in smRoots)
                    {
                        if (string.IsNullOrEmpty(sm) || !Directory.Exists(sm)) continue;
                        Stack<Tuple<string, int>> st = new Stack<Tuple<string, int>>();
                        st.Push(Tuple.Create(sm, 0));
                        while (st.Count > 0)
                        {
                            Tuple<string, int> cur = st.Pop();
                            try
                            {
                                foreach (string f in Directory.GetFiles(cur.Item1, "*.lnk"))
                                {
                                    string t = NormalizeToken(Path.GetFileNameWithoutExtension(f));
                                    if (t.Length >= 4) knownTokens.Add(t);
                                }
                            }
                            catch { }
                            if (cur.Item2 < 2)
                            {
                                try
                                {
                                    foreach (string sd in Directory.GetDirectories(cur.Item1))
                                        st.Push(Tuple.Create(sd, cur.Item2 + 1));
                                }
                                catch { }
                            }
                        }
                    }
                    string pkgRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
                    if (Directory.Exists(pkgRoot))
                    {
                        foreach (string pd in Directory.GetDirectories(pkgRoot))
                        {
                            string pn = Path.GetFileName(pd);
                            int us = pn.IndexOf('_');
                            string stem = us > 0 ? pn.Substring(0, us) : pn;
                            int dot = stem.LastIndexOf('.');
                            string shortName = (dot >= 0 && dot + 1 < stem.Length) ? stem.Substring(dot + 1) : stem;
                            string t1 = NormalizeToken(stem);
                            string t2 = NormalizeToken(shortName);
                            if (t1.Length >= 4) knownTokens.Add(t1);
                            if (t2.Length >= 4) knownTokens.Add(t2);
                        }
                    }
                }
                catch { }

                // 2) Scan for Orphan Leftover App Folders (0 .exe files inside, not owned by any installed app or OS!)
                string[] scanRoots = new string[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
                };
                foreach (string sRoot in scanRoots)
                {
                    if (string.IsNullOrEmpty(sRoot) || !Directory.Exists(sRoot)) continue;
                    string rootLabel = sRoot.IndexOf("AppData", StringComparison.OrdinalIgnoreCase) >= 0
                        ? (sRoot.IndexOf("Local", StringComparison.OrdinalIgnoreCase) >= 0 ? "LocalAppData" : "AppData")
                        : "Program Files";
                    try
                    {
                        foreach (string sub in Directory.GetDirectories(sRoot))
                        {
                            string fn = Path.GetFileName(sub);
                            if (IsSafeProtectedFolderName(fn)) continue;
                            string norm = NormalizeToken(fn);
                            if (norm.Length < 4) continue;
                            if (knownDirs.Contains(sub.TrimEnd('\\'))) continue;
                            if (runningDirs.Any(rd => rd != null && rd.StartsWith(sub, StringComparison.OrdinalIgnoreCase))) continue;

                            bool matchesKnown = false;
                            foreach (string kt in knownTokens)
                            {
                                if (kt.Length >= 4 && (kt.Contains(norm) || norm.Contains(kt))) { matchesKnown = true; break; }
                            }
                            if (matchesKnown) continue;

                            // Safety: skip recently modified folders (<24h), folders with .exe binaries, and AppData game-save folders!
                            try { if ((DateTime.Now - Directory.GetLastWriteTime(sub)).TotalHours < 24) continue; } catch { }
                            if (FolderContainsAnyExe(sub)) continue;
                            if (rootLabel.IndexOf("AppData", StringComparison.OrdinalIgnoreCase) >= 0 && FolderLooksLikeGameSaves(sub)) continue;

                            long sz = CalcFolderBytesCapped(sub, 300);
                            if (sz <= 0 && !string.Equals(rootLabel, "Program Files", StringComparison.OrdinalIgnoreCase)) continue;

                            result.Add(new DeepUninstallItem
                            {
                                Key = "ORPHAN|" + sub,
                                DisplayName = fn,
                                Publisher = rootLabel,
                                Version = "",
                                InstallLocation = sub,
                                Kind = DeepUninstallKind.OrphanFolderCache,
                                EstimatedBytes = sz,
                                DetectedPaths = new List<string> { sub }
                            });
                        }
                    }
                    catch { }
                }

                result.Sort((a, b) =>
                {
                    int ra = a.Kind == DeepUninstallKind.BrokenRegistryLeftover ? 0 : (a.Kind == DeepUninstallKind.OrphanFolderCache ? 1 : 2);
                    int rb = b.Kind == DeepUninstallKind.BrokenRegistryLeftover ? 0 : (b.Kind == DeepUninstallKind.OrphanFolderCache ? 1 : 2);
                    if (ra != rb) return ra.CompareTo(rb);
                    return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
                });
                return result;
            });
        }

        private static bool IsPathSafeToDelete(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                string full = Path.GetFullPath(path).TrimEnd('\\');
                string[] parts = full.Split('\\');
                if (parts.Length < 3) return false; // Never delete root or top-level folder like C:\Program Files
                string leaf = parts[parts.Length - 1];
                if (IsSafeProtectedFolderName(leaf)) return false;
                string sysRoot = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');
                if (full.Equals(sysRoot + @"\Windows", StringComparison.OrdinalIgnoreCase)
                    || full.Equals(sysRoot + @"\Program Files", StringComparison.OrdinalIgnoreCase)
                    || full.Equals(sysRoot + @"\Program Files (x86)", StringComparison.OrdinalIgnoreCase)
                    || full.Equals(sysRoot + @"\Users", StringComparison.OrdinalIgnoreCase))
                    return false;
                return true;
            }
            catch { return false; }
        }

        public static List<string> FindLeftoverPathsForApp(DeepUninstallItem item)
        {
            List<string> found = new List<string>();
            if (item == null) return found;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<string> addIfReal = (p) =>
            {
                if (!IsPathSafeToDelete(p)) return;
                string full = Path.GetFullPath(p).TrimEnd('\\');
                if ((Directory.Exists(full) || File.Exists(full)) && seen.Add(full))
                    found.Add(full);
            };

            if (item.Kind == DeepUninstallKind.OrphanFolderCache && !string.IsNullOrEmpty(item.InstallLocation))
            {
                addIfReal(item.InstallLocation);
                return found;
            }

            if (!string.IsNullOrEmpty(item.InstallLocation))
                addIfReal(item.InstallLocation);

            string cleanName = Regex.Replace(item.DisplayName ?? "", @"\s*\(?(\d+[\d\.]*|x64|x86|64-bit|32-bit)\)?$", "", RegexOptions.IgnoreCase).Trim();
            if (cleanName.Length >= 4 && !IsSafeProtectedFolderName(cleanName))
            {
                string[] baseDirs = new string[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
                };
                foreach (string bd in baseDirs)
                {
                    if (string.IsNullOrEmpty(bd)) continue;
                    addIfReal(Path.Combine(bd, cleanName));
                }
            }
            return found;
        }

        public static List<string> FindLeftoverRegistryKeysForApp(DeepUninstallItem item)
        {
            List<string> keys = new List<string>();
            if (item == null || string.IsNullOrEmpty(item.RegistryKeyPath)) return keys;
            if (NativeHelpers.RegKeyExists(item.RegistryKeyPath))
                keys.Add(item.RegistryKeyPath);
            return keys;
        }

        public static long DeleteConfirmedLeftovers(List<string> paths, List<string> regKeys, AppLogger logger)
        {
            long freed = 0;
            if (paths != null)
            {
                foreach (string p in paths)
                {
                    if (!IsPathSafeToDelete(p)) continue;
                    try
                    {
                        if (Directory.Exists(p))
                        {
                            long sz = CalcFolderBytesCapped(p, 5000);
                            Directory.Delete(p, true);
                            freed += sz;
                            if (logger != null) logger.Ok("  Deleted leftover folder: " + p);
                        }
                        else if (File.Exists(p))
                        {
                            long sz = new FileInfo(p).Length;
                            File.Delete(p);
                            freed += sz;
                            if (logger != null) logger.Ok("  Deleted leftover file: " + p);
                        }
                    }
                    catch (Exception ex)
                    {
                        if (logger != null) logger.Warn("  Could not delete leftover (" + p + "): " + ex.Message);
                    }
                }
            }
            if (regKeys != null)
            {
                foreach (string rk in regKeys)
                {
                    if (string.IsNullOrWhiteSpace(rk) || rk.IndexOf(@"\Uninstall\", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    try
                    {
                        NativeHelpers.DeleteRegKeyTreeSafe(rk);
                        if (logger != null) logger.Ok("  Deleted leftover registry key: " + rk);
                    }
                    catch { }
                }
            }
            return freed;
        }
    }
}
