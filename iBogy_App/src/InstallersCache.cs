using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace iBogy
{
    public static class InstallersCache
    {
        public static readonly List<string> SessionCachedFiles = new List<string>();

        private sealed class CachePackageSpec
        {
            public string DisplayName;
            public string WingetId;
            public string Arch;           // "" or "x86"
            public string GroupRegex;     // Matches top-level files belonging to this exact package family/major/arch
            public string FileNameFormat; // Supports {v} (PackageVersion) and {ext} (.exe / .msi)
            public bool DeleteOld;
            public bool IsDevTool;
            public string DynamicKind;    // "", "python", "java"
        }

        private static List<CachePackageSpec> BuildSpecs(string installersDir, bool includeDevTools, IList<string> onlyIds)
        {
            List<CachePackageSpec> list = new List<CachePackageSpec>
            {
                new CachePackageSpec
                {
                    DisplayName = "Google Chrome",
                    WingetId = "Google.Chrome",
                    GroupRegex = @"^(ChromeSetup.*\.(exe|msi)|(?:Google)?ChromeStandalone.*\.(exe|msi))$",
                    FileNameFormat = "ChromeStandaloneSetup64_{v}{ext}",
                    DeleteOld = true
                },
                new CachePackageSpec
                {
                    DisplayName = "7-Zip",
                    WingetId = "7zip.7zip",
                    GroupRegex = @"^7z.*\.(exe|msi)$",
                    FileNameFormat = "7z-{v}-x64{ext}",
                    DeleteOld = true
                },
                new CachePackageSpec
                {
                    DisplayName = "VLC media player",
                    WingetId = "VideoLAN.VLC",
                    GroupRegex = @"^vlc.*\.(exe|msi)$",
                    FileNameFormat = "vlc-{v}-win64{ext}",
                    DeleteOld = true
                },
                new CachePackageSpec
                {
                    DisplayName = "UltraViewer",
                    WingetId = "DucFabulous.UltraViewer",
                    GroupRegex = @"^UltraViewer.*\.(exe|msi)$",
                    FileNameFormat = "UltraViewer_setup_{v}_en{ext}",
                    DeleteOld = true
                },
                new CachePackageSpec
                {
                    DisplayName = "WinRAR",
                    WingetId = "RARLab.WinRAR",
                    GroupRegex = @"^winrar.*\.(exe|msi)$",
                    FileNameFormat = "winrar-x64-{v}{ext}",
                    DeleteOld = true
                },
                new CachePackageSpec
                {
                    DisplayName = "Internet Download Manager (IDM)",
                    WingetId = "Tonec.InternetDownloadManager",
                    GroupRegex = @"^idman.*\.exe$",
                    FileNameFormat = "idman-{v}{ext}",
                    DeleteOld = true
                },
                new CachePackageSpec
                {
                    DisplayName = "NVIDIA PhysX",
                    WingetId = "Nvidia.PhysX",
                    GroupRegex = @"^PhysX(?!.*Legacy).*\.exe$",
                    FileNameFormat = "PhysX_{v}_SystemSoftware{ext}",
                    DeleteOld = true
                },
                new CachePackageSpec
                {
                    DisplayName = "NVIDIA PhysX Legacy",
                    WingetId = "Nvidia.PhysXLegacy",
                    GroupRegex = @"^PhysX.*Legacy.*\.msi$",
                    FileNameFormat = "PhysX-{v}-SystemSoftware-Legacy{ext}",
                    DeleteOld = true
                },
                new CachePackageSpec
                {
                    DisplayName = "MySQL Connector/ODBC (Latest)",
                    WingetId = "Oracle.MySQLConnectorODBC",
                    GroupRegex = @"^mysql-connector-odbc.*\.msi$",
                    FileNameFormat = "mysql-connector-odbc-{v}-winx64{ext}",
                    DeleteOld = true
                },
                new CachePackageSpec
                {
                    DisplayName = "Microsoft Access Database Engine 2016",
                    WingetId = "Microsoft.AccessDatabaseEngine.2016",
                    GroupRegex = @"^AccessDatabaseEngine_2016.*\.exe$",
                    FileNameFormat = "AccessDatabaseEngine_2016_{v}{ext}",
                    DeleteOld = false
                },
                new CachePackageSpec
                {
                    DisplayName = "Microsoft Edge WebView2 Runtime (Offline)",
                    WingetId = "Microsoft.EdgeWebView2Runtime",
                    GroupRegex = @"^(MS_EdgeWebview2|MicrosoftEdgeWeb[Vv]iew2).*\.exe$",
                    FileNameFormat = "MicrosoftEdgeWebView2RuntimeInstallerX64_{v}{ext}",
                    DeleteOld = true
                }
            };

            // .NET Desktop Runtimes 5..10 (x64)
            for (int maj = 5; maj <= 10; maj++)
            {
                list.Add(new CachePackageSpec
                {
                    DisplayName = ".NET Desktop Runtime " + maj + " (x64)",
                    WingetId = "Microsoft.DotNet.DesktopRuntime." + maj,
                    GroupRegex = @"^windowsdesktop-runtime-" + maj + @"\.\d+(?!.*x86).*\.exe$",
                    FileNameFormat = "windowsdesktop-runtime-{v}-win-x64{ext}",
                    DeleteOld = true
                });
            }
            // .NET Desktop Runtimes 5..10 (x86) — complete 32-bit side-by-side bundle alongside x64!
            for (int maj = 5; maj <= 10; maj++)
            {
                list.Add(new CachePackageSpec
                {
                    DisplayName = ".NET Desktop Runtime " + maj + " (x86)",
                    WingetId = "Microsoft.DotNet.DesktopRuntime." + maj,
                    Arch = "x86",
                    GroupRegex = @"^windowsdesktop-runtime-" + maj + @"\.\d+.*x86.*\.exe$",
                    FileNameFormat = "windowsdesktop-runtime-{v}-win-x86{ext}",
                    DeleteOld = true
                });
            }

            // Developer Tools: include when checked, explicitly filtered, OR already present in installersDir so USB stays 100% updated!
            bool hasFilter = (onlyIds != null && onlyIds.Count > 0);
            string[] existingNames = new string[0];
            try
            {
                if (!string.IsNullOrWhiteSpace(installersDir) && Directory.Exists(installersDir))
                    existingNames = new DirectoryInfo(installersDir).GetFiles().Select(f => f.Name).ToArray();
            }
            catch { }

            List<CachePackageSpec> devSpecs = new List<CachePackageSpec>
            {
                new CachePackageSpec
                {
                    DisplayName = ".NET SDK 10",
                    WingetId = "Microsoft.DotNet.SDK.10",
                    GroupRegex = @"^dotnet-sdk-10\..*\.exe$",
                    FileNameFormat = "dotnet-sdk-{v}-win-x64{ext}",
                    DeleteOld = true,
                    IsDevTool = true
                },
                new CachePackageSpec
                {
                    DisplayName = ".NET SDK 11",
                    WingetId = "Microsoft.DotNet.SDK.11",
                    GroupRegex = @"^dotnet-sdk-11\..*\.exe$",
                    FileNameFormat = "dotnet-sdk-{v}-win-x64{ext}",
                    DeleteOld = true,
                    IsDevTool = true
                },
                new CachePackageSpec
                {
                    DisplayName = "Git",
                    WingetId = "Git.Git",
                    GroupRegex = @"^Git-.*\.exe$",
                    FileNameFormat = "Git-{v}-64-bit{ext}",
                    DeleteOld = true,
                    IsDevTool = true
                },
                new CachePackageSpec
                {
                    DisplayName = "GitHub CLI",
                    WingetId = "GitHub.cli",
                    GroupRegex = @"^gh_.*\.(msi|exe)$",
                    FileNameFormat = "gh_{v}_windows_amd64{ext}",
                    DeleteOld = true,
                    IsDevTool = true
                },
                new CachePackageSpec
                {
                    DisplayName = "Python 3 (Latest)",
                    WingetId = "Python.Python.3",
                    GroupRegex = @"^python-3\..*\.exe$",
                    FileNameFormat = "python-{v}-amd64{ext}",
                    DeleteOld = true,
                    IsDevTool = true,
                    DynamicKind = "python"
                },
                new CachePackageSpec
                {
                    DisplayName = "Node.js LTS",
                    WingetId = "OpenJS.NodeJS.LTS",
                    GroupRegex = @"^node-v.*\.(msi|exe)$",
                    FileNameFormat = "node-v{v}-x64{ext}",
                    DeleteOld = true,
                    IsDevTool = true
                },
                new CachePackageSpec
                {
                    DisplayName = "Java JDK (Temurin Latest)",
                    WingetId = "EclipseAdoptium.Temurin.JDK",
                    GroupRegex = @"^(OpenJDK|jdk).*\.(msi|exe)$",
                    FileNameFormat = "OpenJDK-{v}-x64{ext}",
                    DeleteOld = true,
                    IsDevTool = true,
                    DynamicKind = "java"
                }
            };
            foreach (CachePackageSpec ds in devSpecs)
            {
                if (includeDevTools || hasFilter || existingNames.Any(n => Regex.IsMatch(n, ds.GroupRegex, RegexOptions.IgnoreCase)))
                    list.Add(ds);
            }

            if (hasFilter)
            {
                HashSet<string> want = new HashSet<string>(onlyIds, StringComparer.OrdinalIgnoreCase);
                list = list.Where(s => want.Contains(s.WingetId) || (s.DynamicKind == "python" && onlyIds.Any(id => id.StartsWith("Python.Python.3", StringComparison.OrdinalIgnoreCase)))).ToList();
            }

            return list;
        }

        private static bool IsDirectoryWritable(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".ibogy_write_test_" + Guid.NewGuid().ToString("N").Substring(0, 6));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        private static string SanitizeFileVersionToken(string ver)
        {
            if (string.IsNullOrWhiteSpace(ver)) return "latest";
            string cleaned = Regex.Replace(ver.Trim(), @"[^0-9A-Za-z._-]", "");
            return string.IsNullOrEmpty(cleaned) ? "latest" : cleaned;
        }

        private static Version NormalizeVersion(Version v)
        {
            if (v == null) return new Version(0, 0, 0, 0);
            return new Version(
                Math.Max(0, v.Major),
                Math.Max(0, v.Minor),
                Math.Max(0, v.Build),
                Math.Max(0, v.Revision));
        }

        public static Version GetReliableLocalVersion(FileInfo fi, Version remoteHint)
        {
            Version vInfo = new Version(0, 0, 0, 0);
            try
            {
                FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(fi.FullName);
                // Prefer numeric FileMajorPart..FilePrivatePart first (handles comma-separated versions like IDM's "6, 43, 21, 1"!)
                if (fvi.FileMajorPart > 0 || fvi.FileMinorPart > 0)
                {
                    vInfo = new Version(
                        Math.Max(0, fvi.FileMajorPart),
                        Math.Max(0, fvi.FileMinorPart),
                        Math.Max(0, fvi.FileBuildPart),
                        Math.Max(0, fvi.FilePrivatePart));
                }
                else
                {
                    string fv = !string.IsNullOrWhiteSpace(fvi.ProductVersion) ? fvi.ProductVersion : fvi.FileVersion;
                    Version pProd = NativeHelpers.ParseVersionSafe(fvi.ProductVersion);
                    Version pFile = NativeHelpers.ParseVersionSafe(fvi.FileVersion);
                    if (pFile.Major > 0) vInfo = NormalizeVersion(pFile);
                    else if (pProd.Major > 0) vInfo = NormalizeVersion(pProd);
                    else if (!string.IsNullOrWhiteSpace(fv)) vInfo = NormalizeVersion(NativeHelpers.ParseLooseVersion(fv));
                }
            }
            catch { }

            string stem = Path.GetFileNameWithoutExtension(fi.Name) ?? "";
            // Strip misleading arch/product prefixes before extracting version (e.g. "7z-26.06-x64" -> "-26.06-", "7z2606-x64" -> "2606-")
            string cleanedStem = Regex.Replace(stem, @"^7z(?=[^A-Za-z]|$|\d)", "", RegexOptions.IgnoreCase);
            cleanedStem = Regex.Replace(cleanedStem, @"(?:win[-_]?x?(?:64|86)|amd64|x64|x86|64[-_]?bit|32[-_]?bit)", "", RegexOptions.IgnoreCase);

            Match mDot = Regex.Match(cleanedStem, @"(\d+(?:\.\d+)+)");
            bool nameHasDotVer = mDot.Success;
            Version vName = nameHasDotVer
                ? NormalizeVersion(NativeHelpers.ParseVersionSafe(mDot.Groups[1].Value))
                : NormalizeVersion(NativeHelpers.ParseLooseVersion(cleanedStem));

            Version normHint = (remoteHint != null && remoteHint.Major > 0) ? NormalizeVersion(remoteHint) : null;

            if (normHint != null)
            {
                // .NET SDK & Desktop Runtime embed internal MS build numbers in FileVersionInfo (e.g. 10.4.426.53019)
                // while filename carries the true semantic version (e.g. dotnet-sdk-10.0.404-win-x64.exe)
                if (nameHasDotVer && vName.Major == normHint.Major && Regex.IsMatch(fi.Name, @"^(dotnet-sdk|windowsdesktop-runtime)-", RegexOptions.IgnoreCase))
                    return vName;

                // Compact tags like winrar-x64-730, 7z2606, idman643build21
                if (vName.Major > normHint.Major * 5)
                {
                    if (vInfo.Major > 0 && vInfo.Major <= normHint.Major * 3)
                        return vInfo;
                    Match mc = Regex.Match(cleanedStem, @"(?:^|[^0-9])(\d{3,4})(?:[^0-9]|$)");
                    if (mc.Success)
                    {
                        string digits = mc.Groups[1].Value;
                        if (digits.Length == 3)
                        {
                            int maj = int.Parse(digits.Substring(0, 1));
                            int min = int.Parse(digits.Substring(1, 2));
                            if (maj == normHint.Major) return new Version(maj, min, 0, 0);
                        }
                        else if (digits.Length == 4)
                        {
                            int maj = int.Parse(digits.Substring(0, 2));
                            int min = int.Parse(digits.Substring(2, 2));
                            if (maj == normHint.Major) return new Version(maj, min, 0, 0);
                        }
                    }
                    return vInfo;
                }

                if (nameHasDotVer && vName.Major == normHint.Major && vInfo.Major != normHint.Major)
                    return vName;
                if (vInfo.Major == normHint.Major && vName.Major != normHint.Major)
                    return vInfo;
                if (nameHasDotVer && vName.Major == normHint.Major && vInfo.Major == normHint.Major)
                    return (vName >= vInfo) ? vName : vInfo;
            }

            if (nameHasDotVer && vName.Major > 0 && (vInfo.Major == 0 || vName > vInfo))
                return vName;
            return vInfo.Major > 0 ? vInfo : vName;
        }

        private static async Task<string> QueryWingetLatestVersionAsync(string wg, string id)
        {
            string args = string.Format("show --id \"{0}\" -e --source winget --accept-source-agreements --disable-interactivity", id);
            ProcResult r = await NativeHelpers.RunProcessAsync(wg, args, 45, null, null, true);
            if (r.TimedOut || string.IsNullOrWhiteSpace(r.StdOut)) return "";
            Match m = Regex.Match(r.StdOut, @"^\s*Version:\s*(\S+)\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        private static long QueryGitHubVcRedistSize()
        {
            try
            {
                NativeHelpers.EnableModernTls();
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/abbodi1406/vcredist/releases/latest");
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;
                req.UserAgent = "iBOGY-Updater";
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                {
                    string json = sr.ReadToEnd();
                    Match m = Regex.Match(json, @"""name""\s*:\s*""VisualCppRedist_AIO_x86_x64\.exe"".{0,300}?""size""\s*:\s*(\d+)", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                    long sz;
                    if (m.Success && long.TryParse(m.Groups[1].Value, out sz)) return sz;
                }
            }
            catch { }
            return 0;
        }

        private static async Task<FileInfo> TryDownloadIdmOfficialAsync(string stageDir, AppLogger logger)
        {
            try
            {
                NativeHelpers.EnableModernTls();
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://www.internetdownloadmanager.com/download.html");
                req.Timeout = 15000;
                req.UserAgent = "Mozilla/5.0";
                string html = "";
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                    html = sr.ReadToEnd();

                Match m = Regex.Match(html, @"https://mirror2\.internetdownloadmanager\.com/idman[^""'<> ]+\.exe", RegexOptions.IgnoreCase);
                if (!m.Success) return null;
                string url = m.Value;
                string dest = Path.Combine(stageDir, Path.GetFileName(new Uri(url).AbsolutePath));
                if (await OnlinePackageManager.DownloadFileAsync(url, dest, "", logger, "IDM (Official Mirror)"))
                {
                    FileInfo fi = new FileInfo(dest);
                    if (fi.Exists && fi.Length > 2L * 1024L * 1024L) return fi;
                }
            }
            catch { }
            return null;
        }

        public static async Task RefreshInstallersAsync(string installersDir, bool includeDevTools, AppLogger logger, IList<string> onlyIds = null)
        {
            if (string.IsNullOrWhiteSpace(installersDir))
            {
                if (logger != null) logger.Info("Installers cache skipped (no target folder).");
                return;
            }
            if (!IsDirectoryWritable(installersDir))
            {
                if (logger != null) logger.Info("Installers folder is read-only — skipping auto-refresh.");
                return;
            }

            bool isTargetedTest = (onlyIds != null && onlyIds.Count > 0);
            long minFreeBytes = isTargetedTest ? (200L * 1024L * 1024L) : (2L * 1024L * 1024L * 1024L);
            long availBytes;
            if (!OnlinePackageManager.HasFreeDiskSpace(installersDir, minFreeBytes, out availBytes))
            {
                if (logger != null) logger.Info("Installers auto-refresh skipped: less than " + NativeHelpers.FormatSize(minFreeBytes) + " free on drive.");
                return;
            }

            string wg = NativeHelpers.GetWingetPath();
            if (string.IsNullOrEmpty(wg))
            {
                if (logger != null) logger.Info("Installers auto-refresh skipped: winget is not available.");
                return;
            }

            if (!await SystemTasks.WaitInternetAsync(3))
            {
                if (logger != null) logger.Info("Installers auto-refresh skipped: offline.");
                return;
            }

            List<CachePackageSpec> specs = BuildSpecs(installersDir, includeDevTools, onlyIds);
            string dlRoot = Path.Combine(installersDir, ".ibogy_dl");
            int updatedCount = 0, upToDateCount = 0, skippedCount = 0;

            try
            {
                // Resolve dynamic latest IDs for Python & Java JDK once
                foreach (CachePackageSpec sp in specs)
                {
                    if (sp.DynamicKind == "python")
                    {
                        List<string> pyIds = await SystemTasks.DiscoverLatestWingetIdsAsync(wg, "Python.Python.3.", @"Python\.Python\.3\.\d+", new string[] { "Python.Python.3.15", "Python.Python.3.14", "Python.Python.3.13", "Python.Python.3.12" });
                        if (pyIds.Count > 0) sp.WingetId = pyIds[0];
                    }
                    else if (sp.DynamicKind == "java")
                    {
                        List<string> jIds = await SystemTasks.DiscoverLatestWingetIdsAsync(wg, "EclipseAdoptium.Temurin.", @"EclipseAdoptium\.Temurin\.\d+\.JDK", new string[] { "EclipseAdoptium.Temurin.27.JDK", "EclipseAdoptium.Temurin.25.JDK", "EclipseAdoptium.Temurin.21.JDK" });
                        if (jIds.Count > 0) sp.WingetId = jIds[0];
                    }
                }

                // Also keep VisualCppRedist_AIO_x86_x64.exe synced with latest official abbodi1406/vcredist release size
                if (!isTargetedTest)
                {
                    string vcPath = Path.Combine(installersDir, "VisualCppRedist_AIO_x86_x64.exe");
                    long remoteVcSize = QueryGitHubVcRedistSize();
                    bool needVc = !File.Exists(vcPath) || new FileInfo(vcPath).Length < 5L * 1024L * 1024L
                        || (remoteVcSize > 5L * 1024L * 1024L && new FileInfo(vcPath).Length != remoteVcSize);
                    if (!needVc)
                    {
                        upToDateCount++;
                        if (logger != null) logger.Info("Installers: VisualCppRedist_AIO_x86_x64.exe is latest - kept.");
                    }
                    else
                    {
                        if (logger != null) logger.SetStatus("Caching latest Visual C++ AIO into Installers...");
                        string vcUrl = "https://github.com/abbodi1406/vcredist/releases/latest/download/VisualCppRedist_AIO_x86_x64.exe";
                        string vcTmp = vcPath + ".tmp";
                        if (await OnlinePackageManager.DownloadFileAsync(vcUrl, vcTmp, "", logger, "Visual C++ AIO (Installers)"))
                        {
                            try
                            {
                                if (File.Exists(vcTmp) && new FileInfo(vcTmp).Length > 5L * 1024L * 1024L)
                                {
                                    if (File.Exists(vcPath)) File.Delete(vcPath);
                                    File.Move(vcTmp, vcPath);
                                    SessionCachedFiles.Add(vcPath);
                                    updatedCount++;
                                    if (logger != null) logger.Ok("Installers: cached latest VisualCppRedist_AIO_x86_x64.exe.");
                                }
                            }
                            catch { }
                        }
                        try { if (File.Exists(vcTmp)) File.Delete(vcTmp); } catch { }
                    }

                    // Cache official Google Android Platform Tools ZIP when DevTools selected OR already present in Installers\
                    string ptPath = Path.Combine(installersDir, "platform-tools-latest-windows.zip");
                    if (includeDevTools || File.Exists(ptPath))
                    {
                        if (!File.Exists(ptPath) || new FileInfo(ptPath).Length < 3L * 1024L * 1024L)
                        {
                            if (logger != null) logger.SetStatus("Caching Android Platform Tools (ADB) into Installers...");
                            string ptTmp = ptPath + ".tmp";
                            if (await OnlinePackageManager.DownloadFileAsync("https://dl.google.com/android/repository/platform-tools-latest-windows.zip", ptTmp, "", logger, "Android Platform Tools (Installers)"))
                            {
                                try
                                {
                                    if (File.Exists(ptTmp) && new FileInfo(ptTmp).Length > 3L * 1024L * 1024L)
                                    {
                                        if (File.Exists(ptPath)) File.Delete(ptPath);
                                        File.Move(ptTmp, ptPath);
                                        SessionCachedFiles.Add(ptPath);
                                        updatedCount++;
                                        if (logger != null) logger.Ok("Installers: cached platform-tools-latest-windows.zip.");
                                    }
                                }
                                catch { }
                            }
                            try { if (File.Exists(ptTmp)) File.Delete(ptTmp); } catch { }
                        }
                    }
                }

                for (int i = 0; i < specs.Count; i++)
                {
                    CachePackageSpec spec = specs[i];
                    if (logger != null) logger.SetSubProgress((double)i / Math.Max(1, specs.Count));

                    try
                    {
                        string remoteVerStr = await QueryWingetLatestVersionAsync(wg, spec.WingetId);
                        if (string.IsNullOrWhiteSpace(remoteVerStr))
                        {
                            skippedCount++;
                            if (logger != null) logger.Info("Installers: skipped " + spec.DisplayName + " (version unavailable).");
                            continue;
                        }
                        Version remoteVer = NativeHelpers.ParseVersionSafe(remoteVerStr);
                        if (remoteVer.Major <= 0) remoteVer = NativeHelpers.ParseLooseVersion(remoteVerStr);
                        remoteVer = NormalizeVersion(remoteVer);

                        FileInfo[] existingAll = new DirectoryInfo(installersDir).GetFiles();
                        List<FileInfo> groupFiles = existingAll
                            .Where(f => Regex.IsMatch(f.Name, spec.GroupRegex, RegexOptions.IgnoreCase) && !f.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
                            .ToList();

                        Version bestLocal = new Version(0, 0, 0, 0);
                        string bestLocalName = "";
                        foreach (FileInfo gf in groupFiles)
                        {
                            if (gf.Length < 32768) continue;
                            Version lv = GetReliableLocalVersion(gf, remoteVer);
                            if (lv > bestLocal)
                            {
                                bestLocal = lv;
                                bestLocalName = gf.Name;
                            }
                        }

                        if (remoteVer.Major > 0 && bestLocal >= remoteVer)
                        {
                            upToDateCount++;
                            if (logger != null) logger.Info("Installers: " + spec.DisplayName + " is latest (" + remoteVerStr + ") - kept '" + bestLocalName + "'.");
                            continue;
                        }

                        if (logger != null)
                        {
                            logger.SetStatus("Downloading latest " + spec.DisplayName + " (" + remoteVerStr + ") into Installers...");
                            logger.Info("Installers: downloading latest " + spec.DisplayName + " (" + remoteVerStr + ") ...");
                        }

                        string safeFolder = Regex.Replace(spec.WingetId + (string.IsNullOrEmpty(spec.Arch) ? "" : "_" + spec.Arch), @"[^A-Za-z0-9._-]", "_");
                        string stageDir = Path.Combine(dlRoot, safeFolder);
                        try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
                        Directory.CreateDirectory(stageDir);

                        string dlArgs = string.Format("download --id \"{0}\" -e --source winget --download-directory \"{1}\" --accept-package-agreements --accept-source-agreements --disable-interactivity", spec.WingetId, stageDir);
                        if (!string.IsNullOrEmpty(spec.Arch)) dlArgs += " --architecture " + spec.Arch;

                        ProcResult dr = await NativeHelpers.RunProcessAsync(wg, dlArgs, 600, logger, "Caching " + spec.DisplayName + " (" + remoteVerStr + ")", true);
                        FileInfo dlFile = null;
                        if (dr.ExitCode == 0 && Directory.Exists(stageDir))
                        {
                            dlFile = new DirectoryInfo(stageDir).GetFiles()
                                .Where(f => f.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) || f.Extension.Equals(".msi", StringComparison.OrdinalIgnoreCase))
                                .OrderByDescending(f => f.Length)
                                .FirstOrDefault();
                        }

                        if ((dlFile == null || dlFile.Length < 32768) && string.Equals(spec.WingetId, "Tonec.InternetDownloadManager", StringComparison.OrdinalIgnoreCase))
                        {
                            dlFile = await TryDownloadIdmOfficialAsync(stageDir, logger);
                        }

                        if (dlFile == null || dlFile.Length < 32768)
                        {
                            skippedCount++;
                            if (logger != null) logger.Info("Installers: could not cache " + spec.DisplayName + " (exit " + dr.ExitCode + ") — existing files untouched.");
                            try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
                            continue;
                        }

                        // Guard: never replace an old Edge WebView2 with a tiny online stub (< 30 MB)
                        if (string.Equals(spec.WingetId, "Microsoft.EdgeWebView2Runtime", StringComparison.OrdinalIgnoreCase) && dlFile.Length < 30L * 1024L * 1024L)
                        {
                            skippedCount++;
                            if (logger != null) logger.Info("Installers: skipped Edge WebView2 stub (< 30 MB) to keep offline copy intact.");
                            try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
                            continue;
                        }

                        string ext = dlFile.Extension.ToLowerInvariant();
                        string targetName = spec.FileNameFormat
                            .Replace("{v}", SanitizeFileVersionToken(remoteVerStr))
                            .Replace("{ext}", ext);
                        string targetPath = Path.Combine(installersDir, targetName);

                        if (File.Exists(targetPath))
                        {
                            try { File.Delete(targetPath); } catch { }
                        }
                        File.Move(dlFile.FullName, targetPath);

                        try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }

                        if (!File.Exists(targetPath) || new FileInfo(targetPath).Length < 32768)
                        {
                            skippedCount++;
                            continue;
                        }

                        SessionCachedFiles.Add(targetPath);
                        updatedCount++;
                        if (logger != null) logger.Ok("Installers: saved latest '" + targetName + "' (" + NativeHelpers.FormatSize(new FileInfo(targetPath).Length) + ").");

                        // Replace outdated top-level installers in this exact same group ONLY after the new file succeeded
                        if (spec.DeleteOld)
                        {
                            foreach (FileInfo old in new DirectoryInfo(installersDir).GetFiles())
                            {
                                if (string.Equals(old.Name, targetName, StringComparison.OrdinalIgnoreCase)) continue;
                                if (!Regex.IsMatch(old.Name, spec.GroupRegex, RegexOptions.IgnoreCase)) continue;
                                if (!old.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) && !old.Extension.Equals(".msi", StringComparison.OrdinalIgnoreCase)) continue;
                                try
                                {
                                    old.Delete();
                                    if (logger != null) logger.Info("Installers: removed outdated installer '" + old.Name + "'.");
                                }
                                catch (Exception dex)
                                {
                                    if (logger != null) logger.Warn("Installers: could not remove '" + old.Name + "': " + dex.Message);
                                }
                            }
                        }
                    }
                    catch (Exception pex)
                    {
                        skippedCount++;
                        if (logger != null) logger.Warn("Installers: note for " + spec.DisplayName + ": " + pex.Message);
                    }
                }
            }
            finally
            {
                try { if (Directory.Exists(dlRoot)) Directory.Delete(dlRoot, true); } catch { }
                if (logger != null)
                {
                    logger.SetSubProgress(1.0);
                    logger.Ok(string.Format("Installers cache ready: {0} updated | {1} already latest | {2} skipped.", updatedCount, upToDateCount, skippedCount));
                    logger.AddResult("Refresh Installers Folder", "OK", string.Format("{0} updated, {1} latest", updatedCount, upToDateCount));
                }
            }
        }
    }
}
