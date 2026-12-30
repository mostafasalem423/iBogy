// iBOGY Assist — Everyday Keyboard Fixer & Taskbar System/Net Monitor (iBogyAssist.exe) — v4.3.1
// GNU General Public License v3.0 (GPL-3.0)
// Copyright (C) 2026 Mostafa Salem (BOGY)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("iBOGY Assist — Smart Keyboard Fixer & Net Speed")]
[assembly: AssemblyDescription("Lightweight tray companion for iBOGY: Arabic (101) / English keyboard converter + transparent taskbar Internet speed monitor - by BOGY")]
[assembly: AssemblyConfiguration("Release")]
[assembly: AssemblyCompany("Mostafa Salem (BOGY)")]
[assembly: AssemblyProduct("iBOGY Assist")]
[assembly: AssemblyCopyright("Copyright (C) 2026 Mostafa Salem (BOGY) - GPL-3.0")]
[assembly: AssemblyTrademark("iBOGY")]
[assembly: ComVisible(false)]
[assembly: AssemblyVersion("4.3.1.0")]
[assembly: AssemblyFileVersion("4.3.1.0")]
[assembly: AssemblyInformationalVersion("4.3.1")]

namespace iBogyAssist
{
    internal static class AssistTheme
    {
        public static readonly Color Bg = Color.FromArgb(20, 23, 31);          // #14171F
        public static readonly Color Card = Color.FromArgb(28, 33, 45);        // #1C212D
        public static readonly Color CardBorder = Color.FromArgb(42, 49, 66);  // #2A3142
        public static readonly Color Input = Color.FromArgb(20, 24, 34);       // #141822
        public static readonly Color Text = Color.FromArgb(242, 244, 248);     // #F2F4F8
        public static readonly Color Muted = Color.FromArgb(155, 165, 184);    // #9BA5B8
        public static readonly Color Orange = Color.FromArgb(255, 102, 0);     // #FF6600
        public static readonly Color OrangeSoft = Color.FromArgb(255, 148, 77);
        public static readonly Color Teal = Color.FromArgb(14, 138, 138);      // #0E8A8A
        public static readonly Color Slate = Color.FromArgb(52, 59, 75);       // #343B4B
        public static readonly Color SlateBtn = Color.FromArgb(42, 49, 66);    // #2A3142
        public static readonly Color Green = Color.FromArgb(25, 111, 61);      // #196F3D
        public static readonly Color Red = Color.FromArgb(169, 50, 38);        // #A93226
        public static readonly Color GrayPill = Color.FromArgb(80, 86, 100);
        public static readonly Color Mint = Color.FromArgb(124, 204, 152);
    }

    internal static class AssistSettings
    {
        public const string Version = "4.3.1";
        public const string GitHubRepoUrl = "https://github.com/mostafasalem423/iBogy";
        public const string LogUploadUrl = "https://script.google.com/macros/s/AKfycbxQ2iq3-HJEpDz8C3zEyPkQostZsDqOCvLciK6_LJRDAT9TxTQGOHvsJ23cXqFjI4O5/exec";
        public const string LogUploadToken = "iBogy-Beta-2026";

        public static bool ShowNetMonitor = true;
        public static bool ShowHwMonitor = false;
        public static bool HwCustomMode = false;
        public static bool HwShowCpuUsage = true;
        public static bool HwShowCpuTemp = true;
        public static bool HwShowMemUsage = true;
        public static bool HwShowMemGb = true;
        public static bool HwShowDiskUsage = false;
        public static bool HwShowGpuUsage = false;
        public static bool HwShowGpuTemp = false;
        public static bool NetMonitorLeft = false;
        public static string NetThemeMode = "transparent"; // transparent | dark_pill | light_pill | orange_pill | glass_pill | teal_pill
        public static bool NetPillTheme
        {
            get { return !string.Equals((NetThemeMode ?? "transparent").Trim(), "transparent", StringComparison.OrdinalIgnoreCase); }
            set { NetThemeMode = value ? "dark_pill" : "transparent"; }
        }
        public static bool AutoUnit = false;
        public static bool AutoSwitchLang = true;
        public static bool ArabicUi = false; // Default: English (matches iBOGY)
        public static int HotkeyIndex = 0;
        public static string NetColorMode = "auto"; // auto | white | black | orange | cyan | green | gold | custom
        public static Color NetCustomColor = Color.FromArgb(245, 245, 245);
        public static float NetFontSize = 9.0f; // 7..14 pt
        public static double TestDpiScaleOverride = 0.0; // 0 = real system DPI; >0 used only for visual DPI testing

        public static string IniPath
        {
            get
            {
                try
                {
                    string dir = Path.GetDirectoryName(Application.ExecutablePath);
                    if (!string.IsNullOrEmpty(dir)) return Path.Combine(dir, "iBogyAssist.ini");
                }
                catch { }
                return "iBogyAssist.ini";
            }
        }

        public static string LegacyIniPath
        {
            get
            {
                try
                {
                    string dir = Path.GetDirectoryName(Application.ExecutablePath);
                    if (!string.IsNullOrEmpty(dir)) return Path.Combine(dir, "iBogyKeyFix.ini");
                }
                catch { }
                return "iBogyKeyFix.ini";
            }
        }

        public static bool DetectWin11CenteredTaskbar()
        {
            try
            {
                if (Environment.OSVersion.Version.Build < 22000) return false;
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", false))
                {
                    if (k == null) return true;
                    object v = k.GetValue("TaskbarAl", 1);
                    return Convert.ToInt32(v) != 0;
                }
            }
            catch { return false; }
        }

        private static bool TryReadAccentTaskbarColor(out Color accentColor)
        {
            accentColor = Color.Empty;
            try
            {
                using (RegistryKey p = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (p == null) return false;
                    object prev = p.GetValue("ColorPrevalence", 0);
                    if (Convert.ToInt32(prev) != 1) return false;
                }
                using (RegistryKey d = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM", false))
                {
                    if (d == null) return false;
                    object raw = d.GetValue("ColorizationColor", null);
                    if (raw == null) return false;
                    int argb = unchecked((int)Convert.ToUInt32(raw));
                    accentColor = Color.FromArgb(255, (argb >> 16) & 0xFF, (argb >> 8) & 0xFF, argb & 0xFF);
                    return true;
                }
            }
            catch { return false; }
        }

        public static bool IsLightTaskbar()
        {
            Color accent;
            if (TryReadAccentTaskbarColor(out accent))
            {
                double lum = (0.299 * accent.R) + (0.587 * accent.G) + (0.114 * accent.B);
                return lum >= 150.0;
            }
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (k == null) return false;
                    object v = k.GetValue("SystemUsesLightTheme", 0);
                    return Convert.ToInt32(v) == 1;
                }
            }
            catch { return false; }
        }

        public static Color GetTaskbarChromaKey()
        {
            Color accent;
            if (TryReadAccentTaskbarColor(out accent))
                return accent;
            return IsLightTaskbar() ? Color.FromArgb(243, 243, 243) : Color.FromArgb(32, 32, 32);
        }

        public static int ThemeModeToIndex(string mode)
        {
            string m = (mode ?? "transparent").Trim().ToLowerInvariant();
            if (m == "dark_pill") return 1;
            if (m == "light_pill") return 2;
            if (m == "orange_pill") return 3;
            if (m == "glass_pill") return 4;
            if (m == "teal_pill") return 5;
            return 0;
        }

        public static string IndexToThemeMode(int idx)
        {
            if (idx == 1) return "dark_pill";
            if (idx == 2) return "light_pill";
            if (idx == 3) return "orange_pill";
            if (idx == 4) return "glass_pill";
            if (idx == 5) return "teal_pill";
            return "transparent";
        }

        public static Color ResolveNetTextColor(bool isLightTaskbar)
        {
            string mode = (NetColorMode ?? "auto").Trim().ToLowerInvariant();
            if (mode == "white") return Color.FromArgb(255, 255, 255);
            if (mode == "black") return Color.FromArgb(20, 20, 24);
            if (mode == "orange") return Color.FromArgb(255, 118, 20);
            if (mode == "cyan") return Color.FromArgb(56, 189, 248);
            if (mode == "green") return Color.FromArgb(74, 222, 128);
            if (mode == "gold") return Color.FromArgb(250, 204, 21);
            if (mode == "custom") return Color.FromArgb(255, NetCustomColor.R, NetCustomColor.G, NetCustomColor.B);

            string theme = (NetThemeMode ?? "transparent").Trim().ToLowerInvariant();
            if (theme == "light_pill") return Color.FromArgb(20, 20, 24);
            if (theme == "dark_pill" || theme == "orange_pill" || theme == "teal_pill") return Color.FromArgb(255, 255, 255);
            if (theme == "glass_pill") return isLightTaskbar ? Color.FromArgb(20, 20, 24) : Color.FromArgb(255, 255, 255);

            Color accent;
            if (TryReadAccentTaskbarColor(out accent))
            {
                double lum = 0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B;
                return lum > 155 ? Color.FromArgb(20, 20, 24) : Color.FromArgb(255, 255, 255);
            }
            return isLightTaskbar ? Color.FromArgb(20, 20, 24) : Color.FromArgb(255, 255, 255);
        }

        public static int ColorModeToIndex(string mode)
        {
            string m = (mode ?? "auto").Trim().ToLowerInvariant();
            if (m == "white") return 1;
            if (m == "black") return 2;
            if (m == "orange") return 3;
            if (m == "cyan") return 4;
            if (m == "green") return 5;
            if (m == "gold") return 6;
            if (m == "custom") return 7;
            return 0;
        }

        public static string IndexToColorMode(int idx)
        {
            if (idx == 1) return "white";
            if (idx == 2) return "black";
            if (idx == 3) return "orange";
            if (idx == 4) return "cyan";
            if (idx == 5) return "green";
            if (idx == 6) return "gold";
            if (idx == 7) return "custom";
            return "auto";
        }

        public static void Load(out bool isFirstRun)
        {
            string target = IniPath;
            bool migrated = false;
            if (!File.Exists(target) && File.Exists(LegacyIniPath))
            {
                target = LegacyIniPath;
                migrated = true;
            }

            isFirstRun = !File.Exists(target);
            if (isFirstRun)
            {
                ShowNetMonitor = true;
                ShowHwMonitor = false;
                HwCustomMode = false;
                HwShowCpuUsage = true;
                HwShowCpuTemp = true;
                HwShowMemUsage = true;
                HwShowMemGb = true;
                HwShowDiskUsage = false;
                HwShowGpuUsage = false;
                HwShowGpuTemp = false;
                NetMonitorLeft = DetectWin11CenteredTaskbar();
                NetThemeMode = "transparent";
                AutoUnit = false;
                AutoSwitchLang = true;
                ArabicUi = false;
                HotkeyIndex = 0;
                NetColorMode = "auto";
                NetCustomColor = Color.FromArgb(245, 245, 245);
                NetFontSize = 9.0f;
                return;
            }

            bool hasExplicitTheme = false;
            bool legacyPill = false;
            try
            {
                foreach (string line in File.ReadAllLines(target, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    if (key == "ShowNetMonitor") ShowNetMonitor = (val == "1");
                    else if (key == "ShowHwMonitor") ShowHwMonitor = (val == "1");
                    else if (key == "HwCustomMode") HwCustomMode = (val == "1");
                    else if (key == "HwShowCpuUsage") HwShowCpuUsage = (val == "1");
                    else if (key == "HwShowCpuTemp") HwShowCpuTemp = (val == "1");
                    else if (key == "HwShowMemUsage") HwShowMemUsage = (val == "1");
                    else if (key == "HwShowMemGb") HwShowMemGb = (val == "1");
                    else if (key == "HwShowDiskUsage") HwShowDiskUsage = (val == "1");
                    else if (key == "HwShowGpuUsage") HwShowGpuUsage = (val == "1");
                    else if (key == "HwShowGpuTemp") HwShowGpuTemp = (val == "1");
                    else if (key == "NetMonitorLeft") NetMonitorLeft = (val == "1");
                    else if (key == "NetThemeMode") { hasExplicitTheme = true; NetThemeMode = string.IsNullOrWhiteSpace(val) ? "transparent" : val.Trim().ToLowerInvariant(); }
                    else if (key == "NetPillTheme") legacyPill = (val == "1");
                    else if (key == "AutoUnit") AutoUnit = (val == "1");
                    else if (key == "AutoSwitchLang") AutoSwitchLang = (val == "1");
                    else if (key == "Language") ArabicUi = val.Equals("ar", StringComparison.OrdinalIgnoreCase);
                    else if (key == "HotkeyIndex") { int h; if (int.TryParse(val, out h)) HotkeyIndex = h; }
                    else if (key == "NetColorMode") NetColorMode = string.IsNullOrWhiteSpace(val) ? "auto" : val.Trim().ToLowerInvariant();
                    else if (key == "NetCustomColor")
                    {
                        try { Color c = ColorTranslator.FromHtml(val); NetCustomColor = Color.FromArgb(255, c.R, c.G, c.B); } catch { }
                    }
                    else if (key == "NetFontSize")
                    {
                        float fs;
                        if (float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out fs))
                            NetFontSize = Math.Max(7.0f, Math.Min(14.0f, fs));
                    }
                }
                if (!hasExplicitTheme)
                    NetThemeMode = legacyPill ? "dark_pill" : "transparent";
                if (migrated) Save();
            }
            catch { }
        }

        public static void ResetHwItemsToAutoDefaults()
        {
            bool hasDgpu = HardwareMonitorEngine.HasDiscreteGpu;
            HwShowCpuUsage = true;
            HwShowCpuTemp = true;
            HwShowMemUsage = true;
            HwShowMemGb = true;
            HwShowDiskUsage = false;
            HwShowGpuUsage = hasDgpu;
            HwShowGpuTemp = hasDgpu;
        }

        public static void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("FirstRunInitialized=1");
                sb.AppendLine("ShowNetMonitor=" + (ShowNetMonitor ? "1" : "0"));
                sb.AppendLine("ShowHwMonitor=" + (ShowHwMonitor ? "1" : "0"));
                sb.AppendLine("HwCustomMode=" + (HwCustomMode ? "1" : "0"));
                sb.AppendLine("HwShowCpuUsage=" + (HwShowCpuUsage ? "1" : "0"));
                sb.AppendLine("HwShowCpuTemp=" + (HwShowCpuTemp ? "1" : "0"));
                sb.AppendLine("HwShowMemUsage=" + (HwShowMemUsage ? "1" : "0"));
                sb.AppendLine("HwShowMemGb=" + (HwShowMemGb ? "1" : "0"));
                sb.AppendLine("HwShowDiskUsage=" + (HwShowDiskUsage ? "1" : "0"));
                sb.AppendLine("HwShowGpuUsage=" + (HwShowGpuUsage ? "1" : "0"));
                sb.AppendLine("HwShowGpuTemp=" + (HwShowGpuTemp ? "1" : "0"));
                sb.AppendLine("NetMonitorLeft=" + (NetMonitorLeft ? "1" : "0"));
                sb.AppendLine("NetThemeMode=" + (string.IsNullOrWhiteSpace(NetThemeMode) ? "transparent" : NetThemeMode.Trim().ToLowerInvariant()));
                sb.AppendLine("NetPillTheme=" + (NetPillTheme ? "1" : "0"));
                sb.AppendLine("AutoUnit=" + (AutoUnit ? "1" : "0"));
                sb.AppendLine("AutoSwitchLang=" + (AutoSwitchLang ? "1" : "0"));
                sb.AppendLine("Language=" + (ArabicUi ? "ar" : "en"));
                sb.AppendLine("HotkeyIndex=" + HotkeyIndex);
                sb.AppendLine("NetColorMode=" + (string.IsNullOrWhiteSpace(NetColorMode) ? "auto" : NetColorMode));
                sb.AppendLine("NetCustomColor=" + ColorTranslator.ToHtml(Color.FromArgb(255, NetCustomColor.R, NetCustomColor.G, NetCustomColor.B)));
                sb.AppendLine("NetFontSize=" + NetFontSize.ToString("0.#", CultureInfo.InvariantCulture));
                File.WriteAllText(IniPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }
    }

    internal static class AssistDiagnostics
    {
        private static readonly List<string> _events = new List<string>();
        private static readonly object _sync = new object();

        public static void EnableModernTls()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
        }

        public static void RecordEvent(string line)
        {
            try
            {
                lock (_sync)
                {
                    string entry = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "] " + line;
                    _events.Add(entry);
                    if (_events.Count > 120) _events.RemoveAt(0);
                }
            }
            catch { }
        }

        public static void GetOsInfo(out string osTag, out string osBuild, out bool isLtsc)
        {
            osTag = "Windows";
            osBuild = Environment.OSVersion.Version.Build.ToString(CultureInfo.InvariantCulture);
            isLtsc = false;
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", false))
                {
                    if (k != null)
                    {
                        string prod = Convert.ToString(k.GetValue("ProductName", "Windows") ?? "Windows");
                        string cb = Convert.ToString(k.GetValue("CurrentBuildNumber", osBuild) ?? osBuild);
                        string ed = Convert.ToString(k.GetValue("EditionID", "") ?? "");
                        int b;
                        if (int.TryParse(cb, out b) && b > 0)
                        {
                            osBuild = cb;
                            bool win11 = b >= 22000;
                            isLtsc = Regex.IsMatch(prod, "LTSC|LTSB", RegexOptions.IgnoreCase) || Regex.IsMatch(ed, "EnterpriseS|IoTEnterpriseS", RegexOptions.IgnoreCase);
                            osTag = (win11 ? "Windows 11" : "Windows 10") + (isLtsc ? " LTSC" : "");
                        }
                    }
                }
            }
            catch { }
        }

        public static string GetAntivirusName()
        {
            string fallback = "Microsoft Defender Antivirus";
            try
            {
                EnumerationOptions opts = new EnumerationOptions { Timeout = TimeSpan.FromSeconds(3), ReturnImmediately = true, Rewindable = false };
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(
                    new ManagementScope(@"\\.\root\SecurityCenter2"),
                    new ObjectQuery("SELECT displayName, productState FROM AntiVirusProduct"), opts))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            string name = Convert.ToString(o["displayName"] ?? "").Trim();
                            if (string.IsNullOrEmpty(name)) continue;
                            if (name.IndexOf("Defender", StringComparison.OrdinalIgnoreCase) < 0)
                            {
                                uint state = 0;
                                try { state = Convert.ToUInt32(o["productState"]); } catch { }
                                if (((state >> 12) & 0xF) == 1) return name;
                            }
                            fallback = name;
                        }
                    }
                }
            }
            catch { }
            return fallback;
        }

        public static string SanitizeForPrivacy(string text)
        {
            return SharedPrivacy.SanitizeLogText(text);
        }

        public static string BuildSanitizedReport(string eventType, string userNote, string crashDetails, out string osTag, out string osBuild, out bool isLtsc, out string avName)
        {
            GetOsInfo(out osTag, out osBuild, out isLtsc);
            avName = GetAntivirusName();

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== iBOGY Assist Anonymous Technical Report ===");
            sb.AppendLine("App       : iBogyAssist");
            sb.AppendLine("Version   : " + AssistSettings.Version);
            sb.AppendLine("EventType : " + (string.IsNullOrWhiteSpace(eventType) ? "USER_REPORT" : eventType));
            sb.AppendLine("OS        : " + osTag + " (Build " + osBuild + ")");
            sb.AppendLine("Antivirus : " + avName);
            sb.AppendLine("Language  : " + (AssistSettings.ArabicUi ? "ar" : "en"));
            sb.AppendLine("NetMonitor: " + (AssistSettings.ShowNetMonitor ? "ON" : "OFF") + " | HwMon=" + (AssistSettings.ShowHwMonitor ? (AssistSettings.HwCustomMode ? "CUSTOM" : "AUTO") : "OFF") + " | Left=" + (AssistSettings.NetMonitorLeft ? "1" : "0") + " | AutoUnit=" + (AssistSettings.AutoUnit ? "1" : "0"));
            sb.AppendLine("Startup   : " + (AssistTrayWindow.IsStartupEnabled() ? "ON" : "OFF"));

            if (!string.IsNullOrWhiteSpace(userNote))
            {
                sb.AppendLine();
                sb.AppendLine("--- User Note ---");
                sb.AppendLine(userNote.Trim());
            }

            if (!string.IsNullOrWhiteSpace(crashDetails))
            {
                sb.AppendLine();
                sb.AppendLine("--- Error Details ---");
                sb.AppendLine(crashDetails.Trim());
            }

            lock (_sync)
            {
                if (_events.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("--- Recent Session Events ---");
                    foreach (string ev in _events) sb.AppendLine(ev);
                }
            }

            return SanitizeForPrivacy(sb.ToString());
        }

        public static async Task<bool> SendReportAsync(string eventType, string userNote, string crashDetails)
        {
            EnableModernTls();
            string osTag, osBuild, avName;
            bool isLtsc;
            string reportText = BuildSanitizedReport(eventType, userNote, crashDetails, out osTag, out osBuild, out isLtsc, out avName);
            if (reportText.Length > 180000) reportText = reportText.Substring(reportText.Length - 180000);

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["appToken"] = AssistSettings.LogUploadToken;
            payload["app"] = "iBogyAssist";
            payload["eventType"] = string.IsNullOrWhiteSpace(eventType) ? "USER_REPORT" : eventType;
            payload["version"] = "v" + AssistSettings.Version;
            payload["osTag"] = osTag;
            payload["osBuild"] = osBuild;
            payload["isLtsc"] = isLtsc;
            payload["antivirus"] = avName;
            payload["deviceType"] = "Desktop/Client";
            payload["pcModel"] = "Anonymous";
            payload["ramGb"] = 0;
            payload["summary"] = "iBogyAssist | " + (string.IsNullOrWhiteSpace(eventType) ? "USER_REPORT" : eventType) + " | AV=" + avName;
            payload["logText"] = reportText;

            string json = SharedPrivacy.SerializeCappedPayload(payload, "logText", 245000);

            using (HttpClientHandler handler = new HttpClientHandler { AllowAutoRedirect = true })
            using (HttpClient http = new HttpClient(handler))
            {
                http.Timeout = TimeSpan.FromSeconds(25);
                http.DefaultRequestHeaders.UserAgent.ParseAdd("iBogyAssist/" + AssistSettings.Version);
                using (StringContent content = new StringContent(json, Encoding.UTF8, "application/json"))
                using (HttpResponseMessage resp = await http.PostAsync(AssistSettings.LogUploadUrl, content))
                {
                    string body = await resp.Content.ReadAsStringAsync();
                    return resp.IsSuccessStatusCode && body != null && body.IndexOf("\"ok\":true", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
        }

        public class AssistUpdateInfo
        {
            public bool Success = false;
            public bool UpdateAvailable = false;
            public string LatestTag = "";
            public string RemoteSha256 = "";
            public string DownloadUrl = "";
            public string ReleasePageUrl = AssistSettings.GitHubRepoUrl + "/releases/latest";
        }

        public static string ComputeFileSha256(string filePath)
        {
            try
            {
                if (!File.Exists(filePath)) return "";
                using (SHA256 sha = SHA256.Create())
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

        public static bool HasPeHeader(string filePath)
        {
            try
            {
                using (FileStream fs = File.OpenRead(filePath))
                {
                    if (fs.Length < 20480) return false;
                    return fs.ReadByte() == 0x4D && fs.ReadByte() == 0x5A;
                }
            }
            catch { return false; }
        }

        private static string TryProbeLatestTagViaRedirect()
        {
            try
            {
                EnableModernTls();
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(AssistSettings.GitHubRepoUrl + "/releases/latest");
                req.Method = "GET";
                req.AllowAutoRedirect = false;
                req.Timeout = 10000;
                req.ReadWriteTimeout = 10000;
                req.UserAgent = "iBogyAssist/" + AssistSettings.Version;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    string loc = resp.Headers["Location"];
                    if (string.IsNullOrWhiteSpace(loc) && resp.ResponseUri != null) loc = resp.ResponseUri.AbsoluteUri;
                    if (!string.IsNullOrWhiteSpace(loc))
                    {
                        Match m = Regex.Match(loc, @"/releases/tag/([^/?#]+)", RegexOptions.IgnoreCase);
                        if (m.Success) return Uri.UnescapeDataString(m.Groups[1].Value.Trim());
                    }
                }
            }
            catch { }
            return "";
        }

        public static async Task<AssistUpdateInfo> CheckUpdateStatusAsync()
        {
            AssistUpdateInfo info = new AssistUpdateInfo();
            EnableModernTls();

            string latestTag = await Task.Run(() => TryProbeLatestTagViaRedirect());
            if (string.IsNullOrWhiteSpace(latestTag))
            {
                try { latestTag = await FetchLatestReleaseVersionAsync(); } catch { }
            }

            string remoteSha = "";
            string[] shaUrls = !string.IsNullOrWhiteSpace(latestTag)
                ? new string[]
                {
                    AssistSettings.GitHubRepoUrl + "/releases/latest/download/iBogyAssist.exe.sha256",
                    AssistSettings.GitHubRepoUrl + "/releases/download/" + Uri.EscapeDataString(latestTag) + "/iBogyAssist.exe.sha256"
                }
                : new string[]
                {
                    AssistSettings.GitHubRepoUrl + "/releases/latest/download/iBogyAssist.exe.sha256"
                };
            foreach (string shaUrl in shaUrls)
            {
                if (!string.IsNullOrWhiteSpace(remoteSha)) break;
                try
                {
                    using (HttpClientHandler handler = new HttpClientHandler { AllowAutoRedirect = true })
                    using (HttpClient http = new HttpClient(handler))
                    {
                        http.Timeout = TimeSpan.FromSeconds(8);
                        http.DefaultRequestHeaders.UserAgent.ParseAdd("iBogyAssist/" + AssistSettings.Version);
                        string txt = await http.GetStringAsync(shaUrl);
                        Match m = Regex.Match(txt ?? "", @"\b([0-9a-fA-F]{64})\b");
                        if (m.Success) remoteSha = m.Groups[1].Value.ToLowerInvariant();
                    }
                }
                catch { }
            }

            if (string.IsNullOrWhiteSpace(latestTag) && string.IsNullOrWhiteSpace(remoteSha))
                return info;

            string localSha = ComputeFileSha256(Application.ExecutablePath);
            bool newerVer = !string.IsNullOrWhiteSpace(latestTag) && IsVersionNewer(latestTag, AssistSettings.Version);
            bool remoteIsOlder = !string.IsNullOrWhiteSpace(latestTag) && IsVersionNewer(AssistSettings.Version, latestTag);
            bool sameTagNewerSha = !remoteIsOlder && !newerVer && !string.IsNullOrWhiteSpace(latestTag)
                && !string.IsNullOrWhiteSpace(remoteSha) && !string.IsNullOrWhiteSpace(localSha)
                && !string.Equals(remoteSha, localSha, StringComparison.OrdinalIgnoreCase);

            info.Success = true;
            info.LatestTag = string.IsNullOrWhiteSpace(latestTag) ? ("v" + AssistSettings.Version) : latestTag;
            info.RemoteSha256 = remoteSha;
            info.DownloadUrl = AssistSettings.GitHubRepoUrl + "/releases/latest/download/iBogyAssist.exe";
            info.ReleasePageUrl = AssistSettings.GitHubRepoUrl + "/releases/latest";
            // Fail closed: require official SHA-256 checksum before offering automatic install
            info.UpdateAvailable = !remoteIsOlder && !string.IsNullOrWhiteSpace(remoteSha) && (newerVer || sameTagNewerSha);
            return info;
        }

        public static async Task<bool> DownloadVerifiedUpdateAsync(string downloadUrl, string expectedSha256, string destPath)
        {
            EnableModernTls();
            string partPath = destPath + ".download";
            try
            {
                using (HttpClientHandler handler = new HttpClientHandler { AllowAutoRedirect = true })
                using (HttpClient http = new HttpClient(handler))
                {
                    http.Timeout = TimeSpan.FromSeconds(45);
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("iBogyAssist/" + AssistSettings.Version);
                    using (HttpResponseMessage resp = await http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead))
                    {
                        if (!resp.IsSuccessStatusCode) return false;
                        using (Stream src = await resp.Content.ReadAsStreamAsync())
                        using (FileStream fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            await src.CopyToAsync(fs);
                        }
                    }
                }

                FileInfo fi = new FileInfo(partPath);
                if (!fi.Exists || fi.Length < 20480 || !HasPeHeader(partPath))
                {
                    try { File.Delete(partPath); } catch { }
                    return false;
                }

                if (string.IsNullOrWhiteSpace(expectedSha256))
                {
                    try { File.Delete(partPath); } catch { }
                    return false;
                }
                string actual = ComputeFileSha256(partPath);
                if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(partPath); } catch { }
                    return false;
                }
                if (File.Exists(destPath)) File.Delete(destPath);
                File.Move(partPath, destPath);
                return true;
            }
            catch
            {
                try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
                try { if (File.Exists(destPath)) File.Delete(destPath); } catch { }
                return false;
            }
        }

        public static async Task<string> FetchLatestReleaseVersionAsync()
        {
            EnableModernTls();
            using (HttpClientHandler handler = new HttpClientHandler { AllowAutoRedirect = true })
            using (HttpClient http = new HttpClient(handler))
            {
                http.Timeout = TimeSpan.FromSeconds(12);
                http.DefaultRequestHeaders.UserAgent.ParseAdd("iBogyAssist/" + AssistSettings.Version);
                string json = await http.GetStringAsync("https://api.github.com/repos/mostafasalem423/iBogy/releases/latest");
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> map = ser.Deserialize<Dictionary<string, object>>(json);
                if (map != null && map.ContainsKey("tag_name"))
                    return Convert.ToString(map["tag_name"] ?? "").Trim();
            }
            return "";
        }

        public static bool IsVersionNewer(string remoteTag, string localVer)
        {
            try
            {
                string r = Regex.Replace(remoteTag ?? "", @"^[^\d]*", "");
                string l = Regex.Replace(localVer ?? "", @"^[^\d]*", "");
                string[] rp = r.Split('.');
                string[] lp = l.Split('.');
                int max = Math.Max(rp.Length, lp.Length);
                for (int i = 0; i < max; i++)
                {
                    int rv = 0, lv = 0;
                    if (i < rp.Length) int.TryParse(Regex.Replace(rp[i], @"\D.*", ""), out rv);
                    if (i < lp.Length) int.TryParse(Regex.Replace(lp[i], @"\D.*", ""), out lv);
                    if (rv > lv) return true;
                    if (rv < lv) return false;
                }
            }
            catch { }
            return false;
        }
    }

    internal static class DpiHelper
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);
        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        public static int GetSystemDpi()
        {
            try
            {
                IntPtr dc = GetDC(IntPtr.Zero);
                if (dc != IntPtr.Zero)
                {
                    try
                    {
                        int dpi = GetDeviceCaps(dc, 88); // LOGPIXELSX
                        if (dpi >= 72 && dpi <= 480) return dpi;
                    }
                    finally { ReleaseDC(IntPtr.Zero, dc); }
                }
            }
            catch { }
            return 96;
        }

        public static int GetDpiForHwnd(IntPtr hwnd)
        {
            if (AssistSettings.TestDpiScaleOverride > 0.25)
                return (int)Math.Round(96.0 * AssistSettings.TestDpiScaleOverride);
            try
            {
                if (hwnd != IntPtr.Zero)
                {
                    uint d = GetDpiForWindow(hwnd);
                    if (d >= 72 && d <= 480) return (int)d;
                }
            }
            catch { }
            return GetSystemDpi();
        }

        public static double GetScaleForHwnd(IntPtr hwnd)
        {
            return GetDpiForHwnd(hwnd) / 96.0;
        }

        public static float FontPt(float basePt)
        {
            if (AssistSettings.TestDpiScaleOverride > 0.25)
            {
                double sysScale = GetSystemDpi() / 96.0;
                if (sysScale < 0.5) sysScale = 1.0;
                return (float)(basePt * (AssistSettings.TestDpiScaleOverride / sysScale));
            }
            return basePt;
        }

        public static int Scale(int px, double scale)
        {
            return (int)Math.Round(px * scale);
        }

        public static void StyleDarkComboBox(ComboBox cmb, double scale)
        {
            cmb.FlatStyle = FlatStyle.Flat;
            cmb.DrawMode = DrawMode.OwnerDrawFixed;
            cmb.ItemHeight = Math.Max(18, Scale(20, scale));
            cmb.BackColor = AssistTheme.Input;
            cmb.ForeColor = AssistTheme.Text;
            cmb.DrawItem += (s, e) =>
            {
                if (e.Bounds.Width <= 0 || e.Bounds.Height <= 0) return;
                bool isEditBox = (e.State & DrawItemState.ComboBoxEdit) != 0;
                bool isSel = !isEditBox && (e.State & DrawItemState.Selected) != 0;
                Color bg = isSel ? AssistTheme.Orange : AssistTheme.Input;
                Color fg = isSel ? Color.White : AssistTheme.Text;
                using (SolidBrush br = new SolidBrush(bg)) e.Graphics.FillRectangle(br, e.Bounds);
                if (e.Index >= 0 && e.Index < cmb.Items.Count)
                {
                    string txt = Convert.ToString(cmb.Items[e.Index]) ?? "";
                    Rectangle tr = new Rectangle(e.Bounds.X + 4, e.Bounds.Y, Math.Max(1, e.Bounds.Width - 8), e.Bounds.Height);
                    TextFormatFlags fl = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
                    TextRenderer.DrawText(e.Graphics, txt, cmb.Font, tr, fg, fl);
                }
                if (isEditBox)
                {
                    using (Pen pen = new Pen(AssistTheme.CardBorder, 1))
                        e.Graphics.DrawRectangle(pen, 0, 0, Math.Max(1, e.Bounds.Width - 1), Math.Max(1, e.Bounds.Height - 1));
                }
            };
        }
    }

    internal sealed class AssistReportDialog : Form
    {
        private readonly bool _ar;
        private readonly string _eventType;
        private readonly string _crashDetails;
        private readonly TextBox _txtNote;
        private readonly Button _btnSend, _btnPreview, _btnCancel;
        private readonly Label _lblFeedback;
        private readonly double _scale;

        private int S(int v) { return DpiHelper.Scale(v, _scale); }

        public AssistReportDialog(string eventType, string crashDetails, bool arabic)
        {
            _ar = arabic;
            _eventType = string.IsNullOrWhiteSpace(eventType) ? "USER_REPORT" : eventType;
            _crashDetails = crashDetails ?? "";
            _scale = DpiHelper.GetScaleForHwnd(IntPtr.Zero);

            AutoScaleMode = AutoScaleMode.None;
            Text = _ar ? "إبلاغ عن مشكلة — iBOGY Assist" : "Report a Problem — iBOGY Assist";
            ClientSize = new Size(S(468), S(326));
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = AssistTheme.Bg;
            ForeColor = AssistTheme.Text;
            Font = new Font("Segoe UI", DpiHelper.FontPt(9.0f));

            Controls.Add(new Panel { Location = new Point(0, 0), Size = new Size(S(468), S(4)), BackColor = AssistTheme.Orange });

            RightToLeft rtl = _ar ? RightToLeft.Yes : RightToLeft.No;
            ContentAlignment align = _ar ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;

            Controls.Add(new Label
            {
                UseMnemonic = false,
                Location = new Point(S(20), S(18)), Size = new Size(S(428), S(28)),
                RightToLeft = rtl, TextAlign = align,
                Font = new Font("Segoe UI Semibold", DpiHelper.FontPt(11.0f), FontStyle.Bold),
                ForeColor = AssistTheme.Text,
                Text = _ar
                    ? (_eventType == "CRASH" ? "حدث خطأ غير متوقع في iBOGY Assist" : "إرسال تقرير فني مجهول")
                    : (_eventType == "CRASH" ? "iBOGY Assist ran into an unexpected error" : "Send an Anonymous Technical Report")
            });

            Panel privacyCard = new Panel { Location = new Point(S(20), S(54)), Size = new Size(S(428), S(68)), BackColor = AssistTheme.Card };
            privacyCard.Paint += (s, e) => { using (Pen pen = new Pen(AssistTheme.CardBorder)) e.Graphics.DrawRectangle(pen, 0, 0, privacyCard.Width - 1, privacyCard.Height - 1); };
            privacyCard.Controls.Add(new Label
            {
                UseMnemonic = false,
                Location = new Point(S(12), S(6)), Size = new Size(S(404), S(56)),
                RightToLeft = rtl, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = AssistTheme.Mint, Font = new Font("Segoe UI", DpiHelper.FontPt(8.5f)),
                Text = _ar
                    ? "تقرير مجهول 100%: يرسل فقط رقم الإصدار ونسخة الويندوز واسم برنامج الحماية وتفاصيل الخطأ التقنية. لا يتم إرسال أي ملفات شخصية أو أسماء أو عناوين IP."
                    : "100% Anonymous: sends ONLY app version, Windows version, antivirus name, and technical error details. Zero personal files, usernames, emails, or IPs."
            });
            Controls.Add(privacyCard);

            Controls.Add(new Label
            {
                UseMnemonic = false,
                Location = new Point(S(20), S(130)), Size = new Size(S(428), S(22)),
                RightToLeft = rtl, TextAlign = align,
                ForeColor = AssistTheme.Muted, Font = new Font("Segoe UI", DpiHelper.FontPt(8.8f)),
                Text = _ar ? "اشرح باختصار ماذا حدث (اختياري):" : "What happened? (Optional):"
            });

            _txtNote = new TextBox
            {
                Location = new Point(S(20), S(156)), Size = new Size(S(428), S(74)),
                Multiline = true, ScrollBars = ScrollBars.Vertical,
                BackColor = AssistTheme.Input, ForeColor = AssistTheme.Text,
                BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", DpiHelper.FontPt(9.4f)),
                RightToLeft = rtl
            };
            Controls.Add(_txtNote);

            _lblFeedback = new Label
            {
                UseMnemonic = false,
                Location = new Point(S(20), S(238)), Size = new Size(S(428), S(24)),
                RightToLeft = rtl, TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = AssistTheme.Muted, Font = new Font("Segoe UI", DpiHelper.FontPt(8.6f)),
                Text = ""
            };
            Controls.Add(_lblFeedback);

            _btnPreview = MakeBtn(_ar ? "معاينة التقرير" : "Preview Report", 20, 270, 134, AssistTheme.SlateBtn);
            _btnSend = MakeBtn(_ar ? "إرسال التقرير" : "Send Report", 164, 270, 174, AssistTheme.Orange);
            _btnSend.Font = new Font("Segoe UI Semibold", DpiHelper.FontPt(9.2f), FontStyle.Bold);
            _btnCancel = MakeBtn(_ar ? "لا شكراً" : "Not Now", 348, 270, 100, AssistTheme.Slate);

            _btnPreview.Click += async (s, e) => await ShowPreviewAsync();
            _btnSend.Click += async (s, e) => await DoSendAsync();
            _btnCancel.Click += (s, e) => Close();
        }

        private Button MakeBtn(string text, int x, int y, int w, Color bg)
        {
            Button b = new Button
            {
                Text = text, UseMnemonic = false, Location = new Point(S(x), S(y)), Size = new Size(S(w), S(38)),
                FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", DpiHelper.FontPt(8.9f)), Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.EnabledChanged += (s, e) => b.Invalidate();
            b.Paint += (s, e) =>
            {
                if (b.Enabled) return;
                Color fill = Color.FromArgb(40, 44, 54);
                Color bdr = Color.FromArgb(62, 68, 82);
                Color txt = Color.FromArgb(154, 162, 178);
                using (SolidBrush br = new SolidBrush(fill)) e.Graphics.FillRectangle(br, b.ClientRectangle);
                using (Pen pen = new Pen(bdr, 1)) e.Graphics.DrawRectangle(pen, 0, 0, b.Width - 1, b.Height - 1);
                TextFormatFlags fl = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
                if (_ar) fl |= TextFormatFlags.RightToLeft;
                TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, txt, fl);
            };
            Controls.Add(b);
            return b;
        }

        private async Task ShowPreviewAsync()
        {
            _btnPreview.Enabled = false;
            string noteSnap = _txtNote.Text;
            string text = await Task.Run(() =>
            {
                string osTag, osBuild, avName;
                bool isLtsc;
                return AssistDiagnostics.BuildSanitizedReport(_eventType, noteSnap, _crashDetails, out osTag, out osBuild, out isLtsc, out avName);
            });
            if (IsDisposed || Disposing) return;
            _btnPreview.Enabled = true;

            using (Form pf = new Form())
            {
                pf.AutoScaleMode = AutoScaleMode.None;
                pf.Text = _ar ? "معاينة التقرير الذي سيتم إرساله" : "Exact Report Preview";
                pf.ClientSize = new Size(S(560), S(420));
                pf.StartPosition = FormStartPosition.CenterParent;
                pf.BackColor = AssistTheme.Bg;
                pf.ForeColor = AssistTheme.Text;
                TextBox tb = new TextBox
                {
                    Location = new Point(S(12), S(12)), Size = new Size(S(536), S(356)),
                    Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
                    BackColor = AssistTheme.Input, ForeColor = AssistTheme.Text,
                    Font = new Font("Consolas", DpiHelper.FontPt(9.0f)), Text = text, WordWrap = false
                };
                Button ok = new Button
                {
                    Text = _ar ? "إغلاق المعاينة" : "Close Preview",
                    UseMnemonic = false,
                    Location = new Point(S(408), S(376)), Size = new Size(S(140), S(32)),
                    FlatStyle = FlatStyle.Flat, BackColor = AssistTheme.Slate, ForeColor = Color.White,
                    Font = new Font("Segoe UI Semibold", DpiHelper.FontPt(8.8f))
                };
                ok.FlatAppearance.BorderSize = 0;
                ok.Click += (s2, e2) => pf.Close();
                pf.Controls.Add(tb);
                pf.Controls.Add(ok);
                pf.ShowDialog(this);
            }
        }

        private async Task DoSendAsync()
        {
            _btnSend.Enabled = false;
            _btnPreview.Enabled = false;
            _btnCancel.Enabled = false;
            _lblFeedback.ForeColor = AssistTheme.Muted;
            _lblFeedback.Text = _ar ? "جارٍ الإرسال..." : "Sending anonymous report...";

            try
            {
                bool ok = await AssistDiagnostics.SendReportAsync(_eventType, _txtNote.Text, _crashDetails);
                if (IsDisposed || Disposing) return;
                if (ok)
                {
                    _lblFeedback.ForeColor = AssistTheme.Mint;
                    _lblFeedback.Text = _ar ? "تم إرسال التقرير بنجاح. شكراً لمساعدتك!" : "Report sent successfully. Thank you!";
                    await Task.Delay(1200);
                    if (!IsDisposed && !Disposing) Close();
                }
                else
                {
                    _lblFeedback.ForeColor = Color.FromArgb(255, 130, 120);
                    _lblFeedback.Text = _ar ? "تعذّر الإرسال الآن. تأكد من الإنترنت." : "Could not send right now. Check connection.";
                }
            }
            catch
            {
                _lblFeedback.ForeColor = Color.FromArgb(255, 130, 120);
                _lblFeedback.Text = _ar ? "تعذّر الإرسال الآن. تأكد من الإنترنت." : "Could not send right now. Check connection.";
            }
            finally
            {
                if (!IsDisposed)
                {
                    _btnSend.Enabled = true;
                    _btnPreview.Enabled = true;
                    _btnCancel.Enabled = true;
                }
            }
        }
    }

}
