using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace iBogy
{
    public class DonateDialog : Form
    {
        private readonly bool _ar;
        private readonly Image _imgKofi;
        private readonly Image _imgIp;
        private Timer _autoCloseTimer;
        private Label _lblBottom;
        private Button _btnClose;
        private int _remainingMs = 0;
        private bool _userInteracted = false;

        public DonateDialog(AppConfig cfg, Icon appIcon, bool darkMode, bool arabicMode, int autoCloseSeconds = 0)
        {
            cfg = cfg ?? new AppConfig();
            _ar = arabicMode;
            Color bg      = darkMode ? Color.FromArgb(20, 21, 26) : Color.FromArgb(246, 247, 250);
            Color card    = darkMode ? Color.FromArgb(30, 32, 39) : Color.White;
            Color subBox  = darkMode ? Color.FromArgb(22, 24, 30) : Color.FromArgb(248, 249, 252);
            Color txt     = darkMode ? Color.FromArgb(242, 244, 248) : Color.FromArgb(24, 27, 34);
            Color muted   = darkMode ? Color.FromArgb(166, 174, 190) : Color.FromArgb(90, 98, 114);
            Color border  = darkMode ? Color.FromArgb(52, 56, 68) : Color.FromArgb(222, 226, 235);
            Color orange    = Color.FromArgb(255, 102, 0);
            Color kofiBar   = Color.FromArgb(41, 171, 224);
            Color kofiBtn   = Color.FromArgb(14, 125, 176);
            Color kofiTitle = darkMode ? Color.FromArgb(98, 204, 248) : Color.FromArgb(11, 114, 162);
            Color ipPurp    = Color.FromArgb(108, 48, 182);
            Color ipTitle   = darkMode ? Color.FromArgb(182, 136, 255) : ipPurp;

            const int formW = 684;
            Text = _ar ? "ادعم تطوير البرنامج — مجاني للأبد" : "Support iBOGY - Free Forever";
            ClientSize = new Size(formW, 594);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = bg;
            ForeColor = txt;
            Font = new Font("Segoe UI", 9.0f);
            if (appIcon != null) Icon = appIcon;

            // ---- Top Header ----
            Panel header = new Panel { Location = new Point(0, 0), Size = new Size(formW, 64), BackColor = darkMode ? Color.FromArgb(24, 25, 31) : Color.White };
            header.Paint += (s, e) =>
            {
                using (SolidBrush br = new SolidBrush(orange))
                    e.Graphics.FillRectangle(br, 0, header.Height - 3, header.Width, 3);
            };
            Controls.Add(header);

            header.Controls.Add(new Label
            {
                Text = _ar ? "ادعم تطوير البرنامج  |  مجاني بالكامل للأبد" : "Support iBOGY Development  |  100% Free Forever",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(18, 7),
                Size = new Size(formW - 36, 27),
                Font = new Font("Segoe UI Semibold", 12.5f),
                ForeColor = orange
            });
            header.Controls.Add(new Label
            {
                Text = _ar ? "دعم اختياري بالكامل  |  امسح الرمز بكاميرا الهاتف أو افتح رابط الدعم مباشرة"
                           : "Completely optional support  |  Scan the QR code with your phone or open the support link below",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(18, 36),
                Size = new Size(formW - 36, 20),
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = muted
            });

            // ---- Heartfelt Message Card ----
            Panel msgCard = new Panel { Location = new Point(18, 74), Size = new Size(formW - 36, 108), BackColor = card };
            msgCard.Paint += (s, e) =>
            {
                using (Pen p = new Pen(border, 1)) e.Graphics.DrawRectangle(p, 0, 0, msgCard.Width - 1, msgCard.Height - 1);
                using (SolidBrush br = new SolidBrush(orange))
                    e.Graphics.FillRectangle(br, _ar ? (msgCard.Width - 4) : 0, 0, 4, msgCard.Height);
            };
            Controls.Add(msgCard);

            int msgX = _ar ? 12 : 16;
            int msgW = msgCard.Width - 28;

            msgCard.Controls.Add(new Label
            {
                Text = _ar
                    ? "البرنامج هيفضل مجاني بالكامل للأبد، بدون إعلانات وبدون أي مميزات مدفوعة."
                    : "iBOGY will remain 100% free forever — with zero ads and no paid features.",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(msgX, 8),
                Size = new Size(msgW, 22),
                Font = new Font("Segoe UI Semibold", 9.3f),
                ForeColor = txt
            });

            msgCard.Controls.Add(new Label
            {
                Text = _ar
                    ? "الدعم اختياري تماماً؛ أي مساهمة بسيطة — عبر Ko-fi من أي مكان أو إنستاباي داخل مصر — هي تقدير للمجهود وتشجيع للاستمرار وتطوير مميزات جديدة."
                    : "Support is completely optional; any small contribution — via Ko-fi worldwide or InstaPay in Egypt — is a gesture of appreciation that encourages ongoing updates.",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.TopLeft,
                Location = new Point(msgX, 34),
                Size = new Size(msgW, 42),
                Font = new Font("Segoe UI", 9.0f),
                ForeColor = txt
            });

            msgCard.Controls.Add(new Label
            {
                Text = _ar
                    ? "جميع البرامج وملفات التشغيل داخل الأداة يتم تحميلها وتثبيتها من مصادرها المعتمدة."
                    : "All supported apps and runtimes are installed from their official or designated sources.",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(msgX, 80),
                Size = new Size(msgW, 20),
                Font = new Font("Segoe UI Semibold", 8.5f),
                ForeColor = muted
            });

            // ---- Side-by-Side Payment Cards (Ko-fi + InstaPay) ----
            int cardY = 192;
            int cardW = 316;
            int cardH = 352;
            int gap = 16;

            // === CARD 1 (LEFT): KO-FI ===
            Panel kofiCard = BuildPaymentCard(18, cardY, cardW, cardH, card, border, kofiBar, kofiTitle, _ar ? "Ko-fi (دعم عالمي)" : "Ko-fi (Global Support)", _ar);
            Controls.Add(kofiCard);

            Panel kofiQrFrame = new Panel { Location = new Point((cardW - 170) / 2, 38), Size = new Size(170, 170), BackColor = Color.White };
            kofiQrFrame.Paint += (s, e) => { using (Pen p = new Pen(border, 1)) e.Graphics.DrawRectangle(p, 0, 0, kofiQrFrame.Width - 1, kofiQrFrame.Height - 1); };
            _imgKofi = LoadResImage("qr_kofi.png");
            PictureBox picKofi = new PictureBox { Location = new Point(5, 5), Size = new Size(160, 160), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White, Image = _imgKofi };
            kofiQrFrame.Controls.Add(picKofi);
            kofiCard.Controls.Add(kofiQrFrame);

            string kofiUrl = string.IsNullOrWhiteSpace(cfg.KoFiUrl) ? "https://ko-fi.com/bogystation" : cfg.KoFiUrl.Trim();
            string kofiDisplay = kofiUrl;
            if (kofiDisplay.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) kofiDisplay = kofiDisplay.Substring(8);
            else if (kofiDisplay.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) kofiDisplay = kofiDisplay.Substring(7);
            kofiDisplay = kofiDisplay.TrimEnd('/');

            Panel kofiBox = new Panel { Location = new Point(14, 216), Size = new Size(cardW - 28, 66), BackColor = subBox };
            kofiBox.Paint += (s, e) => { using (Pen p = new Pen(border, 1)) e.Graphics.DrawRectangle(p, 0, 0, kofiBox.Width - 1, kofiBox.Height - 1); };
            kofiCard.Controls.Add(kofiBox);

            kofiBox.Controls.Add(new Label
            {
                Text = kofiDisplay,
                UseMnemonic = false,
                RightToLeft = RightToLeft.No,
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(4, 7),
                Size = new Size(kofiBox.Width - 8, 28),
                Font = new Font("Consolas", 11.2f, FontStyle.Bold),
                ForeColor = darkMode ? Color.FromArgb(130, 216, 255) : Color.FromArgb(11, 114, 162)
            });
            kofiBox.Controls.Add(new Label
            {
                Text = _ar ? "امسح الرمز أو ادعم عبر PayPal أو البطاقة" : "Scan QR code or support via PayPal / Card",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(4, 38),
                Size = new Size(kofiBox.Width - 8, 22),
                Font = new Font("Segoe UI", 8.1f),
                ForeColor = muted
            });

            Button btnKofiOpen = MakeCardBtn(_ar ? "فتح صفحة الدعم على Ko-fi" : "Open Ko-fi Support Page", 14, 290, cardW - 28, 27, kofiBtn, 8.8f, _ar);
            btnKofiOpen.Click += (s, e) => OpenUrlSafe(kofiUrl);
            kofiCard.Controls.Add(btnKofiOpen);

            Button btnKofiCopy = MakeCardBtn(_ar ? "نسخ رابط Ko-fi" : "Copy Ko-fi Link", 14, 321, cardW - 28, 25, darkMode ? Color.FromArgb(62, 66, 80) : Color.FromArgb(72, 78, 92), 8.3f, _ar);
            btnKofiCopy.Click += (s, e) => CopyWithToast(kofiUrl, _ar ? "رابط Ko-fi" : "Ko-fi link");
            kofiCard.Controls.Add(btnKofiCopy);

            // === CARD 2 (RIGHT): INSTAPAY ===
            Panel ipCard = BuildPaymentCard(18 + cardW + gap, cardY, cardW, cardH, card, border, ipPurp, ipTitle, _ar ? "إنستاباي" : "InstaPay", _ar);
            Controls.Add(ipCard);

            Panel ipQrFrame = new Panel { Location = new Point((cardW - 170) / 2, 38), Size = new Size(170, 170), BackColor = Color.White };
            ipQrFrame.Paint += (s, e) => { using (Pen p = new Pen(border, 1)) e.Graphics.DrawRectangle(p, 0, 0, ipQrFrame.Width - 1, ipQrFrame.Height - 1); };
            _imgIp = LoadResImage("qr_instapay.png");
            PictureBox picIp = new PictureBox { Location = new Point(5, 5), Size = new Size(160, 160), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White, Image = _imgIp };
            ipQrFrame.Controls.Add(picIp);
            ipCard.Controls.Add(ipQrFrame);

            string ipHandle = string.IsNullOrWhiteSpace(cfg.InstaPayHandle) ? "mostafasalem423@instapay" : cfg.InstaPayHandle.Trim();

            Panel ipBox = new Panel { Location = new Point(14, 216), Size = new Size(cardW - 28, 66), BackColor = subBox };
            ipBox.Paint += (s, e) => { using (Pen p = new Pen(border, 1)) e.Graphics.DrawRectangle(p, 0, 0, ipBox.Width - 1, ipBox.Height - 1); };
            ipCard.Controls.Add(ipBox);

            ipBox.Controls.Add(new Label
            {
                Text = ipHandle,
                UseMnemonic = false,
                RightToLeft = RightToLeft.No,
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(4, 7),
                Size = new Size(ipBox.Width - 8, 28),
                Font = new Font("Consolas", 11.2f, FontStyle.Bold),
                ForeColor = darkMode ? Color.FromArgb(198, 165, 255) : Color.FromArgb(96, 40, 168)
            });
            ipBox.Controls.Add(new Label
            {
                Text = _ar ? "امسح الرمز بكاميرا التطبيق أو انسخ الحساب" : "Scan the QR code in InstaPay app or copy handle",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(4, 38),
                Size = new Size(ipBox.Width - 8, 22),
                Font = new Font("Segoe UI", 8.1f),
                ForeColor = muted
            });

            Button btnIpCopy = MakeCardBtn(_ar ? "نسخ حساب التحويل" : "Copy InstaPay Handle", 14, 290, cardW - 28, 27, ipPurp, 8.8f, _ar);
            btnIpCopy.Click += (s, e) => CopyWithToast(ipHandle, _ar ? "حساب إنستاباي" : "InstaPay handle");
            ipCard.Controls.Add(btnIpCopy);

            Button btnIpLink = MakeCardBtn(_ar ? "فتح رابط إنستاباي المباشر" : "Open InstaPay Direct Link", 14, 321, cardW - 28, 25, darkMode ? Color.FromArgb(62, 66, 80) : Color.FromArgb(72, 78, 92), 8.3f, _ar);
            btnIpLink.Click += (s, e) => OpenUrlSafe(cfg.InstaPayUrl);
            ipCard.Controls.Add(btnIpLink);

            // ---- Bottom Bar ----
            int bottomY = cardY + cardH + 14;
            _lblBottom = new Label
            {
                Text = _ar ? "شكراً من القلب لكل شخص بيدعم أو بيدعي لنا  |  البرنامج هيفضل مجاني للأبد"
                           : "Thank you from the heart for supporting iBOGY  |  Free Forever",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(_ar ? 152 : 18, bottomY + 4),
                Size = new Size(formW - 170, 24),
                Font = new Font("Segoe UI Semibold", 8.5f),
                ForeColor = muted
            };
            Controls.Add(_lblBottom);

            _btnClose = MakeCardBtn(_ar ? "إغلاق" : "Close", _ar ? 18 : (formW - 142), bottomY, 124, 32, orange, 9.0f, _ar);
            _btnClose.Click += (s, e) => Close();
            Controls.Add(_btnClose);
            CancelButton = _btnClose;

            ClientSize = new Size(formW, bottomY + 46);

            if (autoCloseSeconds > 0)
            {
                int initialMs = autoCloseSeconds * 1000;
                _remainingMs = initialMs;
                UpdateAutoCloseUi(false);

                _autoCloseTimer = new Timer { Interval = 100 };
                _autoCloseTimer.Tick += (s, e) =>
                {
                    if (IsDisposed || !Visible) return;
                    if (_userInteracted)
                    {
                        _autoCloseTimer.Stop();
                        UpdateAutoCloseUi(true);
                        return;
                    }

                    bool cursorInside = Bounds.Contains(Cursor.Position);
                    if (cursorInside)
                    {
                        _remainingMs = initialMs;
                        UpdateAutoCloseUi(true);
                        return;
                    }

                    _remainingMs -= 100;
                    if (_remainingMs <= 0)
                    {
                        _autoCloseTimer.Stop();
                        try { Close(); } catch { }
                        return;
                    }

                    UpdateAutoCloseUi(false);
                };
                Shown += (s, e) => { try { if (_autoCloseTimer != null) _autoCloseTimer.Start(); } catch { } };
                FormClosing += (s, e) => { try { if (_autoCloseTimer != null) _autoCloseTimer.Stop(); } catch { } };
            }
        }

        private void UpdateAutoCloseUi(bool paused)
        {
            if (_btnClose == null || _lblBottom == null || IsDisposed) return;
            int sec = Math.Max(1, (int)Math.Ceiling(_remainingMs / 1000.0));
            if (paused)
            {
                _btnClose.Text = _ar ? "إغلاق الآن" : "Close Now";
                _lblBottom.Text = _ar
                    ? "العداد متوقف أثناء وجود الماوس هنا  |  شكراً من القلب لدعمك"
                    : "Auto-close paused while cursor is on window  |  Thank you for supporting iBOGY";
            }
            else
            {
                _btnClose.Text = _ar ? string.Format("إغلاق ({0})", sec) : string.Format("Close ({0}s)", sec);
                _lblBottom.Text = _ar
                    ? string.Format("شكراً لاستخدامك iBOGY  |  سيغلق تلقائياً خلال {0} ثوانٍ (قف بالماوس هنا للتوقف)", sec)
                    : string.Format("Thank you for using iBOGY  |  Closing in {0}s (move cursor here to pause)", sec);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (_autoCloseTimer != null) { _autoCloseTimer.Stop(); _autoCloseTimer.Dispose(); } } catch { }
                try { if (_imgKofi != null) _imgKofi.Dispose(); } catch { }
                try { if (_imgIp != null) _imgIp.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        private static Panel BuildPaymentCard(int x, int y, int w, int h, Color bg, Color border, Color barAccent, Color titleColor, string title, bool rtl)
        {
            Panel p = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = bg };
            p.Paint += (s, e) =>
            {
                using (Pen pen = new Pen(border, 1)) e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                using (SolidBrush br = new SolidBrush(barAccent)) e.Graphics.FillRectangle(br, 0, 0, p.Width, 4);
            };
            p.Controls.Add(new Label
            {
                Text = title,
                UseMnemonic = false,
                RightToLeft = rtl ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(8, 10),
                Size = new Size(w - 16, 24),
                Font = new Font("Segoe UI Semibold", 10.6f),
                ForeColor = titleColor
            });
            return p;
        }

        private static Button MakeCardBtn(string text, int x, int y, int w, int h, Color back, float pt, bool rtl)
        {
            Button b = new Button
            {
                Text = text,
                UseMnemonic = false,
                RightToLeft = rtl ? RightToLeft.Yes : RightToLeft.No,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = back,
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", pt),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        private static Image LoadResImage(string resName)
        {
            try
            {
                using (Stream st = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
                {
                    if (st != null)
                    {
                        using (Image tmp = Image.FromStream(st))
                            return new Bitmap(tmp);
                    }
                }
            }
            catch { }
            return null;
        }

        private void CopyWithToast(string val, string label)
        {
            _userInteracted = true;
            UpdateAutoCloseUi(true);
            try
            {
                Clipboard.SetText(val);
                if (_ar)
                    MessageBox.Show("تم نسخ " + label + " بنجاح!\r\n\r\n" + val + "\r\n\r\nشكراً لدعمك وتشجيعك!", "تم النسخ", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                else
                    MessageBox.Show("Copied " + label + " to clipboard:\r\n\r\n" + val + "\r\n\r\nThank you for supporting iBOGY!", AppConfig.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch { }
        }

        private void OpenUrlSafe(string url)
        {
            _userInteracted = true;
            UpdateAutoCloseUi(true);
            if (string.IsNullOrWhiteSpace(url)) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch
            {
                if (_ar)
                    MessageBox.Show("تعذّر فتح الرابط في المتصفح.", "تنبيه", MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                else
                    MessageBox.Show("Could not open link in browser.", AppConfig.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
