using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace iBogy
{
    public class MobileDriversHealthDialog : Form
    {
        private readonly string _localDriversDir;
        private readonly AppConfig _cfg;
        private readonly AppLogger _logger;
        private readonly bool _dark;
        private readonly bool _ar;

        private readonly Color _cBg, _cHeader, _cCard, _cRowAlt, _cBorder, _cText, _cMuted, _cSlate;
        private readonly Color _cOrange = Color.FromArgb(255, 102, 0);
        private readonly Color _cGreen  = Color.FromArgb(24, 142, 82);
        private readonly Color _cAmber  = Color.FromArgb(204, 120, 8);
        private readonly Color _cRed    = Color.FromArgb(196, 42, 42);
        private readonly Color _cTeal   = Color.FromArgb(18, 128, 144);
        private readonly Color _cPurple = Color.FromArgb(106, 72, 186);

        private Panel _summaryPanel, _toolsPanel, _progressPanel;
        private Color _summaryAccent;
        private Label _lblSummary;
        private Label _lblDlTitle, _lblDlPct, _lblInstTitle, _lblInstPct;
        private ProgressBar _pbDownload, _pbInstall;
        private Panel _listPanel;
        private Button _btnSelAll, _btnSelClear, _btnSelSigned, _btnSelUnsigned, _btnFixMtp;
        private Button _btnFixAll, _btnForceSelected, _btnRefresh, _btnClose;
        private List<SystemTasks.MobileDriverHealthItem> _items = new List<SystemTasks.MobileDriverHealthItem>();
        private readonly Dictionary<string, CheckBox> _rowChecks = new Dictionary<string, CheckBox>(StringComparer.OrdinalIgnoreCase);
        private bool _busy = false;
        private bool _previewMode = false;
        private bool _sigDisabledNow = false;

        // Cached reusable row fonts (prevents HWND & GDI Font leaks on Refresh)
        private readonly Font _fSecHdr   = new Font("Segoe UI Semibold", 8.9f, FontStyle.Bold);
        private readonly Font _fRowBadge = new Font("Segoe UI Semibold", 7.8f);
        private readonly Font _fRowName  = new Font("Segoe UI Semibold", 8.8f);
        private readonly Font _fRowDet   = new Font("Segoe UI", 7.8f);
        private readonly Font _fRowBtn   = new Font("Segoe UI Semibold", 8.0f);

        private Action<int, string> _dlHandler;
        private Action<int> _progHandler;
        private Action<string> _statusHandler;

        public MobileDriversHealthDialog(string localDriversDir, AppConfig cfg, AppLogger logger, Icon appIcon, bool darkMode, bool arabicMode)
        {
            _localDriversDir = localDriversDir;
            _cfg = cfg;
            _logger = logger;
            _dark = darkMode;
            _ar = arabicMode;
            _summaryAccent = _cOrange;

            _cBg     = darkMode ? Color.FromArgb(20, 21, 26) : Color.FromArgb(246, 247, 250);
            _cHeader = darkMode ? Color.FromArgb(24, 25, 31) : Color.White;
            _cCard   = darkMode ? Color.FromArgb(30, 32, 39) : Color.White;
            _cRowAlt = darkMode ? Color.FromArgb(25, 27, 33) : Color.FromArgb(248, 249, 252);
            _cBorder = darkMode ? Color.FromArgb(50, 54, 66) : Color.FromArgb(222, 226, 235);
            _cText   = darkMode ? Color.FromArgb(242, 244, 248) : Color.FromArgb(24, 27, 34);
            _cMuted  = darkMode ? Color.FromArgb(164, 172, 188) : Color.FromArgb(90, 98, 114);
            _cSlate  = darkMode ? Color.FromArgb(56, 60, 74) : Color.FromArgb(72, 78, 92);

            const int formW = 900;
            const int formH = 716;

            DoubleBuffered = true;
            Text = _ar ? "فحص حالة تعريفات صيانة الموبايل والإصلاح التلقائي" : "Mobile Software Drivers Health Check & Auto-Fix";
            ClientSize = new Size(formW, formH);
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = _cBg;
            ForeColor = _cText;
            Font = new Font("Segoe UI", 8.8f);
            if (appIcon != null) Icon = appIcon;

            // ---- Header ----
            Panel hdr = new Panel { Location = new Point(0, 0), Size = new Size(formW, 60), BackColor = _cHeader };
            hdr.Paint += (s, e) => { using (SolidBrush br = new SolidBrush(_cOrange)) e.Graphics.FillRectangle(br, 0, hdr.Height - 3, hdr.Width, 3); };
            Controls.Add(hdr);

            hdr.Controls.Add(new Label
            {
                Text = _ar ? "مجموعة تعريفات صيانة الموبايل الكاملة — التعريفات الموقّعة (Signed) وغير الموقّعة (Unsigned)"
                           : "All Mobile Tech Drivers Catalog — Signed vs. Unsigned Sections & Silent Force Install",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 7),
                Size = new Size(formW - 32, 25),
                Font = new Font("Segoe UI Semibold", 11.1f),
                ForeColor = _cOrange
            });
            hdr.Controls.Add(new Label
            {
                Text = _ar ? "حدّد التعريفات لإعادة التثبيت الإجباري الصامت، أو اختر الموقّعة فقط للعمل بدون تعطيل توقيع التعريفات، أو اضغط Fix MTP لإصلاح قراءة الموبايل"
                           : "Check items for silent Force Install, select Signed Only to install without disabling Driver Signature, or click Fix MTP to repair file transfer",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 33),
                Size = new Size(formW - 32, 20),
                Font = new Font("Segoe UI", 8.0f),
                ForeColor = _cMuted
            });

            // ---- Summary Banner (y=68, h=38) ----
            _summaryPanel = new Panel { Location = new Point(16, 68), Size = new Size(formW - 32, 38), BackColor = _cCard };
            _summaryPanel.Paint += (s, e) =>
            {
                using (Pen p = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, _summaryPanel.Width - 1, _summaryPanel.Height - 1);
                using (SolidBrush br = new SolidBrush(_summaryAccent))
                    e.Graphics.FillRectangle(br, _ar ? (_summaryPanel.Width - 4) : 0, 0, 4, _summaryPanel.Height);
            };
            Controls.Add(_summaryPanel);

            _lblSummary = new Label
            {
                Text = _ar ? "جاري فحص تعريفات وخدمات الموبايل المثبّتة على الجهاز..." : "Scanning installed mobile drivers and Apple/USB services...",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(14, 5),
                Size = new Size(formW - 60, 28),
                Font = new Font("Segoe UI Semibold", 9.0f),
                ForeColor = _cText
            };
            _summaryPanel.Controls.Add(_lblSummary);

            // ---- Selection & Quick Tools Bar (y=112, h=36) ----
            _toolsPanel = new Panel { Location = new Point(16, 112), Size = new Size(formW - 32, 36), BackColor = _cCard };
            _toolsPanel.Paint += (s, e) =>
            {
                using (Pen p = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, _toolsPanel.Width - 1, _toolsPanel.Height - 1);
            };
            Controls.Add(_toolsPanel);

            int tw = _toolsPanel.Width;
            if (_ar)
            {
                _btnSelAll      = MakeBtn("تحديد الكل",         tw - 134, 4, 126, 28, _cSlate,  8.1f);
                _btnSelClear    = MakeBtn("إلغاء التحديد",      tw - 266, 4, 124, 28, _cSlate,  8.1f);
                _btnSelSigned   = MakeBtn("تحديد الموقّعة فقط", tw - 422, 4, 148, 28, _cGreen,  8.1f);
                _btnSelUnsigned = MakeBtn("غير الموقّعة فقط",   tw - 576, 4, 146, 28, _cAmber,  8.1f);
                _btnFixMtp      = MakeBtn("Fix MTP (إصلاح الميديا)", 8,    4, 196, 28, _cPurple, 8.3f);
            }
            else
            {
                _btnSelAll      = MakeBtn("Select All",     8,        4, 114, 28, _cSlate,  8.1f);
                _btnSelClear    = MakeBtn("Clear",          128,      4, 92,  28, _cSlate,  8.1f);
                _btnSelSigned   = MakeBtn("Signed Only",    226,      4, 134, 28, _cGreen,  8.1f);
                _btnSelUnsigned = MakeBtn("Unsigned Only",  366,      4, 142, 28, _cAmber,  8.1f);
                _btnFixMtp      = MakeBtn("Fix MTP",        tw - 172, 4, 164, 28, _cPurple, 8.4f);
            }
            _toolsPanel.Controls.Add(_btnSelAll);
            _toolsPanel.Controls.Add(_btnSelClear);
            _toolsPanel.Controls.Add(_btnSelSigned);
            _toolsPanel.Controls.Add(_btnSelUnsigned);
            _toolsPanel.Controls.Add(_btnFixMtp);

            _btnSelAll.Click      += (s, e) => ApplySelectionFilter(it => true);
            _btnSelClear.Click    += (s, e) => ApplySelectionFilter(it => false);
            _btnSelSigned.Click   += (s, e) => ApplySelectionFilter(it => it.IsSigned);
            _btnSelUnsigned.Click += (s, e) => ApplySelectionFilter(it => !it.IsSigned);
            _btnFixMtp.Click      += async (s, e) => await FixMtpAsync();

            // ---- Scrollable List Container (y=154, h=394) ----
            _listPanel = new Panel
            {
                Location = new Point(16, 154),
                Size = new Size(formW - 32, 394),
                BackColor = _cCard,
                BorderStyle = BorderStyle.FixedSingle,
                AutoScroll = true
            };
            Controls.Add(_listPanel);

            // ---- Dual Live Progress Panel (y=556, h=92) ----
            _progressPanel = new Panel { Location = new Point(16, 556), Size = new Size(formW - 32, 92), BackColor = _cCard };
            _progressPanel.Paint += (s, e) =>
            {
                using (Pen p = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, _progressPanel.Width - 1, _progressPanel.Height - 1);
                using (SolidBrush br = new SolidBrush(_cOrange))
                    e.Graphics.FillRectangle(br, _ar ? (_progressPanel.Width - 4) : 0, 0, 4, _progressPanel.Height);
            };
            Controls.Add(_progressPanel);

            int pw = _progressPanel.Width;
            int barX = 14;
            int barW = pw - 28;

            _lblDlTitle = new Label
            {
                Text = _ar ? "التحميل: جاهز" : "Download: Ready",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(_ar ? 74 : 14, 6),
                Size = new Size(barW - 66, 18),
                Font = new Font("Segoe UI Semibold", 8.1f),
                ForeColor = _cTeal
            };
            _lblDlPct = new Label
            {
                Text = "0%",
                UseMnemonic = false,
                RightToLeft = RightToLeft.No,
                TextAlign = _ar ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight,
                Location = new Point(_ar ? 14 : (pw - 70), 6),
                Size = new Size(56, 18),
                Font = new Font("Segoe UI Semibold", 8.2f),
                ForeColor = _cTeal
            };
            _pbDownload = new ProgressBar
            {
                Location = new Point(barX, 26),
                Size = new Size(barW, 13),
                Minimum = 0,
                Maximum = 100,
                Style = ProgressBarStyle.Continuous
            };
            _progressPanel.Controls.Add(_lblDlTitle);
            _progressPanel.Controls.Add(_lblDlPct);
            _progressPanel.Controls.Add(_pbDownload);

            _lblInstTitle = new Label
            {
                Text = _ar ? "التثبيت والإصلاح: جاهز" : "Install & Repair: Ready",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(_ar ? 74 : 14, 48),
                Size = new Size(barW - 66, 18),
                Font = new Font("Segoe UI Semibold", 8.2f),
                ForeColor = _cOrange
            };
            _lblInstPct = new Label
            {
                Text = "0%",
                UseMnemonic = false,
                RightToLeft = RightToLeft.No,
                TextAlign = _ar ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight,
                Location = new Point(_ar ? 14 : (pw - 70), 48),
                Size = new Size(56, 18),
                Font = new Font("Segoe UI Bold", 8.5f, FontStyle.Bold),
                ForeColor = _cOrange
            };
            _pbInstall = new ProgressBar
            {
                Location = new Point(barX, 68),
                Size = new Size(barW, 14),
                Minimum = 0,
                Maximum = 100,
                Style = ProgressBarStyle.Continuous
            };
            _progressPanel.Controls.Add(_lblInstTitle);
            _progressPanel.Controls.Add(_lblInstPct);
            _progressPanel.Controls.Add(_pbInstall);

            // ---- Bottom Action Bar (y=658, h=42) ----
            if (_ar)
            {
                _btnClose         = MakeBtn("إغلاق",                       16,  658, 106, 42, _cSlate,  9.0f);
                _btnRefresh       = MakeBtn("إعادة الفحص",                 130, 658, 134, 42, _cTeal,   8.9f);
                _btnForceSelected = MakeBtn("تثبيت إجباري للمحدد (0)",     272, 658, 294, 42, _cOrange, 9.0f);
                _btnFixAll        = MakeBtn("إصلاح كل الناقص تلقائياً",    574, 658, 310, 42, _cGreen,  9.0f);
            }
            else
            {
                _btnFixAll        = MakeBtn("Auto-Fix Missing / Broken",   16,          658, 310, 42, _cGreen,  9.0f);
                _btnForceSelected = MakeBtn("Force Install Selected (0)",  334,         658, 294, 42, _cOrange, 9.0f);
                _btnRefresh       = MakeBtn("Refresh Check",               636,         658, 134, 42, _cTeal,   8.9f);
                _btnClose         = MakeBtn("Close",                       formW - 122, 658, 106, 42, _cSlate,  9.0f);
            }
            Controls.Add(_btnFixAll);
            Controls.Add(_btnForceSelected);
            Controls.Add(_btnRefresh);
            Controls.Add(_btnClose);

            _btnForceSelected.Enabled = false;
            _btnClose.Click += (s, e) => { if (!_busy) Close(); };
            _btnRefresh.Click += async (s, e) => { if (!_busy) await RefreshScanAsync(); };
            _btnFixAll.Click += async (s, e) => await FixAllMissingAsync();
            _btnForceSelected.Click += async (s, e) => await ForceInstallSelectedAsync();
            CancelButton = _btnClose;

            WireLoggerProgress();
            Load += async (s, e) => { if (!_previewMode) await RefreshScanAsync(); };
            FormClosing += (s, e) => { if (_busy) e.Cancel = true; };
            FormClosed += (s, e) => UnwireLoggerProgress();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                UnwireLoggerProgress();
                DisposeChildControls(_listPanel);
                try { _fSecHdr.Dispose(); } catch { }
                try { _fRowBadge.Dispose(); } catch { }
                try { _fRowName.Dispose(); } catch { }
                try { _fRowDet.Dispose(); } catch { }
                try { _fRowBtn.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        private static void DisposeChildControls(Control container)
        {
            if (container == null || container.IsDisposed) return;
            while (container.Controls.Count > 0)
            {
                Control c = container.Controls[0];
                container.Controls.RemoveAt(0);
                try { c.Dispose(); } catch { }
            }
        }

        private void WireLoggerProgress()
        {
            if (_logger == null) return;
            _dlHandler = (pct, txt) =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed) return;
                        if (pct < 0)
                        {
                            _pbDownload.Style = ProgressBarStyle.Marquee;
                            _pbDownload.MarqueeAnimationSpeed = 28;
                            _lblDlPct.Text = "...";
                        }
                        else
                        {
                            _pbDownload.Style = ProgressBarStyle.Continuous;
                            _pbDownload.Value = Math.Max(0, Math.Min(100, pct));
                            _lblDlPct.Text = _pbDownload.Value + "%";
                        }
                        if (!string.IsNullOrEmpty(txt))
                        {
                            if (_ar)
                            {
                                _lblDlTitle.RightToLeft = RightToLeft.Yes;
                                _lblDlTitle.TextAlign = ContentAlignment.MiddleLeft;
                                if (txt.IndexOf("interrupted", StringComparison.OrdinalIgnoreCase) >= 0)
                                    _lblDlTitle.Text = "التحميل: تعذّر إكمال التحميل — تحقق من الإنترنت";
                                else if (pct < 0)
                                    _lblDlTitle.Text = "التحميل وفك الضغط: جاري التجهيز...";
                                else if (pct >= 100)
                                    _lblDlTitle.Text = "التحميل: اكتمل التحميل وفك الضغط بنجاح";
                                else
                                    _lblDlTitle.Text = string.Format("التحميل: جاري تنزيل حزمة التعريفات ({0}%)", _pbDownload.Value);
                            }
                            else
                            {
                                _lblDlTitle.RightToLeft = RightToLeft.No;
                                _lblDlTitle.TextAlign = ContentAlignment.MiddleLeft;
                                _lblDlTitle.Text = txt;
                            }
                        }
                    }));
                }
                catch { }
            };

            _progHandler = (pct) =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed) return;
                        int v = Math.Max(0, Math.Min(100, pct));
                        _pbInstall.Style = ProgressBarStyle.Continuous;
                        _pbInstall.Value = v;
                        _lblInstPct.Text = v + "%";
                        if (_ar && _busy)
                        {
                            _lblInstTitle.RightToLeft = RightToLeft.Yes;
                            _lblInstTitle.TextAlign = ContentAlignment.MiddleLeft;
                            _lblInstTitle.Text = v >= 100
                                ? "التثبيت والإصلاح: اكتملت العملية بنجاح"
                                : string.Format("التثبيت والإصلاح: جاري التنفيذ ({0}%)", v);
                        }
                    }));
                }
                catch { }
            };

            _statusHandler = (txt) =>
            {
                if (IsDisposed || !IsHandleCreated || !_busy) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed || string.IsNullOrEmpty(txt)) return;
                        if (txt.StartsWith("Downloading ", StringComparison.OrdinalIgnoreCase))
                        {
                            _lblDlTitle.RightToLeft = RightToLeft.No;
                            _lblDlTitle.TextAlign = ContentAlignment.MiddleLeft;
                            _lblDlTitle.Text = txt;
                        }
                        else
                        {
                            _lblInstTitle.RightToLeft = RightToLeft.No;
                            _lblInstTitle.TextAlign = ContentAlignment.MiddleLeft;
                            _lblInstTitle.Text = txt;
                        }
                    }));
                }
                catch { }
            };

            _logger.OnDownloadProgressChanged += _dlHandler;
            _logger.OnProgressChanged += _progHandler;
            _logger.OnStatusChanged += _statusHandler;
        }

        private void UnwireLoggerProgress()
        {
            if (_logger == null) return;
            if (_dlHandler != null) _logger.OnDownloadProgressChanged -= _dlHandler;
            if (_progHandler != null) _logger.OnProgressChanged -= _progHandler;
            if (_statusHandler != null) _logger.OnStatusChanged -= _statusHandler;
        }

        public void LoadSampleItemsForPreview(List<SystemTasks.MobileDriverHealthItem> sample)
        {
            _previewMode = true;
            _items = sample ?? new List<SystemTasks.MobileDriverHealthItem>();
            RenderList();
        }

        public void SetPreviewProgress(int dlPct, string dlTxt, int instPct, string instTxt)
        {
            _pbDownload.Style = ProgressBarStyle.Continuous;
            _pbDownload.Value = Math.Max(0, Math.Min(100, dlPct));
            _lblDlPct.Text = _pbDownload.Value + "%";
            _lblDlTitle.Text = dlTxt;

            _pbInstall.Style = ProgressBarStyle.Continuous;
            _pbInstall.Value = Math.Max(0, Math.Min(100, instPct));
            _lblInstPct.Text = _pbInstall.Value + "%";
            _lblInstTitle.Text = instTxt;
        }

        private Button MakeBtn(string txt, int x, int y, int w, int h, Color back, float pt)
        {
            return MakeBtnWithFont(txt, x, y, w, h, back, new Font("Segoe UI Semibold", pt));
        }

        private Button MakeBtnWithFont(string txt, int x, int y, int w, int h, Color back, Font font)
        {
            Button b = new Button
            {
                Text = txt,
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = back,
                ForeColor = Color.White,
                Font = font,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.Paint += (s, e) =>
            {
                if (b.Enabled) return;
                Color disBg  = _dark ? Color.FromArgb(40, 43, 53) : Color.FromArgb(208, 212, 220);
                Color disTxt = _dark ? Color.FromArgb(148, 156, 174) : Color.FromArgb(105, 112, 126);
                Color disBdr = _dark ? Color.FromArgb(62, 66, 80) : Color.FromArgb(186, 191, 202);
                using (SolidBrush br = new SolidBrush(disBg))
                    e.Graphics.FillRectangle(br, b.ClientRectangle);
                using (Pen pen = new Pen(disBdr, 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, b.Width - 1, b.Height - 1);
                using (SolidBrush tb = new SolidBrush(disTxt))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    if (_ar) sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
                    e.Graphics.DrawString(b.Text, b.Font, tb, b.ClientRectangle, sf);
                }
            };
            return b;
        }

        private bool IsAlive()
        {
            return !IsDisposed && !Disposing;
        }

        private void ResetProgressBars(string dlText, string instText)
        {
            if (!IsAlive()) return;
            _pbDownload.Style = ProgressBarStyle.Continuous;
            _pbDownload.Value = 0;
            _lblDlPct.Text = "0%";
            _lblDlTitle.RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No;
            _lblDlTitle.TextAlign = ContentAlignment.MiddleLeft;
            _lblDlTitle.Text = dlText;

            _pbInstall.Style = ProgressBarStyle.Continuous;
            _pbInstall.Value = 0;
            _lblInstPct.Text = "0%";
            _lblInstTitle.RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No;
            _lblInstTitle.TextAlign = ContentAlignment.MiddleLeft;
            _lblInstTitle.Text = instText;
        }

        private void SetBusy(bool busy, string instStatus)
        {
            _busy = busy;
            if (!IsAlive()) return;
            _btnSelAll.Enabled = !busy;
            _btnSelClear.Enabled = !busy;
            _btnSelSigned.Enabled = !busy;
            _btnSelUnsigned.Enabled = !busy;
            _btnFixMtp.Enabled = !busy;
            _btnFixAll.Enabled = !busy;
            _btnRefresh.Enabled = !busy;
            _btnClose.Enabled = !busy;
            _listPanel.Enabled = !busy;
            if (busy)
                _btnForceSelected.Enabled = false;
            else
                UpdateSelectionCountUi();

            if (!string.IsNullOrEmpty(instStatus))
            {
                _lblInstTitle.RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No;
                _lblInstTitle.TextAlign = ContentAlignment.MiddleLeft;
                _lblInstTitle.Text = instStatus;
            }
            if (!busy)
            {
                _pbDownload.Style = ProgressBarStyle.Continuous;
                _pbInstall.Style = ProgressBarStyle.Continuous;
            }
            Cursor = busy ? Cursors.AppStarting : Cursors.Default;
        }

        private List<string> GetSelectedKeys()
        {
            List<string> keys = new List<string>();
            foreach (SystemTasks.MobileDriverHealthItem it in _items)
            {
                CheckBox cb;
                if (_rowChecks.TryGetValue(it.Key, out cb) && cb != null && cb.Checked)
                    keys.Add(it.Key);
            }
            return keys;
        }

        private void UpdateSelectionCountUi()
        {
            int count = GetSelectedKeys().Count;
            _btnForceSelected.Text = _ar
                ? string.Format("تثبيت إجباري للمحدد ({0})", count)
                : string.Format("Force Install Selected ({0})", count);
            _btnForceSelected.Enabled = !_busy && (count > 0);
            _btnForceSelected.Invalidate();
        }

        private void ApplySelectionFilter(Func<SystemTasks.MobileDriverHealthItem, bool> predicate)
        {
            if (_busy || predicate == null) return;
            foreach (SystemTasks.MobileDriverHealthItem it in _items)
            {
                CheckBox cb;
                if (_rowChecks.TryGetValue(it.Key, out cb) && cb != null)
                    cb.Checked = predicate(it);
            }
            UpdateSelectionCountUi();
        }

        private async Task RefreshScanAsync()
        {
            ResetProgressBars(
                _ar ? "التحميل: جاهز" : "Download: Ready",
                _ar ? "جاري فحص تعريفات وخدمات الموبايل..." : "Scanning installed mobile drivers & Apple/USB services...");
            SetBusy(true, _ar ? "جاري فحص التعريفات..." : "Scanning drivers...");
            _pbInstall.Style = ProgressBarStyle.Marquee;
            _pbInstall.MarqueeAnimationSpeed = 24;
            _lblInstPct.Text = "...";
            try
            {
                // Run completely off UI thread so window NEVER says Not Responding!
                Tuple<List<SystemTasks.MobileDriverHealthItem>, bool> scan = await Task.Run(async () =>
                {
                    List<SystemTasks.MobileDriverHealthItem> list = await SystemTasks.CheckAllMobileDriversHealthAsync();
                    SystemTasks.DriverSigStatus sigSt = await SystemTasks.CheckDriverSignatureStatusAsync();
                    return Tuple.Create(list, sigSt != null && sigSt.IsDisabledActive);
                });
                if (!IsAlive()) return;
                _items = scan.Item1;
                _sigDisabledNow = scan.Item2;
                RenderList();
                if (_logger != null)
                {
                    int okC = 0, wC = 0, mC = 0;
                    foreach (SystemTasks.MobileDriverHealthItem it in _items)
                    {
                        if (it.State == "OK") okC++; else if (it.State == "WARN") wC++; else mC++;
                    }
                    _logger.Info(string.Format("Mobile Drivers Health Check: {0} OK | {1} Need Repair | {2} Missing", okC, wC, mC));
                }
            }
            catch (Exception ex)
            {
                if (_logger != null) _logger.Warn("Mobile Drivers Health Check error: " + ex.Message);
            }
            finally
            {
                SetBusy(false, "");
                ResetProgressBars(
                    _ar ? "التحميل: جاهز" : "Download: Ready",
                    _ar ? "التثبيت والإصلاح: جاهز — حدّد التعريفات أو اضغط تثبيت إجباري أو إصلاح الناقص" : "Install & Repair: Ready — check items for Force Install or Auto-Fix Missing");
            }
        }

        private void RenderList()
        {
            // Preserve user's checked keys across refresh
            HashSet<string> prevChecked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, CheckBox> kv in _rowChecks)
            {
                if (kv.Value != null && kv.Value.Checked) prevChecked.Add(kv.Key);
            }

            _listPanel.SuspendLayout();
            DisposeChildControls(_listPanel);
            _rowChecks.Clear();

            int okCnt = 0, warnCnt = 0, missCnt = 0;
            HashSet<string> okFamilies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> allFamilies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<SystemTasks.MobileDriverHealthItem> signedItems = new List<SystemTasks.MobileDriverHealthItem>();
            List<SystemTasks.MobileDriverHealthItem> unsignedItems = new List<SystemTasks.MobileDriverHealthItem>();

            foreach (SystemTasks.MobileDriverHealthItem it in _items)
            {
                if (it.IsSigned) signedItems.Add(it);
                else unsignedItems.Add(it);

                string fam = string.IsNullOrEmpty(it.Family) ? it.Key : it.Family;
                allFamilies.Add(fam);

                if (it.State == "OK")
                {
                    okCnt++;
                    okFamilies.Add(fam);
                }
                else if (it.State == "WARN") { warnCnt++; }
                else { missCnt++; }
            }

            // A family only counts as missing when ZERO items in that family are OK
            HashSet<string> missingFamilies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string fam in allFamilies)
            {
                if (!okFamilies.Contains(fam))
                    missingFamilies.Add(fam);
            }

            int needFixCnt = missingFamilies.Count;
            _summaryAccent = (needFixCnt == 0) ? _cGreen : (missCnt > 0 ? _cRed : _cAmber);
            _summaryPanel.Invalidate();

            if (_ar)
            {
                _lblSummary.Text = needFixCnt == 0
                    ? (missCnt == 0 && warnCnt == 0
                        ? string.Format("جميع التعريفات مثبّتة ({0} موقّعة + {1} غير موقّعة) — حدّد أي تعريف واضغط تثبيت إجباري!", signedItems.Count, unsignedItems.Count)
                        : string.Format("كل الفئات الأساسية مثبّتة  |  مثبّت: {0}  |  إصدارات غير مثبّتة: {1} (اختر أي إصدار للتثبيت الإجباري)", okCnt, missCnt + warnCnt))
                    : string.Format("إجمالي: {0} ({1} موقّع / {2} غير موقّع)  |  مثبّت: {3}  |  غير مثبّت: {4} ({5} فئة ناقصة)", _items.Count, signedItems.Count, unsignedItems.Count, okCnt, missCnt + warnCnt, needFixCnt);
                _btnFixAll.Text = needFixCnt > 0
                    ? string.Format("إصلاح كل الفئات الناقصة ({0})", needFixCnt)
                    : "كل الفئات الأساسية مثبّتة!";
            }
            else
            {
                _lblSummary.Text = needFixCnt == 0
                    ? (missCnt == 0 && warnCnt == 0
                        ? string.Format("All healthy ({0} Signed + {1} Unsigned) — check any drivers & click Force Install Selected anytime!", signedItems.Count, unsignedItems.Count)
                        : string.Format("All core families installed  |  OK: {0}  |  Not installed: {1} optional version(s) (check to Force Install)", okCnt, missCnt + warnCnt))
                    : string.Format("Total: {0} ({1} Signed / {2} Unsigned)  |  OK: {3}  |  Missing: {4} ({5} missing family(s))", _items.Count, signedItems.Count, unsignedItems.Count, okCnt, missCnt + warnCnt, needFixCnt);
                _btnFixAll.Text = needFixCnt > 0
                    ? string.Format("Auto-Fix Missing Families ({0})", needFixCnt)
                    : "All Core Driver Families Healthy!";
            }
            _btnFixAll.Enabled = !_busy && (needFixCnt > 0);
            _btnFixAll.BackColor = (needFixCnt > 0) ? _cGreen : _cSlate;

            int rowW = _listPanel.Width - 30;
            if (rowW < 800) rowW = 830;
            int y = 4;

            if (signedItems.Count > 0)
            {
                y = AddSectionHeader(
                    _ar
                        ? string.Format("القسم الأول: التعريفات الموقّعة رسمياً (Signed) — تثبّت بدون تعطيل Driver Signature ({0})", signedItems.Count)
                        : string.Format("Section 1: Officially Signed Drivers — Install directly without disabling Driver Signature ({0})", signedItems.Count),
                    _cGreen, rowW, y);
                for (int i = 0; i < signedItems.Count; i++)
                    y = AddDriverRow(signedItems[i], i, rowW, y, prevChecked.Contains(signedItems[i].Key));
            }

            if (unsignedItems.Count > 0)
            {
                y += 6;
                string unsignedHdr = _ar
                    ? (_sigDisabledNow
                        ? string.Format("القسم الثاني: غير الموقّعة (Unsigned) ({0}) — جاهز (التوقيع معطّل الآن)", unsignedItems.Count)
                        : string.Format("القسم الثاني: غير الموقّعة (Unsigned) ({0}) — تحذير: الحماية مفعّلة — استخدم F7 أولاً", unsignedItems.Count))
                    : (_sigDisabledNow
                        ? string.Format("Section 2: Unsigned / Legacy Drivers ({0}) — Ready (Signature Enforcement OFF)", unsignedItems.Count)
                        : string.Format("Section 2: Unsigned / Legacy Drivers ({0}) — Warning: Signature Enforcement ON — use F7 first", unsignedItems.Count));
                y = AddSectionHeader(unsignedHdr, _sigDisabledNow ? _cGreen : _cAmber, rowW, y);
                for (int i = 0; i < unsignedItems.Count; i++)
                    y = AddDriverRow(unsignedItems[i], i, rowW, y, prevChecked.Contains(unsignedItems[i].Key));
            }

            _listPanel.ResumeLayout();
            UpdateSelectionCountUi();
        }

        private int AddSectionHeader(string title, Color accent, int rowW, int y)
        {
            Panel sec = new Panel
            {
                Location = new Point(4, y),
                Size = new Size(rowW, 30),
                BackColor = _dark ? Color.FromArgb(34, 38, 48) : Color.FromArgb(236, 240, 248)
            };
            sec.Paint += (s, e) =>
            {
                using (SolidBrush br = new SolidBrush(accent))
                    e.Graphics.FillRectangle(br, _ar ? (sec.Width - 5) : 0, 0, 5, sec.Height);
                using (Pen p = new Pen(_cBorder, 1))
                    e.Graphics.DrawLine(p, 0, sec.Height - 1, sec.Width, sec.Height - 1);
            };
            sec.Controls.Add(new Label
            {
                Text = title,
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(_ar ? 10 : 12, 3),
                Size = new Size(rowW - 22, 24),
                Font = _fSecHdr,
                ForeColor = accent
            });
            _listPanel.Controls.Add(sec);
            return y + 32;
        }

        private int AddDriverRow(SystemTasks.MobileDriverHealthItem item, int indexInSec, int rowW, int y, bool isChecked)
        {
            Panel row = new Panel
            {
                Location = new Point(4, y),
                Size = new Size(rowW, 46),
                BackColor = (indexInSec % 2 == 0) ? _cCard : _cRowAlt
            };
            row.Paint += (s, e) =>
            {
                using (Pen p = new Pen(_cBorder, 1))
                    e.Graphics.DrawLine(p, 0, row.Height - 1, row.Width, row.Height - 1);
            };

            bool isOk = (item.State == "OK");
            bool isWarn = (item.State == "WARN");
            Color badgeCol = isOk ? _cGreen : (isWarn ? _cAmber : _cRed);
            string badgeTxt = _ar
                ? (isOk ? "مثبّت ويعمل" : (isWarn ? "يحتاج إصلاح" : "غير مثبّت"))
                : (isOk ? "Installed / OK" : (isWarn ? "Needs Repair" : "Missing"));

            int chkX   = _ar ? (rowW - 26)  : 8;
            int badgeX = _ar ? (rowW - 148) : 34;
            int btnX   = _ar ? 8            : (rowW - 118);
            int txtX   = _ar ? 126          : 156;
            int txtW   = rowW - 282;

            CheckBox cb = new CheckBox
            {
                Location = new Point(chkX, 13),
                Size = new Size(20, 20),
                Checked = isChecked,
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
            cb.CheckedChanged += (s, e) => UpdateSelectionCountUi();
            _rowChecks[item.Key] = cb;
            row.Controls.Add(cb);

            Label lblBadge = new Label
            {
                Text = badgeTxt,
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(badgeX, 10),
                Size = new Size(114, 26),
                BackColor = badgeCol,
                ForeColor = Color.White,
                Font = _fRowBadge
            };
            row.Controls.Add(lblBadge);

            Label lblName = new Label
            {
                Text = _ar ? item.NameAr : item.NameEn,
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(txtX, 4),
                Size = new Size(txtW, 20),
                Font = _fRowName,
                ForeColor = _cText
            };
            row.Controls.Add(lblName);

            Label lblDet = new Label
            {
                Text = _ar ? item.DetailAr : item.DetailEn,
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(txtX, 24),
                Size = new Size(txtW, 18),
                Font = _fRowDet,
                ForeColor = isOk ? _cMuted : (isWarn ? (_dark ? Color.FromArgb(255, 198, 92) : _cAmber) : (_dark ? Color.FromArgb(255, 118, 112) : _cRed))
            };
            row.Controls.Add(lblDet);

            string btnTxt = _ar
                ? (isOk ? "فتح السيت أب" : (isWarn ? "إصلاح الآن" : "تثبيت (سيت أب)"))
                : (isOk ? "Open Setup" : (isWarn ? "Repair Now" : "Install Setup"));
            Color btnCol = isOk ? _cSlate : (isWarn ? _cOrange : _cGreen);

            Button btnRow = MakeBtnWithFont(btnTxt, btnX, 9, 110, 28, btnCol, _fRowBtn);
            SystemTasks.MobileDriverHealthItem captured = item;
            btnRow.Click += async (s, e) => await FixSingleAsync(captured);
            row.Controls.Add(btnRow);

            _listPanel.Controls.Add(row);
            return y + 46;
        }

        private async Task FixMtpAsync()
        {
            if (_busy) return;
            ResetProgressBars(
                _ar ? "التحميل: غير مطلوب" : "Download: Not required",
                _ar ? "جاري تشغيل Fix MTP لإصلاح تعريفات نقل الملفات..." : "Running Fix MTP (repairing Portable Device & USB transfer)...");
            SetBusy(true, _ar ? "جاري إصلاح MTP..." : "Running Fix MTP...");
            _pbInstall.Style = ProgressBarStyle.Marquee;
            _pbInstall.MarqueeAnimationSpeed = 24;
            _lblInstPct.Text = "...";
            try
            {
                int fixes = await Task.Run(() => SystemTasks.RepairMtpConnectionAsync(_logger));
                if (!IsAlive()) return;
                _pbInstall.Style = ProgressBarStyle.Continuous;
                _pbInstall.Value = 100;
                _lblInstPct.Text = "100%";
                SetBusy(false, "");

                string msgEn = string.Format(
                    "Fix MTP completed ({0} repair(s) applied)!\r\n\r\n" +
                    "Standard phone file transfer (MTP) drivers and USB services are restored without touching your flashing/service ports.\r\n\r\n" +
                    "If a phone is currently plugged in, unplug and replug the USB cable once.", fixes);
                string msgAr = string.Format(
                    "تم تشغيل Fix MTP بنجاح (تم تطبيق {0} إصلاح)!\r\n\r\n" +
                    "تم إصلاح تعريفات وخدمات نقل الملفات (MTP) بأمان بدون التأثير على بورتات السوفت وير.\r\n\r\n" +
                    "لو الموبايل متوصل بالكابل حالياً، افصل الكابل ووصّله تاني.", fixes);

                if (_ar)
                    MessageBox.Show(msgAr, "Fix MTP — تم الإصلاح", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                else
                    MessageBox.Show(msgEn, "Fix MTP Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (ObjectDisposedException)
            {
            }
            catch (Exception ex)
            {
                if (_logger != null) _logger.Warn("Fix MTP error: " + ex.Message);
                SetBusy(false, "");
            }
            if (IsAlive()) await RefreshScanAsync();
        }

        private async Task FixSingleAsync(SystemTasks.MobileDriverHealthItem item)
        {
            if (_busy || item == null) return;
            ResetProgressBars(
                _ar ? "التحميل: جاري التجهيز..." : "Download: Preparing...",
                _ar ? ("جاري فتح: " + item.NameAr + " ...") : ("Launching setup: " + item.NameEn + " ..."));
            SetBusy(true, _ar ? ("جاري فتح: " + item.NameAr + " ...") : ("Launching setup: " + item.NameEn + " ..."));
            try
            {
                bool forceReinstall = (item.State == "OK");
                // Single-row button keeps interactive setup wizard (silentMode: false)
                await Task.Run(() => SystemTasks.RepairMobileDriversAsync(new List<string> { item.Key }, _localDriversDir, _cfg, _logger, forceReinstall, false));
                if (!IsAlive()) return;
                _pbInstall.Value = 100;
                _lblInstPct.Text = "100%";
            }
            catch (ObjectDisposedException)
            {
            }
            catch (Exception ex)
            {
                if (_logger != null) _logger.Warn("Driver repair error (" + item.Key + "): " + ex.Message);
            }
            finally
            {
                SetBusy(false, "");
            }
            if (IsAlive()) await RefreshScanAsync();
        }

        private async Task ForceInstallSelectedAsync()
        {
            if (_busy) return;
            List<string> keys = GetSelectedKeys();
            if (keys.Count == 0) return;

            ResetProgressBars(
                _ar ? "التحميل: جاري فحص الحزم المطلوبة..." : "Download: Checking required packs...",
                _ar ? string.Format("جاري التثبيت الإجباري الصامت لـ {0} تعريف...", keys.Count) : string.Format("Silent Force Install for {0} selected item(s)...", keys.Count));
            SetBusy(true, _ar
                ? string.Format("جاري التثبيت الإجباري الصامت لـ {0} تعريف...", keys.Count)
                : string.Format("Silent Force Install for {0} selected item(s)...", keys.Count));
            try
            {
                int done = await Task.Run(() => SystemTasks.RepairMobileDriversAsync(keys, _localDriversDir, _cfg, _logger, true, true));
                if (!IsAlive()) return;
                _pbInstall.Value = 100;
                _lblInstPct.Text = "100%";
                SetBusy(false, "");
                await RefreshScanAsync();
                if (!IsAlive()) return;

                string msgEn = string.Format("Silent Force Install finished for {0} / {1} selected item(s)!", done, keys.Count);
                string msgAr = string.Format("تم التثبيت الإجباري الصامت بنجاح لـ {0} من أصل {1} تعريف محدد!", done, keys.Count);
                if (_ar)
                    MessageBox.Show(msgAr, "تثبيت إجباري للمحدد", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                else
                    MessageBox.Show(msgEn, "Force Install Selected Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (_logger != null) _logger.Warn("Force Install Selected error: " + ex.Message);
                if (IsAlive())
                {
                    ResetProgressBars("", _ar ? "حدث خطأ أثناء التثبيت." : "Error during install.");
                    SetBusy(false, "");
                }
            }
        }

        private async Task FixAllMissingAsync()
        {
            if (_busy) return;
            HashSet<string> okFam = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SystemTasks.MobileDriverHealthItem it in _items)
            {
                if (it.State == "OK")
                    okFam.Add(string.IsNullOrEmpty(it.Family) ? it.Key : it.Family);
            }

            List<string> keys = new List<string>();
            HashSet<string> seenFam = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SystemTasks.MobileDriverHealthItem it in _items)
            {
                if (it.State == "OK") continue;
                string fam = string.IsNullOrEmpty(it.Family) ? it.Key : it.Family;
                if (okFam.Contains(fam)) continue;
                if (it.IsPrimaryInFamily && seenFam.Add(fam))
                    keys.Add(it.Key);
            }
            foreach (SystemTasks.MobileDriverHealthItem it in _items)
            {
                if (it.State == "OK") continue;
                string fam = string.IsNullOrEmpty(it.Family) ? it.Key : it.Family;
                if (okFam.Contains(fam)) continue;
                if (seenFam.Add(fam))
                    keys.Add(it.Key);
            }
            if (keys.Count == 0) return;

            ResetProgressBars(
                _ar ? "التحميل: جاري فحص الحزم المطلوبة..." : "Download: Checking required packs...",
                _ar ? string.Format("جاري التثبيت والإصلاح الصامت لـ {0} عنصر...", keys.Count) : string.Format("Silent Installing & repairing {0} item(s)...", keys.Count));
            SetBusy(true, _ar
                ? string.Format("جاري التثبيت والإصلاح الصامت لـ {0} عنصر...", keys.Count)
                : string.Format("Silent Installing & repairing {0} item(s)...", keys.Count));
            try
            {
                int done = await Task.Run(() => SystemTasks.RepairMobileDriversAsync(keys, _localDriversDir, _cfg, _logger, false, true));
                if (!IsAlive()) return;
                _pbInstall.Value = 100;
                _lblInstPct.Text = "100%";
                SetBusy(false, "");
                await RefreshScanAsync();
                if (!IsAlive()) return;

                int stillBad = 0;
                foreach (SystemTasks.MobileDriverHealthItem it in _items)
                {
                    if (it.State != "OK") stillBad++;
                }

                string msgEn = stillBad == 0
                    ? string.Format("Done! Repaired {0} item(s) — all checked mobile drivers & services are now healthy!", done)
                    : string.Format("Finished repairing {0} item(s). {1} item(s) still need attention (check if unsigned drivers require F7 Disable Driver Signature first).", done, stillBad);
                string msgAr = stillBad == 0
                    ? string.Format("تم بنجاح! تم تثبيت وإصلاح {0} عنصر — جميع تعريفات وخدمات الموبايل الآن شغالة تمام!", done)
                    : string.Format("انتهى إصلاح {0} عنصر، وما زال هناك {1} عنصر يحتاج مراجعة (تأكد من تعطيل توقيع التعريفات عبر شاشة الإقلاع المتقدم أولاً لو التعريف غير موقّع).", done, stillBad);

                if (_ar)
                    MessageBox.Show(msgAr, "نتيجة إصلاح التعريفات", MessageBoxButtons.OK, stillBad == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                else
                    MessageBox.Show(msgEn, "Mobile Drivers Repair Complete", MessageBoxButtons.OK, stillBad == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                if (_logger != null) _logger.Warn("Auto-Fix missing drivers error: " + ex.Message);
                if (IsAlive())
                {
                    ResetProgressBars("", _ar ? "حدث خطأ أثناء الإصلاح." : "Error during repair.");
                    SetBusy(false, "");
                }
            }
        }
    }
}
