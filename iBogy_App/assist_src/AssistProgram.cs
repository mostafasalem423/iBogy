// iBOGY Assist — Everyday Keyboard Fixer & Taskbar System/Net Monitor (iBogyAssist.exe) — v4.2.6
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
[assembly: AssemblyVersion("4.2.6.0")]
[assembly: AssemblyFileVersion("4.2.6.0")]
[assembly: AssemblyInformationalVersion("4.2.6")]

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
        public const string Version = "4.2.6";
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

        private static readonly string[] GenericWordsNotMasked = new string[]
        {
            "user", "users", "admin", "administrator", "default", "public", "owner",
            "pc", "desktop", "laptop", "windows", "win10", "win11", "home", "office", "system", "local"
        };

        private static string MaskTokenSafe(string text, string token, string replacement)
        {
            if (string.IsNullOrWhiteSpace(token) || token.Length < 2) return text;
            string clean = token.Trim();
            for (int i = 0; i < GenericWordsNotMasked.Length; i++)
                if (string.Equals(clean, GenericWordsNotMasked[i], StringComparison.OrdinalIgnoreCase)) return text;
            return Regex.Replace(text, @"(?<![A-Za-z0-9_])" + Regex.Escape(clean) + @"(?![A-Za-z0-9_])", replacement, RegexOptions.IgnoreCase);
        }

        public static string SanitizeForPrivacy(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            try
            {
                text = Regex.Replace(text, @"\\Users\\(?!(?:Public|Default|Default User|All Users)(?:\\|$))[^\\\/\r\n""'<>|]+", @"\Users\[USER]", RegexOptions.IgnoreCase);
                try
                {
                    string prof = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    string leaf = !string.IsNullOrWhiteSpace(prof) ? Path.GetFileName(prof.TrimEnd('\\', '/')) : "";
                    if (!string.IsNullOrWhiteSpace(leaf) && leaf.Length >= 3) text = MaskTokenSafe(text, leaf, "[USER]");
                }
                catch { }
                text = MaskTokenSafe(text, Environment.UserName, "[USER]");
                text = MaskTokenSafe(text, Environment.MachineName, "[PC]");
                text = Regex.Replace(text, @"\b(?:10(?:\.\d{1,3}){3}|192\.168(?:\.\d{1,3}){2}|172\.(?:1[6-9]|2\d|3[01])(?:\.\d{1,3}){2}|169\.254(?:\.\d{1,3}){2})\b", "[IP]");
                text = Regex.Replace(text, @"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b", "[EMAIL]");
            }
            catch { }
            return text;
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

            JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 500000 };
            string json = ser.Serialize(payload);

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
            string shaUrl = AssistSettings.GitHubRepoUrl + "/releases/latest/download/iBogyAssist.exe.sha256";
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
            info.UpdateAvailable = !remoteIsOlder && (newerVer || sameTagNewerSha);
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

                if (!string.IsNullOrWhiteSpace(expectedSha256))
                {
                    string actual = ComputeFileSha256(partPath);
                    if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(partPath); } catch { }
                        return false;
                    }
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
        private static string GetUser32DpiError() { return ""; }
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

    public static class SpeedFormatter
    {
        // Exact 4-character dynamic precision matching TrafficMonitor format
        public static string FormatSpeed(double bytesPerSec, bool autoUnit)
        {
            if (bytesPerSec < 0 || double.IsNaN(bytesPerSec) || double.IsInfinity(bytesPerSec))
                bytesPerSec = 0;

            double kb = bytesPerSec / 1024.0;
            double val;
            string unit;
            if (!autoUnit || kb < 1024.0)
            {
                val = kb;
                unit = "KB/s";
            }
            else
            {
                val = kb / 1024.0;
                unit = "MB/s";
            }

            string num;
            if (val < 9.995)
                num = val.ToString("0.00", CultureInfo.InvariantCulture);
            else if (val < 99.95)
                num = val.ToString("0.0", CultureInfo.InvariantCulture);
            else
                num = Math.Round(val).ToString("0", CultureInfo.InvariantCulture);

            return num + " " + unit;
        }
    }

    public static class Arabic101Converter
    {
        private static readonly Dictionary<char, string> EnToAr = new Dictionary<char, string>();
        private static readonly Dictionary<char, string> EnShiftHamzaToAr = new Dictionary<char, string>();
        private static readonly Dictionary<char, string> EnShiftSymbolToAr = new Dictionary<char, string>();
        private static readonly Dictionary<char, char> ArToEn = new Dictionary<char, char>();

        static Arabic101Converter()
        {
            EnToAr['`'] = "ذ";
            EnToAr['q'] = "ض"; EnToAr['w'] = "ص"; EnToAr['e'] = "ث"; EnToAr['r'] = "ق";
            EnToAr['t'] = "ف"; EnToAr['y'] = "غ"; EnToAr['u'] = "ع"; EnToAr['i'] = "ه";
            EnToAr['o'] = "خ"; EnToAr['p'] = "ح"; EnToAr['['] = "ج"; EnToAr[']'] = "د";

            EnToAr['a'] = "ش"; EnToAr['s'] = "س"; EnToAr['d'] = "ي"; EnToAr['f'] = "ب";
            EnToAr['g'] = "ل"; EnToAr['h'] = "ا"; EnToAr['j'] = "ت"; EnToAr['k'] = "ن";
            EnToAr['l'] = "م"; EnToAr[';'] = "ك"; EnToAr['\''] = "ط";

            EnToAr['z'] = "ئ"; EnToAr['x'] = "ء"; EnToAr['c'] = "ؤ"; EnToAr['v'] = "ر";
            EnToAr['b'] = "لا"; EnToAr['n'] = "ى"; EnToAr['m'] = "ة";
            EnToAr[','] = "و"; EnToAr['.'] = "ز"; EnToAr['/'] = "ظ";

            EnShiftHamzaToAr['H'] = "أ";
            EnShiftHamzaToAr['Y'] = "إ";
            EnShiftHamzaToAr['N'] = "آ";
            EnShiftHamzaToAr['G'] = "لأ";
            EnShiftHamzaToAr['T'] = "لإ";
            EnShiftHamzaToAr['B'] = "لآ";

            EnShiftSymbolToAr['~'] = "ّ";
            EnShiftSymbolToAr['?'] = "؟";
            EnShiftSymbolToAr['<'] = ",";
            EnShiftSymbolToAr['>'] = ".";
            EnShiftSymbolToAr['{'] = "<";
            EnShiftSymbolToAr['}'] = ">";
            EnShiftSymbolToAr['K'] = "،";
            EnShiftSymbolToAr['P'] = "؛";
            EnShiftSymbolToAr['L'] = "/";
            EnShiftSymbolToAr['D'] = "]";
            EnShiftSymbolToAr['F'] = "[";
            EnShiftSymbolToAr['C'] = "}";
            EnShiftSymbolToAr['V'] = "{";
            EnShiftSymbolToAr['J'] = "ـ";
            EnShiftSymbolToAr['I'] = "÷";
            EnShiftSymbolToAr['O'] = "×";
            EnShiftSymbolToAr['Q'] = "َ";
            EnShiftSymbolToAr['W'] = "ً";
            EnShiftSymbolToAr['E'] = "ُ";
            EnShiftSymbolToAr['R'] = "ٌ";
            EnShiftSymbolToAr['A'] = "ِ";
            EnShiftSymbolToAr['S'] = "ٍ";
            EnShiftSymbolToAr['X'] = "ْ";

            ArToEn['ذ'] = '`';
            ArToEn['ض'] = 'q'; ArToEn['ص'] = 'w'; ArToEn['ث'] = 'e'; ArToEn['ق'] = 'r';
            ArToEn['ف'] = 't'; ArToEn['غ'] = 'y'; ArToEn['ع'] = 'u'; ArToEn['ه'] = 'i';
            ArToEn['خ'] = 'o'; ArToEn['ح'] = 'p'; ArToEn['ج'] = '['; ArToEn['د'] = ']';

            ArToEn['ش'] = 'a'; ArToEn['س'] = 's'; ArToEn['ي'] = 'd'; ArToEn['ب'] = 'f';
            ArToEn['ل'] = 'g'; ArToEn['ا'] = 'h'; ArToEn['ت'] = 'j'; ArToEn['ن'] = 'k';
            ArToEn['م'] = 'l'; ArToEn['ك'] = ';'; ArToEn['ط'] = '\'';

            ArToEn['ئ'] = 'z'; ArToEn['ء'] = 'x'; ArToEn['ؤ'] = 'c'; ArToEn['ر'] = 'v';
            ArToEn['ى'] = 'n'; ArToEn['ة'] = 'm'; ArToEn['و'] = ','; ArToEn['ز'] = '.';
            ArToEn['ظ'] = '/';

            ArToEn['أ'] = 'H'; ArToEn['إ'] = 'Y'; ArToEn['آ'] = 'N';
            ArToEn['؟'] = '?'; ArToEn['،'] = 'K'; ArToEn['؛'] = 'P'; ArToEn['ـ'] = 'J';
            ArToEn['َ'] = 'Q'; ArToEn['ً'] = 'W'; ArToEn['ُ'] = 'E'; ArToEn['ٌ'] = 'R';
            ArToEn['ِ'] = 'A'; ArToEn['ٍ'] = 'S'; ArToEn['ْ'] = 'X'; ArToEn['ّ'] = '~';
            ArToEn['÷'] = 'I'; ArToEn['×'] = 'O';
        }

        public static string ConvertSmart(string input, out bool convertedToArabic)
        {
            convertedToArabic = false;
            if (string.IsNullOrEmpty(input)) return input;

            int arCount = 0, enCount = 0;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if ((c >= '\u0600' && c <= '\u06FF') || (c >= '\uFE70' && c <= '\uFEFF')) arCount++;
                else if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) enCount++;
            }

            if (arCount == 0 && enCount == 0)
            {
                for (int i = 0; i < input.Length; i++)
                    if (EnToAr.ContainsKey(input[i])) enCount++;
            }

            if (arCount > enCount)
            {
                convertedToArabic = false;
                return ConvertArabicToEnglish(input);
            }
            convertedToArabic = true;
            return ConvertEnglishToArabic(input);
        }

        public static string ConvertEnglishToArabic(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;
            int upper = 0, totalLetters = 0;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c >= 'A' && c <= 'Z') { upper++; totalLetters++; }
                else if (c >= 'a' && c <= 'z') { totalLetters++; }
            }
            bool capsLock = (totalLetters >= 2 && (upper * 100 / totalLetters) >= 60);

            StringBuilder sb = new StringBuilder(input.Length * 2);
            bool atWordStart = true;

            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (char.IsWhiteSpace(c)) { sb.Append(c); atWordStart = true; continue; }

                if (capsLock && c >= 'A' && c <= 'Z')
                {
                    string mapped;
                    if (EnToAr.TryGetValue(char.ToLowerInvariant(c), out mapped)) { sb.Append(mapped); atWordStart = false; continue; }
                }
                string hamza;
                if (!capsLock && EnShiftHamzaToAr.TryGetValue(c, out hamza)) { sb.Append(hamza); atWordStart = false; continue; }
                if (!capsLock && atWordStart && c >= 'A' && c <= 'Z')
                {
                    string mappedLow;
                    if (EnToAr.TryGetValue(char.ToLowerInvariant(c), out mappedLow)) { sb.Append(mappedLow); atWordStart = false; continue; }
                }
                string sym;
                if (!capsLock && EnShiftSymbolToAr.TryGetValue(c, out sym)) { sb.Append(sym); atWordStart = false; continue; }
                string std;
                if (EnToAr.TryGetValue(c, out std)) { sb.Append(std); atWordStart = false; continue; }
                if (c >= 'A' && c <= 'Z')
                {
                    string fb;
                    if (EnToAr.TryGetValue(char.ToLowerInvariant(c), out fb)) { sb.Append(fb); atWordStart = false; continue; }
                }
                sb.Append(c);
                atWordStart = false;
            }
            return sb.ToString();
        }

        public static string ConvertArabicToEnglish(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;
            StringBuilder sb = new StringBuilder(input.Length);

            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c == 'ل' && i + 1 < input.Length)
                {
                    char next = input[i + 1];
                    if (next == 'ا') { sb.Append('b'); i++; continue; }
                    if (next == 'آ') { sb.Append('B'); i++; continue; }
                    if (next == 'أ') { sb.Append('G'); i++; continue; }
                    if (next == 'إ') { sb.Append('T'); i++; continue; }
                }
                char en;
                if (ArToEn.TryGetValue(c, out en)) { sb.Append(en); continue; }
                sb.Append(c);
            }
            return sb.ToString();
        }
    }

    internal sealed class HardwareSnapshot
    {
        public int CpuPercent;
        public int MemPercent;
        public double MemUsedGb;
        public int DiskPercent;
        public int GpuPercent = -1;
        public int CpuTempC = -1;
        public int GpuTempC = -1;
    }

    internal static class HardwareMonitorEngine
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME { public uint dwLowDateTime; public uint dwHighDateTime; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLPMLogDataOutput
        {
            public int size;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
            public int[] sensors;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NVMLUtilization { public uint gpu; public uint memory; }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr AdlAllocDelegate(int size);

        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "ADL2_Main_Control_Create")]
        private static extern int ADL2_Main_Control_Create(AdlAllocDelegate cb, int enumConnectedAdapters, out IntPtr context);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "ADL2_New_QueryPMLogData_Get")]
        private static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int adapterIndex, ref ADLPMLogDataOutput output);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "ADL2_OverdriveN_Temperature_Get")]
        private static extern int ADL2_OverdriveN_Temperature_Get(IntPtr context, int adapterIndex, int tempType, out int tempMilliC);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlInit_v2")]
        private static extern int nvmlInit_v2();
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
        private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetTemperature")]
        private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint temp);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetUtilizationRates")]
        private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NVMLUtilization util);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2PmLogDelegate(IntPtr context, int adapterIndex, ref ADLPMLogDataOutput output);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2TempDelegate(IntPtr context, int adapterIndex, int tempType, out int tempMilliC);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlGetTempDelegate(IntPtr device, int sensorType, out uint temp);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlGetUtilDelegate(IntPtr device, out NVMLUtilization util);

        // Keep callback pinned so GC never collects it while atiadlxx.dll holds a reference
        private static readonly AdlAllocDelegate _adlAllocCb = sz => Marshal.AllocHGlobal(sz);
        private static bool _vendorInitDone = false;
        private static readonly object _initLock = new object();

        private static IntPtr _adlCtx = IntPtr.Zero;
        private static Adl2PmLogDelegate _adlPmLog;
        private static Adl2TempDelegate _adlTemp;
        private static int _adlAdapterIdx = 0;

        private static IntPtr _nvmlDev = IntPtr.Zero;
        private static NvmlGetTempDelegate _nvmlTemp;
        private static NvmlGetUtilDelegate _nvmlUtil;

        private static ulong _prevIdle, _prevKernel, _prevUser;
        private static bool _hasCpuPrev = false;

        private static volatile int _bgGpuPct = -1;
        private static volatile int _bgCpuTempC = -1;
        private static volatile int _bgDiskPct = 0;
        private static volatile bool _bgLoopRunning = false;
        private static volatile bool _diskLoopRunning = false;
        private static readonly object _bgLock = new object();
        private static readonly object _diskLock = new object();
        private static int _discreteGpuState = -1;

        public static bool HasDiscreteGpu
        {
            get
            {
                EnsureVendorApisInitialized();
                if (_nvmlDev != IntPtr.Zero) return true;
                if (_discreteGpuState >= 0) return _discreteGpuState == 1;
                bool found = false;
                try
                {
                    ManagementScope scope = new ManagementScope(@"root\cimv2");
                    scope.Options.Timeout = TimeSpan.FromSeconds(3);
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT Name, AdapterRAM FROM Win32_VideoController")))
                    {
                        s.Options.Timeout = TimeSpan.FromSeconds(3);
                        foreach (ManagementObject mo in s.Get())
                        {
                            using (mo)
                            {
                                string name = Convert.ToString(mo["Name"] ?? "").Trim();
                                if (string.IsNullOrEmpty(name)) continue;
                                if (Regex.IsMatch(name, @"(^AMD Radeon\(TM\) Graphics$|UHD Graphics|HD Graphics|Iris\(R\)\s+Xe|Microsoft Basic)", RegexOptions.IgnoreCase))
                                    continue;
                                if (Regex.IsMatch(name, @"(NVIDIA|GeForce|\bRTX\b|\bGTX\b|Quadro|Intel\(R\)\s+Arc\s+[AB]\d|Radeon\s+RX\b|Radeon\s+Pro\b|Radeon\s+VII|FirePro)", RegexOptions.IgnoreCase))
                                {
                                    found = true;
                                    break;
                                }
                            }
                        }
                    }
                }
                catch { }
                _discreteGpuState = found ? 1 : 0;
                return found;
            }
        }

        private static ulong ToU64(FILETIME ft) { return ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime; }

        private static void EnsureVendorApisInitialized()
        {
            if (_vendorInitDone) return;
            lock (_initLock)
            {
                if (_vendorInitDone) return;
                _vendorInitDone = true;

                // AMD ADL2 (direct DllImport — zero LoadLibrary/GetProcAddress)
                try
                {
                    IntPtr ctx;
                    if (ADL2_Main_Control_Create(_adlAllocCb, 1, out ctx) == 0 && ctx != IntPtr.Zero)
                    {
                        _adlCtx = ctx;
                        _adlPmLog = ADL2_New_QueryPMLogData_Get;
                        _adlTemp = ADL2_OverdriveN_Temperature_Get;
                        for (int idx = 0; idx < 6; idx++)
                        {
                            int t = 0;
                            try
                            {
                                if (_adlTemp(_adlCtx, idx, 1, out t) == 0 && t > 10000)
                                { _adlAdapterIdx = idx; break; }
                            }
                            catch { }
                            try
                            {
                                ADLPMLogDataOutput probe = new ADLPMLogDataOutput { sensors = new int[512] };
                                probe.size = Marshal.SizeOf(typeof(ADLPMLogDataOutput));
                                if (_adlPmLog(_adlCtx, idx, ref probe) == 0)
                                { _adlAdapterIdx = idx; break; }
                            }
                            catch { }
                        }
                    }
                }
                catch { }

                // NVIDIA NVML (direct DllImport — zero LoadLibrary/GetProcAddress)
                try
                {
                    IntPtr dev;
                    if (nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out dev) == 0 && dev != IntPtr.Zero)
                    {
                        _nvmlDev = dev;
                        _nvmlTemp = nvmlDeviceGetTemperature;
                        _nvmlUtil = nvmlDeviceGetUtilizationRates;
                    }
                }
                catch { }
            }
        }

        private static void EnsureBackgroundFallbackLoop(bool needGpuPct, bool needCpuTemp)
        {
            if (!needGpuPct && !needCpuTemp) return;
            lock (_bgLock)
            {
                if (_bgLoopRunning) return;
                _bgLoopRunning = true;
            }
            Task.Run(() =>
            {
                try
                {
                    while (AssistSettings.ShowHwMonitor)
                    {
                        if (needGpuPct)
                        {
                            try
                            {
                                PerformanceCounterCategory cat = new PerformanceCounterCategory("GPU Engine");
                                string[] names = cat.GetInstanceNames();
                                double sum = 0;
                                foreach (string inst in names)
                                {
                                    if (inst.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0) continue;
                                    try
                                    {
                                        using (PerformanceCounter pc = new PerformanceCounter("GPU Engine", "Utilization Percentage", inst, true))
                                            sum += pc.NextValue();
                                    }
                                    catch { }
                                }
                                _bgGpuPct = Math.Max(0, Math.Min(100, (int)Math.Round(sum)));
                            }
                            catch { }
                        }

                        if (needCpuTemp)
                        {
                            try
                            {
                                int best = -1;
                                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\cimv2", "SELECT HighPrecisionTemperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation"))
                                {
                                    foreach (ManagementObject mo in s.Get())
                                    {
                                        double raw = Convert.ToDouble(mo["HighPrecisionTemperature"] ?? 0);
                                        if (raw <= 2000) continue;
                                        double c = (raw / 10.0) - 273.15;
                                        if (c >= 26.0 && c <= 115.0 && Math.Abs(c - 16.85) > 0.5)
                                        {
                                            int ic = (int)Math.Round(c);
                                            if (ic > best) best = ic;
                                        }
                                    }
                                }
                                if (best > 0) _bgCpuTempC = best;
                            }
                            catch { }
                        }

                        Thread.Sleep(2000);
                    }
                }
                finally
                {
                    lock (_bgLock) { _bgLoopRunning = false; }
                }
            });
        }

        private static void EnsureDiskMonitorLoop()
        {
            if (!AssistSettings.ShowNetMonitor || !AssistSettings.ShowHwMonitor) return;
            lock (_diskLock)
            {
                if (_diskLoopRunning) return;
                _diskLoopRunning = true;
            }
            Task.Run(() =>
            {
                PerformanceCounter diskPc = null;
                bool useWmiFallback = false;
                try
                {
                    try
                    {
                        diskPc = new PerformanceCounter("PhysicalDisk", "% Idle Time", "_Total", true);
                        diskPc.NextValue(); // prime baseline
                    }
                    catch
                    {
                        useWmiFallback = true;
                        try { if (diskPc != null) { diskPc.Dispose(); diskPc = null; } } catch { }
                    }

                    while (AssistSettings.ShowNetMonitor && AssistSettings.ShowHwMonitor)
                    {
                        if (!useWmiFallback && diskPc != null)
                        {
                            try
                            {
                                float idle = diskPc.NextValue();
                                _bgDiskPct = Math.Max(0, Math.Min(100, (int)Math.Round(100.0 - idle)));
                            }
                            catch
                            {
                                useWmiFallback = true;
                                try { diskPc.Dispose(); diskPc = null; } catch { }
                            }
                            Thread.Sleep(1000);
                        }
                        else
                        {
                            try
                            {
                                using (ManagementObjectSearcher s = new ManagementObjectSearcher(
                                    @"root\cimv2",
                                    "SELECT PercentIdleTime FROM Win32_PerfFormattedData_PerfDisk_PhysicalDisk WHERE Name='_Total'"))
                                {
                                    foreach (ManagementObject mo in s.Get())
                                    {
                                        using (mo)
                                        {
                                            double idle = Convert.ToDouble(mo["PercentIdleTime"] ?? 100);
                                            _bgDiskPct = Math.Max(0, Math.Min(100, (int)Math.Round(100.0 - idle)));
                                            break;
                                        }
                                    }
                                }
                            }
                            catch { }
                            Thread.Sleep(2000);
                        }
                    }
                }
                finally
                {
                    try { if (diskPc != null) diskPc.Dispose(); } catch { }
                    lock (_diskLock) { _diskLoopRunning = false; }
                }
            });
        }

        public static HardwareSnapshot Sample()
        {
            HardwareSnapshot snap = new HardwareSnapshot();
            EnsureVendorApisInitialized();
            if (AssistSettings.ShowNetMonitor && AssistSettings.ShowHwMonitor)
                EnsureDiskMonitorLoop();
            snap.DiskPercent = _bgDiskPct;

            // 1. CPU % via GetSystemTimes
            try
            {
                FILETIME idle, kernel, user;
                if (GetSystemTimes(out idle, out kernel, out user))
                {
                    ulong i = ToU64(idle), k = ToU64(kernel), u = ToU64(user);
                    if (_hasCpuPrev)
                    {
                        ulong di = i >= _prevIdle ? i - _prevIdle : 0;
                        ulong dk = k >= _prevKernel ? k - _prevKernel : 0;
                        ulong du = u >= _prevUser ? u - _prevUser : 0;
                        ulong total = dk + du;
                        if (total > 0)
                        {
                            double busy = (double)(total - Math.Min(total, di)) * 100.0 / total;
                            snap.CpuPercent = Math.Max(0, Math.Min(100, (int)Math.Round(busy)));
                        }
                    }
                    _prevIdle = i; _prevKernel = k; _prevUser = u; _hasCpuPrev = true;
                }
            }
            catch { }

            // 2. RAM % & Used GB via GlobalMemoryStatusEx
            try
            {
                MEMORYSTATUSEX ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                if (GlobalMemoryStatusEx(ref ms))
                {
                    snap.MemPercent = (int)ms.dwMemoryLoad;
                    double used = (ms.ullTotalPhys >= ms.ullAvailPhys ? (ms.ullTotalPhys - ms.ullAvailPhys) : 0) / 1073741824.0;
                    snap.MemUsedGb = used;
                }
            }
            catch { }

            // 3. AMD ADL2 (CPU temp, GPU temp, GPU usage on AMD Ryzen/Radeon)
            if (_adlCtx != IntPtr.Zero)
            {
                try
                {
                    if (_adlPmLog != null)
                    {
                        ADLPMLogDataOutput pm = new ADLPMLogDataOutput { sensors = new int[512] };
                        pm.size = Marshal.SizeOf(typeof(ADLPMLogDataOutput));
                        if (_adlPmLog(_adlCtx, _adlAdapterIdx, ref pm) == 0 && pm.sensors != null)
                        {
                            // sensor[32] = CPU Temp, sensor[28] = GPU Edge Temp, sensor[17] = GPU GFX Activity %
                            if (pm.sensors[32 * 2] != 0)
                            {
                                int ct = pm.sensors[32 * 2 + 1];
                                if (ct >= 15 && ct <= 120) snap.CpuTempC = ct;
                            }
                            if (pm.sensors[28 * 2] != 0)
                            {
                                int gt = pm.sensors[28 * 2 + 1];
                                if (gt >= 15 && gt <= 120) snap.GpuTempC = gt;
                            }
                            if (pm.sensors[17 * 2] != 0)
                            {
                                int gu = pm.sensors[17 * 2 + 1];
                                if (gu >= 0 && gu <= 100) snap.GpuPercent = gu;
                            }
                        }
                    }
                    if (snap.GpuTempC < 0 && _adlTemp != null)
                    {
                        int t = 0;
                        if (_adlTemp(_adlCtx, _adlAdapterIdx, 1, out t) == 0)
                        {
                            int tc = t / 1000;
                            if (tc >= 15 && tc <= 120) snap.GpuTempC = tc;
                        }
                    }
                }
                catch { }
            }

            // 4. NVIDIA NVML (discrete GPU temp & usage)
            if (_nvmlDev != IntPtr.Zero)
            {
                try
                {
                    if (snap.GpuTempC < 0 && _nvmlTemp != null)
                    {
                        uint nt = 0;
                        if (_nvmlTemp(_nvmlDev, 0, out nt) == 0 && nt >= 15 && nt <= 120)
                            snap.GpuTempC = (int)nt;
                    }
                    if (snap.GpuPercent < 0 && _nvmlUtil != null)
                    {
                        NVMLUtilization nu;
                        if (_nvmlUtil(_nvmlDev, out nu) == 0 && nu.gpu <= 100)
                            snap.GpuPercent = (int)nu.gpu;
                    }
                }
                catch { }
            }

            // 5. Universal WDDM GPU Engine % & ACPI ThermalZone fallbacks (background thread)
            bool needBgGpu = snap.GpuPercent < 0;
            bool needBgCpuT = snap.CpuTempC < 0;
            if (needBgGpu || needBgCpuT)
            {
                EnsureBackgroundFallbackLoop(needBgGpu, needBgCpuT);
                if (needBgGpu && _bgGpuPct >= 0) snap.GpuPercent = _bgGpuPct;
                if (needBgCpuT && _bgCpuTempC > 0) snap.CpuTempC = _bgCpuTempC;
            }
            return snap;
        }
    }

    internal sealed class TaskbarNetSpeedForm : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MIB_IF_ROW2
        {
            public ulong InterfaceLuid;
            public uint InterfaceIndex;
            public Guid InterfaceGuid;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)]
            public string Alias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)]
            public string Description;
            public uint PhysicalAddressLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] PhysicalAddress;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] PermanentPhysicalAddress;
            public uint Mtu;
            public uint Type;
            public int TunnelType;
            public int MediaType;
            public int PhysicalMediumType;
            public int AccessType;
            public int DirectionType;
            public byte InterfaceAndOperStatusFlags;
            public int OperStatus;
            public int AdminStatus;
            public int MediaConnectState;
            public Guid NetworkGuid;
            public int ConnectionType;
            public ulong TransmitLinkSpeed;
            public ulong ReceiveLinkSpeed;
            public ulong InOctets;
            public ulong InUcastPkts;
            public ulong InNUcastPkts;
            public ulong InDiscards;
            public ulong InErrors;
            public ulong InUnknownProtos;
            public ulong InUcastOctets;
            public ulong InMulticastOctets;
            public ulong InBroadcastOctets;
            public ulong OutOctets;
            public ulong OutUcastPkts;
            public ulong OutNUcastPkts;
            public ulong OutDiscards;
            public ulong OutErrors;
            public ulong OutUcastOctets;
            public ulong OutMulticastOctets;
            public ulong OutBroadcastOctets;
            public ulong OutQLen;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT lpRect);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);
        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        [DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
        private static long GetWindowLongPtrSafe(IntPtr hWnd, int nIndex)
        {
            return IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex).ToInt64() : GetWindowLong32(hWnd, nIndex);
        }
        private static void SetWindowLongPtrSafe(IntPtr hWnd, int nIndex, long val)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(hWnd, nIndex, new IntPtr(val));
            else SetWindowLong32(hWnd, nIndex, unchecked((int)val));
        }
        private void EnsurePopupNoClipSiblingsStyle()
        {
            if (!IsHandleCreated) return;
            try
            {
                long st = GetWindowLongPtrSafe(Handle, -16 /* GWL_STYLE */);
                const long WS_CLIPSIBLINGS = 0x04000000L;
                const long WS_POPUP = 0x80000000L;
                if ((st & WS_CLIPSIBLINGS) != 0 || (st & WS_POPUP) == 0)
                    SetWindowLongPtrSafe(Handle, -16, (st & ~WS_CLIPSIBLINGS) | WS_POPUP);
            }
            catch { }
        }
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, ref GDI_SIZE psize, IntPtr hdcSrc, ref GDI_POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);
        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("user32.dll")]
        private static extern int FillRect(IntPtr hDC, ref RECT lprc, IntPtr hbr);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int DrawTextW(IntPtr hDC, string lpchText, int cchText, ref RECT lprc, uint format);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);
        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFontIndirectW(ref LOGFONTW lplf);
        [DllImport("gdi32.dll")]
        private static extern int SetBkMode(IntPtr hdc, int mode);
        [DllImport("gdi32.dll")]
        private static extern uint SetTextColor(IntPtr hdc, uint color);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateSolidBrush(uint color);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetTextExtentPoint32W(IntPtr hdc, string lpString, int c, out GDI_SIZE lpSize);
        [DllImport("gdi32.dll")]
        private static extern uint GetPixel(IntPtr hdc, int x, int y);
        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);
        [DllImport("iphlpapi.dll")]
        private static extern int GetIfTable2(out IntPtr Table);
        [DllImport("iphlpapi.dll")]
        private static extern void FreeMibTable(IntPtr Memory);

        [StructLayout(LayoutKind.Sequential)]
        private struct GDI_POINT { public int x, y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct GDI_SIZE { public int cx, cy; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct LOGFONTW
        {
            public int lfHeight;
            public int lfWidth;
            public int lfEscapement;
            public int lfOrientation;
            public int lfWeight;
            public byte lfItalic;
            public byte lfUnderline;
            public byte lfStrikeOut;
            public byte lfCharSet;
            public byte lfOutPrecision;
            public byte lfClipPrecision;
            public byte lfQuality;
            public byte lfPitchAndFamily;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string lfFaceName;
        }

        internal struct CellPair
        {
            public string LabelTop, ValTop, SampleTop;
            public string LabelBot, ValBot, SampleBot;
            public bool AlertTop, AlertBot;
            public int LabelW, ValueW, ColW;
        }

        internal static readonly Color BrandAlertOrange = Color.FromArgb(255, 102, 0);

        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint ULW_ALPHA = 0x00000002;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;
        private const uint GA_PARENT = 1;
        private const uint DT_LEFT = 0x0000;
        private const uint DT_VCENTER = 0x0004;
        private const uint DT_SINGLELINE = 0x0020;
        private const uint DT_NOCLIP = 0x0100;
        private const uint DT_NOPREFIX = 0x0800;
        private const int TRANSPARENT = 1;
        private static readonly IntPtr HWND_TOP = IntPtr.Zero;

        private readonly ContextMenuStrip _menu;
        private readonly ToolTip _tip;
        private readonly System.Windows.Forms.Timer _timer;
        private readonly System.Windows.Forms.Timer _posTimer;
        private readonly System.Windows.Forms.Timer _initAttachTimer;
        private readonly Action _onOpenSettings;
        private IntPtr _hFont = IntPtr.Zero;
        private float _appliedFontSize = -1f;
        private int _appliedDpi = 96;
        private readonly Stopwatch _sw;
        private readonly UserPreferenceChangedEventHandler _prefHandler;

        private Color _surfaceColor;
        private Color _textColor;
        private bool _isLightBar = false;
        private DateTime _lastTaskMgrLaunchUtc = DateTime.MinValue;
        private string _upVal = "0.00 KB/s";
        private string _downVal = "0.00 KB/s";
        private HardwareSnapshot _hwSnap = new HardwareSnapshot();
        private readonly List<CellPair> _cols = new List<CellPair>();
        private int _measuredRowH = 16;

        private bool _hasPrev = false;
        private ulong _prevSent = 0;
        private ulong _prevRecv = 0;
        private ulong _sessionSent = 0;
        private ulong _sessionRecv = 0;
        private string _activeAdapter = "Network";
        private int _lastClientX = int.MinValue;
        private int _lastClientY = int.MinValue;
        private int _lastW = int.MinValue;
        private int _lastH = int.MinValue;
        private int _lastNotifyLeft = int.MinValue;
        private int _themeTick = 0;
        private int _disk100Streak = 0;
        private string _cachedTipText = "";
        private string _lastTipText = "";

        public TaskbarNetSpeedForm(ContextMenuStrip menu, Action onOpenSettings)
        {
            _menu = menu;
            _onOpenSettings = onOpenSettings;
            _appliedDpi = DpiHelper.GetSystemDpi();
            _sw = new Stopwatch();

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(104, 32);
            DoubleBuffered = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque, true);

            RebuildGdiFont(true);
            UpdateThemeColors();
            RebuildColumnsAndSize(false);

            _prefHandler = (s, e) =>
            {
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                        BeginInvoke(new Action(ApplyAppearance));
                }
                catch { }
            };
            SystemEvents.UserPreferenceChanged += _prefHandler;

            MouseUp += (s, e) =>
            {
                if (e.Button == MouseButtons.Right && _menu != null)
                    _menu.Show(Cursor.Position);
                else if (e.Button == MouseButtons.Middle)
                {
                    if ((DateTime.UtcNow - _lastTaskMgrLaunchUtc).TotalMilliseconds >= 400)
                    {
                        _lastTaskMgrLaunchUtc = DateTime.UtcNow;
                        try { Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true }); } catch { }
                    }
                }
            };
            MouseDoubleClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left && _onOpenSettings != null)
                    _onOpenSettings();
            };

            _tip = new ToolTip { AutoPopDelay = 8000, InitialDelay = 250 };
            MouseEnter += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_cachedTipText) && _cachedTipText != _lastTipText)
                {
                    _lastTipText = _cachedTipText;
                    _tip.SetToolTip(this, _cachedTipText);
                }
            };

            _timer = new System.Windows.Forms.Timer { Interval = 1000 };
            _timer.Tick += (s, e) => UpdateSample();

            // Fast 250ms TrayNotifyWnd tracker so widget snaps instantly when mic/tray icons appear!
            _posTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _posTimer.Tick += (s, e) => FastTrackTaskbar();

            _initAttachTimer = new System.Windows.Forms.Timer { Interval = 150 };
            _initAttachTimer.Tick += (s, e) =>
            {
                _initAttachTimer.Stop();
                if (AssistSettings.ShowNetMonitor && !IsDisposed)
                {
                    AttachAndPositionOnTaskbar(true);
                    RenderLayeredWindow();
                }
            };

            ulong initSent, initRecv;
            SampleCounters(out initSent, out initRecv, out _activeAdapter);
            _prevSent = initSent;
            _prevRecv = initRecv;
            _hasPrev = true;
            _sw.Restart();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // CRITICAL for Windows 11 22H2–26H2: exact TrafficMonitor IDD_TASK_BAR_DIALOG style!
                // WinForms FormBorderStyle.None adds WS_CLIPSIBLINGS, which lets DesktopWindowContentBridge (1920x48) clip 100% of our pixels!
                unchecked { cp.Style = (int)0x80000000u; } // WS_POPUP without WS_CLIPSIBLINGS
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)MA_NOACTIVATE;
                return;
            }
            base.WndProc(ref m);
        }

        private int TaskbarDpi(int px96)
        {
            return (int)Math.Round(px96 * (_appliedDpi / 96.0));
        }

        private void RebuildGdiFont(bool force)
        {
            float targetSize = Math.Max(7.0f, Math.Min(14.0f, AssistSettings.NetFontSize));
            IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
            int curDpi = DpiHelper.GetDpiForHwnd(trayWnd != IntPtr.Zero ? trayWnd : IntPtr.Zero);
            if (!force && _hFont != IntPtr.Zero && Math.Abs(targetSize - _appliedFontSize) < 0.05f && curDpi == _appliedDpi)
                return;

            _appliedFontSize = targetSize;
            _appliedDpi = curDpi;

            int lfHeight = -(int)Math.Round(targetSize * curDpi / 72.0);
            LOGFONTW lf = new LOGFONTW
            {
                lfHeight = lfHeight,
                lfWeight = 400,
                lfCharSet = 1, // DEFAULT_CHARSET
                lfQuality = 4, // ANTIALIASED_QUALITY (crisp grayscale AA on transparent ULW_ALPHA with zero rainbow fringing!)
                lfFaceName = "Segoe UI"
            };
            IntPtr newFont = CreateFontIndirectW(ref lf);
            if (newFont != IntPtr.Zero)
            {
                IntPtr old = _hFont;
                _hFont = newFont;
                if (old != IntPtr.Zero) DeleteObject(old);
            }
        }

        internal IntPtr LastHwnd { get; private set; }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            LastHwnd = Handle;
            // CRITICAL for Windows 11 22H2–26H2 DWM: SetParent to Shell_TrayWnd BEFORE first Show() or UpdateLayeredWindow()!
            // Otherwise DWM locks the surface as a top-level window and draws 0 pixels after reparenting!
            EnsurePopupNoClipSiblingsStyle();
            IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
            if (trayWnd != IntPtr.Zero)
            {
                SetParent(Handle, trayWnd);
                EnsurePopupNoClipSiblingsStyle();
            }
            RebuildColumnsAndSize(false);
            if (trayWnd != IntPtr.Zero)
                RenderLayeredWindow();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e) { }

        private static GraphicsPath CreateRoundedRectPath(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Min(Math.Min(rect.Width, rect.Height), Math.Max(1f, radius * 2f));
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void GetPillThemeColors(string themeMode, bool lightTaskbar, out bool hasPill, out Color fill, out Color border)
        {
            string t = (themeMode ?? "transparent").Trim().ToLowerInvariant();
            hasPill = true;
            if (t == "dark_pill")
            {
                fill = Color.FromArgb(242, 22, 26, 36);
                border = Color.FromArgb(255, 62, 71, 92);
            }
            else if (t == "light_pill")
            {
                fill = Color.FromArgb(245, 242, 244, 249);
                border = Color.FromArgb(255, 191, 200, 216);
            }
            else if (t == "orange_pill")
            {
                fill = Color.FromArgb(245, 24, 27, 34);
                border = Color.FromArgb(255, 255, 102, 0);
            }
            else if (t == "glass_pill")
            {
                fill = lightTaskbar ? Color.FromArgb(178, 244, 246, 252) : Color.FromArgb(178, 20, 24, 34);
                border = lightTaskbar ? Color.FromArgb(210, 195, 204, 220) : Color.FromArgb(210, 74, 84, 108);
            }
            else if (t == "teal_pill")
            {
                fill = Color.FromArgb(245, 18, 34, 38);
                border = Color.FromArgb(255, 20, 150, 160);
            }
            else
            {
                hasPill = false;
                fill = Color.Empty;
                border = Color.Empty;
            }
        }

        private void DrawColumnsToDc(IntPtr hdc, int w, int h, bool maskPass)
        {
            int halfH = h / 2;
            int x = AssistSettings.NetPillTheme ? TaskbarDpi(8) : TaskbarDpi(4);
            int gap = TaskbarDpi(8);
            uint fl = DT_LEFT | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX | DT_NOCLIP;
            uint normColRef = maskPass ? 0x00FFFFFFu : ToColorRef(_textColor);
            uint alertColRef = maskPass ? 0x00FFFFFFu : ToColorRef(BrandAlertOrange);

            for (int i = 0; i < _cols.Count; i++)
            {
                CellPair c = _cols[i];
                if (string.IsNullOrEmpty(c.LabelBot))
                {
                    RECT rLblMid = new RECT { Left = x, Top = 0, Right = x + c.LabelW + 2, Bottom = h };
                    RECT rValMid = new RECT { Left = x + c.LabelW, Top = 0, Right = x + c.ColW + 4, Bottom = h };
                    SetTextColor(hdc, normColRef);
                    DrawTextW(hdc, c.LabelTop, c.LabelTop.Length, ref rLblMid, fl);
                    SetTextColor(hdc, c.AlertTop ? alertColRef : normColRef);
                    DrawTextW(hdc, c.ValTop, c.ValTop.Length, ref rValMid, fl);
                }
                else
                {
                    RECT rLblTop = new RECT { Left = x, Top = 0, Right = x + c.LabelW + 2, Bottom = halfH };
                    RECT rValTop = new RECT { Left = x + c.LabelW, Top = 0, Right = x + c.ColW + 4, Bottom = halfH };
                    SetTextColor(hdc, normColRef);
                    DrawTextW(hdc, c.LabelTop, c.LabelTop.Length, ref rLblTop, fl);
                    SetTextColor(hdc, c.AlertTop ? alertColRef : normColRef);
                    DrawTextW(hdc, c.ValTop, c.ValTop.Length, ref rValTop, fl);

                    RECT rLblBot = new RECT { Left = x, Top = halfH, Right = x + c.LabelW + 2, Bottom = h };
                    RECT rValBot = new RECT { Left = x + c.LabelW, Top = halfH, Right = x + c.ColW + 4, Bottom = h };
                    SetTextColor(hdc, normColRef);
                    DrawTextW(hdc, c.LabelBot, c.LabelBot.Length, ref rLblBot, fl);
                    SetTextColor(hdc, c.AlertBot ? alertColRef : normColRef);
                    DrawTextW(hdc, c.ValBot, c.ValBot.Length, ref rValBot, fl);
                }
                x += c.ColW + gap;
            }
        }

        private byte[] ComposePremultipliedPixels(int w, int h)
        {
            // 1. Render anti-aliased capsule background (if any) on a 32-bit ARGB canvas
            bool hasPill; Color pillFill, pillBorder;
            GetPillThemeColors(AssistSettings.NetThemeMode, _isLightBar, out hasPill, out pillFill, out pillBorder);

            byte[] bgPixels = new byte[w * h * 4];
            if (hasPill)
            {
                using (Bitmap pillBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(pillBmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.Clear(Color.Transparent);
                        float r = TaskbarDpi(10);
                        using (GraphicsPath path = CreateRoundedRectPath(new RectangleF(0.5f, 0.5f, Math.Max(1f, w - 2f), Math.Max(1f, h - 2f)), r))
                        {
                            using (SolidBrush br = new SolidBrush(pillFill)) g.FillPath(br, path);
                            using (Pen pen = new Pen(pillBorder, 1.0f)) g.DrawPath(pen, path);
                        }
                    }
                    BitmapData bd = pillBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try { Marshal.Copy(bd.Scan0, bgPixels, 0, bgPixels.Length); }
                    finally { pillBmp.UnlockBits(bd); }
                }
            }

            // 2. Render 2-pass GDI ClearType text onto top-down 32-bit DIB sections
            BITMAPINFO bi = new BITMAPINFO();
            bi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bi.bmiHeader.biWidth = w;
            bi.bmiHeader.biHeight = -h; // top-down
            bi.bmiHeader.biPlanes = 1;
            bi.bmiHeader.biBitCount = 32;
            bi.bmiHeader.biCompression = 0; // BI_RGB

            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr maskDc = CreateCompatibleDC(screenDc);
            IntPtr colorDc = CreateCompatibleDC(screenDc);
            IntPtr maskBits = IntPtr.Zero;
            IntPtr colorBits = IntPtr.Zero;
            IntPtr maskBmp = CreateDIBSection(screenDc, ref bi, 0, out maskBits, IntPtr.Zero, 0);
            IntPtr colorBmp = CreateDIBSection(screenDc, ref bi, 0, out colorBits, IntPtr.Zero, 0);
            IntPtr oldMaskBmp = SelectObject(maskDc, maskBmp);
            IntPtr oldColorBmp = SelectObject(colorDc, colorBmp);
            IntPtr oldMaskFont = SelectObject(maskDc, _hFont);
            IntPtr oldColorFont = SelectObject(colorDc, _hFont);
            IntPtr blackBrush = CreateSolidBrush(0x00000000u);
            Color blendBase = hasPill ? Color.FromArgb(255, pillFill.R, pillFill.G, pillFill.B) : _surfaceColor;
            IntPtr baseBrush = CreateSolidBrush(ToColorRef(blendBase));

            byte[] maskArr = new byte[w * h * 4];
            byte[] colorArr = new byte[w * h * 4];
            try
            {
                RECT full = new RECT { Left = 0, Top = 0, Right = w, Bottom = h };
                FillRect(maskDc, ref full, blackBrush);
                SetBkMode(maskDc, TRANSPARENT);
                DrawColumnsToDc(maskDc, w, h, true);

                FillRect(colorDc, ref full, baseBrush);
                SetBkMode(colorDc, TRANSPARENT);
                DrawColumnsToDc(colorDc, w, h, false);

                if (maskBits != IntPtr.Zero) Marshal.Copy(maskBits, maskArr, 0, maskArr.Length);
                if (colorBits != IntPtr.Zero) Marshal.Copy(colorBits, colorArr, 0, colorArr.Length);
            }
            finally
            {
                DeleteObject(blackBrush);
                DeleteObject(baseBrush);
                SelectObject(maskDc, oldMaskFont);
                SelectObject(colorDc, oldColorFont);
                SelectObject(maskDc, oldMaskBmp);
                SelectObject(colorDc, oldColorBmp);
                DeleteObject(maskBmp);
                DeleteObject(colorBmp);
                DeleteDC(maskDc);
                DeleteDC(colorDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }

            // 3. Combine into premultiplied BGRA with Alpha >= 2 hit-box guarantee on EVERY pixel
            byte[] outPx = new byte[w * h * 4];
            int totalBytes = w * h * 4;
            int baseB = blendBase.B, baseG = blendBase.G, baseR = blendBase.R;
            for (int i = 0; i < totalBytes; i += 4)
            {
                int mB = maskArr[i], mG = maskArr[i + 1], mR = maskArr[i + 2];
                int cov = mR;
                if (mG > cov) cov = mG;
                if (mB > cov) cov = mB;

                int bgB = bgPixels[i], bgG = bgPixels[i + 1], bgR = bgPixels[i + 2], bgA = bgPixels[i + 3];

                if (cov == 0)
                {
                    if (bgA < 2)
                    {
                        // 0.78% opacity hit-testable transparent background (100% invisible, 100% clickable!)
                        outPx[i] = 0; outPx[i + 1] = 0; outPx[i + 2] = 0; outPx[i + 3] = 2;
                    }
                    else
                    {
                        outPx[i]     = (byte)((bgB * bgA + 127) / 255);
                        outPx[i + 1] = (byte)((bgG * bgA + 127) / 255);
                        outPx[i + 2] = (byte)((bgR * bgA + 127) / 255);
                        outPx[i + 3] = (byte)bgA;
                    }
                }
                else
                {
                    // Recover unblended text RGB if colorPass used blendBase
                    int cB = colorArr[i], cG = colorArr[i + 1], cR = colorArr[i + 2];
                    int tA = cov;
                    double af = tA / 255.0;
                    int estB = af > 0.05 ? Math.Max(0, Math.Min(255, (int)Math.Round((cB - baseB * (1.0 - af)) / af))) : cB;
                    int estG = af > 0.05 ? Math.Max(0, Math.Min(255, (int)Math.Round((cG - baseG * (1.0 - af)) / af))) : cG;
                    int estR = af > 0.05 ? Math.Max(0, Math.Min(255, (int)Math.Round((cR - baseR * (1.0 - af)) / af))) : cR;

                    double bgAf = bgA / 255.0;
                    double outAf = af + bgAf * (1.0 - af);
                    if (hasPill && bgA > 200)
                    {
                        // Blend crisp ClearType color directly onto pill
                        double pmB = cB * outAf;
                        double pmG = cG * outAf;
                        double pmR = cR * outAf;
                        outPx[i]     = (byte)Math.Max(0, Math.Min(255, Math.Round(pmB)));
                        outPx[i + 1] = (byte)Math.Max(0, Math.Min(255, Math.Round(pmG)));
                        outPx[i + 2] = (byte)Math.Max(0, Math.Min(255, Math.Round(pmR)));
                        outPx[i + 3] = (byte)Math.Max(2, Math.Min(255, Math.Round(outAf * 255.0)));
                    }
                    else
                    {
                        double pmB = estB * af + bgB * bgAf * (1.0 - af);
                        double pmG = estG * af + bgG * bgAf * (1.0 - af);
                        double pmR = estR * af + bgR * bgAf * (1.0 - af);
                        outPx[i]     = (byte)Math.Max(0, Math.Min(255, Math.Round(pmB)));
                        outPx[i + 1] = (byte)Math.Max(0, Math.Min(255, Math.Round(pmG)));
                        outPx[i + 2] = (byte)Math.Max(0, Math.Min(255, Math.Round(pmR)));
                        outPx[i + 3] = (byte)Math.Max(2, Math.Min(255, Math.Round(outAf * 255.0)));
                    }
                }
            }
            return outPx;
        }

        internal Bitmap RenderPreviewBitmap()
        {
            int w = Math.Max(4, Width), h = Math.Max(4, Height);
            byte[] px = ComposePremultipliedPixels(w, h);
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try { Marshal.Copy(px, 0, bd.Scan0, px.Length); }
            finally { bmp.UnlockBits(bd); }
            return bmp;
        }

        internal bool RenderLayeredWindow()
        {
            if (!IsHandleCreated || Width <= 0 || Height <= 0 || _hFont == IntPtr.Zero) return false;
            int w = Width, h = Height;
            byte[] px = ComposePremultipliedPixels(w, h);

            BITMAPINFO bi = new BITMAPINFO();
            bi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bi.bmiHeader.biWidth = w;
            bi.bmiHeader.biHeight = -h;
            bi.bmiHeader.biPlanes = 1;
            bi.bmiHeader.biBitCount = 32;
            bi.bmiHeader.biCompression = 0;

            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr bitsPtr = IntPtr.Zero;
            IntPtr hBmp = CreateDIBSection(screenDc, ref bi, 0, out bitsPtr, IntPtr.Zero, 0);
            IntPtr oldBmp = SelectObject(memDc, hBmp);
            try
            {
                if (bitsPtr != IntPtr.Zero) Marshal.Copy(px, 0, bitsPtr, px.Length);
                GDI_SIZE sz = new GDI_SIZE { cx = w, cy = h };
                GDI_POINT srcPt = new GDI_POINT { x = 0, y = 0 };
                BLENDFUNCTION bf = new BLENDFUNCTION { BlendOp = AC_SRC_OVER, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
                return UpdateLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, ref sz, memDc, ref srcPt, 0, ref bf, ULW_ALPHA);
            }
            finally
            {
                SelectObject(memDc, oldBmp);
                DeleteObject(hBmp);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private static uint ToColorRef(Color c) { return (uint)(c.R | (c.G << 8) | (c.B << 16)); }

        private Color SampleTaskbarSurfaceColor(bool light)
        {
            Color fallback = AssistSettings.GetTaskbarChromaKey();
            try
            {
                IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
                if (trayWnd != IntPtr.Zero)
                {
                    RECT trc;
                    if (GetWindowRect(trayWnd, out trc))
                    {
                        int barW = trc.Right - trc.Left;
                        int barH = trc.Bottom - trc.Top;
                        int sx = (IsHandleCreated && _lastClientX > 20) ? (_lastClientX - 10) : Math.Max(120, barW - 320);
                        int sy = Math.Max(6, barH / 2);
                        IntPtr dc = GetDC(trayWnd);
                        if (dc != IntPtr.Zero)
                        {
                            try
                            {
                                uint px = GetPixel(dc, sx, sy);
                                if (px != 0xFFFFFFFFu)
                                {
                                    int r = (int)(px & 0xFF);
                                    int g = (int)((px >> 8) & 0xFF);
                                    int b = (int)((px >> 16) & 0xFF);
                                    double lum = 0.299 * r + 0.587 * g + 0.114 * b;
                                    if ((light && lum > 165) || (!light && lum < 85))
                                        return Color.FromArgb(r, g, b);
                                }
                            }
                            finally { ReleaseDC(trayWnd, dc); }
                        }
                    }
                }
            }
            catch { }
            return fallback;
        }

        private void UpdateThemeColors()
        {
            _isLightBar = AssistSettings.IsLightTaskbar();
            _surfaceColor = SampleTaskbarSurfaceColor(_isLightBar);
            _textColor = AssistSettings.ResolveNetTextColor(_isLightBar);
        }

        private int MeasureGdiWidth(IntPtr hdc, string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            GDI_SIZE sz;
            return GetTextExtentPoint32W(hdc, s, s.Length, out sz) ? sz.cx : 0;
        }

        internal static List<CellPair> BuildMetricColumns(HardwareSnapshot snap, bool customMode, bool showCpuPct, bool showCpuTmp, bool showGpuPct, bool showGpuTmp, bool showMemPct, bool showMemGb, bool showDiskPct, bool hasDiscreteGpu)
        {
            return BuildMetricColumns(snap, customMode, showCpuPct, showCpuTmp, showGpuPct, showGpuTmp, showMemPct, showMemGb, showDiskPct, hasDiscreteGpu, false);
        }

        internal static List<CellPair> BuildMetricColumns(HardwareSnapshot snap, bool customMode, bool showCpuPct, bool showCpuTmp, bool showGpuPct, bool showGpuTmp, bool showMemPct, bool showMemGb, bool showDiskPct, bool hasDiscreteGpu, bool diskSustained100)
        {
            List<CellPair> list = new List<CellPair>();
            string cpuPctStr = snap.CpuPercent + " %";
            string memPctStr = snap.MemPercent + " %";
            string memGbStr = snap.MemUsedGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB";
            string diskPctStr = snap.DiskPercent + " %";
            string gpuPctStr = (snap.GpuPercent >= 0 ? snap.GpuPercent : 0) + " %";
            bool hasCpuT = snap.CpuTempC > 0;
            bool hasGpuT = snap.GpuTempC > 0;
            bool cpuTempAlert = (snap.CpuTempC > 85);
            bool gpuTempAlert = (snap.GpuTempC > 85);
            bool diskAlert = (diskSustained100 && snap.DiskPercent >= 100);

            if (customMode)
            {
                List<Tuple<string, string, string, bool>> items = new List<Tuple<string, string, string, bool>>(7);
                if (showCpuPct) items.Add(Tuple.Create("CPU: ", cpuPctStr, "100 %", false));
                if (showCpuTmp) items.Add(Tuple.Create("CPU: ", hasCpuT ? (snap.CpuTempC + " °C") : "-- °C", "100 °C", cpuTempAlert));
                if (showGpuPct) items.Add(Tuple.Create("GPU: ", gpuPctStr, "100 %", false));
                if (showGpuTmp) items.Add(Tuple.Create("GPU: ", hasGpuT ? (snap.GpuTempC + " °C") : "-- °C", "100 °C", gpuTempAlert));
                if (showMemPct) items.Add(Tuple.Create("MEM: ", memPctStr, "100 %", false));
                if (showMemGb)  items.Add(Tuple.Create("RAM: ", memGbStr, "99.9 GB", false));
                if (showDiskPct) items.Add(Tuple.Create("DSK: ", diskPctStr, "100 %", diskAlert));

                for (int i = 0; i < items.Count; i += 2)
                {
                    var top = items[i];
                    if (i + 1 < items.Count)
                    {
                        var bot = items[i + 1];
                        list.Add(new CellPair
                        {
                            LabelTop = top.Item1, ValTop = top.Item2, SampleTop = top.Item3, AlertTop = top.Item4,
                            LabelBot = bot.Item1, ValBot = bot.Item2, SampleBot = bot.Item3, AlertBot = bot.Item4
                        });
                    }
                    else
                    {
                        list.Add(new CellPair
                        {
                            LabelTop = top.Item1, ValTop = top.Item2, SampleTop = top.Item3, AlertTop = top.Item4,
                            LabelBot = "", ValBot = "", SampleBot = "", AlertBot = false
                        });
                    }
                }
                return list;
            }

            if (hasDiscreteGpu && hasCpuT && hasGpuT)
            {
                list.Add(new CellPair { LabelTop = "CPU: ", ValTop = cpuPctStr, SampleTop = "100 %", LabelBot = "CPU: ", ValBot = snap.CpuTempC + " °C", SampleBot = "100 °C", AlertBot = cpuTempAlert });
                list.Add(new CellPair { LabelTop = "GPU: ", ValTop = gpuPctStr, SampleTop = "100 %", LabelBot = "GPU: ", ValBot = snap.GpuTempC + " °C", SampleBot = "100 °C", AlertBot = gpuTempAlert });
                list.Add(new CellPair { LabelTop = "MEM: ", ValTop = memPctStr, SampleTop = "100 %", LabelBot = "RAM: ", ValBot = memGbStr, SampleBot = "99.9 GB" });
            }
            else if (hasDiscreteGpu)
            {
                list.Add(new CellPair { LabelTop = "CPU: ", ValTop = cpuPctStr, SampleTop = "100 %", LabelBot = "MEM: ", ValBot = memPctStr, SampleBot = "100 %" });
                if (hasGpuT)
                    list.Add(new CellPair { LabelTop = "GPU: ", ValTop = gpuPctStr, SampleTop = "100 %", LabelBot = "GPU: ", ValBot = snap.GpuTempC + " °C", SampleBot = "100 °C", AlertBot = gpuTempAlert });
                else if (hasCpuT)
                    list.Add(new CellPair { LabelTop = "GPU: ", ValTop = gpuPctStr, SampleTop = "100 %", LabelBot = "CPU: ", ValBot = snap.CpuTempC + " °C", SampleBot = "100 °C", AlertBot = cpuTempAlert });
                else
                    list.Add(new CellPair { LabelTop = "GPU: ", ValTop = gpuPctStr, SampleTop = "100 %", LabelBot = "RAM: ", ValBot = memGbStr, SampleBot = "99.9 GB" });
            }
            else if (hasCpuT)
            {
                list.Add(new CellPair { LabelTop = "CPU: ", ValTop = cpuPctStr, SampleTop = "100 %", LabelBot = "CPU: ", ValBot = snap.CpuTempC + " °C", SampleBot = "100 °C", AlertBot = cpuTempAlert });
                list.Add(new CellPair { LabelTop = "MEM: ", ValTop = memPctStr, SampleTop = "100 %", LabelBot = "RAM: ", ValBot = memGbStr, SampleBot = "99.9 GB" });
            }
            else
            {
                list.Add(new CellPair { LabelTop = "CPU: ", ValTop = cpuPctStr, SampleTop = "100 %", LabelBot = "MEM: ", ValBot = memPctStr, SampleBot = "100 %" });
            }
            return list;
        }

        private void RebuildColumnsList()
        {
            _cols.Clear();
            string spdSample = AssistSettings.AutoUnit ? "88.88 MB/s" : "88.88 KB/s";
            if (_upVal.Length > spdSample.Length) spdSample = _upVal;
            if (_downVal.Length > spdSample.Length) spdSample = _downVal;

            // Upload & Download are ALWAYS displayed whenever taskbar monitor is active
            _cols.Add(new CellPair
            {
                LabelTop = "↑: ", ValTop = _upVal, SampleTop = spdSample,
                LabelBot = "↓: ", ValBot = _downVal, SampleBot = spdSample
            });

            if (AssistSettings.ShowHwMonitor)
            {
                List<CellPair> hwCols = BuildMetricColumns(
                    _hwSnap,
                    AssistSettings.HwCustomMode,
                    AssistSettings.HwShowCpuUsage,
                    AssistSettings.HwShowCpuTemp,
                    AssistSettings.HwShowGpuUsage,
                    AssistSettings.HwShowGpuTemp,
                    AssistSettings.HwShowMemUsage,
                    AssistSettings.HwShowMemGb,
                    AssistSettings.HwShowDiskUsage,
                    HardwareMonitorEngine.HasDiscreteGpu,
                    _disk100Streak >= 3);
                _cols.AddRange(hwCols);
            }
        }

        private void RebuildColumnsAndSize(bool reposition)
        {
            try
            {
                RebuildColumnsList();

                int barW = 1920, barH = 48;
                IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
                if (trayWnd != IntPtr.Zero)
                {
                    RECT trc;
                    if (GetWindowRect(trayWnd, out trc) && (trc.Bottom - trc.Top) >= 24)
                    {
                        barW = Math.Max(400, trc.Right - trc.Left);
                        barH = trc.Bottom - trc.Top;
                    }
                }

                IntPtr screenDc = GetDC(IntPtr.Zero);
                IntPtr memDc = CreateCompatibleDC(screenDc);
                IntPtr oldFont = SelectObject(memDc, _hFont);
                int totalW = AssistSettings.NetPillTheme ? TaskbarDpi(8) : TaskbarDpi(4);
                int gap = TaskbarDpi(8);
                int textH = 14;
                try
                {
                    GDI_SIZE hSz;
                    if (GetTextExtentPoint32W(memDc, "↑↓°C99%", 7, out hSz))
                        textH = Math.Max(11, hSz.cy);

                    for (int i = 0; i < _cols.Count; i++)
                    {
                        CellPair c = _cols[i];
                        c.LabelW = Math.Max(MeasureGdiWidth(memDc, c.LabelTop), MeasureGdiWidth(memDc, c.LabelBot));
                        c.ValueW = Math.Max(MeasureGdiWidth(memDc, c.SampleTop), MeasureGdiWidth(memDc, c.SampleBot));
                        c.ColW = c.LabelW + c.ValueW;
                        _cols[i] = c;
                        totalW += c.ColW + (i + 1 < _cols.Count ? gap : 0);
                    }
                }
                finally
                {
                    SelectObject(memDc, oldFont);
                    DeleteDC(memDc);
                    ReleaseDC(IntPtr.Zero, screenDc);
                }
                totalW += AssistSettings.NetPillTheme ? TaskbarDpi(8) : TaskbarDpi(4);

                // Match TrafficMonitor exact height: DPI(32) at 9pt (leaves clean ~8px margin top/bottom on Win11 48px bar!)
                double fontRatio = Math.Max(7.0, Math.Min(14.0, _appliedFontSize)) / 9.0;
                int rowH = Math.Max((int)Math.Round(16.0 * (_appliedDpi / 96.0) * fontRatio), textH);
                _measuredRowH = rowH;
                int reqH = Math.Min(Math.Max(24, barH - 4), rowH * 2);
                int reqW = Math.Min(Math.Max(TaskbarDpi(100), barW * 2 / 3), Math.Max(TaskbarDpi(72), totalW));

                bool sizeChanged = (Width != reqW || Height != reqH);
                if (sizeChanged)
                {
                    Size = new Size(reqW, reqH);
                    if (reposition && IsHandleCreated)
                        AttachAndPositionOnTaskbar(true);
                }
            }
            catch { }
        }

        public void ApplyAppearance()
        {
            if (AssistSettings.ShowHwMonitor && _hwSnap.MemPercent == 0)
                _hwSnap = HardwareMonitorEngine.Sample();
            RebuildGdiFont(false);
            UpdateThemeColors();
            RebuildColumnsAndSize(true);
            RenderLayeredWindow();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            LastHwnd = IntPtr.Zero;
            base.OnHandleDestroyed(e);
        }

        public void SetMonitorActive(bool active)
        {
            if (active)
            {
                if (AssistSettings.ShowHwMonitor) _hwSnap = HardwareMonitorEngine.Sample();
                RebuildGdiFont(false);
                UpdateThemeColors();
                RebuildColumnsAndSize(false);
                if (FindWindow("Shell_TrayWnd", null) != IntPtr.Zero)
                {
                    // Ensure Handle is created & SetParent'd inside OnHandleCreated BEFORE Show() & ULW_ALPHA!
                    IntPtr ensure = Handle;
                    AttachAndPositionOnTaskbar(true);
                    Show();
                    RenderLayeredWindow();
                }
                _sw.Restart();
                _timer.Start();
                _posTimer.Start();
                _initAttachTimer.Start();
            }
            else
            {
                _initAttachTimer.Stop();
                _posTimer.Stop();
                _timer.Stop();
                Hide();
            }
        }

        public void ApplyThemeColor() { ApplyAppearance(); }
        public void RepositionOnTaskbar() { AttachAndPositionOnTaskbar(true); }

        private int ComputeRightTaskbarAnchor(IntPtr trayWnd, RECT trayRc, IntPtr notifyWnd)
        {
            RECT nrc;
            int rightAnchor = (notifyWnd != IntPtr.Zero && GetWindowRect(notifyWnd, out nrc) && nrc.Left > trayRc.Left + 80)
                ? (nrc.Left + 2)
                : (trayRc.Right - TaskbarDpi(200));

            IntPtr tmWnd = FindWindowEx(trayWnd, IntPtr.Zero, null, "TrafficMonitorTaskbarWindow");
            if (tmWnd != IntPtr.Zero && tmWnd != Handle && IsWindowVisible(tmWnd))
            {
                RECT tmRc;
                if (GetWindowRect(tmWnd, out tmRc) && tmRc.Right > trayRc.Left + 200 && Math.Abs(tmRc.Right - rightAnchor) < TaskbarDpi(120))
                    rightAnchor = tmRc.Left - TaskbarDpi(8);
            }
            return rightAnchor;
        }

        private void FastTrackTaskbar()
        {
            if (!IsHandleCreated || !AssistSettings.ShowNetMonitor || (_menu != null && _menu.Visible)) return;
            IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
            if (trayWnd == IntPtr.Zero)
            {
                if (Visible) Hide();
                return;
            }
            if (GetAncestor(Handle, GA_PARENT) != trayWnd || !IsWindowVisible(Handle))
            {
                AttachAndPositionOnTaskbar(true);
                return;
            }
            EnsurePopupNoClipSiblingsStyle();
            if (GetWindow(trayWnd, 5 /* GW_CHILD */) != Handle)
            {
                SetWindowPos(Handle, HWND_TOP, 0, 0, 0, 0, 0x0001 | 0x0002 | SWP_NOACTIVATE);
            }
            RECT trayRc;
            if (!GetWindowRect(trayWnd, out trayRc)) return;
            IntPtr notifyWnd = FindWindowEx(trayWnd, IntPtr.Zero, "TrayNotifyWnd", null);
            int anchor = ComputeRightTaskbarAnchor(trayWnd, trayRc, notifyWnd);
            if (anchor != _lastNotifyLeft)
                AttachAndPositionOnTaskbar(false);
        }

        private void AttachAndPositionOnTaskbar(bool force)
        {
            try
            {
                if (!IsHandleCreated) return;
                if (!force && _menu != null && _menu.Visible) return;

                IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
                if (trayWnd == IntPtr.Zero)
                {
                    if (Visible) Hide();
                    return;
                }

                bool alreadyAttached = (GetAncestor(Handle, GA_PARENT) == trayWnd);
                EnsurePopupNoClipSiblingsStyle();
                if (!alreadyAttached)
                {
                    SetParent(Handle, trayWnd);
                    EnsurePopupNoClipSiblingsStyle();
                }

                RECT trayRc;
                if (!GetWindowRect(trayWnd, out trayRc)) return;

                int targetW = Width;
                int targetH = Height;
                int barW = trayRc.Right - trayRc.Left;
                int barH = Math.Max(24, trayRc.Bottom - trayRc.Top);

                // Vertical alignment matching Win11TaskbarDlg.cpp (handles touch-tablet taskbar padding too!)
                int startH = barH;
                IntPtr startWnd = FindWindowEx(trayWnd, IntPtr.Zero, "Start", null);
                if (startWnd != IntPtr.Zero)
                {
                    RECT src;
                    if (GetWindowRect(startWnd, out src) && (src.Bottom - src.Top) >= 24)
                        startH = src.Bottom - src.Top;
                }
                int clientY = Math.Max(0, (startH - targetH) / 2 + (barH - startH));
                int clientX;

                IntPtr notifyWnd = FindWindowEx(trayWnd, IntPtr.Zero, "TrayNotifyWnd", null);
                int rightAnchor = ComputeRightTaskbarAnchor(trayWnd, trayRc, notifyWnd);
                _lastNotifyLeft = rightAnchor;

                if (AssistSettings.NetMonitorLeft && AssistSettings.DetectWin11CenteredTaskbar())
                {
                    // Check if Windows 11 Widgets button is shown
                    bool widgetsShown = false;
                    try
                    {
                        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", false))
                            if (k != null) widgetsShown = Convert.ToInt32(k.GetValue("TaskbarDa", 0)) != 0;
                    }
                    catch { }
                    clientX = widgetsShown ? TaskbarDpi(160) : TaskbarDpi(8);
                }
                else if (AssistSettings.NetMonitorLeft && Environment.OSVersion.Version.Build < 22000)
                {
                    clientX = TaskbarDpi(8);
                }
                else
                {
                    // Exact TrafficMonitor Win11TaskbarDlg.cpp anchor: rightAnchor - width (auto-sits beside TrafficMonitor if running!)
                    clientX = (rightAnchor - trayRc.Left) - targetW;
                }

                if (!force && alreadyAttached && clientX == _lastClientX && clientY == _lastClientY && targetW == _lastW && targetH == _lastH && IsWindowVisible(Handle))
                    return;

                bool sizeChanged = (targetW != _lastW || targetH != _lastH);
                _lastClientX = clientX;
                _lastClientY = clientY;
                _lastW = targetW;
                _lastH = targetH;
                uint flags = SWP_NOACTIVATE | (AssistSettings.ShowNetMonitor ? SWP_SHOWWINDOW : 0u);
                if (force || !alreadyAttached || sizeChanged)
                {
                    SetWindowPos(Handle, HWND_TOP, clientX, clientY, targetW, targetH, flags);
                    RenderLayeredWindow();
                }
                else
                {
                    SetWindowPos(Handle, HWND_TOP, clientX, clientY, targetW, targetH, flags);
                }
            }
            catch { }
        }

        private void UpdateSample()
        {
            try
            {
                ulong sent, recv;
                string adapter;
                SampleCounters(out sent, out recv, out adapter);
                double dt = _sw.Elapsed.TotalSeconds;
                if (dt < 0.2) dt = 1.0;
                _sw.Restart();

                if (AssistSettings.ShowHwMonitor)
                {
                    _hwSnap = HardwareMonitorEngine.Sample();
                    if (_hwSnap.DiskPercent >= 100) _disk100Streak = Math.Min(1000, _disk100Streak + 1);
                    else _disk100Streak = 0;
                }
                else _disk100Streak = 0;

                if (_hasPrev)
                {
                    ulong ds = (sent >= _prevSent) ? (sent - _prevSent) : 0;
                    ulong dr = (recv >= _prevRecv) ? (recv - _prevRecv) : 0;
                    _sessionSent += ds;
                    _sessionRecv += dr;

                    _upVal = SpeedFormatter.FormatSpeed(ds / dt, AssistSettings.AutoUnit);
                    _downVal = SpeedFormatter.FormatSpeed(dr / dt, AssistSettings.AutoUnit);

                    RebuildColumnsAndSize(true);
                    RenderLayeredWindow();

                    string hwTip = "";
                    if (AssistSettings.ShowHwMonitor)
                    {
                        hwTip = string.Format(
                            CultureInfo.InvariantCulture,
                            "\r\nCPU: {0}%{1}  |  GPU: {2}%{3}  |  RAM: {4}% ({5:0.0} GB)  |  Disk: {6}%",
                            _hwSnap.CpuPercent, _hwSnap.CpuTempC > 0 ? (" / " + _hwSnap.CpuTempC + "°C") : "",
                            _hwSnap.GpuPercent >= 0 ? _hwSnap.GpuPercent : 0, _hwSnap.GpuTempC > 0 ? (" / " + _hwSnap.GpuTempC + "°C") : "",
                            _hwSnap.MemPercent, _hwSnap.MemUsedGb, _hwSnap.DiskPercent);
                    }
                    _cachedTipText = string.Format(
                        CultureInfo.InvariantCulture,
                        "iBOGY Assist — Monitor\r\nAdapter: {0}\r\nTotal ↑: {1:N1} MB  |  ↓: {2:N1} MB{3}\r\nMiddle-click: Task Manager  |  Double-click: Settings",
                        adapter, _sessionSent / 1048576.0, _sessionRecv / 1048576.0, hwTip);
                }

                _prevSent = sent;
                _prevRecv = recv;
                _hasPrev = true;
                _activeAdapter = adapter;

                _themeTick++;
                if (_themeTick >= 4)
                {
                    _themeTick = 0;
                    Color oldSurf = _surfaceColor, oldText = _textColor;
                    UpdateThemeColors();
                    if (_surfaceColor != oldSurf || _textColor != oldText)
                        RenderLayeredWindow();
                }
            }
            catch { }
        }

        private static void SampleCounters(out ulong totalSent, out ulong totalRecv, out string adapterName)
        {
            totalSent = 0; totalRecv = 0; adapterName = "Disconnected";
            try
            {
                IntPtr table;
                int rc = GetIfTable2(out table);
                if (rc == 0 && table != IntPtr.Zero)
                {
                    try
                    {
                        uint num = (uint)Marshal.ReadInt32(table);
                        int rowSize = Marshal.SizeOf(typeof(MIB_IF_ROW2));
                        IntPtr rowPtr = new IntPtr(table.ToInt64() + 8);
                        bool hasHw = false;
                        ulong hwSent = 0, hwRecv = 0, hwBest = 0; string hwName = "Network";
                        ulong anySent = 0, anyRecv = 0, anyBest = 0; string anyName = "Network";

                        for (uint i = 0; i < num; i++)
                        {
                            MIB_IF_ROW2 row = (MIB_IF_ROW2)Marshal.PtrToStructure(rowPtr, typeof(MIB_IF_ROW2));
                            rowPtr = new IntPtr(rowPtr.ToInt64() + rowSize);
                            if (row.OperStatus != 1) continue;
                            if ((row.InterfaceAndOperStatusFlags & 0x02) != 0) continue;
                            if (row.Type == 24 || row.Type == 131) continue;

                            bool isHw = (row.InterfaceAndOperStatusFlags & 0x01) != 0;
                            ulong traffic = row.InOctets + row.OutOctets;
                            string name = !string.IsNullOrEmpty(row.Alias) ? row.Alias : row.Description;
                            anySent += row.OutOctets; anyRecv += row.InOctets;
                            if (traffic >= anyBest) { anyBest = traffic; anyName = name; }
                            if (isHw)
                            {
                                hasHw = true; hwSent += row.OutOctets; hwRecv += row.InOctets;
                                if (traffic >= hwBest) { hwBest = traffic; hwName = name; }
                            }
                        }

                        if (hasHw) { totalSent = hwSent; totalRecv = hwRecv; adapterName = hwName; }
                        else { totalSent = anySent; totalRecv = anyRecv; adapterName = anyName; }
                        return;
                    }
                    finally { FreeMibTable(table); }
                }
            }
            catch { }

            try
            {
                ulong bestTraffic = 0;
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    IPv4InterfaceStatistics stats = ni.GetIPv4Statistics();
                    ulong s = (ulong)Math.Max(0, stats.BytesSent);
                    ulong r = (ulong)Math.Max(0, stats.BytesReceived);
                    totalSent += s; totalRecv += r;
                    if ((s + r) >= bestTraffic) { bestTraffic = s + r; adapterName = ni.Name; }
                }
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { SystemEvents.UserPreferenceChanged -= _prefHandler; } catch { }
                try { _initAttachTimer.Stop(); _initAttachTimer.Dispose(); } catch { }
                try { _posTimer.Stop(); _posTimer.Dispose(); } catch { }
                try { _timer.Stop(); _timer.Dispose(); } catch { }
                try { _tip.Dispose(); } catch { }
                try { if (_hFont != IntPtr.Zero) { DeleteObject(_hFont); _hFont = IntPtr.Zero; } } catch { }
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class AssistTrayWindow : Form
    {
        private const int WM_HOTKEY = 0x0312;
        private const int WM_DPICHANGED = 0x02E0;
        private const uint WM_INPUTLANGCHANGEREQUEST = 0x0050;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint MOD_NOREPEAT = 0x4000;
        private const uint VK_OEM_3 = 0xC0;
        private const uint VK_PAUSE = 0x13;
        private const int HOTKEY_ID = 0x4247;
        private const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "iBogyAssist";
        private const string LegacyRunValueName = "iBogyKeyFix";
        private static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);
        internal static readonly uint WM_SHOW_ASSIST = RegisterWindowMessage("iBogyAssist_ShowWindow_v41");
        internal static readonly uint WM_TASKBARCREATED = RegisterWindowMessage("TaskbarCreated");

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        internal static extern uint RegisterWindowMessage(string lpString);
        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")]
        private static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct GUITHREADINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hwndActive;
            public IntPtr hwndFocus;
            public IntPtr hwndCapture;
            public IntPtr hwndMenuOwner;
            public IntPtr hwndMoveSize;
            public IntPtr hwndCaret;
            public RECT rcCaret;
        }
        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll")]
        internal static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern int GetKeyboardLayoutList(int nBuff, [Out] IntPtr[] lpList);
        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, uint msg, uint action, IntPtr changeFilterStruct);

        [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public INPUTUNION U; }
        [StructLayout(LayoutKind.Explicit)] private struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const ushort VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3, VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LMENU = 0xA4, VK_RMENU = 0xA5, VK_C = 0x43, VK_V = 0x56;

        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _miHeader, _miOpen, _miToggle, _miAutoLang, _miStartup, _miNetMon, _miHwMon, _miHwItemsMenu, _miHwAuto, _miHwCustom, _miHwCpuPct, _miHwCpuTmp, _miHwMemPct, _miHwMemGb, _miHwDiskPct, _miHwGpuPct, _miHwGpuTmp, _miNetLeft, _miThemeMenu, _miColorMenu, _miTaskMgr, _miUpdate, _miReport, _miLang, _miExit;
        private readonly ToolStripMenuItem[] _miThemes;
        private readonly ToolStripMenuItem[] _miColors;
        private readonly Panel _topAccent, _statusPill, _cardKb, _cardNet, _pnlHwItems, _cardSup, _pnlColorSwatch;
        private readonly Label _lblBrand, _lblStatus, _lblCardKbTitle, _lblHotkey, _lblTestHint, _lblCardNetTitle, _lblTheme, _lblUnit, _lblColor, _lblFontSize, _lblCardSupTitle, _lblIdleNote;
        private readonly Button _btnUpdate, _btnLang, _btnTry, _btnReport, _btnHide, _btnExit;
        private readonly ComboBox _cmbHotkey, _cmbHwMode, _cmbTheme, _cmbUnit, _cmbColor, _cmbFontSize;
        private readonly CheckBox _chkEnabled, _chkAutoLang, _chkStartup, _chkNetMon, _chkHwMon, _chkHwCpuPct, _chkHwCpuTmp, _chkHwMemPct, _chkHwMemGb, _chkHwDiskPct, _chkHwGpuPct, _chkHwGpuTmp, _chkNetLeft;
        private readonly TextBox _txtTest;
        private TaskbarNetSpeedForm _netForm;
        private readonly System.Windows.Forms.Timer _netWatchdogTimer;

        private double _scale = 1.0;
        private bool _allowShow, _exiting = false, _enabled = true, _busy = false, _hotkeyOk = false, _syncingUi = false, _checkingUpdate = false;
        private uint _activeVk = VK_OEM_3;
        private string _shortcutLabel = "Ctrl + ~ (ذ)";
        private string _notifiedUpdateKey = "";
        private AssistDiagnostics.AssistUpdateInfo _pendingUpdate = null;
        private readonly System.Windows.Forms.Timer _updateStartupTimer;
        private readonly System.Windows.Forms.Timer _updatePeriodicTimer;
        private readonly bool _silentStart;

        private int S(int v) { return DpiHelper.Scale(v, _scale); }
        private Point Pt(int x, int y) { return new Point(S(x), S(y)); }
        private Size Sz(int w, int h) { return new Size(S(w), S(h)); }
        private float Fp(float pt) { return DpiHelper.FontPt(pt); }

        private void ApplyScaledBounds()
        {
            const int baseW = 520;
            const int baseH = 736;
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            if (IsHandleCreated) wa = Screen.FromHandle(Handle).WorkingArea;

            int wantW = S(baseW);
            int wantH = S(baseH);
            if (wantH > wa.Height - S(54))
            {
                AutoScroll = true;
                AutoScrollMinSize = new Size(wantW, wantH);
                ClientSize = new Size(wantW + SystemInformation.VerticalScrollBarWidth + S(4), Math.Max(S(360), wa.Height - S(54)));
            }
            else
            {
                AutoScroll = false;
                AutoScrollMinSize = Size.Empty;
                ClientSize = new Size(wantW, wantH);
            }

            _topAccent.SetBounds(0, 0, Math.Max(wantW, ClientSize.Width), S(4));
            _lblBrand.SetBounds(S(20), S(14), S(180), S(26));
            _statusPill.SetBounds(S(20), S(42), S(282), S(24));
            _lblStatus.SetBounds(S(8), 0, S(266), S(24));
            _btnUpdate.SetBounds(S(320), S(20), S(84), S(34));
            _btnLang.SetBounds(S(412), S(20), S(88), S(34));

            _cardKb.SetBounds(S(20), S(78), S(480), S(166));
            _lblCardKbTitle.SetBounds(S(16), S(12), S(448), S(22));
            _lblHotkey.SetBounds(S(16), S(40), S(176), S(26));
            _cmbHotkey.SetBounds(S(200), S(39), S(264), S(26));
            _txtTest.SetBounds(S(16), S(74), S(370), S(30));
            _btnTry.SetBounds(S(394), S(73), S(70), S(30));
            _lblTestHint.SetBounds(S(16), S(108), S(448), S(18));
            _chkEnabled.SetBounds(S(16), S(130), S(218), S(24));
            _chkAutoLang.SetBounds(S(240), S(130), S(224), S(24));

            _cardNet.SetBounds(S(20), S(256), S(480), S(308));
            _lblCardNetTitle.SetBounds(S(16), S(12), S(448), S(22));
            _chkNetMon.SetBounds(S(16), S(38), S(448), S(24));
            _chkHwMon.SetBounds(S(16), S(65), S(268), S(24));
            _cmbHwMode.SetBounds(S(292), S(64), S(172), S(26));
            _pnlHwItems.SetBounds(S(16), S(96), S(448), S(64));
            _chkHwCpuPct.SetBounds(S(10), S(6), S(104), S(24));
            _chkHwCpuTmp.SetBounds(S(118), S(6), S(106), S(24));
            _chkHwMemPct.SetBounds(S(228), S(6), S(106), S(24));
            _chkHwMemGb.SetBounds(S(338), S(6), S(102), S(24));
            _chkHwDiskPct.SetBounds(S(10), S(34), S(104), S(24));
            _chkHwGpuPct.SetBounds(S(118), S(34), S(106), S(24));
            _chkHwGpuTmp.SetBounds(S(228), S(34), S(106), S(24));
            _chkNetLeft.SetBounds(S(16), S(168), S(448), S(24));
            _lblTheme.SetBounds(S(16), S(198), S(176), S(24));
            _cmbTheme.SetBounds(S(200), S(196), S(264), S(26));
            _lblUnit.SetBounds(S(16), S(232), S(176), S(24));
            _cmbUnit.SetBounds(S(200), S(230), S(264), S(26));
            _lblColor.SetBounds(S(16), S(266), S(74), S(24));
            _cmbColor.SetBounds(S(92), S(264), S(184), S(26));
            _pnlColorSwatch.SetBounds(S(282), S(265), S(24), S(24));
            _lblFontSize.SetBounds(S(314), S(266), S(76), S(24));
            _cmbFontSize.SetBounds(S(394), S(264), S(70), S(26));

            _cardSup.SetBounds(S(20), S(576), S(480), S(90));
            _lblCardSupTitle.SetBounds(S(16), S(8), S(448), S(20));
            if (AssistSettings.ArabicUi)
            {
                _btnReport.SetBounds(S(16), S(36), S(134), S(34));
                _chkStartup.SetBounds(S(158), S(34), S(306), S(24));
                _lblIdleNote.SetBounds(S(158), S(60), S(306), S(18));
            }
            else
            {
                _chkStartup.SetBounds(S(16), S(34), S(306), S(24));
                _lblIdleNote.SetBounds(S(16), S(60), S(306), S(18));
                _btnReport.SetBounds(S(330), S(36), S(134), S(34));
            }

            _btnHide.SetBounds(S(20), S(680), S(320), S(40));
            _btnExit.SetBounds(S(352), S(680), S(148), S(40));
        }

        public AssistTrayWindow(bool silentStart, bool isFirstRun)
        {
            _silentStart = silentStart;
            _allowShow = !silentStart;
            _scale = DpiHelper.GetScaleForHwnd(IntPtr.Zero);
            AssistDiagnostics.RecordEvent("Started v" + AssistSettings.Version + " (silent=" + silentStart + ", scale=" + _scale.ToString("0.00", CultureInfo.InvariantCulture) + ")");

            if (isFirstRun)
            {
                SetStartupEnabled(true);
                AssistSettings.Save();
            }
            else if (IsStartupEnabled())
            {
                CleanupLegacyStartupValue();
            }

            Icon appIcon = null;
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            if (appIcon == null) appIcon = SystemIcons.Application;
            Icon = appIcon;

            AutoScaleMode = AutoScaleMode.None;
            Text = "iBOGY Assist v" + AssistSettings.Version;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = AssistTheme.Bg;
            ForeColor = AssistTheme.Text;
            Font = new Font("Segoe UI", Fp(9.0f));
            ShowInTaskbar = true;

            // Top Orange Accent Bar
            _topAccent = new Panel { BackColor = AssistTheme.Orange };
            Controls.Add(_topAccent);

            // --- Header ---
            _lblBrand = new Label
            {
                UseMnemonic = false,
                Font = new Font("Segoe UI Semibold", Fp(13.0f), FontStyle.Bold),
                ForeColor = AssistTheme.Text, Text = "iBOGY Assist"
            };
            Controls.Add(_lblBrand);

            _statusPill = new Panel { BackColor = AssistTheme.Green };
            _lblStatus = new Label
            {
                UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft,
                UseCompatibleTextRendering = true,
                Font = new Font("Segoe UI Semibold", Fp(8.6f), FontStyle.Bold),
                ForeColor = Color.White, Text = "Initializing..."
            };
            _statusPill.Controls.Add(_lblStatus);
            Controls.Add(_statusPill);

            _btnUpdate = MakeBtn("", 320, 20, 84, 34, AssistTheme.SlateBtn);
            _btnUpdate.Font = new Font("Segoe UI Semibold", Fp(8.8f));
            _btnUpdate.Click += async (s, e) => await CheckForUpdatesAsync(false);

            _btnLang = MakeBtn("العربية", 412, 20, 88, 34, AssistTheme.Teal);
            _btnLang.Font = new Font("Segoe UI Semibold", Fp(9.2f), FontStyle.Bold);
            _btnLang.Click += (s, e) => ToggleLanguage();

            // --- Card 1: Smart Keyboard Fixer ---
            _cardKb = MakeCard(20, 78, 480, 166);
            _lblCardKbTitle = new Label
            {
                UseMnemonic = false,
                Font = new Font("Segoe UI Semibold", Fp(9.6f), FontStyle.Bold),
                ForeColor = AssistTheme.OrangeSoft
            };
            _cardKb.Controls.Add(_lblCardKbTitle);

            _lblHotkey = new Label { UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, ForeColor = AssistTheme.Muted, Font = new Font("Segoe UI", Fp(9.0f)) };
            _cardKb.Controls.Add(_lblHotkey);

            _cmbHotkey = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI Semibold", Fp(9.0f))
            };
            DpiHelper.StyleDarkComboBox(_cmbHotkey, _scale);
            _cmbHotkey.Items.AddRange(new object[] { "Ctrl + ~ (ذ)", "Ctrl + Shift + ~ (ذ)", "Alt + ~ (ذ)", "Pause / Break" });
            _cmbHotkey.SelectedIndexChanged += (s, e) =>
            {
                if (_syncingUi) return;
                AssistSettings.HotkeyIndex = _cmbHotkey.SelectedIndex;
                AssistSettings.Save();
                if (_enabled && IsHandleCreated) RegisterGlobalShortcut(true, false);
            };
            _cardKb.Controls.Add(_cmbHotkey);
            _syncingUi = true;
            try { _cmbHotkey.SelectedIndex = Math.Max(0, Math.Min(3, AssistSettings.HotkeyIndex)); } finally { _syncingUi = false; }

            _txtTest = new TextBox
            {
                Font = new Font("Segoe UI", Fp(11.0f), FontStyle.Bold),
                BackColor = AssistTheme.Input, ForeColor = AssistTheme.Text,
                BorderStyle = BorderStyle.FixedSingle, Text = "hgsghl ugd;l"
            };
            _cardKb.Controls.Add(_txtTest);

            _btnTry = new Button
            {
                UseMnemonic = false,
                FlatStyle = FlatStyle.Flat, BackColor = AssistTheme.Teal,
                ForeColor = Color.White, Font = new Font("Segoe UI Semibold", Fp(9.0f), FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnTry.FlatAppearance.BorderSize = 0;
            _btnTry.Click += (s, e) => ConvertTestBoxDirectly();
            _cardKb.Controls.Add(_btnTry);

            _lblTestHint = new Label
            {
                UseMnemonic = false,
                ForeColor = AssistTheme.Muted, Font = new Font("Segoe UI", Fp(8.2f))
            };
            _cardKb.Controls.Add(_lblTestHint);

            _chkEnabled = new CheckBox { UseMnemonic = false, Checked = true, ForeColor = AssistTheme.Text, Font = new Font("Segoe UI", Fp(9.0f)) };
            _chkEnabled.CheckedChanged += (s, e) => { if (!_syncingUi) SetEnabledState(_chkEnabled.Checked); };
            _cardKb.Controls.Add(_chkEnabled);

            _chkAutoLang = new CheckBox { UseMnemonic = false, Checked = AssistSettings.AutoSwitchLang, ForeColor = AssistTheme.Text, Font = new Font("Segoe UI", Fp(9.0f)) };
            _chkAutoLang.CheckedChanged += (s, e) => { if (!_syncingUi) { AssistSettings.AutoSwitchLang = _chkAutoLang.Checked; AssistSettings.Save(); SyncCheckStates(); } };
            _cardKb.Controls.Add(_chkAutoLang);

            // --- Card 2: Taskbar System & Net Monitor ---
            _cardNet = MakeCard(20, 256, 480, 276);
            _lblCardNetTitle = new Label
            {
                UseMnemonic = false,
                Font = new Font("Segoe UI Semibold", Fp(9.6f), FontStyle.Bold),
                ForeColor = AssistTheme.OrangeSoft
            };
            _cardNet.Controls.Add(_lblCardNetTitle);

            _chkNetMon = new CheckBox { UseMnemonic = false, Checked = AssistSettings.ShowNetMonitor, ForeColor = AssistTheme.Text, Font = new Font("Segoe UI", Fp(9.0f)) };
            _chkNetMon.CheckedChanged += (s, e) => { if (!_syncingUi) { AssistSettings.ShowNetMonitor = _chkNetMon.Checked; AssistSettings.Save(); if (_netForm != null) _netForm.SetMonitorActive(_chkNetMon.Checked); SyncCheckStates(); } };
            _cardNet.Controls.Add(_chkNetMon);

            _chkHwMon = new CheckBox { UseMnemonic = false, Checked = AssistSettings.ShowHwMonitor, ForeColor = AssistTheme.Text, Font = new Font("Segoe UI", Fp(9.0f)) };
            _chkHwMon.CheckedChanged += (s, e) => { if (!_syncingUi) { AssistSettings.ShowHwMonitor = _chkHwMon.Checked; AssistSettings.Save(); if (_netForm != null) _netForm.ApplyAppearance(); SyncCheckStates(); } };
            _cardNet.Controls.Add(_chkHwMon);

            _cmbHwMode = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", Fp(8.6f))
            };
            DpiHelper.StyleDarkComboBox(_cmbHwMode, _scale);
            _cmbHwMode.Items.AddRange(new object[] { "Auto (Default)", "Custom (Manual)" });
            _cmbHwMode.SelectedIndexChanged += (s, e) =>
            {
                if (_syncingUi) return;
                SetHwCustomMode(_cmbHwMode.SelectedIndex == 1);
            };
            _cardNet.Controls.Add(_cmbHwMode);
            _syncingUi = true;
            try { _cmbHwMode.SelectedIndex = AssistSettings.HwCustomMode ? 1 : 0; } finally { _syncingUi = false; }

            _pnlHwItems = new Panel { BackColor = AssistTheme.Input };
            _pnlHwItems.Paint += (s, e) => { using (Pen pen = new Pen(AssistTheme.CardBorder)) e.Graphics.DrawRectangle(pen, 0, 0, _pnlHwItems.Width - 1, _pnlHwItems.Height - 1); };
            _cardNet.Controls.Add(_pnlHwItems);

            _chkHwCpuPct = MakeHwItemCheck("cpu_pct");
            _chkHwCpuTmp = MakeHwItemCheck("cpu_tmp");
            _chkHwMemPct = MakeHwItemCheck("mem_pct");
            _chkHwMemGb  = MakeHwItemCheck("mem_gb");
            _chkHwDiskPct = MakeHwItemCheck("disk_pct");
            _chkHwGpuPct = MakeHwItemCheck("gpu_pct");
            _chkHwGpuTmp = MakeHwItemCheck("gpu_tmp");

            _chkNetLeft = new CheckBox { UseMnemonic = false, Checked = AssistSettings.NetMonitorLeft, ForeColor = AssistTheme.Text, Font = new Font("Segoe UI", Fp(9.0f)) };
            _chkNetLeft.CheckedChanged += (s, e) => { if (!_syncingUi) { AssistSettings.NetMonitorLeft = _chkNetLeft.Checked; AssistSettings.Save(); if (_netForm != null) _netForm.RepositionOnTaskbar(); SyncCheckStates(); } };
            _cardNet.Controls.Add(_chkNetLeft);

            _lblTheme = new Label { UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, ForeColor = AssistTheme.Muted, Font = new Font("Segoe UI", Fp(9.0f)) };
            _cardNet.Controls.Add(_lblTheme);

            _cmbTheme = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", Fp(9.0f))
            };
            DpiHelper.StyleDarkComboBox(_cmbTheme, _scale);
            _cmbTheme.Items.AddRange(new object[] { "Transparent (Native)", "Dark Capsule", "Light Capsule", "iBOGY Orange Capsule", "Frosted Glass", "Cyber Teal Capsule" });
            _cmbTheme.SelectedIndexChanged += (s, e) =>
            {
                if (_syncingUi) return;
                AssistSettings.NetThemeMode = AssistSettings.IndexToThemeMode(_cmbTheme.SelectedIndex);
                AssistSettings.Save();
                RefreshNetAppearanceUi();
                SyncCheckStates();
            };
            _cardNet.Controls.Add(_cmbTheme);
            _syncingUi = true;
            try { _cmbTheme.SelectedIndex = AssistSettings.ThemeModeToIndex(AssistSettings.NetThemeMode); } finally { _syncingUi = false; }

            _lblUnit = new Label { UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, ForeColor = AssistTheme.Muted, Font = new Font("Segoe UI", Fp(9.0f)) };
            _cardNet.Controls.Add(_lblUnit);

            _cmbUnit = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", Fp(9.0f))
            };
            DpiHelper.StyleDarkComboBox(_cmbUnit, _scale);
            _cmbUnit.Items.AddRange(new object[] { "Fixed (KB/s)", "Auto (KB/s - MB/s)" });
            _cmbUnit.SelectedIndexChanged += (s, e) => { if (!_syncingUi) { AssistSettings.AutoUnit = (_cmbUnit.SelectedIndex == 1); AssistSettings.Save(); if (_netForm != null) _netForm.ApplyAppearance(); } };
            _cardNet.Controls.Add(_cmbUnit);
            _syncingUi = true;
            try { _cmbUnit.SelectedIndex = AssistSettings.AutoUnit ? 1 : 0; } finally { _syncingUi = false; }

            _lblColor = new Label { UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, ForeColor = AssistTheme.Muted, Font = new Font("Segoe UI", Fp(9.0f)) };
            _cardNet.Controls.Add(_lblColor);

            _cmbColor = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", Fp(9.0f))
            };
            DpiHelper.StyleDarkComboBox(_cmbColor, _scale);
            _cmbColor.Items.AddRange(new object[] { "Auto (Smart Contrast)", "White", "Black", "iBOGY Orange", "Sky Cyan", "Mint Green", "Warm Gold", "Custom..." });
            _cmbColor.SelectedIndexChanged += (s, e) =>
            {
                if (_syncingUi) return;
                int idx = _cmbColor.SelectedIndex;
                if (idx == 7)
                {
                    if (!PickCustomNetColor())
                    {
                        _syncingUi = true;
                        try { _cmbColor.SelectedIndex = AssistSettings.ColorModeToIndex(AssistSettings.NetColorMode); } finally { _syncingUi = false; }
                        return;
                    }
                }
                else
                {
                    AssistSettings.NetColorMode = AssistSettings.IndexToColorMode(idx);
                    AssistSettings.Save();
                }
                RefreshNetAppearanceUi();
                SyncCheckStates();
            };
            _cardNet.Controls.Add(_cmbColor);
            _syncingUi = true;
            try { _cmbColor.SelectedIndex = AssistSettings.ColorModeToIndex(AssistSettings.NetColorMode); } finally { _syncingUi = false; }

            _pnlColorSwatch = new Panel
            {
                BackColor = AssistSettings.ResolveNetTextColor(AssistSettings.IsLightTaskbar()),
                Cursor = Cursors.Hand
            };
            _pnlColorSwatch.Paint += (s, e) => { using (Pen pen = new Pen(AssistTheme.CardBorder)) e.Graphics.DrawRectangle(pen, 0, 0, _pnlColorSwatch.Width - 1, _pnlColorSwatch.Height - 1); };
            _pnlColorSwatch.Click += (s, e) =>
            {
                if (PickCustomNetColor())
                {
                    _syncingUi = true;
                    try { _cmbColor.SelectedIndex = 7; } finally { _syncingUi = false; }
                    RefreshNetAppearanceUi();
                    SyncCheckStates();
                }
            };
            _cardNet.Controls.Add(_pnlColorSwatch);

            _lblFontSize = new Label { UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, ForeColor = AssistTheme.Muted, Font = new Font("Segoe UI", Fp(9.0f)) };
            _cardNet.Controls.Add(_lblFontSize);

            _cmbFontSize = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", Fp(9.0f))
            };
            DpiHelper.StyleDarkComboBox(_cmbFontSize, _scale);
            _cmbFontSize.Items.AddRange(new object[] { "7", "8", "9", "10", "11", "12", "13", "14" });
            int fsIdx = Math.Max(0, Math.Min(7, (int)Math.Round(AssistSettings.NetFontSize) - 7));
            _cmbFontSize.SelectedIndexChanged += (s, e) =>
            {
                if (_syncingUi) return;
                float val;
                if (float.TryParse(Convert.ToString(_cmbFontSize.SelectedItem), NumberStyles.Float, CultureInfo.InvariantCulture, out val))
                {
                    AssistSettings.NetFontSize = Math.Max(7.0f, Math.Min(14.0f, val));
                    AssistSettings.Save();
                    RefreshNetAppearanceUi();
                }
            };
            _cardNet.Controls.Add(_cmbFontSize);
            _syncingUi = true;
            try { _cmbFontSize.SelectedIndex = fsIdx; } finally { _syncingUi = false; }

            // --- Card 3: Startup & Support ---
            _cardSup = MakeCard(20, 466, 480, 82);
            _lblCardSupTitle = new Label
            {
                Font = new Font("Segoe UI Semibold", Fp(9.4f), FontStyle.Bold),
                ForeColor = AssistTheme.OrangeSoft,
                UseMnemonic = false
            };
            _cardSup.Controls.Add(_lblCardSupTitle);

            _chkStartup = new CheckBox { UseMnemonic = false, Checked = IsStartupEnabled(), ForeColor = AssistTheme.Text, Font = new Font("Segoe UI", Fp(9.0f)) };
            _chkStartup.CheckedChanged += (s, e) => { if (!_syncingUi) { SetStartupEnabled(_chkStartup.Checked); SyncCheckStates(); } };
            _cardSup.Controls.Add(_chkStartup);

            _btnReport = new Button
            {
                UseMnemonic = false,
                FlatStyle = FlatStyle.Flat, BackColor = AssistTheme.SlateBtn,
                ForeColor = AssistTheme.Text, Font = new Font("Segoe UI Semibold", Fp(8.6f)),
                Cursor = Cursors.Hand
            };
            _btnReport.FlatAppearance.BorderSize = 1;
            _btnReport.FlatAppearance.BorderColor = AssistTheme.CardBorder;
            _btnReport.Click += (s, e) => OpenReportDialog("USER_REPORT", "");
            _cardSup.Controls.Add(_btnReport);

            _lblIdleNote = new Label
            {
                ForeColor = AssistTheme.Mint, Font = new Font("Segoe UI", Fp(8.1f)),
                UseMnemonic = false
            };
            _cardSup.Controls.Add(_lblIdleNote);

            // --- Bottom Action Buttons ---
            _btnHide = MakeBtn("", 20, 562, 320, 40, AssistTheme.Orange);
            _btnHide.Font = new Font("Segoe UI Semibold", Fp(9.8f), FontStyle.Bold);
            _btnHide.Click += (s, e) => HideToTray(true);

            _btnExit = MakeBtn("", 352, 562, 148, 40, AssistTheme.Slate);
            _btnExit.Font = new Font("Segoe UI Semibold", Fp(9.4f));
            _btnExit.Click += (s, e) => ExitCleanly();

            // Apply DPI-scaled coordinates to 100% of controls
            ApplyScaledBounds();

            // --- System Tray Menu ---
            _menu = new ContextMenuStrip();
            _miHeader = new ToolStripMenuItem("iBOGY Assist v" + AssistSettings.Version) { Enabled = false, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            _miOpen = new ToolStripMenuItem("", null, (s, e) => ShowStatusWindow());
            _miToggle = new ToolStripMenuItem("", null, (s, e) => SetEnabledState(!_enabled)) { Checked = true };
            _miAutoLang = new ToolStripMenuItem("", null, (s, e) => { AssistSettings.AutoSwitchLang = !AssistSettings.AutoSwitchLang; AssistSettings.Save(); SyncCheckStates(); }) { Checked = AssistSettings.AutoSwitchLang };
            _miNetMon = new ToolStripMenuItem("", null, (s, e) => { AssistSettings.ShowNetMonitor = !AssistSettings.ShowNetMonitor; AssistSettings.Save(); if (_netForm != null) _netForm.SetMonitorActive(AssistSettings.ShowNetMonitor); SyncCheckStates(); }) { Checked = AssistSettings.ShowNetMonitor };
            _miHwMon = new ToolStripMenuItem("", null, (s, e) => { AssistSettings.ShowHwMonitor = !AssistSettings.ShowHwMonitor; AssistSettings.Save(); if (_netForm != null) _netForm.ApplyAppearance(); SyncCheckStates(); }) { Checked = AssistSettings.ShowHwMonitor };
            _miHwItemsMenu = new ToolStripMenuItem("");
            _miHwAuto = new ToolStripMenuItem("", null, (s, e) => SetHwCustomMode(false));
            _miHwCustom = new ToolStripMenuItem("", null, (s, e) => SetHwCustomMode(true));
            _miHwCpuPct = new ToolStripMenuItem("", null, (s, e) => ToggleHwMetric("cpu_pct", !GetDisplayedMetricFlag("cpu_pct")));
            _miHwCpuTmp = new ToolStripMenuItem("", null, (s, e) => ToggleHwMetric("cpu_tmp", !GetDisplayedMetricFlag("cpu_tmp")));
            _miHwMemPct = new ToolStripMenuItem("", null, (s, e) => ToggleHwMetric("mem_pct", !GetDisplayedMetricFlag("mem_pct")));
            _miHwMemGb  = new ToolStripMenuItem("", null, (s, e) => ToggleHwMetric("mem_gb", !GetDisplayedMetricFlag("mem_gb")));
            _miHwDiskPct = new ToolStripMenuItem("", null, (s, e) => ToggleHwMetric("disk_pct", !GetDisplayedMetricFlag("disk_pct")));
            _miHwGpuPct = new ToolStripMenuItem("", null, (s, e) => ToggleHwMetric("gpu_pct", !GetDisplayedMetricFlag("gpu_pct")));
            _miHwGpuTmp = new ToolStripMenuItem("", null, (s, e) => ToggleHwMetric("gpu_tmp", !GetDisplayedMetricFlag("gpu_tmp")));
            _miHwItemsMenu.DropDownItems.Add(_miHwAuto);
            _miHwItemsMenu.DropDownItems.Add(_miHwCustom);
            _miHwItemsMenu.DropDownItems.Add(new ToolStripSeparator());
            _miHwItemsMenu.DropDownItems.Add(_miHwCpuPct);
            _miHwItemsMenu.DropDownItems.Add(_miHwCpuTmp);
            _miHwItemsMenu.DropDownItems.Add(_miHwMemPct);
            _miHwItemsMenu.DropDownItems.Add(_miHwMemGb);
            _miHwItemsMenu.DropDownItems.Add(_miHwDiskPct);
            _miHwItemsMenu.DropDownItems.Add(_miHwGpuPct);
            _miHwItemsMenu.DropDownItems.Add(_miHwGpuTmp);
            _miNetLeft = new ToolStripMenuItem("", null, (s, e) => { AssistSettings.NetMonitorLeft = !AssistSettings.NetMonitorLeft; AssistSettings.Save(); if (_netForm != null) _netForm.RepositionOnTaskbar(); SyncCheckStates(); }) { Checked = AssistSettings.NetMonitorLeft };
            _miThemeMenu = new ToolStripMenuItem("");
            _miThemes = new ToolStripMenuItem[6];
            for (int ti = 0; ti < 6; ti++)
            {
                int captured = ti;
                _miThemes[ti] = new ToolStripMenuItem("", null, (s, e) =>
                {
                    AssistSettings.NetThemeMode = AssistSettings.IndexToThemeMode(captured);
                    AssistSettings.Save();
                    RefreshNetAppearanceUi();
                    SyncCheckStates();
                });
                _miThemeMenu.DropDownItems.Add(_miThemes[ti]);
            }

            _miColorMenu = new ToolStripMenuItem("");
            _miColors = new ToolStripMenuItem[8];
            for (int ci = 0; ci < 8; ci++)
            {
                int captured = ci;
                _miColors[ci] = new ToolStripMenuItem("", null, (s, e) =>
                {
                    if (captured == 7)
                    {
                        if (!PickCustomNetColor()) return;
                    }
                    else
                    {
                        AssistSettings.NetColorMode = AssistSettings.IndexToColorMode(captured);
                        AssistSettings.Save();
                    }
                    RefreshNetAppearanceUi();
                    SyncCheckStates();
                });
                _miColorMenu.DropDownItems.Add(_miColors[ci]);
            }

            _miTaskMgr = new ToolStripMenuItem("", null, (s, e) => { try { Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true }); } catch { } });
            _miStartup = new ToolStripMenuItem("", null, (s, e) => { SetStartupEnabled(!IsStartupEnabled()); SyncCheckStates(); }) { Checked = IsStartupEnabled() };
            _miUpdate = new ToolStripMenuItem("", null, async (s, e) => await CheckForUpdatesAsync(false));
            _miReport = new ToolStripMenuItem("", null, (s, e) => OpenReportDialog("USER_REPORT", ""));
            _miLang = new ToolStripMenuItem("", null, (s, e) => ToggleLanguage());
            _miExit = new ToolStripMenuItem("", null, (s, e) => ExitCleanly());

            _menu.Items.Add(_miHeader);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miOpen);
            _menu.Items.Add(_miToggle);
            _menu.Items.Add(_miAutoLang);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miNetMon);
            _menu.Items.Add(_miHwMon);
            _menu.Items.Add(_miHwItemsMenu);
            _menu.Items.Add(_miNetLeft);
            _menu.Items.Add(_miThemeMenu);
            _menu.Items.Add(_miColorMenu);
            _menu.Items.Add(_miTaskMgr);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miStartup);
            _menu.Items.Add(_miUpdate);
            _menu.Items.Add(_miReport);
            _menu.Items.Add(_miLang);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miExit);

            _tray = new NotifyIcon { Icon = appIcon, ContextMenuStrip = _menu, Visible = true };
            _tray.DoubleClick += (s, e) => ShowStatusWindow();
            _tray.BalloonTipClicked += async (s, e) =>
            {
                if (_pendingUpdate != null && _pendingUpdate.UpdateAvailable)
                    await CheckForUpdatesAsync(false);
            };

            _netForm = new TaskbarNetSpeedForm(_menu, ShowStatusWindow);
            if (AssistSettings.ShowNetMonitor) _netForm.SetMonitorActive(true);

            // Watchdog timer ensures net speed widget recovers after explorer.exe restarts even if TaskbarCreated broadcast is delayed/blocked
            _netWatchdogTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            _netWatchdogTimer.Tick += (s, e) => EnsureNetFormAlive();
            _netWatchdogTimer.Start();

            // Auto-check updates 12s after startup + every 4 hours quietly in the background
            _updateStartupTimer = new System.Windows.Forms.Timer { Interval = 12000 };
            _updateStartupTimer.Tick += async (s, e) =>
            {
                _updateStartupTimer.Stop();
                await CheckForUpdatesAsync(true);
            };
            _updateStartupTimer.Start();

            _updatePeriodicTimer = new System.Windows.Forms.Timer { Interval = 4 * 60 * 60 * 1000 };
            _updatePeriodicTimer.Tick += async (s, e) => await CheckForUpdatesAsync(true);
            _updatePeriodicTimer.Start();

            ApplyLanguage();
            SyncCheckStates();

            FormClosing += (s, e) =>
            {
                if (!_exiting && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    HideToTray(true);
                }
            };
            FormClosed += (s, e) =>
            {
                try { _netWatchdogTimer.Stop(); _netWatchdogTimer.Dispose(); } catch { }
                try { _updateStartupTimer.Stop(); _updateStartupTimer.Dispose(); } catch { }
                try { _updatePeriodicTimer.Stop(); _updatePeriodicTimer.Dispose(); } catch { }
                try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { }
                try { if (_netForm != null) { _netForm.Close(); _netForm.Dispose(); } } catch { }
                _tray.Visible = false;
                _tray.Dispose();
            };
        }

        private CheckBox MakeHwItemCheck(string metricKey)
        {
            CheckBox chk = new CheckBox
            {
                UseMnemonic = false,
                ForeColor = AssistTheme.Text,
                Font = new Font("Segoe UI", Fp(8.2f)),
                BackColor = Color.Transparent
            };
            chk.CheckedChanged += (s, e) =>
            {
                if (_syncingUi) return;
                ToggleHwMetric(metricKey, chk.Checked);
            };
            _pnlHwItems.Controls.Add(chk);
            return chk;
        }

        private static bool GetDisplayedMetricFlag(string key)
        {
            if (AssistSettings.HwCustomMode)
            {
                if (key == "cpu_pct") return AssistSettings.HwShowCpuUsage;
                if (key == "cpu_tmp") return AssistSettings.HwShowCpuTemp;
                if (key == "mem_pct") return AssistSettings.HwShowMemUsage;
                if (key == "mem_gb") return AssistSettings.HwShowMemGb;
                if (key == "disk_pct") return AssistSettings.HwShowDiskUsage;
                if (key == "gpu_pct") return AssistSettings.HwShowGpuUsage;
                if (key == "gpu_tmp") return AssistSettings.HwShowGpuTemp;
                return false;
            }
            bool hasDgpu = HardwareMonitorEngine.HasDiscreteGpu;
            if (key == "cpu_pct" || key == "cpu_tmp" || key == "mem_pct" || key == "mem_gb") return true;
            if (key == "gpu_pct" || key == "gpu_tmp") return hasDgpu;
            return false;
        }

        private void SetHwCustomMode(bool custom)
        {
            if (custom && !AssistSettings.HwCustomMode)
                AssistSettings.ResetHwItemsToAutoDefaults();
            AssistSettings.HwCustomMode = custom;
            if (custom && !AssistSettings.ShowHwMonitor)
                AssistSettings.ShowHwMonitor = true;
            AssistSettings.Save();
            if (_netForm != null) _netForm.ApplyAppearance();
            SyncCheckStates();
        }

        private void ToggleHwMetric(string key, bool val)
        {
            if (!AssistSettings.ShowHwMonitor)
                AssistSettings.ShowHwMonitor = true;
            if (!AssistSettings.HwCustomMode)
            {
                AssistSettings.ResetHwItemsToAutoDefaults();
                AssistSettings.HwCustomMode = true;
            }
            if (key == "cpu_pct") AssistSettings.HwShowCpuUsage = val;
            else if (key == "cpu_tmp") AssistSettings.HwShowCpuTemp = val;
            else if (key == "mem_pct") AssistSettings.HwShowMemUsage = val;
            else if (key == "mem_gb") AssistSettings.HwShowMemGb = val;
            else if (key == "disk_pct") AssistSettings.HwShowDiskUsage = val;
            else if (key == "gpu_pct") AssistSettings.HwShowGpuUsage = val;
            else if (key == "gpu_tmp") AssistSettings.HwShowGpuTemp = val;
            AssistSettings.Save();
            if (_netForm != null) _netForm.ApplyAppearance();
            SyncCheckStates();
        }

        private Panel MakeCard(int x, int y, int w, int h)
        {
            Panel p = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = AssistTheme.Card };
            p.Paint += (s, e) => { using (Pen pen = new Pen(AssistTheme.CardBorder)) e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1); };
            Controls.Add(p);
            return p;
        }

        private Button MakeBtn(string text, int x, int y, int w, int h, Color bg)
        {
            Button b = new Button
            {
                Text = text, UseMnemonic = false, Location = new Point(x, y), Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = Color.White,
                Cursor = Cursors.Hand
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
                if (AssistSettings.ArabicUi) fl |= TextFormatFlags.RightToLeft;
                TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, txt, fl);
            };
            Controls.Add(b);
            return b;
        }

        private void ConvertTestBoxDirectly()
        {
            string input = _txtTest.SelectionLength > 0 ? _txtTest.SelectedText : _txtTest.Text;
            if (string.IsNullOrEmpty(input)) return;
            bool toAr;
            string converted = Arabic101Converter.ConvertSmart(input, out toAr);
            if (_txtTest.SelectionLength > 0)
            {
                int start = _txtTest.SelectionStart;
                _txtTest.SelectedText = converted;
                _txtTest.Select(start, converted.Length);
            }
            else
            {
                _txtTest.Text = converted;
                _txtTest.SelectAll();
            }
            if (AssistSettings.AutoSwitchLang && IsHandleCreated)
                SwitchWindowInputLanguage(Handle, toAr, _txtTest.Handle);
            _txtTest.Focus();
        }

        private void OpenReportDialog(string eventType, string crashDetails)
        {
            using (AssistReportDialog dlg = new AssistReportDialog(eventType, crashDetails, AssistSettings.ArabicUi))
                dlg.ShowDialog(Visible ? (IWin32Window)this : null);
        }

        private void RefreshUpdateButtonUi()
        {
            bool ar = AssistSettings.ArabicUi;
            if (_pendingUpdate != null && _pendingUpdate.UpdateAvailable)
            {
                _btnUpdate.BackColor = AssistTheme.Orange;
                _btnUpdate.Text = ar ? "تحديث!" : "Update!";
                _miUpdate.Text = ar ? ("يتوفر تحديث جديد (" + _pendingUpdate.LatestTag + ")...") : ("Update Available (" + _pendingUpdate.LatestTag + ")...");
            }
            else
            {
                _btnUpdate.BackColor = AssistTheme.SlateBtn;
                _btnUpdate.Text = ar ? "تحديث" : "Update";
                _miUpdate.Text = ar ? "التحقق من التحديثات..." : "Check for Updates...";
            }
        }

        private async Task CheckForUpdatesAsync(bool silent)
        {
            if (_checkingUpdate) return;
            _checkingUpdate = true;
            bool ar = AssistSettings.ArabicUi;
            if (!silent) _btnUpdate.Enabled = false;
            try
            {
                AssistDiagnostics.AssistUpdateInfo info = await AssistDiagnostics.CheckUpdateStatusAsync();
                if (IsDisposed || Disposing) return;
                if (!info.Success)
                {
                    if (!silent)
                        MessageBox.Show(ar ? "تعذّر التحقق من التحديثات الآن. تأكد من الإنترنت." : "Could not check for updates right now. Please check your internet connection.", "iBOGY Assist", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                if (info.UpdateAvailable)
                {
                    _pendingUpdate = info;
                    RefreshUpdateButtonUi();
                    string key = info.LatestTag + "|" + info.RemoteSha256;

                    if (silent)
                    {
                        if (!string.Equals(_notifiedUpdateKey, key, StringComparison.OrdinalIgnoreCase))
                        {
                            _notifiedUpdateKey = key;
                            _tray.ShowBalloonTip(6000, "iBOGY Assist",
                                ar ? ("يتوفر تحديث جديد (" + info.LatestTag + ") — اضغط هنا للتثبيت الآن.") : ("New update available (" + info.LatestTag + ") — click here to install now."),
                                ToolTipIcon.Info);
                        }
                        return;
                    }

                    DialogResult dr = MessageBox.Show(
                        ar
                            ? ("يتوفر إصدار جديد من iBOGY Assist (" + info.LatestTag + ").\r\nهل تريد تحميله وتثبيته الآن تلقائياً؟")
                            : ("A new iBOGY Assist update is available (" + info.LatestTag + ").\r\nDownload and install it automatically now?"),
                        "iBOGY Assist Update", MessageBoxButtons.YesNo, MessageBoxIcon.Information);

                    if (dr == DialogResult.Yes)
                    {
                        string curExe = Application.ExecutablePath;
                        string dir = Path.GetDirectoryName(curExe) ?? Environment.CurrentDirectory;
                        try { string probe = Path.Combine(dir, ".ibogy_utest"); File.WriteAllText(probe, "1"); File.Delete(probe); }
                        catch { dir = Path.GetTempPath(); }
                        string tempUpdateExe = Path.Combine(dir, "iBogyAssist_update.exe");
                        bool ok = await AssistDiagnostics.DownloadVerifiedUpdateAsync(info.DownloadUrl, info.RemoteSha256, tempUpdateExe);
                        if (IsDisposed || Disposing) return;
                        if (!ok)
                        {
                            DialogResult openWeb = MessageBox.Show(
                                ar ? "تعذّر التحميل التلقائي. هل تريد فتح صفحة التحديث على GitHub؟" : "Automatic download failed. Open the GitHub Releases page instead?",
                                "iBOGY Assist", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                            if (openWeb == DialogResult.Yes)
                                Process.Start(new ProcessStartInfo(info.ReleasePageUrl) { UseShellExecute = true });
                            return;
                        }

                        int myPid = Process.GetCurrentProcess().Id;
                        string args = "--apply-update \"" + curExe + "\" --wait-pid " + myPid + (Visible ? "" : " --silent");
                        _exiting = true;
                        try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { }
                        try { _netForm.Close(); _netForm.Dispose(); } catch { }
                        _tray.Visible = false;
                        AssistProgram.ReleaseSingleInstanceMutex();
                        Process.Start(new ProcessStartInfo(tempUpdateExe, args) { UseShellExecute = true });
                        Application.Exit();
                    }
                }
                else
                {
                    _pendingUpdate = null;
                    RefreshUpdateButtonUi();
                    if (!silent)
                    {
                        MessageBox.Show(
                            ar ? ("أنت تستخدم أحدث إصدار بالفعل (v" + AssistSettings.Version + ").") : ("You are already on the latest version (v" + AssistSettings.Version + ")."),
                            "iBOGY Assist", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            }
            catch
            {
                if (!silent)
                    MessageBox.Show(ar ? "تعذّر الاتصال بـ GitHub. تأكد من الإنترنت." : "Could not reach GitHub. Please check your internet connection.", "iBOGY Assist", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                _checkingUpdate = false;
                if (!silent && !IsDisposed) _btnUpdate.Enabled = true;
            }
        }

        private bool PickCustomNetColor()
        {
            using (ColorDialog cd = new ColorDialog())
            {
                cd.FullOpen = true;
                cd.Color = AssistSettings.ResolveNetTextColor(AssistSettings.IsLightTaskbar());
                if (cd.ShowDialog(this) == DialogResult.OK)
                {
                    AssistSettings.NetCustomColor = Color.FromArgb(255, cd.Color.R, cd.Color.G, cd.Color.B);
                    AssistSettings.NetColorMode = "custom";
                    AssistSettings.Save();
                    return true;
                }
            }
            return false;
        }

        private void RefreshNetAppearanceUi()
        {
            try { _pnlColorSwatch.BackColor = AssistSettings.ResolveNetTextColor(AssistSettings.IsLightTaskbar()); } catch { }
            if (_netForm != null) _netForm.ApplyAppearance();
        }

        private void ToggleLanguage()
        {
            AssistSettings.ArabicUi = !AssistSettings.ArabicUi;
            AssistSettings.Save();
            ApplyLanguage();
            SyncCheckStates();
        }

        private void ApplyLanguage()
        {
            bool ar = AssistSettings.ArabicUi;
            RightToLeft rtl = ar ? RightToLeft.Yes : RightToLeft.No;
            ContentAlignment align = ar ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;

            _lblStatus.RightToLeft = rtl;
            _lblCardKbTitle.RightToLeft = rtl;
            _lblHotkey.RightToLeft = rtl;
            _lblTestHint.RightToLeft = rtl;
            _chkEnabled.RightToLeft = rtl;
            _chkAutoLang.RightToLeft = rtl;
            _lblCardNetTitle.RightToLeft = rtl;
            _chkNetMon.RightToLeft = rtl;
            _chkHwMon.RightToLeft = rtl;
            _chkHwCpuPct.RightToLeft = rtl;
            _chkHwCpuTmp.RightToLeft = rtl;
            _chkHwMemPct.RightToLeft = rtl;
            _chkHwMemGb.RightToLeft = rtl;
            _chkHwDiskPct.RightToLeft = rtl;
            _chkHwGpuPct.RightToLeft = rtl;
            _chkHwGpuTmp.RightToLeft = rtl;
            _chkNetLeft.RightToLeft = rtl;
            _lblTheme.RightToLeft = rtl;
            _lblUnit.RightToLeft = rtl;
            _lblColor.RightToLeft = rtl;
            _lblFontSize.RightToLeft = rtl;
            _lblCardSupTitle.RightToLeft = rtl;
            _chkStartup.RightToLeft = rtl;
            _lblIdleNote.RightToLeft = rtl;
            _menu.RightToLeft = rtl;

            _lblCardKbTitle.TextAlign = align;
            _lblHotkey.TextAlign = align;
            _lblTestHint.TextAlign = align;
            _lblCardNetTitle.TextAlign = align;
            _lblTheme.TextAlign = align;
            _lblUnit.TextAlign = align;
            _lblColor.TextAlign = align;
            _lblFontSize.TextAlign = align;
            _lblCardSupTitle.TextAlign = align;
            _lblIdleNote.TextAlign = align;

            if (ar)
            {
                _lblBrand.Text = "iBOGY Assist";
                Text = "iBOGY Assist v" + AssistSettings.Version + " — مساعد الكيبورد وسرعة الإنترنت";
                _btnUpdate.Text = "تحديث";
                _btnLang.Text = "English";
                _lblCardKbTitle.Text = "مصحح الكيبورد الذكي";
                _lblHotkey.Text = "اختصار التحويل:";
                _btnTry.Text = "جرّب";
                _chkEnabled.Text = "تفعيل مصحح الكيبورد";
                _chkAutoLang.Text = "تبديل لغة الكيبورد تلقائياً";
                _lblCardNetTitle.Text = "مراقب السرعة والجهاز في شريط المهام";
                _chkNetMon.Text = "إظهار سرعة الإنترنت في شريط المهام";
                _chkHwMon.Text = "إظهار استهلاك وحرارة الجهاز";
                _chkHwCpuPct.Text = "معالج %";
                _chkHwCpuTmp.Text = "حرارة CPU";
                _chkHwMemPct.Text = "رام %";
                _chkHwMemGb.Text = "رام GB";
                _chkHwDiskPct.Text = "هارد %";
                _chkHwGpuPct.Text = "كارت %";
                _chkHwGpuTmp.Text = "حرارة GPU";
                _chkNetLeft.Text = "الوضع على يسار شريط المهام (مناسب لويندوز 11)";
                _lblTheme.Text = "السمة:";
                _lblUnit.Text = "وحدة السرعة:";
                _lblColor.Text = "اللون:";
                _lblFontSize.Text = "الحجم:";
                _lblCardSupTitle.Text = "التشغيل والدعم";
                _chkStartup.Text = "التشغيل تلقائياً مع الويندوز (موصى به)";
                _btnReport.Text = "إبلاغ عن مشكلة";
                _lblIdleNote.Text = "يعمل بهدوء في الخلفية بدون استهلاك موارد";
                _btnHide.Text = "تصغير جنب الساعة";
                _btnExit.Text = "إغلاق";

                _miHeader.Text = "iBOGY Assist v" + AssistSettings.Version;
                _miOpen.Text = "فتح الإعدادات والتجربة...";
                _miAutoLang.Text = "تبديل لغة الكيبورد تلقائياً";
                _miNetMon.Text = "إظهار سرعة الإنترنت في شريط المهام";
                _miHwMon.Text = "إظهار مراقب الجهاز";
                _miHwItemsMenu.Text = "تخصيص عناصر المراقبة";
                _miHwAuto.Text = "تلقائي (الافتراضي)";
                _miHwCustom.Text = "يدوي (اختيار مخصص)";
                _miHwCpuPct.Text = "المعالج (CPU %)";
                _miHwCpuTmp.Text = "حرارة المعالج (CPU °C)";
                _miHwMemPct.Text = "الرام (MEM %)";
                _miHwMemGb.Text = "الرام المستخدمة (GB)";
                _miHwDiskPct.Text = "استهلاك الهارد (Disk %)";
                _miHwGpuPct.Text = "كارت الشاشة (GPU %)";
                _miHwGpuTmp.Text = "حرارة الكارت (GPU °C)";
                _miNetLeft.Text = "الوضع على يسار شريط المهام (ويندوز 11)";
                _miThemeMenu.Text = "سمة مراقب الشريط";
                _miThemes[0].Text = "شفاف (مدمج مع الشريط)";
                _miThemes[1].Text = "كبسولة داكنة";
                _miThemes[2].Text = "كبسولة فاتحة";
                _miThemes[3].Text = "كبسولة iBOGY البرتقالية";
                _miThemes[4].Text = "زجاجي شفاف هادئ";
                _miThemes[5].Text = "كبسولة تيل عصرية";
                _miColorMenu.Text = "لون الخط";
                _miColors[0].Text = "تلقائي (تباين ذكي)";
                _miColors[1].Text = "أبيض";
                _miColors[2].Text = "أسود";
                _miColors[3].Text = "برتقالي iBOGY";
                _miColors[4].Text = "سماوي";
                _miColors[5].Text = "أخضر نعناعي";
                _miColors[6].Text = "ذهبي";
                _miColors[7].Text = "لون مخصص...";
                _miTaskMgr.Text = "فتح مدير المهام (Task Manager)";
                _miStartup.Text = "التشغيل مع الويندوز (موصى به)";
                _miUpdate.Text = "التحقق من التحديثات...";
                _miReport.Text = "إبلاغ عن مشكلة...";
                _miLang.Text = "English (الإنجليزية)";
                _miExit.Text = "إغلاق";
            }
            else
            {
                Text = "iBOGY Assist v" + AssistSettings.Version + " — Keyboard Fixer & System Monitor";
                _btnUpdate.Text = "Update";
                _btnLang.Text = "العربية";
                _lblCardKbTitle.Text = "Smart Keyboard Fixer";
                _lblHotkey.Text = "Shortcut:";
                _btnTry.Text = "Try";
                _chkEnabled.Text = "Enable Keyboard Fixer";
                _chkAutoLang.Text = "Auto-switch language";
                _lblCardNetTitle.Text = "Taskbar System & Net Monitor";
                _chkNetMon.Text = "Show Internet speed on taskbar";
                _chkHwMon.Text = "Show hardware monitor";
                _chkHwCpuPct.Text = "CPU %";
                _chkHwCpuTmp.Text = "CPU °C";
                _chkHwMemPct.Text = "RAM %";
                _chkHwMemGb.Text = "RAM GB";
                _chkHwDiskPct.Text = "Disk %";
                _chkHwGpuPct.Text = "GPU %";
                _chkHwGpuTmp.Text = "GPU °C";
                _chkNetLeft.Text = "Place on left side of taskbar (Windows 11)";
                _lblTheme.Text = "Theme:";
                _lblUnit.Text = "Speed Unit:";
                _lblColor.Text = "Color:";
                _lblFontSize.Text = "Font Size:";
                _lblCardSupTitle.Text = "Startup & Support";
                _chkStartup.Text = "Start automatically with Windows (Recommended)";
                _btnReport.Text = "Report a Problem";
                _lblIdleNote.Text = "Lightweight & silent in the background";
                _btnHide.Text = "Minimize to Tray";
                _btnExit.Text = "Exit";

                _miHeader.Text = "iBOGY Assist v" + AssistSettings.Version;
                _miOpen.Text = "Open Settings & Test...";
                _miAutoLang.Text = "Auto-switch keyboard language";
                _miNetMon.Text = "Show Internet speed on taskbar";
                _miHwMon.Text = "Show hardware monitor";
                _miHwItemsMenu.Text = "Customize monitor items";
                _miHwAuto.Text = "Auto (Default)";
                _miHwCustom.Text = "Custom (Manual)";
                _miHwCpuPct.Text = "CPU Usage (%)";
                _miHwCpuTmp.Text = "CPU Temp (°C)";
                _miHwMemPct.Text = "RAM Usage (%)";
                _miHwMemGb.Text = "RAM Used (GB)";
                _miHwDiskPct.Text = "Disk Usage (%)";
                _miHwGpuPct.Text = "GPU Usage (%)";
                _miHwGpuTmp.Text = "GPU Temp (°C)";
                _miNetLeft.Text = "Place on left side of taskbar (Win 11)";
                _miThemeMenu.Text = "Taskbar Theme";
                _miThemes[0].Text = "Transparent (Native)";
                _miThemes[1].Text = "Dark Capsule";
                _miThemes[2].Text = "Light Capsule";
                _miThemes[3].Text = "iBOGY Orange Capsule";
                _miThemes[4].Text = "Frosted Glass";
                _miThemes[5].Text = "Cyber Teal Capsule";
                _miColorMenu.Text = "Text Color";
                _miColors[0].Text = "Auto (Smart Contrast)";
                _miColors[1].Text = "White";
                _miColors[2].Text = "Black";
                _miColors[3].Text = "iBOGY Orange";
                _miColors[4].Text = "Sky Cyan";
                _miColors[5].Text = "Mint Green";
                _miColors[6].Text = "Warm Gold";
                _miColors[7].Text = "Custom...";
                _miTaskMgr.Text = "Open Task Manager";
                _miStartup.Text = "Start with Windows (Recommended)";
                _miUpdate.Text = "Check for Updates...";
                _miReport.Text = "Report a Problem...";
                _miLang.Text = "العربية (Arabic)";
                _miExit.Text = "Exit";
            }

            _syncingUi = true;
            try
            {
                int hwModeIdx = AssistSettings.HwCustomMode ? 1 : 0;
                _cmbHwMode.Items.Clear();
                if (ar) _cmbHwMode.Items.AddRange(new object[] { "تلقائي (الافتراضي)", "يدوي (مخصص)" });
                else _cmbHwMode.Items.AddRange(new object[] { "Auto (Default)", "Custom (Manual)" });
                _cmbHwMode.SelectedIndex = hwModeIdx;

                int themeIdx = AssistSettings.ThemeModeToIndex(AssistSettings.NetThemeMode);
                _cmbTheme.Items.Clear();
                if (ar) _cmbTheme.Items.AddRange(new object[] { "شفاف (مدمج مع الشريط)", "كبسولة داكنة", "كبسولة فاتحة", "كبسولة iBOGY البرتقالية", "زجاجي شفاف هادئ", "كبسولة تيل عصرية" });
                else _cmbTheme.Items.AddRange(new object[] { "Transparent (Native)", "Dark Capsule", "Light Capsule", "iBOGY Orange Capsule", "Frosted Glass", "Cyber Teal Capsule" });
                _cmbTheme.SelectedIndex = Math.Max(0, Math.Min(5, themeIdx));

                int unitIdx = _cmbUnit.SelectedIndex < 0 ? (AssistSettings.AutoUnit ? 1 : 0) : _cmbUnit.SelectedIndex;
                _cmbUnit.Items.Clear();
                if (ar) _cmbUnit.Items.AddRange(new object[] { "ثابت (KB/s)", "تلقائي (KB/s - MB/s)" });
                else _cmbUnit.Items.AddRange(new object[] { "Fixed (KB/s)", "Auto (KB/s - MB/s)" });
                _cmbUnit.SelectedIndex = Math.Max(0, Math.Min(1, unitIdx));

                int colIdx = AssistSettings.ColorModeToIndex(AssistSettings.NetColorMode);
                _cmbColor.Items.Clear();
                if (ar) _cmbColor.Items.AddRange(new object[] { "تلقائي (تباين ذكي)", "أبيض", "أسود", "برتقالي iBOGY", "سماوي", "أخضر نعناعي", "ذهبي", "لون مخصص..." });
                else _cmbColor.Items.AddRange(new object[] { "Auto (Smart Contrast)", "White", "Black", "iBOGY Orange", "Sky Cyan", "Mint Green", "Warm Gold", "Custom..." });
                _cmbColor.SelectedIndex = Math.Max(0, Math.Min(7, colIdx));
                _pnlColorSwatch.BackColor = AssistSettings.ResolveNetTextColor(AssistSettings.IsLightTaskbar());
            }
            finally { _syncingUi = false; }

            ApplyScaledBounds();
            if (ar)
            {
                _lblCardKbTitle.TextAlign = ContentAlignment.MiddleRight;
                _lblCardNetTitle.TextAlign = ContentAlignment.MiddleRight;
                _lblCardSupTitle.TextAlign = ContentAlignment.MiddleRight;
                _lblHotkey.TextAlign = ContentAlignment.MiddleRight;
                _lblTheme.TextAlign = ContentAlignment.MiddleRight;
                _lblUnit.TextAlign = ContentAlignment.MiddleRight;
            }
            UpdateStatusUi();
            RefreshUpdateButtonUi();
            if (Visible) EnsureComboBoxesVisible();
        }

        private void EnsureComboBoxesVisible()
        {
            ComboBox[] cmbs = new ComboBox[] { _cmbHotkey, _cmbHwMode, _cmbTheme, _cmbUnit, _cmbColor, _cmbFontSize };
            for (int i = 0; i < cmbs.Length; i++)
            {
                if (cmbs[i] == null) continue;
                cmbs[i].Visible = true;
                if (IsHandleCreated && Visible) ShowWindow(cmbs[i].Handle, 5);
                cmbs[i].Invalidate();
                cmbs[i].Update();
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            EnsureComboBoxesVisible();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!_allowShow && value)
            {
                if (!IsHandleCreated) CreateHandle();
                base.SetVisibleCore(false);
                return;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                if (WM_SHOW_ASSIST != 0) ChangeWindowMessageFilterEx(Handle, WM_SHOW_ASSIST, 1, IntPtr.Zero);
                if (WM_TASKBARCREATED != 0) ChangeWindowMessageFilterEx(Handle, WM_TASKBARCREATED, 1, IntPtr.Zero);
            }
            catch { }
            RegisterGlobalShortcut(_silentStart, true);
        }

        public static void BroadcastShowExisting()
        {
            try { if (WM_SHOW_ASSIST != 0) PostMessage(HWND_BROADCAST, WM_SHOW_ASSIST, IntPtr.Zero, IntPtr.Zero); } catch { }
        }

        internal void ShowStatusWindow()
        {
            _allowShow = true;
            SyncCheckStates();
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            EnsureComboBoxesVisible();
            Activate(); BringToFront(); TopMost = true; TopMost = false;
        }

        private void HideToTray(bool showBalloon)
        {
            _allowShow = false;
            Hide();
            if (showBalloon)
            {
                _tray.ShowBalloonTip(2500, "iBOGY Assist v" + AssistSettings.Version,
                    AssistSettings.ArabicUi ? ("يعمل في الخلفية — " + _shortcutLabel) : ("Running quietly in tray — " + _shortcutLabel),
                    ToolTipIcon.Info);
            }
        }

        private void ExitCleanly()
        {
            _exiting = true;
            try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { }
            try { _netForm.Close(); _netForm.Dispose(); } catch { }
            _tray.Visible = false;
            Application.Exit();
        }

        private void SyncCheckStates()
        {
            _syncingUi = true;
            try
            {
                bool st = IsStartupEnabled();
                _chkEnabled.Checked = _enabled; _miToggle.Checked = _enabled;
                _chkAutoLang.Checked = AssistSettings.AutoSwitchLang; _miAutoLang.Checked = AssistSettings.AutoSwitchLang;
                _chkNetMon.Checked = AssistSettings.ShowNetMonitor; _miNetMon.Checked = AssistSettings.ShowNetMonitor;
                _chkHwMon.Checked = AssistSettings.ShowHwMonitor; _miHwMon.Checked = AssistSettings.ShowHwMonitor;
                _cmbHwMode.SelectedIndex = AssistSettings.HwCustomMode ? 1 : 0;
                _miHwAuto.Checked = !AssistSettings.HwCustomMode;
                _miHwCustom.Checked = AssistSettings.HwCustomMode;

                bool cPct = GetDisplayedMetricFlag("cpu_pct");
                bool cTmp = GetDisplayedMetricFlag("cpu_tmp");
                bool mPct = GetDisplayedMetricFlag("mem_pct");
                bool mGb  = GetDisplayedMetricFlag("mem_gb");
                bool dPct = GetDisplayedMetricFlag("disk_pct");
                bool gPct = GetDisplayedMetricFlag("gpu_pct");
                bool gTmp = GetDisplayedMetricFlag("gpu_tmp");
                _chkHwCpuPct.Checked = cPct; _miHwCpuPct.Checked = cPct;
                _chkHwCpuTmp.Checked = cTmp; _miHwCpuTmp.Checked = cTmp;
                _chkHwMemPct.Checked = mPct; _miHwMemPct.Checked = mPct;
                _chkHwMemGb.Checked  = mGb;  _miHwMemGb.Checked  = mGb;
                _chkHwDiskPct.Checked = dPct; _miHwDiskPct.Checked = dPct;
                _chkHwGpuPct.Checked = gPct; _miHwGpuPct.Checked = gPct;
                _chkHwGpuTmp.Checked = gTmp; _miHwGpuTmp.Checked = gTmp;

                _chkNetLeft.Checked = AssistSettings.NetMonitorLeft; _miNetLeft.Checked = AssistSettings.NetMonitorLeft;
                int tIdx = AssistSettings.ThemeModeToIndex(AssistSettings.NetThemeMode);
                if (_cmbTheme.SelectedIndex != tIdx) _cmbTheme.SelectedIndex = tIdx;
                for (int ti = 0; ti < _miThemes.Length; ti++) _miThemes[ti].Checked = (ti == tIdx);
                int cIdx = AssistSettings.ColorModeToIndex(AssistSettings.NetColorMode);
                if (_cmbColor.SelectedIndex != cIdx) _cmbColor.SelectedIndex = cIdx;
                for (int ci = 0; ci < _miColors.Length; ci++) _miColors[ci].Checked = (ci == cIdx);
                _chkStartup.Checked = st; _miStartup.Checked = st;
            }
            finally { _syncingUi = false; }
        }

        private void SetEnabledState(bool enable)
        {
            _enabled = enable;
            if (_enabled) RegisterGlobalShortcut(true, false);
            else { try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { } _hotkeyOk = false; UpdateStatusUi(); }
            SyncCheckStates();
        }

        private void RegisterGlobalShortcut(bool silent, bool allowFallback)
        {
            try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { }
            uint[] mods = new uint[] { MOD_CONTROL, MOD_CONTROL | MOD_SHIFT, MOD_ALT, 0 };
            uint[] vks = new uint[] { VK_OEM_3, VK_OEM_3, VK_OEM_3, VK_PAUSE };
            string[] names = new string[] { "Ctrl + ~ (ذ)", "Ctrl + Shift + ~ (ذ)", "Alt + ~ (ذ)", "Pause / Break" };

            int startIdx = (AssistSettings.HotkeyIndex >= 0 && AssistSettings.HotkeyIndex < mods.Length) ? AssistSettings.HotkeyIndex : 0;
            bool ok = RegisterHotKey(Handle, HOTKEY_ID, mods[startIdx] | MOD_NOREPEAT, vks[startIdx]);
            int chosen = startIdx;

            if (!ok && allowFallback)
            {
                for (int i = 0; i < mods.Length; i++)
                {
                    if (i == startIdx) continue;
                    if (RegisterHotKey(Handle, HOTKEY_ID, mods[i] | MOD_NOREPEAT, vks[i])) { ok = true; chosen = i; break; }
                }
            }

            _hotkeyOk = ok;
            if (ok)
            {
                AssistSettings.HotkeyIndex = chosen;
                _activeVk = vks[chosen];
                _shortcutLabel = names[chosen];
                _syncingUi = true;
                try { if (_cmbHotkey.SelectedIndex != chosen) _cmbHotkey.SelectedIndex = chosen; } finally { _syncingUi = false; }
                AssistDiagnostics.RecordEvent("Hotkey registered: " + _shortcutLabel);
            }
            else
            {
                _shortcutLabel = names[startIdx] + " (In Use!)";
                AssistDiagnostics.RecordEvent("Hotkey busy: " + names[startIdx]);
            }

            UpdateStatusUi();
            RefreshUpdateButtonUi();
            if (!silent && ok)
            {
                _tray.ShowBalloonTip(3000, "iBOGY Assist v" + AssistSettings.Version,
                    AssistSettings.ArabicUi ? ("ظلّل أي نص واضغط " + _shortcutLabel) : ("Select any text and press " + _shortcutLabel),
                    ToolTipIcon.Info);
            }
        }

        private void UpdateStatusUi()
        {
            bool ar = AssistSettings.ArabicUi;
            if (!_enabled)
            {
                _statusPill.BackColor = AssistTheme.GrayPill;
                _lblStatus.Text = ar ? "● متوقف مؤقتاً" : "● Paused";
            }
            else if (_hotkeyOk)
            {
                _statusPill.BackColor = AssistTheme.Green;
                _lblStatus.Text = ar ? ("● شغّال الآن — \u200E" + _shortcutLabel) : ("● Active — " + _shortcutLabel);
            }
            else
            {
                _statusPill.BackColor = AssistTheme.Red;
                _lblStatus.Text = ar ? "● الاختصار مستخدم — اختر غيره" : "● Hotkey Busy — Pick another";
            }

            _lblTestHint.Text = ar
                ? ("ظلّل النص فوق واضغط " + _shortcutLabel + " أو زر «جرّب».")
                : ("Select text above and press " + _shortcutLabel + " or click Try.");

            _miToggle.Checked = _enabled;
            _miToggle.Text = ar ? (_enabled ? ("مفعّل الآن (" + _shortcutLabel + ")") : "متوقف مؤقتاً") : (_enabled ? ("Enabled (" + _shortcutLabel + ")") : "Paused");
            string tip = "iBOGY Assist v" + AssistSettings.Version + " — " + (_enabled && _hotkeyOk ? _shortcutLabel : (ar ? "متوقف" : "Paused"));
            _tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        public static void CleanupLegacyStartupValue()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunRegKey, true))
                    if (k != null) k.DeleteValue(LegacyRunValueName, false);
            }
            catch { }
        }

        public static bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunRegKey, false))
                {
                    if (k == null) return false;
                    return !string.IsNullOrWhiteSpace(Convert.ToString(k.GetValue(RunValueName, "") ?? ""));
                }
            }
            catch { return false; }
        }

        public static void SetStartupEnabled(bool enable)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunRegKey, true))
                {
                    if (k == null) return;
                    if (enable)
                    {
                        k.SetValue(RunValueName, "\"" + Application.ExecutablePath + "\" --silent", RegistryValueKind.String);
                        k.DeleteValue(LegacyRunValueName, false);
                    }
                    else
                    {
                        k.DeleteValue(RunValueName, false);
                    }
                }
            }
            catch { }
        }

        private void RecreateNetForm()
        {
            if (IsDisposed || Disposing) return;
            try
            {
                if (_netForm != null)
                {
                    try { _netForm.Close(); } catch { }
                    try { _netForm.Dispose(); } catch { }
                }
            }
            catch { }
            _netForm = null;

            _netForm = new TaskbarNetSpeedForm(_menu, ShowStatusWindow);
            if (AssistSettings.ShowNetMonitor)
            {
                _netForm.SetMonitorActive(true);
                _netForm.ApplyAppearance();
            }
            try { if (_tray != null) _tray.Visible = true; } catch { }
        }

        private void EnsureNetFormAlive()
        {
            if (IsDisposed || Disposing || !AssistSettings.ShowNetMonitor) return;
            IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
            if (trayWnd == IntPtr.Zero) return;

            bool broken = (_netForm == null || _netForm.IsDisposed || !_netForm.IsHandleCreated || _netForm.LastHwnd == IntPtr.Zero || !IsWindow(_netForm.LastHwnd));
            if (broken)
            {
                RecreateNetForm();
                return;
            }
            if (GetAncestor(_netForm.LastHwnd, 1) != trayWnd)
            {
                try { _netForm.RepositionOnTaskbar(); } catch { }
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (WM_TASKBARCREATED != 0 && (uint)m.Msg == WM_TASKBARCREATED)
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(new Action(RecreateNetForm));
                return;
            }
            if (WM_SHOW_ASSIST != 0 && (uint)m.Msg == WM_SHOW_ASSIST)
            {
                if (IsHandleCreated) BeginInvoke(new Action(ShowStatusWindow));
                return;
            }
            if (m.Msg == WM_DPICHANGED)
            {
                int newDpi = m.WParam.ToInt32() & 0xFFFF;
                if (newDpi >= 72 && newDpi <= 480)
                {
                    _scale = newDpi / 96.0;
                    int ih = Math.Max(18, S(20));
                    _cmbHotkey.ItemHeight = ih;
                    _cmbHwMode.ItemHeight = ih;
                    _cmbTheme.ItemHeight = ih;
                    _cmbUnit.ItemHeight = ih;
                    _cmbColor.ItemHeight = ih;
                    _cmbFontSize.ItemHeight = ih;
                    ApplyScaledBounds();
                    EnsureComboBoxesVisible();
                }
                return;
            }
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
            {
                if (_enabled && !_busy) BeginInvoke(new Action(async () => await ProcessSelectedTextSwapAsync()));
                return;
            }
            base.WndProc(ref m);
        }

        private async Task ProcessSelectedTextSwapAsync()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                IntPtr fgWnd = GetForegroundWindow();
                if (fgWnd == IntPtr.Zero) return;

                IntPtr initialFocusWnd = IntPtr.Zero;
                IntPtr initialActiveWnd = IntPtr.Zero;
                try
                {
                    GUITHREADINFO gtiPre = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
                    if (GetGUIThreadInfo(0, ref gtiPre))
                    {
                        initialFocusWnd = gtiPre.hwndFocus;
                        initialActiveWnd = gtiPre.hwndActive;
                    }
                }
                catch { }

                if (IsHandleCreated && fgWnd == Handle)
                {
                    if (_txtTest != null && !string.IsNullOrEmpty(_txtTest.Text))
                    {
                        bool hasSel = _txtTest.SelectionLength > 0;
                        string sel = hasSel ? _txtTest.SelectedText : _txtTest.Text;
                        if (!string.IsNullOrEmpty(sel))
                        {
                            bool toArLocal;
                            string convLocal = Arabic101Converter.ConvertSmart(sel, out toArLocal);
                            if (!string.Equals(convLocal, sel, StringComparison.Ordinal))
                            {
                                if (hasSel)
                                {
                                    int start = _txtTest.SelectionStart;
                                    _txtTest.SelectedText = convLocal;
                                    _txtTest.Select(start, convLocal.Length);
                                }
                                else
                                {
                                    _txtTest.Text = convLocal;
                                    _txtTest.SelectAll();
                                }
                            }
                            if (AssistSettings.AutoSwitchLang) SwitchWindowInputLanguage(Handle, toArLocal, _txtTest.Handle);
                        }
                    }
                    return;
                }

                int[] watchKeys = new int[] { (int)_activeVk, VK_LCONTROL, VK_RCONTROL, VK_LSHIFT, VK_RSHIFT, VK_LMENU, VK_RMENU };
                for (int w = 0; w < 30; w++)
                {
                    bool anyDown = false;
                    for (int k = 0; k < watchKeys.Length; k++) if ((GetAsyncKeyState(watchKeys[k]) & 0x8000) != 0) { anyDown = true; break; }
                    if (!anyDown) break;
                    await Task.Delay(15);
                }

                IDataObject backupData = null; string backupText = null; bool hadText = false;
                try
                {
                    if (Clipboard.ContainsText(TextDataFormat.UnicodeText)) { hadText = true; backupText = Clipboard.GetText(TextDataFormat.UnicodeText); }
                    else backupData = Clipboard.GetDataObject();
                }
                catch { }

                uint seqBefore = GetClipboardSequenceNumber();
                SendCtrlKey(VK_C);

                bool copied = false;
                for (int i = 0; i < 30; i++)
                {
                    await Task.Delay(15);
                    if (GetClipboardSequenceNumber() != seqBefore) { copied = true; break; }
                }
                if (!copied) return;

                string selected = null;
                try { if (Clipboard.ContainsText(TextDataFormat.UnicodeText)) selected = Clipboard.GetText(TextDataFormat.UnicodeText); } catch { }
                if (string.IsNullOrEmpty(selected)) { RestoreClipboard(hadText, backupText, backupData); return; }

                bool toArabic;
                string converted = Arabic101Converter.ConvertSmart(selected, out toArabic);
                if (string.Equals(converted, selected, StringComparison.Ordinal)) { RestoreClipboard(hadText, backupText, backupData); return; }

                bool setOk = false;
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    bool retry = false;
                    try { Clipboard.SetText(converted, TextDataFormat.UnicodeText); setOk = true; break; }
                    catch { retry = true; }
                    if (retry) await Task.Delay(25);
                }
                if (setOk) { await Task.Delay(20); SendCtrlKey(VK_V); await Task.Delay(220); }

                RestoreClipboard(hadText, backupText, backupData);
                if (AssistSettings.AutoSwitchLang && fgWnd != IntPtr.Zero)
                    SwitchWindowInputLanguage(fgWnd, toArabic, initialFocusWnd != IntPtr.Zero ? initialFocusWnd : initialActiveWnd);
            }
            catch (Exception ex) { AssistDiagnostics.RecordEvent("Swap error: " + ex.Message); }
            finally { _busy = false; }
        }

        private static void RestoreClipboard(bool hadText, string backupText, IDataObject backupData)
        {
            try
            {
                if (hadText && backupText != null) Clipboard.SetText(backupText, TextDataFormat.UnicodeText);
                else if (backupData != null) Clipboard.SetDataObject(backupData, true);
                else Clipboard.Clear();
            }
            catch { }
        }

        private static void SendCtrlKey(ushort vkLetter)
        {
            List<INPUT> rel = new List<INPUT>(6);
            ushort[] mods = new ushort[] { VK_LCONTROL, VK_RCONTROL, VK_LSHIFT, VK_RSHIFT, VK_LMENU, VK_RMENU };
            for (int i = 0; i < mods.Length; i++) if ((GetAsyncKeyState(mods[i]) & 0x8000) != 0) rel.Add(MakeKey(mods[i], true));
            if (rel.Count > 0) { INPUT[] ra = rel.ToArray(); SendInput((uint)ra.Length, ra, Marshal.SizeOf(typeof(INPUT))); Thread.Sleep(25); }
            SendSingleKey(VK_LCONTROL, false); Thread.Sleep(20);
            SendSingleKey(vkLetter, false); Thread.Sleep(20);
            SendSingleKey(vkLetter, true); Thread.Sleep(20);
            SendSingleKey(VK_LCONTROL, true);
        }

        private static void SendSingleKey(ushort vk, bool keyUp)
        {
            INPUT[] arr = new INPUT[] { MakeKey(vk, keyUp) };
            SendInput(1, arr, Marshal.SizeOf(typeof(INPUT)));
        }

        private static INPUT MakeKey(ushort vk, bool keyUp)
        {
            INPUT inp = new INPUT();
            inp.type = INPUT_KEYBOARD;
            inp.U.ki.wVk = vk;
            inp.U.ki.wScan = (ushort)MapVirtualKey(vk, 0);
            inp.U.ki.dwFlags = keyUp ? KEYEVENTF_KEYUP : 0;
            return inp;
        }

        private static void AddUniqueHwnd(List<IntPtr> list, IntPtr h)
        {
            if (h != IntPtr.Zero && !list.Contains(h)) list.Add(h);
        }

        internal static void SwitchWindowInputLanguage(IntPtr fgWnd, bool wantArabic)
        {
            SwitchWindowInputLanguage(fgWnd, wantArabic, IntPtr.Zero);
        }

        internal static void SwitchWindowInputLanguage(IntPtr fgWnd, bool wantArabic, IntPtr focusHint)
        {
            try
            {
                IntPtr[] hkls = new IntPtr[32];
                int count = GetKeyboardLayoutList(hkls.Length, hkls);
                IntPtr target = IntPtr.Zero;
                for (int i = 0; i < count; i++)
                {
                    int primary = (int)(hkls[i].ToInt64() & 0xFFFF) & 0x3FF;
                    if (wantArabic && primary == 0x01) { target = hkls[i]; break; }
                    if (!wantArabic && primary == 0x09) { target = hkls[i]; break; }
                }
                if (target == IntPtr.Zero) return;

                // Switch current process WinForms input language directly when acting on our own window
                try
                {
                    uint myPid = (uint)Process.GetCurrentProcess().Id;
                    uint chkPid = 0;
                    if (fgWnd != IntPtr.Zero) GetWindowThreadProcessId(fgWnd, out chkPid);
                    if (chkPid == myPid)
                    {
                        string wantIso = wantArabic ? "ar" : "en";
                        foreach (InputLanguage il in InputLanguage.InstalledInputLanguages)
                        {
                            if (string.Equals(il.Culture.TwoLetterISOLanguageName, wantIso, StringComparison.OrdinalIgnoreCase))
                            {
                                InputLanguage.CurrentInputLanguage = il;
                                break;
                            }
                        }
                    }
                }
                catch { }

                List<IntPtr> targets = new List<IntPtr>(12);
                uint fgPid = 0;
                uint fgTid = fgWnd != IntPtr.Zero ? GetWindowThreadProcessId(fgWnd, out fgPid) : 0;

                // 1. Focus hint captured before Ctrl+C / Ctrl+V
                if (focusHint != IntPtr.Zero)
                {
                    AddUniqueHwnd(targets, focusHint);
                    AddUniqueHwnd(targets, GetAncestor(focusHint, 2)); // GA_ROOT
                }

                // 2. Live GUI thread focus & active windows (global)
                try
                {
                    GUITHREADINFO gtiNow = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
                    if (GetGUIThreadInfo(0, ref gtiNow))
                    {
                        AddUniqueHwnd(targets, gtiNow.hwndFocus);
                        AddUniqueHwnd(targets, gtiNow.hwndActive);
                        if (gtiNow.hwndFocus != IntPtr.Zero) AddUniqueHwnd(targets, GetAncestor(gtiNow.hwndFocus, 2));
                    }
                }
                catch { }

                // 3. Foreground window & its focused child control
                if (fgWnd != IntPtr.Zero)
                {
                    AddUniqueHwnd(targets, fgWnd);
                    try
                    {
                        GUITHREADINFO gtiFg = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
                        if (fgTid != 0 && GetGUIThreadInfo(fgTid, ref gtiFg))
                        {
                            AddUniqueHwnd(targets, gtiFg.hwndFocus);
                            AddUniqueHwnd(targets, gtiFg.hwndActive);
                        }
                    }
                    catch { }

                    // 4. Child windows belonging to different threads (UWP CoreWindow, Win11 Notepad RichEditD2DPT)
                    try
                    {
                        EnumChildWindows(fgWnd, (ch, lp) =>
                        {
                            uint cPid = 0;
                            uint cTid = GetWindowThreadProcessId(ch, out cPid);
                            StringBuilder cls = new StringBuilder(64);
                            GetClassName(ch, cls, cls.Capacity);
                            string cn = cls.ToString();
                            if ((fgTid != 0 && cTid != fgTid) ||
                                cn.IndexOf("CoreWindow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                cn.IndexOf("RichEdit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                cn.IndexOf("Chrome_", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                AddUniqueHwnd(targets, ch);
                            }
                            return true;
                        }, IntPtr.Zero);
                    }
                    catch { }

                    // 5. Out-of-process composition-bridged WebView2 / CoreWindow (e.g. WinUI 3 WhatsApp.Root -> msedgewebview2!)
                    try
                    {
                        RECT fgRc;
                        if (GetWindowRect(fgWnd, out fgRc))
                        {
                            int fgW = fgRc.Right - fgRc.Left;
                            int fgH = fgRc.Bottom - fgRc.Top;
                            long fgArea = (long)Math.Max(1, fgW) * Math.Max(1, fgH);
                            if (fgW >= 200 && fgH >= 150)
                            {
                                EnumWindows((top, lp) =>
                                {
                                    if (top == fgWnd || !IsWindowVisible(top)) return true;
                                    StringBuilder cls = new StringBuilder(64);
                                    GetClassName(top, cls, cls.Capacity);
                                    string cn = cls.ToString();
                                    if (!cn.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase) &&
                                        cn.IndexOf("CoreWindow", StringComparison.OrdinalIgnoreCase) < 0)
                                        return true;

                                    RECT rc;
                                    if (!GetWindowRect(top, out rc)) return true;
                                    int w = rc.Right - rc.Left;
                                    int h = rc.Bottom - rc.Top;
                                    if (w < 120 || h < 100) return true;
                                    int cx = rc.Left + w / 2;
                                    int cy = rc.Top + h / 2;
                                    long area = (long)w * h;
                                    if (cx >= fgRc.Left && cx <= fgRc.Right && cy >= fgRc.Top && cy <= fgRc.Bottom && area * 10 >= fgArea)
                                    {
                                        AddUniqueHwnd(targets, top);
                                        uint tPid = 0;
                                        uint tTid = GetWindowThreadProcessId(top, out tPid);
                                        try
                                        {
                                            GUITHREADINFO gtiT = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
                                            if (tTid != 0 && GetGUIThreadInfo(tTid, ref gtiT))
                                                AddUniqueHwnd(targets, gtiT.hwndFocus);
                                        }
                                        catch { }
                                    }
                                    return true;
                                }, IntPtr.Zero);
                            }
                        }
                    }
                    catch { }
                }

                for (int i = 0; i < targets.Count; i++)
                    PostMessage(targets[i], WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, target);
            }
            catch { }
        }
    }

    internal static class AssistProgram
    {
        private static Mutex _singleMutex;
        private static bool _ownsMutex = false;

        public static void ReleaseSingleInstanceMutex()
        {
            try
            {
                if (_singleMutex != null)
                {
                    if (_ownsMutex) { try { _singleMutex.ReleaseMutex(); } catch { } _ownsMutex = false; }
                    try { _singleMutex.Dispose(); } catch { }
                    _singleMutex = null;
                }
            }
            catch { }
        }

        private static void WaitForPidExit(int pid)
        {
            if (pid <= 0) return;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                    if (!p.HasExited) p.WaitForExit(8000);
            }
            catch { }
        }

        private static void CleanupTempExe(string tempPath)
        {
            if (string.IsNullOrWhiteSpace(tempPath)) return;
            try
            {
                string fullOld = Path.GetFullPath(tempPath.Trim().Trim('"'));
                string fullCur = Path.GetFullPath(Application.ExecutablePath);
                if (string.Equals(fullOld, fullCur, StringComparison.OrdinalIgnoreCase)) return;
                string fn = Path.GetFileName(fullOld) ?? "";
                if (!fn.StartsWith("iBogyAssist", StringComparison.OrdinalIgnoreCase) || (!fn.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !fn.EndsWith(".exe.old", StringComparison.OrdinalIgnoreCase))) return;
                for (int i = 0; i < 12; i++)
                {
                    if (!File.Exists(fullOld)) break;
                    try { File.Delete(fullOld); break; } catch { Thread.Sleep(250); }
                }
            }
            catch { }
        }

        internal static string GetCanonicalAssistDir()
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

        internal static string GetCanonicalAssistExePath()
        {
            return Path.Combine(GetCanonicalAssistDir(), "iBogyAssist.exe");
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

        private static string ComputeQuickSha256(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(fs);
                    StringBuilder sb = new StringBuilder(hash.Length * 2);
                    for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return ""; }
        }

        private static bool TryRelocateToCanonical(string[] args, bool enableAutostart)
        {
            try
            {
                string curExe = Path.GetFullPath(Application.ExecutablePath);
                string canonDir = GetCanonicalAssistDir();
                string canonExe = Path.GetFullPath(Path.Combine(canonDir, "iBogyAssist.exe"));
                if (string.Equals(curExe, canonExe, StringComparison.OrdinalIgnoreCase)) return false;

                string curDir = Path.GetDirectoryName(curExe) ?? "";
                string canonIni = Path.Combine(canonDir, "iBogyAssist.ini");
                if (!File.Exists(canonIni))
                {
                    string srcIni = Path.Combine(curDir, "iBogyAssist.ini");
                    if (!File.Exists(srcIni)) srcIni = Path.Combine(curDir, "iBogyKeyFix.ini");
                    if (File.Exists(srcIni))
                    {
                        try { File.Copy(srcIni, canonIni, false); } catch { }
                    }
                }

                bool needCopy = !File.Exists(canonExe);
                if (!needCopy)
                {
                    string myVer = "";
                    string caVer = "";
                    try { myVer = FileVersionInfo.GetVersionInfo(curExe).FileVersion ?? ""; } catch { }
                    try { caVer = FileVersionInfo.GetVersionInfo(canonExe).FileVersion ?? ""; } catch { }
                    if (AssistDiagnostics.IsVersionNewer(myVer, caVer))
                        needCopy = true;
                    else if (!AssistDiagnostics.IsVersionNewer(caVer, myVer))
                    {
                        string mySha = ComputeQuickSha256(curExe);
                        string caSha = ComputeQuickSha256(canonExe);
                        if (!string.IsNullOrEmpty(mySha) && !string.Equals(mySha, caSha, StringComparison.OrdinalIgnoreCase))
                        {
                            if (File.GetLastWriteTimeUtc(curExe) >= File.GetLastWriteTimeUtc(canonExe))
                                needCopy = true;
                        }
                    }
                }

                // Ask any existing instance to exit gracefully via named EventWaitHandle (zero OpenProcess(PROCESS_VM_READ) or Kill!)
                string oldTrashPath = "";
                if (needCopy)
                {
                    try
                    {
                        using (EventWaitHandle exitEvt = EventWaitHandle.OpenExisting(@"Local\iBogyAssist_Exit_v41"))
                        {
                            exitEvt.Set();
                        }
                        Thread.Sleep(600);
                    }
                    catch { }

                    bool copied = false;
                    for (int attempt = 0; attempt < 6; attempt++)
                    {
                        try
                        {
                            File.Copy(curExe, canonExe, true);
                            copied = true;
                            break;
                        }
                        catch { Thread.Sleep(250); }
                    }
                    // Legacy pre-v4.2.6 transition fallback: NTFS allows renaming a running EXE!
                    if (!copied && File.Exists(canonExe))
                    {
                        try
                        {
                            oldTrashPath = canonExe + ".old";
                            if (File.Exists(oldTrashPath)) { try { File.Delete(oldTrashPath); } catch { } }
                            File.Move(canonExe, oldTrashPath);
                            File.Copy(curExe, canonExe, true);
                            copied = true;
                        }
                        catch { oldTrashPath = ""; }
                    }
                    if (!copied && !File.Exists(canonExe)) return false;
                }

                if (enableAutostart || AssistTrayWindow.IsStartupEnabled())
                {
                    try
                    {
                        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                        {
                            if (k != null)
                            {
                                k.SetValue("iBogyAssist", "\"" + canonExe + "\" --silent", RegistryValueKind.String);
                                k.DeleteValue("iBogyKeyFix", false);
                            }
                        }
                    }
                    catch { }
                }

                StringBuilder fwd = new StringBuilder();
                if (args != null)
                {
                    foreach (string a in args)
                    {
                        if (string.IsNullOrWhiteSpace(a)) continue;
                        if (a.IndexOf(' ') >= 0 && !a.StartsWith("\"")) fwd.Append("\"" + a + "\" ");
                        else fwd.Append(a + " ");
                    }
                }
                if (!string.IsNullOrEmpty(oldTrashPath))
                    fwd.Append("--cleanup-temp \"" + oldTrashPath + "\" ");
                fwd.Append("--no-relocate");
                Process.Start(new ProcessStartInfo(canonExe, fwd.ToString().Trim()) { UseShellExecute = true });
                return true;
            }
            catch { return false; }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            bool silent = false, enableAutostart = false, selfTest = false, noRelocate = false;
            string applyTarget = "", cleanupTemp = "";
            int waitPid = 0;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i] ?? "";
                    if (string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase)) silent = true;
                    else if (string.Equals(a, "--autostart-on", StringComparison.OrdinalIgnoreCase)) enableAutostart = true;
                    else if (string.Equals(a, "--autostart-off", StringComparison.OrdinalIgnoreCase)) { AssistTrayWindow.SetStartupEnabled(false); return 0; }
                    else if (string.Equals(a, "--self-test", StringComparison.OrdinalIgnoreCase)) selfTest = true;
                    else if (string.Equals(a, "--no-relocate", StringComparison.OrdinalIgnoreCase)) noRelocate = true;
                    else if (string.Equals(a, "--apply-update", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) applyTarget = args[++i];
                    else if (string.Equals(a, "--cleanup-temp", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) cleanupTemp = args[++i];
                    else if (string.Equals(a, "--wait-pid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) { int wp; if (int.TryParse(args[++i], out wp)) waitPid = wp; }
                }
            }
            if (selfTest) return RunSelfTests();

            // Pure-C# self-updater helper mode (replaces target EXE & relaunches cleanly without batch scripts)
            if (!string.IsNullOrWhiteSpace(applyTarget))
            {
                WaitForPidExit(waitPid);
                string srcExe = Application.ExecutablePath;
                bool copied = false;
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    try
                    {
                        File.Copy(srcExe, applyTarget, true);
                        copied = true;
                        break;
                    }
                    catch { Thread.Sleep(250); }
                }
                if (copied)
                {
                    int helperPid = Process.GetCurrentProcess().Id;
                    string nextArgs = "--wait-pid " + helperPid + " --cleanup-temp \"" + srcExe + "\"" + (silent ? " --silent" : "");
                    try { Process.Start(new ProcessStartInfo(applyTarget, nextArgs) { UseShellExecute = true }); } catch { }
                    return 0;
                }
                return 1;
            }

            if (!string.IsNullOrWhiteSpace(cleanupTemp))
            {
                WaitForPidExit(waitPid);
                CleanupTempExe(cleanupTemp);
            }
            try
            {
                string staleOld = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath) ?? "", "iBogyAssist.exe.old");
                if (File.Exists(staleOld)) CleanupTempExe(staleOld);
            }
            catch { }

            // Always relocate to fixed canonical path (C:\iBogy\iBogyAssist\iBogyAssist.exe) so USB/Desktop runs share settings & startup!
            if (!noRelocate && TryRelocateToCanonical(args, enableAutostart))
                return 0;

            bool isFirstRun;
            AssistSettings.Load(out isFirstRun);
            if (enableAutostart) AssistTrayWindow.SetStartupEnabled(true);

            bool createdNew = false;
            int tries = (noRelocate || !string.IsNullOrWhiteSpace(cleanupTemp)) ? 16 : 2;
            for (int t = 0; t < tries; t++)
            {
                bool isNew = false;
                Mutex m = new Mutex(true, @"Local\iBogyAssist_SingleInstance_v41", out isNew);
                if (isNew) { _singleMutex = m; _ownsMutex = true; createdNew = true; break; }
                try { m.Dispose(); } catch { }
                if (t + 1 < tries) Thread.Sleep(250);
            }

            EventWaitHandle wakeEvt = null;
            EventWaitHandle exitEvt = null;
            try
            {
                wakeEvt = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\iBogyAssist_WakeEvent_v41");
                exitEvt = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\iBogyAssist_Exit_v41");
            }
            catch { }

            if (!createdNew)
            {
                if (!silent)
                {
                    try { if (wakeEvt != null) wakeEvt.Set(); } catch { }
                    AssistTrayWindow.BroadcastShowExisting();
                }
                try { if (wakeEvt != null) wakeEvt.Dispose(); } catch { }
                try { if (exitEvt != null) exitEvt.Dispose(); } catch { }
                return 0;
            }

            try { if (exitEvt != null) exitEvt.Reset(); } catch { }

            RegisteredWaitHandle rwh = null;
            RegisteredWaitHandle rwhExit = null;
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

                Application.ThreadException += (s, e) =>
                {
                    string err = e.Exception != null ? e.Exception.ToString() : "Unknown UI error";
                    AssistDiagnostics.RecordEvent("UI Crash: " + (e.Exception != null ? e.Exception.Message : "Unknown"));
                    try
                    {
                        using (AssistReportDialog dlg = new AssistReportDialog("CRASH", err, AssistSettings.ArabicUi))
                            dlg.ShowDialog();
                    }
                    catch { }
                };

                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    Exception ex = e.ExceptionObject as Exception;
                    string err = ex != null ? ex.ToString() : Convert.ToString(e.ExceptionObject);
                    AssistDiagnostics.RecordEvent("Domain Crash: " + (ex != null ? ex.Message : "Unknown"));
                    try
                    {
                        using (AssistReportDialog dlg = new AssistReportDialog("CRASH", err, AssistSettings.ArabicUi))
                            dlg.ShowDialog();
                    }
                    catch { }
                };

                AssistTrayWindow mainWin = new AssistTrayWindow(silent, isFirstRun);
                if (wakeEvt != null)
                {
                    rwh = ThreadPool.RegisterWaitForSingleObject(wakeEvt, (st, timedOut) =>
                    {
                        try
                        {
                            if (!timedOut && mainWin != null && !mainWin.IsDisposed && mainWin.IsHandleCreated)
                                mainWin.BeginInvoke(new Action(mainWin.ShowStatusWindow));
                        }
                        catch { }
                    }, null, -1, false);
                }
                if (exitEvt != null)
                {
                    rwhExit = ThreadPool.RegisterWaitForSingleObject(exitEvt, (st, timedOut) =>
                    {
                        try
                        {
                            if (!timedOut && mainWin != null && !mainWin.IsDisposed && mainWin.IsHandleCreated)
                                mainWin.BeginInvoke(new Action(() =>
                                {
                                    ReleaseSingleInstanceMutex();
                                    Application.Exit();
                                }));
                        }
                        catch { }
                    }, null, -1, true);
                }
                Application.Run(mainWin);
                return 0;
            }
            finally
            {
                try { if (rwh != null) rwh.Unregister(null); } catch { }
                try { if (rwhExit != null) rwhExit.Unregister(null); } catch { }
                try { if (wakeEvt != null) wakeEvt.Dispose(); } catch { }
                try { if (exitEvt != null) exitEvt.Dispose(); } catch { }
                ReleaseSingleInstanceMutex();
            }
        }

        private static int RunSelfTests()
        {
            string[,] cases = new string[,]
            {
                { "hgsghl ugd;l", "السلام عليكم" },
                { "HGSGHL UGD;L", "السلام عليكم" },
                { "Wfhp hgodv",   "صباح الخير" },
                { "hggi H;fv",    "الله أكبر" },
                { "fsgl hggi",    "بسلم الله" },
                { "gh Ygi Ygh hggi", "لا إله إلا الله" },
                { "هلاخلغ",       "ibogy" },
                { "اثممخ صخقمي",  "hello world" },
                { "لهفاعلا",      "github" }
            };
            int failed = 0;
            for (int i = 0; i < cases.GetLength(0); i++)
            {
                bool toAr;
                string actual = Arabic101Converter.ConvertSmart(cases[i, 0], out toAr);
                if (!string.Equals(actual, cases[i, 1], StringComparison.Ordinal)) { Console.WriteLine("FAIL [" + i + "]"); failed++; }
                else Console.WriteLine("PASS [" + i + "]: '" + cases[i, 0] + "' -> '" + actual + "'");
            }
            string[,] speedCases = new string[,]
            {
                { "0",       "false", "0.00 KB/s" },
                { "6010.88", "false", "5.87 KB/s" },
                { "34611.2", "false", "33.8 KB/s" },
                { "1269760", "false", "1240 KB/s" },
                { "2621440", "true",  "2.50 MB/s" }
            };
            for (int i = 0; i < speedCases.GetLength(0); i++)
            {
                double bps = double.Parse(speedCases[i, 0], CultureInfo.InvariantCulture);
                bool auto = bool.Parse(speedCases[i, 1]);
                string expected = speedCases[i, 2];
                string actual = SpeedFormatter.FormatSpeed(bps, auto);
                if (actual != expected) { Console.WriteLine("FAIL [speed" + i + "]: expected '" + expected + "' got '" + actual + "'"); failed++; }
                else Console.WriteLine("PASS [speed" + i + "]: '" + actual + "'");
            }
            // Hardware custom metric column pairing tests (even, odd, disk %)
            HardwareSnapshot snap = new HardwareSnapshot { CpuPercent = 18, CpuTempC = 52, MemPercent = 64, MemUsedGb = 10.2, DiskPercent = 47, GpuPercent = 12, GpuTempC = 44 };
            var colsEven = TaskbarNetSpeedForm.BuildMetricColumns(snap, true, true, true, false, false, true, false, true, false);
            if (colsEven.Count != 2 || colsEven[0].ValTop != "18 %" || colsEven[0].ValBot != "52 °C" || colsEven[1].ValTop != "64 %" || colsEven[1].LabelBot != "DSK: " || colsEven[1].ValBot != "47 %")
            { Console.WriteLine("FAIL [hw_even]"); failed++; }
            else Console.WriteLine("PASS [hw_even]: 2 cols (CPU/Temp + MEM/DSK 47%)");

            var colsOdd = TaskbarNetSpeedForm.BuildMetricColumns(snap, true, false, true, false, false, false, false, false, false);
            if (colsOdd.Count != 1 || colsOdd[0].LabelTop != "CPU: " || colsOdd[0].ValTop != "52 °C" || !string.IsNullOrEmpty(colsOdd[0].LabelBot))
            { Console.WriteLine("FAIL [hw_odd]"); failed++; }
            else Console.WriteLine("PASS [hw_odd]: 1 centered item (CPU 52 °C)");

            var colsAuto = TaskbarNetSpeedForm.BuildMetricColumns(snap, false, false, false, false, false, false, false, false, false);
            if (colsAuto.Count != 2)
            { Console.WriteLine("FAIL [hw_auto_igpu]"); failed++; }
            else Console.WriteLine("PASS [hw_auto_igpu]: 2 cols (CPU + MEM/RAM)");

            // Brand-orange alert tests (>85 C CPU/GPU & sustained Disk 100%)
            HardwareSnapshot hot = new HardwareSnapshot { CpuPercent = 92, CpuTempC = 86, MemPercent = 70, MemUsedGb = 11.1, DiskPercent = 100, GpuPercent = 98, GpuTempC = 91 };
            var colsNoAlert = TaskbarNetSpeedForm.BuildMetricColumns(
                new HardwareSnapshot { CpuTempC = 85, GpuTempC = 85, DiskPercent = 100 },
                true, false, true, false, true, false, false, true, true, false);
            if (colsNoAlert[0].AlertBot || colsNoAlert[1].AlertTop || colsNoAlert[1].AlertBot)
            { Console.WriteLine("FAIL [alert_threshold]"); failed++; }
            else Console.WriteLine("PASS [alert_threshold]: 85 C and transient 100% disk stay normal");

            var colsAlert = TaskbarNetSpeedForm.BuildMetricColumns(hot, true, false, true, false, true, false, false, true, true, true);
            if (!colsAlert[0].AlertTop || !colsAlert[0].AlertBot || !colsAlert[1].AlertTop)
            { Console.WriteLine("FAIL [alert_active]"); failed++; }
            else Console.WriteLine("PASS [alert_active]: >85 C CPU/GPU and sustained 100% disk highlight #FF6600");

            // Anti-downgrade version check test
            if (AssistDiagnostics.IsVersionNewer("v4.1.6", "4.2.1") || !AssistDiagnostics.IsVersionNewer("v4.2.1", "4.1.6") || AssistDiagnostics.IsVersionNewer("v4.2.1", "4.2.1"))
            { Console.WriteLine("FAIL [anti_downgrade]"); failed++; }
            else Console.WriteLine("PASS [anti_downgrade]: v4.1.6 is NOT newer than 4.2.1");

            // 6 Themes & 8 Color modes round-trip + contrast check
            bool tcOk = true;
            for (int ti = 0; ti < 6; ti++)
                if (AssistSettings.ThemeModeToIndex(AssistSettings.IndexToThemeMode(ti)) != ti) tcOk = false;
            for (int ci = 0; ci < 8; ci++)
                if (AssistSettings.ColorModeToIndex(AssistSettings.IndexToColorMode(ci)) != ci) tcOk = false;
            AssistSettings.NetColorMode = "auto";
            AssistSettings.NetThemeMode = "light_pill";
            if (AssistSettings.ResolveNetTextColor(false).R > 60) tcOk = false;
            AssistSettings.NetThemeMode = "dark_pill";
            if (AssistSettings.ResolveNetTextColor(true).R < 200) tcOk = false;
            AssistSettings.NetColorMode = "cyan";
            if (AssistSettings.ResolveNetTextColor(false) != Color.FromArgb(56, 189, 248)) tcOk = false;
            AssistSettings.NetColorMode = "green";
            if (AssistSettings.ResolveNetTextColor(false) != Color.FromArgb(74, 222, 128)) tcOk = false;
            AssistSettings.NetColorMode = "gold";
            if (AssistSettings.ResolveNetTextColor(false) != Color.FromArgb(250, 204, 21)) tcOk = false;
            if (!tcOk) { Console.WriteLine("FAIL [themes_colors]"); failed++; }
            else Console.WriteLine("PASS [themes_colors]: 6 themes & 8 colors verified with smart contrast");

            // Canonical install path & TaskbarCreated broadcast registration check
            string cPath = GetCanonicalAssistExePath();
            bool canonOk = !string.IsNullOrWhiteSpace(cPath)
                && Path.IsPathRooted(cPath)
                && cPath.EndsWith(@"iBogy\iBogyAssist\iBogyAssist.exe", StringComparison.OrdinalIgnoreCase)
                && AssistTrayWindow.WM_TASKBARCREATED != 0;
            if (!canonOk) { Console.WriteLine("FAIL [canonical_taskbar]: path=" + cPath + " msg=" + AssistTrayWindow.WM_TASKBARCREATED); failed++; }
            else Console.WriteLine("PASS [canonical_taskbar]: '" + cPath + "' + TaskbarCreated=0x" + AssistTrayWindow.WM_TASKBARCREATED.ToString("X"));

            return failed == 0 ? 0 : 1;
        }
    }
}
