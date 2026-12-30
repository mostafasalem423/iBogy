using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Shared global helper (compiled into both iBogy.exe and iBogyAssist.exe).
internal static class SharedPrivacy
{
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
        {
            if (string.Equals(clean, GenericWordsNotMasked[i], StringComparison.OrdinalIgnoreCase))
                return text;
        }
        string pat = @"(?<![A-Za-z0-9_])" + Regex.Escape(clean) + @"(?![A-Za-z0-9_])";
        return Regex.Replace(text, pat, replacement, RegexOptions.IgnoreCase);
    }

    public static string SanitizeLogText(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        try
        {
            // 1) Mask ANY Windows user profile directory under \Users\<Name>
            text = Regex.Replace(
                text,
                @"\\Users\\(?!(?:Public|Default|Default User|All Users)(?:\\|$))[^\\\/\r\n""'<>|]+",
                @"\Users\[USER]",
                RegexOptions.IgnoreCase);

            // 2) Mask actual %USERPROFILE% leaf folder name + Environment.UserName + hostname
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

            text = MaskTokenSafe(text, Environment.UserName, "[USER]");
            text = MaskTokenSafe(text, Environment.MachineName, "[PC]");

            // 3) Mask LAN IPv4 addresses without breaking 4-part app versions like 12.13.12.3
            text = Regex.Replace(text, @"\b(?:10(?:\.\d{1,3}){3}|192\.168(?:\.\d{1,3}){2}|172\.(?:1[6-9]|2\d|3[01])(?:\.\d{1,3}){2}|169\.254(?:\.\d{1,3}){2})\b", "[IP]");
            text = Regex.Replace(text, @"(?i)(IP\s*[:=]\s*)(?!1\.1\.1\.1\b|1\.0\.0\.1\b|8\.8\.8\.8\b|8\.8\.4\.4\b)(?:\d{1,3}\.){3}\d{1,3}\b", "$1[IP]");

            // 4) Mask email addresses
            text = Regex.Replace(text, @"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b", "[EMAIL]");

            // 5) Mask OEM Service Tag URLs (e.g., Dell support URLs)
            text = Regex.Replace(text, @"(?i)(/servicetag/)[A-Za-z0-9\-]{5,20}", "$1[SERIAL]");

            // 6) Mask labeled Wi-Fi SSID / Profile / Service Tag / Serial numbers (supports spaces in SSIDs, stops at common delimiters)
            text = Regex.Replace(text, @"(?i)\b(SSID|Wi-?Fi\s*Profile|Service\s*Tag|Serial(?:\s*Number)?)\s*([:=])\s*([^\r\n|;,)]+)", "$1$2 [REDACTED]");

            // 7) Mask Egyptian mobile numbers
            text = Regex.Replace(text, @"\b(?:\+?20)?01[0125]\d{8}\b", "[PHONE]");
        }
        catch { }
        return text;
    }

    public static string SerializeCappedPayload(Dictionary<string, object> payload, string logKey, int maxUtf8Bytes)
    {
        if (maxUtf8Bytes <= 0) maxUtf8Bytes = 245000;
        JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 500000 };
        string json = ser.Serialize(payload);

        object rawLogObj;
        string logText = (payload != null && payload.TryGetValue(logKey, out rawLogObj) && rawLogObj != null)
            ? rawLogObj.ToString()
            : "";

        int guard = 0;
        while (Encoding.UTF8.GetByteCount(json) > maxUtf8Bytes && logText.Length > 10000 && guard < 6)
        {
            guard++;
            int cut = (int)(logText.Length * 0.78);
            logText = logText.Substring(logText.Length - cut);
            payload[logKey] = logText;
            json = ser.Serialize(payload);
        }
        return json;
    }
}
