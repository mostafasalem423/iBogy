using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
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
            _lv.Columns.Add(_ar ? "البرنامج" : "Application", 250);
            _lv.Columns.Add("ID", 210);
            _lv.Columns.Add(_ar ? "الحالي" : "Current", 90);
            _lv.Columns.Add(_ar ? "الجديد" : "Available", 90);
            _lv.Columns.Add(_ar ? "الحالة" : "Note", 80);
            _lv.ItemCheck += (s, e) =>
            {
                if (_busy && !_loadingItems) e.NewValue = e.CurrentValue;
            };
            Controls.Add(_lv);

            _btnAll = MakeBtn(_ar ? "تحديد الكل" : "Select All", 16, 392, 108, Color.FromArgb(62, 68, 82));
            _btnSafe = MakeBtn(_ar ? "الآمنة فقط" : "Safe Only", 130, 392, 110, Color.FromArgb(0, 128, 128));
            _btnNone = MakeBtn(_ar ? "إلغاء الكل" : "Unselect All", 246, 392, 110, Color.FromArgb(62, 68, 82));
            _btnRefresh = MakeBtn(_ar ? "إعادة الفحص" : "Refresh", 362, 392, 110, Color.FromArgb(0, 120, 212));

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
                Location = new Point(16, 448),
                Size = new Size(440, 44),
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = cMuted,
                Font = new Font("Segoe UI", 8.5f),
                Text = _ar ? "جاري فحص التحديثات المتاحة..." : "Checking available updates..."
            };
            Controls.Add(_lblStatus);

            _btnUpdate = MakeBtn(_ar ? "تحديث المحدد فقط" : "Update Selected", 468, 454, 170, cOrange);
            _btnUpdate.Font = new Font("Segoe UI Semibold", 9.2f, FontStyle.Bold);
            _btnUpdate.Click += async (s, e) => await RunSelectedUpdatesAsync();

            _btnClose = MakeBtn(_ar ? "إغلاق" : "Close", 646, 454, 98, Color.FromArgb(90, 96, 110));
            _btnClose.Click += (s, e) => { if (!_busy) Close(); };

            Shown += async (s, e) => await LoadUpgradesAsync();
            FormClosing += (s, e) => { if (_busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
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
                TextFormatFlags fl = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
                if (_ar) fl |= TextFormatFlags.RightToLeft;
                TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, txt, fl);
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
                    _loadingItems = false;
                    if (IsAlive()) _lv.EndUpdate();
                }

                if (!IsAlive()) return;
                _bar.Style = ProgressBarStyle.Continuous;
                _bar.Value = 0;
                _lblStatus.Text = _items.Count == 0
                    ? (_ar ? "كل برامجك محدّثة لأحدث إصدار!" : "All installed winget apps are up to date!")
                    : (_ar
                        ? ("تم العثور على " + _items.Count + " تحديث متاح. راجع الاختيارات ثم اضغط تحديث المحدد.")
                        : ("Found " + _items.Count + " available update(s). Review selections, then click Update Selected."));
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

            string hdr = lines[sepIdx - 1];
            int idxId = hdr.IndexOf("Id", StringComparison.OrdinalIgnoreCase);
            int idxVer = hdr.IndexOf("Version", StringComparison.OrdinalIgnoreCase);
            int idxAvail = hdr.IndexOf("Available", StringComparison.OrdinalIgnoreCase);
            if (idxId < 0 || idxVer < 0 || idxAvail < 0) return list;

            for (int i = sepIdx + 1; i < lines.Length; i++)
            {
                string ln = lines[i];
                if (ln.Length < idxAvail) continue;
                if (ln.TrimStart().StartsWith("The following packages", StringComparison.OrdinalIgnoreCase)) break;
                if (Regex.IsMatch(ln.Trim(), @"^\d+\s+upgrades?\s+available", RegexOptions.IgnoreCase)) break;

                string name = ln.Substring(0, Math.Min(idxId, ln.Length)).Trim();
                string idPart = ln.Substring(idxId, Math.Min(idxVer - idxId, ln.Length - idxId)).Trim();
                string verPart = ln.Substring(idxVer, Math.Min(idxAvail - idxVer, ln.Length - idxVer)).Trim();
                string rest = ln.Substring(idxAvail).Trim();
                string avail = rest.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)[0];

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

        private async Task RunSelectedUpdatesAsync()
        {
            if (_busy) return;
            List<ListViewItem> selectedRows = new List<ListViewItem>();
            foreach (ListViewItem li in _lv.Items)
            {
                if (li.Checked && li.Tag is AppUpgradeItem)
                    selectedRows.Add(li);
            }
            if (selectedRows.Count == 0)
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
            int ok = 0, fail = 0;

            try
            {
                for (int i = 0; i < selectedRows.Count; i++)
                {
                    ListViewItem row = selectedRows[i];
                    AppUpgradeItem u = (AppUpgradeItem)row.Tag;
                    row.SubItems[4].Text = _ar ? "جاري التحديث..." : "Updating...";
                    row.ForeColor = Color.FromArgb(255, 170, 70);
                    row.EnsureVisible();
                    _lblStatus.Text = _ar
                        ? ("[" + (i + 1) + "/" + selectedRows.Count + "] جاري تحديث " + u.Name + " ...")
                        : ("[" + (i + 1) + "/" + selectedRows.Count + "] Updating " + u.Name + " ...");
                    if (_logger != null) _logger.Info("Selective update: " + u.Name + " (" + u.Id + ")");

                    string args = string.Format("upgrade --id \"{0}\" -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity", u.Id);
                    ProcResult r = await NativeHelpers.RunProcessAsync(wg, args, 600, null, null, true);
                    if (!IsAlive()) return;

                    if (r.ExitCode == 0)
                    {
                        ok++;
                        row.SubItems[4].Text = _ar ? "تم التحديث ✓" : "Updated ✓";
                        row.ForeColor = _dark ? Color.FromArgb(95, 226, 150) : Color.FromArgb(20, 135, 75);
                        if (_logger != null) _logger.Ok("Updated: " + u.Name + " -> " + u.AvailableVer);
                        if (u.Id.IndexOf("WinRAR", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            SystemTasks.CopyWinRarKeyIfPresent(_appDir, _logger);
                            SystemTasks.CopyWinRarKeyIfPresent(Path.Combine(_appDir, "Installers"), _logger);
                        }
                    }
                    else
                    {
                        fail++;
                        row.SubItems[4].Text = _ar ? "تخطي / يدوي" : "Skipped";
                        row.ForeColor = _dark ? Color.FromArgb(255, 185, 100) : Color.FromArgb(175, 85, 0);
                        if (_logger != null) _logger.Warn("Update skipped/failed for " + u.Name + " (exit " + r.ExitCode + ")");
                    }
                    _bar.Value = (int)Math.Round(((i + 1) * 100.0) / selectedRows.Count);
                }

                if (!IsAlive()) return;
                _lblStatus.Text = _ar
                    ? ("انتهى التحديث! نجح: " + ok + " | تعذّر: " + fail)
                    : ("Update complete! Succeeded: " + ok + " | Failed/Skipped: " + fail);
                MessageBox.Show(this,
                    _ar ? ("انتهى تحديث البرامج المحددة.\r\nنجح: " + ok + "\r\nتعذّر أو يحتاج تدخل يدوي: " + fail)
                        : ("Selective updates finished.\r\nSucceeded: " + ok + "\r\nFailed / Skipped: " + fail),
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                SetBusy(false);
            }
            if (IsAlive()) await LoadUpgradesAsync();
        }
    }
}
