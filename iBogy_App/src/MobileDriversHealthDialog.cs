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

        private Panel _summaryPanel, _progressPanel;
        private Color _summaryAccent;
        private Label _lblSummary;
        private Label _lblDlTitle, _lblDlPct, _lblInstTitle, _lblInstPct;
        private ProgressBar _pbDownload, _pbInstall;
        private Panel _listPanel;
        private Button _btnFixAll, _btnRefresh, _btnClose;
        private List<SystemTasks.MobileDriverHealthItem> _items = new List<SystemTasks.MobileDriverHealthItem>();
        private bool _busy = false;
        private bool _previewMode = false;

        private Action<int, string> _dlHandler;
        private Action<int> _progHandler;
        private Action<string> _statusHandler;

        // Cached reusable row fonts (prevents HWND & GDI Font leaks on Refresh)
        private readonly Font _fRowBadge = new Font("Segoe UI Semibold", 7.8f);
        private readonly Font _fRowName  = new Font("Segoe UI Semibold", 8.8f);
        private readonly Font _fRowDet   = new Font("Segoe UI", 7.8f);
        private readonly Font _fRowBtn   = new Font("Segoe UI Semibold", 8.0f);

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

            const int formW = 860;
            const int formH = 674;

            DoubleBuffered = true;
            Text = _ar ? "فحص حالة تعريفات صيانة الموبايل والإصلاح التلقائي" : "Mobile Software Drivers Health Check & Auto-Fix";
            ClientSize = new Size(formW, formH);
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
                Text = _ar ? "مجموعة تعريفات صيانة الموبايل الكاملة (v1 / v2 / v3) — فتح السيت أب مباشرة"
                           : "All Mobile Tech Drivers Catalog (v1 / v2 / v3) — Interactive Setup Launcher",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 7),
                Size = new Size(formW - 32, 25),
                Font = new Font("Segoe UI Semibold", 11.4f),
                ForeColor = _cOrange
            });
            hdr.Controls.Add(new Label
            {
                Text = _ar ? "فحص مباشر + جميع إصدارات ميدياتك وكوالكوم وسبريد وهواوي وروكشيب وسامسونج وآيفون وأندرويد وموتورولا (اضغط أي تعريف لفتح ملف التثبيت الخاص به)"
                           : "Live health check + all merged MediaTek, Qualcomm, SPD, Huawei, Rockchip, Samsung, Apple, LibUSB, UsbDk, AllWinner, Google ADB & Motorola setups",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 33),
                Size = new Size(formW - 32, 20),
                Font = new Font("Segoe UI", 8.0f),
                ForeColor = _cMuted
            });

            // ---- Summary Banner ----
            _summaryPanel = new Panel { Location = new Point(16, 68), Size = new Size(formW - 32, 40), BackColor = _cCard };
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
                Location = new Point(14, 6),
                Size = new Size(formW - 60, 28),
                Font = new Font("Segoe UI Semibold", 9.1f),
                ForeColor = _cText
            };
            _summaryPanel.Controls.Add(_lblSummary);

            // ---- Scrollable List Container ----
            _listPanel = new Panel
            {
                Location = new Point(16, 114),
                Size = new Size(formW - 32, 396),
                BackColor = _cCard,
                BorderStyle = BorderStyle.FixedSingle,
                AutoScroll = true
            };
            Controls.Add(_listPanel);

            // ---- Dual Live Progress Panel (Bar 1: Download | Bar 2: Install & Repair 0-100%) ----
            _progressPanel = new Panel { Location = new Point(16, 518), Size = new Size(formW - 32, 92), BackColor = _cCard };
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

            // Row 1: Download Progress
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

            // Row 2: Install & Repair Progress (proportional 0..100% across all selected drivers!)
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

            // ---- Bottom Action Bar ----
            if (_ar)
            {
                _btnClose   = MakeBtn("إغلاق", 16, 620, 118, 40, _cOrange, 9.2f);
                _btnRefresh = MakeBtn("إعادة الفحص", 146, 620, 150, 40, _cTeal, 9.0f);
                _btnFixAll  = MakeBtn("إصلاح وتثبيت كل الناقص تلقائياً", 484, 620, 360, 40, _cGreen, 9.2f);
            }
            else
            {
                _btnFixAll  = MakeBtn("Auto-Fix All Missing / Broken", 16, 620, 360, 40, _cGreen, 9.2f);
                _btnRefresh = MakeBtn("Refresh Check", 388, 620, 150, 40, _cTeal, 9.0f);
                _btnClose   = MakeBtn("Close", formW - 134, 620, 118, 40, _cOrange, 9.2f);
            }
            Controls.Add(_btnFixAll);
            Controls.Add(_btnRefresh);
            Controls.Add(_btnClose);

            _btnClose.Click += (s, e) => { if (!_busy) Close(); };
            _btnRefresh.Click += async (s, e) => { if (!_busy) await RefreshScanAsync(); };
            _btnFixAll.Click += async (s, e) => await FixAllMissingAsync();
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
                if (IsDisposed || !IsHandleCreated || !_busy || _ar) return;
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

        private void ResetProgressBars(string dlText, string instText)
        {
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
            _btnFixAll.Enabled = !busy;
            _btnRefresh.Enabled = !busy;
            _btnClose.Enabled = !busy;
            _listPanel.Enabled = !busy;
            if (!string.IsNullOrEmpty(instStatus))
            {
                _lblInstTitle.RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No;
                _lblInstTitle.TextAlign = ContentAlignment.MiddleLeft;
                _lblInstTitle.Text = instStatus;
            }
            if (!busy)
            {
                _pbDownload.Style = ProgressBarStyle.Continuous;
            }
            Cursor = busy ? Cursors.AppStarting : Cursors.Default;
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
                _items = await Task.Run(() => SystemTasks.CheckAllMobileDriversHealthAsync());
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
                    _ar ? "التثبيت والإصلاح: جاهز — اختر تعريفاً أو اضغط إصلاح الكل" : "Install & Repair: Ready — pick any driver or click Auto-Fix All");
            }
        }

        private void RenderList()
        {
            _listPanel.SuspendLayout();
            DisposeChildControls(_listPanel);

            int okCnt = 0, warnCnt = 0, missCnt = 0;
            HashSet<string> missingFamilies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SystemTasks.MobileDriverHealthItem it in _items)
            {
                if (it.State == "OK") okCnt++;
                else if (it.State == "WARN") { warnCnt++; missingFamilies.Add(string.IsNullOrEmpty(it.Family) ? it.Key : it.Family); }
                else { missCnt++; missingFamilies.Add(string.IsNullOrEmpty(it.Family) ? it.Key : it.Family); }
            }

            int needFixCnt = missingFamilies.Count;
            _summaryAccent = (needFixCnt == 0) ? _cGreen : (missCnt > 0 ? _cRed : _cAmber);
            _summaryPanel.Invalidate();

            if (_ar)
            {
                _lblSummary.Text = needFixCnt == 0
                    ? string.Format("ممتاز! جميع تعريفات وخدمات الموبايل مثبّتة وتعمل سليم ({0} إصدار جاهز لفتح السيت أب في أي وقت)!", _items.Count)
                    : string.Format("إجمالي الإصدارات: {0}  |  مثبّت: {1}  |  ناقص/يحتاج إصلاح: {2} فئة — اضغط أي تعريف لفتح السيت أب!", _items.Count, okCnt, needFixCnt);
                _btnFixAll.Text = needFixCnt > 0
                    ? string.Format("تثبيت وإصلاح كل الفئات الناقصة ({0})", needFixCnt)
                    : "كل التعريفات مثبّتة وتعمل تمام!";
            }
            else
            {
                _lblSummary.Text = needFixCnt == 0
                    ? string.Format("All mobile driver families are installed & healthy ({0} setups ready to launch anytime)!", _items.Count)
                    : string.Format("Total Setups: {0}  |  Installed: {1}  |  Missing/Repair Needed: {2} family(s) — Click any row to open Setup!", _items.Count, okCnt, needFixCnt);
                _btnFixAll.Text = needFixCnt > 0
                    ? string.Format("Install / Repair Missing Families ({0})", needFixCnt)
                    : "All Driver Families Healthy!";
            }
            _btnFixAll.Enabled = !_busy && (needFixCnt > 0);
            _btnFixAll.BackColor = (needFixCnt > 0) ? _cGreen : _cSlate;

            int rowW = _listPanel.Width - 30;
            if (rowW < 760) rowW = 790;
            int y = 4;

            for (int i = 0; i < _items.Count; i++)
            {
                SystemTasks.MobileDriverHealthItem item = _items[i];
                Panel row = new Panel
                {
                    Location = new Point(4, y),
                    Size = new Size(rowW, 46),
                    BackColor = (i % 2 == 0) ? _cCard : _cRowAlt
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

                int badgeX = _ar ? (rowW - 122) : 8;
                int btnX   = _ar ? 8 : (rowW - 118);
                int txtX   = _ar ? 126 : 132;
                int txtW   = rowW - 256;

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
                y += 46;
            }

            _listPanel.ResumeLayout();
        }

        private async Task FixSingleAsync(SystemTasks.MobileDriverHealthItem item)
        {
            if (_busy || item == null) return;
            ResetProgressBars(
                _ar ? "التحميل: جاري التجهيز..." : "Download: Preparing...",
                _ar ? ("جاري تثبيت / إصلاح: " + item.NameAr + " ...") : ("Installing / repairing: " + item.NameEn + " ..."));
            SetBusy(true, _ar ? ("جاري تثبيت / إصلاح: " + item.NameAr + " ...") : ("Installing / repairing: " + item.NameEn + " ..."));
            try
            {
                bool forceReinstall = (item.State == "OK");
                // Run completely off UI thread so UI stays 100% responsive with live progress bars!
                await Task.Run(() => SystemTasks.RepairMobileDriversAsync(new List<string> { item.Key }, _localDriversDir, _cfg, _logger, forceReinstall));
                _pbInstall.Value = 100;
                _lblInstPct.Text = "100%";
            }
            catch (Exception ex)
            {
                if (_logger != null) _logger.Warn("Driver repair error (" + item.Key + "): " + ex.Message);
            }
            finally
            {
                SetBusy(false, "");
            }
            await RefreshScanAsync();
        }

        private async Task FixAllMissingAsync()
        {
            if (_busy) return;
            List<string> keys = new List<string>();
            HashSet<string> seenFam = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SystemTasks.MobileDriverHealthItem it in _items)
            {
                if (it.State == "OK") continue;
                string fam = string.IsNullOrEmpty(it.Family) ? it.Key : it.Family;
                if (it.IsPrimaryInFamily && seenFam.Add(fam))
                    keys.Add(it.Key);
            }
            // Fallback in case a non-primary item was the only one in its family
            foreach (SystemTasks.MobileDriverHealthItem it in _items)
            {
                if (it.State == "OK") continue;
                string fam = string.IsNullOrEmpty(it.Family) ? it.Key : it.Family;
                if (seenFam.Add(fam))
                    keys.Add(it.Key);
            }
            if (keys.Count == 0) return;

            ResetProgressBars(
                _ar ? "التحميل: جاري فحص الحزم المطلوبة..." : "Download: Checking required packs...",
                _ar ? string.Format("جاري تثبيت وإصلاح {0} عنصر...", keys.Count) : string.Format("Installing & repairing {0} item(s)...", keys.Count));
            SetBusy(true, _ar
                ? string.Format("جاري تثبيت وإصلاح {0} عنصر...", keys.Count)
                : string.Format("Installing & repairing {0} item(s)...", keys.Count));
            try
            {
                // Run completely off UI thread so Download & Install bars animate smoothly with ZERO Not Responding!
                int done = await Task.Run(() => SystemTasks.RepairMobileDriversAsync(keys, _localDriversDir, _cfg, _logger));
                _pbInstall.Value = 100;
                _lblInstPct.Text = "100%";
                SetBusy(false, "");
                await RefreshScanAsync();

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
                SetBusy(false, "");
            }
        }
    }
}
