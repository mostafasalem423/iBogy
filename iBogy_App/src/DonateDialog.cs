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
        private readonly Image _imgVf;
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
            Color orange  = Color.FromArgb(255, 102, 0);
            Color vfRed   = Color.FromArgb(214, 28, 36);
            Color vfTitle = darkMode ? Color.FromArgb(255, 92, 98) : vfRed;
            Color ipPurp  = Color.FromArgb(108, 48, 182);
            Color ipTitle = darkMode ? Color.FromArgb(182, 136, 255) : ipPurp;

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
                Text = _ar ? "دعم اختياري بالكامل  |  امسح الرمز بكاميرا الهاتف أو انسخ الرقم مباشرة"
                           : "Completely optional support  |  Scan the QR code with your phone or copy the details below",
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
                    ? "الدعم اختياري تماماً؛ أي مساهمة بسيطة — حتى لو جنيه أو خمسة جنيه — هي مجرد تقدير للمجهود وتشجيع للاستمرار وتطوير مميزات جديدة."
                    : "Support is completely optional; any small contribution — even 1 or 5 EGP — is simply a gesture of appreciation that encourages ongoing updates and new features.",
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

            // ---- Side-by-Side Payment Cards (Vodafone Cash + InstaPay) ----
            int cardY = 192;
            int cardW = 316;
            int cardH = 352;
            int gap = 16;

            // === CARD 1 (LEFT): VODAFONE CASH ===
            Panel vfCard = BuildPaymentCard(18, cardY, cardW, cardH, card, border, vfRed, vfTitle, _ar ? "فودافون كاش" : "Vodafone Cash", _ar);
            Controls.Add(vfCard);

            Panel vfQrFrame = new Panel { Location = new Point((cardW - 170) / 2, 38), Size = new Size(170, 170), BackColor = Color.White };
            vfQrFrame.Paint += (s, e) => { using (Pen p = new Pen(border, 1)) e.Graphics.DrawRectangle(p, 0, 0, vfQrFrame.Width - 1, vfQrFrame.Height - 1); };
            _imgVf = LoadResImage("qr_vfcash.png");
            PictureBox picVf = new PictureBox { Location = new Point(5, 5), Size = new Size(160, 160), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White, Image = _imgVf };
            vfQrFrame.Controls.Add(picVf);
            vfCard.Controls.Add(vfQrFrame);

            string cleanVf = (cfg.VodafoneCashNumber ?? "01063185078").Replace(" ", "").Replace("-", "").Replace("+2", "");
            if (cleanVf.StartsWith("20") && cleanVf.Length == 12) cleanVf = cleanVf.Substring(1);
            string[] enParts = SplitEgyptianMobile(cleanVf, false);
            string[] arParts = SplitEgyptianMobile(cleanVf, true);

            Panel vfNumBox = new Panel { Location = new Point(14, 216), Size = new Size(cardW - 28, 66), BackColor = subBox };
            Color enNumCol = darkMode ? Color.FromArgb(255, 224, 150) : Color.FromArgb(185, 20, 28);
            vfNumBox.Paint += (s, e) =>
            {
                using (Pen p = new Pen(border, 1)) e.Graphics.DrawRectangle(p, 0, 0, vfNumBox.Width - 1, vfNumBox.Height - 1);
                TextFormatFlags tf = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                using (Font fEn = new Font("Consolas", 13.8f, FontStyle.Bold))
                using (Font fAr = new Font("Tahoma", 13.5f, FontStyle.Bold))
                using (Font fDash = new Font("Consolas", 12.0f, FontStyle.Bold))
                {
                    if (enParts.Length == 3 && arParts.Length == 3)
                    {
                        int w = vfNumBox.Width;
                        int x1 = 18, w1 = 74;
                        int d1 = x1 + w1, dw = 18;
                        int x2 = d1 + dw, w2 = 58;
                        int d2 = x2 + w2;
                        int x3 = d2 + dw, w3 = 74;
                        int padLeft = Math.Max(4, (w - (x3 + w3 - x1)) / 2 - x1);
                        x1 += padLeft; d1 += padLeft; x2 += padLeft; d2 += padLeft; x3 += padLeft;

                        TextRenderer.DrawText(e.Graphics, enParts[0], fEn, new Rectangle(x1, 5, w1, 26), enNumCol, tf);
                        TextRenderer.DrawText(e.Graphics, "-",        fDash, new Rectangle(d1, 5, dw, 26), muted, tf);
                        TextRenderer.DrawText(e.Graphics, enParts[1], fEn, new Rectangle(x2, 5, w2, 26), enNumCol, tf);
                        TextRenderer.DrawText(e.Graphics, "-",        fDash, new Rectangle(d2, 5, dw, 26), muted, tf);
                        TextRenderer.DrawText(e.Graphics, enParts[2], fEn, new Rectangle(x3, 5, w3, 26), enNumCol, tf);

                        TextRenderer.DrawText(e.Graphics, arParts[0], fAr, new Rectangle(x1, 34, w1, 26), txt, tf);
                        TextRenderer.DrawText(e.Graphics, "-",        fDash, new Rectangle(d1, 34, dw, 26), muted, tf);
                        TextRenderer.DrawText(e.Graphics, arParts[1], fAr, new Rectangle(x2, 34, w2, 26), txt, tf);
                        TextRenderer.DrawText(e.Graphics, "-",        fDash, new Rectangle(d2, 34, dw, 26), muted, tf);
                        TextRenderer.DrawText(e.Graphics, arParts[2], fAr, new Rectangle(x3, 34, w3, 26), txt, tf);
                    }
                    else
                    {
                        TextRenderer.DrawText(e.Graphics, cleanVf, fEn, new Rectangle(4, 5, vfNumBox.Width - 8, 26), enNumCol, tf);
                        TextRenderer.DrawText(e.Graphics, ToArabicIndicDigits(cleanVf), fAr, new Rectangle(4, 34, vfNumBox.Width - 8, 26), txt, tf);
                    }
                }
            };
            vfCard.Controls.Add(vfNumBox);

            Button btnVfCopy = MakeCardBtn(_ar ? "نسخ رقم المحفظة" : "Copy Wallet Number", 14, 290, cardW - 28, 27, vfRed, 8.8f, _ar);
            btnVfCopy.Click += (s, e) => CopyWithToast(cleanVf, _ar ? "رقم فودافون كاش" : "Vodafone Cash number");
            vfCard.Controls.Add(btnVfCopy);

            Button btnVfLink = MakeCardBtn(_ar ? "فتح رابط فودافون كاش السريع" : "Open Vodafone Cash Quick Link", 14, 321, cardW - 28, 25, darkMode ? Color.FromArgb(62, 66, 80) : Color.FromArgb(72, 78, 92), 8.3f, _ar);
            btnVfLink.Click += (s, e) => OpenUrlSafe(cfg.VodafoneCashUrl);
            vfCard.Controls.Add(btnVfLink);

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
                try { if (_imgVf != null) _imgVf.Dispose(); } catch { }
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

        private static string[] SplitEgyptianMobile(string digits, bool arabicIndic)
        {
            string d = arabicIndic ? ToArabicIndicDigits(digits) : digits;
            if (d.Length == 11)
                return new string[] { d.Substring(0, 4), d.Substring(4, 3), d.Substring(7, 4) };
            return new string[] { d };
        }

        private static string ToArabicIndicDigits(string input)
        {
            StringBuilder sb = new StringBuilder(input.Length);
            for (int i = 0; i < input.Length; i++)
            {
                char ch = input[i];
                if (ch >= '0' && ch <= '9') sb.Append((char)('\u0660' + (ch - '0')));
                else sb.Append(ch);
            }
            return sb.ToString();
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
