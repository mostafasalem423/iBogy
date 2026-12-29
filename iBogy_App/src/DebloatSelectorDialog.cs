using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace iBogy
{
    public class DebloatSelectorDialog : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int cx, cy; public SIZE(int x, int y) { cx = x; cy = y; } }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth, biHeight;
            public ushort biPlanes, biBitCount;
            public uint biCompression, biSizeImage;
            public int biXPelsPerMeter, biYPelsPerMeter;
            public uint biClrUsed, biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO { public BITMAPINFOHEADER bmiHeader; public uint bmiColors; }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid bhid, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IShellItem psi, uint hint, out int piOrder);
        }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(string pszPath, IntPtr pbc, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItem ppv);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);
        [DllImport("gdi32.dll")] private static extern int GetObject(IntPtr hObject, int nCount, out BITMAP lpObject);
        [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr hdc, IntPtr hbmp, uint uStartScan, uint cScanLines, [Out] byte[] lpvBits, ref BITMAPINFO lpbmi, uint uUsage);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        private readonly bool _dark;
        private readonly bool _ar;
        private readonly Color _cBg, _cCard, _cBorder, _cText, _cMuted, _cSlate;
        private readonly Color _cOrange = Color.FromArgb(255, 102, 0);
        private readonly Color _cRed = Color.FromArgb(190, 52, 52);
        private readonly Color _cGreen = Color.FromArgb(24, 142, 82);
        private readonly Color _cTeal = Color.FromArgb(18, 128, 140);

        private List<SystemTasks.InstalledBloatItem> _allItems = new List<SystemTasks.InstalledBloatItem>();
        private readonly HashSet<string> _checkedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _suppressItemCheck = false;
        private bool _busy = false;
        private bool _loadingItems = false;
        private bool _closed = false;

        private bool IsAlive()
        {
            return !_closed && !IsDisposed && !Disposing;
        }

        private TextBox _txtSearch;
        private ListView _lv;
        private ImageList _imgList;
        private CheckBox _chkDeepClean;
        private Label _lblStatus, _lblCount;
        private Button _btnSelectRec, _btnClearAll, _btnRemove, _btnCancel;

        public List<SystemTasks.InstalledBloatItem> SelectedItems { get; private set; }
        public bool DeepClean { get { return _chkDeepClean != null && _chkDeepClean.Checked; } }

        public DebloatSelectorDialog(Icon appIcon, bool darkMode, bool arabicMode)
        {
            _dark = darkMode;
            _ar = arabicMode;
            SelectedItems = new List<SystemTasks.InstalledBloatItem>();

            _cBg     = darkMode ? Color.FromArgb(18, 20, 26) : Color.FromArgb(244, 246, 250);
            _cCard   = darkMode ? Color.FromArgb(28, 31, 40) : Color.White;
            _cBorder = darkMode ? Color.FromArgb(52, 58, 72) : Color.FromArgb(214, 220, 232);
            _cText   = darkMode ? Color.FromArgb(238, 241, 248) : Color.FromArgb(26, 30, 40);
            _cMuted  = darkMode ? Color.FromArgb(164, 174, 194) : Color.FromArgb(95, 105, 125);
            _cSlate  = darkMode ? Color.FromArgb(56, 62, 76) : Color.FromArgb(74, 82, 98);

            if (appIcon != null) Icon = appIcon;
            Text = T("Remove Windows Apps — Choose What to Keep or Delete", "حذف البرامج الزائدة — اختر البرامج التي تريد حذفها أو إبقاءها");
            ClientSize = new Size(760, 560);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = _cBg;
            ForeColor = _cText;
            Font = new Font("Segoe UI", 9.0f);
            RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No;
            RightToLeftLayout = _ar;

            BuildUi();
            FormClosed += (s, e) => { _closed = true; try { if (_imgList != null) _imgList.Dispose(); } catch { } };
            Shown += async (s, e) => await LoadAppsAsync();
        }

        private string T(string en, string ar)
        {
            return _ar ? ar : en;
        }

        private Button MakeBtn(Control parent, string text, int x, int y, int w, int h, Color bg)
        {
            Button b = new Button
            {
                Text = text,
                UseMnemonic = false,
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = bg,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI Semibold", 8.6f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.EnabledChanged += (s, e) => b.Invalidate();
            b.Paint += (s, e) =>
            {
                if (b.Enabled) return;
                Color fill = _dark ? Color.FromArgb(40, 44, 54) : Color.FromArgb(220, 224, 232);
                Color bdr = _dark ? Color.FromArgb(62, 68, 82) : Color.FromArgb(192, 198, 210);
                Color txt = _dark ? Color.FromArgb(154, 162, 178) : Color.FromArgb(112, 120, 134);
                using (SolidBrush br = new SolidBrush(fill)) e.Graphics.FillRectangle(br, b.ClientRectangle);
                using (Pen pen = new Pen(bdr, 1)) e.Graphics.DrawRectangle(pen, 0, 0, b.Width - 1, b.Height - 1);
                using (SolidBrush tb = new SolidBrush(txt))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    if (_ar) sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
                    e.Graphics.DrawString(b.Text, b.Font, tb, b.ClientRectangle, sf);
                }
            };
            parent.Controls.Add(b);
            return b;
        }

        private void BuildUi()
        {
            // Header banner
            Panel pnlTop = new Panel { Location = new Point(0, 0), Size = new Size(760, 62), BackColor = _cCard };
            pnlTop.Paint += (s, e) =>
            {
                using (Pen p = new Pen(_cOrange, 2)) e.Graphics.DrawLine(p, 0, pnlTop.Height - 1, pnlTop.Width, pnlTop.Height - 1);
            };
            Controls.Add(pnlTop);

            Label lblTitle = new Label
            {
                Text = T("Interactive Windows Apps Remover", "اختيار وحذف تطبيقات الويندوز الزائدة يدوياً"),
                UseMnemonic = false,
                Location = new Point(16, 8),
                Size = new Size(728, 22),
                Font = new Font("Segoe UI Semibold", 11.2f, FontStyle.Bold),
                ForeColor = _cOrange,
                BackColor = Color.Transparent
            };
            pnlTop.Controls.Add(lblTitle);

            Label lblSub = new Label
            {
                Text = T("Check the apps you want to remove (bloatware is pre-selected; Paint, Snipping Tool, Store, Calculator & Photos are marked Safe).",
                         "علّم على البرامج التي تريد حذفها فقط (تم تحديد الزوائد تلقائياً، والرسام وأداة القص والمتجر والآلة الحاسبة والصور محمية)."),
                UseMnemonic = false,
                Location = new Point(16, 33),
                Size = new Size(728, 20),
                Font = new Font("Segoe UI", 8.3f),
                ForeColor = _cMuted,
                BackColor = Color.Transparent
            };
            pnlTop.Controls.Add(lblSub);

            // Search + quick buttons bar
            Label lblSearch = new Label
            {
                Text = T("Filter:", "بحث:"),
                UseMnemonic = false,
                Location = new Point(16, 77),
                Size = new Size(46, 20),
                ForeColor = _cMuted,
                Font = new Font("Segoe UI Semibold", 8.6f)
            };
            Controls.Add(lblSearch);

            _txtSearch = new TextBox
            {
                Location = new Point(66, 74),
                Size = new Size(270, 24),
                BackColor = _cCard,
                ForeColor = _cText,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.0f)
            };
            _txtSearch.TextChanged += (s, e) => PopulateList();
            Controls.Add(_txtSearch);

            _btnSelectRec = MakeBtn(this, T("Select Recommended Bloat", "تحديد الزوائد الموصى بها"), 350, 72, 198, 28, _cTeal);
            _btnSelectRec.Click += (s, e) =>
            {
                _checkedKeys.Clear();
                foreach (SystemTasks.InstalledBloatItem it in _allItems)
                    if (it.RecommendedRemove) _checkedKeys.Add(it.PackageName);
                PopulateList();
            };

            _btnClearAll = MakeBtn(this, T("Uncheck All", "إلغاء التحديد"), 556, 72, 188, 28, _cSlate);
            _btnClearAll.Click += (s, e) =>
            {
                _checkedKeys.Clear();
                PopulateList();
            };

            _imgList = new ImageList
            {
                ImageSize = new Size(22, 22),
                ColorDepth = ColorDepth.Depth32Bit
            };

            // ListView
            _lv = new ListView
            {
                Location = new Point(16, 108),
                Size = new Size(728, 336),
                View = View.Details,
                CheckBoxes = true,
                FullRowSelect = true,
                GridLines = !_dark,
                BackColor = _cCard,
                ForeColor = _cText,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 8.9f),
                SmallImageList = _imgList
            };
            _lv.Columns.Add(T("Application Name", "اسم البرنامج"), 285);
            _lv.Columns.Add(T("Status / Category", "التصنيف"), 180);
            _lv.Columns.Add(T("Package ID", "معرّف الحزمة"), 238);
            _lv.ItemCheck += (s, e) =>
            {
                if (_busy && !_loadingItems) e.NewValue = e.CurrentValue;
            };
            _lv.ItemChecked += (s, e) =>
            {
                if (_suppressItemCheck) return;
                SystemTasks.InstalledBloatItem it = e.Item.Tag as SystemTasks.InstalledBloatItem;
                if (it == null) return;
                if (e.Item.Checked) _checkedKeys.Add(it.PackageName);
                else _checkedKeys.Remove(it.PackageName);
                UpdateCountLabel();
            };
            Controls.Add(_lv);

            // Deep Clean card at bottom
            Panel pnlDeep = new Panel { Location = new Point(16, 452), Size = new Size(728, 48), BackColor = _cCard };
            pnlDeep.Paint += (s, e) =>
            {
                using (Pen p = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, pnlDeep.Width - 1, pnlDeep.Height - 1);
            };
            Controls.Add(pnlDeep);

            _chkDeepClean = new CheckBox
            {
                Text = T("Deep Clean — Permanently delete Provisioned system packages, leftover policies & block Windows auto-reinstall",
                         "تنظيف عميق (Deep Clean) — حذف حزمة النظام الأصلية وسياسات التطبيق ومنع الويندوز من إرجاعه نهائياً"),
                UseMnemonic = false,
                Location = new Point(12, 12),
                Size = new Size(704, 24),
                Checked = true,
                ForeColor = _cOrange,
                Font = new Font("Segoe UI Semibold", 8.7f, FontStyle.Bold),
                BackColor = Color.Transparent
            };
            pnlDeep.Controls.Add(_chkDeepClean);

            // Bottom action bar
            _lblStatus = new Label
            {
                Text = T("Scanning installed Windows apps ...", "جاري فحص التطبيقات المثبّتة على الجهاز ..."),
                UseMnemonic = false,
                Location = new Point(16, 516),
                Size = new Size(250, 22),
                ForeColor = _cMuted,
                Font = new Font("Segoe UI", 8.4f)
            };
            Controls.Add(_lblStatus);

            _lblCount = new Label
            {
                Text = "",
                UseMnemonic = false,
                Location = new Point(272, 516),
                Size = new Size(165, 22),
                ForeColor = _cOrange,
                Font = new Font("Segoe UI Semibold", 8.6f, FontStyle.Bold)
            };
            Controls.Add(_lblCount);

            _btnRemove = MakeBtn(this, T("Remove Selected Apps", "حذف البرامج المحددة"), 446, 510, 192, 34, _cRed);
            _btnRemove.Enabled = false;
            _btnRemove.Click += BtnRemove_Click;

            _btnCancel = MakeBtn(this, T("Cancel", "إلغاء"), 646, 510, 98, 34, _cSlate);
            _btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
        }

        private Bitmap CompositeHbitmapToCard(IntPtr hbm, int size, Color bg)
        {
            BITMAP bm;
            if (GetObject(hbm, Marshal.SizeOf(typeof(BITMAP)), out bm) == 0 || bm.bmWidth <= 0 || bm.bmHeight <= 0)
                return null;

            int w = bm.bmWidth;
            int h = bm.bmHeight;
            BITMAPINFO bi = new BITMAPINFO();
            bi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bi.bmiHeader.biWidth = w;
            bi.bmiHeader.biHeight = -h; // top-down
            bi.bmiHeader.biPlanes = 1;
            bi.bmiHeader.biBitCount = 32;
            bi.bmiHeader.biCompression = 0; // BI_RGB

            byte[] pixels = new byte[w * h * 4];
            IntPtr hdc = GetDC(IntPtr.Zero);
            int lines = 0;
            try { lines = GetDIBits(hdc, hbm, 0, (uint)h, pixels, ref bi, 0); }
            finally { ReleaseDC(IntPtr.Zero, hdc); }
            if (lines <= 0) return null;

            bool hasAlpha = false;
            for (int i = 3; i < pixels.Length; i += 4) { if (pixels[i] != 0) { hasAlpha = true; break; } }

            Bitmap raw = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            BitmapData bd = raw.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                if (!hasAlpha)
                {
                    // Treat all-zero alpha as opaque RGB bitmap
                    for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
                }
                Marshal.Copy(pixels, 0, bd.Scan0, pixels.Length);
            }
            finally { raw.UnlockBits(bd); }

            Bitmap outBmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(outBmp))
            {
                g.Clear(bg);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(raw, new Rectangle(0, 0, size, size));
            }
            raw.Dispose();
            return outBmp;
        }

        private Bitmap ExtractAppIconBitmap(SystemTasks.InstalledBloatItem it, Color bg)
        {
            const int iconSize = 22;
            Guid iid = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
            string appId = "", mfDisp = "", mfLogo = "";
            if (!it.IsOneDrive)
                SystemTasks.ReadAppxManifestMeta(it.InstallLocation, out appId, out mfDisp, out mfLogo);

            string parseTarget = it.IsOneDrive
                ? (it.ExeIconPath ?? "")
                : ((!string.IsNullOrEmpty(it.PackageFamilyName) && !string.IsNullOrEmpty(appId))
                    ? (@"shell:AppsFolder\" + it.PackageFamilyName + "!" + appId)
                    : "");

            if (!string.IsNullOrEmpty(parseTarget))
            {
                try
                {
                    IShellItem item;
                    if (SHCreateItemFromParsingName(parseTarget, IntPtr.Zero, iid, out item) == 0 && item != null)
                    {
                        try
                        {
                            IShellItemImageFactory fac = item as IShellItemImageFactory;
                            IntPtr hbm = IntPtr.Zero;
                            if (fac != null && fac.GetImage(new SIZE(iconSize, iconSize), 0x00, out hbm) == 0 && hbm != IntPtr.Zero)
                            {
                                try
                                {
                                    Bitmap bmp = CompositeHbitmapToCard(hbm, iconSize, bg);
                                    if (bmp != null) return bmp;
                                }
                                finally { DeleteObject(hbm); }
                            }
                        }
                        finally { try { Marshal.ReleaseComObject(item); } catch { } }
                    }
                }
                catch { }
            }

            // Fallback 1: AppxManifest <Logo> PNG (supports *.scale-*.png)
            if (!string.IsNullOrEmpty(it.InstallLocation) && !string.IsNullOrEmpty(mfLogo))
            {
                try
                {
                    string candidate = Path.Combine(it.InstallLocation, mfLogo);
                    string chosen = File.Exists(candidate) ? candidate : "";
                    if (string.IsNullOrEmpty(chosen))
                    {
                        string dir = Path.GetDirectoryName(candidate);
                        string stem = Path.GetFileNameWithoutExtension(candidate);
                        string ext = Path.GetExtension(candidate);
                        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                        {
                            string[] hits = Directory.GetFiles(dir, stem + "*" + ext);
                            if (hits.Length > 0) chosen = hits[0];
                        }
                    }
                    if (!string.IsNullOrEmpty(chosen) && File.Exists(chosen))
                    {
                        using (Image src = Image.FromFile(chosen))
                        {
                            Bitmap outBmp = new Bitmap(iconSize, iconSize, PixelFormat.Format32bppArgb);
                            using (Graphics g = Graphics.FromImage(outBmp))
                            {
                                g.Clear(bg);
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.DrawImage(src, new Rectangle(0, 0, iconSize, iconSize));
                            }
                            return outBmp;
                        }
                    }
                }
                catch { }
            }

            // Fallback 2: Crisp GDI+ badge with app initial letter
            Bitmap badge = new Bitmap(iconSize, iconSize, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(badge))
            {
                g.Clear(bg);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color accent = it.RecommendedRemove ? _cOrange : (it.IsProtected ? _cGreen : _cTeal);
                using (SolidBrush br = new SolidBrush(accent))
                    g.FillRectangle(br, 1, 1, iconSize - 2, iconSize - 2);
                string ch = !string.IsNullOrEmpty(it.DisplayName) ? it.DisplayName.Substring(0, 1).ToUpperInvariant() : "A";
                using (Font f = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold))
                using (SolidBrush tb = new SolidBrush(Color.White))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(ch, f, tb, new RectangleF(0, 0, iconSize, iconSize), sf);
            }
            return badge;
        }

        private async Task LoadAppsAsync()
        {
            if (!IsAlive()) return;
            _busy = true;
            _txtSearch.ReadOnly = true;
            _txtSearch.BackColor = _cCard;
            _txtSearch.ForeColor = _cText;
            _btnSelectRec.Enabled = false;
            _btnClearAll.Enabled = false;
            try
            {
                List<SystemTasks.InstalledBloatItem> scanned = await SystemTasks.GetInstalledRemovableAppsAsync();
                if (!IsAlive() || _imgList == null) return;
                _allItems = scanned;
                _checkedKeys.Clear();
                Color cardBg = _cCard;
                List<Tuple<string, Bitmap>> extracted = await Task.Run(() =>
                {
                    List<Tuple<string, Bitmap>> list = new List<Tuple<string, Bitmap>>();
                    HashSet<string> seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (SystemTasks.InstalledBloatItem it in scanned)
                    {
                        if (!seenKeys.Add(it.PackageName)) continue;
                        try { list.Add(Tuple.Create(it.PackageName, ExtractAppIconBitmap(it, cardBg))); } catch { }
                    }
                    return list;
                });
                if (!IsAlive() || _imgList == null)
                {
                    foreach (var p in extracted) { try { p.Item2.Dispose(); } catch { } }
                    return;
                }
                foreach (SystemTasks.InstalledBloatItem it in _allItems)
                {
                    if (it.RecommendedRemove) _checkedKeys.Add(it.PackageName);
                }
                foreach (var p in extracted)
                {
                    if (!_imgList.Images.ContainsKey(p.Item1)) _imgList.Images.Add(p.Item1, p.Item2);
                    else { try { p.Item2.Dispose(); } catch { } }
                }
                if (!IsAlive()) return;
                PopulateList();
                if (IsAlive() && _lblStatus != null && !_lblStatus.IsDisposed)
                {
                    _lblStatus.Text = T(string.Format("Found {0} removable Windows apps.", _allItems.Count),
                                        string.Format("تم العثور على {0} تطبيقاً قابلاً للإدارة.", _allItems.Count));
                }
            }
            catch (ObjectDisposedException)
            {
            }
            catch (Exception ex)
            {
                if (IsAlive() && _lblStatus != null && !_lblStatus.IsDisposed)
                    _lblStatus.Text = T("Error scanning apps: ", "خطأ أثناء الفحص: ") + ex.Message;
            }
            finally
            {
                _busy = false;
                if (IsAlive() && _txtSearch != null && !_txtSearch.IsDisposed)
                {
                    try
                    {
                        _txtSearch.ReadOnly = false;
                        if (_btnSelectRec != null && !_btnSelectRec.IsDisposed) _btnSelectRec.Enabled = true;
                        if (_btnClearAll != null && !_btnClearAll.IsDisposed) _btnClearAll.Enabled = true;
                    }
                    catch (ObjectDisposedException) { }
                }
            }
        }

        private void PopulateList()
        {
            if (!IsAlive() || _txtSearch == null || _txtSearch.IsDisposed || _lv == null || _lv.IsDisposed || _imgList == null) return;
            string q = (_txtSearch.Text ?? "").Trim();
            _suppressItemCheck = true;
            _loadingItems = true;
            _lv.BeginUpdate();
            try
            {
                _lv.Items.Clear();
                foreach (SystemTasks.InstalledBloatItem it in _allItems)
                {
                    if (!string.IsNullOrEmpty(q))
                    {
                        bool hit = it.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                                || it.PackageName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!hit) continue;
                    }

                    string tag = it.RecommendedRemove
                        ? T("Bloatware (Recommended)", "برنامج زائد (موصى بحذفه)")
                        : (it.IsProtected
                            ? T("Protected Essential App", "تطبيق أساسي محمي")
                            : T("Optional App", "تطبيق اختياري"));

                    ListViewItem lvi = new ListViewItem(it.DisplayName);
                    if (_imgList.Images.ContainsKey(it.PackageName))
                        lvi.ImageKey = it.PackageName;
                    lvi.SubItems.Add(tag);
                    lvi.SubItems.Add(it.PackageName);
                    lvi.Tag = it;
                    lvi.Checked = _checkedKeys.Contains(it.PackageName);

                    if (it.RecommendedRemove) lvi.ForeColor = _dark ? Color.FromArgb(255, 160, 100) : Color.FromArgb(180, 60, 0);
                    else if (it.IsProtected) lvi.ForeColor = _dark ? Color.FromArgb(110, 220, 155) : _cGreen;
                    else lvi.ForeColor = _cText;

                    _lv.Items.Add(lvi);
                }
            }
            finally
            {
                _loadingItems = false;
                _lv.EndUpdate();
                _suppressItemCheck = false;
            }
            UpdateCountLabel();
        }

        private void UpdateCountLabel()
        {
            if (!IsAlive() || _lblCount == null || _lblCount.IsDisposed || _btnRemove == null || _btnRemove.IsDisposed) return;
            int cnt = _checkedKeys.Count;
            _lblCount.Text = T(string.Format("Selected: {0} app(s)", cnt), string.Format("المحدد: {0} برنامج", cnt));
            _btnRemove.Enabled = (cnt > 0);
        }

        private void BtnRemove_Click(object sender, EventArgs e)
        {
            SelectedItems.Clear();
            int protectedPicked = 0;
            foreach (SystemTasks.InstalledBloatItem it in _allItems)
            {
                if (_checkedKeys.Contains(it.PackageName))
                {
                    SelectedItems.Add(it);
                    if (it.IsProtected) protectedPicked++;
                }
            }
            if (SelectedItems.Count == 0) return;

            if (protectedPicked > 0)
            {
                DialogResult warn = MessageBox.Show(
                    T(string.Format("You selected {0} Protected Essential app(s) (such as Paint, Store, Calculator, Photos, Snipping Tool, or hardware drivers).\r\n\r\nAre you sure you want to remove them?", protectedPicked),
                      string.Format("لقد حدّدت {0} تطبيقاً من التطبيقات الأساسية أو تعريفات الجهاز المحمية (مثل الرسام أو المتجر أو الآلة الحاسبة أو الصور أو أداة القص أو AMD/Realtek).\r\n\r\nهل أنت متأكد أنك تريد حذفها؟", protectedPicked)),
                    T("Confirm Protected App Removal", "تأكيد حذف تطبيق أساسي"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2,
                    _ar ? (MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) : (MessageBoxOptions)0);
                if (warn != DialogResult.Yes) return;
            }

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
