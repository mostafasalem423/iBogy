using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace iBogy
{
    public class PrivateVaultDialog : Form
    {
        // SHA-256 digest of private access password — ZERO plaintext password stored in code or GitHub!
        private const string VaultPrefix = "iBOGY_Vault_2026:";
        private const string VaultExpectedHex = "01b91e25de254ababa0a40ec657f03fff0442debfbc4e5905409f16ac394eefd";
        public const string PrivateArchiveFileName = "Bogy_Private.7z";

        private readonly AppConfig _config;
        private readonly string _appDir;
        private readonly AppLogger _logger;
        private readonly bool _dark;
        private readonly bool _ar;
        private readonly Color _cCard;
        private readonly Color _cText;

        private readonly TextBox _txtPass;
        private readonly Button _btnShow;
        private readonly Button _btnUnlock;
        private readonly Button _btnCancel;
        private readonly Label _lblStatus;
        private readonly ProgressBar _bar;
        private bool _busy = false;
        private bool _showChars = false;

        public PrivateVaultDialog(AppConfig config, string appDir, AppLogger logger, Icon icon, bool darkMode, bool arabicMode)
        {
            _config = config;
            _appDir = appDir;
            _logger = logger;
            _dark = darkMode;
            _ar = arabicMode;

            if (icon != null) Icon = icon;
            Text = _ar ? "حزمة بوجي الخاصة — BOGY Private Pack" : "BOGY Private Pack — Protected Access";
            ClientSize = new Size(460, 238);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;

            Color cBg = _dark ? Color.FromArgb(20, 22, 28) : Color.FromArgb(247, 248, 251);
            Color cCard = _dark ? Color.FromArgb(28, 31, 39) : Color.White;
            Color cText = _dark ? Color.FromArgb(240, 242, 247) : Color.FromArgb(25, 28, 34);
            _cCard = cCard;
            _cText = cText;
            Color cMuted = _dark ? Color.FromArgb(170, 176, 190) : Color.FromArgb(95, 102, 116);
            Color cOrange = Color.FromArgb(255, 102, 0);

            BackColor = cBg;
            ForeColor = cText;
            Font = new Font("Segoe UI", 9.0f);

            Panel headerBar = new Panel { Location = new Point(0, 0), Size = new Size(460, 4), BackColor = cOrange };
            Controls.Add(headerBar);

            Label lblTitle = new Label
            {
                Text = _ar ? "أدخل كلمة المرور الخاصة قبل بدء التحميل:" : "Enter private password before downloading:",
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(18, 16),
                Size = new Size(424, 24),
                Font = new Font("Segoe UI Semibold", 10.2f, FontStyle.Bold),
                ForeColor = cOrange
            };
            Controls.Add(lblTitle);

            Label lblDesc = new Label
            {
                Text = _ar
                    ? "يتم التحقق من كلمة المرور أولاً قبل تنزيل الحزمة، وتظل الحزمة محمية بكلمة المرور على الجهاز حتى بعد اكتمال التنزيل."
                    : "Password is verified BEFORE downloading. The downloaded archive also stays password-protected on disk.",
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.TopLeft,
                Location = new Point(18, 44),
                Size = new Size(424, 38),
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = cMuted
            };
            Controls.Add(lblDesc);

            _txtPass = new TextBox
            {
                Location = new Point(18, 90),
                Size = new Size(340, 30),
                Font = new Font("Consolas", 11.5f, FontStyle.Bold),
                UseSystemPasswordChar = true,
                BackColor = cCard,
                ForeColor = cText,
                RightToLeft = RightToLeft.No
            };
            Controls.Add(_txtPass);

            _btnShow = new Button
            {
                Text = _ar ? "إظهار" : "Show",
                Location = new Point(366, 89),
                Size = new Size(76, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = _dark ? Color.FromArgb(46, 52, 66) : Color.FromArgb(226, 230, 238),
                ForeColor = cText,
                Font = new Font("Segoe UI Semibold", 8.4f),
                Cursor = Cursors.Hand
            };
            _btnShow.FlatAppearance.BorderSize = 0;
            AttachReadableDisabledPaint(_btnShow);
            _btnShow.Click += (s, e) =>
            {
                _showChars = !_showChars;
                _txtPass.UseSystemPasswordChar = !_showChars;
                _btnShow.Text = _showChars ? (_ar ? "إخفاء" : "Hide") : (_ar ? "إظهار" : "Show");
            };
            Controls.Add(_btnShow);

            _bar = new ProgressBar
            {
                Location = new Point(18, 132),
                Size = new Size(424, 10),
                Minimum = 0,
                Maximum = 100,
                Style = ProgressBarStyle.Continuous
            };
            Controls.Add(_bar);

            _lblStatus = new Label
            {
                Text = _ar ? "في انتظار كلمة المرور..." : "Waiting for password...",
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(18, 148),
                Size = new Size(424, 22),
                Font = new Font("Segoe UI", 8.4f),
                ForeColor = cMuted
            };
            Controls.Add(_lblStatus);

            _btnUnlock = new Button
            {
                Text = _ar ? "تأكيد وتنزيل الحزمة الخاصة" : "Verify & Download Private Pack",
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                Location = new Point(_ar ? 136 : 18, 184),
                Size = new Size(306, 36),
                FlatStyle = FlatStyle.Flat,
                BackColor = cOrange,
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9.2f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnUnlock.FlatAppearance.BorderSize = 0;
            AttachReadableDisabledPaint(_btnUnlock);
            _btnUnlock.Click += async (s, e) => await VerifyAndDownloadAsync();
            Controls.Add(_btnUnlock);

            _btnCancel = new Button
            {
                Text = _ar ? "إغلاق" : "Close",
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                Location = new Point(_ar ? 18 : 334, 184),
                Size = new Size(108, 36),
                FlatStyle = FlatStyle.Flat,
                BackColor = _dark ? Color.FromArgb(52, 57, 70) : Color.FromArgb(120, 126, 138),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9.0f),
                Cursor = Cursors.Hand
            };
            _btnCancel.FlatAppearance.BorderSize = 0;
            AttachReadableDisabledPaint(_btnCancel);
            _btnCancel.Click += (s, e) => { if (!_busy) Close(); };
            Controls.Add(_btnCancel);

            AcceptButton = _btnUnlock;
            CancelButton = _btnCancel;
            Shown += (s, e) => _txtPass.Focus();
        }

        private void AttachReadableDisabledPaint(Button b)
        {
            b.UseMnemonic = false;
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
        }

        public static bool VerifyPasswordHash(string candidate)
        {
            if (string.IsNullOrEmpty(candidate)) return false;
            try
            {
                byte[] input = Encoding.UTF8.GetBytes(VaultPrefix + candidate);
                byte[] derived;
                using (SHA256 sha = SHA256.Create())
                {
                    derived = sha.ComputeHash(input);
                }

                StringBuilder sb = new StringBuilder(64);
                for (int i = 0; i < derived.Length; i++) sb.Append(derived[i].ToString("x2"));
                string actualHex = sb.ToString();

                if (actualHex.Length != VaultExpectedHex.Length) return false;
                int diff = 0;
                for (int i = 0; i < actualHex.Length; i++)
                    diff |= actualHex[i] ^ VaultExpectedHex[i];
                return diff == 0;
            }
            catch { return false; }
        }

        private async Task VerifyAndDownloadAsync()
        {
            if (_busy) return;
            string entered = _txtPass.Text ?? "";

            if (!VerifyPasswordHash(entered))
            {
                _lblStatus.ForeColor = Color.FromArgb(220, 58, 58);
                _lblStatus.Text = _ar
                    ? "كلمة المرور غير صحيحة! لم يتم بدء التحميل."
                    : "Incorrect password! Download blocked.";
                _txtPass.SelectAll();
                _txtPass.Focus();
                return;
            }

            _busy = true;
            _btnUnlock.Enabled = false;
            _btnCancel.Enabled = false;
            _btnShow.Enabled = false;
            _txtPass.ReadOnly = true;
            _txtPass.BackColor = _cCard;
            _txtPass.ForeColor = _cText;
            _bar.Style = ProgressBarStyle.Marquee;
            _lblStatus.ForeColor = Color.FromArgb(255, 102, 0);

            try
            {
                string instDir = Path.Combine(_appDir, "Installers");
                Directory.CreateDirectory(instDir);
                string localVault = Path.Combine(instDir, PrivateArchiveFileName);
                string besideExeVault = Path.Combine(_appDir, PrivateArchiveFileName);

                if (File.Exists(besideExeVault) && !File.Exists(localVault))
                    localVault = besideExeVault;

                bool readyOnDisk = File.Exists(localVault) && new FileInfo(localVault).Length > 0;

                if (!readyOnDisk)
                {
                    _lblStatus.Text = _ar ? "تم التحقق — جاري فحص فولدر الدرايف..." : "Verified — indexing Google Drive folder...";
                    List<DriveFolderEntry> files = await OnlinePackageManager.ListPublicDriveFolderAsync(_config.InstallersDriveFolderUrl, _logger);
                    DriveFolderEntry vaultEntry = OnlinePackageManager.FindBestDriveFile(files, @"^(Bogy_Private|Private_Bogy).*\.7z$");

                    if (vaultEntry == null)
                    {
                        _bar.Style = ProgressBarStyle.Continuous;
                        _bar.Value = 0;
                        _lblStatus.ForeColor = Color.FromArgb(220, 110, 20);
                        _lblStatus.Text = _ar
                            ? "لم يتم العثور على Bogy_Private.7z على الدرايف بعد."
                            : "Bogy_Private.7z was not found in the Drive folder yet.";
                        MessageBox.Show(this,
                            _ar ? "تم قبول كلمة المرور، لكن ملف Bogy_Private.7z غير مرفوع في فولدر الدرايف حتى الآن.\r\n\r\nارفع ملف Bogy_Private.7z المشفر إلى فولدر الدرايف ثم اضغط هنا لتنزيله في أي وقت."
                                : "Password verified, but Bogy_Private.7z was not found in the Google Drive folder yet.\r\n\r\nUpload encrypted Bogy_Private.7z to your Drive folder first.",
                            Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    _lblStatus.Text = _ar
                        ? ("جاري تنزيل " + vaultEntry.FileName + " ...")
                        : ("Downloading " + vaultEntry.FileName + " ...");

                    bool dlOk = await OnlinePackageManager.DownloadFileAsync(vaultEntry.DownloadUrl, localVault, "", _logger, "BOGY Private Pack");
                    if (!dlOk || !File.Exists(localVault))
                    {
                        _bar.Style = ProgressBarStyle.Continuous;
                        _bar.Value = 0;
                        _lblStatus.ForeColor = Color.FromArgb(220, 58, 58);
                        _lblStatus.Text = _ar ? "تعذّر تنزيل الحزمة — تأكد من الاتصال بالإنترنت." : "Download failed — check internet connection.";
                        return;
                    }
                    if (_logger != null)
                        _logger.Ok("Downloaded password-protected BOGY Private Pack -> " + localVault);
                }
                else
                {
                    if (_logger != null)
                        _logger.Ok("Found local password-protected BOGY Private Pack -> " + localVault);
                }

                _bar.Style = ProgressBarStyle.Continuous;
                _bar.Value = 100;
                _lblStatus.ForeColor = Color.FromArgb(24, 142, 82);
                _lblStatus.Text = _ar
                    ? "الحزمة جاهزة ومحمية بكلمة المرور! جاري الفتح..."
                    : "Private Pack ready & still password-protected on disk! Opening...";

                OpenEncryptedArchiveInManager(localVault);
                DialogResult = DialogResult.OK;
                Close();
            }
            finally
            {
                _busy = false;
                if (!IsDisposed)
                {
                    _btnUnlock.Enabled = true;
                    _btnCancel.Enabled = true;
                    _btnShow.Enabled = true;
                    _txtPass.ReadOnly = false;
                }
            }
        }

        private static void OpenEncryptedArchiveInManager(string archivePath)
        {
            try { Process.Start("explorer.exe", "/select,\"" + archivePath + "\""); } catch { }
            try { Process.Start(new ProcessStartInfo(archivePath) { UseShellExecute = true }); } catch { }
        }
    }
}
