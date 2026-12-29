using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace iBogy
{
    public class ProcResult
    {
        public long ExitCode { get; set; }
        public bool TimedOut { get; set; }
        public string StdOut { get; set; }
        public string StdErr { get; set; }
        public string CombinedOutput
        {
            get
            {
                string a = (StdOut ?? "").Trim();
                string b = (StdErr ?? "").Trim();
                if (string.IsNullOrEmpty(a)) return b;
                if (string.IsNullOrEmpty(b)) return a;
                return a + Environment.NewLine + b;
            }
        }
    }

    public static class NativeHelpers
    {
        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessageTimeout(
            IntPtr hWnd, uint Msg, UIntPtr wParam, string lParam,
            uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        public static void NotifyShellAssociationRefresh()
        {
            try { SHChangeNotify(0x08000000, 0x0000, IntPtr.Zero, IntPtr.Zero); } catch { }
        }

        public static void BroadcastSettingChange()
        {
            try
            {
                UIntPtr res;
                SendMessageTimeout((IntPtr)0xffff, 0x001A, UIntPtr.Zero, "intl", 0x0002, 1500, out res);
                SendMessageTimeout((IntPtr)0xffff, 0x001A, UIntPtr.Zero, "TraySettings", 0x0002, 1500, out res);
            }
            catch { }
        }

        public static void BroadcastEnvironmentChange()
        {
            try
            {
                UIntPtr res;
                SendMessageTimeout((IntPtr)0xffff, 0x001A, UIntPtr.Zero, "Environment", 0x0002, 1500, out res);
            }
            catch { }
        }

        public static string ResolveSystemTool(string exeName)
        {
            if (string.IsNullOrWhiteSpace(exeName)) return exeName;
            try
            {
                if (exeName.IndexOf('\\') >= 0 || exeName.IndexOf('/') >= 0) return exeName;
                if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess)
                {
                    string sysnative = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Sysnative", exeName);
                    if (File.Exists(sysnative)) return sysnative;
                }
                string full = Path.Combine(Environment.SystemDirectory, exeName);
                if (File.Exists(full)) return full;
            }
            catch { }
            return exeName;
        }

        public static string ResolvePowerShellPath()
        {
            try
            {
                string full = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                if (File.Exists(full)) return full;
            }
            catch { }
            return "powershell.exe";
        }

        public static void EnableModernTls()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)12288; } catch { } // TLS 1.3 on Win11 / newer .NET
        }

        public static long ToUnsignedExitCode(int code)
        {
            long c = code;
            if (c < 0) c += 4294967296L;
            return c;
        }

        public static string FormatSize(long bytes)
        {
            if (bytes >= 1073741824L) return string.Format(CultureInfo.InvariantCulture, "{0:N2} GB", bytes / 1073741824.0);
            if (bytes >= 1048576L) return string.Format(CultureInfo.InvariantCulture, "{0:N1} MB", bytes / 1048576.0);
            return string.Format(CultureInfo.InvariantCulture, "{0:N0} KB", bytes / 1024.0);
        }

        public static Version ParseVersionSafe(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            Match m = Regex.Match(text, @"\d+(\.\d+)+");
            if (m.Success)
            {
                string[] raw = m.Value.Split('.');
                int[] p = new int[4];
                for (int i = 0; i < Math.Min(4, raw.Length); i++)
                {
                    int v;
                    if (int.TryParse(raw[i], out v)) p[i] = v;
                }
                try { return new Version(p[0], p[1], p[2], p[3]); } catch { }
            }
            Match mc = Regex.Match(text, @"(?i)(?:winrar|7z)[^0-9]*?(\d{1,2})(\d{2})(?:\D|$)");
            if (mc.Success)
            {
                try { return new Version(int.Parse(mc.Groups[1].Value), int.Parse(mc.Groups[2].Value), 0, 0); } catch { }
            }
            return null;
        }

        public static Version ParseLooseVersion(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return new Version(0, 0, 0, 0);
            Match m = Regex.Match(text, @"\d+(?:\.\d+)*");
            if (!m.Success) return new Version(0, 0, 0, 0);
            string[] raw = m.Value.Split('.');
            int[] p = new int[4];
            for (int i = 0; i < Math.Min(4, raw.Length); i++)
            {
                int v;
                if (int.TryParse(raw[i], out v)) p[i] = v;
            }
            try { return new Version(p[0], p[1], p[2], p[3]); } catch { return new Version(0, 0, 0, 0); }
        }

        public static Version GetFileBestVersion(FileInfo fi, bool preferFileName)
        {
            Version vName = ParseVersionSafe(Path.GetFileNameWithoutExtension(fi.Name));
            if (preferFileName && vName != null) return vName;
            try
            {
                FileVersionInfo vi = FileVersionInfo.GetVersionInfo(fi.FullName);
                string[] raws = new string[] { vi.ProductVersion, vi.FileVersion };
                for (int i = 0; i < raws.Length; i++)
                {
                    Version v = ParseVersionSafe(raws[i]);
                    if (v != null && v.Major > 0)
                    {
                        if (vName == null) return v;
                        break;
                    }
                }
            }
            catch { }
            return vName ?? new Version(0, 0, 0, 0);
        }

        // --- Registry Helpers ---
        private static RegistryKey OpenRoot(string hivePath, out string subPath)
        {
            string p = hivePath.Trim();
            if (p.StartsWith(@"HKLM:\", StringComparison.OrdinalIgnoreCase))
            {
                subPath = p.Substring(6);
                return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            }
            if (p.StartsWith(@"HKCU:\", StringComparison.OrdinalIgnoreCase))
            {
                subPath = p.Substring(6);
                return RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            }
            if (p.StartsWith(@"HKEY_LOCAL_MACHINE\", StringComparison.OrdinalIgnoreCase))
            {
                subPath = p.Substring(19);
                return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            }
            if (p.StartsWith(@"HKEY_CURRENT_USER\", StringComparison.OrdinalIgnoreCase))
            {
                subPath = p.Substring(18);
                return RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            }
            throw new ArgumentException("Unsupported registry root: " + hivePath);
        }

        public static void SetRegDword(string path, string name, int value)
        {
            string sub;
            using (RegistryKey root = OpenRoot(path, out sub))
            using (RegistryKey k = root.CreateSubKey(sub, true))
            {
                if (k != null) k.SetValue(name, value, RegistryValueKind.DWord);
            }
        }

        public static void SetRegString(string path, string name, string value)
        {
            string sub;
            using (RegistryKey root = OpenRoot(path, out sub))
            using (RegistryKey k = root.CreateSubKey(sub, true))
            {
                if (k != null) k.SetValue(name, value ?? "", RegistryValueKind.String);
            }
        }

        public static void RemoveRegValue(string path, string name)
        {
            try
            {
                string sub;
                using (RegistryKey root = OpenRoot(path, out sub))
                using (RegistryKey k = root.OpenSubKey(sub, true))
                {
                    if (k != null && k.GetValue(name) != null) k.DeleteValue(name, false);
                }
            }
            catch { }
        }

        public static object GetRegValue(string path, string name)
        {
            try
            {
                string sub;
                using (RegistryKey root = OpenRoot(path, out sub))
                using (RegistryKey k = root.OpenSubKey(sub, false))
                {
                    if (k != null) return k.GetValue(name);
                }
            }
            catch { }
            return null;
        }

        public static bool DeleteRegKeyTreeSafe(string path)
        {
            try
            {
                string sub;
                using (RegistryKey root = OpenRoot(path, out sub))
                {
                    if (string.IsNullOrWhiteSpace(sub)) return false;
                    using (RegistryKey check = root.OpenSubKey(sub, false))
                    {
                        if (check == null) return false;
                    }
                    root.DeleteSubKeyTree(sub, false);
                    return true;
                }
            }
            catch { return false; }
        }

        public static bool RegKeyExists(string path)
        {
            try
            {
                string sub;
                using (RegistryKey root = OpenRoot(path, out sub))
                using (RegistryKey k = root.OpenSubKey(sub, false))
                {
                    return k != null;
                }
            }
            catch { return false; }
        }

        private static bool ProbeHttpEndpoint(string url, int timeoutMs)
        {
            try
            {
                EnableModernTls();
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "HEAD";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AllowAutoRedirect = false;
                req.UserAgent = "iBogy/" + AppConfig.Version;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)resp.StatusCode;
                    return code >= 200 && code < 400;
                }
            }
            catch (WebException wex)
            {
                try
                {
                    HttpWebResponse hr = wex.Response as HttpWebResponse;
                    if (hr != null)
                    {
                        int code = (int)hr.StatusCode;
                        hr.Close();
                        // Any HTTP status from Microsoft/Google means internet routing + DNS + HTTPS work!
                        if (code >= 200 && code < 500) return true;
                    }
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        public static bool WaitInternet(int timeoutSec)
        {
            Stopwatch sw = Stopwatch.StartNew();
            using (Ping ping = new Ping())
            {
                while (sw.Elapsed.TotalSeconds < timeoutSec)
                {
                    // 1) Fast ICMP Ping (1.1.1.1 / 8.8.8.8)
                    try
                    {
                        PingReply r = ping.Send("1.1.1.1", 1000);
                        if (r != null && r.Status == IPStatus.Success) return true;
                    }
                    catch { }

                    // 2) Immediate HTTP/HTTPS fallback for networks, mobile hotspots, VPNs or firewalls that block ICMP Ping!
                    if (ProbeHttpEndpoint("http://www.msftconnecttest.com/connecttest.txt", 2500)) return true;
                    if (ProbeHttpEndpoint("https://www.google.com/generate_204", 2500)) return true;

                    try
                    {
                        PingReply r2 = ping.Send("8.8.8.8", 1000);
                        if (r2 != null && r2.Status == IPStatus.Success) return true;
                    }
                    catch { }

                    if (sw.Elapsed.TotalSeconds >= timeoutSec) break;
                    Thread.Sleep(400);
                }
            }
            return false;
        }

        private static bool IsBcdBooleanEnabledValue(string rawVal)
        {
            if (string.IsNullOrWhiteSpace(rawVal)) return false;
            string v = rawVal.Trim().ToLowerInvariant();
            if (v == "no" || v == "off" || v == "false" || v == "0"
                || v == "لا" || v == "non" || v == "nein" || v == "нет"
                || v == "hayır" || v == "hayir" || v == "não" || v == "nao"
                || v == "nee" || v == "nei" || v == "nej" || v == "nie")
                return false;
            return true;
        }

        private static bool TryReadBcdBoolElementFromRegistry(string objectGuid, string elementHex, out bool enabled)
        {
            enabled = false;
            try
            {
                if (string.IsNullOrWhiteSpace(objectGuid)) return false;
                string g = objectGuid.Trim();
                if (!g.StartsWith("{")) g = "{" + g + "}";
                object raw = GetRegValue(@"HKLM:\BCD00000000\Objects\" + g + @"\Elements\" + elementHex, "Element");
                byte[] bytes = raw as byte[];
                if (bytes != null && bytes.Length > 0)
                {
                    enabled = (bytes[0] != 0);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool TryReadBcdStringElementFromRegistry(string objectGuid, string elementHex, out string value)
        {
            value = "";
            try
            {
                if (string.IsNullOrWhiteSpace(objectGuid)) return false;
                string g = objectGuid.Trim();
                if (!g.StartsWith("{")) g = "{" + g + "}";
                object raw = GetRegValue(@"HKLM:\BCD00000000\Objects\" + g + @"\Elements\" + elementHex, "Element");
                if (raw != null)
                {
                    value = raw.ToString().Trim();
                    return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// 100% language-independent check for BCD nointegritychecks (0x16000048), testsigning (0x16000049) & loadoptions (0x12000030).
        /// Works identically on English, Arabic, French, German, Russian, Turkish, etc. Windows!
        /// </summary>
        public static async Task<Tuple<bool, bool, bool>> ReadBcdBootFlagsAsync()
        {
            bool noIntegrity = false;
            bool testSigning = false;
            bool loadOptDisableIntegrity = false;
            try
            {
                ProcResult r = await RunProcessAsync(ResolveSystemTool("bcdedit.exe"), "/enum {current}", 12, null, null, true);
                string txt = r.StdOut ?? "";

                // 1) Try exact binary/string element read from live mounted HKLM:\BCD00000000 using current loader GUID (never localized!)
                string guid = null;
                Match gm = Regex.Match(txt, @"\{[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}\}");
                if (gm.Success) guid = gm.Value;
                else
                {
                    // Fallback: read default loader GUID from Windows Boot Manager object
                    object defObj = GetRegValue(@"HKLM:\BCD00000000\Objects\{9dea862c-5cdd-4e70-acc1-f32b344d4795}\Elements\23000003", "Element");
                    if (defObj != null) guid = defObj.ToString().Trim();
                }

                bool regFoundAny = false;
                if (!string.IsNullOrEmpty(guid))
                {
                    bool v1, v2;
                    string lo;
                    if (TryReadBcdBoolElementFromRegistry(guid, "16000048", out v1)) { noIntegrity = v1; regFoundAny = true; }
                    if (TryReadBcdBoolElementFromRegistry(guid, "16000049", out v2)) { testSigning = v2; regFoundAny = true; }
                    if (TryReadBcdStringElementFromRegistry(guid, "12000030", out lo))
                    {
                        if (lo.IndexOf("DISABLE_INTEGRITY_CHECKS", StringComparison.OrdinalIgnoreCase) >= 0)
                            loadOptDisableIntegrity = true;
                        regFoundAny = true;
                    }
                }

                // 2) Locale-safe bcdedit text fallback (matches key name + non-negative localized value like Yes/نعم/Oui/Ja/Да/Evet)
                if (!regFoundAny && !string.IsNullOrEmpty(txt))
                {
                    Match mNi = Regex.Match(txt, @"(?im)^\s*nointegritychecks\s+(\S+)");
                    if (mNi.Success && IsBcdBooleanEnabledValue(mNi.Groups[1].Value)) noIntegrity = true;
                    Match mTs = Regex.Match(txt, @"(?im)^\s*testsigning\s+(\S+)");
                    if (mTs.Success && IsBcdBooleanEnabledValue(mTs.Groups[1].Value)) testSigning = true;
                    Match mLo = Regex.Match(txt, @"(?im)^\s*loadoptions\s+(.+)$");
                    if (mLo.Success && mLo.Groups[1].Value.IndexOf("DISABLE_INTEGRITY_CHECKS", StringComparison.OrdinalIgnoreCase) >= 0)
                        loadOptDisableIntegrity = true;
                }
            }
            catch { }
            return Tuple.Create(noIntegrity, testSigning, loadOptDisableIntegrity);
        }

        private static Encoding GetBestOutputEncoding(string file)
        {
            string fn = "";
            try { fn = Path.GetFileName(file ?? "").ToLowerInvariant(); } catch { }
            if (fn == "powershell.exe" || fn == "pwsh.exe" || fn == "winget.exe")
                return Encoding.UTF8;
            try { return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); }
            catch { return Encoding.Default; }
        }

        public static Task<ProcResult> RunProcessAsync(
            string file,
            string args,
            int timeoutSec,
            AppLogger logger,
            string liveLabel,
            bool captureOutput)
        {
            return RunProcessAsync(file, args, timeoutSec, logger, liveLabel, captureOutput, null);
        }

        public static Task<ProcResult> RunProcessAsync(
            string file,
            string args,
            int timeoutSec,
            AppLogger logger,
            string liveLabel,
            bool captureOutput,
            string stdinText)
        {
            return Task.Run<ProcResult>(() =>
            {
                ProcResult res = new ProcResult { ExitCode = -1, StdOut = "", StdErr = "" };
                StringBuilder sbOut = new StringBuilder();
                StringBuilder sbErr = new StringBuilder();
                string savedStatus = logger != null ? logger.GetStatus() : "";

                string resolvedFile = ResolveSystemTool(file);
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = resolvedFile;
                psi.Arguments = args ?? "";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardInput = (stdinText != null);
                psi.RedirectStandardOutput = captureOutput;
                psi.RedirectStandardError = captureOutput;
                if (captureOutput)
                {
                    Encoding enc = GetBestOutputEncoding(resolvedFile);
                    psi.StandardOutputEncoding = enc;
                    psi.StandardErrorEncoding = enc;
                }

                try
                {
                    using (Process p = new Process())
                    {
                        p.StartInfo = psi;
                        if (captureOutput)
                        {
                            p.OutputDataReceived += (s, e) => { if (e.Data != null) sbOut.AppendLine(e.Data); };
                            p.ErrorDataReceived += (s, e) => { if (e.Data != null) sbErr.AppendLine(e.Data); };
                        }
                        p.Start();
                        if (captureOutput)
                        {
                            p.BeginOutputReadLine();
                            p.BeginErrorReadLine();
                        }
                        if (stdinText != null)
                        {
                            string payload = stdinText;
                            Task.Run(() =>
                            {
                                try
                                {
                                    p.StandardInput.Write(payload);
                                    p.StandardInput.Flush();
                                    p.StandardInput.Close();
                                }
                                catch { }
                            });
                        }

                        Stopwatch sw = Stopwatch.StartNew();
                        int lastSec = -1;
                        while (!p.HasExited)
                        {
                            Thread.Sleep(150);
                            int sec = (int)sw.Elapsed.TotalSeconds;
                            if (sec != lastSec)
                            {
                                lastSec = sec;
                                if (!string.IsNullOrEmpty(liveLabel) && logger != null)
                                {
                                    logger.SetStatus(string.Format(CultureInfo.InvariantCulture, "{0}  [{1:00}:{2:00}]", liveLabel, sec / 60, sec % 60));
                                }
                            }
                            if (sw.Elapsed.TotalSeconds > timeoutSec)
                            {
                                res.TimedOut = true;
                                try
                                {
                                    ProcessStartInfo tk = new ProcessStartInfo(ResolveSystemTool("taskkill.exe"), "/PID " + p.Id + " /T /F");
                                    tk.UseShellExecute = false;
                                    tk.CreateNoWindow = true;
                                    using (Process kp = Process.Start(tk)) { if (kp != null) kp.WaitForExit(4000); }
                                }
                                catch { }
                                break;
                            }
                        }

                        // Bounded WaitForExit prevents infinite deadlock when child daemons inherit stdout/stderr pipes
                        if (!res.TimedOut)
                        {
                            try { p.WaitForExit(2000); } catch { }
                        }
                        else
                        {
                            try { p.WaitForExit(3000); } catch { }
                        }
                        if (captureOutput)
                        {
                            try { p.CancelOutputRead(); } catch { }
                            try { p.CancelErrorRead(); } catch { }
                        }
                        try { res.ExitCode = ToUnsignedExitCode(p.ExitCode); } catch { res.ExitCode = -1; }
                    }
                }
                catch (Exception ex)
                {
                    res.ExitCode = -1;
                    sbErr.AppendLine(ex.Message);
                }

                if (logger != null && !string.IsNullOrEmpty(savedStatus))
                    logger.SetStatus(savedStatus);

                res.StdOut = sbOut.ToString();
                res.StdErr = sbErr.ToString();
                return res;
            });
        }

        public static Task<ProcResult> RunInteractiveProcessAsync(
            string file,
            string args,
            int timeoutSec,
            AppLogger logger,
            string liveLabel)
        {
            return Task.Run<ProcResult>(() =>
            {
                ProcResult res = new ProcResult { ExitCode = -1, StdOut = "", StdErr = "" };
                string savedStatus = logger != null ? logger.GetStatus() : "";
                string resolvedFile = ResolveSystemTool(file);
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = resolvedFile;
                    psi.Arguments = args ?? "";
                    psi.UseShellExecute = true;
                    psi.CreateNoWindow = false;
                    psi.WindowStyle = ProcessWindowStyle.Normal;
                    string workDir = null;
                    try { workDir = Path.GetDirectoryName(resolvedFile); } catch { }
                    if (!string.IsNullOrEmpty(workDir) && Directory.Exists(workDir))
                        psi.WorkingDirectory = workDir;

                    using (Process p = Process.Start(psi))
                    {
                        if (p == null)
                        {
                            res.ExitCode = 0;
                        }
                        else
                        {
                            Stopwatch sw = Stopwatch.StartNew();
                            int lastSec = -1;
                            while (!p.HasExited)
                            {
                                Thread.Sleep(250);
                                int sec = (int)sw.Elapsed.TotalSeconds;
                                if (sec != lastSec)
                                {
                                    lastSec = sec;
                                    if (!string.IsNullOrEmpty(liveLabel) && logger != null)
                                    {
                                        logger.SetStatus(string.Format(CultureInfo.InvariantCulture, "{0}  [{1:00}:{2:00}]", liveLabel, sec / 60, sec % 60));
                                    }
                                }
                                if (timeoutSec > 0 && sw.Elapsed.TotalSeconds > timeoutSec)
                                {
                                    res.TimedOut = true;
                                    break;
                                }
                            }
                            if (!res.TimedOut)
                            {
                                try { p.WaitForExit(2000); } catch { }
                                try { res.ExitCode = ToUnsignedExitCode(p.ExitCode); } catch { res.ExitCode = -1; }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    res.ExitCode = -1;
                    res.StdErr = ex.Message;
                }

                if (logger != null && !string.IsNullOrEmpty(savedStatus))
                    logger.SetStatus(savedStatus);
                return res;
            });
        }

        public static async Task<ProcResult> RunPowerShellAsync(string psScript, int timeoutSec, AppLogger logger, string liveLabel)
        {
            string psExe = ResolvePowerShellPath();
            string wrapped = "$ErrorActionPreference='Continue'; [Console]::OutputEncoding=[System.Text.Encoding]::UTF8;\r\n"
                           + (psScript ?? "")
                           + "\r\n";
            string tempScript = Path.Combine(Path.GetTempPath(), "ibogy_task_" + Guid.NewGuid().ToString("N") + ".ps1");
            try
            {
                File.WriteAllText(tempScript, wrapped, new UTF8Encoding(true));
                return await RunProcessAsync(psExe, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + tempScript + "\"", timeoutSec, logger, liveLabel, true, null);
            }
            finally
            {
                try { if (File.Exists(tempScript)) File.Delete(tempScript); } catch { }
            }
        }

        public static string GetWingetPath()
        {
            try
            {
                string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
                if (File.Exists(local)) return local;

                string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (string dir in pathEnv.Split(';'))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    string cand = Path.Combine(dir.Trim(), "winget.exe");
                    if (File.Exists(cand)) return cand;
                }

                // Registry AppxAllUserStore fallback (readable without TrustedInstaller ACL on WindowsApps!)
                try
                {
                    RegistryView view = Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default;
                    using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (RegistryKey apps = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Applications", false))
                    {
                        if (apps != null)
                        {
                            string[] names = apps.GetSubKeyNames();
                            Array.Sort(names, (a, b) => string.Compare(b, a, StringComparison.OrdinalIgnoreCase));
                            foreach (string sub in names)
                            {
                                if (sub.StartsWith("Microsoft.DesktopAppInstaller_", StringComparison.OrdinalIgnoreCase))
                                {
                                    using (RegistryKey sk = apps.OpenSubKey(sub, false))
                                    {
                                        string mp = sk != null ? Convert.ToString(sk.GetValue("Path") ?? "") : "";
                                        if (!string.IsNullOrEmpty(mp))
                                        {
                                            string pkgDir = Path.GetDirectoryName(mp);
                                            if (!string.IsNullOrEmpty(pkgDir))
                                            {
                                                string cand = Path.Combine(pkgDir, "winget.exe");
                                                if (File.Exists(cand)) return cand;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }
            catch { }
            return null;
        }
    }
}
