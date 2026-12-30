using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Drawing;

namespace iBogy
{
    public static class LogUploadService
    {
        public static Task<bool> UploadBetaLogAsync(AppConfig config, SystemProfile profile, AppLogger logger)
        {
            return UploadBetaLogAsync(config, profile, logger, "RUN_LOG", "");
        }

        public static string BuildSanitizedReportPreview(AppConfig config, SystemProfile profile, AppLogger logger, string eventType, string userNote, out string avName, out string failedTasks)
        {
            avName = "Microsoft Defender Antivirus";
            try { avName = DiagnosticsService.GetCurrentAntivirusInfo().Name; } catch { }

            List<string> failedList = new List<string>();
            if (logger != null)
            {
                foreach (TaskResult r in logger.GetResultsSnapshot())
                {
                    if (r.Status == "FAIL" || r.Status == "WARN")
                        failedList.Add(r.Status + ": " + r.Task + (string.IsNullOrWhiteSpace(r.Detail) ? "" : " (" + r.Detail + ")"));
                }
            }
            failedTasks = string.Join(" | ", failedList.ToArray());

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== iBOGY Anonymous Technical Report ===");
            sb.AppendLine("App        : iBogy");
            sb.AppendLine("Version    : " + AppConfig.Version);
            sb.AppendLine("EventType  : " + (string.IsNullOrWhiteSpace(eventType) ? "RUN_LOG" : eventType));
            sb.AppendLine("OS         : " + (profile != null ? profile.OSTag : "Windows") + " (Build " + (profile != null ? profile.OSBuild.ToString(CultureInfo.InvariantCulture) : "?") + ")");
            sb.AppendLine("Antivirus  : " + avName);
            if (!string.IsNullOrWhiteSpace(userNote))
            {
                sb.AppendLine();
                sb.AppendLine("--- User Note ---");
                sb.AppendLine(userNote.Trim());
            }
            if (!string.IsNullOrWhiteSpace(failedTasks))
            {
                sb.AppendLine();
                sb.AppendLine("--- Warnings / Failures ---");
                foreach (string f in failedList) sb.AppendLine("• " + f);
            }
            string rawLog = logger != null ? logger.ReadFullLog() : "";
            if (!string.IsNullOrWhiteSpace(rawLog))
            {
                sb.AppendLine();
                sb.AppendLine("--- Session Log ---");
                sb.AppendLine(rawLog);
            }

            string sanitized = SharedPrivacy.SanitizeLogText(sb.ToString());
            if (sanitized.Length > 185000) sanitized = sanitized.Substring(sanitized.Length - 185000);
            return sanitized;
        }

        public static async Task<bool> UploadBetaLogAsync(AppConfig config, SystemProfile profile, AppLogger logger, string eventType, string userNote)
        {
            if (config == null || string.IsNullOrWhiteSpace(config.LogUploadUrl))
            {
                logger.Warn("Anonymous report URL is not configured. Log saved locally.");
                return false;
            }

            NativeHelpers.EnableModernTls();

            string avName, failedTasks;
            string logText = BuildSanitizedReportPreview(config, profile, logger, eventType, userNote, out avName, out failedTasks);
            if (string.IsNullOrWhiteSpace(logText))
            {
                logger.Warn("Log file is empty - nothing to upload.");
                return false;
            }

            int cOk = 0, cWarn = 0, cFail = 0, cSkip = 0;
            foreach (TaskResult r in logger.GetResultsSnapshot())
            {
                if (r.Status == "OK") cOk++;
                else if (r.Status == "WARN") cWarn++;
                else if (r.Status == "FAIL") cFail++;
                else if (r.Status == "SKIP") cSkip++;
            }

            string evt = string.IsNullOrWhiteSpace(eventType) ? "RUN_LOG" : eventType;
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["appToken"] = config.LogUploadToken ?? "";
            payload["app"] = "iBogy";
            payload["eventType"] = evt;
            payload["version"] = "v" + AppConfig.Version;
            payload["osTag"] = profile != null ? profile.OSTag : "Windows";
            payload["osBuild"] = profile != null ? profile.OSBuild.ToString(CultureInfo.InvariantCulture) : "";
            payload["isLtsc"] = profile != null && profile.IsLTSC;
            payload["antivirus"] = avName;
            payload["failedTasks"] = failedTasks.Length > 1500 ? failedTasks.Substring(0, 1500) : failedTasks;
            payload["deviceType"] = profile != null ? profile.DeviceType : "Unknown";
            payload["pcModel"] = profile != null ? profile.PCModel : "Unknown";
            payload["ramGb"] = profile != null ? profile.RamGb : 0;
            payload["summary"] = string.Format(CultureInfo.InvariantCulture, "iBogy | {0} | AV={1} | OK={2}, WARN={3}, FAIL={4}, SKIP={5}", evt, avName, cOk, cWarn, cFail, cSkip);
            payload["logText"] = logText;

            string json = SharedPrivacy.SerializeCappedPayload(payload, "logText", 245000);

            logger.SetStatus("Uploading anonymous Beta diagnostics log ...");
            logger.Info("Uploading Beta diagnostics log to iBogy server ...");

            try
            {
                using (HttpClientHandler handler = new HttpClientHandler { AllowAutoRedirect = true })
                using (HttpClient http = new HttpClient(handler))
                {
                    http.Timeout = TimeSpan.FromSeconds(30);
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("iBogy-Beta/" + AppConfig.Version);
                    using (StringContent content = new StringContent(json, Encoding.UTF8, "application/json"))
                    using (HttpResponseMessage resp = await http.PostAsync(config.LogUploadUrl, content))
                    {
                        string body = await resp.Content.ReadAsStringAsync();
                        if (resp.IsSuccessStatusCode && body != null && body.IndexOf("\"ok\":true", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            logger.Ok("Beta diagnostics log uploaded successfully! Thank you for helping improve iBogy.");
                            logger.AddResult("Upload Beta Log", "OK", "Uploaded");
                            return true;
                        }
                        else
                        {
                            string snippet = (body != null && body.Length > 140) ? body.Substring(0, 140) : (body ?? "");
                            logger.Warn(string.Format("Beta log upload did not confirm OK (HTTP {0}): {1}", (int)resp.StatusCode, snippet));
                            logger.AddResult("Upload Beta Log", "WARN", "HTTP " + (int)resp.StatusCode);
                            return false;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Warn("Beta log upload failed (log still saved locally): " + ex.Message);
                logger.AddResult("Upload Beta Log", "WARN", ex.Message);
                return false;
            }
        }

        public static void ShowConsentedReportDialog(IWin32Window owner, AppConfig config, SystemProfile profile, AppLogger logger, Icon icon, bool dark, bool ar, string eventType)
        {
            Color cBg = dark ? Color.FromArgb(20, 23, 31) : Color.FromArgb(246, 248, 252);
            Color cCard = dark ? Color.FromArgb(28, 33, 45) : Color.White;
            Color cBorder = dark ? Color.FromArgb(42, 49, 66) : Color.FromArgb(215, 222, 232);
            Color cText = dark ? Color.FromArgb(242, 244, 248) : Color.FromArgb(24, 28, 36);
            Color cMuted = dark ? Color.FromArgb(155, 165, 184) : Color.FromArgb(95, 105, 122);
            Color cMint = dark ? Color.FromArgb(124, 204, 152) : Color.FromArgb(22, 128, 66);
            Color cOrange = Color.FromArgb(255, 102, 0);
            RightToLeft rtl = ar ? RightToLeft.Yes : RightToLeft.No;
            ContentAlignment align = ar ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;

            using (Form dlg = new Form())
            {
                dlg.Text = ar ? "إرسال تقرير أخطاء مجهول — iBOGY" : "Send Anonymous Error Report — iBOGY";
                dlg.ClientSize = new Size(490, 338);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.AutoScaleMode = AutoScaleMode.None;
                dlg.StartPosition = FormStartPosition.CenterParent;
                bool sendingReport = false;
                dlg.FormClosing += (s0, e0) => { if (sendingReport && e0.CloseReason == CloseReason.UserClosing) e0.Cancel = true; };
                dlg.BackColor = cBg;
                dlg.ForeColor = cText;
                dlg.Font = new Font("Segoe UI", 9.0f);
                if (icon != null) dlg.Icon = icon;

                dlg.Controls.Add(new Panel { Location = new Point(0, 0), Size = new Size(490, 4), BackColor = cOrange });

                dlg.Controls.Add(new Label
                {
                    Location = new Point(20, 18), Size = new Size(450, 26),
                    RightToLeft = rtl, TextAlign = align,
                    Font = new Font("Segoe UI Semibold", 11.0f, FontStyle.Bold),
                    ForeColor = cText,
                    Text = ar ? "ساعدنا نطوّر iBOGY بتقرير فني مجهول" : "Help improve iBOGY with an anonymous report"
                });

                Panel card = new Panel { Location = new Point(20, 52), Size = new Size(450, 68), BackColor = cCard };
                card.Paint += (s, e) => { using (Pen pen = new Pen(cBorder)) e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1); };
                card.Controls.Add(new Label
                {
                    Location = new Point(12, 8), Size = new Size(426, 52),
                    RightToLeft = rtl, TextAlign = align,
                    ForeColor = cMint, Font = new Font("Segoe UI", 8.6f),
                    Text = ar
                        ? "مجهول 100%: يُرسل فقط رقم الإصدار ونسخة الويندوز واسم برنامج الحماية وتفاصيل الأخطاء التقنية. لا تُرسل أي ملفات شخصية أو أسماء أو إيميلات أو عناوين IP."
                        : "100% Anonymous: sends ONLY app version, Windows version, antivirus name, and technical error details. Zero personal files, usernames, emails, or IPs."
                });
                dlg.Controls.Add(card);

                dlg.Controls.Add(new Label
                {
                    Location = new Point(20, 132), Size = new Size(450, 22),
                    RightToLeft = rtl, TextAlign = align,
                    ForeColor = cMuted, Font = new Font("Segoe UI", 8.8f),
                    Text = ar ? "ملاحظة اختيارية (ما الذي حدث؟):" : "Optional note (what happened?):"
                });

                TextBox txtNote = new TextBox
                {
                    Location = new Point(20, 158), Size = new Size(450, 74),
                    Multiline = true, ScrollBars = ScrollBars.Vertical,
                    BackColor = cCard, ForeColor = cText, BorderStyle = BorderStyle.FixedSingle,
                    RightToLeft = rtl
                };
                dlg.Controls.Add(txtNote);

                Label lblFb = new Label
                {
                    Location = new Point(20, 240), Size = new Size(450, 24),
                    RightToLeft = rtl, TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = cMuted, Font = new Font("Segoe UI", 8.6f), Text = ""
                };
                dlg.Controls.Add(lblFb);

                Button btnPreview = UiHelpers.MakeFlatButton(ar ? "معاينة التقرير" : "Preview Report", ar ? 330 : 20, 276, 140, 38, Color.FromArgb(62, 70, 88), dark, ar, 8.8f, false);
                Button btnSend = UiHelpers.MakeFlatButton(ar ? "إرسال التقرير" : "Send Report", ar ? 134 : 172, 276, 184, 38, cOrange, dark, ar, 9.2f, true);
                Button btnCancel = UiHelpers.MakeFlatButton(ar ? "إلغاء" : "Cancel", ar ? 20 : 368, 276, 102, 38, Color.FromArgb(90, 96, 110), dark, ar, 8.8f, false);

                btnPreview.Click += async (s, e) =>
                {
                    btnPreview.Enabled = false;
                    string noteSnap = txtNote.Text;
                    string preview = await Task.Run(() =>
                    {
                        string avN, fails;
                        return BuildSanitizedReportPreview(config, profile, logger, eventType, noteSnap, out avN, out fails);
                    });
                    if (dlg.IsDisposed || dlg.Disposing) return;
                    btnPreview.Enabled = true;
                    using (Form pf = new Form())
                    {
                        pf.Text = ar ? "معاينة التقرير الدقيق قبل الإرسال" : "Exact Sanitized Report Preview";
                        pf.ClientSize = new Size(620, 440);
                        pf.StartPosition = FormStartPosition.CenterParent;
                        pf.BackColor = cBg;
                        pf.ForeColor = cText;
                        TextBox tb = new TextBox
                        {
                            Location = new Point(12, 12), Size = new Size(596, 376),
                            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
                            BackColor = cCard, ForeColor = cText,
                            Font = new Font("Consolas", 8.8f), Text = preview, WordWrap = false
                        };
                        Button closeBtn = new Button { Text = ar ? "إغلاق المعاينة" : "Close Preview", Location = new Point(468, 396), Size = new Size(140, 32), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(72, 80, 96), ForeColor = Color.White };
                        closeBtn.FlatAppearance.BorderSize = 0;
                        closeBtn.Click += (s2, e2) => pf.Close();
                        pf.Controls.Add(tb);
                        pf.Controls.Add(closeBtn);
                        pf.ShowDialog(dlg);
                    }
                };

                btnSend.Click += async (s, e) =>
                {
                    sendingReport = true;
                    btnSend.Enabled = false; btnPreview.Enabled = false; btnCancel.Enabled = false;
                    lblFb.ForeColor = cMuted;
                    lblFb.Text = ar ? "جارٍ إرسال التقرير..." : "Sending anonymous report...";
                    bool ok = await UploadBetaLogAsync(config, profile, logger, eventType, txtNote.Text);
                    sendingReport = false;
                    if (dlg.IsDisposed || dlg.Disposing) return;
                    if (ok)
                    {
                        lblFb.ForeColor = cMint;
                        lblFb.Text = ar ? "تم إرسال التقرير بنجاح. شكراً لك!" : "Report sent successfully. Thank you!";
                        await Task.Delay(1200);
                        if (!dlg.IsDisposed && !dlg.Disposing) dlg.Close();
                    }
                    else
                    {
                        lblFb.ForeColor = Color.FromArgb(220, 72, 62);
                        lblFb.Text = ar ? "تعذّر الإرسال حالياً. تم حفظ التقرير محلياً." : "Could not send right now. Log saved locally.";
                        btnSend.Enabled = true; btnPreview.Enabled = true; btnCancel.Enabled = true;
                    }
                };

                btnCancel.Click += (s, e) => dlg.Close();
                dlg.Controls.Add(btnPreview);
                dlg.Controls.Add(btnSend);
                dlg.Controls.Add(btnCancel);
                dlg.ShowDialog(owner);
            }
        }
    }
}
