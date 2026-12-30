using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace iBogy
{
    public class UpdateCheckResult
    {
        public bool Success = false;
        public bool IsUpdateAvailable = false;
        public string CurrentVersion = AppConfig.Version;
        public string LatestTag = "";
        public string LatestVersion = "";
        public string ReleaseTitle = "";
        public string ReleaseNotes = "";
        public string ReleasePageUrl = "";
        public string ExeDownloadUrl = "";
        public string Sha256DownloadUrl = "";
        public long ExpectedExeBytes = 0;
        public string ErrorMessage = "";
    }

    public static class UpdateService
    {
        private static string ExtractOwnerRepo(AppConfig config)
        {
            string url = (config != null && !string.IsNullOrWhiteSpace(config.GitHubRepoUrl))
                ? config.GitHubRepoUrl.Trim()
                : "https://github.com/mostafasalem423/iBogy";

            Match m = Regex.Match(url, @"github\.com/([^/\s]+)/([^/\s#?]+)", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                string owner = m.Groups[1].Value.Trim();
                string repo = m.Groups[2].Value.Trim();
                if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                    repo = repo.Substring(0, repo.Length - 4);
                return owner + "/" + repo;
            }
            return "mostafasalem423/iBogy";
        }

        private static string NormalizeVersionText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(1).Trim();
            return s;
        }

        /// <summary>
        /// Compares semantic/dotted versions like "2.1.2-Beta", "2.1.10-Beta", "2.2.0".
        /// Returns >0 if version A is newer than version B, 0 if equal, <0 if older.
        /// </summary>
        public static int CompareVersions(string verA, string verB)
        {
            string a = NormalizeVersionText(verA);
            string b = NormalizeVersionText(verB);
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return 0;

            string aNum = a, aPre = "";
            string bNum = b, bPre = "";

            int da = a.IndexOf('-');
            if (da >= 0) { aNum = a.Substring(0, da); aPre = a.Substring(da + 1).Trim(); }
            int db = b.IndexOf('-');
            if (db >= 0) { bNum = b.Substring(0, db); bPre = b.Substring(db + 1).Trim(); }

            int[] ap = ParseParts(aNum);
            int[] bp = ParseParts(bNum);
            for (int i = 0; i < 4; i++)
            {
                if (ap[i] != bp[i]) return ap[i].CompareTo(bp[i]);
            }

            // Same numeric version: Stable (no prerelease tag) > Pre-release (e.g., 2.2.0 > 2.2.0-Beta)
            bool aStable = string.IsNullOrEmpty(aPre);
            bool bStable = string.IsNullOrEmpty(bPre);
            if (aStable && !bStable) return 1;
            if (!aStable && bStable) return -1;
            return string.Compare(aPre, bPre, StringComparison.OrdinalIgnoreCase);
        }

        private static int[] ParseParts(string numStr)
        {
            int[] parts = new int[4];
            if (string.IsNullOrWhiteSpace(numStr)) return parts;
            Match m = Regex.Match(numStr, @"\d+(?:\.\d+)*");
            if (!m.Success) return parts;
            string[] segs = m.Value.Split('.');
            for (int i = 0; i < Math.Min(4, segs.Length); i++)
            {
                int v;
                if (int.TryParse(segs[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
                    parts[i] = v;
            }
            return parts;
        }

        private static string TryProbeLatestTagViaRedirect(string ownerRepo)
        {
            string latestUrl = "https://github.com/" + ownerRepo + "/releases/latest";
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(latestUrl);
            req.Method = "GET";
            req.AllowAutoRedirect = false;
            req.Timeout = 10000;
            req.ReadWriteTimeout = 10000;
            req.UserAgent = "iBogy/" + AppConfig.Version;

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                string loc = resp.Headers["Location"];
                if (string.IsNullOrWhiteSpace(loc) && resp.ResponseUri != null)
                    loc = resp.ResponseUri.AbsoluteUri;

                if (!string.IsNullOrWhiteSpace(loc))
                {
                    Match m = Regex.Match(loc, @"/releases/tag/([^/?#]+)", RegexOptions.IgnoreCase);
                    if (m.Success) return Uri.UnescapeDataString(m.Groups[1].Value.Trim());
                }
            }
            return "";
        }

        private static void TryEnrichFromGitHubApi(string ownerRepo, UpdateCheckResult res)
        {
            try
            {
                string apiUrl = "https://api.github.com/repos/" + ownerRepo + "/releases/latest";
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(apiUrl);
                req.Method = "GET";
                req.Timeout = 7000;
                req.ReadWriteTimeout = 7000;
                req.UserAgent = "iBogy/" + AppConfig.Version;
                req.Accept = "application/vnd.github+json";

                string json;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream st = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                {
                    json = sr.ReadToEnd();
                }

                if (string.IsNullOrWhiteSpace(json)) return;

                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 4 * 1024 * 1024;
                Dictionary<string, object> map = ser.Deserialize<Dictionary<string, object>>(json);
                if (map == null) return;

                string apiTag = ReadMapString(map, "tag_name");
                if (!string.IsNullOrWhiteSpace(apiTag))
                {
                    res.LatestTag = apiTag;
                    res.LatestVersion = NormalizeVersionText(apiTag);
                }

                string title = ReadMapString(map, "name");
                if (!string.IsNullOrWhiteSpace(title)) res.ReleaseTitle = title;

                string htmlUrl = ReadMapString(map, "html_url");
                if (!string.IsNullOrWhiteSpace(htmlUrl)) res.ReleasePageUrl = htmlUrl;

                string body = ReadMapString(map, "body");
                if (!string.IsNullOrWhiteSpace(body)) res.ReleaseNotes = body.Trim();

                object assetsObj;
                if (map.TryGetValue("assets", out assetsObj) && assetsObj is ArrayList)
                {
                    ArrayList assets = (ArrayList)assetsObj;
                    foreach (object item in assets)
                    {
                        Dictionary<string, object> a = item as Dictionary<string, object>;
                        if (a == null) continue;
                        string name = ReadMapString(a, "name");
                        string dl = ReadMapString(a, "browser_download_url");
                        if (string.Equals(name, "iBogy.exe", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(dl))
                        {
                            res.ExeDownloadUrl = dl;
                            object szObj;
                            if (a.TryGetValue("size", out szObj) && szObj != null)
                            {
                                try { res.ExpectedExeBytes = Convert.ToInt64(szObj, CultureInfo.InvariantCulture); } catch { }
                            }
                        }
                        else if (string.Equals(name, "iBogy.exe.sha256", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(dl))
                        {
                            res.Sha256DownloadUrl = dl;
                        }
                    }
                }
            }
            catch
            {
                // Non-fatal: GitHub API may rate-limit shared ISP IPs; redirect URLs remain 100% valid!
            }
        }

        private static string ReadMapString(Dictionary<string, object> map, string key)
        {
            object val;
            if (map != null && map.TryGetValue(key, out val) && val != null)
                return val.ToString().Trim();
            return "";
        }

        public static Task<UpdateCheckResult> CheckForUpdateAsync(AppConfig config, AppLogger logger)
        {
            return Task.Run(() =>
            {
                UpdateCheckResult res = new UpdateCheckResult();
                res.CurrentVersion = AppConfig.Version;
                try
                {
                    NativeHelpers.EnableModernTls();
                    string ownerRepo = ExtractOwnerRepo(config);

                    // 1) Zero-rate-limit redirect probe on github.com/.../releases/latest
                    string tag = "";
                    try { tag = TryProbeLatestTagViaRedirect(ownerRepo); } catch { }

                    if (!string.IsNullOrWhiteSpace(tag))
                    {
                        res.LatestTag = tag;
                        res.LatestVersion = NormalizeVersionText(tag);
                        res.ReleasePageUrl = "https://github.com/" + ownerRepo + "/releases/tag/" + Uri.EscapeDataString(tag);
                        res.ExeDownloadUrl = "https://github.com/" + ownerRepo + "/releases/download/" + Uri.EscapeDataString(tag) + "/iBogy.exe";
                        res.Sha256DownloadUrl = "https://github.com/" + ownerRepo + "/releases/download/" + Uri.EscapeDataString(tag) + "/iBogy.exe.sha256";
                    }

                    // 2) Enrich with GitHub API if redirect probe missed OR if an update is available (to show release notes & exact asset size)
                    bool looksNewer = !string.IsNullOrWhiteSpace(res.LatestVersion) && CompareVersions(res.LatestVersion, res.CurrentVersion) > 0;
                    if (string.IsNullOrWhiteSpace(res.LatestTag) || looksNewer)
                    {
                        TryEnrichFromGitHubApi(ownerRepo, res);
                    }

                    if (string.IsNullOrWhiteSpace(res.LatestTag))
                    {
                        res.Success = false;
                        res.ErrorMessage = "Could not reach GitHub Releases to check for updates.";
                        return res;
                    }

                    if (string.IsNullOrWhiteSpace(res.ReleasePageUrl))
                        res.ReleasePageUrl = "https://github.com/" + ownerRepo + "/releases/latest";
                    if (string.IsNullOrWhiteSpace(res.ExeDownloadUrl))
                        res.ExeDownloadUrl = "https://github.com/" + ownerRepo + "/releases/download/" + Uri.EscapeDataString(res.LatestTag) + "/iBogy.exe";
                    if (string.IsNullOrWhiteSpace(res.Sha256DownloadUrl))
                        res.Sha256DownloadUrl = "https://github.com/" + ownerRepo + "/releases/download/" + Uri.EscapeDataString(res.LatestTag) + "/iBogy.exe.sha256";

                    res.IsUpdateAvailable = CompareVersions(res.LatestVersion, res.CurrentVersion) > 0;
                    res.Success = true;

                    if (logger != null)
                    {
                        if (res.IsUpdateAvailable)
                            logger.Info(string.Format("Update available: v{0} -> {1} ({2})", res.CurrentVersion, res.LatestTag, res.ReleasePageUrl));
                        else
                            logger.Info(string.Format("Update check: iBOGY v{0} is up to date (latest: {1}).", res.CurrentVersion, res.LatestTag));
                    }
                }
                catch (Exception ex)
                {
                    res.Success = false;
                    res.ErrorMessage = ex.Message;
                    if (logger != null) logger.Warn("Update check skipped: " + ex.Message);
                }
                return res;
            });
        }

        private static bool IsDirectoryWritable(string dirPath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath)) return false;
                string probe = Path.Combine(dirPath, ".ibogy_upd_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }

        private static string ComputeSha256Hex(string filePath)
        {
            using (FileStream fs = File.OpenRead(filePath))
            using (SHA256Managed sha = new SHA256Managed())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(64);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        private static string TryDownloadExpectedSha256(string shaUrl)
        {
            if (string.IsNullOrWhiteSpace(shaUrl)) return "";
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(shaUrl);
                req.Method = "GET";
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;
                req.UserAgent = "iBogy/" + AppConfig.Version;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream st = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                {
                    string text = sr.ReadToEnd();
                    Match m = Regex.Match(text ?? "", @"\b[0-9a-fA-F]{64}\b");
                    if (m.Success) return m.Value.ToLowerInvariant();
                }
            }
            catch { }
            return "";
        }

        /// <summary>
        /// Downloads the new iBogy release cleanly alongside the current EXE (or Downloads if read-only),
        /// verifies PE header + exact SHA-256 checksum, and returns the verified executable path.
        /// Uses zero hidden batch/cmd scripts or self-overwriting droppers.
        /// </summary>
        public static Task<Tuple<bool, string>> DownloadAndApplySelfUpdateAsync(
            UpdateCheckResult info,
            string currentExePath,
            Action<int, string, string> onProgress,
            AppLogger logger)
        {
            return DownloadAndApplySelfUpdateAsync(info, currentExePath, onProgress, logger, System.Threading.CancellationToken.None);
        }

        public static Task<Tuple<bool, string>> DownloadAndApplySelfUpdateAsync(
            UpdateCheckResult info,
            string currentExePath,
            Action<int, string, string> onProgress,
            AppLogger logger,
            System.Threading.CancellationToken cancelToken)
        {
            return Task.Run(() =>
            {
                string destPath = "";
                try
                {
                    if (info == null || string.IsNullOrWhiteSpace(info.ExeDownloadUrl))
                        return Tuple.Create(false, "Missing download URL.");

                    string targetDir = (!string.IsNullOrWhiteSpace(currentExePath) && File.Exists(currentExePath))
                        ? Path.GetDirectoryName(currentExePath)
                        : "";
                    if (string.IsNullOrWhiteSpace(targetDir) || !IsDirectoryWritable(targetDir))
                    {
                        targetDir = Path.GetTempPath();
                    }

                    string safeTag = Regex.Replace(info.LatestTag ?? "latest", @"[^A-Za-z0-9\.\-_]", "_");
                    destPath = Path.Combine(targetDir, "iBogy_update_" + safeTag + ".exe");
                    string partPath = destPath + ".download";

                    NativeHelpers.EnableModernTls();

                    if (onProgress != null)
                        onProgress(5, "Connecting to GitHub Releases...", "جاري الاتصال بـ GitHub لتحميل التحديث...");

                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(info.ExeDownloadUrl);
                    req.Method = "GET";
                    req.AllowAutoRedirect = true;
                    req.Timeout = 25000;
                    req.ReadWriteTimeout = 30000;
                    req.UserAgent = "iBogy/" + AppConfig.Version;

                    long totalBytes = info.ExpectedExeBytes;
                    long downloaded = 0;

                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    {
                        if (resp.ContentLength > 0) totalBytes = resp.ContentLength;
                        using (Stream net = resp.GetResponseStream())
                        using (FileStream fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            byte[] buf = new byte[32768];
                            int read;
                            int lastPct = 5;
                            while ((read = net.Read(buf, 0, buf.Length)) > 0)
                            {
                                if (cancelToken.IsCancellationRequested)
                                {
                                    try { fs.Close(); } catch { }
                                    try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
                                    return Tuple.Create(false, "Cancelled");
                                }
                                fs.Write(buf, 0, read);
                                downloaded += read;
                                if (totalBytes > 0)
                                {
                                    int pct = 5 + (int)Math.Min(75, (downloaded * 75L) / totalBytes);
                                    if (pct != lastPct)
                                    {
                                        lastPct = pct;
                                        if (onProgress != null)
                                        {
                                            string sz = string.Format(CultureInfo.InvariantCulture, "{0} / {1}", NativeHelpers.FormatSize(downloaded), NativeHelpers.FormatSize(totalBytes));
                                            onProgress(pct, "Downloading update (" + sz + ")...", "جاري تحميل التحديث (" + sz + ")...");
                                        }
                                    }
                                }
                            }
                        }
                    }

                    if (onProgress != null)
                        onProgress(84, "Verifying downloaded executable & SHA-256 checksum...", "جاري التحقق من سلامة الملف وبصمة SHA-256...");

                    FileInfo fi = new FileInfo(partPath);
                    if (!fi.Exists || fi.Length < 200 * 1024)
                    {
                        try { File.Delete(partPath); } catch { }
                        return Tuple.Create(false, "Downloaded file is incomplete or invalid.");
                    }

                    byte[] hdr = new byte[2];
                    using (FileStream checkFs = File.OpenRead(partPath))
                    {
                        checkFs.Read(hdr, 0, 2);
                    }
                    if (hdr[0] != 0x4D || hdr[1] != 0x5A) // 'M' 'Z'
                    {
                        try { File.Delete(partPath); } catch { }
                        return Tuple.Create(false, "Downloaded file is not a valid Windows executable.");
                    }

                    string expectedSha = TryDownloadExpectedSha256(info.Sha256DownloadUrl);
                    string actualSha = ComputeSha256Hex(partPath);
                    if (string.IsNullOrWhiteSpace(expectedSha))
                    {
                        if (logger != null)
                            logger.Error("Update download aborted: could not fetch official SHA-256 checksum.");
                        try { File.Delete(partPath); } catch { }
                        return Tuple.Create(false, "Security check failed: could not fetch official SHA-256 checksum!");
                    }
                    if (!string.Equals(expectedSha, actualSha, StringComparison.OrdinalIgnoreCase))
                    {
                        if (logger != null)
                            logger.Error(string.Format("Update download aborted: SHA-256 mismatch! Expected={0}, Actual={1}", expectedSha, actualSha));
                        try { File.Delete(partPath); } catch { }
                        return Tuple.Create(false, "Security check failed: SHA-256 checksum mismatch!");
                    }
                    if (logger != null)
                        logger.Ok("Update SHA-256 checksum verified: " + actualSha);

                    if (File.Exists(destPath)) File.Delete(destPath);
                    File.Move(partPath, destPath);

                    if (onProgress != null)
                        onProgress(100, "Update verified and ready to install!", "التحديث جاهز ومفحوص — جاري التثبيت...");

                    if (logger != null)
                        logger.Ok("Verified update saved cleanly to: " + destPath);

                    return Tuple.Create(true, destPath);
                }
                catch (Exception ex)
                {
                    if (logger != null) logger.Error("Update download error: " + ex.Message);
                    if (!string.IsNullOrEmpty(destPath))
                    {
                        try { if (File.Exists(destPath + ".download")) File.Delete(destPath + ".download"); } catch { }
                    }
                    return Tuple.Create(false, ex.Message);
                }
            });
        }

        /// <summary>
        /// Pure C# seamless update handoff (zero batch/PowerShell scripts):
        /// On NTFS, atomically renames the running EXE to .old, moves the verified EXE to iBogy.exe,
        /// releases the single-instance mutex, launches the new version with --wait-pid + --cleanup-old.
        /// On FAT32/locked volumes, falls back to launching the verified helper EXE with --apply-update.
        /// </summary>
        public static bool LaunchVerifiedUpdateAndCleanupOld(
            string verifiedDownloadPath,
            string currentExePath,
            string currentVersion,
            out string errorMessage)
        {
            errorMessage = "";
            try
            {
                if (string.IsNullOrWhiteSpace(verifiedDownloadPath) || !File.Exists(verifiedDownloadPath))
                {
                    errorMessage = "Verified update file not found.";
                    return false;
                }

                string fullCurrent = Path.GetFullPath(currentExePath);
                string curDir = Path.GetDirectoryName(fullCurrent);
                int myPid = Process.GetCurrentProcess().Id;

                if (string.IsNullOrWhiteSpace(curDir) || !IsDirectoryWritable(curDir))
                {
                    // Read-only folder: just launch the verified EXE directly
                    Program.ReleaseSingleInstanceMutex();
                    Process.Start(new ProcessStartInfo(verifiedDownloadPath,
                        string.Format("--wait-pid {0} --updated-from \"{1}\"", myPid, currentVersion ?? ""))
                    { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(verifiedDownloadPath) });
                    return true;
                }

                string curFileName = Path.GetFileName(fullCurrent);
                string finalExePath = Path.Combine(curDir,
                    Regex.IsMatch(curFileName, @"^iBogy.*\.exe$", RegexOptions.IgnoreCase) ? "iBogy.exe" : curFileName);
                string oldTrashPath = fullCurrent + ".old";

                try
                {
                    if (File.Exists(oldTrashPath)) { try { File.Delete(oldTrashPath); } catch { } }
                    // NTFS allows renaming a currently running executable!
                    File.Move(fullCurrent, oldTrashPath);
                    if (File.Exists(finalExePath) && !string.Equals(finalExePath, fullCurrent, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(finalExePath); } catch { }
                    }
                    File.Move(verifiedDownloadPath, finalExePath);

                    Program.ReleaseSingleInstanceMutex();
                    string launchArgs = string.Format("--wait-pid {0} --cleanup-old \"{1}\" --updated-from \"{2}\"",
                        myPid, oldTrashPath, currentVersion ?? "");
                    Process.Start(new ProcessStartInfo(finalExePath, launchArgs)
                    { UseShellExecute = true, WorkingDirectory = curDir });
                    return true;
                }
                catch
                {
                    // Restore current file if final move failed
                    try { if (!File.Exists(fullCurrent) && File.Exists(oldTrashPath)) File.Move(oldTrashPath, fullCurrent); } catch { }

                    // FAT32 / removable USB fallback: pure-C# helper --apply-update handoff (same proven pattern as iBogyAssist)
                    Program.ReleaseSingleInstanceMutex();
                    string helperArgs = string.Format("--apply-update \"{0}\" --wait-pid {1} --updated-from \"{2}\"",
                        finalExePath, myPid, currentVersion ?? "");
                    if (!string.Equals(finalExePath, fullCurrent, StringComparison.OrdinalIgnoreCase))
                        helperArgs += string.Format(" --cleanup-old \"{0}\"", fullCurrent);
                    Process.Start(new ProcessStartInfo(verifiedDownloadPath, helperArgs)
                    { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(verifiedDownloadPath) });
                    return true;
                }
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }
    }
}
