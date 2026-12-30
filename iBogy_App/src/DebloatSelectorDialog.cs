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
        private readonly AppLogger _logger;
        private readonly Color _cBg, _cCard, _cBorder, _cText, _cMuted, _cSlate;
        private readonly Color _cOrange = Color.FromArgb(255, 102, 0);
        private readonly Color _cRed    = Color.FromArgb(190, 52, 52);
        private readonly Color _cGreen  = Color.FromArgb(24, 142, 82);
        private readonly Color _cTeal   = Color.FromArgb(18, 128, 140);
        private readonly Color _cAmber  = Color.FromArgb(210, 126, 10);

        // Tab state: 0 = Bloatware (Appx), 1 = Desktop Programs & Leftovers (Deep Uninstall)
        private int _activeTab = 0;
        private bool _desktopLoaded = false;
        private bool _busy = false;
        private bool _closed = false;

        // Tab 1 (Appx Bloatware)
        private List<SystemTasks.InstalledBloatItem> _allAppx = new List<SystemTasks.InstalledBloatItem>();
        private readonly HashSet<string> _checkedAppx = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _suppressAppxCheck = false;

        // Tab 2 (Desktop Programs & Leftovers)
        private List<SystemTasks.DeepUninstallItem> _allDesktop = new List<SystemTasks.DeepUninstallItem>();
        private readonly HashSet<string> _checkedDesktop = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool _suppressDesktopCheck = false;

        private Button _btnTabAppx, _btnTabDesktop;
        private TextBox _txtSearch;
        private Button _btnQuickSel, _btnClearAll, _btnRefresh, _btnAction, _btnCancel;
        private ListView _lvAppx, _lvDesktop;
        private ImageList _imgAppx, _imgDesktop;
        private Panel _pnlDeep;
        private CheckBox _chkDeepClean;
        private Label _lblDesktopHint, _lblStatus, _lblCount;

        public List<SystemTasks.InstalledBloatItem> SelectedItems { get; private set; }
        public bool DeepClean { get { return _chkDeepClean != null && _chkDeepClean.Checked; } }

        public DebloatSelectorDialog(Icon appIcon, bool darkMode, bool arabicMode)
            : this(appIcon, darkMode, arabicMode, null)
        {
        }

        public DebloatSelectorDialog(Icon appIcon, bool darkMode, bool arabicMode, AppLogger logger)
        {
            _dark = darkMode;
            _ar = arabicMode;
            _logger = logger;
            SelectedItems = new List<SystemTasks.InstalledBloatItem>();

            _cBg     = darkMode ? Color.FromArgb(18, 20, 26) : Color.FromArgb(244, 246, 250);
            _cCard   = darkMode ? Color.FromArgb(28, 31, 40) : Color.White;
            _cBorder = darkMode ? Color.FromArgb(52, 58, 72) : Color.FromArgb(214, 220, 232);
            _cText   = darkMode ? Color.FromArgb(238, 241, 248) : Color.FromArgb(26, 30, 40);
            _cMuted  = darkMode ? Color.FromArgb(164, 174, 194) : Color.FromArgb(95, 105, 125);
            _cSlate  = darkMode ? Color.FromArgb(56, 62, 76) : Color.FromArgb(74, 82, 98);

            if (appIcon != null) Icon = appIcon;
            Text = T("Bloatware & Deep Uninstall — iBOGY", "حذف Bloatware والبرامج وبقاياها (Deep Uninstall) — iBOGY");
            ClientSize = new Size(820, 600);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = _cBg;
            ForeColor = _cText;
            Font = new Font("Segoe UI", 9.0f);

            BuildUi();
            FormClosing += (s, e) => { if (_busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
            FormClosed += (s, e) => { _closed = true; };
            Shown += async (s, e) => await LoadAppxAsync();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _closed = true;
                UiHelpers.DisposeImageListSafe(ref _imgAppx);
                UiHelpers.DisposeImageListSafe(ref _imgDesktop);
            }
            base.Dispose(disposing);
        }

        private bool IsAlive() { return !_closed && !IsDisposed && !Disposing; }
        private string T(string en, string ar) { return _ar ? ar : en; }

        private Button MakeBtn(Control parent, string text, int x, int y, int w, int h, Color bg)
        {
            Button b = UiHelpers.MakeFlatButton(text, x, y, w, h, bg, _dark, _ar, 8.5f, true);
            b.RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No;
            parent.Controls.Add(b);
            return b;
        }

        private void BuildUi()
        {
            RightToLeft rtl = _ar ? RightToLeft.Yes : RightToLeft.No;
            ContentAlignment align = ContentAlignment.MiddleLeft;

            // Header
            Panel pnlTop = new Panel { Location = new Point(0, 0), Size = new Size(820, 62), BackColor = _cCard };
            pnlTop.Paint += (s, e) => { using (Pen p = new Pen(_cOrange, 2)) e.Graphics.DrawLine(p, 0, pnlTop.Height - 1, pnlTop.Width, pnlTop.Height - 1); };
            Controls.Add(pnlTop);

            pnlTop.Controls.Add(new Label
            {
                Text = T("Bloatware & Deep Uninstaller", "حذف Bloatware والبرامج العادية وبقاياها (Deep Uninstall)"),
                UseMnemonic = false, RightToLeft = rtl, TextAlign = align,
                Location = new Point(16, 8), Size = new Size(788, 24),
                Font = new Font("Segoe UI Semibold", 11.4f, FontStyle.Bold), ForeColor = _cOrange
            });
            pnlTop.Controls.Add(new Label
            {
                Text = T("Tab 1 removes Microsoft Store/Appx bloatware accurately (zero ghosts). Tab 2 deep-uninstalls EXE programs & cleans orphan leftover folders.",
                         "الواجهة الأولى تحذف تطبيقات الويندوز (Appx) بدقة وبدون عناصر وهمية، والواجهة الثانية تحذف البرامج العادية (EXE) مع تنظيف كل ملفاتها وبقاياها."),
                UseMnemonic = false, RightToLeft = rtl, TextAlign = align,
                Location = new Point(16, 34), Size = new Size(788, 20),
                Font = new Font("Segoe UI", 8.2f), ForeColor = _cMuted
            });

            // 2-Tab Selector Bar
            _btnTabAppx = MakeBtn(this,
                T("1. Windows Bloatware (Appx)", "١. تطبيقات الويندوز (Bloatware / Appx)"),
                _ar ? 414 : 16, 70, 390, 32, _cOrange);
            _btnTabDesktop = MakeBtn(this,
                T("2. Desktop Programs & Leftovers (EXE)", "٢. البرامج العادية وبقاياها (Deep Uninstall)"),
                _ar ? 16 : 414, 70, 390, 32, _cSlate);

            _btnTabAppx.Click += (s, e) => { if (!_busy) SwitchTab(0); };
            _btnTabDesktop.Click += async (s, e) => { if (!_busy) await SwitchTabAsync(1); };

            // Search + Quick Actions Bar
            Controls.Add(new Label
            {
                Text = T("Filter:", "بحث:"),
                UseMnemonic = false, RightToLeft = rtl, TextAlign = align,
                Location = new Point(_ar ? 758 : 16, 113), Size = new Size(46, 22),
                ForeColor = _cMuted, Font = new Font("Segoe UI Semibold", 8.6f)
            });
            _txtSearch = new TextBox
            {
                Location = new Point(_ar ? 486 : 66, 111), Size = new Size(266, 24),
                BackColor = _cCard, ForeColor = _cText, BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.0f), RightToLeft = rtl
            };
            _txtSearch.TextChanged += (s, e) =>
            {
                if (_activeTab == 0) PopulateAppxList();
                else PopulateDesktopList();
            };
            Controls.Add(_txtSearch);

            _btnQuickSel = MakeBtn(this, T("Select Recommended", "تحديد الموصى به"), _ar ? 278 : 342, 109, 198, 28, _cTeal);
            _btnClearAll = MakeBtn(this, T("Uncheck All", "إلغاء التحديد"), _ar ? 140 : 548, 109, 130, 28, _cSlate);
            _btnRefresh  = MakeBtn(this, T("Refresh", "تحديث"), _ar ? 16 : 686, 109, 118, 28, Color.FromArgb(0, 120, 212));

            _btnQuickSel.Click += (s, e) =>
            {
                if (_busy) return;
                if (_activeTab == 0)
                {
                    _checkedAppx.Clear();
                    foreach (var it in _allAppx) if (it.RecommendedRemove) _checkedAppx.Add(it.PackageName);
                    PopulateAppxList();
                }
                else
                {
                    _checkedDesktop.Clear();
                    foreach (var it in _allDesktop) if (it.Kind != SystemTasks.DeepUninstallKind.InstalledProgram) _checkedDesktop.Add(it.Key);
                    PopulateDesktopList();
                }
            };
            _btnClearAll.Click += (s, e) =>
            {
                if (_busy) return;
                if (_activeTab == 0) { _checkedAppx.Clear(); PopulateAppxList(); }
                else { _checkedDesktop.Clear(); PopulateDesktopList(); }
            };
            _btnRefresh.Click += async (s, e) =>
            {
                if (_busy) return;
                if (_activeTab == 0) await LoadAppxAsync();
                else await LoadDesktopAsync();
            };

            // ImageLists & ListViews (RightToLeftLayout=false keeps icons crisp and unflipped!)
            _imgAppx = new ImageList { ImageSize = new Size(22, 22), ColorDepth = ColorDepth.Depth32Bit };
            _lvAppx = new ListView
            {
                Location = new Point(16, 145), Size = new Size(788, 344),
                View = View.Details, CheckBoxes = true, FullRowSelect = true, GridLines = !_dark,
                BackColor = _cCard, ForeColor = _cText, BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 8.9f), SmallImageList = _imgAppx,
                RightToLeftLayout = false
            };
            _lvAppx.Columns.Add(T("Application Name", "اسم البرنامج"), 315);
            _lvAppx.Columns.Add(T("Status / Category", "التصنيف"), 195);
            _lvAppx.Columns.Add(T("Package ID", "معرّف الحزمة"), 250);
            _lvAppx.ItemCheck += (s, e) => { if (_busy) e.NewValue = e.CurrentValue; };
            _lvAppx.ItemChecked += (s, e) =>
            {
                if (_suppressAppxCheck) return;
                var it = e.Item.Tag as SystemTasks.InstalledBloatItem;
                if (it == null) return;
                if (e.Item.Checked) _checkedAppx.Add(it.PackageName);
                else _checkedAppx.Remove(it.PackageName);
                UpdateCountLabel();
            };
            Controls.Add(_lvAppx);

            _imgDesktop = new ImageList { ImageSize = new Size(22, 22), ColorDepth = ColorDepth.Depth32Bit };
            _lvDesktop = new ListView
            {
                Location = new Point(16, 145), Size = new Size(788, 344),
                View = View.Details, CheckBoxes = true, FullRowSelect = true, GridLines = !_dark,
                BackColor = _cCard, ForeColor = _cText, BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 8.9f), SmallImageList = _imgDesktop,
                RightToLeftLayout = false, Visible = false
            };
            _lvDesktop.Columns.Add(T("Program / Leftover Name", "اسم البرنامج أو البقايا"), 270);
            _lvDesktop.Columns.Add(T("Type / Status", "النوع / الحالة"), 185);
            _lvDesktop.Columns.Add(T("Version / Size", "الإصدار / الحجم"), 115);
            _lvDesktop.Columns.Add(T("Location / Publisher", "المسار / الناشر"), 195);
            _lvDesktop.ItemCheck += (s, e) => { if (_busy) e.NewValue = e.CurrentValue; };
            _lvDesktop.ItemChecked += (s, e) =>
            {
                if (_suppressDesktopCheck) return;
                var it = e.Item.Tag as SystemTasks.DeepUninstallItem;
                if (it == null) return;
                if (e.Item.Checked) _checkedDesktop.Add(it.Key);
                else _checkedDesktop.Remove(it.Key);
                UpdateCountLabel();
            };
            Controls.Add(_lvDesktop);

            // Bottom Context Panel (Deep Clean checkbox on Tab 1, Safety Hint on Tab 2)
            _pnlDeep = new Panel { Location = new Point(16, 497), Size = new Size(788, 44), BackColor = _cCard };
            _pnlDeep.Paint += (s, e) => { using (Pen p = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, _pnlDeep.Width - 1, _pnlDeep.Height - 1); };
            Controls.Add(_pnlDeep);

            _chkDeepClean = new CheckBox
            {
                Text = T("Deep Clean — Permanently delete Provisioned system packages, leftover policies & block Windows auto-reinstall",
                         "تنظيف عميق (Deep Clean) — حذف حزمة النظام الأصلية وسياسات التطبيق ومنع الويندوز من إرجاعه نهائياً"),
                UseMnemonic = false, RightToLeft = rtl,
                Location = new Point(12, 10), Size = new Size(764, 24),
                Checked = true, ForeColor = _cOrange,
                Font = new Font("Segoe UI Semibold", 8.6f, FontStyle.Bold), BackColor = Color.Transparent
            };
            _pnlDeep.Controls.Add(_chkDeepClean);

            _lblDesktopHint = new Label
            {
                Text = T("Always previews every leftover folder & registry key for your confirmation before deleting. Core runtimes & system folders stay protected.",
                         "يتم دائماً عرض كل المجلدات والملفات الجانبية ومفاتيح الريجستري للمراجعة والتأكيد قبل حذفها — ملفات النظام وملفات التشغيل الأساسية محمية."),
                UseMnemonic = false, RightToLeft = rtl, TextAlign = align,
                Location = new Point(12, 10), Size = new Size(764, 24),
                ForeColor = _dark ? Color.FromArgb(100, 224, 155) : _cGreen,
                Font = new Font("Segoe UI Semibold", 8.5f), Visible = false
            };
            _pnlDeep.Controls.Add(_lblDesktopHint);

            // Bottom Action Bar
            _lblStatus = new Label
            {
                Text = T("Scanning installed Windows apps ...", "جاري فحص التطبيقات المثبّتة على الجهاز ..."),
                UseMnemonic = false, RightToLeft = rtl, TextAlign = align,
                Location = new Point(_ar ? 500 : 16, 554), Size = new Size(304, 26),
                ForeColor = _cMuted, Font = new Font("Segoe UI", 8.4f)
            };
            Controls.Add(_lblStatus);

            _lblCount = new Label
            {
                Text = "", UseMnemonic = false, RightToLeft = rtl, TextAlign = ContentAlignment.MiddleCenter,
                Location = new Point(_ar ? 360 : 326, 554), Size = new Size(134, 26),
                ForeColor = _cOrange, Font = new Font("Segoe UI Semibold", 8.8f)
            };
            Controls.Add(_lblCount);

            _btnAction = MakeBtn(this, T("Remove Selected Apps", "حذف التطبيقات المحددة"), _ar ? 130 : 466, 550, 224, 34, _cRed);
            _btnCancel = MakeBtn(this, T("Close", "إغلاق"), _ar ? 16 : 698, 550, 106, 34, _cSlate);
            _btnAction.Enabled = false;
            _btnAction.Click += async (s, e) => await OnPrimaryActionAsync();
            _btnCancel.Click += (s, e) => { if (!_busy) Close(); };
            CancelButton = _btnCancel;
        }

        private void SwitchTab(int tab)
        {
            _activeTab = tab;
            _btnTabAppx.BackColor = (tab == 0) ? _cOrange : _cSlate;
            _btnTabDesktop.BackColor = (tab == 1) ? _cOrange : _cSlate;
            _lvAppx.Visible = (tab == 0);
            _lvDesktop.Visible = (tab == 1);
            _chkDeepClean.Visible = (tab == 0);
            _lblDesktopHint.Visible = (tab == 1);
            _btnQuickSel.Text = (tab == 0) ? T("Select Recommended", "تحديد الموصى به") : T("Select Leftovers Only", "تحديد البقايا فقط");
            _btnAction.Text = (tab == 0) ? T("Remove Selected Bloatware", "حذف Bloatware المحدد") : T("Deep Uninstall Selected", "حذف عميق للمحدد (Deep)");
            if (tab == 0 && _allAppx.Count > 0)
            {
                _lblStatus.Text = T(string.Format("Found {0} removable Windows apps.", _allAppx.Count),
                                    string.Format("تم العثور على {0} تطبيقاً مثبتاً بالفعل.", _allAppx.Count));
            }
            else if (tab == 1 && _desktopLoaded)
            {
                int leftovers = 0;
                foreach (var it in _allDesktop) if (it.Kind != SystemTasks.DeepUninstallKind.InstalledProgram) leftovers++;
                _lblStatus.Text = T(string.Format("Found {0} programs & {1} leftover(s).", _allDesktop.Count - leftovers, leftovers),
                                    string.Format("تم العثور على {0} برنامج و {1} من البقايا.", _allDesktop.Count - leftovers, leftovers));
            }
            UpdateCountLabel();
        }

        private async Task SwitchTabAsync(int tab)
        {
            SwitchTab(tab);
            if (tab == 1 && !_desktopLoaded)
                await LoadDesktopAsync();
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _btnTabAppx.Enabled = !busy;
            _btnTabDesktop.Enabled = !busy;
            _btnQuickSel.Enabled = !busy;
            _btnClearAll.Enabled = !busy;
            _btnRefresh.Enabled = !busy;
            _btnCancel.Enabled = !busy;
            _txtSearch.ReadOnly = busy;
            if (busy) _btnAction.Enabled = false;
            else UpdateCountLabel();
        }

        private void UpdateCountLabel()
        {
            if (!IsAlive()) return;
            int cnt = (_activeTab == 0) ? _checkedAppx.Count : _checkedDesktop.Count;
            _lblCount.Text = T(string.Format("Selected: {0}", cnt), string.Format("المحدد: {0}", cnt));
            _btnAction.Enabled = (!_busy && cnt > 0);
        }

        private async Task LoadAppxAsync()
        {
            SetBusy(true);
            _lblStatus.Text = T("Scanning installed Windows apps (Appx)...", "جاري فحص تطبيقات الويندوز (Appx)...");
            try
            {
                var scanned = await SystemTasks.GetInstalledRemovableAppsAsync();
                if (!IsAlive() || _imgAppx == null) return;
                _allAppx = scanned;
                _checkedAppx.Clear();
                Color cardBg = _cCard;
                var extracted = await Task.Run(() =>
                {
                    var list = new List<Tuple<string, Bitmap>>();
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var it in scanned)
                    {
                        if (!seen.Add(it.PackageName)) continue;
                        try { list.Add(Tuple.Create(it.PackageName, ExtractAppIconBitmap(it, cardBg))); } catch { }
                    }
                    return list;
                });
                if (!IsAlive() || _imgAppx == null)
                {
                    foreach (var p in extracted) { try { p.Item2.Dispose(); } catch { } }
                    return;
                }
                foreach (var it in _allAppx) if (it.RecommendedRemove) _checkedAppx.Add(it.PackageName);
                _lvAppx.BeginUpdate();
                try
                {
                    _lvAppx.Items.Clear();
                    UiHelpers.ClearImageListSafe(_imgAppx);
                    foreach (var p in extracted)
                    {
                        if (!_imgAppx.Images.ContainsKey(p.Item1)) _imgAppx.Images.Add(p.Item1, p.Item2);
                        else { try { p.Item2.Dispose(); } catch { } }
                    }
                }
                finally { _lvAppx.EndUpdate(); }
                PopulateAppxList();
                _lblStatus.Text = T(string.Format("Found {0} removable Windows apps.", _allAppx.Count),
                                    string.Format("تم العثور على {0} تطبيقاً مثبتاً بالفعل.", _allAppx.Count));
            }
            catch (Exception ex)
            {
                if (IsAlive()) _lblStatus.Text = T("Scan error: ", "خطأ بالفحص: ") + ex.Message;
            }
            finally { if (IsAlive()) SetBusy(false); }
        }

        private async Task LoadDesktopAsync()
        {
            SetBusy(true);
            _lblStatus.Text = T("Scanning desktop programs & leftover caches...", "جاري فحص البرامج العادية وبقايا البرامج...");
            try
            {
                var scanned = await SystemTasks.ScanDesktopProgramsAndLeftoversAsync();
                if (!IsAlive() || _imgDesktop == null) return;
                _allDesktop = scanned;
                _desktopLoaded = true;
                _checkedDesktop.Clear();
                Color cardBg = _cCard;
                var extracted = await Task.Run(() =>
                {
                    var list = new List<Tuple<string, Bitmap>>();
                    foreach (var it in scanned)
                    {
                        try { list.Add(Tuple.Create(it.Key, ExtractDesktopIconBitmap(it, cardBg))); } catch { }
                    }
                    return list;
                });
                if (!IsAlive() || _imgDesktop == null)
                {
                    foreach (var p in extracted) { try { p.Item2.Dispose(); } catch { } }
                    return;
                }
                _lvDesktop.BeginUpdate();
                try
                {
                    _lvDesktop.Items.Clear();
                    UiHelpers.ClearImageListSafe(_imgDesktop);
                    foreach (var p in extracted)
                    {
                        if (!_imgDesktop.Images.ContainsKey(p.Item1)) _imgDesktop.Images.Add(p.Item1, p.Item2);
                        else { try { p.Item2.Dispose(); } catch { } }
                    }
                }
                finally { _lvDesktop.EndUpdate(); }
                PopulateDesktopList();
                int leftovers = 0;
                foreach (var it in _allDesktop) if (it.Kind != SystemTasks.DeepUninstallKind.InstalledProgram) leftovers++;
                _lblStatus.Text = T(string.Format("Found {0} programs & {1} leftover(s).", _allDesktop.Count - leftovers, leftovers),
                                    string.Format("تم العثور على {0} برنامج و {1} من البقايا.", _allDesktop.Count - leftovers, leftovers));
            }
            catch (Exception ex)
            {
                if (IsAlive()) _lblStatus.Text = T("Scan error: ", "خطأ بالفحص: ") + ex.Message;
            }
            finally { if (IsAlive()) SetBusy(false); }
        }

        private void PopulateAppxList()
        {
            if (!IsAlive()) return;
            string q = (_txtSearch.Text ?? "").Trim();
            _suppressAppxCheck = true;
            _lvAppx.BeginUpdate();
            try
            {
                _lvAppx.Items.Clear();
                foreach (var it in _allAppx)
                {
                    if (!string.IsNullOrEmpty(q) &&
                        it.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                        it.PackageName.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;

                    string tag = it.RecommendedRemove
                        ? T("Bloatware (Recommended)", "برنامج زائد (موصى بحذفه)")
                        : (it.IsProtected ? T("Protected Essential App", "تطبيق أساسي محمي") : T("Optional App", "تطبيق اختياري"));
                    var lvi = new ListViewItem(it.DisplayName);
                    if (_imgAppx.Images.ContainsKey(it.PackageName)) lvi.ImageKey = it.PackageName;
                    lvi.SubItems.Add(tag);
                    lvi.SubItems.Add(it.PackageName);
                    lvi.Tag = it;
                    lvi.Checked = _checkedAppx.Contains(it.PackageName);
                    if (it.RecommendedRemove) lvi.ForeColor = _dark ? Color.FromArgb(255, 160, 100) : Color.FromArgb(180, 60, 0);
                    else if (it.IsProtected) lvi.ForeColor = _dark ? Color.FromArgb(110, 220, 155) : _cGreen;
                    else lvi.ForeColor = _cText;
                    _lvAppx.Items.Add(lvi);
                }
            }
            finally { _lvAppx.EndUpdate(); _suppressAppxCheck = false; }
            UpdateCountLabel();
        }

        private void PopulateDesktopList()
        {
            if (!IsAlive()) return;
            string q = (_txtSearch.Text ?? "").Trim();
            _suppressDesktopCheck = true;
            _lvDesktop.BeginUpdate();
            try
            {
                _lvDesktop.Items.Clear();
                foreach (var it in _allDesktop)
                {
                    if (!string.IsNullOrEmpty(q) &&
                        it.DisplayName.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                        (it.Publisher ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                        (it.InstallLocation ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;

                    string kindTxt = it.Kind == SystemTasks.DeepUninstallKind.BrokenRegistryLeftover
                        ? T("Broken Uninstall Leftover", "بقايا تسجيل برنامج محذوف")
                        : (it.Kind == SystemTasks.DeepUninstallKind.OrphanFolderCache
                            ? T("Orphan Leftover Folder", "مجلد بقايا يتيم (بدون EXE)")
                            : T("Installed Program", "برنامج مثبّت"));
                    string szTxt = !string.IsNullOrEmpty(it.Version)
                        ? it.Version
                        : (it.EstimatedBytes > 0 ? NativeHelpers.FormatSize(it.EstimatedBytes) : "—");
                    if (it.Kind == SystemTasks.DeepUninstallKind.OrphanFolderCache && it.EstimatedBytes > 0)
                        szTxt = NativeHelpers.FormatSize(it.EstimatedBytes);

                    var lvi = new ListViewItem(it.DisplayName);
                    if (_imgDesktop.Images.ContainsKey(it.Key)) lvi.ImageKey = it.Key;
                    lvi.SubItems.Add(kindTxt);
                    lvi.SubItems.Add(szTxt);
                    lvi.SubItems.Add(!string.IsNullOrEmpty(it.InstallLocation) ? it.InstallLocation : it.Publisher);
                    lvi.Tag = it;
                    lvi.Checked = _checkedDesktop.Contains(it.Key);
                    if (it.Kind == SystemTasks.DeepUninstallKind.BrokenRegistryLeftover)
                        lvi.ForeColor = _dark ? Color.FromArgb(255, 130, 120) : _cRed;
                    else if (it.Kind == SystemTasks.DeepUninstallKind.OrphanFolderCache)
                        lvi.ForeColor = _dark ? Color.FromArgb(255, 196, 100) : _cAmber;
                    else
                        lvi.ForeColor = _cText;
                    _lvDesktop.Items.Add(lvi);
                }
            }
            finally { _lvDesktop.EndUpdate(); _suppressDesktopCheck = false; }
            UpdateCountLabel();
        }

        private async Task OnPrimaryActionAsync()
        {
            if (_busy) return;
            if (_activeTab == 0) await ExecuteAppxRemovalAsync();
            else await ExecuteDesktopDeepUninstallAsync();
        }

        private async Task ExecuteAppxRemovalAsync()
        {
            var picked = new List<SystemTasks.InstalledBloatItem>();
            int protectedPicked = 0;
            foreach (var it in _allAppx)
            {
                if (_checkedAppx.Contains(it.PackageName))
                {
                    picked.Add(it);
                    if (it.IsProtected) protectedPicked++;
                }
            }
            if (picked.Count == 0) return;

            if (protectedPicked > 0)
            {
                DialogResult warn = MessageBox.Show(this,
                    T(string.Format("You selected {0} Protected Essential app(s). Are you sure?", protectedPicked),
                      string.Format("لقد حدّدت {0} تطبيقاً أساسياً محمياً. هل أنت متأكد من حذفه؟", protectedPicked)),
                    T("Confirm Removal", "تأكيد الحذف"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (warn != DialogResult.Yes) return;
            }

            if (_logger == null)
            {
                SelectedItems = picked;
                DialogResult = DialogResult.OK;
                Close();
                return;
            }

            SetBusy(true);
            _lblStatus.Text = T("Removing selected Windows apps...", "جاري حذف التطبيقات المحددة...");
            bool deep = DeepClean;
            try
            {
                await Task.Run(() => SystemTasks.RemoveSelectedAppsAsync(picked, deep, _logger));
            }
            finally
            {
                if (IsAlive()) SetBusy(false);
            }
            if (IsAlive()) await LoadAppxAsync();
        }

        private async Task ExecuteDesktopDeepUninstallAsync()
        {
            var picked = new List<SystemTasks.DeepUninstallItem>();
            foreach (var it in _allDesktop) if (_checkedDesktop.Contains(it.Key)) picked.Add(it);
            if (picked.Count == 0) return;

            SetBusy(true);
            var leftoverPaths = new List<string>();
            var leftoverRegKeys = new List<string>();
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                // 1) Run official uninstallers for real installed programs first
                foreach (var it in picked)
                {
                    if (it.Kind != SystemTasks.DeepUninstallKind.InstalledProgram) continue;
                    _lblStatus.Text = T("Uninstalling: ", "جاري إزالة: ") + it.DisplayName;
                    try
                    {
                        if (it.IsMsi && !string.IsNullOrEmpty(it.MsiProductCode))
                        {
                            string msi = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
                            await NativeHelpers.RunInteractiveProcessAsync(msi, "/x " + it.MsiProductCode + " /qb /norestart", 600, _logger, "Uninstalling " + it.DisplayName);
                        }
                        else if (!string.IsNullOrEmpty(it.UninstallString) || !string.IsNullOrEmpty(it.QuietUninstallString))
                        {
                            string exe, args;
                            string cmd = !string.IsNullOrEmpty(it.UninstallString) ? it.UninstallString : it.QuietUninstallString;
                            if (SystemTasks.SplitCommandExeAndArgs(cmd, out exe, out args))
                                await NativeHelpers.RunInteractiveProcessAsync(exe, args, 600, _logger, "Uninstalling " + it.DisplayName);
                        }
                    }
                    catch { }
                }

                // 2) Scan ALL remaining leftover folders/files/registry keys for selected items
                _lblStatus.Text = T("Scanning remaining leftover files & registry keys...", "جاري فحص البقايا والملفات الجانبية...");
                await Task.Run(() =>
                {
                    foreach (var it in picked)
                    {
                        foreach (string p in SystemTasks.FindLeftoverPathsForApp(it))
                            if (seenPaths.Add(p)) leftoverPaths.Add(p);

                        // Never delete an InstalledProgram's Uninstall key if the user cancelled its wizard and the app is still on disk!
                        bool stillInstalled = (it.Kind == SystemTasks.DeepUninstallKind.InstalledProgram)
                            && ((!string.IsNullOrEmpty(it.InstallLocation) && SystemTasks.FolderContainsAnyExe(it.InstallLocation))
                                || (!string.IsNullOrEmpty(it.IconSourcePath) && File.Exists(it.IconSourcePath)));
                        if (!stillInstalled)
                        {
                            foreach (string k in SystemTasks.FindLeftoverRegistryKeysForApp(it))
                                if (seenKeys.Add(k)) leftoverRegKeys.Add(k);
                        }
                    }
                });

                OnlinePackageManager.ResetInstalledAppsCache();

                if (!IsAlive()) return;
                if (leftoverPaths.Count == 0 && leftoverRegKeys.Count == 0)
                {
                    MessageBox.Show(this,
                        T("Finished! No leftover folders or registry entries remain.", "تم بنجاح! لا توجد أي ملفات أو بقايا متبقية."),
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    bool confirmed = ShowLeftoversConfirmDialog(leftoverPaths, leftoverRegKeys);
                    if (confirmed)
                    {
                        long freed = await Task.Run(() => SystemTasks.DeleteConfirmedLeftovers(leftoverPaths, leftoverRegKeys, _logger));
                        if (IsAlive())
                        {
                            MessageBox.Show(this,
                                T(string.Format("Deep cleanup complete! Freed {0}.", NativeHelpers.FormatSize(freed)),
                                  string.Format("تم التنظيف العميق بنجاح! تم توفير مساحة {0}.", NativeHelpers.FormatSize(freed))),
                                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                    }
                }
            }
            finally
            {
                if (IsAlive()) SetBusy(false);
            }
            if (IsAlive()) await LoadDesktopAsync();
        }

        private bool ShowLeftoversConfirmDialog(List<string> paths, List<string> regKeys)
        {
            using (Form pf = new Form())
            {
                pf.AutoScaleMode = AutoScaleMode.None;
                pf.Text = T("Confirm Deep Clean Leftovers", "تأكيد حذف البقايا والملفات الجانبية");
                pf.ClientSize = new Size(640, 420);
                pf.StartPosition = FormStartPosition.CenterParent;
                pf.FormBorderStyle = FormBorderStyle.FixedDialog;
                pf.MaximizeBox = false;
                pf.MinimizeBox = false;
                pf.BackColor = _cBg;
                pf.ForeColor = _cText;
                pf.Icon = Icon;

                pf.Controls.Add(new Label
                {
                    Text = T(string.Format("Found {0} leftover folder(s)/file(s) and {1} registry key(s). Review before deleting:", paths.Count, regKeys.Count),
                             string.Format("تم العثور على {0} مجلد/ملف متبقي و {1} مفتاح ريجستري. راجع القائمة قبل الحذف:", paths.Count, regKeys.Count)),
                    UseMnemonic = false, RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No,
                    Location = new Point(14, 12), Size = new Size(612, 24),
                    Font = new Font("Segoe UI Semibold", 9.0f), ForeColor = _cOrange
                });

                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                foreach (string p in paths) sb.AppendLine("[FOLDER/FILE] " + p);
                foreach (string k in regKeys) sb.AppendLine("[REGISTRY]    " + k);

                TextBox tb = new TextBox
                {
                    Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                    Location = new Point(14, 42), Size = new Size(612, 316),
                    BackColor = _cCard, ForeColor = _cText, Font = new Font("Consolas", 8.6f),
                    Text = sb.ToString()
                };
                pf.Controls.Add(tb);

                Button btnDel = MakeBtn(pf, T("Delete All Leftovers", "حذف كل البقايا"), _ar ? 160 : 316, 370, 196, 36, _cRed);
                Button btnSkip = MakeBtn(pf, T("Skip Leftovers", "تخطي"), _ar ? 14 : 522, 370, 104, 36, _cSlate);
                bool ok = false;
                btnDel.Click += (s, e) => { ok = true; pf.Close(); };
                btnSkip.Click += (s, e) => { ok = false; pf.Close(); };
                pf.CancelButton = btnSkip;
                pf.ShowDialog(this);
                return ok;
            }
        }

        private static Bitmap ExtractDesktopIconBitmap(SystemTasks.DeepUninstallItem it, Color bg)
        {
            if (!string.IsNullOrEmpty(it.IconSourcePath) && File.Exists(it.IconSourcePath))
            {
                try
                {
                    using (Icon ic = Icon.ExtractAssociatedIcon(it.IconSourcePath))
                    {
                        if (ic != null)
                        {
                            Bitmap b = new Bitmap(22, 22, PixelFormat.Format32bppArgb);
                            using (Graphics g = Graphics.FromImage(b))
                            {
                                g.Clear(bg);
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.SmoothingMode = SmoothingMode.HighQuality;
                                g.DrawIcon(ic, new Rectangle(0, 0, 22, 22));
                            }
                            return b;
                        }
                    }
                }
                catch { }
            }
            Color badge = it.Kind == SystemTasks.DeepUninstallKind.BrokenRegistryLeftover ? Color.FromArgb(190, 52, 52)
                        : (it.Kind == SystemTasks.DeepUninstallKind.OrphanFolderCache ? Color.FromArgb(210, 126, 10) : Color.FromArgb(62, 114, 196));
            return DrawFallbackLetterBadge(it.DisplayName, badge, bg);
        }

        internal static bool AnalyzeIconPixels(byte[] bgra, int pixelCount, bool bgIsDark, out bool hasAlpha, out bool needLightPlate)
        {
            hasAlpha = false;
            needLightPlate = false;
            if (bgra == null || pixelCount <= 0 || bgra.Length < pixelCount * 4) return false;

            int len = pixelCount * 4;
            for (int i = 3; i < len; i += 4)
            {
                if (bgra[i] != 0) { hasAlpha = true; break; }
            }

            int opaqueDarkPx = 0;
            int transparentPx = 0;
            int visiblePx = 0;
            int maxLuma = 0;
            for (int i = 0; i < len; i += 4)
            {
                byte bb = bgra[i], gg = bgra[i + 1], rr = bgra[i + 2];
                byte effA = hasAlpha ? bgra[i + 3] : (byte)255;
                if (effA < 40) transparentPx++;
                else
                {
                    visiblePx++;
                    int luma = (rr * 299 + gg * 587 + bb * 114) / 1000;
                    if (luma > maxLuma) maxLuma = luma;
                    if (effA > 200 && luma < 38) opaqueDarkPx++;
                }
            }

            // Reject blank, all-zero (0,0,0,0) !hasAlpha, or solid-black tiles (e.g. aimgr with or without 1-2px margin)
            if (visiblePx < 8) return false;
            if (!hasAlpha && maxLuma < 45) return false;
            if (opaqueDarkPx >= (pixelCount * 60) / 100 && maxLuma < 45) return false;

            needLightPlate = hasAlpha && bgIsDark && transparentPx >= (pixelCount * 20) / 100 && maxLuma < 55;
            return true;
        }

        private static Bitmap CompositeHbitmapToCard(IntPtr hbm, int size, Color bg)
        {
            BITMAP bm;
            if (GetObject(hbm, Marshal.SizeOf(typeof(BITMAP)), out bm) == 0 || bm.bmWidth <= 0 || bm.bmHeight <= 0)
                return null;

            int w = bm.bmWidth;
            int h = bm.bmHeight;
            BITMAPINFO bi = new BITMAPINFO();
            bi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bi.bmiHeader.biWidth = w;
            bi.bmiHeader.biHeight = -h;
            bi.bmiHeader.biPlanes = 1;
            bi.bmiHeader.biBitCount = 32;
            bi.bmiHeader.biCompression = 0;

            byte[] pixels = new byte[w * h * 4];
            IntPtr hdc = GetDC(IntPtr.Zero);
            int lines = 0;
            try { lines = GetDIBits(hdc, hbm, 0, (uint)h, pixels, ref bi, 0); }
            finally { ReleaseDC(IntPtr.Zero, hdc); }
            if (lines <= 0) return null;

            bool hasAlpha, needLightPlate;
            if (!AnalyzeIconPixels(pixels, w * h, bg.R < 60, out hasAlpha, out needLightPlate))
                return null;

            using (Bitmap raw = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                BitmapData bd = raw.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                try
                {
                    if (!hasAlpha)
                    {
                        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
                    }
                    Marshal.Copy(pixels, 0, bd.Scan0, pixels.Length);
                }
                finally { raw.UnlockBits(bd); }

                Bitmap outBmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(outBmp))
                {
                    g.Clear(needLightPlate ? Color.FromArgb(232, 236, 244) : bg);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(raw, new Rectangle(0, 0, size, size));
                }
                return outBmp;
            }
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
                        using (Bitmap probe = new Bitmap(iconSize, iconSize, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics pg = Graphics.FromImage(probe))
                            {
                                pg.Clear(Color.Transparent);
                                pg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                pg.DrawImage(src, new Rectangle(0, 0, iconSize, iconSize));
                            }
                            byte[] pbuf = new byte[iconSize * iconSize * 4];
                            BitmapData pbd = probe.LockBits(new Rectangle(0, 0, iconSize, iconSize), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                            try { Marshal.Copy(pbd.Scan0, pbuf, 0, pbuf.Length); }
                            finally { probe.UnlockBits(pbd); }

                            bool hasAlphaPng, needPlate;
                            if (AnalyzeIconPixels(pbuf, iconSize * iconSize, bg.R < 60, out hasAlphaPng, out needPlate))
                            {
                                Bitmap outBmp = new Bitmap(iconSize, iconSize, PixelFormat.Format32bppArgb);
                                using (Graphics g = Graphics.FromImage(outBmp))
                                {
                                    g.Clear(needPlate ? Color.FromArgb(232, 236, 244) : bg);
                                    g.DrawImage(probe, 0, 0);
                                }
                                return outBmp;
                            }
                        }
                    }
                }
                catch { }
            }

            Color accent = it.RecommendedRemove ? _cOrange : (it.IsProtected ? _cGreen : _cTeal);
            return DrawFallbackLetterBadge(it.DisplayName, accent, bg);
        }

        private static Bitmap DrawFallbackLetterBadge(string name, Color badgeColor, Color cardBg)
        {
            Bitmap b = new Bitmap(22, 22, PixelFormat.Format32bppArgb);
            string ch = !string.IsNullOrWhiteSpace(name) ? name.Trim().Substring(0, 1).ToUpperInvariant() : "A";
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(cardBg);
                using (SolidBrush br = new SolidBrush(badgeColor)) g.FillRectangle(br, 1, 1, 20, 20);
                using (Font f = new Font("Segoe UI Bold", 9.0f, FontStyle.Bold))
                using (SolidBrush tb = new SolidBrush(Color.White))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(ch, f, tb, new RectangleF(0, 0, 22, 22), sf);
            }
            return b;
        }
    }
}
