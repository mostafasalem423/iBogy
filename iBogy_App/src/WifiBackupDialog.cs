using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace iBogy
{
    public static class WlanNativeHelper
    {
        private const uint WLAN_PROFILE_GET_PLAINTEXT_FLAG = 4; // Official Windows WLAN API flag for profile backup XML

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WLAN_INTERFACE_INFO
        {
            public Guid InterfaceGuid;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string strInterfaceDescription;
            public int isState;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WLAN_PROFILE_INFO
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string strProfileName;
            public uint dwFlags;
        }

        [DllImport("wlanapi.dll")]
        private static extern uint WlanOpenHandle(uint dwClientVersion, IntPtr pReserved, out uint pdwNegotiatedVersion, out IntPtr phClientHandle);
        [DllImport("wlanapi.dll")]
        private static extern uint WlanCloseHandle(IntPtr hClientHandle, IntPtr pReserved);
        [DllImport("wlanapi.dll")]
        private static extern void WlanFreeMemory(IntPtr pMemory);
        [DllImport("wlanapi.dll")]
        private static extern uint WlanEnumInterfaces(IntPtr hClientHandle, IntPtr pReserved, out IntPtr ppInterfaceList);
        [DllImport("wlanapi.dll")]
        private static extern uint WlanGetProfileList(IntPtr hClientHandle, ref Guid pInterfaceGuid, IntPtr pReserved, out IntPtr ppProfileList);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
        private static extern uint WlanGetProfile(IntPtr hClientHandle, ref Guid pInterfaceGuid, string strProfileName, IntPtr pReserved, [MarshalAs(UnmanagedType.LPWStr)] out string pstrProfileXml, ref uint pdwFlags, out uint pdwGrantedAccess);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
        private static extern uint WlanSetProfile(IntPtr hClientHandle, ref Guid pInterfaceGuid, uint dwFlags, string strProfileXml, string strAllUserProfileSecurity, bool bOverwrite, IntPtr pReserved, out uint pdwReasonCode);

        public class WifiInterfaceInfo
        {
            public Guid Id;
            public string Description;
            public List<string> ProfileNames = new List<string>();
        }

        private static void EnsureWlanServiceRunning()
        {
            try
            {
                using (ServiceController sc = new ServiceController("WlanSvc"))
                {
                    if (sc.Status == ServiceControllerStatus.Stopped)
                    {
                        sc.Start();
                        sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(4));
                    }
                }
            }
            catch { }
        }

        public static List<WifiInterfaceInfo> EnumerateInterfacesWithProfiles()
        {
            EnsureWlanServiceRunning();
            List<WifiInterfaceInfo> result = new List<WifiInterfaceInfo>();
            IntPtr hClient = IntPtr.Zero;
            IntPtr pIfList = IntPtr.Zero;
            try
            {
                uint negVer;
                if (WlanOpenHandle(2, IntPtr.Zero, out negVer, out hClient) != 0 || hClient == IntPtr.Zero)
                    return result;

                if (WlanEnumInterfaces(hClient, IntPtr.Zero, out pIfList) != 0 || pIfList == IntPtr.Zero)
                    return result;

                int count = Marshal.ReadInt32(pIfList, 0);
                int itemSize = Marshal.SizeOf(typeof(WLAN_INTERFACE_INFO));
                IntPtr curPtr = new IntPtr(pIfList.ToInt64() + 8);

                for (int i = 0; i < count; i++)
                {
                    WLAN_INTERFACE_INFO ifInfo = (WLAN_INTERFACE_INFO)Marshal.PtrToStructure(curPtr, typeof(WLAN_INTERFACE_INFO));
                    curPtr = new IntPtr(curPtr.ToInt64() + itemSize);

                    WifiInterfaceInfo entry = new WifiInterfaceInfo
                    {
                        Id = ifInfo.InterfaceGuid,
                        Description = ifInfo.strInterfaceDescription ?? "Wi-Fi Adapter"
                    };

                    IntPtr pProfList = IntPtr.Zero;
                    try
                    {
                        Guid guid = ifInfo.InterfaceGuid;
                        if (WlanGetProfileList(hClient, ref guid, IntPtr.Zero, out pProfList) == 0 && pProfList != IntPtr.Zero)
                        {
                            int pCount = Marshal.ReadInt32(pProfList, 0);
                            int pSize = Marshal.SizeOf(typeof(WLAN_PROFILE_INFO));
                            IntPtr pCur = new IntPtr(pProfList.ToInt64() + 8);
                            for (int j = 0; j < pCount; j++)
                            {
                                WLAN_PROFILE_INFO pi = (WLAN_PROFILE_INFO)Marshal.PtrToStructure(pCur, typeof(WLAN_PROFILE_INFO));
                                pCur = new IntPtr(pCur.ToInt64() + pSize);
                                if (!string.IsNullOrWhiteSpace(pi.strProfileName) && !entry.ProfileNames.Contains(pi.strProfileName))
                                    entry.ProfileNames.Add(pi.strProfileName);
                            }
                        }
                    }
                    finally
                    {
                        if (pProfList != IntPtr.Zero) WlanFreeMemory(pProfList);
                    }

                    result.Add(entry);
                }
            }
            catch { }
            finally
            {
                if (pIfList != IntPtr.Zero) WlanFreeMemory(pIfList);
                if (hClient != IntPtr.Zero) WlanCloseHandle(hClient, IntPtr.Zero);
            }
            return result;
        }

        public static int ExportSelectedProfiles(IEnumerable<string> profileNames, string outputXmlPath, out string errMsg)
        {
            errMsg = "";
            int exported = 0;
            IntPtr hClient = IntPtr.Zero;
            IntPtr pIfList = IntPtr.Zero;
            try
            {
                HashSet<string> wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string n in profileNames)
                    if (!string.IsNullOrWhiteSpace(n)) wanted.Add(n);
                if (wanted.Count == 0) return 0;

                uint negVer;
                uint rc = WlanOpenHandle(2, IntPtr.Zero, out negVer, out hClient);
                if (rc != 0 || hClient == IntPtr.Zero)
                {
                    errMsg = "WlanOpenHandle failed (" + rc + ")";
                    return 0;
                }
                if (WlanEnumInterfaces(hClient, IntPtr.Zero, out pIfList) != 0 || pIfList == IntPtr.Zero)
                {
                    errMsg = "No wireless interface available.";
                    return 0;
                }

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
                sb.AppendLine("<iBogyWifiBackup created=\"" + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ") + "\">");

                HashSet<string> done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int count = Marshal.ReadInt32(pIfList, 0);
                int itemSize = Marshal.SizeOf(typeof(WLAN_INTERFACE_INFO));
                IntPtr curPtr = new IntPtr(pIfList.ToInt64() + 8);

                for (int i = 0; i < count; i++)
                {
                    WLAN_INTERFACE_INFO ifInfo = (WLAN_INTERFACE_INFO)Marshal.PtrToStructure(curPtr, typeof(WLAN_INTERFACE_INFO));
                    curPtr = new IntPtr(curPtr.ToInt64() + itemSize);
                    Guid guid = ifInfo.InterfaceGuid;

                    foreach (string profName in wanted)
                    {
                        if (done.Contains(profName)) continue;
                        uint flags = WLAN_PROFILE_GET_PLAINTEXT_FLAG;
                        uint granted;
                        string xml;
                        uint gr = WlanGetProfile(hClient, ref guid, profName, IntPtr.Zero, out xml, ref flags, out granted);
                        if (gr != 0 || string.IsNullOrWhiteSpace(xml))
                        {
                            flags = 0;
                            gr = WlanGetProfile(hClient, ref guid, profName, IntPtr.Zero, out xml, ref flags, out granted);
                        }
                        if (gr == 0 && !string.IsNullOrWhiteSpace(xml))
                        {
                            xml = Regex.Replace(xml, @"^\s*<\?xml[^>]*\?>\s*", "", RegexOptions.IgnoreCase);
                            sb.AppendLine(xml.Trim());
                            done.Add(profName);
                            exported++;
                        }
                    }
                }

                sb.AppendLine("</iBogyWifiBackup>");
                if (exported > 0)
                    File.WriteAllText(outputXmlPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex) { errMsg = ex.Message; }
            finally
            {
                if (pIfList != IntPtr.Zero) WlanFreeMemory(pIfList);
                if (hClient != IntPtr.Zero) WlanCloseHandle(hClient, IntPtr.Zero);
            }
            return exported;
        }

        public static int ImportProfilesFromFiles(string[] xmlPaths, out int failedCount, out string errMsg)
        {
            failedCount = 0;
            errMsg = "";
            int imported = 0;
            List<string> profileXmls = new List<string>();
            try
            {
                foreach (string path in xmlPaths)
                {
                    if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;
                    string raw = File.ReadAllText(path, Encoding.UTF8);
                    MatchCollection matches = Regex.Matches(raw, @"<WLANProfile\b[\s\S]*?</WLANProfile>", RegexOptions.IgnoreCase);
                    foreach (Match m in matches)
                        profileXmls.Add(m.Value);
                }
            }
            catch (Exception ex) { errMsg = ex.Message; return 0; }

            if (profileXmls.Count == 0)
            {
                errMsg = "No valid WLAN profile XML blocks found in selected file(s).";
                return 0;
            }

            IntPtr hClient = IntPtr.Zero;
            IntPtr pIfList = IntPtr.Zero;
            try
            {
                uint negVer;
                if (WlanOpenHandle(2, IntPtr.Zero, out negVer, out hClient) != 0 || hClient == IntPtr.Zero)
                {
                    errMsg = "Could not open Windows WLAN service.";
                    return 0;
                }
                if (WlanEnumInterfaces(hClient, IntPtr.Zero, out pIfList) != 0 || pIfList == IntPtr.Zero)
                {
                    errMsg = "No Wi-Fi adapter detected on this PC.";
                    return 0;
                }

                int count = Marshal.ReadInt32(pIfList, 0);
                if (count == 0)
                {
                    errMsg = "No Wi-Fi adapter detected on this PC.";
                    return 0;
                }
                int itemSize = Marshal.SizeOf(typeof(WLAN_INTERFACE_INFO));
                IntPtr curPtr = new IntPtr(pIfList.ToInt64() + 8);

                for (int i = 0; i < count; i++)
                {
                    WLAN_INTERFACE_INFO ifInfo = (WLAN_INTERFACE_INFO)Marshal.PtrToStructure(curPtr, typeof(WLAN_INTERFACE_INFO));
                    curPtr = new IntPtr(curPtr.ToInt64() + itemSize);
                    Guid guid = ifInfo.InterfaceGuid;

                    foreach (string xml in profileXmls)
                    {
                        uint reason;
                        uint sr = WlanSetProfile(hClient, ref guid, 0, xml, null, true, IntPtr.Zero, out reason);
                        if (sr == 0) imported++;
                        else failedCount++;
                    }
                }
            }
            catch (Exception ex) { errMsg = ex.Message; }
            finally
            {
                if (pIfList != IntPtr.Zero) WlanFreeMemory(pIfList);
                if (hClient != IntPtr.Zero) WlanCloseHandle(hClient, IntPtr.Zero);
            }
            return imported;
        }
    }

    public class WifiBackupDialog : Form
    {
        private readonly bool _ar;
        private readonly string _appDir;
        private readonly AppLogger _logger;
        private readonly ListView _lv;
        private readonly Label _lblStatus;
        private readonly Button _btnBackup, _btnRestore, _btnSelAll, _btnRefresh;
        private List<WlanNativeHelper.WifiInterfaceInfo> _ifaces = new List<WlanNativeHelper.WifiInterfaceInfo>();

        public WifiBackupDialog(string appDir, AppLogger logger, Icon icon, bool darkMode, bool arabicMode)
        {
            _appDir = appDir;
            _logger = logger;
            _ar = arabicMode;

            Color cOrange = Color.FromArgb(255, 102, 0);
            Color cTeal   = Color.FromArgb(18, 128, 140);
            Color cGreen  = Color.FromArgb(24, 142, 82);
            Color cBg     = darkMode ? Color.FromArgb(20, 21, 26) : Color.FromArgb(246, 247, 250);
            Color cCard   = darkMode ? Color.FromArgb(30, 32, 39) : Color.White;
            Color cBorder = darkMode ? Color.FromArgb(52, 56, 70) : Color.FromArgb(222, 226, 235);
            Color cText   = darkMode ? Color.FromArgb(240, 242, 246) : Color.FromArgb(26, 29, 36);
            Color cMuted  = darkMode ? Color.FromArgb(164, 170, 186) : Color.FromArgb(95, 103, 120);
            Color cSlate  = darkMode ? Color.FromArgb(56, 60, 74) : Color.FromArgb(72, 78, 92);

            RightToLeft rtl = _ar ? RightToLeft.Yes : RightToLeft.No;
            ContentAlignment align = ContentAlignment.MiddleLeft;

            Text = _ar ? "نسخ واسترجاع شبكات الواي فاي — iBOGY" : "Wi-Fi Networks Backup & Restore — iBOGY";
            ClientSize = new Size(560, 420);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = _cBgOr(cBg);
            ForeColor = cText;
            Font = new Font("Segoe UI", 9.0f);
            if (icon != null) Icon = icon;

            Panel hdr = new Panel { Location = new Point(0, 0), Size = new Size(560, 60), BackColor = darkMode ? Color.FromArgb(25, 27, 34) : Color.White };
            hdr.Paint += (s, e) => { using (SolidBrush br = new SolidBrush(cTeal)) e.Graphics.FillRectangle(br, 0, hdr.Height - 3, hdr.Width, 3); };
            Controls.Add(hdr);

            hdr.Controls.Add(new Label
            {
                Text = _ar ? "نسخ احتياطي واسترجاع شبكات الواي فاي" : "Backup & Restore Saved Wi-Fi Networks",
                UseMnemonic = false, RightToLeft = rtl, TextAlign = align,
                Location = new Point(16, 7), Size = new Size(528, 24),
                Font = new Font("Segoe UI Semibold", 11.2f), ForeColor = darkMode ? Color.FromArgb(96, 210, 222) : cTeal
            });
            hdr.Controls.Add(new Label
            {
                Text = _ar ? "احفظ شبكات الواي فاي على فلاشتك قبل الفورمات واسترجعها بضغطة واحدة (لا يعرض كلمات المرور)"
                           : "Export saved Wi-Fi networks before formatting and restore them in 1 click (never displays passwords)",
                UseMnemonic = false, RightToLeft = rtl, TextAlign = align,
                Location = new Point(16, 33), Size = new Size(528, 18),
                Font = new Font("Segoe UI", 8.1f), ForeColor = cMuted
            });

            _lblStatus = new Label
            {
                UseMnemonic = false, RightToLeft = rtl, TextAlign = align,
                Location = new Point(16, 70), Size = new Size(528, 22),
                Font = new Font("Segoe UI Semibold", 8.8f), ForeColor = cOrange
            };
            Controls.Add(_lblStatus);

            _lv = new ListView
            {
                Location = new Point(16, 96), Size = new Size(528, 224),
                View = View.Details, CheckBoxes = true, FullRowSelect = true, GridLines = false,
                BackColor = cCard, ForeColor = cText, BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.2f)
            };
            _lv.Columns.Add(_ar ? "اسم شبكة الواي فاي (SSID)" : "Saved Wi-Fi Network (SSID)", 340);
            _lv.Columns.Add(_ar ? "كارت الواي فاي" : "Adapter", 160);
            Controls.Add(_lv);

            _btnSelAll = MakeBtn(_ar ? "تحديد الكل" : "Select All", 16, 328, 120, 28, cSlate, 8.3f, _ar);
            _btnRefresh = MakeBtn(_ar ? "تحديث القائمة" : "Refresh", 144, 328, 120, 28, cSlate, 8.3f, _ar);
            _btnSelAll.Click += (s, e) =>
            {
                bool allChecked = true;
                foreach (ListViewItem it in _lv.Items) if (!it.Checked) { allChecked = false; break; }
                foreach (ListViewItem it in _lv.Items) it.Checked = !allChecked;
            };
            _btnRefresh.Click += (s, e) => LoadProfiles();
            Controls.Add(_btnSelAll);
            Controls.Add(_btnRefresh);

            _btnBackup = MakeBtn(_ar ? "حفظ الشبكات المحددة في ملف..." : "Backup Selected Wi-Fi...", 16, 368, 214, 36, cOrange, 8.9f, _ar);
            _btnRestore = MakeBtn(_ar ? "استرجاع شبكات من ملف..." : "Restore Wi-Fi from File...", 240, 368, 200, 36, cGreen, 8.9f, _ar);
            Button btnClose = MakeBtn(_ar ? "إغلاق" : "Close", 450, 368, 94, 36, cSlate, 8.9f, _ar);

            _btnBackup.Click += (s, e) => DoBackup();
            _btnRestore.Click += (s, e) => DoRestore();
            btnClose.Click += (s, e) => Close();
            Controls.Add(_btnBackup);
            Controls.Add(_btnRestore);
            Controls.Add(btnClose);
            CancelButton = btnClose;

            LoadProfiles();
        }

        private static Color _cBgOr(Color c) { return c; }

        private void LoadProfiles()
        {
            _lv.Items.Clear();
            _ifaces = WlanNativeHelper.EnumerateInterfacesWithProfiles();
            if (_ifaces.Count == 0)
            {
                _lblStatus.Text = _ar ? "لا يوجد كارت واي فاي متاح على هذا الجهاز حالياً." : "No Wi-Fi adapter detected on this PC.";
                _btnBackup.Enabled = false;
                _btnRestore.Enabled = false;
                _btnSelAll.Enabled = false;
                return;
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (WlanNativeHelper.WifiInterfaceInfo inf in _ifaces)
            {
                foreach (string name in inf.ProfileNames)
                {
                    if (!seen.Add(name)) continue;
                    ListViewItem lvi = new ListViewItem(name) { Checked = true };
                    lvi.SubItems.Add(inf.Description);
                    _lv.Items.Add(lvi);
                }
            }

            _btnRestore.Enabled = true;
            _btnBackup.Enabled = _lv.Items.Count > 0;
            _btnSelAll.Enabled = _lv.Items.Count > 0;
            _lblStatus.Text = _ar
                ? string.Format("تم العثور على {0} كارت واي فاي و {1} شبكة محفوظة.", _ifaces.Count, _lv.Items.Count)
                : string.Format("Detected {0} Wi-Fi adapter(s) and {1} saved network(s).", _ifaces.Count, _lv.Items.Count);
        }

        private void DoBackup()
        {
            List<string> picked = new List<string>();
            foreach (ListViewItem it in _lv.Items)
                if (it.Checked) picked.Add(it.Text);
            if (picked.Count == 0)
            {
                MessageBox.Show(this, _ar ? "اختر شبكة واحدة على الأقل أولاً." : "Please check at least one Wi-Fi network first.", "iBOGY", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = _ar ? "اختر مكان حفظ ملف نسخ شبكات الواي فاي" : "Save Wi-Fi Backup XML File";
                sfd.Filter = "XML Wi-Fi Backup (*.xml)|*.xml";
                sfd.FileName = "iBogy_WiFi_Backup.xml";
                if (!string.IsNullOrEmpty(_appDir) && Directory.Exists(_appDir)) sfd.InitialDirectory = _appDir;
                if (sfd.ShowDialog(this) != DialogResult.OK) return;

                string err;
                int count = WlanNativeHelper.ExportSelectedProfiles(picked, sfd.FileName, out err);
                if (count > 0)
                {
                    if (_logger != null) _logger.Ok("Wi-Fi backup exported " + count + " network(s) to: " + sfd.FileName);
                    MessageBox.Show(this,
                        _ar ? string.Format("تم حفظ {0} شبكة واي فاي بنجاح!\r\nتنبيه أمني: احتفظ بالملف في مكان آمن على فلاشتك.", count)
                            : string.Format("Successfully backed up {0} Wi-Fi network(s)!\r\nSecurity note: keep this backup file safe on your USB drive.", count),
                        "iBOGY Wi-Fi Backup", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    MessageBox.Show(this, (_ar ? "تعذّر حفظ الشبكات: " : "Could not export Wi-Fi profiles: ") + err, "iBOGY", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void DoRestore()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = _ar ? "اختر ملف نسخ شبكات الواي فاي" : "Select Wi-Fi Backup XML File(s)";
                ofd.Filter = "XML Wi-Fi Backup (*.xml)|*.xml";
                ofd.Multiselect = true;
                if (!string.IsNullOrEmpty(_appDir) && Directory.Exists(_appDir)) ofd.InitialDirectory = _appDir;
                if (ofd.ShowDialog(this) != DialogResult.OK) return;

                int failed;
                string err;
                int imported = WlanNativeHelper.ImportProfilesFromFiles(ofd.FileNames, out failed, out err);
                LoadProfiles();
                if (imported > 0)
                {
                    if (_logger != null) _logger.Ok("Wi-Fi restore imported " + imported + " profile(s).");
                    MessageBox.Show(this,
                        _ar ? string.Format("تم استرجاع {0} شبكة واي فاي بنجاح!" + (failed > 0 ? "\r\n(فشل: {1})" : ""), imported, failed)
                            : string.Format("Successfully restored {0} Wi-Fi profile(s)!" + (failed > 0 ? "\r\n(Failed: {1})" : ""), imported, failed),
                        "iBOGY Wi-Fi Restore", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    MessageBox.Show(this, (_ar ? "تعذّر استرجاع الشبكات: " : "Could not restore Wi-Fi profiles: ") + err, "iBOGY", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private static Button MakeBtn(string txt, int x, int y, int w, int h, Color back, float pt, bool rtl)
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
            return b;
        }
    }
}
