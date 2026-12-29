using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace iBogy
{
    public class StartupManagerDialog : Form
    {
        private class StartupEntry
        {
            public string Name;
            public string Command;
            public string SourceLabel;
            public bool IsRegistry;
            public bool IsHklm;
            public bool IsWow64;
            public bool IsCommonStartup;
            public string FilePath;
            public bool InitialEnabled;
        }

        private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ApprovedSubKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        private const string ApprovedSubKey32 = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
        private static readonly string DisabledFolderBackup = @"C:\ProgramData\iBogy\StartupDisabled";
        private static readonly string DisabledUserBackup = @"C:\ProgramData\iBogy\StartupDisabled\User";
        private static readonly string DisabledCommonBackup = @"C:\ProgramData\iBogy\StartupDisabled\Common";

        private readonly AppLogger _logger;
        private readonly bool _dark;
        private readonly bool _ar;

        private readonly ListView _lv;
        private readonly Label _lblStatus;
        private readonly Button _btnApply;
        private readonly Button _btnRefresh;
        private readonly Button _btnClose;

        private readonly List<StartupEntry> _entries = new List<StartupEntry>();

        public StartupManagerDialog(AppLogger logger, Icon icon, bool darkMode, bool arabicMode)
        {
            _logger = logger;
            _dark = darkMode;
            _ar = arabicMode;

            if (icon != null) Icon = icon;
            Text = _ar ? "إدارة برامج بداية التشغيل (Startup Manager) — iBOGY" : "Startup Apps Manager — iBOGY";
            ClientSize = new Size(760, 490);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;

            Color cBg = _dark ? Color.FromArgb(18, 20, 26) : Color.FromArgb(247, 248, 251);
            Color cCard = _dark ? Color.FromArgb(26, 29, 38) : Color.White;
            Color cText = _dark ? Color.FromArgb(240, 242, 247) : Color.FromArgb(24, 27, 34);
            Color cMuted = _dark ? Color.FromArgb(170, 178, 192) : Color.FromArgb(95, 102, 116);
            Color cOrange = Color.FromArgb(255, 102, 0);

            BackColor = cBg;
            ForeColor = cText;
            Font = new Font("Segoe UI", 9.0f);

            Panel topBar = new Panel { Location = new Point(0, 0), Size = new Size(760, 4), BackColor = cOrange };
            Controls.Add(topBar);

            Label lblInfo = new Label
            {
                Location = new Point(16, 12),
                Size = new Size(728, 36),
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = cMuted,
                Font = new Font("Segoe UI", 8.8f),
                Text = _ar
                    ? "تحكم كامل في كل برامج بداية التشغيل (بما فيها iBOGY Assist نفسه) بطريقة آمنة تماماً وقابلة للإرجاع في أي وقت — نفس آلية Task Manager."
                    : "Full control over every Windows startup app (including iBOGY Assist itself) using Windows' safe, reversible StartupApproved mechanism — identical to Task Manager."
            };
            Controls.Add(lblInfo);

            _lv = new ListView
            {
                Location = new Point(16, 54),
                Size = new Size(728, 366),
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                GridLines = !_dark,
                BackColor = cCard,
                ForeColor = cText,
                Font = new Font("Segoe UI", 8.8f),
                BorderStyle = BorderStyle.FixedSingle
            };
            _lv.Columns.Add(_ar ? "اسم البرنامج" : "Program Name", 220);
            _lv.Columns.Add(_ar ? "المصدر" : "Source", 120);
            _lv.Columns.Add(_ar ? "المسار / الأمر" : "Command / Path", 376);
            Controls.Add(_lv);

            _lblStatus = new Label
            {
                Location = new Point(_ar ? 404 : 16, 434),
                Size = new Size(340, 34),
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = cMuted,
                Font = new Font("Segoe UI", 8.5f),
                Text = ""
            };
            Controls.Add(_lblStatus);

            _btnRefresh = MakeBtn(_ar ? "تحديث القائمة" : "Refresh", _ar ? 282 : 368, 434, 114, Color.FromArgb(0, 120, 212));
            _btnApply = MakeBtn(_ar ? "حفظ التغييرات" : "Apply Changes", _ar ? 126 : 490, 434, 146, cOrange);
            _btnApply.Font = new Font("Segoe UI Semibold", 9.1f, FontStyle.Bold);
            _btnClose = MakeBtn(_ar ? "إغلاق" : "Close", _ar ? 16 : 644, 434, 100, Color.FromArgb(90, 96, 110));

            _btnRefresh.Click += (s, e) => LoadStartupEntries();
            _btnApply.Click += (s, e) => ApplyChanges();
            _btnClose.Click += (s, e) => Close();

            LoadStartupEntries();
        }

        private Button MakeBtn(string text, int x, int y, int w, Color bg)
        {
            Button b = new Button
            {
                Text = text,
                UseMnemonic = false,
                Location = new Point(x, y),
                Size = new Size(w, 36),
                FlatStyle = FlatStyle.Flat,
                BackColor = bg,
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 8.7f),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.EnabledChanged += (s, e) => b.Invalidate();
            b.Paint += (s, e) =>
            {
                if (b.Enabled) return;
                Color fill = _dark ? Color.FromArgb(40, 44, 54) : Color.FromArgb(220, 224, 232);
                Color bdr = _dark ? Color.FromArgb(62, 68, 82) : Color.FromArgb(192, 198, 210);
                Color txt = _dark ? Color.FromArgb(154, 162, 178) : Color.FromArgb(112, 120, 134);
                using (SolidBrush br = new SolidBrush(fill)) e.Graphics.FillRectangle(br, b.ClientRectangle);
                using (Pen pen = new Pen(bdr, 1)) e.Graphics.DrawRectangle(pen, 0, 0, b.Width - 1, b.Height - 1);
                using (SolidBrush tb = new SolidBrush(txt))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    if (_ar) sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
                    e.Graphics.DrawString(b.Text, b.Font, tb, b.ClientRectangle, sf);
                }
            };
            Controls.Add(b);
            return b;
        }

        private void LoadStartupEntries()
        {
            _lv.Items.Clear();
            _entries.Clear();

            ReadRegRun(Registry.CurrentUser, false, false, "HKCU Run");
            ReadRegRun(Registry.LocalMachine, true, false, "HKLM Run");
            ReadRegRun(Registry.LocalMachine, true, true, "HKLM Run (32-bit)");

            ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "User Startup", true);
            ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "All Users Startup", true);
            ReadStartupFolder(DisabledUserBackup, _ar ? "معطّل (مستخدم)" : "Disabled (User)", false);
            ReadStartupFolder(DisabledCommonBackup, _ar ? "معطّل (الجميع)" : "Disabled (All Users)", false);
            ReadStartupFolder(DisabledFolderBackup, _ar ? "معطّل (مجلد)" : "Disabled Folder", false);

            _lv.BeginUpdate();
            foreach (StartupEntry e in _entries)
            {
                string displayName = e.Name;
                if (string.Equals(e.Name, "iBogyAssist", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(e.Name, "iBogyKeyFix", StringComparison.OrdinalIgnoreCase))
                    displayName = _ar ? "iBOGY Assist (موصى به — خفيف جداً)" : "iBOGY Assist (Recommended — Lightweight)";

                ListViewItem li = new ListViewItem(displayName);
                li.SubItems.Add(e.SourceLabel);
                li.SubItems.Add(e.Command);
                li.Checked = e.InitialEnabled;
                li.Tag = e;
                _lv.Items.Add(li);
            }
            _lv.EndUpdate();

            _lblStatus.Text = _ar
                ? ("إجمالي برامج بداية التشغيل: " + _entries.Count)
                : ("Total startup items: " + _entries.Count);
        }

        private void ReadRegRun(RegistryKey hive, bool isHklm, bool isWow64, string label)
        {
            try
            {
                RegistryView view = isWow64 ? RegistryView.Registry32 : RegistryView.Registry64;
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(isHklm ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, view))
                using (RegistryKey runKey = baseKey.OpenSubKey(RunSubKey, false))
                {
                    if (runKey == null) return;
                    Dictionary<string, bool> approvedMap = ReadApprovedMap(baseKey, isWow64 ? ApprovedSubKey32 : ApprovedSubKey);
                    foreach (string name in runKey.GetValueNames())
                    {
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        string cmd = Convert.ToString(runKey.GetValue(name) ?? "");
                        bool enabled = true;
                        bool flag;
                        if (approvedMap.TryGetValue(name, out flag)) enabled = flag;

                        _entries.Add(new StartupEntry
                        {
                            Name = name,
                            Command = cmd,
                            SourceLabel = label,
                            IsRegistry = true,
                            IsHklm = isHklm,
                            IsWow64 = isWow64,
                            InitialEnabled = enabled
                        });
                    }
                }
            }
            catch { }
        }

        private static Dictionary<string, bool> ReadApprovedMap(RegistryKey baseKey, string subKeyPath)
        {
            Dictionary<string, bool> map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey appKey = baseKey.OpenSubKey(subKeyPath, false))
                {
                    if (appKey == null) return map;
                    foreach (string n in appKey.GetValueNames())
                    {
                        byte[] data = appKey.GetValue(n) as byte[];
                        if (data != null && data.Length > 0)
                        {
                            // In Windows StartupApproved: even byte (0x02 / 0x06) = Enabled; odd byte (0x03 / 0x01 / 0x07) = Disabled
                            map[n] = (data[0] % 2 == 0);
                        }
                    }
                }
            }
            catch { }
            return map;
        }

        private void ReadStartupFolder(string dir, string label, bool enabled)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return;
                foreach (string file in Directory.GetFiles(dir))
                {
                    string fn = Path.GetFileName(file);
                    if (string.Equals(fn, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    _entries.Add(new StartupEntry
                    {
                        Name = Path.GetFileNameWithoutExtension(fn),
                        Command = file,
                        SourceLabel = label,
                        IsRegistry = false,
                        FilePath = file,
                        InitialEnabled = enabled
                    });
                }
            }
            catch { }
        }

        private void ApplyChanges()
        {
            int changed = 0, failed = 0;
            foreach (ListViewItem li in _lv.Items)
            {
                StartupEntry e = li.Tag as StartupEntry;
                if (e == null || li.Checked == e.InitialEnabled) continue;

                try
                {
                    if (e.IsRegistry)
                    {
                        RegistryView view = e.IsWow64 ? RegistryView.Registry32 : RegistryView.Registry64;
                        string appPath = e.IsWow64 ? ApprovedSubKey32 : ApprovedSubKey;
                        using (RegistryKey baseKey = RegistryKey.OpenBaseKey(e.IsHklm ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, view))
                        using (RegistryKey appKey = baseKey.CreateSubKey(appPath))
                        {
                            byte[] state = new byte[12];
                            state[0] = (byte)(li.Checked ? 0x02 : 0x03);
                            appKey.SetValue(e.Name, state, RegistryValueKind.Binary);
                        }
                        e.InitialEnabled = li.Checked;
                        changed++;
                        if (_logger != null) _logger.Ok("Startup " + (li.Checked ? "ENABLED" : "DISABLED") + ": " + e.Name);
                    }
                    else
                    {
                        bool isCommon = e.IsCommonStartup
                            || e.FilePath.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), StringComparison.OrdinalIgnoreCase)
                            || e.FilePath.StartsWith(DisabledCommonBackup, StringComparison.OrdinalIgnoreCase);
                        string backupDir = isCommon ? DisabledCommonBackup : DisabledUserBackup;
                        Directory.CreateDirectory(backupDir);
                        string fn = Path.GetFileName(e.FilePath);
                        if (!li.Checked)
                        {
                            string dst = Path.Combine(backupDir, fn);
                            if (File.Exists(dst)) File.Delete(dst);
                            File.Move(e.FilePath, dst);
                            e.FilePath = dst;
                            e.IsCommonStartup = isCommon;
                        }
                        else
                        {
                            string restoreStartup = isCommon
                                ? Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup)
                                : Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                            string dst = Path.Combine(restoreStartup, fn);
                            if (File.Exists(dst)) File.Delete(dst);
                            File.Move(e.FilePath, dst);
                            e.FilePath = dst;
                        }
                        e.InitialEnabled = li.Checked;
                        changed++;
                        if (_logger != null) _logger.Ok("Startup folder item " + (li.Checked ? "ENABLED" : "DISABLED") + ": " + e.Name);
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    if (_logger != null) _logger.Warn("Could not toggle startup item '" + e.Name + "': " + ex.Message);
                }
            }

            LoadStartupEntries();
            _lblStatus.Text = _ar
                ? ("تم تطبيق التغييرات (" + changed + ")" + (failed > 0 ? (" | فشل: " + failed) : ""))
                : ("Applied " + changed + " change(s)" + (failed > 0 ? (" | Failed: " + failed) : ""));
        }
    }
}
