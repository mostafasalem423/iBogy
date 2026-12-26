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
            Color cOrange = Color.FromArgb(255, 102, 0);
            Color cBlue   = Color.FromArgb(0, 120, 212);
            Color cGreen  = Color.FromArgb(24, 142, 82);
            Color cAmber  = Color.FromArgb(204, 102, 0);

            Color cBg     = darkMode ? Color.FromArgb(20, 21, 26) : Color.FromArgb(246, 247, 250);
            Color cHeader = darkMode ? Color.FromArgb(26, 28, 35) : Color.White;
            Color cCard   = darkMode ? Color.FromArgb(31, 33, 41) : Color.White;
            Color cBorder = darkMode ? Color.FromArgb(52, 56, 70) : Color.FromArgb(222, 226, 235);
            Color cText   = darkMode ? Color.FromArgb(240, 242, 246) : Color.FromArgb(26, 29, 36);
            Color cMuted  = darkMode ? Color.FromArgb(164, 170, 186) : Color.FromArgb(95, 103, 120);
            Color cSlate  = darkMode ? Color.FromArgb(56, 60, 74) : Color.FromArgb(72, 78, 92);

            Color accent = isActivated ? cGreen : cAmber;

            Text = ar ? "تفعيل الويندوز والترخيص الرقمي الأصلي" : "Windows Activation & Genuine Digital License";
            ClientSize = new Size(592, 336);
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
                                   : (isExitPrompt ? "حالة الويندوز: النسخة غير مفعّلة على هذا الجهاز"
                                                   : "تنبيه: نسخة الويندوز غير مفعّلة حالياً على هذا الجهاز"))
                    : (isActivated ? "Windows Status: Activated on this PC"
                                   : (isExitPrompt ? "Windows Status: Not Activated on This PC"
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
                    ? (isActivated ? "ترخيص رقمي رسمي مرتبط باللوحة الأم وحساب مايكروسوفت بدون أي أدوات ضارة"
                                   : "اضغط الزر الأزرق بالأسفل للتحقق من الحالة أو تفعيل نسختك من إعدادات الويندوز الرسمية")
                    : (isActivated ? "Official digital license linked to your Motherboard & Microsoft Account"
                                   : "Click the blue button below to verify status or activate inside official Windows Settings"),
                UseMnemonic = false,
                RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 35),
                Size = new Size(560, 18),
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = cMuted
            });

            // Main Explanation Card
            Panel card = new Panel { Location = new Point(16, 72), Size = new Size(560, 204), BackColor = cCard };
            card.Paint += (s, e) =>
            {
                using (Pen p = new Pen(cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                using (SolidBrush br = new SolidBrush(cOrange)) e.Graphics.FillRectangle(br, ar ? (card.Width - 4) : 0, 0, 4, card.Height);
            };
            Controls.Add(card);

            string body = ar
                ? "إرشادات هامة حول تفعيل الويندوز الأصلي:\r\n\r\n" +
                  "• الترخيص الرقمي الأصلي يرتبط باللوحة الأم للجهاز وبحساب مايكروسوفت الخاص بك، ولو أعدت تثبيت الويندوز مستقبلاً سيتفعّل تلقائياً.\r\n" +
                  "• تجنّب أدوات الكراك والتفعيل غير الرسمية (KMS / Activators)، لأنها غالباً تحتوي على فيروسات وتعطّل الحماية وتخرّب تحديثات الويندوز.\r\n" +
                  "• يمكنك عبر الزر بالأسفل فتح شاشة التفعيل الرسمية للتحقق من حالة الترخيص أو تشغيل مستكشف أخطاء التفعيل أو إدخال مفتاح منتج أصلي."
                : "Important guidance for genuine Windows activation:\r\n\r\n" +
                  "- A genuine digital license links permanently to your PC Motherboard and Microsoft Account, reactivating automatically after future Windows reinstalls.\r\n" +
                  "- Avoid third-party crack or KMS activators — they frequently bundle trojans, disable Windows Defender, and break official Windows Updates.\r\n" +
                  "- Click below to open official Windows Activation Settings to verify license status, run the Activation Troubleshooter, or enter a genuine product key.";

            card.Controls.Add(new Label
            {
                Text = body,
                UseMnemonic = false,
                RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.TopLeft,
                Location = new Point(ar ? 12 : 16, 16),
                Size = new Size(532, 174),
                Font = new Font("Segoe UI", 9.0f),
                ForeColor = cText
            });

            // Buttons
            Button btnWinAct = MakeBtn(
                ar ? "فتح شاشة تفعيل الويندوز في الإعدادات" : "Open Official Windows Activation Settings",
                ar ? 148 : 16, 288, 428, 36, cBlue, 9.2f, ar);
            btnWinAct.Click += (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo("ms-settings:activation") { UseShellExecute = true }); } catch { }
            };
            Controls.Add(btnWinAct);

            Button btnClose = MakeBtn(
                ar ? "إغلاق" : "Close",
                ar ? 16 : 454, 288, 122, 36, cSlate, 9.2f, ar);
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
    }
}
