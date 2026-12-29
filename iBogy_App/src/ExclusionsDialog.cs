using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace iBogy
{
    public class ExclusionsDialog : Form
    {
        private readonly AppLogger _logger;
        private readonly bool _dark;
        private readonly bool _ar;
        private readonly bool _preferRemovedTab;
        private readonly ToolTip _tip = new ToolTip();

        private readonly Color _cBg, _cHeader, _cCard, _cRowAlt, _cBorder, _cText, _cMuted, _cSlate;
        private readonly Color _cOrange = Color.FromArgb(255, 102, 0);
        private readonly Color _cGreen  = Color.FromArgb(24, 142, 82);
        private readonly Color _cRed    = Color.FromArgb(196, 42, 42);
        private readonly Color _cDanger = Color.FromArgb(220, 28, 36);
        private readonly Color _cAmber  = Color.FromArgb(202, 120, 10);
        private readonly Color _cTeal   = Color.FromArgb(18, 128, 144);

        private Label _lblSummary, _lblTabTip;
        private Button _btnTabRemoved, _btnTabActive, _btnTabAll;
        private Panel _listPanel;
        private Button _btnCleanDangerous, _btnRestoreAll, _btnAddFolder, _btnRefresh, _btnClose;
        private List<SystemTasks.DefenderExclusionRecord> _items = new List<SystemTasks.DefenderExclusionRecord>();
        private int _activeFilter = 0; // 0 = Saved Removed Archive (Restore After Full Scan), 1 = Active Now, 2 = All
        private bool _initializedTab = false;
        private bool _busy = false;

        // Cached reusable row fonts (eliminates per-row GDI Font leaks on refresh/tab switches)
        private readonly Font _fRowType   = new Font("Segoe UI Semibold", 7.7f);
        private readonly Font _fRowStatus = new Font("Segoe UI Semibold", 7.5f);
        private readonly Font _fRowVal    = new Font("Consolas", 8.6f);
        private readonly Font _fRowBtn    = new Font("Segoe UI Semibold", 8.2f);
        private readonly Font _fEmpty     = new Font("Segoe UI Semibold", 9.4f);

        public ExclusionsDialog(AppLogger logger, Icon appIcon, bool darkMode, bool arabicMode)
            : this(logger, appIcon, darkMode, arabicMode, false)
        {
        }

        public ExclusionsDialog(AppLogger logger, Icon appIcon, bool darkMode, bool arabicMode, bool openOnRemovedTab)
        {
            _logger = logger;
            _dark = darkMode;
            _ar = arabicMode;
            _preferRemovedTab = openOnRemovedTab;

            _cBg     = darkMode ? Color.FromArgb(20, 21, 26) : Color.FromArgb(246, 247, 250);
            _cHeader = darkMode ? Color.FromArgb(24, 25, 31) : Color.White;
            _cCard   = darkMode ? Color.FromArgb(30, 32, 39) : Color.White;
            _cRowAlt = darkMode ? Color.FromArgb(25, 27, 33) : Color.FromArgb(248, 249, 252);
            _cBorder = darkMode ? Color.FromArgb(50, 54, 66) : Color.FromArgb(222, 226, 235);
            _cText   = darkMode ? Color.FromArgb(242, 244, 248) : Color.FromArgb(24, 27, 34);
            _cMuted  = darkMode ? Color.FromArgb(164, 172, 188) : Color.FromArgb(90, 98, 114);
            _cSlate  = darkMode ? Color.FromArgb(56, 60, 74) : Color.FromArgb(72, 78, 92);

            const int formW = 844;
            const int formH = 602;

            Text = _ar ? "إدارة واسترجاع الاستثناءات المحذوفة والمفعّلة" : "Windows Defender Exclusions & Saved Removed Archive";
            ClientSize = new Size(formW, formH);
            AutoScaleMode = AutoScaleMode.None;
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
                Text = _ar ? "أرشيف الاستثناءات المحذوفة وإدارة استثناءات الحماية" : "Defender Exclusions & Saved Removed Archive",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 7),
                Size = new Size(formW - 32, 25),
                Font = new Font("Segoe UI Semibold", 11.6f),
                ForeColor = _cOrange
            });
            hdr.Controls.Add(new Label
            {
                Text = _ar ? "كل الاستثناءات التي حُذفت أثناء الإنقاذ محفوظة هنا بشكل دائم — يمكنك عمل فحص كامل للجهاز أولاً ثم الرجوع لاسترجاع برامجك وألعابك لاحقاً"
                           : "Every removed exclusion is permanently saved here — leave them removed while running a Full Scan, then return anytime to restore your trusted apps/games!",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(16, 33),
                Size = new Size(formW - 32, 19),
                Font = new Font("Segoe UI", 8.1f),
                ForeColor = _cMuted
            });

            // ---- 3 Filter Tabs (Saved Removed Archive | Currently Active | All) ----
            int tabY = 68;
            int wT0 = 336, wT1 = 248, wT2 = 216; // total = 800 + 12 gaps = 812 = formW - 32
            if (_ar)
            {
                _btnTabRemoved = MakeTabBtn("المحذوفة المحفوظة (استرجاع بعد الفحص)", formW - 16 - wT0, tabY, wT0);
                _btnTabActive  = MakeTabBtn("المفعّلة حالياً في الحماية",            formW - 16 - wT0 - 6 - wT1, tabY, wT1);
                _btnTabAll     = MakeTabBtn("عرض جميع الاستثناءات",                  16, tabY, wT2);
            }
            else
            {
                _btnTabRemoved = MakeTabBtn("Saved Removed (Restore After Full Scan)", 16, tabY, wT0);
                _btnTabActive  = MakeTabBtn("Currently Active Exclusions",             16 + wT0 + 6, tabY, wT1);
                _btnTabAll     = MakeTabBtn("All Exclusions",                          16 + wT0 + 6 + wT1 + 6, tabY, wT2);
            }
            Controls.Add(_btnTabRemoved);
            Controls.Add(_btnTabActive);
            Controls.Add(_btnTabAll);

            _btnTabRemoved.Click += (s, e) => { _activeFilter = 0; _initializedTab = true; RenderItems(); };
            _btnTabActive.Click  += (s, e) => { _activeFilter = 1; _initializedTab = true; RenderItems(); };
            _btnTabAll.Click     += (s, e) => { _activeFilter = 2; _initializedTab = true; RenderItems(); };

            // ---- Summary & Guidance Strip ----
            Panel sumBar = new Panel { Location = new Point(16, 102), Size = new Size(formW - 32, 48), BackColor = _cCard };
            sumBar.Paint += (s, e) => { using (Pen p = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, sumBar.Width - 1, sumBar.Height - 1); };
            Controls.Add(sumBar);

            _lblSummary = new Label
            {
                Text = _ar ? "جاري فحص الاستثناءات..." : "Loading Windows Defender exclusions...",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(10, 4),
                Size = new Size(sumBar.Width - 20, 20),
                Font = new Font("Segoe UI Semibold", 8.5f),
                ForeColor = _cText
            };
            sumBar.Controls.Add(_lblSummary);

            _lblTabTip = new Label
            {
                Text = "",
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(10, 25),
                Size = new Size(sumBar.Width - 20, 18),
                Font = new Font("Segoe UI", 7.9f),
                ForeColor = _cMuted
            };
            sumBar.Controls.Add(_lblTabTip);

            // ---- Scrollable Exclusions List Container ----
            Panel listFrame = new Panel { Location = new Point(16, 158), Size = new Size(formW - 32, 382), BackColor = _cCard };
            listFrame.Paint += (s, e) => { using (Pen p = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, listFrame.Width - 1, listFrame.Height - 1); };
            Controls.Add(listFrame);

            _listPanel = new Panel
            {
                Location = new Point(2, 2),
                Size = new Size(listFrame.Width - 4, listFrame.Height - 4),
                BackColor = _cCard,
                AutoScroll = true
            };
            listFrame.Controls.Add(_listPanel);

            // ---- Bottom Action Bar ----
            int btnY = 552;
            int wClean = 172, wRest = 216, wAdd = 162, wRef = 110, wCls = 96;
            if (_ar)
            {
                _btnRestoreAll     = MakeBtn("استرجاع المحذوفة", formW - 16 - wRest, btnY, wRest, 34, _cGreen, 8.4f);
                _btnAddFolder      = MakeBtn("إضافة مجلد آمن...", formW - 16 - wRest - 8 - wAdd, btnY, wAdd, 34, Color.FromArgb(0, 128, 136), 8.4f);
                _btnCleanDangerous = MakeBtn("حذف الضارة فقط", formW - 16 - wRest - 8 - wAdd - 8 - wClean, btnY, wClean, 34, _cDanger, 8.4f);
                _btnRefresh        = MakeBtn("تحديث القائمة", formW - 16 - wRest - 8 - wAdd - 8 - wClean - 8 - wRef, btnY, wRef, 34, _cSlate, 8.4f);
                _btnClose          = MakeBtn("إغلاق", 16, btnY, wCls, 34, _cOrange, 9.0f);
            }
            else
            {
                _btnRestoreAll     = MakeBtn("Restore Removed", 16, btnY, wRest, 34, _cGreen, 8.4f);
                _btnAddFolder      = MakeBtn("Add Safe Folder...", 16 + wRest + 8, btnY, wAdd, 34, Color.FromArgb(0, 128, 136), 8.4f);
                _btnCleanDangerous = MakeBtn("Clean Dangerous", 16 + wRest + 8 + wAdd + 8, btnY, wClean, 34, _cDanger, 8.4f);
                _btnRefresh        = MakeBtn("Refresh List", 16 + wRest + 8 + wAdd + 8 + wClean + 8, btnY, wRef, 34, _cSlate, 8.4f);
                _btnClose          = MakeBtn("Close", formW - 16 - wCls, btnY, wCls, 34, _cOrange, 9.0f);
            }

            Controls.Add(_btnRestoreAll);
            Controls.Add(_btnAddFolder);
            Controls.Add(_btnCleanDangerous);
            Controls.Add(_btnRefresh);
            Controls.Add(_btnClose);

            _btnAddFolder.Click += async (s, e) =>
            {
                if (_busy) return;
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    fbd.Description = _ar ? "اختر مجلد برنامج أو لعبة موثوقة لإضافته كاستثناء آمن" : "Select a trusted app or game folder to add as a safe Defender exclusion";
                    if (fbd.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(fbd.SelectedPath)) return;
                    SetBusy(true);
                    try
                    {
                        Tuple<bool, string> addRes = await Task.Run(() => SystemTasks.AddCustomSafeFolderExclusionAsync(fbd.SelectedPath, _logger));
                        if (!IsAlive()) return;
                        if (addRes == null || !addRes.Item1) ShowWarn(_ar ? ("تعذّر إضافة المجلد للاستثناءات: " + (addRes != null ? addRes.Item2 : "")) : ("Could not add folder exclusion: " + (addRes != null ? addRes.Item2 : "")));
                        await ReloadListAsync();
                    }
                    catch (Exception ex) { if (IsAlive()) ShowWarn(ex.Message); }
                    finally { if (IsAlive()) SetBusy(false); }
                }
            };

            _btnRefresh.Click += async (s, e) => { try { await ReloadListAsync(); } catch (Exception ex) { ShowWarn(ex.Message); } };
            _btnRestoreAll.Click += async (s, e) => { try { await RestoreAllAsync(); } catch (Exception ex) { ShowWarn(ex.Message); } };
            _btnCleanDangerous.Click += async (s, e) => { try { await CleanDangerousOnlyAsync(); } catch (Exception ex) { ShowWarn(ex.Message); } };
            _btnClose.Click += (s, e) => { if (!_busy) Close(); };
            CancelButton = _btnClose;

            Load += async (s, e) => { try { await ReloadListAsync(); } catch (Exception ex) { ShowWarn(ex.Message); } };
            FormClosing += (s, e) => { if (_busy) e.Cancel = true; };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeChildControls(_listPanel);
                try { _tip.Dispose(); } catch { }
                try { _fRowType.Dispose(); } catch { }
                try { _fRowStatus.Dispose(); } catch { }
                try { _fRowVal.Dispose(); } catch { }
                try { _fRowBtn.Dispose(); } catch { }
                try { _fEmpty.Dispose(); } catch { }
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

        private void AttachReadableDisabledPaint(Button b)
        {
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
        }

        private Button MakeTabBtn(string text, int x, int y, int w)
        {
            Button b = new Button
            {
                Text = text,
                UseMnemonic = false,
                RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                Location = new Point(x, y),
                Size = new Size(w, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = _cCard,
                ForeColor = _cText,
                Font = new Font("Segoe UI Semibold", 8.4f),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = _cBorder;
            AttachReadableDisabledPaint(b);
            return b;
        }

        private Button MakeBtn(string text, int x, int y, int w, int h, Color back, float pt)
        {
            return MakeBtnWithFont(text, x, y, w, h, back, new Font("Segoe UI Semibold", pt));
        }

        private Button MakeBtnWithFont(string text, int x, int y, int w, int h, Color back, Font font)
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
                Font = font,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            AttachReadableDisabledPaint(b);
            return b;
        }

        private bool HasRemovedSafeApps()
        {
            foreach (SystemTasks.DefenderExclusionRecord r in _items)
                if (r.Status == "Removed" && !r.IsDangerous) return true;
            return false;
        }

        private bool HasAnyRemoved()
        {
            foreach (SystemTasks.DefenderExclusionRecord r in _items)
                if (r.Status == "Removed") return true;
            return false;
        }

        private bool IsAlive()
        {
            return !IsDisposed && !Disposing;
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            if (!IsAlive()) return;
            _btnRestoreAll.Enabled = !busy && HasRemovedSafeApps();
            _btnRestoreAll.BackColor = _btnRestoreAll.Enabled ? _cGreen : _cSlate;
            _btnCleanDangerous.Enabled = !busy && HasActiveDangerousItems();
            _btnCleanDangerous.BackColor = _btnCleanDangerous.Enabled ? _cDanger : _cSlate;
            _btnRefresh.Enabled = !busy; if (_btnAddFolder != null) _btnAddFolder.Enabled = !busy;
            _btnClose.Enabled = !busy;
            _btnTabRemoved.Enabled = !busy;
            _btnTabActive.Enabled = !busy;
            _btnTabAll.Enabled = !busy;
            _listPanel.Enabled = !busy;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
        }

        private bool HasActiveDangerousItems()
        {
            foreach (SystemTasks.DefenderExclusionRecord r in _items)
                if (r.Status != "Removed" && r.IsDangerous) return true;
            return false;
        }

        public async Task ReloadListAsync()
        {
            if (_busy || !IsAlive()) return;
            SetBusy(true);
            try
            {
                _lblSummary.Text = _ar ? "جاري فحص الاستثناءات الحالية وأرشيف الاستثناءات المحذوفة..." : "Querying live Windows Defender exclusions and saved removed archive...";
                List<SystemTasks.DefenderExclusionRecord> loaded = await Task.Run(() => SystemTasks.GetCombinedDefenderExclusionsViewAsync());
                if (!IsAlive()) return;
                _items = loaded;
                if (!_initializedTab)
                {
                    _activeFilter = (_preferRemovedTab || HasAnyRemoved()) ? 0 : 1;
                    _initializedTab = true;
                }
                RenderItems();
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                SetBusy(false);
            }
        }

        public void LoadSampleItemsForPreview(List<SystemTasks.DefenderExclusionRecord> sample, int filterTab)
        {
            _items = sample ?? new List<SystemTasks.DefenderExclusionRecord>();
            _activeFilter = filterTab;
            _initializedTab = true;
            RenderItems();
        }

        private void StyleTabButton(Button b, bool active, string label)
        {
            b.Text = label;
            b.BackColor = active ? _cOrange : _cCard;
            b.ForeColor = active ? Color.White : _cText;
            b.FlatAppearance.BorderSize = active ? 0 : 1;
            b.FlatAppearance.BorderColor = _cBorder;
        }

        private string TranslateType(string type)
        {
            if (!_ar) return type;
            if (string.Equals(type, "Extension", StringComparison.OrdinalIgnoreCase)) return "امتداد";
            if (string.Equals(type, "Process", StringComparison.OrdinalIgnoreCase)) return "برنامج";
            if (string.Equals(type, "IP", StringComparison.OrdinalIgnoreCase)) return "عنوان";
            return "مجلد / مسار";
        }

        private string TranslateStatus(SystemTasks.DefenderExclusionRecord item, out Color badgeColor)
        {
            if (item.Status == "Removed")
            {
                badgeColor = item.IsDangerous ? _cDanger : _cAmber;
                if (item.IsDangerous) return _ar ? "ضار — تم حذفه" : "Dangerous (Removed)";
                return _ar ? "برنامج/لعبة (محذوف)" : "App/Game (Removed)";
            }
            if (item.Status == "NotRemoved")
            {
                badgeColor = _cAmber;
                return _ar ? "لم يُحذف" : "Not Removed";
            }
            if (item.IsDangerous)
            {
                badgeColor = _cDanger;
                return _ar ? "ضار — موجود!" : "Dangerous (Active!)";
            }
            badgeColor = _cTeal;
            return _ar ? "برنامج / لعبة" : "App / Game (Active)";
        }

        private void RenderItems()
        {
            _listPanel.SuspendLayout();
            _tip.RemoveAll();
            DisposeChildControls(_listPanel);

            int cDangerAct = 0, cRemDanger = 0, cRemApps = 0, cNotRem = 0, cActiveApp = 0;
            List<SystemTasks.DefenderExclusionRecord> visible = new List<SystemTasks.DefenderExclusionRecord>();

            foreach (SystemTasks.DefenderExclusionRecord r in _items)
            {
                bool isRem = (r.Status == "Removed");
                if (isRem)
                {
                    if (r.IsDangerous) cRemDanger++; else cRemApps++;
                }
                else if (r.Status == "NotRemoved") cNotRem++;
                else if (r.IsDangerous) cDangerAct++;
                else cActiveApp++;

                if (_activeFilter == 0 && isRem) visible.Add(r);
                else if (_activeFilter == 1 && !isRem) visible.Add(r);
                else if (_activeFilter == 2) visible.Add(r);
            }

            int totalRem = cRemApps + cRemDanger;
            int totalAct = cActiveApp + cDangerAct + cNotRem;

            StyleTabButton(_btnTabRemoved, _activeFilter == 0,
                _ar ? string.Format("المحذوفة المحفوظة للاسترجاع ({0})", totalRem)
                    : string.Format("Saved Removed Archive ({0})", totalRem));
            StyleTabButton(_btnTabActive, _activeFilter == 1,
                _ar ? string.Format("المفعّلة حالياً ({0})", totalAct)
                    : string.Format("Currently Active ({0})", totalAct));
            StyleTabButton(_btnTabAll, _activeFilter == 2,
                _ar ? string.Format("عرض الكل ({0})", _items.Count)
                    : string.Format("All Items ({0})", _items.Count));

            _lblSummary.Text = _ar
                ? string.Format("محفوظة للاسترجاع — برامج وألعاب: {0}  |  ضار محذوف: {1}   •   مفعّلة حالياً — برامج وألعاب: {2}  |  ضار موجود: {3}", cRemApps, cRemDanger, cActiveApp, cDangerAct)
                : string.Format("Saved Removed — Apps/Games: {0} | Dangerous: {1}   •   Active Now — Apps/Games: {2} | Dangerous: {3}", cRemApps, cRemDanger, cActiveApp, cDangerAct);

            if (_activeFilter == 0)
            {
                _lblTabTip.Text = _ar
                    ? "نصيحة: تقدر تسيب هذه المجلدات محذوفة الآن وتعمل فحص كامل للجهاز (وحتى لو أعدت التشغيل) ثم ترجع هنا وتسترجع برامجك وألعابك بضغطة واحدة!"
                    : "Tip: Leave these removed while running a Full Scan (survives restart too!), then return here anytime to restore your trusted apps & games in 1 click!";
            }
            else if (_activeFilter == 1)
            {
                _lblTabTip.Text = _ar
                    ? "هذه هي الاستثناءات المفعّلة حالياً داخل برنامج الحماية على جهازك. أي عنصر باللون الأحمر يُنصح بحذفه فوراً."
                    : "These exclusions are currently active inside Windows Defender. Any RED dangerous item should be removed immediately.";
            }
            else
            {
                _lblTabTip.Text = _ar
                    ? "عرض شامل لجميع الاستثناءات المفعّلة حالياً بالإضافة للأرشيف المحفوظ للاستثناءات التي حُذفت سابقاً."
                    : "Combined view of all currently active exclusions plus your permanently saved archive of previously removed exclusions.";
            }

            _btnRestoreAll.Enabled = !_busy && cRemApps > 0;
            _btnRestoreAll.BackColor = _btnRestoreAll.Enabled ? _cGreen : _cSlate;
            _btnCleanDangerous.Enabled = !_busy && (cDangerAct > 0 || HasActiveDangerousItems());
            _btnCleanDangerous.BackColor = _btnCleanDangerous.Enabled ? _cDanger : _cSlate;

            if (visible.Count == 0)
            {
                string emptyMsg;
                if (_activeFilter == 0)
                    emptyMsg = _ar ? "لا توجد استثناءات محذوفة محفوظة حالياً في الأرشيف." : "No saved removed exclusions in archive right now.";
                else if (_activeFilter == 1)
                    emptyMsg = _ar ? "لا توجد أي استثناءات مفعّلة حالياً داخل برنامج الحماية (جاهز للفحص الكامل!)." : "No active exclusions in Windows Defender right now (clean & ready for a Full Scan!).";
                else
                    emptyMsg = _ar ? "لا توجد أي استثناءات حالياً ولا توجد استثناءات محذوفة محفوظة." : "No Windows Defender exclusions found (neither active nor saved).";

                _listPanel.Controls.Add(new Label
                {
                    Text = emptyMsg,
                    UseMnemonic = false,
                    RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = new Point(20, 140),
                    Size = new Size(_listPanel.ClientSize.Width - 40, 60),
                    Font = _fEmpty,
                    ForeColor = _cMuted
                });
                _listPanel.ResumeLayout();
                return;
            }

            int rowW = _listPanel.Width - 28;
            if (rowW < 740) rowW = 780;
            int y = 4;

            for (int i = 0; i < visible.Count; i++)
            {
                SystemTasks.DefenderExclusionRecord item = visible[i];
                Panel row = new Panel
                {
                    Location = new Point(4, y),
                    Size = new Size(rowW, 38),
                    BackColor = (i % 2 == 0) ? _cCard : _cRowAlt
                };
                row.Paint += (s, e) => { using (Pen p = new Pen(_cBorder, 1)) e.Graphics.DrawLine(p, 0, row.Height - 1, row.Width, row.Height - 1); };

                Color stCol;
                string stTxt = TranslateStatus(item, out stCol);
                string tpTxt = TranslateType(item.Type);

                int actW = 90, stW = 132, tpW = 76;
                int valW = rowW - actW - stW - tpW - 34;

                int xType   = _ar ? (rowW - tpW - 6) : 6;
                int xStatus = _ar ? (xType - stW - 6) : (xType + tpW + 6);
                int xValue  = _ar ? (actW + 12) : (xStatus + stW + 8);
                int xAction = _ar ? 6 : (rowW - actW - 6);

                Label lblType = new Label
                {
                    Text = tpTxt,
                    UseMnemonic = false,
                    RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = new Point(xType, 8),
                    Size = new Size(tpW, 22),
                    BackColor = _cSlate,
                    ForeColor = Color.White,
                    Font = _fRowType
                };
                row.Controls.Add(lblType);

                Label lblStatus = new Label
                {
                    Text = stTxt,
                    UseMnemonic = false,
                    RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = new Point(xStatus, 8),
                    Size = new Size(stW, 22),
                    BackColor = stCol,
                    ForeColor = Color.White,
                    Font = _fRowStatus
                };
                row.Controls.Add(lblStatus);

                Label lblVal = new Label
                {
                    Text = item.Value,
                    UseMnemonic = false,
                    RightToLeft = RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleLeft,
                    AutoEllipsis = true,
                    Location = new Point(xValue, 7),
                    Size = new Size(Math.Max(120, valW), 24),
                    ForeColor = _cText,
                    Font = _fRowVal
                };
                string tipFull = string.IsNullOrEmpty(item.LastUpdated) ? item.Value : (item.Value + "  [" + item.LastUpdated + "]");
                _tip.SetToolTip(lblVal, tipFull);
                row.Controls.Add(lblVal);

                bool isRemoved = (item.Status == "Removed");
                Button btnRow = MakeBtnWithFont(
                    isRemoved ? (_ar ? "استرجاع" : "Restore") : (_ar ? "حذف" : "Remove"),
                    xAction, 6, actW, 26,
                    isRemoved ? _cGreen : _cRed,
                    _fRowBtn);

                SystemTasks.DefenderExclusionRecord captured = item;
                btnRow.Click += async (s, e) =>
                {
                    if (_busy) return;
                    SetBusy(true);
                    try
                    {
                        if (captured.Status == "Removed")
                        {
                            if (captured.IsDangerous)
                            {
                                DialogResult warnD = _ar
                                    ? MessageBox.Show("تحذير: هذا الاستثناء مُصنّف كاستثناء ضار وقد يسمح للفيروسات بالاختباء!\r\n\r\nهل أنت متأكد تماماً من رغبتك في استرجاعه؟", "تحذير أمان", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign)
                                    : MessageBox.Show("Warning: This exclusion is classified as DANGEROUS and can allow malware to hide!\r\n\r\nAre you sure you want to restore it?", "Security Warning", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                                if (warnD != DialogResult.Yes) return;
                            }
                            bool ok = await Task.Run(() => SystemTasks.RestoreDefenderExclusionAsync(captured, _logger));
                            if (!ok) ShowWarn(_ar ? "تعذّر استرجاع الاستثناء (تأكد من تشغيل برنامج الحماية)." : "Could not restore this exclusion (ensure Windows Defender is running).");
                        }
                        else
                        {
                            bool ok = await Task.Run(() => SystemTasks.RemoveDefenderExclusionAsync(captured, _logger));
                            if (!ok) ShowWarn(_ar ? "تعذّر حذف هذا الاستثناء (قد يكون محمياً بسياسة النظام)." : "Could not remove this exclusion (may be locked by system policy).");
                        }
                        _items = await Task.Run(() => SystemTasks.GetCombinedDefenderExclusionsViewAsync());
                        if (!IsAlive()) return;
                        RenderItems();
                    }
                    catch (Exception ex) { ShowWarn(ex.Message); }
                    finally { SetBusy(false); }
                };
                row.Controls.Add(btnRow);

                _listPanel.Controls.Add(row);
                y += 40;
            }

            _listPanel.ResumeLayout();
        }

        private async Task CleanDangerousOnlyAsync()
        {
            if (_busy || !HasActiveDangerousItems()) return;
            SetBusy(true);
            try
            {
                List<SystemTasks.DefenderExclusionRecord> toRem = new List<SystemTasks.DefenderExclusionRecord>();
                foreach (SystemTasks.DefenderExclusionRecord r in _items)
                    if (r.Status != "Removed" && r.IsDangerous) toRem.Add(r);

                Tuple<int, int> res = await Task.Run(() => SystemTasks.RemoveDefenderExclusionsBatchAsync(toRem, _logger));
                if (!IsAlive()) return;
                List<SystemTasks.DefenderExclusionRecord> refreshed = await Task.Run(() => SystemTasks.GetCombinedDefenderExclusionsViewAsync());
                if (!IsAlive()) return;
                _items = refreshed;
                RenderItems();
                string msg = _ar
                    ? string.Format("تم حذف {0} استثناء ضار بنجاح مع الحفاظ على استثناءات البرامج والألعاب.", res.Item1)
                    : string.Format("Removed {0} dangerous exclusion(s) while keeping user apps & games intact.", res.Item1);
                if (_ar)
                    MessageBox.Show(msg, "تم التنظيف", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                else
                    MessageBox.Show(msg, "Cleanup Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally { SetBusy(false); }
        }

        private async Task RestoreAllAsync()
        {
            if (_busy || !HasRemovedSafeApps()) return;

            List<SystemTasks.DefenderExclusionRecord> safeRemoved = new List<SystemTasks.DefenderExclusionRecord>();
            foreach (SystemTasks.DefenderExclusionRecord r in _items)
                if (r.Status == "Removed" && !r.IsDangerous) safeRemoved.Add(r);

            DialogResult ans = _ar
                ? MessageBox.Show(string.Format("هل ترغب في استرجاع جميع استثناءات البرامج والألعاب المحذوفة ({0} عنصر) إلى برنامج الحماية؟\r\n(لن يتم استرجاع أي استثناء ضار تلقائياً، وتأكد أن هذه المجلدات آمنة وموثوقة.)", safeRemoved.Count), "تأكيد استرجاع البرامج والألعاب", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign)
                : MessageBox.Show(string.Format("Restore all {0} removed App / Game exclusion(s) back into Windows Defender?\r\n(Dangerous malware-style exclusions will NOT be restored automatically. Make sure these folders are trusted.)", safeRemoved.Count), "Confirm Restore Apps / Games", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

            if (ans != DialogResult.Yes) return;

            SetBusy(true);
            try
            {
                Tuple<int, int> res = await Task.Run(() => SystemTasks.RestoreDefenderExclusionsBatchAsync(safeRemoved, _logger));
                if (!IsAlive()) return;
                List<SystemTasks.DefenderExclusionRecord> refreshed = await Task.Run(() => SystemTasks.GetCombinedDefenderExclusionsViewAsync());
                if (!IsAlive()) return;
                _items = refreshed;
                RenderItems();

                string msg = _ar
                    ? string.Format("تم استرجاع {0} استثناء لبرامجك وألعابك بنجاح{1}.", res.Item1, res.Item2 > 0 ? (" (وتعذّر استرجاع " + res.Item2 + ")") : "")
                    : string.Format("Restored {0} App / Game exclusion(s) successfully{1}.", res.Item1, res.Item2 > 0 ? (" (" + res.Item2 + " failed)") : "");
                if (_ar)
                    MessageBox.Show(msg, "اكتمل الاسترجاع", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                else
                    MessageBox.Show(msg, "Restore Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void ShowWarn(string text)
        {
            if (_ar)
                MessageBox.Show(text, "تنبيه", MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            else
                MessageBox.Show(text, "Warning", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
