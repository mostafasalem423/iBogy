using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace iBogy
{
    public class OnlineManifestPackage
    {
        public string Name = "";
        public string FileName = "";
        public string Type = "Exe";          // Exe | Msi | Appx | DirectX
        public string Args = "";
        public string Url = "";              // GitHub Releases / Direct HTTPS / Google Drive link
        public string FallbackUrl = "";
        public string WingetId = "";
        public string Sha256 = "";
        public string DetectNameRegex = "";
        public string MinVersion = "";
        public bool IsWinRar = false;
    }

    public class DriveFolderEntry
    {
        public string FileId = "";
        public string FileName = "";
        public string DownloadUrl = "";
    }

    public class LocalInstallItem
    {
        public string Name = "";
        public string File = "";
        public string Type = "Exe";          // Exe | Msi | Appx | Hevc | DirectX
        public string Args = "";
        public bool IsWinRar = false;
        public Func<bool> Detect = null;
    }

    public static class OnlinePackageManager
    {
        private static List<KeyValuePair<string, string>> _appCache = null;
        private static string[] _dotnetSdkCache = null;
        private static string[] _dotnetRtCache = null;
        private static string[] _dotnetRtX86Cache = null;
        private static Dictionary<string, List<DriveFolderEntry>> _driveFolderCache = new Dictionary<string, List<DriveFolderEntry>>(StringComparer.OrdinalIgnoreCase);

        public static void ClearCaches()
        {
            _appCache = null;
            _dotnetSdkCache = null;
            _dotnetRtCache = null;
            _dotnetRtX86Cache = null;
        }

        public static string ExtractGoogleDriveFolderId(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            Match m = Regex.Match(url, @"/folders/([a-zA-Z0-9_-]{10,})");
            if (m.Success) return m.Groups[1].Value;
            if (Regex.IsMatch(url.Trim(), @"^[a-zA-Z0-9_-]{15,}$")) return url.Trim();
            return null;
        }

        public static async Task<List<DriveFolderEntry>> ListPublicDriveFolderAsync(string folderUrlOrId, AppLogger logger)
        {
            List<DriveFolderEntry> result = new List<DriveFolderEntry>();
            string fid = ExtractGoogleDriveFolderId(folderUrlOrId);
            if (string.IsNullOrEmpty(fid)) return result;

            List<DriveFolderEntry> cached;
            if (_driveFolderCache.TryGetValue(fid, out cached)) return cached;

            string lastErr = null;
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                bool needRetry = false;
                try
                {
                    NativeHelpers.EnableModernTls();
                    string url = "https://drive.google.com/embeddedfolderview?id=" + fid + "#list";
                    using (HttpClient http = new HttpClient())
                    {
                        http.Timeout = TimeSpan.FromSeconds(attempt == 1 ? 25 : 35);
                        http.DefaultRequestHeaders.UserAgent.ParseAdd("iBogy/" + AppConfig.Version);
                        string html = await http.GetStringAsync(url);
                        MatchCollection ms = Regex.Matches(html,
                            @"href=""https://drive\.google\.com/file/d/([a-zA-Z0-9_-]+)/view[^""]*""[^>]*>.*?<div class=""flip-entry-title"">([^<]+)</div>",
                            RegexOptions.Singleline | RegexOptions.IgnoreCase);
                        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (Match m in ms)
                        {
                            string id = m.Groups[1].Value.Trim();
                            string name = WebUtility.HtmlDecode(m.Groups[2].Value.Trim());
                            if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(name) && seen.Add(id))
                            {
                                result.Add(new DriveFolderEntry
                                {
                                    FileId = id,
                                    FileName = name,
                                    DownloadUrl = "https://drive.google.com/file/d/" + id + "/view?usp=sharing"
                                });
                            }
                        }
                    }
                    // Only cache non-empty results so transient empty/rate-limit HTML responses can be retried cleanly
                    if (result.Count > 0)
                    {
                        _driveFolderCache[fid] = result;
                        if (logger != null)
                            logger.Info(string.Format("Cloud Drive folder indexed: {0} file(s) available.", result.Count));
                    }
                    lastErr = null;
                    break;
                }
                catch (Exception ex)
                {
                    lastErr = ex.Message;
                    if (attempt < 2) needRetry = true;
                }
                if (needRetry) await Task.Delay(1500);
            }
            if (!string.IsNullOrEmpty(lastErr) && logger != null)
                logger.Warn("Cloud Drive folder scan note: " + lastErr);
            return result;
        }

        public static DriveFolderEntry FindBestDriveFile(List<DriveFolderEntry> files, string regexPattern)
        {
            if (files == null || files.Count == 0 || string.IsNullOrWhiteSpace(regexPattern)) return null;
            List<DriveFolderEntry> hits = new List<DriveFolderEntry>();
            foreach (DriveFolderEntry f in files)
            {
                if (Regex.IsMatch(f.FileName, regexPattern, RegexOptions.IgnoreCase))
                    hits.Add(f);
            }
            if (hits.Count == 0) return null;
            hits.Sort((a, b) => NativeHelpers.ParseLooseVersion(b.FileName).CompareTo(NativeHelpers.ParseLooseVersion(a.FileName)));
            return hits[0];
        }

        private static readonly object _appCacheLock = new object();

        public static void ResetInstalledAppsCache()
        {
            lock (_appCacheLock) { _appCache = null; }
        }

        public static List<KeyValuePair<string, string>> GetInstalledApps()
        {
            lock (_appCacheLock)
            {
                if (_appCache != null) return new List<KeyValuePair<string, string>>(_appCache);
                List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
                Tuple<RegistryHive, RegistryView>[] scopes = Environment.Is64BitOperatingSystem
                    ? new Tuple<RegistryHive, RegistryView>[]
                    {
                        Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry64),
                        Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry32),
                        Tuple.Create(RegistryHive.CurrentUser, RegistryView.Default)
                    }
                    : new Tuple<RegistryHive, RegistryView>[]
                    {
                        Tuple.Create(RegistryHive.LocalMachine, RegistryView.Default),
                        Tuple.Create(RegistryHive.CurrentUser, RegistryView.Default)
                    };

                foreach (var sc in scopes)
                {
                    try
                    {
                        using (RegistryKey root = RegistryKey.OpenBaseKey(sc.Item1, sc.Item2))
                        using (RegistryKey parent = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", false))
                        {
                            if (parent == null) continue;
                            foreach (string childName in parent.GetSubKeyNames())
                            {
                                try
                                {
                                    using (RegistryKey ck = parent.OpenSubKey(childName, false))
                                    {
                                        if (ck == null) continue;
                                        string dn = Convert.ToString(ck.GetValue("DisplayName") ?? "");
                                        if (!string.IsNullOrWhiteSpace(dn))
                                        {
                                            string dv = Convert.ToString(ck.GetValue("DisplayVersion") ?? "");
                                            list.Add(new KeyValuePair<string, string>(dn, dv));
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }
                _appCache = list;
                return new List<KeyValuePair<string, string>>(list);
            }
        }

        public static bool TestInstalledName(string regex, string minVersion)
        {
            if (string.IsNullOrWhiteSpace(regex)) return false;
            Version min = !string.IsNullOrWhiteSpace(minVersion) ? NativeHelpers.ParseVersionSafe(minVersion) : null;
            foreach (KeyValuePair<string, string> kv in GetInstalledApps())
            {
                if (Regex.IsMatch(kv.Key, regex, RegexOptions.IgnoreCase))
                {
                    if (min == null || min.Major == 0) return true;
                    Version v = NativeHelpers.ParseVersionSafe(kv.Value);
                    if (v == null) v = NativeHelpers.ParseVersionSafe(kv.Key);
                    if (v == null || v >= min) return true;
                }
            }
            return false;
        }

        private static string[] GetDotnetLines(string sw)
        {
            return GetDotnetLinesAt(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"dotnet\dotnet.exe"), sw);
        }

        private static string[] GetDotnetLinesX86(string sw)
        {
            string p86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (string.IsNullOrEmpty(p86)) return new string[0];
            return GetDotnetLinesAt(Path.Combine(p86, @"dotnet\dotnet.exe"), sw);
        }

        private static string[] GetDotnetLinesAt(string exe, string sw)
        {
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return new string[0];
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, sw);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                StringBuilder sb = new StringBuilder();
                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.OutputDataReceived += (s, e) => { if (e.Data != null) sb.AppendLine(e.Data); };
                    p.Start();
                    p.BeginOutputReadLine();
                    if (!p.WaitForExit(5000))
                    {
                        try { p.Kill(); } catch { }
                    }
                    else
                    {
                        try { p.WaitForExit(1500); } catch { }
                    }
                    try { p.CancelOutputRead(); } catch { }
                    return sb.ToString().Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                }
            }
            catch { return new string[0]; }
        }

        public static bool TestDotnetSdk(string verStr)
        {
            Version want = NativeHelpers.ParseVersionSafe(verStr);
            if (want == null) return false;
            if (_dotnetSdkCache == null) _dotnetSdkCache = GetDotnetLines("--list-sdks");
            foreach (string line in _dotnetSdkCache)
            {
                Version v = NativeHelpers.ParseVersionSafe(line);
                if (v != null && v.Major == want.Major && v >= want) return true;
            }
            return false;
        }

        public static bool TestDotnetRuntime(string runtimeName, string verStr)
        {
            Version want = NativeHelpers.ParseVersionSafe(verStr);
            if (want == null) return false;
            if (_dotnetRtCache == null) _dotnetRtCache = GetDotnetLines("--list-runtimes");
            foreach (string line in _dotnetRtCache)
            {
                if (line.StartsWith(runtimeName + " ", StringComparison.OrdinalIgnoreCase))
                {
                    Version v = NativeHelpers.ParseVersionSafe(line);
                    if (v != null && v.Major == want.Major && v.Minor == want.Minor && v >= want) return true;
                }
            }
            return false;
        }

        public static bool TestDotnetRuntimeX86(string runtimeName, string verStr)
        {
            Version want = NativeHelpers.ParseVersionSafe(verStr);
            if (want == null) return false;
            if (!Environment.Is64BitOperatingSystem) return TestDotnetRuntime(runtimeName, verStr);
            if (_dotnetRtX86Cache == null) _dotnetRtX86Cache = GetDotnetLinesX86("--list-runtimes");
            foreach (string line in _dotnetRtX86Cache)
            {
                if (line.StartsWith(runtimeName + " ", StringComparison.OrdinalIgnoreCase))
                {
                    Version v = NativeHelpers.ParseVersionSafe(line);
                    if (v != null && v.Major == want.Major && v.Minor == want.Minor && v >= want) return true;
                }
            }
            return TestInstalledName(@"^Microsoft Windows Desktop Runtime - " + want.Major + @"\..*\(x86\)", verStr);
        }

        public static bool TestIdmInstalled()
        {
            if (TestInstalledName(@"^Internet Download Manager", "")) return true;
            string p86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (!string.IsNullOrEmpty(p86) && File.Exists(Path.Combine(p86, @"Internet Download Manager\IDMan.exe"))) return true;
            return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Internet Download Manager\IDMan.exe"));
        }

        public static bool TestVstoInstalled()
        {
            return TestInstalledName(@"Visual Studio 2010 Tools for Office Runtime", "")
                || NativeHelpers.RegKeyExists(@"HKLM:\SOFTWARE\Microsoft\VSTO Runtime Setup\v4R")
                || NativeHelpers.RegKeyExists(@"HKLM:\SOFTWARE\WOW6432Node\Microsoft\VSTO Runtime Setup\v4R");
        }

        public static bool TestVc2015PlusInstalled(bool is64)
        {
            string archRx = is64 ? @"(?:x64|64-bit)" : @"(?:x86|32-bit)";
            if (TestInstalledName(@"Visual C\+\+ (?:2015-\d{4}|2022|2026|v14)\b.*" + archRx, "")) return true;
            try
            {
                string key = is64
                    ? @"HKLM:\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64"
                    : (Environment.Is64BitOperatingSystem
                        ? @"HKLM:\SOFTWARE\WOW6432Node\Microsoft\VisualStudio\14.0\VC\Runtimes\x86"
                        : @"HKLM:\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x86");
                object inst = NativeHelpers.GetRegValue(key, "Installed");
                if (inst != null && Convert.ToInt32(inst) == 1) return true;
            }
            catch { }
            return false;
        }

        public static bool TestMsxml6Installed()
        {
            if (TestInstalledName(@"^MSXML 6\.0", "")) return true;
            try
            {
                string sys = Environment.SystemDirectory;
                bool ok = File.Exists(Path.Combine(sys, "msxml6.dll"));
                if (ok && Environment.Is64BitOperatingSystem)
                {
                    string wow = Environment.GetFolderPath(Environment.SpecialFolder.SystemX86);
                    if (!string.IsNullOrEmpty(wow)) ok = File.Exists(Path.Combine(wow, "msxml6.dll"));
                }
                return ok;
            }
            catch { return false; }
        }

        public static bool TestMsxml4Installed()
        {
            if (TestInstalledName(@"^MSXML 4\.0", "")) return true;
            try
            {
                string sys = Environment.Is64BitOperatingSystem
                    ? Environment.GetFolderPath(Environment.SpecialFolder.SystemX86)
                    : Environment.SystemDirectory;
                return !string.IsNullOrEmpty(sys) && File.Exists(Path.Combine(sys, "msxml4.dll"));
            }
            catch { return false; }
        }

        public static bool TestMySqlOdbc51Installed()
        {
            return TestInstalledName(@"^MySQL Connector/ODBC 5\.1", "")
                || NativeHelpers.RegKeyExists(@"HKLM:\SOFTWARE\WOW6432Node\ODBC\ODBCINST.INI\MySQL ODBC 5.1 Driver")
                || NativeHelpers.RegKeyExists(@"HKLM:\SOFTWARE\ODBC\ODBCINST.INI\MySQL ODBC 5.1 Driver");
        }

        public static bool TestMySqlOdbcModernInstalled()
        {
            return TestInstalledName(@"^MySQL Connector/ODBC (8|9|\d{2})\.", "");
        }

        public static bool TestGitInstalled()
        {
            if (TestInstalledName(@"^Git\b", "")) return true;
            return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Git\cmd\git.exe"))
                || File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Git\cmd\git.exe"));
        }

        public static bool TestGitHubCliInstalled()
        {
            if (TestInstalledName(@"^GitHub CLI\b", "")) return true;
            return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"GitHub CLI\gh.exe"))
                || File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Links\gh.exe"));
        }

        public static bool TestDirectXInstalled()
        {
            try
            {
                string sys32 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32");
                bool ok32 = File.Exists(Path.Combine(sys32, "d3dx9_43.dll")) && File.Exists(Path.Combine(sys32, "xinput1_3.dll"));
                if (!ok32) return false;
                if (Environment.Is64BitOperatingSystem)
                {
                    string wow = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SysWOW64");
                    return File.Exists(Path.Combine(wow, "d3dx9_43.dll")) && File.Exists(Path.Combine(wow, "xinput1_3.dll"));
                }
                return true;
            }
            catch { return false; }
        }

        public static bool TestMsiInstalled(string msiPath)
        {
            object wi = null, db = null, view = null, rec = null;
            try
            {
                Type t = Type.GetTypeFromProgID("WindowsInstaller.Installer");
                if (t == null) return false;
                wi = Activator.CreateInstance(t);
                db = t.InvokeMember("OpenDatabase", System.Reflection.BindingFlags.InvokeMethod, null, wi, new object[] { msiPath, 0 });
                view = db.GetType().InvokeMember("OpenView", System.Reflection.BindingFlags.InvokeMethod, null, db, new object[] { "SELECT Value FROM Property WHERE Property='ProductCode'" });
                view.GetType().InvokeMember("Execute", System.Reflection.BindingFlags.InvokeMethod, null, view, null);
                rec = view.GetType().InvokeMember("Fetch", System.Reflection.BindingFlags.InvokeMethod, null, view, null);
                if (rec == null) return false;
                string code = Convert.ToString(rec.GetType().InvokeMember("StringData", System.Reflection.BindingFlags.GetProperty, null, rec, new object[] { 1 }));
                int state = Convert.ToInt32(t.InvokeMember("ProductState", System.Reflection.BindingFlags.GetProperty, null, wi, new object[] { code }));
                return state == 5;
            }
            catch { return false; }
            finally
            {
                // Always release COM handles in reverse order so the .msi file is NEVER locked before msiexec runs!
                try { if (rec != null && Marshal.IsComObject(rec)) Marshal.FinalReleaseComObject(rec); } catch { }
                try { if (view != null && Marshal.IsComObject(view)) Marshal.FinalReleaseComObject(view); } catch { }
                try { if (db != null && Marshal.IsComObject(db)) Marshal.FinalReleaseComObject(db); } catch { }
                try { if (wi != null && Marshal.IsComObject(wi)) Marshal.FinalReleaseComObject(wi); } catch { }
            }
        }

        public static bool HasFreeDiskSpace(string path, long requiredBytes, out long availableBytes)
        {
            availableBytes = -1;
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(root))
                {
                    DriveInfo di = new DriveInfo(root);
                    if (di.IsReady)
                    {
                        availableBytes = di.AvailableFreeSpace;
                        return availableBytes >= requiredBytes;
                    }
                }
            }
            catch { }
            return true;
        }

        // =========================================================================
        // SMART ONLINE DOWNLOADER (GitHub Releases + Direct HTTPS + Google Drive)
        // =========================================================================
        public static string ExtractGoogleDriveFileId(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            if (url.IndexOf("drive.google.com", StringComparison.OrdinalIgnoreCase) < 0
                && url.IndexOf("drive.usercontent.google.com", StringComparison.OrdinalIgnoreCase) < 0)
                return null;

            Match m1 = Regex.Match(url, @"/file/d/([a-zA-Z0-9_-]{10,})");
            if (m1.Success) return m1.Groups[1].Value;
            Match m2 = Regex.Match(url, @"[?&]id=([a-zA-Z0-9_-]{10,})");
            if (m2.Success) return m2.Groups[1].Value;
            return null;
        }

        public static async Task<bool> DownloadFileAsync(string url, string destPath, string expectedSha256, AppLogger logger, string label)
        {
            NativeHelpers.EnableModernTls();

            // Pre-flight minimum free disk space check (50 MB baseline before starting download)
            long availBytes;
            if (!HasFreeDiskSpace(destPath, 50L * 1024L * 1024L, out availBytes))
            {
                if (logger != null) logger.Warn(string.Format("{0}: low disk space ({1} free) - skipping download.", label, NativeHelpers.FormatSize(Math.Max(0, availBytes))));
                return false;
            }

            string partPath = destPath + ".part";
            const int maxAttempts = 2;
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                bool fatalNoRetry = false;
                try
                {
                    string parentDir = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrEmpty(parentDir)) Directory.CreateDirectory(parentDir);
                    if (File.Exists(partPath)) { try { File.Delete(partPath); } catch { } }

                    string gdriveId = ExtractGoogleDriveFileId(url);
                    string targetUrl = url;
                    if (!string.IsNullOrEmpty(gdriveId))
                    {
                        targetUrl = "https://drive.usercontent.google.com/download?id=" + gdriveId + "&export=download&confirm=t";
                    }

                    CookieContainer cookies = new CookieContainer();
                    using (HttpClientHandler handler = new HttpClientHandler { AllowAutoRedirect = true, CookieContainer = cookies })
                    using (HttpClient http = new HttpClient(handler))
                    {
                        http.Timeout = TimeSpan.FromMinutes(30);
                        http.DefaultRequestHeaders.UserAgent.ParseAdd("iBogy/" + AppConfig.Version);

                        HttpResponseMessage resp = await http.GetAsync(targetUrl, HttpCompletionOption.ResponseHeadersRead);
                        if (!resp.IsSuccessStatusCode)
                        {
                            int statusCode = (int)resp.StatusCode;
                            if (logger != null) logger.Warn(string.Format("Download HTTP {0} for {1}", statusCode, label));
                            resp.Dispose();
                            if (statusCode == 404 || statusCode == 403 || statusCode == 410) fatalNoRetry = true;
                            if (fatalNoRetry || attempt >= maxAttempts) return false;
                            await Task.Delay(3000);
                            continue;
                        }

                        // Handle Google Drive HTML interstitial (large file confirm form OR quota exceeded)
                        string mediaType = (resp.Content.Headers.ContentType != null && resp.Content.Headers.ContentType.MediaType != null)
                            ? resp.Content.Headers.ContentType.MediaType : "";
                        if (!string.IsNullOrEmpty(gdriveId) && mediaType.IndexOf("text/html", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            string html = await resp.Content.ReadAsStringAsync();
                            resp.Dispose();

                            if (html.IndexOf("Too many users have viewed or downloaded", StringComparison.OrdinalIgnoreCase) >= 0
                                || html.IndexOf("Quota exceeded", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                if (logger != null) logger.Warn(label + ": Google Drive daily download quota exceeded.");
                                return false;
                            }

                            Match mUuid = Regex.Match(html, @"name=""uuid""\s+value=""([^""]+)""");
                            Match mConfirm = Regex.Match(html, @"name=""confirm""\s+value=""([^""]+)""");
                            string confirmVal = mConfirm.Success ? mConfirm.Groups[1].Value : "t";
                            string retryUrl = "https://drive.usercontent.google.com/download?id=" + gdriveId + "&export=download&confirm=" + Uri.EscapeDataString(confirmVal);
                            if (mUuid.Success) retryUrl += "&uuid=" + Uri.EscapeDataString(mUuid.Groups[1].Value);

                            resp = await http.GetAsync(retryUrl, HttpCompletionOption.ResponseHeadersRead);
                            if (!resp.IsSuccessStatusCode)
                            {
                                if (logger != null) logger.Warn(string.Format("Google Drive retry HTTP {0} for {1}", (int)resp.StatusCode, label));
                                resp.Dispose();
                                if (attempt >= maxAttempts) return false;
                                await Task.Delay(3000);
                                continue;
                            }
                            string mt2 = (resp.Content.Headers.ContentType != null && resp.Content.Headers.ContentType.MediaType != null)
                                ? resp.Content.Headers.ContentType.MediaType : "";
                            if (mt2.IndexOf("text/html", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                if (logger != null) logger.Warn(label + ": Google Drive returned HTML page instead of binary file.");
                                resp.Dispose();
                                return false;
                            }
                        }

                        using (resp)
                        {
                            long totalBytes = resp.Content.Headers.ContentLength.HasValue ? resp.Content.Headers.ContentLength.Value : -1;
                            if (totalBytes > 0)
                            {
                                long needBytes = totalBytes + (25L * 1024L * 1024L);
                                if (!HasFreeDiskSpace(destPath, needBytes, out availBytes))
                                {
                                    if (logger != null) logger.Warn(string.Format("{0}: needs {1} free disk space (only {2} available) - skipping.", label, NativeHelpers.FormatSize(needBytes), NativeHelpers.FormatSize(Math.Max(0, availBytes))));
                                    return false;
                                }
                            }

                            long readTotal = 0;
                            byte[] buffer = new byte[65536];
                            Stopwatch sw = Stopwatch.StartNew();
                            long lastUiMs = 0;

                            using (Stream netStream = await resp.Content.ReadAsStreamAsync())
                            using (FileStream fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true))
                            {
                                if (logger != null) logger.SetDownloadProgress(0, "Downloading " + label + " ...");
                                int n;
                                while ((n = await netStream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                                {
                                    await fs.WriteAsync(buffer, 0, n);
                                    readTotal += n;
                                    if (sw.ElapsedMilliseconds - lastUiMs >= 200)
                                    {
                                        lastUiMs = sw.ElapsedMilliseconds;
                                        double mbps = (readTotal / 1048576.0) / Math.Max(0.1, sw.Elapsed.TotalSeconds);
                                        if (totalBytes > 0)
                                        {
                                            int pct = (int)((readTotal * 100L) / totalBytes);
                                            string dlTxt = string.Format(CultureInfo.InvariantCulture, "Downloading {0}: {1} / {2} ({3}%) [{4:0.0} MB/s]",
                                                label, NativeHelpers.FormatSize(readTotal), NativeHelpers.FormatSize(totalBytes), pct, mbps);
                                            if (logger != null)
                                            {
                                                logger.SetStatus(dlTxt);
                                                logger.SetDownloadProgress(pct, dlTxt);
                                            }
                                        }
                                        else
                                        {
                                            string dlTxt = string.Format(CultureInfo.InvariantCulture, "Downloading {0}: {1} [{2:0.0} MB/s]",
                                                label, NativeHelpers.FormatSize(readTotal), mbps);
                                            if (logger != null)
                                            {
                                                logger.SetStatus(dlTxt);
                                                logger.SetDownloadProgress(-1, dlTxt);
                                            }
                                        }
                                    }
                                }
                            }

                            if (totalBytes > 0 && readTotal < totalBytes)
                            {
                                if (logger != null) logger.Warn(string.Format("{0}: incomplete download ({1} of {2}) — discarding partial file.", label, NativeHelpers.FormatSize(readTotal), NativeHelpers.FormatSize(totalBytes)));
                                try { File.Delete(partPath); } catch { }
                                if (attempt < maxAttempts)
                                {
                                    if (logger != null) logger.Info(label + ": retrying download (attempt 2/2)...");
                                    await Task.Delay(3000);
                                    continue;
                                }
                                return false;
                            }

                            if (readTotal == 0)
                            {
                                if (logger != null) logger.Warn(label + ": downloaded 0 bytes — discarding.");
                                try { File.Delete(partPath); } catch { }
                                if (attempt < maxAttempts) { await Task.Delay(3000); continue; }
                                return false;
                            }

                            if (logger != null) logger.SetDownloadProgress(100, string.Format("Downloaded {0} ({1})", label, NativeHelpers.FormatSize(readTotal)));
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(expectedSha256))
                    {
                        string actual = ComputeSha256(partPath);
                        if (!string.Equals(actual, expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                        {
                            if (logger != null) logger.Error(string.Format("{0}: SHA-256 checksum mismatch! Expected {1}, got {2}.", label, expectedSha256, actual));
                            try { File.Delete(partPath); } catch { }
                            return false;
                        }
                        if (logger != null) logger.Info(label + ": SHA-256 verified.");
                    }

                    if (File.Exists(destPath)) File.Delete(destPath);
                    File.Move(partPath, destPath);
                    return true;
                }
                catch (Exception ex)
                {
                    try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
                    if (attempt < maxAttempts && !fatalNoRetry)
                    {
                        if (logger != null) logger.Warn("Download interrupted (" + label + "): " + ex.Message + " — retrying in 3s...");
                    }
                    else
                    {
                        if (logger != null)
                        {
                            logger.SetDownloadProgress(0, "Download interrupted: " + label);
                            logger.Warn("Download error (" + label + "): " + ex.Message);
                        }
                        return false;
                    }
                }
                if (attempt < maxAttempts) await Task.Delay(3000);
            }
            return false;
        }

        public static string ComputeSha256(string filePath)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(filePath))
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(64);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public static async Task<List<OnlineManifestPackage>> LoadOnlineManifestAsync(string manifestUrl, string appDir, AppLogger logger)
        {
            List<OnlineManifestPackage> list = new List<OnlineManifestPackage>();
            string json = null;

            if (!string.IsNullOrWhiteSpace(manifestUrl))
            {
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    string gdriveId = ExtractGoogleDriveFileId(manifestUrl);
                    string url = !string.IsNullOrEmpty(gdriveId)
                        ? ("https://drive.usercontent.google.com/download?id=" + gdriveId + "&export=download&confirm=t")
                        : manifestUrl;

                    logger.SetStatus("Fetching online package manifest ...");
                    using (HttpClient http = new HttpClient())
                    {
                        http.Timeout = TimeSpan.FromSeconds(25);
                        http.DefaultRequestHeaders.UserAgent.ParseAdd("iBogy/" + AppConfig.Version);
                        json = await http.GetStringAsync(url);
                    }
                    logger.Info("Loaded online package manifest successfully.");
                }
                catch (Exception ex)
                {
                    logger.Warn("Could not fetch remote manifest.json: " + ex.Message);
                }
            }

            // Also check local manifest.json next to iBogy.exe if remote wasn't loaded
            if (string.IsNullOrWhiteSpace(json))
            {
                string localManifest = Path.Combine(appDir, "manifest.json");
                if (File.Exists(localManifest))
                {
                    try
                    {
                        json = File.ReadAllText(localManifest, Encoding.UTF8);
                        logger.Info("Loaded local manifest.json next to iBogy.exe.");
                    }
                    catch { }
                }
            }

            if (string.IsNullOrWhiteSpace(json)) return list;

            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
                if (root == null || !root.ContainsKey("packages")) return list;
                System.Collections.IEnumerable arr = root["packages"] as System.Collections.IEnumerable;
                if (arr == null) return list;

                foreach (object item in arr)
                {
                    Dictionary<string, object> m = item as Dictionary<string, object>;
                    if (m == null) continue;
                    OnlineManifestPackage pkg = new OnlineManifestPackage();
                    pkg.Name = ReadDict(m, "name", "");
                    pkg.FileName = ReadDict(m, "fileName", "");
                    pkg.Type = ReadDict(m, "type", "Exe");
                    pkg.Args = ReadDict(m, "args", "");
                    pkg.Url = ReadDict(m, "url", "");
                    pkg.FallbackUrl = ReadDict(m, "fallbackUrl", "");
                    pkg.WingetId = ReadDict(m, "wingetId", "");
                    pkg.Sha256 = ReadDict(m, "sha256", "");
                    pkg.DetectNameRegex = ReadDict(m, "detectNameRegex", "");
                    pkg.MinVersion = ReadDict(m, "minVersion", "");
                    object wr;
                    if (m.TryGetValue("isWinRar", out wr) && wr is bool) pkg.IsWinRar = (bool)wr;
                    if (!string.IsNullOrWhiteSpace(pkg.Name)) list.Add(pkg);
                }
            }
            catch (Exception ex)
            {
                logger.Warn("Manifest JSON parse warning: " + ex.Message);
            }
            return list;
        }

        private static string ReadDict(Dictionary<string, object> m, string key, string def)
        {
            object v;
            if (m.TryGetValue(key, out v) && v != null) return v.ToString().Trim();
            return def;
        }

        // =========================================================================
        // DYNAMIC LOCAL INSTALLERS SCANNER (Auto-Latest, zero hardcoded versions)
        // =========================================================================
        public static List<LocalInstallItem> BuildLocalInstallPlan(string dir)
        {
            return BuildLocalInstallPlan(dir, false);
        }

        public static List<LocalInstallItem> BuildLocalInstallPlan(string dir, bool includeDevTools)
        {
            List<LocalInstallItem> plan = new List<LocalInstallItem>();
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return plan;

            FileInfo[] allFiles = new DirectoryInfo(dir).GetFiles();
            HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Func<string, bool, FileInfo> selectLatest = (regex, preferName) =>
            {
                List<FileInfo> matched = new List<FileInfo>();
                foreach (FileInfo fi in allFiles)
                {
                    if (!used.Contains(fi.Name) && Regex.IsMatch(fi.Name, regex, RegexOptions.IgnoreCase))
                        matched.Add(fi);
                }
                if (matched.Count == 0) return null;
                foreach (FileInfo mf in matched) used.Add(mf.Name);
                matched.Sort((a, b) =>
                {
                    int cmp = NativeHelpers.GetFileBestVersion(b, preferName).CompareTo(NativeHelpers.GetFileBestVersion(a, preferName));
                    if (cmp != 0) return cmp;
                    return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);
                });
                return matched[0];
            };

            string dn = "/install /quiet /norestart";

            // 1. Access Database Engine
            FileInfo f = selectLatest(@"^AccessDatabaseEngine.*\.exe$", false);
            if (f != null) plan.Add(new LocalInstallItem { Name = "Microsoft Access Database Engine", File = f.Name, Type = "Exe", Args = "/quiet", Detect = () => TestInstalledName(@"^Microsoft Access database engine", "") });

            // 2. Google Chrome (version-aware so newer USB installer upgrades old installed Chrome!)
            f = selectLatest(@"^(ChromeSetup.*\.(exe|msi)|(?:Google)?ChromeStandalone.*\.(exe|msi))$", false);
            if (f != null)
            {
                bool isMsi = f.Extension.Equals(".msi", StringComparison.OrdinalIgnoreCase);
                Version cv = InstallersCache.GetReliableLocalVersion(f, null);
                string cvStr = (cv != null && cv.Major > 0) ? string.Format("{0}.{1}{2}", cv.Major, Math.Max(0, cv.Minor), cv.Build > 0 ? ("." + cv.Build) : "") : "";
                plan.Add(new LocalInstallItem
                {
                    Name = "Google Chrome",
                    File = f.Name,
                    Type = isMsi ? "Msi" : "Exe",
                    Args = isMsi ? "/qn /norestart" : "/silent /install",
                    Detect = () => TestInstalledName(@"^Google Chrome$", cvStr)
                        || (string.IsNullOrEmpty(cvStr) && (File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"))
                            || File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe"))))
                });
            }

            // 3. .NET SDKs grouped by Major (only installed when Developer Tools option is checked)
            SortedDictionary<int, List<FileInfo>> sdkGroups = new SortedDictionary<int, List<FileInfo>>();
            foreach (FileInfo fi in allFiles)
            {
                Match m = Regex.Match(fi.Name, @"^dotnet-sdk-(\d+)\..*\.exe$", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    used.Add(fi.Name);
                    if (includeDevTools)
                    {
                        int maj = int.Parse(m.Groups[1].Value);
                        if (!sdkGroups.ContainsKey(maj)) sdkGroups[maj] = new List<FileInfo>();
                        sdkGroups[maj].Add(fi);
                    }
                }
            }
            foreach (KeyValuePair<int, List<FileInfo>> g in sdkGroups)
            {
                g.Value.Sort((a, b) => NativeHelpers.GetFileBestVersion(b, true).CompareTo(NativeHelpers.GetFileBestVersion(a, true)));
                FileInfo best = g.Value[0];
                Version v = NativeHelpers.GetFileBestVersion(best, true);
                string vStr = string.Format("{0}.{1}.{2}", v.Major, v.Minor, v.Build);
                plan.Add(new LocalInstallItem { Name = ".NET SDK " + vStr, File = best.Name, Type = "Exe", Args = dn, Detect = () => TestDotnetSdk(vStr) });
            }

            // 4. DirectX (Priority 1: extracted "DirectX Full" subfolder with DXSETUP.exe + *.cab; Priority 2: redist EXE; Priority 3: dxwebsetup)
            string dxSubRel = "";
            try
            {
                DirectoryInfo[] subs = new DirectoryInfo(dir).GetDirectories();
                Array.Sort(subs, (a, b) =>
                {
                    bool aDx = a.Name.IndexOf("DirectX", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool bDx = b.Name.IndexOf("DirectX", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (aDx != bDx) return aDx ? -1 : 1;
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });
                foreach (DirectoryInfo sub in subs)
                {
                    if (File.Exists(Path.Combine(sub.FullName, "DXSETUP.exe")) && sub.GetFiles("*.cab").Length > 0)
                    {
                        dxSubRel = Path.Combine(sub.Name, "DXSETUP.exe");
                        break;
                    }
                }
            }
            catch { }
            if (!string.IsNullOrEmpty(dxSubRel))
            {
                foreach (FileInfo fi in allFiles)
                    if (Regex.IsMatch(fi.Name, @"^(directx.*redist.*|dxwebsetup.*)\.exe$", RegexOptions.IgnoreCase))
                        used.Add(fi.Name);
                plan.Add(new LocalInstallItem { Name = "DirectX End-User Runtime (Full Folder)", File = dxSubRel, Type = "DirectX", Args = "/silent", Detect = TestDirectXInstalled });
            }
            else
            {
                f = selectLatest(@"^directx.*redist.*\.exe$", false);
                if (f != null)
                    plan.Add(new LocalInstallItem { Name = "DirectX End-User Runtime (Offline)", File = f.Name, Type = "DirectX", Args = "", Detect = TestDirectXInstalled });
                else
                {
                    f = selectLatest(@"^dxwebsetup.*\.exe$", false);
                    if (f != null) plan.Add(new LocalInstallItem { Name = "DirectX End-User Runtime", File = f.Name, Type = "DirectX", Args = "/Q", Detect = TestDirectXInstalled });
                }
            }

            // 5. HEVC (pick highest OS-compatible bundle so File & Detect are always populated)
            List<FileInfo> hevcFiles = new List<FileInfo>();
            foreach (FileInfo fi in allFiles)
            {
                if (Regex.IsMatch(fi.Name, "hevc", RegexOptions.IgnoreCase) && Regex.IsMatch(fi.Extension, @"^\.(appx|appxbundle|msix|msixbundle)$", RegexOptions.IgnoreCase))
                {
                    used.Add(fi.Name);
                    hevcFiles.Add(fi);
                }
            }
            if (hevcFiles.Count > 0)
            {
                int curOsBuild = Environment.OSVersion.Version.Build;
                List<FileInfo> compatHevc = new List<FileInfo>();
                foreach (FileInfo hf in hevcFiles)
                {
                    Version hv = NativeHelpers.ParseLooseVersion(hf.Name);
                    if (curOsBuild < 26200 && hv >= new Version(2, 5, 0)) continue;
                    compatHevc.Add(hf);
                }
                List<FileInfo> pool = compatHevc.Count > 0 ? compatHevc : hevcFiles;
                pool.Sort((a, b) => NativeHelpers.ParseLooseVersion(b.Name).CompareTo(NativeHelpers.ParseLooseVersion(a.Name)));
                FileInfo bestHevc = pool[0];
                Version bestHevcVer = NativeHelpers.ParseLooseVersion(bestHevc.Name);
                bool hevcIsCompat = compatHevc.Count > 0;
                plan.Add(new LocalInstallItem
                {
                    Name = "HEVC Video Extension (latest)",
                    File = bestHevc.Name,
                    Type = "Hevc",
                    Detect = () =>
                    {
                        Version curV;
                        return hevcIsCompat
                            && SystemTasks.IsAppxInstalledByPrefix("Microsoft.HEVCVideoExtension_", out curV)
                            && curV.Major > 0
                            && (bestHevcVer.Major == 0 || curV >= bestHevcVer);
                    }
                });
            }

            // 6. Edge WebView2 (version-aware)
            f = selectLatest(@"^(MS_EdgeWebview2|MicrosoftEdgeWeb[Vv]iew2).*\.exe$", false);
            if (f != null)
            {
                Version wv2 = InstallersCache.GetReliableLocalVersion(f, null);
                string wv2Str = (wv2 != null && wv2.Major >= 90) ? string.Format("{0}.{1}.{2}", wv2.Major, Math.Max(0, wv2.Minor), Math.Max(0, wv2.Build)) : "";
                plan.Add(new LocalInstallItem
                {
                    Name = "Microsoft Edge WebView2 Runtime",
                    File = f.Name,
                    Type = "Exe",
                    Args = "/silent /install",
                    Detect = () => TestInstalledName(@"^Microsoft Edge WebView2 Runtime", wv2Str)
                        || (string.IsNullOrEmpty(wv2Str) && NativeHelpers.RegKeyExists(@"HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"))
                });
            }

            // 7. MSXML MSIs (detect Windows built-in MSXML 6.0 / existing MSXML 4.0 to avoid pointless reinstalls)
            List<FileInfo> msxmls = new List<FileInfo>();
            foreach (FileInfo fi in allFiles) if (Regex.IsMatch(fi.Name, @"^msxml.*\.msi$", RegexOptions.IgnoreCase)) { used.Add(fi.Name); msxmls.Add(fi); }
            msxmls.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            foreach (FileInfo mf in msxmls)
            {
                bool isMsxml6 = mf.Name.IndexOf("msxml6", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isMsxml4 = !isMsxml6 && Regex.IsMatch(mf.Name, @"^msxml(4|\.)" , RegexOptions.IgnoreCase);
                plan.Add(new LocalInstallItem
                {
                    Name = "MSXML (" + mf.Name + ")",
                    File = mf.Name,
                    Type = "Msi",
                    Args = "/qn /norestart",
                    Detect = isMsxml6 ? (Func<bool>)TestMsxml6Installed : (isMsxml4 ? (Func<bool>)TestMsxml4Installed : null)
                });
            }

            // 8. MySQL MSIs: Modern (64-bit) FIRST, Legacy 5.1 (32-bit) SECOND so both coexist cleanly!
            // (Modern 26.7 shares UpgradeCode with 5.1 and removes 5.1 if run second; 5.1 has VersionMax=5.1.8 so it never removes 26.7!)
            f = selectLatest(@"^mysql-connector-odbc.*\.msi$", true);
            if (f != null) plan.Add(new LocalInstallItem { Name = "MySQL Connector/ODBC (" + f.Name + ")", File = f.Name, Type = "Msi", Args = "/qn /norestart", Detect = TestMySqlOdbcModernInstalled });
            f = selectLatest(@"^MySql(?!.*connector).*\.msi$", true);
            if (f != null) plan.Add(new LocalInstallItem { Name = "MySQL (" + f.Name + ")", File = f.Name, Type = "Msi", Args = "/qn /norestart", Detect = TestMySqlOdbc51Installed });

            // 9. PhysX
            f = selectLatest(@"^PhysX.*Legacy.*\.msi$", true);
            if (f != null) plan.Add(new LocalInstallItem { Name = "NVIDIA PhysX Legacy", File = f.Name, Type = "Msi", Args = "/qn /norestart", Detect = () => TestInstalledName(@"NVIDIA PhysX.*Legacy", "") });

            f = selectLatest(@"^PhysX.*\.exe$", true);
            if (f != null)
            {
                Version pv = NativeHelpers.GetFileBestVersion(f, true);
                string pvStr = pv.Major > 0 ? string.Format("{0}.{1}.{2}", pv.Major, pv.Minor, pv.Build) : "";
                plan.Add(new LocalInstallItem { Name = ("NVIDIA PhysX " + pvStr).Trim(), File = f.Name, Type = "Exe", Args = "/s", Detect = () => TestInstalledName("PhysX", pvStr) });
            }

            // 10. UltraViewer
            f = selectLatest(@"^UltraViewer.*\.exe$", true);
            if (f != null)
            {
                Version uv = NativeHelpers.GetFileBestVersion(f, true);
                string uvStr = uv.Major > 0 ? string.Format("{0}.{1}.{2}", uv.Major, uv.Minor, uv.Build) : "";
                plan.Add(new LocalInstallItem { Name = ("UltraViewer " + uvStr).Trim(), File = f.Name, Type = "Exe", Args = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-", Detect = () => TestInstalledName("^UltraViewer", uvStr) });
            }

            // 11. VLC (supports both .exe and .msi from winget cache)
            f = selectLatest(@"^vlc.*\.(exe|msi)$", true);
            if (f != null)
            {
                bool isMsi = f.Extension.Equals(".msi", StringComparison.OrdinalIgnoreCase);
                Version vv = NativeHelpers.GetFileBestVersion(f, true);
                string vvStr = vv.Major > 0 ? string.Format("{0}.{1}.{2}", vv.Major, vv.Minor, vv.Build) : "";
                plan.Add(new LocalInstallItem { Name = ("VLC media player " + vvStr).Trim(), File = f.Name, Type = isMsi ? "Msi" : "Exe", Args = isMsi ? "/qn /norestart" : "/S", Detect = () => TestInstalledName("^VLC media player", vvStr) });
            }

            // 12. .NET Desktop Runtimes (x64 & x86)
            SortedDictionary<string, List<FileInfo>> rtGroups = new SortedDictionary<string, List<FileInfo>>(StringComparer.OrdinalIgnoreCase);
            foreach (FileInfo fi in allFiles)
            {
                Match m = Regex.Match(fi.Name, @"^windowsdesktop-runtime-(\d+\.\d+)\..*?(win-x86|win-x64|x86|x64)?.*\.exe$", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    used.Add(fi.Name);
                    bool is86 = fi.Name.IndexOf("x86", StringComparison.OrdinalIgnoreCase) >= 0;
                    string key = m.Groups[1].Value + (is86 ? "-x86" : "-x64");
                    if (!rtGroups.ContainsKey(key)) rtGroups[key] = new List<FileInfo>();
                    rtGroups[key].Add(fi);
                }
            }
            foreach (KeyValuePair<string, List<FileInfo>> g in rtGroups)
            {
                g.Value.Sort((a, b) => NativeHelpers.GetFileBestVersion(b, true).CompareTo(NativeHelpers.GetFileBestVersion(a, true)));
                FileInfo best = g.Value[0];
                Version v = NativeHelpers.GetFileBestVersion(best, true);
                string vStr = string.Format("{0}.{1}.{2}", v.Major, v.Minor, v.Build);
                bool is86 = g.Key.EndsWith("-x86", StringComparison.OrdinalIgnoreCase);
                if (!Environment.Is64BitOperatingSystem && !is86) continue;
                plan.Add(new LocalInstallItem
                {
                    Name = ".NET Desktop Runtime " + vStr + (is86 ? " (x86)" : ""),
                    File = best.Name,
                    Type = "Exe",
                    Args = dn,
                    Detect = is86
                        ? (Func<bool>)(() => TestDotnetRuntimeX86("Microsoft.WindowsDesktop.App", vStr))
                        : (Func<bool>)(() => TestDotnetRuntime("Microsoft.WindowsDesktop.App", vStr))
                });
            }

            // 13. WinRAR (+ rarreg.key)
            f = selectLatest(@"^winrar.*\.exe$", false);
            if (f != null)
            {
                Version wv = NativeHelpers.GetFileBestVersion(f, true);
                string wvStr = wv.Major > 0 ? string.Format("{0}.{1}", wv.Major, wv.Minor) : "";
                plan.Add(new LocalInstallItem { Name = ("WinRAR " + wvStr).Trim(), File = f.Name, Type = "Exe", Args = "/S", IsWinRar = true, Detect = () => TestInstalledName("^WinRAR", wvStr) });
            }

            // 14. 7-Zip (supports both .exe and .msi from winget cache)
            f = selectLatest(@"^7z.*\.(exe|msi)$", true);
            if (f != null)
            {
                bool isMsi = f.Extension.Equals(".msi", StringComparison.OrdinalIgnoreCase);
                Version zv = NativeHelpers.GetFileBestVersion(f, true);
                string zvStr = zv.Major > 0 ? string.Format("{0}.{1:00}", zv.Major, zv.Minor) : "";
                string zvDet = zv.Major > 0 ? string.Format("{0}.{1}", zv.Major, zv.Minor) : "";
                plan.Add(new LocalInstallItem { Name = ("7-Zip " + zvStr).Trim(), File = f.Name, Type = isMsi ? "Msi" : "Exe", Args = isMsi ? "/qn /norestart" : "/S", Detect = () => TestInstalledName("^7-Zip", zvDet) });
            }

            // 15. Internet Download Manager (IDM)
            f = selectLatest(@"^idman.*\.exe$", true);
            if (f != null)
            {
                plan.Add(new LocalInstallItem { Name = "Internet Download Manager (IDM)", File = f.Name, Type = "Exe", Args = "/skipdlgs", Detect = TestIdmInstalled });
            }

            // 16. Telegram
            f = selectLatest(@"^tsetup.*\.exe$", true);
            if (f != null)
            {
                Version tv = NativeHelpers.GetFileBestVersion(f, true);
                string tvStr = tv.Major > 0 ? string.Format("{0}.{1}.{2}", tv.Major, tv.Minor, tv.Build) : "";
                plan.Add(new LocalInstallItem { Name = ("Telegram Desktop " + tvStr).Trim(), File = f.Name, Type = "Exe", Args = "/VERYSILENT /NORESTART", Detect = () => TestInstalledName("^Telegram Desktop", tvStr) });
            }

            // 17. VisualCppRedist AIO (covers VC++ 2005-2026 x86/x64 + VSTO Runtime offline on USB flash drive)
            f = selectLatest(@"^VisualCppRedist_AIO.*\.exe$", false);
            if (f != null)
            {
                plan.Add(new LocalInstallItem
                {
                    Name = "Visual C++ All-in-One & VSTO Runtimes",
                    File = f.Name,
                    Type = "Exe",
                    Args = "/ai /gm2",
                    Detect = () => TestVstoInstalled() && TestVc2015PlusInstalled(Environment.Is64BitOperatingSystem) && TestVc2015PlusInstalled(false) && TestInstalledName(@"Visual C\+\+ 2005", "")
                });
            }

            // 18. Optional Developer Tools on USB flash drive (Git, GitHub CLI, Python, Node, Java, Android Platform Tools ZIP)
            foreach (FileInfo fi in allFiles)
            {
                if (Regex.IsMatch(fi.Name, @"^(Git-.*\.exe|gh_.*\.msi|python-3\..*\.exe|node-v.*\.(msi|exe)|(OpenJDK|jdk).*\.(msi|exe)|platform-tools.*\.zip)$", RegexOptions.IgnoreCase))
                {
                    if (!includeDevTools) used.Add(fi.Name);
                }
            }
            if (includeDevTools)
            {
                f = selectLatest(@"^Git-.*\.exe$", true);
                if (f != null)
                {
                    Version gv = InstallersCache.GetReliableLocalVersion(f, null);
                    string gvStr = (gv != null && gv.Major > 0) ? string.Format("{0}.{1}{2}", gv.Major, Math.Max(0, gv.Minor), gv.Build > 0 ? ("." + gv.Build) : "") : "";
                    plan.Add(new LocalInstallItem { Name = "Git", File = f.Name, Type = "Exe", Args = "/VERYSILENT /NORESTART /NOCANCEL /SP-", Detect = () => !string.IsNullOrEmpty(gvStr) ? TestInstalledName(@"^Git\b", gvStr) : TestGitInstalled() });
                }

                f = selectLatest(@"^gh_.*\.msi$", true);
                if (f != null)
                {
                    Version ghv = InstallersCache.GetReliableLocalVersion(f, null);
                    string ghStr = (ghv != null && ghv.Major > 0) ? string.Format("{0}.{1}{2}", ghv.Major, Math.Max(0, ghv.Minor), ghv.Build > 0 ? ("." + ghv.Build) : "") : "";
                    plan.Add(new LocalInstallItem { Name = "GitHub CLI", File = f.Name, Type = "Msi", Args = "/qn /norestart", Detect = () => !string.IsNullOrEmpty(ghStr) ? TestInstalledName(@"^GitHub CLI\b", ghStr) : TestGitHubCliInstalled() });
                }

                f = selectLatest(@"^python-3\..*\.exe$", true);
                if (f != null)
                {
                    Version pyv = InstallersCache.GetReliableLocalVersion(f, null);
                    string pyStr = (pyv != null && pyv.Major > 0) ? string.Format("{0}.{1}{2}", pyv.Major, Math.Max(0, pyv.Minor), pyv.Build > 0 ? ("." + pyv.Build) : "") : "";
                    plan.Add(new LocalInstallItem { Name = "Python 3 (" + f.Name + ")", File = f.Name, Type = "Exe", Args = "/quiet InstallAllUsers=1 PrependPath=1", Detect = () => TestInstalledName(@"^Python 3\.", pyStr) });
                }

                f = selectLatest(@"^node-v.*\.(msi|exe)$", true);
                if (f != null)
                {
                    bool isMsi = f.Extension.Equals(".msi", StringComparison.OrdinalIgnoreCase);
                    Version nv = InstallersCache.GetReliableLocalVersion(f, null);
                    string nvStr = (nv != null && nv.Major > 0) ? string.Format("{0}.{1}{2}", nv.Major, Math.Max(0, nv.Minor), nv.Build > 0 ? ("." + nv.Build) : "") : "";
                    plan.Add(new LocalInstallItem { Name = "Node.js (" + f.Name + ")", File = f.Name, Type = isMsi ? "Msi" : "Exe", Args = isMsi ? "/qn /norestart" : "/quiet /norestart", Detect = () => TestInstalledName(@"^Node\.js", nvStr) });
                }

                f = selectLatest(@"^(OpenJDK|jdk).*\.(msi|exe)$", true);
                if (f != null)
                {
                    bool isMsi = f.Extension.Equals(".msi", StringComparison.OrdinalIgnoreCase);
                    Version jv = InstallersCache.GetReliableLocalVersion(f, null);
                    string jvStr = (jv != null && jv.Major > 0) ? string.Format("{0}.{1}{2}", jv.Major, Math.Max(0, jv.Minor), jv.Build > 0 ? ("." + jv.Build) : "") : "";
                    plan.Add(new LocalInstallItem { Name = "Java JDK (" + f.Name + ")", File = f.Name, Type = isMsi ? "Msi" : "Exe", Args = isMsi ? "/qn /norestart" : "/quiet /norestart", Detect = () => TestInstalledName(@"(Temurin|OpenJDK|Java.*Development Kit)", jvStr) });
                }

                f = selectLatest(@"^platform-tools.*\.zip$", true);
                if (f != null)
                    plan.Add(new LocalInstallItem { Name = "Android Platform Tools (ADB)", File = f.Name, Type = "PlatformTools", Args = "", Detect = SystemTasks.IsAdbExeAvailable });
            }

            // 19. Remaining VC_redist, extra MSI & Appx (explicitly ignoring .zip / .7z archives)
            foreach (FileInfo fi in allFiles)
            {
                if (used.Contains(fi.Name)) continue;
                if (Regex.IsMatch(fi.Name, @"^VC_redist.*\.exe$", RegexOptions.IgnoreCase))
                {
                    used.Add(fi.Name);
                    plan.Add(new LocalInstallItem { Name = "VC++ Redist (" + fi.Name + ")", File = fi.Name, Type = "Exe", Args = "/install /quiet /norestart" });
                }
                else if (fi.Extension.Equals(".msi", StringComparison.OrdinalIgnoreCase))
                {
                    used.Add(fi.Name);
                    plan.Add(new LocalInstallItem { Name = "MSI Package (" + Path.GetFileNameWithoutExtension(fi.Name) + ")", File = fi.Name, Type = "Msi", Args = "/qn /norestart" });
                }
                else if (Regex.IsMatch(fi.Extension, @"^\.(appx|appxbundle|msix|msixbundle)$", RegexOptions.IgnoreCase))
                {
                    used.Add(fi.Name);
                    plan.Add(new LocalInstallItem { Name = "Appx Package (" + Path.GetFileNameWithoutExtension(fi.Name) + ")", File = fi.Name, Type = "Appx" });
                }
            }

            // On 32-bit Windows, drop any explicit x64-only installers so setup never fails on unsupported architecture
            if (!Environment.Is64BitOperatingSystem)
            {
                plan.RemoveAll(it => !string.IsNullOrEmpty(it.File)
                    && Regex.IsMatch(it.File, @"(x64|win64|winx64|amd64|64-bit|Setup64)", RegexOptions.IgnoreCase));
            }

            return plan;
        }
    }
}
