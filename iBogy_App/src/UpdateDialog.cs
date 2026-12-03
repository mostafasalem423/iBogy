using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace iBogy
{
    public class UpdateDialog : Form
    {
        private readonly UpdateCheckResult _info;
        private readonly AppLogger _logger;
        private readonly bool _dark;
        private readonly bool _ar;

        private readonly Color _cBg;
        private readonly Color _cHeader;
        private readonly Color _cCard;
        private readonly Color _cBorder;
        private readonly Color _cText;
        private readonly Color _cMuted;
        private readonly Color _cSlate;

        private static readonly Color cOrange = Color.FromArgb(255, 106, 0);
        private static readonly Color cGreen  = Color.FromArgb(22, 148, 76);
        private static readonly Color cTeal   = Color.FromArgb(14, 130, 140);

        private ProgressBar _prog;
        private Label _lblProg;
        private Button _btnUpdate;
        private Button _btnOpenPage;
        private Button _btnLater;
        private bool _updating = false;

        public bool SelfUpdateLaunched { get; private set; }

        public UpdateDialog(UpdateCheckResult info, AppLogger logger, Icon appIcon, bool darkMode, bool arabicMode)
        {
            _info = info ?? new UpdateCheckResult();
            _logger = logger;
            _dark = darkMode;
            _ar = arabicMode;

            _cBg     = darkMode ? Color.FromArgb(20, 22, 28)   : Color.FromArgb(245, 246, 250);
            _cHeader = darkMode ? Color.FromArgb(24, 27, 34)   : Color.White;
            _cCard   = darkMode ? Color.FromArgb(30, 34, 43)   : Color.White;
            _cBorder = darkMode ? Color.FromArgb(52, 58, 72)   : Color.FromArgb(218, 223, 232);
            _cText   = darkMode ? Color.FromArgb(236, 240, 247): Color.FromArgb(26, 30, 38);
            _cMuted  = darkMode ? Color.FromArgb(156, 165, 182): Color.FromArgb(100, 110, 126);
            _cSlate  = darkMode ? Color.FromArgb(56, 62, 76)   : Color.FromArgb(78, 86, 100);

            Text = _ar ? "يتوفر تحديث جديد — iBOGY" : "Update Available — iBOGY";
            ClientSize = new Size(572, 386);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = _cBg;
            ForeColor = _cText;
            Font = new Font("Segoe UI", 8.8f);
            if (appIcon != null) Icon = appIcon;

            FormClosing += (s, e) =>
            {
                if (_updating) e.Cancel = true;
            };

            // Header
            Panel hdr = new Panel { Location = new Point(0, 0), Size = new Size(572, 62), BackColor = _cHeader };
            hdr.Paint += (s, e) =>
            {
                using (SolidBrush br = new SolidBrush(cOrange))
                    e.Graphics.FillRectangle(br, 0, hdr.Height - 3, hdr.Width, 3);
            };
            Controls.Add(hdr);

            hdr.Controls.Add(new Label
            {
                Text = _ar ? "يتوفر إصدار جديد من أداة iBOGY!" : "A New Version of iBOGY Is Available!",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 8),
                Size = new Size(540, 24),
                Font = new Font("Segoe UI Semibold", 11.4f),
                ForeColor = cOrange
            });

            string verSubEn = string.Format("Current: v{0}   ->   Latest: {1}  (Verified via GitHub Releases + SHA-256)",
                _info.CurrentVersion, _info.LatestTag);
            string verSubAr = string.Format("الإصدار الحالي: v{0}   ←   الإصدار الجديد: {1}  (تحديث آمن ومفحوص عبر GitHub)",
                _info.CurrentVersion, _info.LatestTag);

            hdr.Controls.Add(new Label
            {
                Text = _ar ? verSubAr : verSubEn,
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 34),
                Size = new Size(540, 20),
                Font = new Font("Segoe UI Semibold", 8.5f),
                ForeColor = _dark ? Color.FromArgb(72, 224, 134) : cGreen
            });

            // Release Notes Card
            Panel card = new Panel { Location = new Point(16, 74), Size = new Size(540, 198), BackColor = _cCard };
            card.Paint += (s, e) =>
            {
                using (Pen p = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                using (SolidBrush br = new SolidBrush(cOrange)) e.Graphics.FillRectangle(br, _ar ? (card.Width - 3) : 0, 0, 3, card.Height);
            };
            Controls.Add(card);

            card.Controls.Add(new Label
            {
                Text = _ar ? "ما الجديد في هذا الإصدار:" : "What's New in This Release:",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(_ar ? 10 : 14, 8),
                Size = new Size(514, 20),
                Font = new Font("Segoe UI Semibold", 9.0f),
                ForeColor = cOrange
            });

            string notesText = !string.IsNullOrWhiteSpace(_info.ReleaseNotes)
                ? _info.ReleaseNotes.Replace("\r\n", "\n").Replace("\n", "\r\n")
                : (_ar
                    ? "يتوفر إصدار أحدث من iBOGY على صفحة الإصدارات الرسمية في GitHub مع تحسينات وإصلاحات جديدة.\r\n\r\nاضغط «تحديث تلقائي الآن» ليقوم البرنامج بتحميل النسخة الجديدة والتحقق من بصمتها (SHA-256) واستبدال نفسه وإعادة التشغيل تلقائياً في ثوانٍ."
                    : "A newer release of iBOGY is available on the official GitHub Releases page with new fixes and improvements.\r\n\r\nClick 'Auto-Update Now' to download, verify its SHA-256 checksum, replace the current file safely, and restart iBOGY automatically.");

            TextBox txtNotes = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                TabStop = false,
                ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(14, 32),
                Size = new Size(512, 154),
                BackColor = _dark ? Color.FromArgb(22, 25, 32) : Color.FromArgb(248, 249, 252),
                ForeColor = _cText,
                Font = new Font("Segoe UI", 8.5f),
                Text = notesText
            };
            card.Controls.Add(txtNotes);
            Shown += (s, e) =>
            {
                try { txtNotes.SelectionStart = 0; txtNotes.SelectionLength = 0; if (_btnUpdate != null) _btnUpdate.Focus(); } catch { }
            };

            // Progress area
            _lblProg = new Label
            {
                Text = _ar ? "جاهز للتحميل المباشر مع التحقق التلقائي من بصمة SHA-256." : "Ready to download directly with automatic SHA-256 verification.",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 280),
                Size = new Size(540, 20),
                Font = new Font("Segoe UI", 8.3f),
                ForeColor = _cMuted
            };
            Controls.Add(_lblProg);

            _prog = new ProgressBar
            {
                Location = new Point(16, 304),
                Size = new Size(540, 16),
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Style = ProgressBarStyle.Continuous
            };
            Controls.Add(_prog);

            // Bottom Action Buttons (RTL mirrored cleanly in Arabic!)
            _btnUpdate = MakeBtn(_ar ? "تحميل التحديث الآن" : "Download Update Now", _ar ? 336 : 16, 334, 220, 36, cGreen, 9.1f);
            _btnOpenPage = MakeBtn(_ar ? "فتح صفحة التحميل" : "Open GitHub Page", _ar ? 148 : 246, 334, 178, 36, cTeal, 8.8f);
            _btnLater = MakeBtn(_ar ? "لاحقاً" : "Later", _ar ? 16 : 434, 334, 122, 36, _cSlate, 8.9f);

            _btnUpdate.Click += async (s, e) => await StartSelfUpdateAsync();
            _btnOpenPage.Click += (s, e) =>
            {
                try
                {
                    string u = !string.IsNullOrWhiteSpace(_info.ReleasePageUrl) ? _info.ReleasePageUrl : "https://github.com/mostafasalem423/iBogy/releases/latest";
                    Process.Start(new ProcessStartInfo(u) { UseShellExecute = true });
                }
                catch { }
            };
            _btnLater.Click += (s, e) => { if (!_updating) Close(); };
            CancelButton = _btnLater;
        }

        private Button MakeBtn(string text, int x, int y, int w, int h, Color back, float pt)
        {
            Button b = new Button
            {
                Text = text,
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = back,
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", pt),
                Cursor = Cursors.Hand,
                Tag = back
            };
            b.FlatAppearance.BorderSize = 0;
            b.Paint += (s, e) =>
            {
                if (!b.Enabled)
                {
                    Color fill = _dark ? Color.FromArgb(42, 46, 56) : Color.FromArgb(224, 228, 236);
                    Color txt = _dark ? Color.FromArgb(148, 156, 172) : Color.FromArgb(118, 126, 140);
                    using (SolidBrush br = new SolidBrush(fill)) e.Graphics.FillRectangle(br, b.ClientRectangle);
                    using (Pen pen = new Pen(_dark ? Color.FromArgb(62, 68, 82) : Color.FromArgb(196, 202, 214), 1))
                        e.Graphics.DrawRectangle(pen, 0, 0, b.Width - 1, b.Height - 1);
                    TextFormatFlags fl = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
                    if (b.RightToLeft == RightToLeft.Yes) fl |= TextFormatFlags.RightToLeft;
                    TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, txt, fl);
                }
            };
            Controls.Add(b);
            return b;
        }

        private void SetButtonsEnabled(bool enabled)
        {
            _btnUpdate.Enabled = enabled;
            _btnOpenPage.Enabled = enabled;
            _btnLater.Enabled = enabled;
            _btnUpdate.Invalidate();
            _btnOpenPage.Invalidate();
            _btnLater.Invalidate();
        }

        private async System.Threading.Tasks.Task StartSelfUpdateAsync()
        {
            if (_updating) return;
            _updating = true;
            SetButtonsEnabled(false);

            try
            {
                Tuple<bool, string> res = await UpdateService.DownloadAndApplySelfUpdateAsync(
                    _info,
                    Application.ExecutablePath,
                    (pct, enMsg, arMsg) =>
                    {
                        try
                        {
                            if (!IsDisposed && IsHandleCreated)
                            {
                                BeginInvoke(new Action(() =>
                                {
                                    if (IsDisposed) return;
                                    _prog.Value = Math.Max(0, Math.Min(100, pct));
                                    _lblProg.Text = _ar ? arMsg : enMsg;
                                }));
                            }
                        }
                        catch { }
                    },
                    _logger);

                if (res.Item1)
                {
                    _prog.Value = 100;
                    _lblProg.ForeColor = _dark ? Color.FromArgb(72, 224, 134) : cGreen;
                    _lblProg.Text = _ar ? "تم تحميل التحديث والتحقق من بصمة SHA-256 بنجاح!" : "Update downloaded & SHA-256 verified successfully!";
                    _updating = false;
                    MessageBoxOptions opts = _ar ? (MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) : (MessageBoxOptions)0;
                    MessageBox.Show(
                        _ar
                            ? ("تم تحميل النسخة الجديدة والتحقق من سلامتها بنجاح:\r\n" + res.Item2 + "\r\n\r\nتم فتح المجلد تلقائياً — أغلق هذه النسخة وشغّل النسخة الجديدة.")
                            : ("New verified update saved cleanly to:\r\n" + res.Item2 + "\r\n\r\nWindows Explorer has been opened directly to it. Close this window and launch the new version."),
                        _ar ? "اكتمل تحميل التحديث" : "Update Ready",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information,
                        MessageBoxDefaultButton.Button1,
                        opts);
                    DialogResult = DialogResult.OK;
                    Close();
                }
                else
                {
                    _updating = false;
                    SetButtonsEnabled(true);
                    _prog.Value = 0;
                    _lblProg.ForeColor = Color.FromArgb(225, 68, 58);
                    _lblProg.Text = _ar
                        ? ("تعذّر التحديث التلقائي: " + res.Item2)
                        : ("Auto-update failed: " + res.Item2);

                    MessageBoxOptions opts = _ar ? (MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) : (MessageBoxOptions)0;
                    MessageBox.Show(
                        _ar
                            ? ("لم يتمكن البرنامج من إكمال التحديث التلقائي:\r\n" + res.Item2 + "\r\n\r\nيمكنك الضغط على «فتح صفحة التحميل» لتحميل التحديث يدوياً بأمان.")
                            : ("Automatic update could not finish:\r\n" + res.Item2 + "\r\n\r\nYou can click 'Open GitHub Page' to download the latest release manually."),
                        _ar ? "تنبيه التحديث" : "Update Notice",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button1,
                        opts);
                }
            }
            catch (Exception ex)
            {
                _updating = false;
                SetButtonsEnabled(true);
                _lblProg.Text = ex.Message;
            }
        }
    }
}
