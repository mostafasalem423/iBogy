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

    }
}
