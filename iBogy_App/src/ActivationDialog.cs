using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace iBogy
{
    public class ActivationDialog : Form
    {
        public ActivationDialog(AppConfig config, bool isActivated, Icon icon, bool darkMode, bool arabicMode)
            : this(config, isActivated, icon, darkMode, arabicMode, false)
        {
        }

        public ActivationDialog(AppConfig config, bool isActivated, Icon icon, bool darkMode, bool arabicMode, bool isExitPrompt)
        {
            bool ar = arabicMode;
            Color cOrange   = Color.FromArgb(255, 102, 0);
            Color cWhatsApp = Color.FromArgb(30, 158, 82);
            Color cBlue     = Color.FromArgb(0, 120, 212);
            Color cGreen    = Color.FromArgb(24, 142, 82);
            Color cAmber    = Color.FromArgb(204, 102, 0);

            Color cBg     = darkMode ? Color.FromArgb(20, 21, 26) : Color.FromArgb(246, 247, 250);
            Color cHeader = darkMode ? Color.FromArgb(26, 28, 35) : Color.White;
            Color cCard   = darkMode ? Color.FromArgb(31, 33, 41) : Color.White;
            Color cBorder = darkMode ? Color.FromArgb(52, 56, 70) : Color.FromArgb(222, 226, 235);
            Color cText   = darkMode ? Color.FromArgb(240, 242, 246) : Color.FromArgb(26, 29, 36);
            Color cMuted  = darkMode ? Color.FromArgb(164, 170, 186) : Color.FromArgb(95, 103, 120);
            Color cStrip  = darkMode ? Color.FromArgb(22, 24, 30) : Color.FromArgb(242, 245, 249);
            Color cSlate  = darkMode ? Color.FromArgb(56, 60, 74) : Color.FromArgb(72, 78, 92);

            Color accent = isActivated ? cGreen : cAmber;
            string waUrl = (config != null && !string.IsNullOrWhiteSpace(config.WhatsAppActivationUrl))
                ? config.WhatsAppActivationUrl
                : "https://wa.me/201063185078";

            Text = ar ? "تفعيل الويندوز والترخيص الرقمي الأصلي" : "Windows Activation & Genuine Digital License";
            ClientSize = new Size(592, 412);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = cBg;
            ForeColor = cText;
            Font = new Font("Segoe UI", 9.0f);
            if (icon != null) Icon = icon;

            // Header
            Panel hdr = new Panel { Location = new Point(0, 0), Size = new Size(592, 62), BackColor = cHeader };
            hdr.Paint += (s, e) =>
            {
                using (SolidBrush br = new SolidBrush(accent))
                    e.Graphics.FillRectangle(br, 0, hdr.Height - 3, hdr.Width, 3);
            };
            Controls.Add(hdr);

            hdr.Controls.Add(new Label
            {
                Text = ar
                    ? (isActivated ? "حالة الويندوز: النسخة مفعّلة حالياً على هذا الجهاز"
                                   : (isExitPrompt ? "قبل الإغلاق: نسخة الويندوز غير مفعّلة على هذا الجهاز"
                                                   : "تنبيه: نسخة الويندوز غير مفعّلة حالياً على هذا الجهاز"))
                    : (isActivated ? "Windows Status: Activated on this PC"
                                   : (isExitPrompt ? "Before Closing: Windows Is Not Activated on This PC"
                                                   : "Notice: Windows is Currently Not Activated on this PC")),
                UseMnemonic = false,
                RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 8),
                Size = new Size(560, 24),
                Font = new Font("Segoe UI Semibold", 11.0f),
                ForeColor = accent
            });

            hdr.Controls.Add(new Label
            {
                Text = ar
                    ? (isActivated ? "تفعيل أصلي آمن مرتبط بالماذربورد وحساب مايكروسوفت بدون أي برامج تفعيل ضارة"
                                   : "تقدر تتأكد بنفسك من إعدادات الويندوز الرسمية بالضغط على الزرار الأزرق بالأسفل")
                    : (isActivated ? "Official genuine digital license linked to your Motherboard & Microsoft Account"
                                   : "Click the blue button below to verify your activation status directly inside Windows Settings"),
                UseMnemonic = false,
                RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 35),
                Size = new Size(560, 18),
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = cMuted
            });

            // Main Explanation Card
            Panel card = new Panel { Location = new Point(16, 72), Size = new Size(560, 232), BackColor = cCard };
            card.Paint += (s, e) =>
            {
                using (Pen p = new Pen(cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                using (SolidBrush br = new SolidBrush(cOrange)) e.Graphics.FillRectangle(br, ar ? (card.Width - 4) : 0, 0, 4, card.Height);
            };
            Controls.Add(card);

            string body = ar
                ? "لأن الدفع بالدولار للشراء المباشر من الإنترنت غير متاح للجميع في مصر، يمكنك الحصول على تفعيل ويندوز أصلي بسهولة عبر واتساب:\r\n\r\n" +
                  "• ترخيص رقمي أصلي يرتبط باللوحة الأم للجهاز بشكل دائم، ولو عملت نسخة ويندوز جديدة في أي وقت مستقبلاً سيفتح الويندوز متفعّلاً تلقائياً!\r\n" +
                  "• يرتبط أيضاً بحساب مايكروسوفت الخاص بك بمجرد تسجيل الدخول على الجهاز.\r\n" +
                  "• تفعيل رسمي وآمن تماماً بدون أي كراكات أو أدوات تفعيل بها فيروسات، ومع عمل جميع تحديثات الويندوز بشكل طبيعي."
                : "Because international USD cards are not easily available for everyone in Egypt, you can get a 100% genuine Windows license directly via WhatsApp:\r\n\r\n" +
                  "- Genuine Original Digital License permanently tied to your PC Motherboard: even if you format and reinstall Windows anytime in the future, it activates automatically!\r\n" +
                  "- Also links to your Microsoft Account whenever you sign in.\r\n" +
                  "- 100% official & virus-free: zero cracks, zero risk to your files, and full official Windows Updates.";

            card.Controls.Add(new Label
            {
                Text = body,
                UseMnemonic = false,
                RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.TopLeft,
                Location = new Point(ar ? 12 : 16, 12),
                Size = new Size(532, 168),
                Font = new Font("Segoe UI", 8.9f),
                ForeColor = cText
            });

            // Isolated pure-LTR WhatsApp link strip
            Label lblWaStrip = new Label
            {
                Text = waUrl,
                UseMnemonic = false,
                RightToLeft = RightToLeft.No,
                TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(16, 188),
                Size = new Size(528, 30),
                Font = new Font("Consolas", 9.6f, FontStyle.Bold),
                ForeColor = cWhatsApp,
                BackColor = cStrip,
                Cursor = Cursors.Hand
            };
            lblWaStrip.Click += (s, e) => OpenUrlSafe(waUrl);
            card.Controls.Add(lblWaStrip);

            // Buttons
            Button btnWa = MakeBtn(
                ar ? "تواصل واتساب للحصول على التفعيل الأصلي" : "Contact via WhatsApp for Genuine Digital License",
                16, 316, 560, 38, cWhatsApp, 9.6f, ar);
            btnWa.Click += (s, e) => OpenUrlSafe(waUrl);
            Controls.Add(btnWa);

            Button btnWinAct = MakeBtn(
                ar ? "تأكد بنفسك: فتح شاشة تفعيل الويندوز في الإعدادات" : "Verify in Official Windows Activation Settings",
                ar ? 148 : 16, 362, 428, 34, cBlue, 8.9f, ar);
            btnWinAct.Click += (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo("ms-settings:activation") { UseShellExecute = true }); } catch { }
            };
            Controls.Add(btnWinAct);

            Button btnClose = MakeBtn(
                ar ? (isExitPrompt ? "إغلاق البرنامج" : "إغلاق") : (isExitPrompt ? "Exit Program" : "Close"),
                ar ? 16 : 454, 362, 122, 34, cSlate, 8.9f, ar);
            btnClose.Click += (s, e) => Close();
            Controls.Add(btnClose);
            CancelButton = btnClose;
        }

        private static Button MakeBtn(string txt, int x, int y, int w, int h, Color back, float pt, bool rtl)
        {
            Button b = new Button
            {
                Text = txt,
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

        private static void OpenUrlSafe(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }
    }
}
