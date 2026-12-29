using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace iBogy
{
    public class OemDriverInfo
    {
        public string Manufacturer = "";
        public string BrandName = "Generic / Custom PC";
        public string CleanModel = "";
        public string CleanBoard = "";
        public string CleanSerial = "";
        public string ClipboardToken = "";
        public string CpuName = "";
        public string CpuVendor = ""; // Intel | AMD | ""
        public string GpuSummary = "";
        public bool HasNvidiaGpu = false;
        public bool HasAmdGpu = false;
        public List<string> MissingDevices = new List<string>();
        public string OfficialDriversUrl = "https://www.intel.com/content/www/us/en/support/detect.html";
    }

    public static class OemDriversHelper
    {
        public const string UBlockLiteStoreUrl = "https://chromewebstore.google.com/detail/ublock-origin-lite/ddkjiahejlhfcafbddmgiahcphecmpfh";
        public const string IntelDsaUrl = "https://www.intel.com/content/www/us/en/support/detect.html";
        public const string AmdDriversUrl = "https://www.amd.com/en/support/download/drivers.html";
        public const string NvidiaDriversUrl = "https://www.nvidia.com/en-us/drivers/";

        private static string CleanToken(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim();
            if (Regex.IsMatch(s, @"^(to be filled|system serial|system product|system manufacturer|default string|not applicable|not specified|none|n/a|na|0+|o\.e\.m\.|unknown|invalid|chassis serial|base board serial|empty|standard)$", RegexOptions.IgnoreCase))
                return "";
            if (s.IndexOf("to be filled", StringComparison.OrdinalIgnoreCase) >= 0) return "";
            if (s.IndexOf("default string", StringComparison.OrdinalIgnoreCase) >= 0) return "";
            return s;
        }

        private static ManagementObjectSearcher SafeWmi(string query)
        {
            EnumerationOptions opts = new EnumerationOptions
            {
                Timeout = TimeSpan.FromSeconds(4),
                ReturnImmediately = true,
                Rewindable = false
            };
            return new ManagementObjectSearcher(new ManagementScope(@"\\.\root\cimv2"), new ObjectQuery(query), opts);
        }

        public static OemDriverInfo DetectOemInfo()
        {
            OemDriverInfo info = new OemDriverInfo();
            string csMfg = "", csModel = "", bbMfg = "", bbProd = "", biosSer = "", bbSer = "";

            try
            {
                using (ManagementObjectSearcher s = SafeWmi("SELECT Manufacturer, Model FROM Win32_ComputerSystem"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            csMfg = CleanToken(Convert.ToString(o["Manufacturer"] ?? ""));
                            csModel = CleanToken(Convert.ToString(o["Model"] ?? ""));
                            break;
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (ManagementObjectSearcher s = SafeWmi("SELECT SerialNumber FROM Win32_BIOS"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            biosSer = CleanToken(Convert.ToString(o["SerialNumber"] ?? ""));
                            break;
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (ManagementObjectSearcher s = SafeWmi("SELECT Manufacturer, Product, SerialNumber FROM Win32_BaseBoard"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            bbMfg = CleanToken(Convert.ToString(o["Manufacturer"] ?? ""));
                            bbProd = CleanToken(Convert.ToString(o["Product"] ?? ""));
                            bbSer = CleanToken(Convert.ToString(o["SerialNumber"] ?? ""));
                            break;
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (ManagementObjectSearcher s = SafeWmi("SELECT Name, Manufacturer FROM Win32_Processor"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            info.CpuName = CleanToken(Convert.ToString(o["Name"] ?? ""));
                            string cm = Convert.ToString(o["Manufacturer"] ?? "") + " " + info.CpuName;
                            if (cm.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0) info.CpuVendor = "AMD";
                            else if (cm.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0) info.CpuVendor = "Intel";
                            break;
                        }
                    }
                }
            }
            catch { }

            try
            {
                List<string> gpus = new List<string>();
                using (ManagementObjectSearcher s = SafeWmi("SELECT Name FROM Win32_VideoController"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            string gn = CleanToken(Convert.ToString(o["Name"] ?? ""));
                            if (string.IsNullOrEmpty(gn)) continue;
                            gpus.Add(gn);
                            if (Regex.IsMatch(gn, @"NVIDIA|GeForce|Quadro|\bRTX\b|\bGTX\b", RegexOptions.IgnoreCase)) info.HasNvidiaGpu = true;
                            if (Regex.IsMatch(gn, @"AMD|Radeon", RegexOptions.IgnoreCase)) info.HasAmdGpu = true;
                        }
                    }
                }
                info.GpuSummary = string.Join(" + ", gpus.ToArray());
            }
            catch { }

            try
            {
                using (ManagementObjectSearcher s = SafeWmi("SELECT Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject o in col)
                    {
                        using (o)
                        {
                            int err = 0;
                            try { err = Convert.ToInt32(o["ConfigManagerErrorCode"]); } catch { }
                            if (err == 0 || err == 22) continue; // ignore intentionally disabled devices
                            string dn = Convert.ToString(o["Name"] ?? "").Trim();
                            if (!string.IsNullOrEmpty(dn) && info.MissingDevices.Count < 25)
                                info.MissingDevices.Add(dn);
                        }
                    }
                }
            }
            catch { }

            info.Manufacturer = !string.IsNullOrEmpty(csMfg) ? csMfg : bbMfg;
            info.CleanModel = csModel;
            info.CleanBoard = bbProd;
            info.CleanSerial = !string.IsNullOrEmpty(biosSer) ? biosSer : bbSer;

            string probe = (csMfg + " " + bbMfg + " " + csModel + " " + bbProd).Trim();
            string qModel = !string.IsNullOrEmpty(info.CleanBoard) ? info.CleanBoard : info.CleanModel;

            if (Regex.IsMatch(probe, @"\b(Dell|Alienware)\b", RegexOptions.IgnoreCase))
            {
                info.BrandName = probe.IndexOf("Alienware", StringComparison.OrdinalIgnoreCase) >= 0 ? "Alienware / Dell" : "Dell";
                if (!string.IsNullOrEmpty(info.CleanSerial) && Regex.IsMatch(info.CleanSerial, @"^[A-Za-z0-9]{7}$"))
                    info.OfficialDriversUrl = "https://www.dell.com/support/home/en-us/product-support/servicetag/" + info.CleanSerial.ToUpperInvariant() + "/drivers";
                else
                    info.OfficialDriversUrl = "https://www.dell.com/support/home/en-us?app=drivers";
                info.ClipboardToken = !string.IsNullOrEmpty(info.CleanSerial) ? info.CleanSerial : info.CleanModel;
            }
            else if (Regex.IsMatch(probe, @"\b(Lenovo|IBM|ThinkPad|IdeaPad|Legion)\b", RegexOptions.IgnoreCase))
            {
                info.BrandName = "Lenovo";
                string tok = !string.IsNullOrEmpty(info.CleanSerial) ? info.CleanSerial : info.CleanModel;
                info.OfficialDriversUrl = !string.IsNullOrEmpty(tok)
                    ? "https://pcsupport.lenovo.com/us/en/search?query=" + Uri.EscapeDataString(tok)
                    : "https://pcsupport.lenovo.com/us/en/";
                info.ClipboardToken = tok;
            }
            else if (Regex.IsMatch(probe, @"\b(HP|Hewlett-Packard|Compaq)\b", RegexOptions.IgnoreCase))
            {
                info.BrandName = "HP";
                info.OfficialDriversUrl = "https://support.hp.com/us-en/drivers";
                info.ClipboardToken = !string.IsNullOrEmpty(info.CleanSerial) ? info.CleanSerial : info.CleanModel;
            }
            else if (Regex.IsMatch(probe, @"\bGigabyte\b", RegexOptions.IgnoreCase))
            {
                info.BrandName = "Gigabyte";
                info.OfficialDriversUrl = !string.IsNullOrEmpty(qModel)
                    ? "https://www.gigabyte.com/Search?kw=" + Uri.EscapeDataString(qModel)
                    : "https://www.gigabyte.com/Support/Download";
                info.ClipboardToken = qModel;
            }
            else if (Regex.IsMatch(probe, @"\b(MSI|Micro-Star)\b", RegexOptions.IgnoreCase))
            {
                info.BrandName = "MSI";
                info.OfficialDriversUrl = !string.IsNullOrEmpty(qModel)
                    ? "https://www.msi.com/search/" + Uri.EscapeDataString(qModel)
                    : "https://www.msi.com/support/download";
                info.ClipboardToken = qModel;
            }
            else if (Regex.IsMatch(probe, @"\b(ASUS|ASUSTeK|ROG|TUF)\b", RegexOptions.IgnoreCase))
            {
                info.BrandName = "ASUS";
                info.OfficialDriversUrl = "https://www.asus.com/support/download-center/";
                info.ClipboardToken = !string.IsNullOrEmpty(info.CleanModel) ? info.CleanModel : (!string.IsNullOrEmpty(info.CleanBoard) ? info.CleanBoard : info.CleanSerial);
            }
            else if (Regex.IsMatch(probe, @"\b(Acer|Gateway|Packard Bell)\b", RegexOptions.IgnoreCase))
            {
                info.BrandName = "Acer";
                info.OfficialDriversUrl = "https://www.acer.com/us-en/support/drivers-and-manuals";
                info.ClipboardToken = !string.IsNullOrEmpty(info.CleanSerial) ? info.CleanSerial : info.CleanModel;
            }
            else if (Regex.IsMatch(probe, @"\bASRock\b", RegexOptions.IgnoreCase))
            {
                info.BrandName = "ASRock";
                info.OfficialDriversUrl = "https://www.asrock.com/support/index.asp";
                info.ClipboardToken = qModel;
            }
            else if (Regex.IsMatch(probe, @"\bSurface\b", RegexOptions.IgnoreCase))
            {
                info.BrandName = "Microsoft Surface";
                info.OfficialDriversUrl = "https://support.microsoft.com/en-us/surface/download-drivers-and-firmware-for-surface-09bb2e09-2a4b-cb69-0951-078a7739e120";
                info.ClipboardToken = !string.IsNullOrEmpty(info.CleanModel) ? info.CleanModel : info.CleanSerial;
            }
            else if (Regex.IsMatch(probe, @"\bSamsung\b", RegexOptions.IgnoreCase))
            {
                info.BrandName = "Samsung";
                info.OfficialDriversUrl = "https://www.samsung.com/us/support/downloads/";
                info.ClipboardToken = !string.IsNullOrEmpty(info.CleanSerial) ? info.CleanSerial : info.CleanModel;
            }
            else if (Regex.IsMatch(probe, @"\bHuawei\b", RegexOptions.IgnoreCase))
            {
                info.BrandName = "Huawei";
                info.OfficialDriversUrl = "https://consumer.huawei.com/en/support/laptops/";
                info.ClipboardToken = !string.IsNullOrEmpty(info.CleanSerial) ? info.CleanSerial : info.CleanModel;
            }
            else if (Regex.IsMatch(probe, @"\bHonor\b", RegexOptions.IgnoreCase))
            {
                info.BrandName = "Honor";
                info.OfficialDriversUrl = "https://www.honor.com/global/support/";
                info.ClipboardToken = !string.IsNullOrEmpty(info.CleanSerial) ? info.CleanSerial : info.CleanModel;
            }
            else
            {
                info.BrandName = string.IsNullOrEmpty(info.CpuVendor) ? "Generic / Custom PC" : (info.CpuVendor + " PC");
                info.OfficialDriversUrl = info.CpuVendor == "AMD" ? AmdDriversUrl : IntelDsaUrl;
                info.ClipboardToken = !string.IsNullOrEmpty(info.CleanSerial) ? info.CleanSerial : (!string.IsNullOrEmpty(info.CleanBoard) ? info.CleanBoard : info.CleanModel);
            }

            if (string.IsNullOrEmpty(info.ClipboardToken))
                info.ClipboardToken = !string.IsNullOrEmpty(info.CleanSerial) ? info.CleanSerial : (!string.IsNullOrEmpty(info.CleanBoard) ? info.CleanBoard : info.CleanModel);

            return info;
        }

        public static string FindChromeExe()
        {
            string[] regPaths = new string[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe"
            };
            foreach (RegistryKey hive in new RegistryKey[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                foreach (string rp in regPaths)
                {
                    try
                    {
                        using (RegistryKey k = hive.OpenSubKey(rp, false))
                        {
                            if (k != null)
                            {
                                string val = Convert.ToString(k.GetValue("", "") ?? "").Trim().Trim('"');
                                if (!string.IsNullOrEmpty(val) && File.Exists(val)) return val;
                            }
                        }
                    }
                    catch { }
                }
            }

            string[] fsPaths = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\Application\chrome.exe")
            };
            foreach (string p in fsPaths)
                if (!string.IsNullOrEmpty(p) && File.Exists(p)) return p;
            return "";
        }

        public static bool OpenUrlPreferChrome(string url, out bool usedChrome)
        {
            usedChrome = false;
            if (string.IsNullOrWhiteSpace(url)) return false;
            try
            {
                string chrome = FindChromeExe();
                if (!string.IsNullOrEmpty(chrome))
                {
                    usedChrome = true;
                    Process.Start(new ProcessStartInfo(chrome, url) { UseShellExecute = true });
                    return true;
                }
            }
            catch { }
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                return true;
            }
            catch { return false; }
        }

        public static bool CopyTextStaSafe(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                try { Clipboard.SetText(text); return true; } catch { return false; }
            }
            bool ok = false;
            Thread t = new Thread(() =>
            {
                try { Clipboard.SetText(text); ok = true; } catch { }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join(2000);
            return ok;
        }

        public static async Task<bool> OpenOfficialDriversAfterChromeAsync(AppLogger logger)
        {
            if (!await SystemTasks.WaitInternetAsync(5))
            {
                if (logger != null)
                {
                    logger.Warn("Official PC Drivers opener: offline — skipped opening browser.");
                    logger.AddResult("Open Official PC Drivers Site", "SKIP", "Offline");
                }
                return false;
            }

            OemDriverInfo info = await Task.Run(() => DetectOemInfo());
            if (!string.IsNullOrEmpty(info.ClipboardToken))
                CopyTextStaSafe(info.ClipboardToken);

            bool usedChrome;
            bool opened = OpenUrlPreferChrome(info.OfficialDriversUrl, out usedChrome);
            if (logger != null)
            {
                string detail = info.BrandName + (string.IsNullOrEmpty(info.CleanModel) ? "" : " | " + info.CleanModel)
                    + (string.IsNullOrEmpty(info.CleanSerial) ? "" : " | S/N: " + info.CleanSerial)
                    + " | Missing: " + info.MissingDevices.Count;
                if (opened)
                {
                    logger.Ok("Official PC Drivers (" + (usedChrome ? "Chrome" : "Browser") + "): " + detail);
                    if (!string.IsNullOrEmpty(info.ClipboardToken))
                        logger.Info("Copied Service Tag / Model to clipboard: " + info.ClipboardToken);
                    logger.AddResult("Open Official PC Drivers Site", "OK", info.BrandName + " (" + (usedChrome ? "Chrome" : "Browser") + ")");
                }
                else
                {
                    logger.Warn("Could not open browser for Official PC Drivers: " + info.OfficialDriversUrl);
                    logger.AddResult("Open Official PC Drivers Site", "WARN", "Browser launch failed");
                }
            }
            return opened;
        }
    }

    public class OemDriversDialog : Form
    {
        private readonly bool _ar;
        private readonly bool _dark;
        private readonly AppLogger _logger;
        private OemDriverInfo _info = new OemDriverInfo { BrandName = "Scanning..." };
        private readonly Color _cBg, _cCard, _cBorder, _cText, _cMuted, _cOrange, _cTeal, _cGreen, _cAmber, _cSlate, _cInput;

        public OemDriversDialog(AppLogger logger, Icon icon, bool darkMode, bool arabicMode)
        {
            _logger = logger;
            _ar = arabicMode;
            _dark = darkMode;
            _cOrange = Color.FromArgb(255, 102, 0);
            _cTeal   = Color.FromArgb(18, 128, 140);
            _cGreen  = Color.FromArgb(24, 142, 82);
            _cAmber  = Color.FromArgb(214, 128, 0);
            _cBg     = darkMode ? Color.FromArgb(20, 21, 26) : Color.FromArgb(246, 247, 250);
            _cCard   = darkMode ? Color.FromArgb(30, 32, 39) : Color.White;
            _cBorder = darkMode ? Color.FromArgb(52, 56, 70) : Color.FromArgb(222, 226, 235);
            _cText   = darkMode ? Color.FromArgb(240, 242, 246) : Color.FromArgb(26, 29, 36);
            _cMuted  = darkMode ? Color.FromArgb(164, 170, 186) : Color.FromArgb(95, 103, 120);
            _cSlate  = darkMode ? Color.FromArgb(56, 60, 74) : Color.FromArgb(72, 78, 92);
            _cInput  = darkMode ? Color.FromArgb(18, 20, 26) : Color.FromArgb(242, 245, 250);

            Text = _ar ? "تعريفات الجهاز الرسمية (Service Tag / السيريال)" : "Official PC Drivers & Service Tag Finder";
            ClientSize = new Size(588, 434);
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = _cBg;
            ForeColor = _cText;
            Font = new Font("Segoe UI", 9.0f);
            if (icon != null) Icon = icon;

            RightToLeft rtl = _ar ? RightToLeft.Yes : RightToLeft.No;
            ContentAlignment align = ContentAlignment.MiddleLeft;

            // Header
            Panel hdr = new Panel { Location = new Point(0, 0), Size = new Size(588, 60), BackColor = darkMode ? Color.FromArgb(25, 27, 34) : Color.White };
            hdr.Paint += (s, e) => { using (SolidBrush br = new SolidBrush(_cOrange)) e.Graphics.FillRectangle(br, 0, hdr.Height - 3, hdr.Width, 3); };
            Controls.Add(hdr);

            hdr.Controls.Add(new Label
            {
                Text = _ar ? "فتح صفحة تعريفات جهازك الرسمية تلقائياً" : "Open Your PC's Official Drivers Page in One Click",
                UseMnemonic = false, RightToLeft = rtl, TextAlign = align,
                Location = new Point(16, 7), Size = new Size(556, 24),
                Font = new Font("Segoe UI Semibold", 11.2f), ForeColor = _cOrange
            });
            hdr.Controls.Add(new Label
            {
                Text = _ar ? "يقرأ الشركة والموديل والسيريال (Service Tag) ويفتح الموقع الرسمي في Chrome بدون برامج ثقيلة"
                           : "Detects Brand, Model & Service Tag and opens the official manufacturer page in Chrome (zero bloat)",
                UseMnemonic = false, RightToLeft = rtl, TextAlign = align,
                Location = new Point(16, 33), Size = new Size(556, 18),
                Font = new Font("Segoe UI", 8.2f), ForeColor = _cMuted
            });

            // Info Card
            Panel card = new Panel { Location = new Point(16, 72), Size = new Size(556, 168), BackColor = _cCard };
            card.Paint += (s, e) =>
            {
                using (Pen p = new Pen(_cBorder)) e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                using (SolidBrush br = new SolidBrush(_cOrange)) e.Graphics.FillRectangle(br, _ar ? card.Width - 4 : 0, 0, 4, card.Height);
            };
            Controls.Add(card);

            Label lblBrandVal = AddRow(card, 14, _ar ? "الشركة:" : "Brand:", _ar ? "جاري الفحص..." : "Scanning...", _cOrange, rtl, false);
            Label lblModelVal = AddRow(card, 42, _ar ? "الموديل:" : "Model / Board:", "—", _cText, rtl, false);
            Label lblSnVal    = AddRow(card, 70, _ar ? "السيريال / Tag:" : "Service Tag / S/N:", "—", _cText, rtl, true);
            Button btnCopy = MakeBtn(_ar ? "نسخ" : "Copy", _ar ? 12 : 458, 67, 84, 26, _cSlate, 8.3f, _ar);
            btnCopy.Enabled = false;
            btnCopy.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_info.ClipboardToken) && OemDriversHelper.CopyTextStaSafe(_info.ClipboardToken))
                    MessageBox.Show(this, (_ar ? "تم النسخ للحافظة: " : "Copied to clipboard: ") + _info.ClipboardToken, "iBOGY", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            card.Controls.Add(btnCopy);
            Label lblHwVal = AddRow(card, 98, _ar ? "المعالج والكارت:" : "CPU / GPU:", "—", _cMuted, rtl, false);

            // Missing Drivers Box
            bool hasMissing = false;
            Panel missBox = new Panel { Location = new Point(16, 250), Size = new Size(556, 62), BackColor = _cInput };
            missBox.Paint += (s, e) => { using (Pen p = new Pen(hasMissing ? _cAmber : _cGreen)) e.Graphics.DrawRectangle(p, 0, 0, missBox.Width - 1, missBox.Height - 1); };
            Controls.Add(missBox);

            Label lblMissHdr = new Label
            {
                Text = _ar ? "جاري فحص إدارة الأجهزة..." : "Scanning Device Manager for missing drivers...",
                UseMnemonic = false, RightToLeft = rtl, TextAlign = align,
                Location = new Point(12, 6), Size = new Size(532, 20),
                Font = new Font("Segoe UI Semibold", 8.8f), ForeColor = _cMuted
            };
            missBox.Controls.Add(lblMissHdr);
            Label lblMissBody = new Label
            {
                Text = "", UseMnemonic = false, RightToLeft = rtl, TextAlign = align,
                Location = new Point(12, 28), Size = new Size(532, 28),
                Font = new Font("Segoe UI", 8.0f), ForeColor = _cMuted, AutoEllipsis = true
            };
            missBox.Controls.Add(lblMissBody);

            // Buttons Row 1: Primary OEM Site + Alt Search fallback (when OEM site is under maintenance!)
            Button btnOem = MakeBtn(_ar ? "جاري الفحص..." : "Scanning PC Hardware...", _ar ? 180 : 16, 326, 392, 38, _cOrange, 9.2f, _ar);
            btnOem.Enabled = false;
            btnOem.Click += (s, e) => OpenAndLog(_info.OfficialDriversUrl, _info.BrandName + " Official Drivers", true);
            Controls.Add(btnOem);

            Button btnAlt = MakeBtn(_ar ? "بحث بديل (لو صيانة)" : "Alt Search (Backup)", _ar ? 16 : 416, 326, 156, 38, _cSlate, 8.3f, _ar);
            btnAlt.Enabled = false;
            string altSearchUrl = "";
            btnAlt.Click += (s, e) => { if (!string.IsNullOrEmpty(altSearchUrl)) OpenAndLog(altSearchUrl, _info.BrandName + " Alt Search", true); };
            Controls.Add(btnAlt);

            // Buttons Row 2: Chipset + NVIDIA (shown after scan) + uBlock Lite + Close
            int btnY = 376;
            string chipUrl = OemDriversHelper.IntelDsaUrl;
            string chipLbl = _ar ? "أداة Intel التلقائية" : "Intel Auto-Detect (DSA)";
            Button bChip = MakeBtn(chipLbl, _ar ? 360 : 16, btnY, 212, 34, _cTeal, 8.4f, _ar);
            bChip.Click += (s, e) => OpenAndLog(chipUrl, chipLbl, false);
            Controls.Add(bChip);

            Button bNv = MakeBtn(_ar ? "تعريفات NVIDIA" : "NVIDIA Drivers", _ar ? 270 : 176, btnY, 126, 34, _cGreen, 8.2f, _ar);
            bNv.Visible = false;
            bNv.Click += (s, e) => OpenAndLog(OemDriversHelper.NvidiaDriversUrl, "NVIDIA Official Drivers", false);
            Controls.Add(bNv);

            Button bUb = MakeBtn("uBlock Origin Lite (Chrome)", _ar ? 126 : 238, btnY, 224, 34, Color.FromArgb(168, 36, 48), 8.4f, false);
            bUb.Click += (s, e) => OpenAndLog(OemDriversHelper.UBlockLiteStoreUrl, "uBlock Origin Lite (Chrome Web Store)", false);
            Controls.Add(bUb);

            Button bCls = MakeBtn(_ar ? "إغلاق" : "Close", _ar ? 16 : 472, btnY, 100, 34, _cSlate, 8.8f, _ar);
            bCls.Click += (s, e) => Close();
            Controls.Add(bCls);
            CancelButton = bCls;

            Shown += async (s, e) =>
            {
                OemDriverInfo detected = await System.Threading.Tasks.Task.Run(() => OemDriversHelper.DetectOemInfo());
                if (IsDisposed || !IsHandleCreated) return;
                _info = detected ?? new OemDriverInfo { BrandName = "Unknown" };

                lblBrandVal.Text = _info.BrandName;
                string modelDisp = !string.IsNullOrEmpty(_info.CleanModel) ? _info.CleanModel : (!string.IsNullOrEmpty(_info.CleanBoard) ? _info.CleanBoard : "—");
                if (!string.IsNullOrEmpty(_info.CleanBoard) && !string.Equals(_info.CleanBoard, _info.CleanModel, StringComparison.OrdinalIgnoreCase))
                    modelDisp += "  (" + _info.CleanBoard + ")";
                lblModelVal.Text = modelDisp;
                lblSnVal.Text = !string.IsNullOrEmpty(_info.CleanSerial) ? _info.CleanSerial : (_ar ? "غير متاح (تم اختيار الموديل)" : "N/A (Using Model)");
                btnCopy.Enabled = !string.IsNullOrEmpty(_info.ClipboardToken);
                string hwLine = string.IsNullOrEmpty(_info.CpuName) ? "—" : _info.CpuName;
                if (!string.IsNullOrEmpty(_info.GpuSummary)) hwLine += " | " + _info.GpuSummary;
                lblHwVal.Text = hwLine;

                hasMissing = _info.MissingDevices.Count > 0;
                lblMissHdr.ForeColor = hasMissing ? _cAmber : _cGreen;
                lblMissHdr.Text = hasMissing
                    ? (_ar ? string.Format("أجهزة ناقصة تعريف في إدارة الأجهزة ({0}):", _info.MissingDevices.Count)
                           : string.Format("Devices needing drivers in Device Manager ({0}):", _info.MissingDevices.Count))
                    : (_ar ? "ممتاز! لا توجد أجهزة بدون تعريف في إدارة الأجهزة (0)."
                           : "All clear! Zero devices with missing drivers in Device Manager.");
                lblMissBody.RightToLeft = hasMissing ? RightToLeft.No : rtl;
                lblMissBody.Text = hasMissing
                    ? string.Join("  •  ", _info.MissingDevices.ToArray())
                    : (_ar ? "يمكنك أيضاً فتح صفحة الشركة أو تعريفات الشيبست/الكارت للتحديث." : "You can still open your OEM page or chipset/GPU drivers below for latest updates.");
                missBox.Invalidate();

                btnOem.Text = _ar ? ("موقع " + _info.BrandName + " الرسمي (Chrome)") : ("Official " + _info.BrandName + " Drivers (Chrome)");
                btnOem.Enabled = true;

                string searchTarget = (_info.BrandName + " " + (!string.IsNullOrEmpty(_info.CleanBoard) ? _info.CleanBoard : _info.CleanModel) + " official drivers support download").Trim();
                altSearchUrl = "https://www.google.com/search?q=" + Uri.EscapeDataString(searchTarget);
                btnAlt.Enabled = true;

                chipLbl = _info.CpuVendor == "AMD"
                    ? (_ar ? "تعريفات AMD الرسمية" : "AMD Official Drivers")
                    : (_ar ? "أداة Intel التلقائية" : "Intel Auto-Detect (DSA)");
                chipUrl = _info.CpuVendor == "AMD" ? OemDriversHelper.AmdDriversUrl : OemDriversHelper.IntelDsaUrl;
                bChip.Text = chipLbl;

                if (_info.HasNvidiaGpu)
                {
                    bChip.SetBounds(_ar ? 420 : 16, btnY, 152, 34);
                    bNv.SetBounds(_ar ? 286 : 176, btnY, 126, 34);
                    bNv.Visible = true;
                    bUb.Text = "uBlock Origin Lite";
                    bUb.SetBounds(_ar ? 120 : 310, btnY, 158, 34);
                    bCls.SetBounds(_ar ? 16 : 476, btnY, 96, 34);
                }
            };
        }

        private Label AddRow(Panel card, int y, string label, string value, Color valColor, RightToLeft rtl, bool hasSideButton = false)
        {
            card.Controls.Add(new Label
            {
                Text = label, UseMnemonic = false, RightToLeft = rtl,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(_ar ? 426 : 16, y), Size = new Size(116, 22),
                Font = new Font("Segoe UI Semibold", 8.6f), ForeColor = _cMuted
            });
            Label valLbl = new Label
            {
                Text = value, UseMnemonic = false, RightToLeft = RightToLeft.No,
                TextAlign = _ar ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft,
                Location = new Point(_ar ? (hasSideButton ? 104 : 16) : 134, y),
                Size = new Size(hasSideButton ? 286 : 406, 22),
                Font = new Font("Segoe UI Semibold", 8.8f), ForeColor = valColor, AutoEllipsis = true
            };
            card.Controls.Add(valLbl);
            return valLbl;
        }

        private void OpenAndLog(string url, string label, bool copyToken)
        {
            if (copyToken && !string.IsNullOrEmpty(_info.ClipboardToken))
                OemDriversHelper.CopyTextStaSafe(_info.ClipboardToken);
            bool usedChrome;
            bool ok = OemDriversHelper.OpenUrlPreferChrome(url, out usedChrome);
            if (_logger != null)
            {
                if (ok) _logger.Ok("Opened " + label + " (" + (usedChrome ? "Chrome" : "Browser") + "): " + url);
                else _logger.Warn("Could not open " + label + ": " + url);
            }
        }

        private Button MakeBtn(string txt, int x, int y, int w, int h, Color back, float pt, bool rtl)
        {
            Button b = new Button
            {
                Text = txt, UseMnemonic = false,
                RightToLeft = rtl ? RightToLeft.Yes : RightToLeft.No,
                Location = new Point(x, y), Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat, BackColor = back, ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", pt), Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.EnabledChanged += (s, e) => b.Invalidate();
            b.Paint += (s, e) =>
            {
                if (b.Enabled) return;
                Color fill = _dark ? Color.FromArgb(40, 44, 54) : Color.FromArgb(220, 224, 232);
                Color bdr = _dark ? Color.FromArgb(62, 68, 82) : Color.FromArgb(192, 198, 210);
                Color fg = _dark ? Color.FromArgb(154, 162, 178) : Color.FromArgb(112, 120, 134);
                using (SolidBrush br = new SolidBrush(fill)) e.Graphics.FillRectangle(br, b.ClientRectangle);
                using (Pen pen = new Pen(bdr, 1)) e.Graphics.DrawRectangle(pen, 0, 0, b.Width - 1, b.Height - 1);
                using (SolidBrush tb = new SolidBrush(fg))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    if (rtl) sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
                    e.Graphics.DrawString(b.Text, b.Font, tb, b.ClientRectangle, sf);
                }
            };
            return b;
        }
    }
}
