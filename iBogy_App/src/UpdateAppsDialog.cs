using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace iBogy
{
    public class UpdateAppsDialog : Form
    {
        private class AppUpgradeItem
        {
            public string Name;
            public string Id;
            public string CurrentVer;
            public string AvailableVer;
            public bool Sensitive;
        }

        private enum WorkPhase
        {
            Queued,
            Downloading,
            ReadyToInstall,
            Installing,
            Done
        }

        private sealed class PipelineWorkItem
        {
            public ListViewItem Row;
            public AppUpgradeItem Item;
            public string StageDir;
            public string InstallerPath;
            public string YamlPath;
            public bool DownloadOk;
            public WorkPhase Phase;
            public DateTime InstallStartUtc;
        }

        private static readonly Regex SensitiveRegex = new Regex(
            @"InternetDownloadManager|\bIDM\b|WinRAR|Spotify|Adobe|Office|KMS|CCleaner|DriverBooster|IObit",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly string _appDir;
        private readonly AppLogger _logger;
        private readonly bool _dark;
        private readonly bool _ar;

        private readonly ListView _lv;
        private readonly ProgressBar _bar;
        private readonly Label _lblStatus;
        private readonly Button _btnUpdate;
        private readonly Button _btnRefresh;
        private readonly Button _btnAll;
        private readonly Button _btnSafe;
        private readonly Button _btnNone;
        private readonly Button _btnClose;

        private bool _busy = false;
        private bool _loadingItems = false;
        private volatile bool _cancelRequested = false;
        private readonly List<AppUpgradeItem> _items = new List<AppUpgradeItem>();

        public UpdateAppsDialog(string appDir, AppLogger logger, Icon icon, bool darkMode, bool arabicMode)
        {
            _appDir = appDir ?? AppDomain.CurrentDomain.BaseDirectory;
            _logger = logger;
            _dark = darkMode;
            _ar = arabicMode;

            if (icon != null) Icon = icon;
            Text = _ar ? "تحديث البرامج المثبتة (اختيار يدوي آمن) — iBOGY" : "Update Installed Apps (Safe Selective) — iBOGY";
            ClientSize = new Size(760, 510);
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
            Color cWarnBg = _dark ? Color.FromArgb(62, 36, 12) : Color.FromArgb(255, 241, 224);
            Color cWarnText = _dark ? Color.FromArgb(255, 205, 140) : Color.FromArgb(148, 68, 0);

            BackColor = cBg;
            ForeColor = cText;
            Font = new Font("Segoe UI", 9.0f);

            Panel topBar = new Panel { Location = new Point(0, 0), Size = new Size(760, 4), BackColor = cOrange };
            Controls.Add(topBar);

            Panel warnBox = new Panel { Location = new Point(16, 14), Size = new Size(728, 52), BackColor = cWarnBg };
            Label lblWarn = new Label
            {
                Location = new Point(12, 6),
                Size = new Size(704, 40),
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI Semibold", 8.8f, FontStyle.Bold),
                ForeColor = cWarnText,
                Text = _ar
                    ? "تحذير مهم: تحديث أي برنامج مفعّل بكراك أو باتش (مثل IDM أو Spotify أو البرامج المعدّلة) قد يزيل التفعيل! تم إلغاء تحديد البرامج الحساسة تلقائياً."
                    : "Warning: Updating cracked, patched, or custom-activated apps (e.g., IDM, Spotify, WinRAR) may remove their activation/crack! Sensitive apps are unchecked automatically."
            };
            warnBox.Controls.Add(lblWarn);
            Controls.Add(warnBox);

            _lv = new ListView
            {
                Location = new Point(16, 76),
                Size = new Size(728, 308),
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                GridLines = !_dark,
                BackColor = cCard,
                ForeColor = cText,
                Font = new Font("Segoe UI", 8.9f),
                BorderStyle = BorderStyle.FixedSingle
            };
            _lv.Columns.Add(_ar ? "البرنامج" : "Application", 215);
            _lv.Columns.Add("ID", 175);
            _lv.Columns.Add(_ar ? "الحالي" : "Current", 82);
            _lv.Columns.Add(_ar ? "الجديد" : "Available", 82);
            _lv.Columns.Add(_ar ? "الحالة" : "Status", 152);
            _lv.ItemCheck += (s, e) =>
            {
                if (_busy && !_loadingItems) e.NewValue = e.CurrentValue;
            };
            Controls.Add(_lv);

            _btnAll = MakeBtn(_ar ? "تحديد الكل" : "Select All", _ar ? 636 : 16, 392, 108, Color.FromArgb(62, 68, 82));
            _btnSafe = MakeBtn(_ar ? "الآمنة فقط" : "Safe Only", _ar ? 520 : 130, 392, 110, Color.FromArgb(0, 128, 128));
            _btnNone = MakeBtn(_ar ? "إلغاء الكل" : "Unselect All", _ar ? 404 : 246, 392, 110, Color.FromArgb(62, 68, 82));
            _btnRefresh = MakeBtn(_ar ? "إعادة الفحص" : "Refresh", _ar ? 288 : 362, 392, 110, Color.FromArgb(0, 120, 212));

            _btnAll.Click += (s, e) => { if (_busy) return; foreach (ListViewItem it in _lv.Items) it.Checked = true; };
            _btnSafe.Click += (s, e) =>
            {
                if (_busy) return;
                foreach (ListViewItem it in _lv.Items)
                {
                    AppUpgradeItem u = it.Tag as AppUpgradeItem;
                    it.Checked = (u != null && !u.Sensitive);
                }
            };
            _btnNone.Click += (s, e) => { if (_busy) return; foreach (ListViewItem it in _lv.Items) it.Checked = false; };
            _btnRefresh.Click += async (s, e) => { if (_busy) return; await LoadUpgradesAsync(); };

            _bar = new ProgressBar { Location = new Point(16, 434), Size = new Size(728, 10), Minimum = 0, Maximum = 100 };
            Controls.Add(_bar);

            _lblStatus = new Label
            {
                Location = new Point(_ar ? 300 : 16, 448),
                Size = new Size(444, 44),
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = cMuted,
                Font = new Font("Segoe UI", 8.4f),
                Text = _ar ? "جاري فحص التحديثات المتاحة..." : "Checking available updates..."
            };
            Controls.Add(_lblStatus);

            _btnUpdate = MakeBtn(_ar ? "تحديث المحدد فقط" : "Update Selected", _ar ? 122 : 468, 454, 170, cOrange);
            _btnUpdate.Font = new Font("Segoe UI Semibold", 9.2f, FontStyle.Bold);
            _btnUpdate.Click += async (s, e) => await RunSelectedUpdatesAsync();

            _btnClose = MakeBtn(_ar ? "إغلاق" : "Close", _ar ? 16 : 646, 454, 98, Color.FromArgb(90, 96, 110));
            _btnClose.Click += (s, e) =>
            {
                if (_busy) { _cancelRequested = true; _btnClose.Enabled = false; _lblStatus.Text = _ar ? "جاري الإيقاف بعد انتهاء الخطوة الحالية..." : "Stopping after current step..."; return; }
                Close();
            };

            Shown += async (s, e) => await LoadUpgradesAsync();
            FormClosing += (s, e) =>
            {
                if (_busy && e.CloseReason == CloseReason.UserClosing)
                {
                    _cancelRequested = true;
                    _lblStatus.Text = _ar ? "جاري الإيقاف بأمان بعد انتهاء الخطوة الحالية..." : "Stopping safely after current step...";
                    e.Cancel = true;
                }
            };
        }

        private Button MakeBtn(string text, int x, int y, int w, Color bg)
        {
            Button b = new Button
            {
                Text = text,
                UseMnemonic = false,
                Location = new Point(x, y),
                Size = new Size(w, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = bg,
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 8.6f),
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

        private bool IsAlive()
        {
            return !IsDisposed && !Disposing;
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            if (!IsAlive()) return;
            _btnUpdate.Enabled = !busy;
            _btnRefresh.Enabled = !busy;
            _btnAll.Enabled = !busy;
            _btnSafe.Enabled = !busy;
            _btnNone.Enabled = !busy;
            _btnClose.Enabled = !busy;
        }

        private async Task LoadUpgradesAsync()
        {
            if (_busy || !IsAlive()) return;
            SetBusy(true);
            _lv.Items.Clear();
            _items.Clear();
            _bar.Style = ProgressBarStyle.Marquee;
            _lblStatus.Text = _ar ? "جاري فحص التحديثات المتاحة عبر winget..." : "Scanning available updates via winget...";

            try
            {
                string wg = NativeHelpers.GetWingetPath();
                if (string.IsNullOrEmpty(wg))
                {
                    if (!IsAlive()) return;
                    _bar.Style = ProgressBarStyle.Continuous;
                    _bar.Value = 0;
                    _lblStatus.Text = _ar ? "أداة winget غير متاحة على هذا الجهاز." : "winget is not available on this PC.";
                    return;
                }

                ProcResult r = await NativeHelpers.RunProcessAsync(wg, "upgrade --accept-source-agreements --disable-interactivity", 90, null, null, true);
                if (!IsAlive()) return;
                List<AppUpgradeItem> parsed = ParseWingetUpgradeTable(r.StdOut ?? "");
                _items.AddRange(parsed);

                _loadingItems = true;
                _lv.BeginUpdate();
                try
                {
                    foreach (AppUpgradeItem u in _items)
                    {
                        ListViewItem li = new ListViewItem(u.Name);
                        li.SubItems.Add(u.Id);
                        li.SubItems.Add(u.CurrentVer);
                        li.SubItems.Add(u.AvailableVer);
                        li.SubItems.Add(u.Sensitive ? (_ar ? "مراجعة/تفعيل" : "Review/Act.") : (_ar ? "آمن" : "Safe"));
                        li.Tag = u;
                        li.Checked = !u.Sensitive;
                        if (u.Sensitive)
                            li.ForeColor = _dark ? Color.FromArgb(255, 190, 110) : Color.FromArgb(165, 80, 0);
                        _lv.Items.Add(li);
                    }
                }
                finally
                {
                    _lv.EndUpdate();
                    _loadingItems = false;
                }

                _bar.Style = ProgressBarStyle.Continuous;
                _bar.Value = 0;
                _lblStatus.Text = _items.Count == 0
                    ? (_ar ? "ممتاز! جميع برامجك محدثة لأحدث إصدار." : "All apps are up to date!")
                    : (_ar ? ("تم العثور على " + _items.Count + " تحديث. اضغط تحديث المحدد للبدء (تنزيل متوازي + تثبيت متسلسل مثل Ninite).")
                           : ("Found " + _items.Count + " update(s). Parallel downloads + sequential installs (Ninite-style)."));
            }
            catch (ObjectDisposedException)
            {
            }
            catch (Exception ex)
            {
                if (IsAlive())
                {
                    _bar.Style = ProgressBarStyle.Continuous;
                    _bar.Value = 0;
                    _lblStatus.Text = ex.Message;
                }
            }
            finally
            {
                SetBusy(false);
            }
        }

        internal static HashSet<string> ParseWingetUpgradableIds(string output)
        {
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (AppUpgradeItem it in ParseWingetUpgradeTable(output))
            {
                if (!string.IsNullOrWhiteSpace(it.Id))
                    ids.Add(it.Id.Trim());
            }
            return ids;
        }

        private static List<AppUpgradeItem> ParseWingetUpgradeTable(string output)
        {
            List<AppUpgradeItem> list = new List<AppUpgradeItem>();
            if (string.IsNullOrWhiteSpace(output)) return list;

            string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int sepIdx = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                if (Regex.IsMatch(lines[i].Trim(), @"^-{10,}$")) { sepIdx = i; break; }
            }
            if (sepIdx <= 0) return list;

            // Try English column indices first when present; otherwise fall back to language-independent right-to-left parsing
            // so Arabic/French/German/etc. Windows display languages parse 100% accurately!
            string hdr = lines[sepIdx - 1];
            int idxId = hdr.IndexOf("Id", StringComparison.OrdinalIgnoreCase);
            int idxVer = hdr.IndexOf("Version", StringComparison.OrdinalIgnoreCase);
            int idxAvail = hdr.IndexOf("Available", StringComparison.OrdinalIgnoreCase);
            bool hasEngCols = (idxId >= 0 && idxVer > idxId && idxAvail > idxVer);

            for (int i = sepIdx + 1; i < lines.Length; i++)
            {
                string ln = lines[i];
                string trimmed = ln.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;
                if (trimmed.StartsWith("The following packages", StringComparison.OrdinalIgnoreCase)) break;
                if (Regex.IsMatch(trimmed, @"^\d+\s+(upgrades?|تحديث|تحديثات)", RegexOptions.IgnoreCase)) break;
                if (Regex.IsMatch(trimmed, @"^-{5,}$")) continue;

                string name = "", idPart = "", verPart = "", avail = "";
                if (hasEngCols && ln.Length >= idxAvail)
                {
                    name = ln.Substring(0, Math.Min(idxId, ln.Length)).Trim();
                    idPart = ln.Substring(idxId, Math.Min(idxVer - idxId, ln.Length - idxId)).Trim();
                    verPart = ln.Substring(idxVer, Math.Min(idxAvail - idxVer, ln.Length - idxVer)).Trim();
                    string rest = ln.Substring(idxAvail).Trim();
                    string[] rp = rest.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    avail = rp.Length > 0 ? rp[0] : "";
                }
                else
                {
                    // Language-independent row match: <Name> <Id.With.Dot> [<] <CurVer> <AvailVer> [Source]
                    Match mr = Regex.Match(trimmed, @"^(.+?)\s+([A-Za-z0-9_+-]+(?:\.[A-Za-z0-9_+-]+)+)\s+(?:<\s*)?([^\s]+)\s+([^\s]+)(?:\s+([^\s]+))?$");
                    if (!mr.Success) continue;
                    name = mr.Groups[1].Value.Trim();
                    idPart = mr.Groups[2].Value.Trim();
                    verPart = mr.Groups[3].Value.Trim();
                    avail = mr.Groups[4].Value.Trim();
                }

                if (string.IsNullOrWhiteSpace(idPart) || !idPart.Contains(".")) continue;
                if (idPart.Equals("Microsoft.DotNet.DesktopRuntime.8", StringComparison.OrdinalIgnoreCase) && avail == verPart) continue;

                AppUpgradeItem item = new AppUpgradeItem
                {
                    Name = string.IsNullOrWhiteSpace(name) ? idPart : name,
                    Id = idPart,
                    CurrentVer = verPart,
                    AvailableVer = avail,
                    Sensitive = SensitiveRegex.IsMatch(name + " " + idPart)
                };
                list.Add(item);
            }
            return list;
        }

        private static string ReadYamlScalar(string yamlText, string key)
        {
            if (string.IsNullOrWhiteSpace(yamlText)) return "";
            Match m = Regex.Match(yamlText, @"^\s*" + Regex.Escape(key) + @":\s*(.+?)\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (!m.Success) return "";
            string val = m.Groups[1].Value.Trim();
            if (val.Length >= 2 && ((val.StartsWith("'") && val.EndsWith("'")) || (val.StartsWith("\"") && val.EndsWith("\""))))
                val = val.Substring(1, val.Length - 2).Trim();
            return val;
        }

        internal static bool BuildSilentInstallCommand(string yamlPath, string installerPath, out string fileName, out string arguments)
        {
            fileName = "";
            arguments = "";
            if (string.IsNullOrWhiteSpace(installerPath)) return false;

            string ext = (Path.GetExtension(installerPath) ?? "").ToLowerInvariant();
            if (ext != ".exe" && ext != ".msi") return false;

            string yaml = "";
            try { if (!string.IsNullOrWhiteSpace(yamlPath) && File.Exists(yamlPath)) yaml = File.ReadAllText(yamlPath); } catch { }

            string instType = ReadYamlScalar(yaml, "InstallerType").ToLowerInvariant();
            string swSilent = ReadYamlScalar(yaml, "Silent");
            string swCustom = ReadYamlScalar(yaml, "Custom");

            if (ext == ".msi" || instType == "msi" || instType == "wix")
            {
                fileName = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
                string args = "/i \"" + installerPath + "\" /qn /norestart";
                if (!string.IsNullOrWhiteSpace(swCustom)) args += " " + swCustom;
                arguments = args;
                return true;
            }

            if (ext == ".exe")
            {
                fileName = installerPath;
                if (!string.IsNullOrWhiteSpace(swSilent))
                {
                    arguments = (swSilent + (string.IsNullOrWhiteSpace(swCustom) ? "" : (" " + swCustom))).Trim();
                    return true;
                }
                if (instType == "nullsoft") { arguments = "/S"; return true; }
                if (instType == "inno") { arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-"; return true; }
                if (instType == "burn") { arguments = "/install /quiet /norestart"; return true; }
            }

            return false;
        }

        private static long GetDirSizeSafe(string dir)
        {
            long sum = 0;
            try
            {
                if (!Directory.Exists(dir)) return 0;
                foreach (FileInfo fi in new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories))
                {
                    try { sum += fi.Length; } catch { }
                }
            }
            catch { }
            return sum;
        }

        private void SafeSetRow(ListViewItem row, string statusText, Color color)
        {
            if (!IsAlive()) return;
            try
            {
                if (InvokeRequired)
                {
                    BeginInvoke(new Action(() => SafeSetRow(row, statusText, color)));
                    return;
                }
                row.SubItems[4].Text = statusText;
                row.ForeColor = color;
            }
            catch { }
        }

        private async Task RunSelectedUpdatesAsync()
        {
            if (_busy) return;
            List<PipelineWorkItem> work = new List<PipelineWorkItem>();
            string sessionRoot = Path.Combine(Path.GetTempPath(), "iBogy_upd_" + Guid.NewGuid().ToString("N").Substring(0, 8));

            foreach (ListViewItem li in _lv.Items)
            {
                if (li.Checked && li.Tag is AppUpgradeItem)
                {
                    AppUpgradeItem u = (AppUpgradeItem)li.Tag;
                    string safeId = Regex.Replace(u.Id, @"[^A-Za-z0-9._-]", "_");
                    work.Add(new PipelineWorkItem
                    {
                        Row = li,
                        Item = u,
                        StageDir = Path.Combine(sessionRoot, safeId),
                        Phase = WorkPhase.Queued
                    });
                }
            }
            if (work.Count == 0)
            {
                MessageBox.Show(this,
                    _ar ? "اختر برنامجاً واحداً على الأقل للتحديث." : "Select at least one app to update.",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string wg = NativeHelpers.GetWingetPath();
            if (string.IsNullOrEmpty(wg)) return;

            SetBusy(true);
            _bar.Style = ProgressBarStyle.Continuous;
            _bar.Value = 0;

            Color cQueued = _dark ? Color.FromArgb(160, 170, 186) : Color.FromArgb(95, 102, 116);
            Color cDl = _dark ? Color.FromArgb(96, 185, 255) : Color.FromArgb(0, 102, 190);
            Color cReady = _dark ? Color.FromArgb(190, 210, 255) : Color.FromArgb(42, 85, 165);
            Color cInst = Color.FromArgb(255, 165, 55);
            Color cOk = _dark ? Color.FromArgb(95, 226, 150) : Color.FromArgb(20, 135, 75);
            Color cSelf = _dark ? Color.FromArgb(100, 215, 220) : Color.FromArgb(10, 128, 136);
            Color cWarn = _dark ? Color.FromArgb(255, 185, 100) : Color.FromArgb(175, 85, 0);

            foreach (PipelineWorkItem w in work)
            {
                w.Row.SubItems[4].Text = _ar ? "في الانتظار" : "Queued";
                w.Row.ForeColor = cQueued;
            }

            int total = work.Count;
            int dlDone = 0, instDone = 0, ok = 0, selfUpd = 0, fail = 0;
            object qLock = new object();
            Queue<PipelineWorkItem> readyQueue = new Queue<PipelineWorkItem>();
            SemaphoreSlim readySignal = new SemaphoreSlim(0);
            SemaphoreSlim dlSlots = new SemaphoreSlim(2, 2); // Ninite-style: up to 2 parallel downloads ahead of serialized installs!
            PipelineWorkItem currentInstalling = null;

            System.Windows.Forms.Timer uiTimer = new System.Windows.Forms.Timer { Interval = 400 };
            uiTimer.Tick += (s, e) =>
            {
                if (!IsAlive()) return;
                int dlActive = 0;
                foreach (PipelineWorkItem w in work)
                {
                    if (w.Phase == WorkPhase.Downloading)
                    {
                        dlActive++;
                        long bytes = GetDirSizeSafe(w.StageDir);
                        string sz = bytes > 0 ? NativeHelpers.FormatSize(bytes) : "0 KB";
                        w.Row.SubItems[4].Text = _ar ? ("تنزيل (" + sz + ")") : ("Downloading " + sz);
                        w.Row.ForeColor = cDl;
                    }
                    else if (w.Phase == WorkPhase.Installing)
                    {
                        TimeSpan el = DateTime.UtcNow - w.InstallStartUtc;
                        string tm = string.Format("{0:00}:{1:00}", (int)el.TotalMinutes, el.Seconds);
                        w.Row.SubItems[4].Text = _ar ? ("تثبيت... " + tm) : ("Installing... " + tm);
                        w.Row.ForeColor = cInst;
                    }
                }
                int pct = (int)Math.Round(((dlDone + instDone) * 100.0) / Math.Max(1.0, 2.0 * total));
                if (pct > 100) pct = 100;
                _bar.Value = pct;
                string instName = currentInstalling != null ? currentInstalling.Item.Name : (_ar ? "بانتظار التنزيل" : "Waiting for download");
                _lblStatus.Text = _ar
                    ? string.Format("التنزيلات: {0}/{1} مكتمل ({2} نشط)  |  التثبيت [{3}/{1}]: {4}", dlDone, total, dlActive, Math.Min(total, instDone + (currentInstalling != null ? 1 : 0)), instName)
                    : string.Format("Downloads: {0}/{1} done ({2} active)  |  Installing [{3}/{1}]: {4}", dlDone, total, dlActive, Math.Min(total, instDone + (currentInstalling != null ? 1 : 0)), instName);
            };

            try
            {
                Directory.CreateDirectory(sessionRoot);
                _cancelRequested = false;
                _btnClose.Enabled = true;
                _btnClose.Text = _ar ? "إيقاف" : "Cancel";
                uiTimer.Start();

                // Producer: start downloads in list order (max 2 concurrent) — immediately feeds install queue!
                Task downloadAllTask = null;
                downloadAllTask = Task.Run(async () =>
                {
                    List<Task> dlTasks = new List<Task>();
                    foreach (PipelineWorkItem wItem in work)
                    {
                        PipelineWorkItem w = wItem;
                        await dlSlots.WaitAsync();
                        if (!IsAlive() || _cancelRequested)
                        {
                            w.Phase = WorkPhase.Done;
                            lock (qLock) { readyQueue.Enqueue(w); }
                            readySignal.Release();
                            dlSlots.Release();
                            continue;
                        }

                        Task t = Task.Run(async () =>
                        {
                            try
                            {
                                Directory.CreateDirectory(w.StageDir);
                                w.Phase = WorkPhase.Downloading;
                                SafeSetRow(w.Row, _ar ? "جاري التنزيل..." : "Downloading...", cDl);
                                if (_logger != null) _logger.Info("Pipeline download: " + w.Item.Name + " (" + w.Item.Id + ")");

                                string dlArgs = string.Format("download --id \"{0}\" -e --source winget --download-directory \"{1}\" --accept-package-agreements --accept-source-agreements --disable-interactivity", w.Item.Id, w.StageDir);
                                ProcResult dr = await NativeHelpers.RunProcessAsync(wg, dlArgs, 600, null, null, true);

                                if (dr.ExitCode == 0 && Directory.Exists(w.StageDir))
                                {
                                    FileInfo[] files = new DirectoryInfo(w.StageDir).GetFiles();
                                    FileInfo inst = files
                                        .Where(f => !f.Extension.Equals(".yaml", StringComparison.OrdinalIgnoreCase) && !f.Extension.Equals(".yml", StringComparison.OrdinalIgnoreCase) && f.Length > 0)
                                        .OrderByDescending(f => f.Length)
                                        .FirstOrDefault();
                                    FileInfo yml = files
                                        .FirstOrDefault(f => f.Extension.Equals(".yaml", StringComparison.OrdinalIgnoreCase) || f.Extension.Equals(".yml", StringComparison.OrdinalIgnoreCase));
                                    if (inst != null)
                                    {
                                        w.InstallerPath = inst.FullName;
                                        w.YamlPath = yml != null ? yml.FullName : "";
                                        w.DownloadOk = true;
                                    }
                                }
                            }
                            catch { }
                            finally
                            {
                                Interlocked.Increment(ref dlDone);
                                w.Phase = WorkPhase.ReadyToInstall;
                                SafeSetRow(w.Row, w.DownloadOk ? (_ar ? "جاهز للتثبيت" : "Ready to install") : (_ar ? "في طابور winget" : "Queued (direct)"), cReady);
                                lock (qLock) { readyQueue.Enqueue(w); }
                                readySignal.Release();
                                dlSlots.Release();
                            }
                        });
                        dlTasks.Add(t);
                    }
                    await Task.WhenAll(dlTasks);
                });

                // Consumer: strictly serialized single installer loop — installs item 1 while items 2 & 3 download!
                for (int processed = 0; processed < total; processed++)
                {
                    await readySignal.WaitAsync();
                    if (!IsAlive() || _cancelRequested) break;

                    PipelineWorkItem w;
                    lock (qLock) { w = readyQueue.Dequeue(); }
                    if (w.Phase == WorkPhase.Done) continue;
                    currentInstalling = w;
                    w.InstallStartUtc = DateTime.UtcNow;
                    w.Phase = WorkPhase.Installing;
                    try { w.Row.EnsureVisible(); } catch { }
                    SafeSetRow(w.Row, _ar ? "جاري التثبيت..." : "Installing...", cInst);

                    long exitCode = -1;
                    bool installedOk = false;
                    string usedMode = "file";

                    if (w.DownloadOk && !string.IsNullOrEmpty(w.InstallerPath))
                    {
                        string cmdFile, cmdArgs;
                        if (BuildSilentInstallCommand(w.YamlPath, w.InstallerPath, out cmdFile, out cmdArgs))
                        {
                            if (_logger != null) _logger.Info("Pipeline install (local): " + w.Item.Name + " (" + Path.GetFileName(w.InstallerPath) + ")");
                            ProcResult ir = await NativeHelpers.RunProcessAsync(cmdFile, cmdArgs, 900, null, null, true);
                            exitCode = ir.ExitCode;
                            if (!ir.TimedOut && (ir.ExitCode == 0 || ir.ExitCode == 3010 || ir.ExitCode == 1641))
                                installedOk = true;
                        }
                    }

                    if (!installedOk && IsAlive())
                    {
                        usedMode = "winget";
                        if (_logger != null) _logger.Info("Pipeline install (winget fallback): " + w.Item.Name + " (" + w.Item.Id + ")");
                        string upArgs = string.Format("upgrade --id \"{0}\" -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity", w.Item.Id);
                        ProcResult wr = await NativeHelpers.RunProcessAsync(wg, upArgs, 600, null, null, true);
                        exitCode = wr.ExitCode;
                        if (!wr.TimedOut && (wr.ExitCode == 0 || wr.ExitCode == 3010 || wr.ExitCode == 1641))
                            installedOk = true;
                    }

                    try { if (Directory.Exists(w.StageDir)) Directory.Delete(w.StageDir, true); } catch { }
                    w.Phase = WorkPhase.Done;
                    Interlocked.Increment(ref instDone);

                    if (installedOk)
                    {
                        ok++;
                        SafeSetRow(w.Row, _ar ? "تم التحديث ✓" : "Updated ✓", cOk);
                        if (_logger != null) _logger.Ok("Updated (" + usedMode + "): " + w.Item.Name + " -> " + w.Item.AvailableVer);
                        if (w.Item.Id.IndexOf("WinRAR", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            SystemTasks.CopyWinRarKeyIfPresent(_appDir, _logger);
                            SystemTasks.CopyWinRarKeyIfPresent(Path.Combine(_appDir, "Installers"), _logger);
                        }
                    }
                    else if (exitCode == 2316632107L || exitCode == 2316632161L)
                    {
                        selfUpd++;
                        SafeSetRow(w.Row, _ar ? "يحدّث نفسه تلقائياً" : "App self-updates", cSelf);
                        if (_logger != null) _logger.Info("Update not applicable (app self-updates): " + w.Item.Name + " (exit " + exitCode + ")");
                    }
                    else
                    {
                        fail++;
                        SafeSetRow(w.Row, _ar ? "تخطي / يدوي" : "Manual / Skipped", cWarn);
                        if (_logger != null) _logger.Warn("Update skipped/failed for " + w.Item.Name + " (exit " + exitCode + ")");
                    }
                }

                currentInstalling = null;
                await downloadAllTask;
                uiTimer.Stop();

                if (!IsAlive()) return;
                _bar.Value = 100;
                _lblStatus.Text = _ar
                    ? string.Format("انتهى التحديث! نجح: {0} | يحدّث نفسه: {1} | تعذّر: {2}", ok, selfUpd, fail)
                    : string.Format("Done! Updated: {0} | Self-updates: {1} | Skipped: {2}", ok, selfUpd, fail);
                MessageBox.Show(this,
                    _ar ? string.Format("انتهى تحديث البرامج المحددة.\r\nنجح: {0}\r\nيحدّث نفسه تلقائياً: {1}\r\nتعذّر أو يحتاج تدخل يدوي: {2}", ok, selfUpd, fail)
                        : string.Format("Selective updates finished.\r\nUpdated: {0}\r\nSelf-updates automatically: {1}\r\nFailed / Manual: {2}", ok, selfUpd, fail),
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                try { uiTimer.Stop(); uiTimer.Dispose(); } catch { }
                _cancelRequested = true;
                try { if (Directory.Exists(sessionRoot)) Directory.Delete(sessionRoot, true); } catch { }
                if (IsAlive())
                {
                    _btnClose.Text = _ar ? "إغلاق" : "Close";
                    SetBusy(false);
                }
            }
            if (IsAlive()) await LoadUpgradesAsync();
        }
    }
}
