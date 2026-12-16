using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace iBogy
{
    public class UpdateDialog : Form
    {
        private readonly UpdateCheckResult _info;
        private readonly AppLogger _logger;
        private readonly bool _dark;
        private readonly bool _ar;
        private readonly bool _mandatory;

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
        private static readonly Color cRed    = Color.FromArgb(198, 52, 46);

        private ProgressBar _prog;
        private Label _lblProg;
        private Button _btnUpdate;
        private Button _btnOpenPage;
        private Button _btnExitOrLater;
        private bool _downloading = false;
        private string _downloadedExePath = "";

        public bool SelfUpdateLaunched { get; private set; }

        public UpdateDialog(UpdateCheckResult info, AppLogger logger, Icon appIcon, bool darkMode, bool arabicMode, bool mandatory = true)
        {
            _info = info ?? new UpdateCheckResult();
            _logger = logger;
            _dark = darkMode;
            _ar = arabicMode;
            _mandatory = mandatory;

            _cBg     = darkMode ? Color.FromArgb(20, 22, 28)   : Color.FromArgb(245, 246, 250);
            _cHeader = darkMode ? Color.FromArgb(24, 27, 34)   : Color.White;
            _cCard   = darkMode ? Color.FromArgb(30, 34, 43)   : Color.White;
            _cBorder = darkMode ? Color.FromArgb(52, 58, 72)   : Color.FromArgb(218, 223, 232);
            _cText   = darkMode ? Color.FromArgb(236, 240, 247): Color.FromArgb(26, 30, 38);
            _cMuted  = darkMode ? Color.FromArgb(156, 165, 182): Color.FromArgb(100, 110, 126);
            _cSlate  = darkMode ? Color.FromArgb(56, 62, 76)   : Color.FromArgb(78, 86, 100);

            Text = _ar
                ? (_mandatory ? "تحديث إجباري جديد — iBOGY" : "يتوفر تحديث جديد — iBOGY")
                : (_mandatory ? "Required Update — iBOGY" : "Update Available — iBOGY");
            ClientSize = new Size(572, 392);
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
                if (_downloading) e.Cancel = true;
            };

            // Header
            Panel hdr = new Panel { Location = new Point(0, 0), Size = new Size(572, 64), BackColor = _cHeader };
            hdr.Paint += (s, e) =>
            {
                using (SolidBrush br = new SolidBrush(cOrange))
                    e.Graphics.FillRectangle(br, 0, hdr.Height - 3, hdr.Width, 3);
            };
            Controls.Add(hdr);

            hdr.Controls.Add(new Label
            {
                Text = _ar
                    ? (_mandatory ? "يتوفر تحديث مهم وإجباري لبرنامج iBOGY!" : "يتوفر إصدار جديد من أداة iBOGY!")
                    : (_mandatory ? "A Required Update for iBOGY Is Available!" : "A New Version of iBOGY Is Available!"),
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 8),
                Size = new Size(540, 24),
                Font = new Font("Segoe UI Semibold", 11.4f),
                ForeColor = cOrange
            });

            string verSubEn = string.Format("Current: v{0}   ->   Latest: {1}  (Official GitHub Release + SHA-256)",
                _info.CurrentVersion, _info.LatestTag);
            string verSubAr = string.Format("الإصدار الحالي: v{0}   ←   الإصدار الجديد: {1}  (تحديث رسمي ومفحوص عبر GitHub)",
                _info.CurrentVersion, _info.LatestTag);

            hdr.Controls.Add(new Label
            {
                Text = _ar ? verSubAr : verSubEn,
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 35),
                Size = new Size(540, 20),
                Font = new Font("Segoe UI Semibold", 8.5f),
                ForeColor = _dark ? Color.FromArgb(72, 224, 134) : cGreen
            });

            // Release Notes Card
            Panel card = new Panel { Location = new Point(16, 76), Size = new Size(540, 198), BackColor = _cCard };
            card.Paint += (s, e) =>
            {
                using (Pen p = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                using (SolidBrush br = new SolidBrush(cOrange)) e.Graphics.FillRectangle(br, _ar ? (card.Width - 3) : 0, 0, 3, card.Height);
            };
            Controls.Add(card);

            card.Controls.Add(new Label
            {
                Text = _ar ? "ما الجديد في هذا الإصدار (لا يمكن العمل بالإصدار القديم لضمان الأمان):" : "What's New (Updating is required to ensure latest bug fixes):",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(_ar ? 10 : 14, 8),
                Size = new Size(514, 20),
                Font = new Font("Segoe UI Semibold", 8.8f),
                ForeColor = cOrange
            });

            string notesText = !string.IsNullOrWhiteSpace(_info.ReleaseNotes)
                ? _info.ReleaseNotes.Replace("\r\n", "\n").Replace("\n", "\r\n")
                : (_ar
                    ? "يتوفر إصدار أحدث من iBOGY على صفحة الإصدارات الرسمية في GitHub مع إصلاحات وتحسينات مهمة.\r\n\r\nسيتم تحميل التحديث والتحقق من بصمته (SHA-256) تلقائياً الآن، ثم اضغط «تشغيل التحديث الآن» لفتح النسخة الجديدة وحذف القديمة تلقائياً."
                    : "A newer release of iBOGY is available on official GitHub Releases with important bug fixes and improvements.\r\n\r\nThe update is downloading and verifying its SHA-256 checksum automatically now. Click 'Launch Update' once ready to start the new version and remove the old executable cleanly.");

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

            // Progress area
            _lblProg = new Label
            {
                Text = _ar ? "جاري بدء تحميل التحديث تلقائياً والتحقق من بصمة SHA-256..." : "Starting automatic download & SHA-256 verification...",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 282),
                Size = new Size(540, 20),
                Font = new Font("Segoe UI Semibold", 8.3f),
                ForeColor = _cMuted
            };
            Controls.Add(_lblProg);

            _prog = new ProgressBar
            {
                Location = new Point(16, 306),
                Size = new Size(540, 16),
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Style = ProgressBarStyle.Continuous
            };
            Controls.Add(_prog);

            // Bottom Action Buttons (RTL mirrored cleanly in Arabic!)
            _btnUpdate = MakeBtn(_ar ? "جاري التحميل..." : "Downloading...", _ar ? 316 : 16, 338, 240, 36, cGreen, 9.0f);
            _btnOpenPage = MakeBtn(_ar ? "فتح صفحة التحميل" : "Open GitHub Page", _ar ? 148 : 266, 338, 158, 36, cTeal, 8.6f);
            _btnExitOrLater = MakeBtn(
                _ar ? (_mandatory ? "إغلاق البرنامج" : "لاحقاً") : (_mandatory ? "Exit App" : "Later"),
                _ar ? 16 : 434, 338, 122, 36, _mandatory ? cRed : _cSlate, 8.8f);

            _btnUpdate.Click += async (s, e) => await OnPrimaryButtonClickAsync();
            _btnOpenPage.Click += (s, e) =>
            {
                try
                {
                    string u = !string.IsNullOrWhiteSpace(_info.ReleasePageUrl) ? _info.ReleasePageUrl : "https://github.com/mostafasalem423/iBogy/releases/latest";
                    Process.Start(new ProcessStartInfo(u) { UseShellExecute = true });
                }
                catch { }
            };
            _btnExitOrLater.Click += (s, e) =>
            {
                if (!_downloading)
                {
                    SelfUpdateLaunched = false;
                    DialogResult = DialogResult.Cancel;
                    Close();
                }
            };
            CancelButton = _btnExitOrLater;

            Shown += async (s, e) =>
            {
                try { txtNotes.SelectionStart = 0; txtNotes.SelectionLength = 0; } catch { }
                // Auto-download the verified update immediately (Antigravity-style: downloads automatically -> shows Launch Update!)
                await DownloadUpdateAutomaticallyAsync();
            };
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

        private void SetDownloadingUiState(bool busy)
        {
            _downloading = busy;
            _btnUpdate.Enabled = !busy;
            _btnOpenPage.Enabled = !busy;
            _btnExitOrLater.Enabled = !busy;
            _btnUpdate.Invalidate();
            _btnOpenPage.Invalidate();
            _btnExitOrLater.Invalidate();
        }

        private async System.Threading.Tasks.Task OnPrimaryButtonClickAsync()
        {
            if (_downloading) return;

            if (!string.IsNullOrWhiteSpace(_downloadedExePath) && File.Exists(_downloadedExePath))
            {
                LaunchVerifiedUpdateNow();
                return;
            }

            await DownloadUpdateAutomaticallyAsync();
        }

        private void LaunchVerifiedUpdateNow()
        {
            if (string.IsNullOrWhiteSpace(_downloadedExePath) || !File.Exists(_downloadedExePath)) return;

            _btnUpdate.Enabled = false;
            _lblProg.Text = _ar ? "جاري تشغيل النسخة الجديدة وحذف القديمة..." : "Launching new version and cleaning up old executable...";

            bool ok = UpdateService.LaunchVerifiedUpdateAndCleanupOld(_downloadedExePath, Application.ExecutablePath, _logger);
            if (ok)
            {
                SelfUpdateLaunched = true;
                DialogResult = DialogResult.OK;
                Close();
            }
            else
            {
                _btnUpdate.Enabled = true;
                _btnUpdate.Invalidate();
                try
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + _downloadedExePath + "\"") { UseShellExecute = true });
                }
                catch { }
                MessageBoxOptions opts = _ar ? (MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) : (MessageBoxOptions)0;
                MessageBox.Show(
                    _ar
                        ? ("تعذّر تشغيل النسخة الجديدة تلقائياً، ولكن تم تحميلها وفحصها بنجاح هنا:\r\n" + _downloadedExePath + "\r\n\r\nتم فتح المجلد — شغّل النسخة الجديدة يدوياً.")
                        : ("Could not launch the new version automatically, but it was verified and saved here:\r\n" + _downloadedExePath + "\r\n\r\nExplorer has been opened — please run it directly."),
                    _ar ? "تشغيل التحديث" : "Launch Update",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button1,
                    opts);
            }
        }

        private async System.Threading.Tasks.Task DownloadUpdateAutomaticallyAsync()
        {
            if (_downloading) return;
            _downloadedExePath = "";
            SetDownloadingUiState(true);
            _prog.Value = 0;
            _lblProg.ForeColor = _cMuted;
            _btnUpdate.Text = _ar ? "جاري تحميل التحديث..." : "Downloading Update...";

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

                if (IsDisposed) return;

                if (res.Item1)
                {
                    _downloadedExePath = res.Item2;
                    _prog.Value = 100;
                    _lblProg.ForeColor = _dark ? Color.FromArgb(72, 224, 134) : cGreen;
                    _lblProg.Text = _ar
                        ? "التحديث جاهز ومفحوص (SHA-256) — اضغط «تشغيل التحديث الآن» لاستبدال النسخة القديمة!"
                        : "Update verified (SHA-256) — click 'Launch Update' to open the new version & delete old!";
                    _btnUpdate.Text = _ar ? "تشغيل التحديث الآن (Launch Update)" : "Launch Update (Restart Now)";
                    SetDownloadingUiState(false);
                    AcceptButton = _btnUpdate;
                    _btnUpdate.Focus();
                }
                else
                {
                    SetDownloadingUiState(false);
                    _prog.Value = 0;
                    _lblProg.ForeColor = Color.FromArgb(225, 68, 58);
                    _lblProg.Text = _ar
                        ? ("تعذّر التحميل التلقائي: " + res.Item2)
                        : ("Auto-download failed: " + res.Item2);
                    _btnUpdate.Text = _ar ? "إعادة محاولة التحميل" : "Retry Download";
                }
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                SetDownloadingUiState(false);
                _lblProg.ForeColor = Color.FromArgb(225, 68, 58);
                _lblProg.Text = ex.Message;
                _btnUpdate.Text = _ar ? "إعادة محاولة التحميل" : "Retry Download";
            }
        }
    }
}
