using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace iBogy
{
    public class DebloatSelectorDialog : Form
    {
        private readonly bool _dark;
        private readonly bool _ar;
        private readonly Color _cBg, _cCard, _cBorder, _cText, _cMuted, _cSlate;
        private readonly Color _cOrange = Color.FromArgb(255, 102, 0);
        private readonly Color _cRed = Color.FromArgb(190, 52, 52);
        private readonly Color _cGreen = Color.FromArgb(24, 142, 82);
        private readonly Color _cTeal = Color.FromArgb(18, 128, 140);

        private List<SystemTasks.InstalledBloatItem> _allItems = new List<SystemTasks.InstalledBloatItem>();
        private readonly HashSet<string> _checkedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _suppressItemCheck = false;
        private bool _busy = false;
        private bool _loadingItems = false;

        private TextBox _txtSearch;
        private ListView _lv;
        private CheckBox _chkDeepClean;
        private Label _lblStatus, _lblCount;
        private Button _btnSelectRec, _btnClearAll, _btnRemove, _btnCancel;

        public List<SystemTasks.InstalledBloatItem> SelectedItems { get; private set; }
        public bool DeepClean { get { return _chkDeepClean != null && _chkDeepClean.Checked; } }

        public DebloatSelectorDialog(Icon appIcon, bool darkMode, bool arabicMode)
        {
            _dark = darkMode;
            _ar = arabicMode;
            SelectedItems = new List<SystemTasks.InstalledBloatItem>();

            _cBg     = darkMode ? Color.FromArgb(18, 20, 26) : Color.FromArgb(244, 246, 250);
            _cCard   = darkMode ? Color.FromArgb(28, 31, 40) : Color.White;
            _cBorder = darkMode ? Color.FromArgb(52, 58, 72) : Color.FromArgb(214, 220, 232);
            _cText   = darkMode ? Color.FromArgb(238, 241, 248) : Color.FromArgb(26, 30, 40);
            _cMuted  = darkMode ? Color.FromArgb(164, 174, 194) : Color.FromArgb(95, 105, 125);
            _cSlate  = darkMode ? Color.FromArgb(56, 62, 76) : Color.FromArgb(74, 82, 98);

            if (appIcon != null) Icon = appIcon;
            Text = T("Remove Windows Apps — Choose What to Keep or Delete", "حذف البرامج الزائدة — اختر البرامج التي تريد حذفها أو إبقاءها");
            ClientSize = new Size(760, 560);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = _cBg;
            ForeColor = _cText;
            Font = new Font("Segoe UI", 9.0f);
            RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No;
            RightToLeftLayout = _ar;

            BuildUi();
            Shown += async (s, e) => await LoadAppsAsync();
        }

        private string T(string en, string ar)
        {
            return _ar ? ar : en;
        }

        private Button MakeBtn(Control parent, string text, int x, int y, int w, int h, Color bg)
        {
            Button b = new Button
            {
                Text = text,
                UseMnemonic = false,
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = bg,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI Semibold", 8.6f, FontStyle.Bold),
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
            parent.Controls.Add(b);
            return b;
        }

        private void BuildUi()
        {
            // Header banner
            Panel pnlTop = new Panel { Location = new Point(0, 0), Size = new Size(760, 62), BackColor = _cCard };
            pnlTop.Paint += (s, e) =>
            {
                using (Pen p = new Pen(_cOrange, 2)) e.Graphics.DrawLine(p, 0, pnlTop.Height - 1, pnlTop.Width, pnlTop.Height - 1);
            };
            Controls.Add(pnlTop);

            Label lblTitle = new Label
            {
                Text = T("Interactive Windows Apps Remover", "اختيار وحذف تطبيقات الويندوز الزائدة يدوياً"),
                Location = new Point(16, 8),
                Size = new Size(728, 22),
                Font = new Font("Segoe UI Semibold", 11.2f, FontStyle.Bold),
                ForeColor = _cOrange,
                BackColor = Color.Transparent
            };
            pnlTop.Controls.Add(lblTitle);

            Label lblSub = new Label
            {
                Text = T("Check the apps you want to remove (bloatware is pre-selected; Paint, Snipping Tool, Store, Calculator & Photos are marked Safe).",
                         "علّم على البرامج التي تريد حذفها فقط (تم تحديد الزوائد تلقائياً، والرسام وأداة القص والمتجر والآلة الحاسبة والصور محمية)."),
                Location = new Point(16, 33),
                Size = new Size(728, 20),
                Font = new Font("Segoe UI", 8.3f),
                ForeColor = _cMuted,
                BackColor = Color.Transparent
            };
            pnlTop.Controls.Add(lblSub);

            // Search + quick buttons bar
            Label lblSearch = new Label
            {
                Text = T("Filter:", "بحث:"),
                Location = new Point(16, 77),
                Size = new Size(46, 20),
                ForeColor = _cMuted,
                Font = new Font("Segoe UI Semibold", 8.6f)
            };
            Controls.Add(lblSearch);

            _txtSearch = new TextBox
            {
                Location = new Point(66, 74),
                Size = new Size(270, 24),
                BackColor = _cCard,
                ForeColor = _cText,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.0f)
            };
            _txtSearch.TextChanged += (s, e) => PopulateList();
            Controls.Add(_txtSearch);

            _btnSelectRec = MakeBtn(this, T("Select Recommended Bloat", "تحديد الزوائد الموصى بها"), 350, 72, 198, 28, _cTeal);
            _btnSelectRec.Click += (s, e) =>
            {
                _checkedKeys.Clear();
                foreach (SystemTasks.InstalledBloatItem it in _allItems)
                    if (it.RecommendedRemove) _checkedKeys.Add(it.PackageName);
                PopulateList();
            };

            _btnClearAll = MakeBtn(this, T("Uncheck All", "إلغاء التحديد"), 556, 72, 188, 28, _cSlate);
            _btnClearAll.Click += (s, e) =>
            {
                _checkedKeys.Clear();
                PopulateList();
            };

            // ListView
            _lv = new ListView
            {
                Location = new Point(16, 108),
                Size = new Size(728, 336),
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                GridLines = !_dark,
                BackColor = _cCard,
                ForeColor = _cText,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 8.8f)
            };
            _lv.Columns.Add(T("Application Name", "اسم البرنامج"), 255);
            _lv.Columns.Add(T("Status / Category", "التصنيف"), 185);
            _lv.Columns.Add(T("Package ID", "معرّف الحزمة"), 260);
            _lv.ItemCheck += (s, e) =>
            {
                if (_busy && !_loadingItems) e.NewValue = e.CurrentValue;
            };
            _lv.ItemChecked += (s, e) =>
            {
                if (_suppressItemCheck) return;
                SystemTasks.InstalledBloatItem it = e.Item.Tag as SystemTasks.InstalledBloatItem;
                if (it == null) return;
                if (e.Item.Checked) _checkedKeys.Add(it.PackageName);
                else _checkedKeys.Remove(it.PackageName);
                UpdateCountLabel();
            };
            Controls.Add(_lv);

            // Deep Clean card at bottom
            Panel pnlDeep = new Panel { Location = new Point(16, 452), Size = new Size(728, 48), BackColor = _cCard };
            pnlDeep.Paint += (s, e) =>
            {
                using (Pen p = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, pnlDeep.Width - 1, pnlDeep.Height - 1);
            };
            Controls.Add(pnlDeep);

            _chkDeepClean = new CheckBox
            {
                Text = T("Deep Clean — Permanently delete Provisioned system packages, leftover policies & block Windows auto-reinstall",
                         "تنظيف عميق (Deep Clean) — حذف حزمة النظام الأصلية وسياسات التطبيق ومنع الويندوز من إرجاعه نهائياً"),
                Location = new Point(12, 12),
                Size = new Size(704, 24),
                Checked = true,
                ForeColor = _cOrange,
                Font = new Font("Segoe UI Semibold", 8.7f, FontStyle.Bold),
                BackColor = Color.Transparent
            };
            pnlDeep.Controls.Add(_chkDeepClean);

            // Bottom action bar
            _lblStatus = new Label
            {
                Text = T("Scanning installed Windows apps ...", "جاري فحص التطبيقات المثبّتة على الجهاز ..."),
                Location = new Point(16, 516),
                Size = new Size(250, 22),
                ForeColor = _cMuted,
                Font = new Font("Segoe UI", 8.4f)
            };
            Controls.Add(_lblStatus);

            _lblCount = new Label
            {
                Text = "",
                Location = new Point(272, 516),
                Size = new Size(165, 22),
                ForeColor = _cOrange,
                Font = new Font("Segoe UI Semibold", 8.6f, FontStyle.Bold)
            };
            Controls.Add(_lblCount);

            _btnRemove = MakeBtn(this, T("Remove Selected Apps", "حذف البرامج المحددة"), 446, 510, 192, 34, _cRed);
            _btnRemove.Enabled = false;
            _btnRemove.Click += BtnRemove_Click;

            _btnCancel = MakeBtn(this, T("Cancel", "إلغاء"), 646, 510, 98, 34, _cSlate);
            _btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
        }

        private async Task LoadAppsAsync()
        {
            _busy = true;
            _txtSearch.ReadOnly = true;
            _txtSearch.BackColor = _cCard;
            _txtSearch.ForeColor = _cText;
            _btnSelectRec.Enabled = false;
            _btnClearAll.Enabled = false;
            try
            {
                _allItems = await SystemTasks.GetInstalledRemovableAppsAsync();
                _checkedKeys.Clear();
                foreach (SystemTasks.InstalledBloatItem it in _allItems)
                {
                    if (it.RecommendedRemove) _checkedKeys.Add(it.PackageName);
                }
                PopulateList();
                _lblStatus.Text = T(string.Format("Found {0} removable Windows apps.", _allItems.Count),
                                    string.Format("تم العثور على {0} تطبيقاً قابلاً للإدارة.", _allItems.Count));
            }
            catch (Exception ex)
            {
                _lblStatus.Text = T("Error scanning apps: ", "خطأ أثناء الفحص: ") + ex.Message;
            }
            finally
            {
                _busy = false;
                _txtSearch.ReadOnly = false;
                _btnSelectRec.Enabled = true;
                _btnClearAll.Enabled = true;
            }
        }

        private void PopulateList()
        {
            string q = (_txtSearch.Text ?? "").Trim();
            _suppressItemCheck = true;
            _loadingItems = true;
            _lv.BeginUpdate();
            try
            {
                _lv.Items.Clear();
                foreach (SystemTasks.InstalledBloatItem it in _allItems)
                {
                    if (!string.IsNullOrEmpty(q))
                    {
                        bool hit = it.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                                || it.PackageName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!hit) continue;
                    }

                    string tag = it.RecommendedRemove
                        ? T("Bloatware (Recommended)", "برنامج زائد (موصى بحذفه)")
                        : (it.IsProtected
                            ? T("Protected Essential App", "تطبيق أساسي محمي")
                            : T("Optional App", "تطبيق اختياري"));

                    ListViewItem lvi = new ListViewItem(it.DisplayName);
                    lvi.SubItems.Add(tag);
                    lvi.SubItems.Add(it.PackageName);
                    lvi.Tag = it;
                    lvi.Checked = _checkedKeys.Contains(it.PackageName);

                    if (it.RecommendedRemove) lvi.ForeColor = _dark ? Color.FromArgb(255, 160, 100) : Color.FromArgb(180, 60, 0);
                    else if (it.IsProtected) lvi.ForeColor = _dark ? Color.FromArgb(110, 220, 155) : _cGreen;
                    else lvi.ForeColor = _cText;

                    _lv.Items.Add(lvi);
                }
            }
            finally
            {
                _loadingItems = false;
                _lv.EndUpdate();
                _suppressItemCheck = false;
            }
            UpdateCountLabel();
        }

        private void UpdateCountLabel()
        {
            int cnt = _checkedKeys.Count;
            _lblCount.Text = T(string.Format("Selected: {0} app(s)", cnt), string.Format("المحدد: {0} برنامج", cnt));
            _btnRemove.Enabled = (cnt > 0);
        }

        private void BtnRemove_Click(object sender, EventArgs e)
        {
            SelectedItems.Clear();
            int protectedPicked = 0;
            foreach (SystemTasks.InstalledBloatItem it in _allItems)
            {
                if (_checkedKeys.Contains(it.PackageName))
                {
                    SelectedItems.Add(it);
                    if (it.IsProtected) protectedPicked++;
                }
            }
            if (SelectedItems.Count == 0) return;

            if (protectedPicked > 0)
            {
                DialogResult warn = MessageBox.Show(
                    T(string.Format("You selected {0} Protected Essential app(s) (such as Paint, Store, Calculator, Photos, or Snipping Tool).\r\n\r\nAre you sure you want to remove them?", protectedPicked),
                      string.Format("لقد حدّدت {0} تطبيقاً من التطبيقات الأساسية المحمية (مثل الرسام أو المتجر أو الآلة الحاسبة أو الصور أو أداة القص).\r\n\r\nهل أنت متأكد أنك تريد حذفها؟", protectedPicked)),
                    T("Confirm Protected App Removal", "تأكيد حذف تطبيق أساسي"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2,
                    _ar ? (MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) : (MessageBoxOptions)0);
                if (warn != DialogResult.Yes) return;
            }

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
