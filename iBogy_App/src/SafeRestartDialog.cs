using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace iBogy
{
    public static class SafeRestartHelper
    {
        /// <summary>
        /// Shows a 100% SAFE completion dialog where clicking OK or pressing Enter/Esc NEVER restarts the PC!
        /// Restart is completely optional via an explicit secondary button that opens the 2-stage Safe Restart confirmation.
        /// </summary>
        public static async Task ShowCompletionDialogAsync(
            IWin32Window owner,
            Icon icon,
            bool darkMode,
            bool arabicMode,
            string titleEn,
            string titleAr,
            string summaryEn,
            string summaryAr,
            bool restartOptionalHint,
            AppLogger logger)
        {
            bool ar = arabicMode;
            bool userWantsRestart = false;

            Color cOrange = Color.FromArgb(255, 102, 0);
            Color cGreen  = Color.FromArgb(24, 142, 82);
            Color cRed    = Color.FromArgb(196, 42, 42);
            Color cBg     = darkMode ? Color.FromArgb(20, 21, 26) : Color.FromArgb(246, 247, 250);
            Color cHeader = darkMode ? Color.FromArgb(25, 27, 34) : Color.White;
            Color cCard   = darkMode ? Color.FromArgb(30, 32, 39) : Color.White;
            Color cBorder = darkMode ? Color.FromArgb(50, 54, 66) : Color.FromArgb(222, 226, 235);
            Color cText   = darkMode ? Color.FromArgb(240, 242, 246) : Color.FromArgb(26, 29, 36);
            Color cMuted  = darkMode ? Color.FromArgb(164, 172, 188) : Color.FromArgb(95, 103, 120);

            using (Form dlg = new Form())
            {
                dlg.Text = ar ? titleAr : titleEn;
                dlg.ClientSize = new Size(560, restartOptionalHint ? 334 : 288);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.BackColor = cBg;
                dlg.ForeColor = cText;
                dlg.Font = new Font("Segoe UI", 9.0f);
                if (icon != null) dlg.Icon = icon;

                Panel hdr = new Panel { Location = new Point(0, 0), Size = new Size(560, 56), BackColor = cHeader };
                hdr.Paint += (s, e) => { using (SolidBrush br = new SolidBrush(cGreen)) e.Graphics.FillRectangle(br, 0, hdr.Height - 3, hdr.Width, 3); };
                dlg.Controls.Add(hdr);

                hdr.Controls.Add(new Label
                {
                    Text = ar ? titleAr : titleEn,
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Location = new Point(16, 7),
                    Size = new Size(528, 24),
                    Font = new Font("Segoe UI Semibold", 11.2f),
                    ForeColor = darkMode ? Color.FromArgb(72, 224, 134) : cGreen
                });
                hdr.Controls.Add(new Label
                {
                    Text = ar ? "لن يتم إعادة تشغيل جهازك تلقائياً — يمكنك الاستمرار في عملك بأمان"
                              : "Your PC will NOT restart automatically — you can keep working safely",
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Location = new Point(16, 32),
                    Size = new Size(528, 18),
                    Font = new Font("Segoe UI", 8.4f),
                    ForeColor = cMuted
                });

                Panel card = new Panel { Location = new Point(16, 66), Size = new Size(528, 152), BackColor = cCard };
                card.Paint += (s, e) =>
                {
                    using (Pen p = new Pen(cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                    using (SolidBrush br = new SolidBrush(cGreen)) e.Graphics.FillRectangle(br, ar ? (card.Width - 4) : 0, 0, 4, card.Height);
                };
                dlg.Controls.Add(card);

                string footerHint = restartOptionalHint
                    ? (ar ? "\r\n\r\nملاحظة: إعادة التشغيل اختيارية تماماً — يمكنك إعادة التشغيل يدوياً في أي وقت لاحق بعد حفظ شغلك."
                          : "\r\n\r\nNote: Restarting is completely OPTIONAL — you can keep working and restart manually later whenever you want.")
                    : (ar ? "\r\n\r\nلا توجد حاجة لإعادة تشغيل الجهاز، يمكنك استكمال عملك مباشرة."
                          : "\r\n\r\nNo restart is needed — you can continue working right away.");

                card.Controls.Add(new Label
                {
                    Text = (ar ? summaryAr : summaryEn) + footerHint,
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.TopLeft,
                    Location = new Point(ar ? 12 : 16, 12),
                    Size = new Size(500, 132),
                    Font = new Font("Segoe UI", 9.0f),
                    ForeColor = cText
                });

                // BIG SAFE DEFAULT BUTTON: OK / Close (DOES NOT RESTART!)
                Button btnOk = MakeBtn(
                    ar ? "موافق — إغلاق بدون إعادة تشغيل (آمن)" : "OK — Close Without Restarting (Safe)",
                    16, 230, 528, 40, cGreen, 9.6f, ar);
                btnOk.Click += (s, e) => { userWantsRestart = false; dlg.Close(); };
                dlg.Controls.Add(btnOk);
                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnOk;

                if (restartOptionalHint)
                {
                    Button btnOptRestart = MakeBtn(
                        ar ? "إعادة تشغيل الجهاز الآن (اختياري — احفظ شغلك أولاً)" : "Restart PC Now (Optional — Save Your Work First)",
                        16, 280, 528, 36, cRed, 8.7f, ar);
                    btnOptRestart.TabStop = false; // Never accidentally focused by keyboard!
                    btnOptRestart.Click += (s, e) => { userWantsRestart = true; dlg.Close(); };
                    dlg.Controls.Add(btnOptRestart);
                }

                dlg.Shown += (s, e) => { try { btnOk.Focus(); } catch { } };
                dlg.ShowDialog(owner);
            }

            if (userWantsRestart)
            {
                await RequestSafeRestartAsync(
                    owner, icon, darkMode, arabicMode,
                    false,
                    "Applying optional Windows / network changes.",
                    "تطبيق تعديلات النظام والشبكة (إعادة تشغيل اختيارية).",
                    null,
                    logger);
            }
        }

        /// <summary>
        /// The ONLY restart gatekeeper in iBOGY:
        /// Stage 1: Bright RED warning dialog where Cancel (Keep Working) is ALWAYS the default button (Enter/Esc = CANCEL!).
        /// Stage 2: Live 15-second visual countdown with a giant CANCEL RESTART button BEFORE shutdown.exe is ever invoked!
        /// </summary>
        public static async Task<bool> RequestSafeRestartAsync(
            IWin32Window owner,
            Icon icon,
            bool darkMode,
            bool arabicMode,
            bool advancedF7Menu,
            string reasonEn,
            string reasonAr,
            Func<Task> beforeRestartAction,
            AppLogger logger)
        {
            bool ar = arabicMode;
            bool confirmedRestart = false;

            Color cRed    = Color.FromArgb(204, 34, 34);
            Color cGreen  = Color.FromArgb(24, 142, 82);
            Color cOrange = Color.FromArgb(255, 102, 0);
            Color cBg     = darkMode ? Color.FromArgb(20, 21, 26) : Color.FromArgb(246, 247, 250);
            Color cHeader = darkMode ? Color.FromArgb(34, 20, 22) : Color.FromArgb(255, 244, 244);
            Color cCard   = darkMode ? Color.FromArgb(30, 32, 39) : Color.White;
            Color cBorder = darkMode ? Color.FromArgb(62, 54, 62) : Color.FromArgb(230, 210, 210);
            Color cText   = darkMode ? Color.FromArgb(240, 242, 246) : Color.FromArgb(26, 29, 36);
            Color cMuted  = darkMode ? Color.FromArgb(174, 180, 196) : Color.FromArgb(88, 96, 112);

            // ---- STAGE 1: UNMISTAKABLE RED WARNING (DEFAULT = CANCEL!) ----
            using (Form dlg = new Form())
            {
                dlg.Text = ar ? "تحذير مهم: تأكيد إعادة تشغيل الكمبيوتر" : "WARNING: Confirm Computer Restart";
                dlg.ClientSize = new Size(576, 382);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.BackColor = cBg;
                dlg.ForeColor = cText;
                dlg.Font = new Font("Segoe UI", 9.0f);
                if (icon != null) dlg.Icon = icon;

                Panel hdr = new Panel { Location = new Point(0, 0), Size = new Size(576, 62), BackColor = cHeader };
                hdr.Paint += (s, e) => { using (SolidBrush br = new SolidBrush(cRed)) e.Graphics.FillRectangle(br, 0, hdr.Height - 4, hdr.Width, 4); };
                dlg.Controls.Add(hdr);

                hdr.Controls.Add(new Label
                {
                    Text = ar ? "تحذير: الضغط على الزرار الأحمر سيعيد تشغيل الجهاز!"
                              : "WARNING: Clicking the RED button WILL RESTART your PC!",
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Location = new Point(16, 8),
                    Size = new Size(544, 26),
                    Font = new Font("Segoe UI", 11.2f, FontStyle.Bold),
                    ForeColor = darkMode ? Color.FromArgb(255, 108, 100) : cRed
                });
                hdr.Controls.Add(new Label
                {
                    Text = ar ? "احفظ كل شغلك المفتوح أولاً — لو مش عايز ترستر دلوقتي اضغط إلغاء باللون الأخضر"
                              : "Save all open work first — click the GREEN Cancel button if you are still working",
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Location = new Point(16, 35),
                    Size = new Size(544, 19),
                    Font = new Font("Segoe UI Semibold", 8.5f),
                    ForeColor = cMuted
                });

                Panel card = new Panel { Location = new Point(16, 72), Size = new Size(544, 192), BackColor = cCard };
                card.Paint += (s, e) =>
                {
                    using (Pen p = new Pen(cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                    using (SolidBrush br = new SolidBrush(cRed)) e.Graphics.FillRectangle(br, ar ? (card.Width - 5) : 0, 0, 5, card.Height);
                };
                dlg.Controls.Add(card);

                string body = ar
                    ? "السبب: " + reasonAr + "\r\n\r\n" +
                      "تنبيه مهم جداً قبل الموافقة:\r\n" +
                      "• لو ضغطت على الزرار الأحمر (نعم — أعد تشغيل الجهاز الآن)، سيتم إغلاق جميع البرامج المفتوحة وإعادة تشغيل الكمبيوتر.\r\n" +
                      "• تأكد من حفظ أي ملفات عمل أو مشاريع أو متصفح مفتوح قبل إعادة التشغيل!\r\n" +
                      "• لو لسه شغال ومش عايز ترستر دلوقتي، اضغط على الزرار الأخضر (إلغاء) ولن يحدث أي شيء."
                    : "Reason: " + reasonEn + "\r\n\r\n" +
                      "IMPORTANT — READ BEFORE CLICKING:\r\n" +
                      "- Clicking the RED button ('YES — Restart PC Now') WILL close all open applications and restart your computer!\r\n" +
                      "- Make sure all documents, browser tabs, projects, and games are SAVED first!\r\n" +
                      "- If you are still working, click the GREEN Cancel button (or press Enter / Esc) — nothing will restart.";

                card.Controls.Add(new Label
                {
                    Text = body,
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.TopLeft,
                    Location = new Point(ar ? 12 : 16, 12),
                    Size = new Size(514, 170),
                    Font = new Font("Segoe UI", 8.9f),
                    ForeColor = cText
                });

                // BIG GREEN SAFE DEFAULT BUTTON: CANCEL! (Enter / Esc = Safe Cancel!)
                Button btnCancel = MakeBtn(
                    ar ? "إلغاء — لا تُعد تشغيل الجهاز الآن (استمر في عملك)" : "Cancel — Do NOT Restart Now (Keep Working)",
                    16, 276, 544, 42, cGreen, 9.6f, ar);
                btnCancel.Click += (s, e) => { confirmedRestart = false; dlg.Close(); };
                dlg.Controls.Add(btnCancel);
                dlg.AcceptButton = btnCancel;
                dlg.CancelButton = btnCancel;

                // EXPLICIT RED RESTART BUTTON (TabStop = false, requires deliberate click!)
                Button btnDoRestart = MakeBtn(
                    ar ? (advancedF7Menu ? "نعم — حفظت شغلي، أعد التشغيل لشاشة الإقلاع المتقدم الآن" : "نعم — حفظت شغلي، أعد تشغيل الجهاز الآن")
                       : (advancedF7Menu ? "YES — I Saved My Work, Reboot to F7 Menu Now" : "YES — I Saved My Work, Restart PC Now"),
                    16, 326, 544, 38, cRed, 8.9f, ar);
                btnDoRestart.TabStop = false;
                btnDoRestart.Click += (s, e) => { confirmedRestart = true; dlg.Close(); };
                dlg.Controls.Add(btnDoRestart);

                dlg.Shown += (s, e) => { try { btnCancel.Focus(); } catch { } };
                dlg.ShowDialog(owner);
            }

            if (!confirmedRestart)
            {
                if (logger != null) logger.Info("Restart cancelled safely by user.");
                return false;
            }

            // ---- STAGE 2: LIVE 15-SECOND CANCELLABLE COUNTDOWN BEFORE shutdown.exe! ----
            bool proceedToShutdown = false;
            int secondsLeft = 15;

            using (Form cd = new Form())
            {
                cd.Text = ar ? "جاري العد التنازلي لإعادة التشغيل..." : "Restart Countdown...";
                cd.ClientSize = new Size(490, 224);
                cd.StartPosition = FormStartPosition.CenterParent;
                cd.FormBorderStyle = FormBorderStyle.FixedDialog;
                cd.MaximizeBox = false;
                cd.MinimizeBox = false;
                cd.BackColor = cBg;
                cd.ForeColor = cText;
                cd.Font = new Font("Segoe UI", 9.0f);
                if (icon != null) cd.Icon = icon;

                Label lblTimer = new Label
                {
                    Text = "",
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = new Point(16, 18),
                    Size = new Size(458, 38),
                    Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
                    ForeColor = darkMode ? Color.FromArgb(255, 118, 108) : cRed
                };
                cd.Controls.Add(lblTimer);

                Label lblSub = new Label
                {
                    Text = ar ? "يمكنك الضغط على الزرار الأخضر بالأسفل في أي لحظة لإلغاء إعادة التشغيل فوراً!"
                              : "Click the big GREEN button below at any time to CANCEL the restart immediately!",
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = new Point(16, 62),
                    Size = new Size(458, 36),
                    Font = new Font("Segoe UI", 8.9f),
                    ForeColor = cMuted
                };
                cd.Controls.Add(lblSub);

                Button btnStop = MakeBtn(
                    ar ? "إلغاء وإيقاف إعادة التشغيل فوراً!" : "CANCEL RESTART NOW!",
                    16, 110, 458, 46, cGreen, 10.6f, ar);
                cd.Controls.Add(btnStop);
                cd.AcceptButton = btnStop;
                cd.CancelButton = btnStop;

                Button btnNow = MakeBtn(
                    ar ? "إعادة التشغيل الآن بدون انتظار" : "Restart Immediately",
                    16, 166, 458, 36, cOrange, 8.8f, ar);
                btnNow.TabStop = false;
                cd.Controls.Add(btnNow);

                Timer tmr = new Timer { Interval = 1000 };
                Action updateLabel = () =>
                {
                    lblTimer.Text = ar
                        ? string.Format("سيتم إعادة تشغيل الجهاز خلال {0} ثانية...", secondsLeft)
                        : string.Format("Restarting PC in {0} second(s)...", secondsLeft);
                };
                updateLabel();

                bool preparingReboot = false;
                tmr.Tick += (s, e) =>
                {
                    secondsLeft--;
                    if (secondsLeft <= 0)
                    {
                        tmr.Stop();
                        proceedToShutdown = true;
                        cd.Close();
                    }
                    else
                    {
                        updateLabel();
                    }
                };
                btnStop.Click += (s, e) => { if (preparingReboot) return; tmr.Stop(); proceedToShutdown = false; cd.Close(); };
                btnNow.Click += (s, e) => { if (preparingReboot) return; tmr.Stop(); proceedToShutdown = true; cd.Close(); };
                cd.FormClosing += (s, e) =>
                {
                    tmr.Stop();
                    if (proceedToShutdown && !preparingReboot && (beforeRestartAction != null || advancedF7Menu))
                    {
                        e.Cancel = true;
                        preparingReboot = true;
                        btnStop.Enabled = false;
                        btnNow.Enabled = false;
                        lblTimer.Text = ar ? "جاري تجهيز قائمة الإقلاع المتقدم (WinRE)..." : "Preparing Windows Recovery menu (WinRE)...";
                        lblSub.Text = ar ? "يرجى الانتظار لحظات — سيتم إعادة التشغيل تلقائياً." : "Please wait a moment — PC will restart automatically.";
                        System.Threading.Tasks.Task.Run(async () =>
                        {
                            if (beforeRestartAction != null) { try { await beforeRestartAction(); } catch { } }
                            if (advancedF7Menu)
                            {
                                string reExe = NativeHelpers.ResolveSystemTool("reagentc.exe");
                                try
                                {
                                    ProcResult reInfo = await NativeHelpers.RunProcessAsync(reExe, "/info", 15, null, null, true);
                                    bool winReReady = reInfo.ExitCode == 0 && (reInfo.CombinedOutput ?? "").IndexOf("Enabled", StringComparison.OrdinalIgnoreCase) >= 0;
                                    if (!winReReady)
                                    {
                                        if (logger != null) logger.Warn("WinRE is currently disabled — enabling WinRE (reagentc /enable) before Advanced Startup reboot...");
                                        await NativeHelpers.RunProcessAsync(reExe, "/enable", 25, null, null, true);
                                    }
                                }
                                catch { }
                            }
                            try { if (!cd.IsDisposed && cd.IsHandleCreated) cd.BeginInvoke(new Action(() => cd.Close())); } catch { }
                        });
                    }
                };
                cd.Shown += (s, e) => { try { btnStop.Focus(); } catch { } tmr.Start(); };

                cd.ShowDialog(owner);
                tmr.Dispose();
            }

            if (!proceedToShutdown)
            {
                if (logger != null) logger.Info("Restart cancelled during countdown — PC stays running safely.");
                return false;
            }

            if (advancedF7Menu)
            {
                string shutExe = NativeHelpers.ResolveSystemTool("shutdown.exe");
                string bcdExe  = NativeHelpers.ResolveSystemTool("bcdedit.exe");
                string shutArgs = "/r /o /f /t 0";
                if (logger != null) logger.Info("User confirmed Advanced Startup (F7) reboot — executing shutdown.exe " + shutArgs);
                try
                {
                    ProcResult sr = await NativeHelpers.RunProcessAsync(shutExe, shutArgs, 15, null, null, true);
                    if (sr.ExitCode != 0)
                    {
                        if (logger != null) logger.Warn("shutdown.exe /r /o returned " + sr.ExitCode + " — enabling Boot Menu fallback and restarting...");
                        await NativeHelpers.RunProcessAsync(bcdExe, "/set {bootmgr} displaybootmenu yes", 15, null, null, true);
                        Process.Start(shutExe, "/r /f /t 0");
                    }
                }
                catch
                {
                    try { Process.Start(shutExe, "/r /o /f /t 0"); } catch { }
                }
            }
            else
            {
                string shutExe = NativeHelpers.ResolveSystemTool("shutdown.exe");
                string shutArgs = "/r /f /t 0";
                if (logger != null) logger.Info("User confirmed safe restart — executing shutdown.exe " + shutArgs);
                try { Process.Start(shutExe, shutArgs); } catch { }
            }
            return true;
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
