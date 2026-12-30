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
$sysCore = '(?i)^(Microsoft\.UI\.|Microsoft\.VCLibs|Microsoft\.NET\.|Microsoft\.WindowsAppRuntime|Microsoft\.WinAppRuntime|Microsoft\.Services\.Store|Microsoft\.DirectX|Microsoft\.Advertising|Microsoft\.Win32WebViewHost|Microsoft\.AAD\.|Microsoft\.AccountsControl|Microsoft\.AsyncTextService|Microsoft\.BioEnrollment|Microsoft\.CredDialogHost|Microsoft\.ECApp|Microsoft\.LockApp|Microsoft\.MicrosoftEdgeDevToolsClient|Microsoft\.WinJS|windows\.immersivecontrolpanel|Windows\.PrintDialog|Windows\.CBSPreview|Microsoft\.Windows\.ShellExperienceHost|Microsoft\.Windows\.StartMenuExperienceHost|Microsoft\.Windows\.Search|Microsoft\.Windows\.CloudExperienceHost|Microsoft\.Windows\.ContentDeliveryManager|Microsoft\.Windows\.OOBENetwork|Microsoft\.Windows\.PeopleExperienceHost|Microsoft\.Windows\.PinningConfirmationDialog|Microsoft\.Windows\.AssignedAccessLockApp|Microsoft\.Windows\.CapturePicker|Microsoft\.Windows\.Apprep\.ChxApp|Microsoft\.Windows\.CallingShellApp|Microsoft\.Windows\.ParentalControls|Microsoft\.Windows\.XGpuEjectDialog|Microsoft\.XboxGameCallableUI|MicrosoftWindows\.Client\.|MicrosoftWindows\.UndockedDevKit|NcsiUwpApp|InputApp|F46D4000-FDDE-4D4C-8E4E-|WinRAR\.ShellExtension|MicrosoftCorporationII\.WinAppRuntime|Microsoft\.Winget\.Source|Microsoft\.WidgetsPlatformRuntime|Microsoft\.StartExperiencesApp|Microsoft\.ApplicationCompatibilityEnhancements)'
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

            // Disambiguate identical DisplayNames (e.g., x64 vs x86 packages) with architecture suffix
            Dictionary<string, int> dispCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (InstalledBloatItem it in list)
            {
                int c;
                dispCounts[it.DisplayName] = dispCounts.TryGetValue(it.DisplayName, out c) ? (c + 1) : 1;
            }
            foreach (InstalledBloatItem it in list)
            {
                int c;
                if (dispCounts.TryGetValue(it.DisplayName, out c) && c > 1)
                {
                    Match am = Regex.Match(it.PackageFullName ?? "", @"_(x64|x86|arm64|neutral)_", RegexOptions.IgnoreCase);
                    if (am.Success && !string.Equals(am.Groups[1].Value, "neutral", StringComparison.OrdinalIgnoreCase))
                        it.DisplayName = it.DisplayName + " (" + am.Groups[1].Value.ToLowerInvariant() + ")";
                    else if (!string.IsNullOrEmpty(it.PackageName))
                        it.DisplayName = it.DisplayName + " (" + it.PackageName + ")";
                }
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
            "goldberg socialclub emu saves", "renpy", "pc manager store",
            "ageia technologies", "physx", "msxml", "msxml 4.0", "msxml 6.0",
            "visual studio", "visual studio setup", "spicetify", "winutil", "rufus", "trafficmonitor"
        };

        internal static bool IsSafeProtectedFolderName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length <= 2) return true;
            if (_protectedFolderNames.Contains(name.Trim())) return true;
            if (Regex.IsMatch(name, @"^(Microsoft|Windows|NVIDIA|AMD|Intel|Realtek|GIGABYTE|Python|iBogy|Antigravity|EpicGames|Adobe|OneDrive|Edge|Chrome|AGEIA|MSXML|Visual\s*Studio)", RegexOptions.IgnoreCase))
                return true;
            return false;
        }

        internal static bool SplitCommandExeAndArgs(string cmd, out string exePath, out string args)
        {
            exePath = "";
            args = "";
            if (string.IsNullOrWhiteSpace(cmd)) return false;
            string c = Environment.ExpandEnvironmentVariables(cmd.Trim());
            if (c.StartsWith("\""))
            {
                int end = c.IndexOf('"', 1);
                if (end > 1)
                {
                    exePath = c.Substring(1, end - 1).Trim();
                    args = c.Substring(end + 1).Trim();
                }
            }
            else
            {
                MatchCollection matches = Regex.Matches(c, @"\.(?:exe|bat|cmd|msi)(?=\s|,|$)", RegexOptions.IgnoreCase);
                foreach (Match m in matches)
                {
                    string cand = c.Substring(0, m.Index + m.Length).Trim();
                    string resolved = ResolveCommandPath(cand);
                    if (!string.IsNullOrEmpty(resolved))
                    {
                        exePath = resolved;
                        args = c.Substring(m.Index + m.Length).Trim();
                        return true;
                    }
                }
                int sp = c.IndexOf(' ');
                if (sp > 0)
                {
                    exePath = c.Substring(0, sp).Trim();
                    args = c.Substring(sp + 1).Trim();
                }
                else
                {
                    exePath = c;
                }
            }
            string finalPath = ResolveCommandPath(exePath);
            if (!string.IsNullOrEmpty(finalPath))
            {
                exePath = finalPath;
                return true;
            }
            return File.Exists(exePath);
        }

        private static string ResolveCommandPath(string exe)
        {
            if (string.IsNullOrWhiteSpace(exe)) return "";
            if (File.Exists(exe)) return exe;
            if (exe.IndexOf('\\') < 0 && exe.IndexOf('/') < 0)
            {
                string sys = Path.Combine(Environment.SystemDirectory, exe);
                if (File.Exists(sys)) return sys;
                string sys86 = Environment.GetFolderPath(Environment.SpecialFolder.SystemX86);
                if (!string.IsNullOrEmpty(sys86))
                {
                    string s86 = Path.Combine(sys86, exe);
                    if (File.Exists(s86)) return s86;
                }
            }
            return "";
        }

        internal static bool IsUninstallEntryHealthy(string subKeyName, string installLocation, string uninstallString, string quietUninstallString, out bool isMsi, out string msiCode, out string resolvedExe)
        {
            isMsi = false;
            msiCode = "";
            resolvedExe = "";
            if (!string.IsNullOrEmpty(subKeyName) && Regex.IsMatch(subKeyName, @"^\{[0-9A-Fa-f\-]{36}\}$"))
            {
                isMsi = true;
                msiCode = subKeyName;
            }
            else
            {
                string[] cmds = new string[] { uninstallString ?? "", quietUninstallString ?? "" };
                foreach (string cmd in cmds)
                {
                    Match um = Regex.Match(cmd, @"msiexec(?:\.exe)?\b.*?(\{[0-9A-Fa-f\-]{36}\})", RegexOptions.IgnoreCase);
                    if (um.Success) { isMsi = true; msiCode = um.Groups[1].Value; break; }
                }
            }

            string unusedArgs;
            if (!string.IsNullOrWhiteSpace(uninstallString) && SplitCommandExeAndArgs(uninstallString, out resolvedExe, out unusedArgs))
            {
                // resolvedExe set
            }
            else if (!string.IsNullOrWhiteSpace(quietUninstallString))
            {
                SplitCommandExeAndArgs(quietUninstallString, out resolvedExe, out unusedArgs);
            }

            bool dirExists = !string.IsNullOrEmpty(installLocation) && Directory.Exists(installLocation);
            bool uninstExists = isMsi || (!string.IsNullOrEmpty(resolvedExe) && File.Exists(resolvedExe));
            return dirExists || uninstExists;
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

        internal static bool FolderContainsAnyExe(string dir)
        {
            return FolderContainsActiveBinaries(dir, false);
        }

        internal static bool FolderContainsActiveBinaries(string dir, bool includeLibraries)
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
                        if (includeLibraries && (
                            f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                            f.EndsWith(".sys", StringComparison.OrdinalIgnoreCase) ||
                            f.EndsWith(".ocx", StringComparison.OrdinalIgnoreCase) ||
                            f.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)))
                            return true;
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

        private static readonly HashSet<string> _shortKnownToolTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "eft", "umt", "z3x", "adb", "mtk", "spd", "idm", "obs", "vlc", "git"
        };

        private static void AddDirAndWordTokens(string rawName, HashSet<string> knownTokens)
        {
            if (string.IsNullOrWhiteSpace(rawName)) return;
            string full = NormalizeToken(rawName);
            if (full.Length >= 4 || _shortKnownToolTokens.Contains(full)) knownTokens.Add(full);
            Match wm = Regex.Match(rawName.Trim(), @"^[.\-_]*([A-Za-z0-9]{3,})");
            if (wm.Success)
            {
                string first = wm.Groups[1].Value.ToLowerInvariant();
                if (first.Length >= 4 || _shortKnownToolTokens.Contains(first)) knownTokens.Add(first);
            }
        }

        private static void SeedPortableAndToolTokens(HashSet<string> knownTokens, HashSet<string> knownDirs)
        {
            // 1) Existing portable/tool executables recorded by Windows (only if EXE still exists on disk!)
            Action<string> seedExistingExe = (rawPath) =>
            {
                if (string.IsNullOrWhiteSpace(rawPath)) return;
                string p = Environment.ExpandEnvironmentVariables(rawPath.Trim().Trim('"'));
                int idx = p.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (idx <= 0) return;
                p = p.Substring(0, idx + 4);
                try
                {
                    if (!File.Exists(p)) return;
                    AddDirAndWordTokens(Path.GetFileNameWithoutExtension(p), knownTokens);
                    string dir = Path.GetDirectoryName(p);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        knownDirs.Add(dir.TrimEnd('\\'));
                        AddDirAndWordTokens(Path.GetFileName(dir), knownTokens);
                    }
                }
                catch { }
            };

            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store", false))
                {
                    if (k != null) foreach (string vn in k.GetValueNames()) seedExistingExe(vn);
                }
            }
            catch { }

            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache", false))
                {
                    if (k != null) foreach (string vn in k.GetValueNames()) seedExistingExe(vn);
                }
            }
            catch { }

            RegistryKey[] appPathHives = new RegistryKey[] { Registry.LocalMachine, Registry.CurrentUser };
            foreach (RegistryKey hive in appPathHives)
            {
                try
                {
                    using (RegistryKey k = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths", false))
                    {
                        if (k != null)
                        {
                            foreach (string sub in k.GetSubKeyNames())
                            {
                                try
                                {
                                    using (RegistryKey sk = k.OpenSubKey(sub, false))
                                    {
                                        if (sk != null) seedExistingExe(Convert.ToString(sk.GetValue("") ?? ""));
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                }
                catch { }
                try
                {
                    using (RegistryKey k = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", false))
                    {
                        if (k != null)
                        {
                            foreach (string vn in k.GetValueNames())
                                seedExistingExe(Convert.ToString(k.GetValue(vn) ?? ""));
                        }
                    }
                }
                catch { }
            }

            // 2) Active portable/mobile-servicing directories on fixed drives + user tool folders
            List<string> containers = new List<string>();
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string userProf = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            containers.Add(Path.Combine(localApp, "Programs"));
            containers.Add(Path.Combine(localApp, @"Microsoft\WinGet\Packages"));
            try
            {
                if (!string.IsNullOrEmpty(userProf) && Directory.Exists(userProf))
                {
                    foreach (string d in Directory.GetDirectories(userProf, ".*"))
                        AddDirAndWordTokens(Path.GetFileName(d), knownTokens);
                }
            }
            catch { }

            string[] commonToolContainers = new string[] { "Software", "Programes", "Programs", "Tools", "Mobile", "Apps", "Portable" };
            try
            {
                foreach (DriveInfo drv in DriveInfo.GetDrives())
                {
                    if (drv.DriveType != DriveType.Fixed || !drv.IsReady) continue;
                    string root = drv.RootDirectory.FullName;
                    try
                    {
                        foreach (string top in Directory.GetDirectories(root))
                        {
                            string tn = Path.GetFileName(top);
                            if (IsSafeProtectedFolderName(tn)) continue;
                            if (tn.StartsWith("$") || tn.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)
                                || tn.Equals("Recovery", StringComparison.OrdinalIgnoreCase)
                                || tn.Equals("PerfLogs", StringComparison.OrdinalIgnoreCase)
                                || tn.Equals("Users", StringComparison.OrdinalIgnoreCase)
                                || tn.Equals("ProgramData", StringComparison.OrdinalIgnoreCase)) continue;
                            AddDirAndWordTokens(tn, knownTokens);
                            knownDirs.Add(top.TrimEnd('\\'));
                        }
                    }
                    catch { }
                    foreach (string sub in commonToolContainers)
                        containers.Add(Path.Combine(root, sub));
                }
            }
            catch { }

            foreach (string c in containers)
            {
                if (string.IsNullOrEmpty(c) || !Directory.Exists(c)) continue;
                try
                {
                    foreach (string d in Directory.GetDirectories(c))
                    {
                        AddDirAndWordTokens(Path.GetFileName(d), knownTokens);
                        knownDirs.Add(d.TrimEnd('\\'));
                    }
                }
                catch { }
            }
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
                                        string pub = Convert.ToString(sk.GetValue("Publisher") ?? "").Trim();
                                        string ver = Convert.ToString(sk.GetValue("DisplayVersion") ?? "").Trim();
                                        string instLoc = Environment.ExpandEnvironmentVariables(Convert.ToString(sk.GetValue("InstallLocation") ?? "").Trim().Trim('"'));
                                        string uninst = Convert.ToString(sk.GetValue("UninstallString") ?? "").Trim();
                                        string qUninst = Convert.ToString(sk.GetValue("QuietUninstallString") ?? "").Trim();
                                        string dIcon = Convert.ToString(sk.GetValue("DisplayIcon") ?? "").Trim();

                                        // Seed knownTokens & knownDirs BEFORE skipping SystemComponent/KB/Runtime entries
                                        if (!string.IsNullOrEmpty(dn))
                                        {
                                            AddDirAndWordTokens(dn, knownTokens);
                                            string dnNoKb = Regex.Replace(dn, @"\s*\(?KB\d+\)?.*$", "", RegexOptions.IgnoreCase).Trim();
                                            if (!string.IsNullOrEmpty(dnNoKb)) AddDirAndWordTokens(dnNoKb, knownTokens);
                                        }
                                        if (!string.IsNullOrEmpty(pub)) AddDirAndWordTokens(pub, knownTokens);
                                        if (!string.IsNullOrEmpty(instLoc))
                                        {
                                            knownDirs.Add(instLoc.TrimEnd('\\'));
                                            AddDirAndWordTokens(Path.GetFileName(instLoc.TrimEnd('\\')), knownTokens);
                                        }
                                        if (!string.IsNullOrEmpty(dIcon))
                                        {
                                            string ip = dIcon;
                                            int ci = ip.LastIndexOf(',');
                                            if (ci > 0) ip = ip.Substring(0, ci);
                                            ip = Environment.ExpandEnvironmentVariables(ip.Trim().Trim('"'));
                                            try
                                            {
                                                if (File.Exists(ip))
                                                {
                                                    string idir = Path.GetDirectoryName(ip);
                                                    if (!string.IsNullOrEmpty(idir))
                                                    {
                                                        knownDirs.Add(idir.TrimEnd('\\'));
                                                        AddDirAndWordTokens(Path.GetFileName(idir), knownTokens);
                                                    }
                                                }
                                            }
                                            catch { }
                                        }

                                        if (string.IsNullOrEmpty(dn)) continue;
                                        object scObj = sk.GetValue("SystemComponent");
                                        if (scObj != null && Convert.ToInt32(scObj) == 1) continue;
                                        if (!string.IsNullOrEmpty(Convert.ToString(sk.GetValue("ParentKeyName") ?? ""))) continue;
                                        string relType = Convert.ToString(sk.GetValue("ReleaseType") ?? "");
                                        if (Regex.IsMatch(relType, @"^(Security Update|Update|Hotfix)$", RegexOptions.IgnoreCase)) continue;
                                        if (Regex.IsMatch(dn, @"\bKB\d{6,}\b", RegexOptions.IgnoreCase)) continue;

                                        if (hideRuntimeRx.IsMatch(dn)) continue;
                                        if (string.IsNullOrEmpty(uninst) && string.IsNullOrEmpty(qUninst)) continue;

                                        string dedup = dn + "|" + ver;
                                        if (!seenNames.Add(dedup)) continue;

                                        string msiCode, uninstExe;
                                        bool isMsi;
                                        bool healthy = IsUninstallEntryHealthy(subName, instLoc, uninst, qUninst, out isMsi, out msiCode, out uninstExe);
                                        string iconPath = dIcon;
                                        int comma = iconPath.LastIndexOf(',');
                                        if (comma > 0) iconPath = iconPath.Substring(0, comma).Trim().Trim('"');
                                        if (!File.Exists(iconPath)) iconPath = File.Exists(uninstExe) ? uninstExe : "";

                                        long estBytes = 0;
                                        object estObj = sk.GetValue("EstimatedSize");
                                        if (estObj != null) { try { estBytes = Convert.ToInt64(estObj) * 1024L; } catch { } }

                                        DeepUninstallKind kind = !healthy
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

                // Also seed live portable apps & mobile servicing tool folders on disk
                SeedPortableAndToolTokens(knownTokens, knownDirs);

                // 2) Scan for Orphan Leftover App Folders (0 active binaries inside, not owned by any installed/portable app or OS!)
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
                    bool isAppData = sRoot.IndexOf("AppData", StringComparison.OrdinalIgnoreCase) >= 0;
                    string rootLabel = isAppData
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
                                bool shortOk = kt.Length >= 3 && _shortKnownToolTokens.Contains(kt);
                                if ((kt.Length >= 4 || shortOk) && (kt.Contains(norm) || norm.Contains(kt))) { matchesKnown = true; break; }
                            }
                            if (matchesKnown) continue;

                            // Safety: skip recently modified folders (<24h), active binary folders (incl. DLL/SYS in Program Files), and AppData game-save folders!
                            try { if ((DateTime.Now - Directory.GetLastWriteTime(sub)).TotalHours < 24) continue; } catch { }
                            if (FolderContainsActiveBinaries(sub, !isAppData)) continue;
                            if (isAppData && FolderLooksLikeGameSaves(sub)) continue;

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

        internal static bool IsPathSafeToDelete(string path)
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
                if (Directory.Exists(full))
                {
                    // Protect sibling installed editions and apps whose uninstaller was cancelled
                    if (FolderContainsAnyExe(full)) return;
                    if (seen.Add(full)) found.Add(full);
                }
                else if (File.Exists(full) && seen.Add(full))
                {
                    found.Add(full);
                }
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
                            DirectoryInfo di = new DirectoryInfo(p);
                            if ((di.Attributes & FileAttributes.ReparsePoint) != 0)
                            {
                                // Unlink NTFS junction/symlink safely without traversing target directory
                                Directory.Delete(p, false);
                                if (logger != null) logger.Ok("  Unlinked leftover junction: " + p);
                            }
                            else
                            {
                                long sz = CalcFolderBytesCapped(p, 5000);
                                Directory.Delete(p, true);
                                freed += sz;
                                if (logger != null) logger.Ok("  Deleted leftover folder: " + p);
                            }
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
