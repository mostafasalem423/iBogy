using System;
using System.Diagnostics;
using System.IO;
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

        public static long ToUnsignedExitCode(int code)
        {
            long c = code;
            if (c < 0) c += 4294967296L;
            return c;
        }

        public static string FormatSize(long bytes)
        {
            if (bytes >= 1073741824L) return string.Format("{0:N2} GB", bytes / 1073741824.0);
            if (bytes >= 1048576L) return string.Format("{0:N1} MB", bytes / 1048576.0);
            return string.Format("{0:N0} KB", bytes / 1024.0);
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

        public static bool WaitInternet(int timeoutSec)
        {
            Stopwatch sw = Stopwatch.StartNew();
            using (Ping ping = new Ping())
            {
                while (sw.Elapsed.TotalSeconds < timeoutSec)
                {
                    try
                    {
                        PingReply r = ping.Send("1.1.1.1", 1200);
                        if (r != null && r.Status == IPStatus.Success) return true;
                    }
                    catch { }
                    Thread.Sleep(400);
                }
            }
            return false;
        }

        public static Task<ProcResult> RunProcessAsync(
            string file,
            string args,
            int timeoutSec,
            AppLogger logger,
            string liveLabel,
            bool captureOutput)
        {
            return Task.Run<ProcResult>(() =>
            {
                ProcResult res = new ProcResult { ExitCode = -1, StdOut = "", StdErr = "" };
                StringBuilder sbOut = new StringBuilder();
                StringBuilder sbErr = new StringBuilder();
                string savedStatus = logger != null ? logger.GetStatus() : "";

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = file;
                psi.Arguments = args ?? "";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = captureOutput;
                psi.RedirectStandardError = captureOutput;
                if (captureOutput)
                {
                    psi.StandardOutputEncoding = Encoding.UTF8;
                    psi.StandardErrorEncoding = Encoding.UTF8;
                }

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
                                logger.SetStatus(string.Format("{0}  [{1:00}:{2:00}]", liveLabel, sec / 60, sec % 60));
                            }
                        }
                        if (sw.Elapsed.TotalSeconds > timeoutSec)
                        {
                            res.TimedOut = true;
                            try
                            {
                                ProcessStartInfo tk = new ProcessStartInfo("taskkill.exe", "/PID " + p.Id + " /T /F");
                                tk.UseShellExecute = false;
                                tk.CreateNoWindow = true;
                                using (Process kp = Process.Start(tk)) { if (kp != null) kp.WaitForExit(4000); }
                            }
                            catch { }
                            break;
                        }
                    }

                    try { p.WaitForExit(3000); } catch { }
                    try { res.ExitCode = ToUnsignedExitCode(p.ExitCode); } catch { res.ExitCode = -1; }
                }

                if (logger != null && !string.IsNullOrEmpty(savedStatus))
                    logger.SetStatus(savedStatus);

                res.StdOut = sbOut.ToString();
                res.StdErr = sbErr.ToString();
                return res;
            });
        }

        public static Task<ProcResult> RunPowerShellAsync(string psScript, int timeoutSec, AppLogger logger, string liveLabel)
        {
            string full = "$ErrorActionPreference='Continue'; [Console]::OutputEncoding=[System.Text.Encoding]::UTF8;\r\n" + psScript;
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(full));
            string args = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded;
            return RunProcessAsync("powershell.exe", args, timeoutSec, logger, liveLabel, true);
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

                string wa = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
                if (Directory.Exists(wa))
                {
                    foreach (string sub in Directory.GetDirectories(wa, "Microsoft.DesktopAppInstaller_*"))
                    {
                        string cand = Path.Combine(sub, "winget.exe");
                        if (File.Exists(cand)) return cand;
                    }
                }
            }
            catch { }
            return null;
        }
    }
}
