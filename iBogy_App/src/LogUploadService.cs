using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace iBogy
{
    public static class LogUploadService
    {
        public static async Task<bool> UploadBetaLogAsync(AppConfig config, SystemProfile profile, AppLogger logger)
        {
            if (config == null || string.IsNullOrWhiteSpace(config.LogUploadUrl))
            {
                logger.Warn("Beta log upload URL is not configured yet (set LogUploadUrl in iBogy.config.json or AppConfig.cs). Log saved locally.");
                return false;
            }

            NativeHelpers.EnableModernTls();

            string logText = logger.ReadFullLog();
            if (string.IsNullOrWhiteSpace(logText))
            {
                logger.Warn("Log file is empty - nothing to upload.");
                return false;
            }

            // Privacy Sanitizer: strictly remove ALL Windows user profile folders, username, hostname, and local/private IPs before upload!
            logText = SanitizeForPrivacy(logText);

            // Cap raw log conservatively so JSON-escaped payload stays safely below Apps Script 260 KB limit
            if (logText.Length > 190000)
                logText = logText.Substring(logText.Length - 190000);

            int cOk = 0, cWarn = 0, cFail = 0, cSkip = 0;
            foreach (TaskResult r in logger.GetResultsSnapshot())
            {
                if (r.Status == "OK") cOk++;
                else if (r.Status == "WARN") cWarn++;
                else if (r.Status == "FAIL") cFail++;
                else if (r.Status == "SKIP") cSkip++;
            }

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["appToken"] = config.LogUploadToken ?? "";
            payload["version"] = AppConfig.Version;
            payload["osTag"] = profile != null ? profile.OSTag : "Windows";
            payload["osBuild"] = profile != null ? profile.OSBuild.ToString(CultureInfo.InvariantCulture) : "";
            payload["isLtsc"] = profile != null && profile.IsLTSC;
            payload["deviceType"] = profile != null ? profile.DeviceType : "Unknown";
            payload["pcModel"] = profile != null ? profile.PCModel : "Unknown";
            payload["ramGb"] = profile != null ? profile.RamGb : 0;
            payload["summary"] = string.Format(CultureInfo.InvariantCulture, "OK={0}, WARN={1}, FAIL={2}, SKIP={3}", cOk, cWarn, cFail, cSkip);
            payload["logText"] = logText;

            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 500000;
            string json = ser.Serialize(payload);

            // Guarantee final serialized JSON fits strictly within Apps Script MAX_LOG_BYTES (260,000) even with heavy path/Arabic escaping
            int guard = 0;
            while (Encoding.UTF8.GetByteCount(json) > 245000 && logText.Length > 10000 && guard < 6)
            {
                guard++;
                int cut = (int)(logText.Length * 0.78);
                logText = logText.Substring(logText.Length - cut);
                payload["logText"] = logText;
                json = ser.Serialize(payload);
            }

            logger.SetStatus("Uploading anonymous Beta diagnostics log ...");
            logger.Info("Uploading Beta diagnostics log to iBogy server ...");

            try
            {
                using (HttpClientHandler handler = new HttpClientHandler { AllowAutoRedirect = true })
                using (HttpClient http = new HttpClient(handler))
                {
                    http.Timeout = TimeSpan.FromSeconds(30);
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("iBogy-Beta/" + AppConfig.Version);
                    using (StringContent content = new StringContent(json, Encoding.UTF8, "application/json"))
                    using (HttpResponseMessage resp = await http.PostAsync(config.LogUploadUrl, content))
                    {
                        string body = await resp.Content.ReadAsStringAsync();
                        if (resp.IsSuccessStatusCode && body != null && body.IndexOf("\"ok\":true", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            logger.Ok("Beta diagnostics log uploaded successfully! Thank you for helping improve iBogy.");
                            logger.AddResult("Upload Beta Log", "OK", "Uploaded");
                            return true;
                        }
                        else
                        {
                            string snippet = (body != null && body.Length > 140) ? body.Substring(0, 140) : (body ?? "");
                            logger.Warn(string.Format("Beta log upload did not confirm OK (HTTP {0}): {1}", (int)resp.StatusCode, snippet));
                            logger.AddResult("Upload Beta Log", "WARN", "HTTP " + (int)resp.StatusCode);
                            return false;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Warn("Beta log upload failed (log still saved locally): " + ex.Message);
                logger.AddResult("Upload Beta Log", "WARN", ex.Message);
                return false;
            }
        }

        private static readonly string[] GenericWordsNotMaskedStandalone = new string[]
        {
            "user", "users", "admin", "administrator", "default", "public", "owner",
            "pc", "desktop", "laptop", "windows", "win10", "win11", "home", "office", "system", "local"
        };

        private static string MaskTokenSafe(string text, string token, string replacement)
        {
            if (string.IsNullOrWhiteSpace(token) || token.Length < 2) return text;
            string clean = token.Trim();
            for (int i = 0; i < GenericWordsNotMaskedStandalone.Length; i++)
            {
                if (string.Equals(clean, GenericWordsNotMaskedStandalone[i], StringComparison.OrdinalIgnoreCase))
                    return text;
            }
            string pat = @"(?<![A-Za-z0-9_])" + Regex.Escape(clean) + @"(?![A-Za-z0-9_])";
            return Regex.Replace(text, pat, replacement, RegexOptions.IgnoreCase);
        }

        private static string SanitizeForPrivacy(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            try
            {
                // 1) Mask ANY Windows user profile directory under \Users\<Name> (handles Microsoft Account 5-char folders, renamed profiles, and other users' paths!)
                text = Regex.Replace(
                    text,
                    @"\\Users\\(?!(?:Public|Default|Default User|All Users)(?:\\|$))[^\\\/\r\n""'<>|]+",
                    @"\Users\[USER]",
                    RegexOptions.IgnoreCase);

                // 2) Mask actual %USERPROFILE% leaf folder name + Environment.UserName anywhere in log
                try
                {
                    string profDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    string profLeaf = !string.IsNullOrWhiteSpace(profDir) ? Path.GetFileName(profDir.TrimEnd('\\', '/')) : "";
                    if (!string.IsNullOrWhiteSpace(profLeaf) && profLeaf.Length >= 3
                        && !string.Equals(profLeaf, "Public", StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(profLeaf, "Default", StringComparison.OrdinalIgnoreCase))
                    {
                        text = MaskTokenSafe(text, profLeaf, "[USER]");
                    }
                }
                catch { }

                string user = Environment.UserName;
                if (!string.IsNullOrWhiteSpace(user) && user.Length >= 2)
                {
                    text = MaskTokenSafe(text, user, "[USER]");
                }

                // 3) Mask PC Hostname
                string pc = Environment.MachineName;
                if (!string.IsNullOrWhiteSpace(pc) && pc.Length >= 2)
                {
                    text = MaskTokenSafe(text, pc, "[PC]");
                }

                // 4) Mask private/LAN IPv4 addresses (10.x, 192.168.x, 172.16-31.x, 169.254.x) without breaking 4-part app versions like 2.5.48.0!
                text = Regex.Replace(text, @"\b(?:10(?:\.\d{1,3}){3}|192\.168(?:\.\d{1,3}){2}|172\.(?:1[6-9]|2\d|3[01])(?:\.\d{1,3}){2}|169\.254(?:\.\d{1,3}){2})\b", "[IP]");
                text = Regex.Replace(text, @"(?i)(IP\s*[:=]\s*)(?!1\.1\.1\.1\b|1\.0\.0\.1\b|8\.8\.8\.8\b|8\.8\.4\.4\b)(?:\d{1,3}\.){3}\d{1,3}\b", "$1[IP]");
            }
            catch { }
            return text;
        }
    }
}
