using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace iBogy
{
    public static class WallpaperHelper
    {
        public class ResolutionPreset
        {
            public int Width;
            public int Height;
            public string LabelEn;
            public string LabelAr;
            public string FileTag;

            public ResolutionPreset(int w, int h, string en, string ar, string tag)
            {
                Width = w; Height = h; LabelEn = en; LabelAr = ar; FileTag = tag;
            }
        }

        public static readonly ResolutionPreset[] StandardPresets = new ResolutionPreset[]
        {
            new ResolutionPreset(1366,  768, "1366 x 768  (HD Laptop 16:9)",       "1366 × 768  (لابتوب HD)",        "1366x768_HD"),
            new ResolutionPreset(1920, 1080, "1920 x 1080 (Full HD 16:9)",         "1920 × 1080 (Full HD قياسي)",    "1920x1080_FHD"),
            new ResolutionPreset(1920, 1200, "1920 x 1200 (WUXGA 16:10 Laptop)",   "1920 × 1200 (لابتوب 16:10)",     "1920x1200_16x10"),
            new ResolutionPreset(2560, 1440, "2560 x 1440 (2K QHD 16:9)",          "2560 × 1440 (دقة 2K QHD)",       "2560x1440_2K_QHD"),
            new ResolutionPreset(2560, 1600, "2560 x 1600 (2.5K 16:10 Laptop)",    "2560 × 1600 (لابتوب 2.5K)",      "2560x1600_16x10"),
            new ResolutionPreset(3440, 1440, "3440 x 1440 (Ultrawide 21:9)",       "3440 × 1440 (شاشة عريضة 21:9)",  "3440x1440_Ultrawide"),
            new ResolutionPreset(3840, 2160, "3840 x 2160 (4K UHD 16:9)",          "3840 × 2160 (دقة 4K فائقة)",     "3840x2160_4K_UHD")
        };

        private const int ENUM_CURRENT_SETTINGS = -1;
        private const int SPI_SETDESKWALLPAPER = 0x0014;
        private const int SPIF_UPDATEINIFILE = 0x01;
        private const int SPIF_SENDWININICHANGE = 0x02;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
            public int dmICMMethod;
            public int dmICMIntent;
            public int dmMediaType;
            public int dmDitherType;
            public int dmReserved1;
            public int dmReserved2;
            public int dmPanningWidth;
            public int dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);

        public static Size GetPhysicalPrimaryScreenResolution()
        {
            try
            {
                DEVMODE dm = new DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm) && dm.dmPelsWidth >= 640 && dm.dmPelsHeight >= 480)
                    return new Size(dm.dmPelsWidth, dm.dmPelsHeight);
            }
            catch { }

            try
            {
                Rectangle b = Screen.PrimaryScreen.Bounds;
                if (b.Width >= 640 && b.Height >= 480)
                    return new Size(b.Width, b.Height);
            }
            catch { }

            return new Size(1920, 1080);
        }

        private static Bitmap LoadEmbeddedBitmap(string resourceName)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(resourceName))
            {
                if (s == null) return null;
                using (Image img = Image.FromStream(s))
                    return new Bitmap(img);
            }
        }

        public static Bitmap RenderWallpaper(int width, int height)
        {
            if (width < 640) width = 1920;
            if (height < 360) height = 1080;

            Bitmap canvas = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;

                // Sleek pure matte charcoal-black (#111111) - zero gradient banding on IPS/OLED panels
                g.Clear(Color.FromArgb(17, 17, 17));

                using (Bitmap logo = LoadEmbeddedBitmap("wallpaper_logo_hd.png"))
                {
                    if (logo != null)
                    {
                        int targetW = (int)Math.Round(Math.Min(width * 0.31, height * 0.55));
                        int targetH = (int)Math.Round(targetW * (logo.Height / (double)logo.Width));
                        int x = (int)Math.Round((width - targetW) / 2.0);
                        int y = (int)Math.Round((height - targetH) / 2.0 - (height * 0.015));
                        g.DrawImage(logo, x, y, targetW, targetH);
                    }
                }

                using (Bitmap contact = LoadEmbeddedBitmap("wallpaper_contact_hd.png"))
                {
                    if (contact != null)
                    {
                        int targetH = (int)Math.Round(height * 0.145);
                        int targetW = (int)Math.Round(targetH * (contact.Width / (double)contact.Height));
                        int marginR = (int)Math.Round(width * 0.032);
                        int marginB = (int)Math.Round(height * 0.082);
                        int x = width - targetW - marginR;
                        int y = height - targetH - marginB;
                        g.DrawImage(contact, x, y, targetW, targetH);
                    }
                }
            }
            return canvas;
        }

        public static bool ApplyWallpaper(int width, int height, AppLogger logger, out string savedPath)
        {
            savedPath = "";
            try
            {
                string wpDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "iBogy", "Wallpaper");
                Directory.CreateDirectory(wpDir);

                savedPath = Path.Combine(wpDir, string.Format("iBogy_Wallpaper_{0}x{1}.png", width, height));
                using (Bitmap bmp = RenderWallpaper(width, height))
                    bmp.Save(savedPath, ImageFormat.Png);

                try
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
                    {
                        if (key != null)
                        {
                            key.SetValue("WallpaperStyle", "10", RegistryValueKind.String); // Fill
                            key.SetValue("TileWallpaper", "0", RegistryValueKind.String);
                        }
                    }
                }
                catch { }

                bool ok = SystemParametersInfo(SPI_SETDESKWALLPAPER, 0, savedPath, SPIF_UPDATEINIFILE | SPIF_SENDWININICHANGE);
                if (logger != null)
                {
                    if (ok) logger.Ok(string.Format("Applied iBOGY HD Wallpaper ({0}x{1}) -> {2}", width, height, savedPath));
                    else logger.Warn("Wallpaper saved to " + savedPath + " but Windows returned false from SystemParametersInfo.");
                }
                return ok;
            }
            catch (Exception ex)
            {
                if (logger != null) logger.Warn("Wallpaper apply failed: " + ex.Message);
                return false;
            }
        }

        public static int ExportAllResolutions(string targetDir, AppLogger logger)
        {
            Directory.CreateDirectory(targetDir);
            int count = 0;
            foreach (ResolutionPreset p in StandardPresets)
            {
                string file = Path.Combine(targetDir, "iBogy_Wallpaper_" + p.FileTag + ".png");
                using (Bitmap bmp = RenderWallpaper(p.Width, p.Height))
                    bmp.Save(file, ImageFormat.Png);
                count++;
            }
            if (logger != null)
                logger.Ok(string.Format("Exported {0} iBOGY HD/2K/4K/Ultrawide wallpapers to: {1}", count, targetDir));
            return count;
        }
    }

    public class WallpaperDialog : Form
    {
        private readonly bool _dark;
        private readonly bool _ar;
        private readonly AppLogger _logger;
        private readonly Size _nativeRes;
        private ComboBox _cmbRes;
        private PictureBox _picPreview;
        private Label _lblStatus;
        private Button _btnApply;
        private Button _btnExport;
        private Button _btnClose;

        public bool WallpaperApplied { get; private set; }

        private class ResOption
        {
            public int Width;
            public int Height;
            public string Text;
            public override string ToString() { return Text; }
        }

        public WallpaperDialog(AppLogger logger, Icon icon, bool darkMode, bool arabicMode, bool isPostRunPrompt)
        {
            _logger = logger;
            _dark = darkMode;
            _ar = arabicMode;
            _nativeRes = WallpaperHelper.GetPhysicalPrimaryScreenResolution();

            Color cBg     = _dark ? Color.FromArgb(20, 21, 26)  : Color.FromArgb(246, 247, 250);
            Color cCard   = _dark ? Color.FromArgb(30, 32, 39)  : Color.White;
            Color cBorder = _dark ? Color.FromArgb(48, 51, 63)  : Color.FromArgb(220, 224, 232);
            Color cText   = _dark ? Color.FromArgb(240, 242, 246) : Color.FromArgb(26, 29, 36);
            Color cMuted  = _dark ? Color.FromArgb(156, 163, 180) : Color.FromArgb(95, 103, 120);
            Color cOrange = Color.FromArgb(249, 98, 25);
            Color cSlate  = _dark ? Color.FromArgb(52, 55, 68)  : Color.FromArgb(62, 68, 82);

            Text = _ar
                ? (isPostRunPrompt ? "خلفية شاشة iBOGY الرسمية" : "خلفية iBOGY عالية الجودة (HD → 4K)")
                : (isPostRunPrompt ? "Official iBOGY HD Wallpaper" : "iBOGY HD Wallpaper (HD -> 4K)");
            Icon = icon;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(584, 518);
            BackColor = cBg;
            ForeColor = cText;
            Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            RightToLeft = _ar ? RightToLeft.Yes : RightToLeft.No;
            RightToLeftLayout = _ar;

            Label lblTitle = new Label
            {
                Location = new Point(20, 14),
                Size = new Size(544, 28),
                Font = new Font("Segoe UI", 12.2f, FontStyle.Bold),
                ForeColor = cOrange,
                Text = _ar
                    ? (isPostRunPrompt ? "هل تحب تعيين خلفية شاشة iBOGY الرسمية؟" : "خلفية شاشة iBOGY عالية الجودة (تلقائي حسب شاشتك)")
                    : (isPostRunPrompt ? "Would you like to set the official iBOGY HD wallpaper?" : "Official iBOGY HD Desktop Wallpaper")
            };
            Controls.Add(lblTitle);

            Label lblSub = new Label
            {
                Location = new Point(20, 44),
                Size = new Size(544, 34),
                Font = new Font("Segoe UI", 8.6f),
                ForeColor = cMuted,
                Text = _ar
                    ? string.Format("دقة شاشتك المكتشفة تلقائياً: {0} × {1} — تُرسم الخلفية بدقة شاشة أصلية بدون أي تمطيط أو بكسلة، ويمكنك حفظ كل المقاسات (HD / 2K / 4K / Ultrawide).", _nativeRes.Width, _nativeRes.Height)
                    : string.Format("Auto-detected screen resolution: {0} x {1} — rendered pixel-perfect for your monitor with zero stretching, or export all 7 HD/2K/4K/Ultrawide sizes.", _nativeRes.Width, _nativeRes.Height)
            };
            Controls.Add(lblSub);

            // Preview frame (544 x 306 = exact 16:9 preview)
            Panel previewCard = new Panel
            {
                Location = new Point(20, 86),
                Size = new Size(544, 306),
                BackColor = Color.FromArgb(17, 17, 17),
                BorderStyle = BorderStyle.FixedSingle
            };
            Controls.Add(previewCard);

            _picPreview = new PictureBox
            {
                Dock = DockStyle.Fill,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.FromArgb(17, 17, 17)
            };
            previewCard.Controls.Add(_picPreview);

            // Render crisp preview
            try { _picPreview.Image = WallpaperHelper.RenderWallpaper(960, 540); }
            catch { }

            // Resolution selector row
            Label lblRes = new Label
            {
                Location = new Point(20, 404),
                Size = new Size(148, 24),
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
                ForeColor = cText,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = _ar ? "مقاس الخلفية:" : "Wallpaper Resolution:"
            };
            Controls.Add(lblRes);

            _cmbRes = new ComboBox
            {
                Location = new Point(172, 403),
                Size = new Size(392, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = cCard,
                ForeColor = cText,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.8f)
            };

            _cmbRes.Items.Add(new ResOption
            {
                Width = _nativeRes.Width,
                Height = _nativeRes.Height,
                Text = _ar
                    ? string.Format("تلقائي — مقاس شاشتك الحالي ({0} × {1})  ★ الأفضل", _nativeRes.Width, _nativeRes.Height)
                    : string.Format("Auto — Your Native Screen ({0} x {1})  ★ Recommended", _nativeRes.Width, _nativeRes.Height)
            });
            foreach (WallpaperHelper.ResolutionPreset p in WallpaperHelper.StandardPresets)
            {
                _cmbRes.Items.Add(new ResOption
                {
                    Width = p.Width,
                    Height = p.Height,
                    Text = _ar ? p.LabelAr : p.LabelEn
                });
            }
            _cmbRes.SelectedIndex = 0;
            Controls.Add(_cmbRes);

            _lblStatus = new Label
            {
                Location = new Point(20, 434),
                Size = new Size(544, 22),
                Font = new Font("Segoe UI", 8.3f, FontStyle.Bold),
                ForeColor = Color.FromArgb(30, 180, 96),
                Text = ""
            };
            Controls.Add(_lblStatus);

            _btnApply = MakeBtn(
                _ar ? "تعيين كخلفية للشاشة الآن" : "Set as Desktop Wallpaper",
                20, 464, 212, 38, cOrange);
            _btnExport = MakeBtn(
                _ar ? "حفظ كل المقاسات (7 صور)..." : "Save All 7 Sizes (HD-4K)...",
                242, 464, 198, 38, cSlate);
            _btnClose = MakeBtn(
                _ar ? (isPostRunPrompt ? "لا شكراً" : "إغلاق") : (isPostRunPrompt ? "No Thanks" : "Close"),
                450, 464, 114, 38, _dark ? Color.FromArgb(44, 46, 56) : Color.FromArgb(115, 122, 136));

            Controls.Add(_btnApply);
            Controls.Add(_btnExport);
            Controls.Add(_btnClose);

            _btnApply.Click += (s, e) => OnApplyClick();
            _btnExport.Click += (s, e) => OnExportClick();
            _btnClose.Click += (s, e) => Close();

            FormClosed += (s, e) =>
            {
                if (_picPreview != null && _picPreview.Image != null)
                {
                    Image im = _picPreview.Image;
                    _picPreview.Image = null;
                    im.Dispose();
                }
            };
        }

        private Button MakeBtn(string text, int x, int y, int w, int h, Color bg)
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
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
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
            return b;
        }

        private async void OnApplyClick()
        {
            ResOption sel = _cmbRes.SelectedItem as ResOption;
            int w = sel != null ? sel.Width : _nativeRes.Width;
            int h = sel != null ? sel.Height : _nativeRes.Height;

            Cursor = Cursors.WaitCursor;
            _btnApply.Enabled = false;
            _btnExport.Enabled = false;
            try
            {
                Tuple<bool, string> res = await System.Threading.Tasks.Task.Run(() =>
                {
                    string p;
                    bool okVal = WallpaperHelper.ApplyWallpaper(w, h, _logger, out p);
                    return Tuple.Create(okVal, p);
                });
                if (IsDisposed) return;
                if (res.Item1)
                {
                    WallpaperApplied = true;
                    _lblStatus.ForeColor = Color.FromArgb(30, 180, 96);
                    _lblStatus.Text = _ar
                        ? string.Format("✓ تم تعيين خلفية iBOGY بنجاح بدقة {0} × {1}!", w, h)
                        : string.Format("✓ iBOGY wallpaper applied cleanly at {0} x {1}!", w, h);
                }
                else
                {
                    _lblStatus.ForeColor = Color.FromArgb(220, 72, 72);
                    _lblStatus.Text = _ar
                        ? "تعذّر تعيين الخلفية تلقائياً (الصورة محفوظة ويمكن تعيينها يدوياً)."
                        : "Could not apply wallpaper automatically (image saved locally).";
                }
            }
            finally
            {
                if (!IsDisposed)
                {
                    _btnApply.Enabled = true;
                    _btnExport.Enabled = true;
                    Cursor = Cursors.Default;
                }
            }
        }

        private async void OnExportClick()
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = _ar
                    ? "اختر المجلد لحفظ حزمة خلفيات iBOGY بجميع المقاسات (HD / FHD / 16:10 / 2K / Ultrawide / 4K)"
                    : "Choose a folder to save the 7-resolution iBOGY Wallpaper Pack (HD / FHD / 16:10 / 2K / Ultrawide / 4K)";
                fbd.SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (fbd.ShowDialog(this) != DialogResult.OK) return;

                string outDir = Path.Combine(fbd.SelectedPath, "iBOGY_Wallpapers_HD_4K");
                Cursor = Cursors.WaitCursor;
                _btnApply.Enabled = false;
                _btnExport.Enabled = false;
                try
                {
                    int n = await System.Threading.Tasks.Task.Run(() => WallpaperHelper.ExportAllResolutions(outDir, _logger));
                    if (IsDisposed) return;
                    _lblStatus.ForeColor = Color.FromArgb(30, 180, 96);
                    _lblStatus.Text = _ar
                        ? string.Format("✓ تم حفظ {0} خلفيات بكل المقاسات داخل مجلد iBOGY_Wallpapers_HD_4K!", n)
                        : string.Format("✓ Saved {0} wallpapers (HD to 4K) into iBOGY_Wallpapers_HD_4K!", n);
                    try { System.Diagnostics.Process.Start("explorer.exe", "\"" + outDir + "\""); } catch { }
                }
                catch (Exception ex)
                {
                    if (!IsDisposed)
                    {
                        _lblStatus.ForeColor = Color.FromArgb(220, 72, 72);
                        _lblStatus.Text = "Error: " + ex.Message;
                    }
                }
                finally
                {
                    if (!IsDisposed)
                    {
                        _btnApply.Enabled = true;
                        _btnExport.Enabled = true;
                        Cursor = Cursors.Default;
                    }
                }
            }
        }
    }
}
