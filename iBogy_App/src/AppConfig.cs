using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace iBogy
{
    public class AppConfig
    {
        public const string ProductName = "iBogy";
        public const string Brand = "by BOGY";
        public const string Version = "4.1.2";

        // =========================================================================
        // EDIT THESE URLS BEFORE PUBLIC RELEASE (or override via iBogy.config.json)
        // =========================================================================
        // 1) Online package manifest URL (GitHub Raw / GitHub Releases / Google Drive link)
        public string ManifestUrl = "";

        // 1a) Public Google Drive "Installers" folder URL (auto-discovers HEVC + backup EXE/MSI fallbacks if any official link fails!)
        public string InstallersDriveFolderUrl = "https://drive.google.com/drive/folders/1JBP8xPleNAIboTsywcxzfFuqpLLCL9I0";

        // 1b) Unified Merged Mobile Tech Drivers ZIP Pack URL (all v1/v2/v3 drivers from Drivers.zip + Drivers 2.zip) & Folder Fallback
        public string MobileDriversPackUrl = "https://drive.google.com/file/d/1xFtiSw9p_aO_qI8UaYxJSesRQXpXOE-I/view?usp=sharing";
        public string MobileDriversEftPackUrl = "https://drive.google.com/file/d/168mLySbuPCCxBnMxZy6V_qemHei9NIjW/view?usp=sharing";
        public string MobileDriversFolderUrl = "https://drive.google.com/drive/folders/1Pc1M6L66MTk4X1vsvg2p3Eo1H_hjp8mo";

        // 2) Google Apps Script Web App URL to safely receive consented Beta Logs into your Google Drive
        public string LogUploadUrl = "https://script.google.com/macros/s/AKfycbxQ2iq3-HJEpDz8C3zEyPkQostZsDqOCvLciK6_LJRDAT9TxTQGOHvsJ23cXqFjI4O5/exec";
        public string LogUploadToken = "iBogy-Beta-2026";

        // 3) Optional Donation / Support & Activation Links (iBogy stays 100% Free Forever)
        public string BuyMeACoffeeUrl = "";
        public string PayPalUrl = "";
        public string KoFiUrl = "";
        public string InstaPayHandle = "mostafasalem423@instapay";
        public string InstaPayUrl = "https://ipn.eg/S/mostafasalem423/instapay/9E2k73";
        public string VodafoneCashNumber = "01063185078";
        public string VodafoneCashUrl = "http://vf.eg/vfcash?id=mt&qrId=IL2XtF";
        public string WhatsAppActivationUrl = "https://wa.me/201063185078";
        public string GitHubRepoUrl = "https://github.com/mostafasalem423/iBogy";

        public static AppConfig Load(string appDir)
        {
            AppConfig cfg = new AppConfig();
            try
            {
                string cfgPath = Path.Combine(appDir, "iBogy.config.json");
                if (File.Exists(cfgPath))
                {
                    string json = File.ReadAllText(cfgPath);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> map = ser.Deserialize<Dictionary<string, object>>(json);
                    if (map != null)
                    {
                        cfg.ManifestUrl = ReadStr(map, "ManifestUrl", cfg.ManifestUrl);
                        cfg.InstallersDriveFolderUrl = ReadStr(map, "InstallersDriveFolderUrl", cfg.InstallersDriveFolderUrl);
                        cfg.MobileDriversPackUrl = ReadStr(map, "MobileDriversPackUrl", cfg.MobileDriversPackUrl);
                        cfg.MobileDriversEftPackUrl = ReadStr(map, "MobileDriversEftPackUrl", cfg.MobileDriversEftPackUrl);
                        cfg.MobileDriversFolderUrl = ReadStr(map, "MobileDriversFolderUrl", cfg.MobileDriversFolderUrl);
                        cfg.LogUploadUrl = ReadStr(map, "LogUploadUrl", cfg.LogUploadUrl);
                        cfg.LogUploadToken = ReadStr(map, "LogUploadToken", cfg.LogUploadToken);
                        cfg.BuyMeACoffeeUrl = ReadStr(map, "BuyMeACoffeeUrl", cfg.BuyMeACoffeeUrl);
                        cfg.PayPalUrl = ReadStr(map, "PayPalUrl", cfg.PayPalUrl);
                        cfg.KoFiUrl = ReadStr(map, "KoFiUrl", cfg.KoFiUrl);
                        cfg.InstaPayHandle = ReadStr(map, "InstaPayHandle", cfg.InstaPayHandle);
                        cfg.InstaPayUrl = ReadStr(map, "InstaPayUrl", cfg.InstaPayUrl);
                        cfg.VodafoneCashNumber = ReadStr(map, "VodafoneCashNumber", cfg.VodafoneCashNumber);
                        cfg.VodafoneCashUrl = ReadStr(map, "VodafoneCashUrl", cfg.VodafoneCashUrl);
                        cfg.WhatsAppActivationUrl = ReadStr(map, "WhatsAppActivationUrl", cfg.WhatsAppActivationUrl);
                        cfg.GitHubRepoUrl = ReadStr(map, "GitHubRepoUrl", cfg.GitHubRepoUrl);
                    }
                }
            }
            catch { }
            return cfg;
        }

        private static string ReadStr(Dictionary<string, object> map, string key, string fallback)
        {
            object val;
            if (map.TryGetValue(key, out val) && val != null)
            {
                string s = val.ToString().Trim();
                if (!string.IsNullOrEmpty(s)) return s;
            }
            return fallback;
        }
    }

    public class SetupOptions
    {
        public string WUMode = "Enable";       // Keep | Enable | Disable
        public string DefMode = "Enable";      // Keep | Enable | Disable
        public int ConnMode = 3;               // 1=Wi-Fi, 2=LAN, 3=Both
        public string ConnText = "Wi-Fi + LAN";
        public bool EgyptSetup = true;
        public bool SetNonUnicode = true;
        public bool AddArabicKeyboard = false; // Optional: OFF by default (never flips Store/Snipping Tool UI to Arabic!)
        public bool InstallKeyFix = true;      // Recommended default: Smart Keyboard Fixer (Ctrl + ~ / ذ) + Net Speed Monitor (~0% idle CPU)
        public bool RepairServices = false;
        public bool SystemTweaks = true;
        public bool ClassicStartLayout = false;// Optional: Restore A-Z Start Menu List & remove Category squares/ads
        public bool ClassicVolumeMixer = false;// Optional: OFF by default (Win7/10 taskbar mixer + Win11 context shortcut)
        public bool RenameCDrive = false;      // Optional: OFF by default for public users
        public bool Debloat = false;
        public bool InstallMobileDrivers = false;
        public bool Repair = true;
        public bool Clean = true;
        public bool IPv6 = true;
        public bool Net = true;
        public bool Install = true;
        public bool Local = true;
        public bool OnlineManifest = true;
        public bool Winget = true;
        public bool InstallDevTools = false;   // Optional: Python, Java JDK, Node.js, .NET SDK (OFF by default)
        public bool UploadBetaLog = false;
        public string InstallDir = "";
        public string DriversDir = "";
        public string ManifestUrl = "";
    }
}
