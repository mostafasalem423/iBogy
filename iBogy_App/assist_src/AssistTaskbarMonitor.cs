// iBOGY Assist — Everyday Keyboard Fixer & Taskbar System/Net Monitor (iBogyAssist.exe) — v4.3.0
// GNU General Public License v3.0 (GPL-3.0)
// Copyright (C) 2026 Mostafa Salem (BOGY)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;


namespace iBogyAssist
{
    internal sealed class TaskbarNetSpeedForm : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MIB_IF_ROW2
        {
            public ulong InterfaceLuid;
            public uint InterfaceIndex;
            public Guid InterfaceGuid;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)]
            public string Alias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)]
            public string Description;
            public uint PhysicalAddressLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] PhysicalAddress;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] PermanentPhysicalAddress;
            public uint Mtu;
            public uint Type;
            public int TunnelType;
            public int MediaType;
            public int PhysicalMediumType;
            public int AccessType;
            public int DirectionType;
            public byte InterfaceAndOperStatusFlags;
            public int OperStatus;
            public int AdminStatus;
            public int MediaConnectState;
            public Guid NetworkGuid;
            public int ConnectionType;
            public ulong TransmitLinkSpeed;
            public ulong ReceiveLinkSpeed;
            public ulong InOctets;
            public ulong InUcastPkts;
            public ulong InNUcastPkts;
            public ulong InDiscards;
            public ulong InErrors;
            public ulong InUnknownProtos;
            public ulong InUcastOctets;
            public ulong InMulticastOctets;
            public ulong InBroadcastOctets;
            public ulong OutOctets;
            public ulong OutUcastPkts;
            public ulong OutNUcastPkts;
            public ulong OutDiscards;
            public ulong OutErrors;
            public ulong OutUcastOctets;
            public ulong OutMulticastOctets;
            public ulong OutBroadcastOctets;
            public ulong OutQLen;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out RECT lpRect);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);
        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        [DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
        private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);
        private static long GetWindowLongPtrSafe(IntPtr hWnd, int nIndex)
        {
            return IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex).ToInt64() : GetWindowLong32(hWnd, nIndex);
        }
        private static void SetWindowLongPtrSafe(IntPtr hWnd, int nIndex, long val)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(hWnd, nIndex, new IntPtr(val));
            else SetWindowLong32(hWnd, nIndex, unchecked((int)val));
        }
        private void EnsurePopupNoClipSiblingsStyle()
        {
            if (!IsHandleCreated) return;
            try
            {
                long st = GetWindowLongPtrSafe(Handle, -16 /* GWL_STYLE */);
                const long WS_CLIPSIBLINGS = 0x04000000L;
                const long WS_POPUP = 0x80000000L;
                if ((st & WS_CLIPSIBLINGS) != 0 || (st & WS_POPUP) == 0)
                    SetWindowLongPtrSafe(Handle, -16, (st & ~WS_CLIPSIBLINGS) | WS_POPUP);
            }
            catch { }
        }
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, ref GDI_SIZE psize, IntPtr hdcSrc, ref GDI_POINT pptSrc, uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);
        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("user32.dll")]
        private static extern int FillRect(IntPtr hDC, ref RECT lprc, IntPtr hbr);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int DrawTextW(IntPtr hDC, string lpchText, int cchText, ref RECT lprc, uint format);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);
        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFontIndirectW(ref LOGFONTW lplf);
        [DllImport("gdi32.dll")]
        private static extern int SetBkMode(IntPtr hdc, int mode);
        [DllImport("gdi32.dll")]
        private static extern uint SetTextColor(IntPtr hdc, uint color);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateSolidBrush(uint color);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetTextExtentPoint32W(IntPtr hdc, string lpString, int c, out GDI_SIZE lpSize);
        [DllImport("gdi32.dll")]
        private static extern uint GetPixel(IntPtr hdc, int x, int y);
        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);
        [DllImport("iphlpapi.dll")]
        private static extern int GetIfTable2(out IntPtr Table);
        [DllImport("iphlpapi.dll")]
        private static extern void FreeMibTable(IntPtr Memory);

        [StructLayout(LayoutKind.Sequential)]
        private struct GDI_POINT { public int x, y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct GDI_SIZE { public int cx, cy; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct LOGFONTW
        {
            public int lfHeight;
            public int lfWidth;
            public int lfEscapement;
            public int lfOrientation;
            public int lfWeight;
            public byte lfItalic;
            public byte lfUnderline;
            public byte lfStrikeOut;
            public byte lfCharSet;
            public byte lfOutPrecision;
            public byte lfClipPrecision;
            public byte lfQuality;
            public byte lfPitchAndFamily;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string lfFaceName;
        }

        internal struct CellPair
        {
            public string LabelTop, ValTop, SampleTop;
            public string LabelBot, ValBot, SampleBot;
            public bool AlertTop, AlertBot;
            public int LabelW, ValueW, ColW;
        }

        internal static readonly Color BrandAlertOrange = Color.FromArgb(255, 102, 0);

        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint ULW_ALPHA = 0x00000002;
        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;
        private const uint GA_PARENT = 1;
        private const uint DT_LEFT = 0x0000;
        private const uint DT_VCENTER = 0x0004;
        private const uint DT_SINGLELINE = 0x0020;
        private const uint DT_NOCLIP = 0x0100;
        private const uint DT_NOPREFIX = 0x0800;
        private const int TRANSPARENT = 1;
        private static readonly IntPtr HWND_TOP = IntPtr.Zero;

        private readonly ContextMenuStrip _menu;
        private readonly ToolTip _tip;
        private readonly System.Windows.Forms.Timer _timer;
        private readonly System.Windows.Forms.Timer _posTimer;
        private readonly System.Windows.Forms.Timer _initAttachTimer;
        private readonly Action _onOpenSettings;
        private IntPtr _hFont = IntPtr.Zero;
        private byte[] _bgBuf = new byte[0];
        private byte[] _maskBuf = new byte[0];
        private byte[] _colorBuf = new byte[0];
        private byte[] _outBuf = new byte[0];
        private float _appliedFontSize = -1f;
        private int _appliedDpi = 96;
        private readonly Stopwatch _sw;
        private readonly UserPreferenceChangedEventHandler _prefHandler;

        private Color _surfaceColor;
        private Color _textColor;
        private bool _isLightBar = false;
        private DateTime _lastTaskMgrLaunchUtc = DateTime.MinValue;
        private string _upVal = "0.00 KB/s";
        private string _downVal = "0.00 KB/s";
        private HardwareSnapshot _hwSnap = new HardwareSnapshot();
        private readonly List<CellPair> _cols = new List<CellPair>();
        private int _measuredRowH = 16;

        private bool _hasPrev = false;
        private ulong _prevSent = 0;
        private ulong _prevRecv = 0;
        private ulong _sessionSent = 0;
        private ulong _sessionRecv = 0;
        private string _activeAdapter = "Network";
        private int _lastClientX = int.MinValue;
        private int _lastClientY = int.MinValue;
        private int _lastW = int.MinValue;
        private int _lastH = int.MinValue;
        private int _lastNotifyLeft = int.MinValue;
        private int _themeTick = 0;
        private int _disk100Streak = 0;
        private string _cachedTipText = "";
        private string _lastTipText = "";

        public TaskbarNetSpeedForm(ContextMenuStrip menu, Action onOpenSettings)
        {
            _menu = menu;
            _onOpenSettings = onOpenSettings;
            _appliedDpi = DpiHelper.GetSystemDpi();
            _sw = new Stopwatch();

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(104, 32);
            DoubleBuffered = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque, true);

            RebuildGdiFont(true);
            UpdateThemeColors();
            RebuildColumnsAndSize(false);

            _prefHandler = (s, e) =>
            {
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                        BeginInvoke(new Action(ApplyAppearance));
                }
                catch { }
            };
            SystemEvents.UserPreferenceChanged += _prefHandler;

            MouseUp += (s, e) =>
            {
                if (e.Button == MouseButtons.Right && _menu != null)
                    _menu.Show(Cursor.Position);
                else if (e.Button == MouseButtons.Middle)
                {
                    if ((DateTime.UtcNow - _lastTaskMgrLaunchUtc).TotalMilliseconds >= 400)
                    {
                        _lastTaskMgrLaunchUtc = DateTime.UtcNow;
                        try { Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true }); } catch { }
                    }
                }
            };
            MouseDoubleClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left && _onOpenSettings != null)
                    _onOpenSettings();
            };

            _tip = new ToolTip { AutoPopDelay = 8000, InitialDelay = 250 };
            MouseEnter += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_cachedTipText) && _cachedTipText != _lastTipText)
                {
                    _lastTipText = _cachedTipText;
                    _tip.SetToolTip(this, _cachedTipText);
                }
            };

            _timer = new System.Windows.Forms.Timer { Interval = 1000 };
            _timer.Tick += (s, e) => UpdateSample();

            // Fast 250ms TrayNotifyWnd tracker so widget snaps instantly when mic/tray icons appear!
            _posTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _posTimer.Tick += (s, e) => FastTrackTaskbar();

            _initAttachTimer = new System.Windows.Forms.Timer { Interval = 150 };
            _initAttachTimer.Tick += (s, e) =>
            {
                _initAttachTimer.Stop();
                if (AssistSettings.ShowNetMonitor && !IsDisposed)
                {
                    AttachAndPositionOnTaskbar(true);
                    RenderLayeredWindow();
                }
            };

            ulong initSent, initRecv;
            SampleCounters(out initSent, out initRecv, out _activeAdapter);
            _prevSent = initSent;
            _prevRecv = initRecv;
            _hasPrev = true;
            _sw.Restart();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // CRITICAL for Windows 11 22H2–26H2: exact TrafficMonitor IDD_TASK_BAR_DIALOG style!
                // WinForms FormBorderStyle.None adds WS_CLIPSIBLINGS, which lets DesktopWindowContentBridge (1920x48) clip 100% of our pixels!
                unchecked { cp.Style = (int)0x80000000u; } // WS_POPUP without WS_CLIPSIBLINGS
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)MA_NOACTIVATE;
                return;
            }
            base.WndProc(ref m);
        }

        private int TaskbarDpi(int px96)
        {
            return (int)Math.Round(px96 * (_appliedDpi / 96.0));
        }

        private void RebuildGdiFont(bool force)
        {
            float targetSize = Math.Max(7.0f, Math.Min(14.0f, AssistSettings.NetFontSize));
            IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
            int curDpi = DpiHelper.GetDpiForHwnd(trayWnd != IntPtr.Zero ? trayWnd : IntPtr.Zero);
            if (!force && _hFont != IntPtr.Zero && Math.Abs(targetSize - _appliedFontSize) < 0.05f && curDpi == _appliedDpi)
                return;

            _appliedFontSize = targetSize;
            _appliedDpi = curDpi;

            int lfHeight = -(int)Math.Round(targetSize * curDpi / 72.0);
            LOGFONTW lf = new LOGFONTW
            {
                lfHeight = lfHeight,
                lfWeight = 400,
                lfCharSet = 1, // DEFAULT_CHARSET
                lfQuality = 4, // ANTIALIASED_QUALITY (crisp grayscale AA on transparent ULW_ALPHA with zero rainbow fringing!)
                lfFaceName = "Segoe UI"
            };
            IntPtr newFont = CreateFontIndirectW(ref lf);
            if (newFont != IntPtr.Zero)
            {
                IntPtr old = _hFont;
                _hFont = newFont;
                if (old != IntPtr.Zero) DeleteObject(old);
            }
        }

        internal IntPtr LastHwnd { get; private set; }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            LastHwnd = Handle;
            // CRITICAL for Windows 11 22H2–26H2 DWM: SetParent to Shell_TrayWnd BEFORE first Show() or UpdateLayeredWindow()!
            // Otherwise DWM locks the surface as a top-level window and draws 0 pixels after reparenting!
            EnsurePopupNoClipSiblingsStyle();
            IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
            if (trayWnd != IntPtr.Zero)
            {
                SetParent(Handle, trayWnd);
                EnsurePopupNoClipSiblingsStyle();
            }
            RebuildColumnsAndSize(false);
            if (trayWnd != IntPtr.Zero)
                RenderLayeredWindow();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e) { }

        private static GraphicsPath CreateRoundedRectPath(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Min(Math.Min(rect.Width, rect.Height), Math.Max(1f, radius * 2f));
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void GetPillThemeColors(string themeMode, bool lightTaskbar, out bool hasPill, out Color fill, out Color border)
        {
            string t = (themeMode ?? "transparent").Trim().ToLowerInvariant();
            hasPill = true;
            if (t == "dark_pill")
            {
                fill = Color.FromArgb(242, 22, 26, 36);
                border = Color.FromArgb(255, 62, 71, 92);
            }
            else if (t == "light_pill")
            {
                fill = Color.FromArgb(245, 242, 244, 249);
                border = Color.FromArgb(255, 191, 200, 216);
            }
            else if (t == "orange_pill")
            {
                fill = Color.FromArgb(245, 24, 27, 34);
                border = Color.FromArgb(255, 255, 102, 0);
            }
            else if (t == "glass_pill")
            {
                fill = lightTaskbar ? Color.FromArgb(178, 244, 246, 252) : Color.FromArgb(178, 20, 24, 34);
                border = lightTaskbar ? Color.FromArgb(210, 195, 204, 220) : Color.FromArgb(210, 74, 84, 108);
            }
            else if (t == "teal_pill")
            {
                fill = Color.FromArgb(245, 18, 34, 38);
                border = Color.FromArgb(255, 20, 150, 160);
            }
            else
            {
                hasPill = false;
                fill = Color.Empty;
                border = Color.Empty;
            }
        }

        private void DrawColumnsToDc(IntPtr hdc, int w, int h, bool maskPass)
        {
            int halfH = h / 2;
            int x = AssistSettings.NetPillTheme ? TaskbarDpi(8) : TaskbarDpi(4);
            int gap = TaskbarDpi(8);
            uint fl = DT_LEFT | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX | DT_NOCLIP;
            uint normColRef = maskPass ? 0x00FFFFFFu : ToColorRef(_textColor);
            uint alertColRef = maskPass ? 0x00FFFFFFu : ToColorRef(BrandAlertOrange);

            for (int i = 0; i < _cols.Count; i++)
            {
                CellPair c = _cols[i];
                if (string.IsNullOrEmpty(c.LabelBot))
                {
                    RECT rLblMid = new RECT { Left = x, Top = 0, Right = x + c.LabelW + 2, Bottom = h };
                    RECT rValMid = new RECT { Left = x + c.LabelW, Top = 0, Right = x + c.ColW + 4, Bottom = h };
                    SetTextColor(hdc, normColRef);
                    DrawTextW(hdc, c.LabelTop, c.LabelTop.Length, ref rLblMid, fl);
                    SetTextColor(hdc, c.AlertTop ? alertColRef : normColRef);
                    DrawTextW(hdc, c.ValTop, c.ValTop.Length, ref rValMid, fl);
                }
                else
                {
                    RECT rLblTop = new RECT { Left = x, Top = 0, Right = x + c.LabelW + 2, Bottom = halfH };
                    RECT rValTop = new RECT { Left = x + c.LabelW, Top = 0, Right = x + c.ColW + 4, Bottom = halfH };
                    SetTextColor(hdc, normColRef);
                    DrawTextW(hdc, c.LabelTop, c.LabelTop.Length, ref rLblTop, fl);
                    SetTextColor(hdc, c.AlertTop ? alertColRef : normColRef);
                    DrawTextW(hdc, c.ValTop, c.ValTop.Length, ref rValTop, fl);

                    RECT rLblBot = new RECT { Left = x, Top = halfH, Right = x + c.LabelW + 2, Bottom = h };
                    RECT rValBot = new RECT { Left = x + c.LabelW, Top = halfH, Right = x + c.ColW + 4, Bottom = h };
                    SetTextColor(hdc, normColRef);
                    DrawTextW(hdc, c.LabelBot, c.LabelBot.Length, ref rLblBot, fl);
                    SetTextColor(hdc, c.AlertBot ? alertColRef : normColRef);
                    DrawTextW(hdc, c.ValBot, c.ValBot.Length, ref rValBot, fl);
                }
                x += c.ColW + gap;
            }
        }

        private byte[] ComposePremultipliedPixels(int w, int h)
        {
            // 1. Render anti-aliased capsule background (if any) on a 32-bit ARGB canvas
            bool hasPill; Color pillFill, pillBorder;
            GetPillThemeColors(AssistSettings.NetThemeMode, _isLightBar, out hasPill, out pillFill, out pillBorder);

            int bufLen = w * h * 4;
            if (_bgBuf.Length != bufLen)
            {
                _bgBuf = new byte[bufLen];
                _maskBuf = new byte[bufLen];
                _colorBuf = new byte[bufLen];
                _outBuf = new byte[bufLen];
            }
            byte[] bgPixels = _bgBuf;
            Array.Clear(bgPixels, 0, bufLen);
            if (hasPill)
            {
                using (Bitmap pillBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(pillBmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.Clear(Color.Transparent);
                        float r = TaskbarDpi(10);
                        using (GraphicsPath path = CreateRoundedRectPath(new RectangleF(0.5f, 0.5f, Math.Max(1f, w - 2f), Math.Max(1f, h - 2f)), r))
                        {
                            using (SolidBrush br = new SolidBrush(pillFill)) g.FillPath(br, path);
                            using (Pen pen = new Pen(pillBorder, 1.0f)) g.DrawPath(pen, path);
                        }
                    }
                    BitmapData bd = pillBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try { Marshal.Copy(bd.Scan0, bgPixels, 0, bgPixels.Length); }
                    finally { pillBmp.UnlockBits(bd); }
                }
            }

            // 2. Render 2-pass GDI ClearType text onto top-down 32-bit DIB sections
            BITMAPINFO bi = new BITMAPINFO();
            bi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bi.bmiHeader.biWidth = w;
            bi.bmiHeader.biHeight = -h; // top-down
            bi.bmiHeader.biPlanes = 1;
            bi.bmiHeader.biBitCount = 32;
            bi.bmiHeader.biCompression = 0; // BI_RGB

            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr maskDc = CreateCompatibleDC(screenDc);
            IntPtr colorDc = CreateCompatibleDC(screenDc);
            IntPtr maskBits = IntPtr.Zero;
            IntPtr colorBits = IntPtr.Zero;
            IntPtr maskBmp = CreateDIBSection(screenDc, ref bi, 0, out maskBits, IntPtr.Zero, 0);
            IntPtr colorBmp = CreateDIBSection(screenDc, ref bi, 0, out colorBits, IntPtr.Zero, 0);
            IntPtr oldMaskBmp = SelectObject(maskDc, maskBmp);
            IntPtr oldColorBmp = SelectObject(colorDc, colorBmp);
            IntPtr oldMaskFont = SelectObject(maskDc, _hFont);
            IntPtr oldColorFont = SelectObject(colorDc, _hFont);
            IntPtr blackBrush = CreateSolidBrush(0x00000000u);
            Color blendBase = hasPill ? Color.FromArgb(255, pillFill.R, pillFill.G, pillFill.B) : _surfaceColor;
            IntPtr baseBrush = CreateSolidBrush(ToColorRef(blendBase));

            byte[] maskArr = _maskBuf;
            byte[] colorArr = _colorBuf;
            try
            {
                RECT full = new RECT { Left = 0, Top = 0, Right = w, Bottom = h };
                FillRect(maskDc, ref full, blackBrush);
                SetBkMode(maskDc, TRANSPARENT);
                DrawColumnsToDc(maskDc, w, h, true);

                FillRect(colorDc, ref full, baseBrush);
                SetBkMode(colorDc, TRANSPARENT);
                DrawColumnsToDc(colorDc, w, h, false);

                if (maskBits != IntPtr.Zero) Marshal.Copy(maskBits, maskArr, 0, maskArr.Length);
                if (colorBits != IntPtr.Zero) Marshal.Copy(colorBits, colorArr, 0, colorArr.Length);
            }
            finally
            {
                DeleteObject(blackBrush);
                DeleteObject(baseBrush);
                SelectObject(maskDc, oldMaskFont);
                SelectObject(colorDc, oldColorFont);
                SelectObject(maskDc, oldMaskBmp);
                SelectObject(colorDc, oldColorBmp);
                DeleteObject(maskBmp);
                DeleteObject(colorBmp);
                DeleteDC(maskDc);
                DeleteDC(colorDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }

            // 3. Combine into premultiplied BGRA with Alpha >= 2 hit-box guarantee on EVERY pixel
            byte[] outPx = _outBuf;
            int totalBytes = bufLen;
            int baseB = blendBase.B, baseG = blendBase.G, baseR = blendBase.R;
            for (int i = 0; i < totalBytes; i += 4)
            {
                int mB = maskArr[i], mG = maskArr[i + 1], mR = maskArr[i + 2];
                int cov = mR;
                if (mG > cov) cov = mG;
                if (mB > cov) cov = mB;

                int bgB = bgPixels[i], bgG = bgPixels[i + 1], bgR = bgPixels[i + 2], bgA = bgPixels[i + 3];

                if (cov == 0)
                {
                    if (bgA < 2)
                    {
                        // 0.78% opacity hit-testable transparent background (100% invisible, 100% clickable!)
                        outPx[i] = 0; outPx[i + 1] = 0; outPx[i + 2] = 0; outPx[i + 3] = 2;
                    }
                    else
                    {
                        outPx[i]     = (byte)((bgB * bgA + 127) / 255);
                        outPx[i + 1] = (byte)((bgG * bgA + 127) / 255);
                        outPx[i + 2] = (byte)((bgR * bgA + 127) / 255);
                        outPx[i + 3] = (byte)bgA;
                    }
                }
                else
                {
                    // Recover unblended text RGB if colorPass used blendBase
                    int cB = colorArr[i], cG = colorArr[i + 1], cR = colorArr[i + 2];
                    int tA = cov;
                    double af = tA / 255.0;
                    int estB = af > 0.05 ? Math.Max(0, Math.Min(255, (int)Math.Round((cB - baseB * (1.0 - af)) / af))) : cB;
                    int estG = af > 0.05 ? Math.Max(0, Math.Min(255, (int)Math.Round((cG - baseG * (1.0 - af)) / af))) : cG;
                    int estR = af > 0.05 ? Math.Max(0, Math.Min(255, (int)Math.Round((cR - baseR * (1.0 - af)) / af))) : cR;

                    double bgAf = bgA / 255.0;
                    double outAf = af + bgAf * (1.0 - af);
                    if (hasPill && bgA > 200)
                    {
                        // Blend crisp ClearType color directly onto pill
                        double pmB = cB * outAf;
                        double pmG = cG * outAf;
                        double pmR = cR * outAf;
                        outPx[i]     = (byte)Math.Max(0, Math.Min(255, Math.Round(pmB)));
                        outPx[i + 1] = (byte)Math.Max(0, Math.Min(255, Math.Round(pmG)));
                        outPx[i + 2] = (byte)Math.Max(0, Math.Min(255, Math.Round(pmR)));
                        outPx[i + 3] = (byte)Math.Max(2, Math.Min(255, Math.Round(outAf * 255.0)));
                    }
                    else
                    {
                        double pmB = estB * af + bgB * bgAf * (1.0 - af);
                        double pmG = estG * af + bgG * bgAf * (1.0 - af);
                        double pmR = estR * af + bgR * bgAf * (1.0 - af);
                        outPx[i]     = (byte)Math.Max(0, Math.Min(255, Math.Round(pmB)));
                        outPx[i + 1] = (byte)Math.Max(0, Math.Min(255, Math.Round(pmG)));
                        outPx[i + 2] = (byte)Math.Max(0, Math.Min(255, Math.Round(pmR)));
                        outPx[i + 3] = (byte)Math.Max(2, Math.Min(255, Math.Round(outAf * 255.0)));
                    }
                }
            }
            return outPx;
        }

        internal bool RenderLayeredWindow()
        {
            if (!IsHandleCreated || Width <= 0 || Height <= 0 || _hFont == IntPtr.Zero) return false;
            int w = Width, h = Height;
            byte[] px = ComposePremultipliedPixels(w, h);

            BITMAPINFO bi = new BITMAPINFO();
            bi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bi.bmiHeader.biWidth = w;
            bi.bmiHeader.biHeight = -h;
            bi.bmiHeader.biPlanes = 1;
            bi.bmiHeader.biBitCount = 32;
            bi.bmiHeader.biCompression = 0;

            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr bitsPtr = IntPtr.Zero;
            IntPtr hBmp = CreateDIBSection(screenDc, ref bi, 0, out bitsPtr, IntPtr.Zero, 0);
            IntPtr oldBmp = SelectObject(memDc, hBmp);
            try
            {
                if (bitsPtr != IntPtr.Zero) Marshal.Copy(px, 0, bitsPtr, px.Length);
                GDI_SIZE sz = new GDI_SIZE { cx = w, cy = h };
                GDI_POINT srcPt = new GDI_POINT { x = 0, y = 0 };
                BLENDFUNCTION bf = new BLENDFUNCTION { BlendOp = AC_SRC_OVER, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
                return UpdateLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, ref sz, memDc, ref srcPt, 0, ref bf, ULW_ALPHA);
            }
            finally
            {
                SelectObject(memDc, oldBmp);
                DeleteObject(hBmp);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private static uint ToColorRef(Color c) { return (uint)(c.R | (c.G << 8) | (c.B << 16)); }

        private Color SampleTaskbarSurfaceColor(bool light)
        {
            Color fallback = AssistSettings.GetTaskbarChromaKey();
            try
            {
                IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
                if (trayWnd != IntPtr.Zero)
                {
                    RECT trc;
                    if (GetWindowRect(trayWnd, out trc))
                    {
                        int barW = trc.Right - trc.Left;
                        int barH = trc.Bottom - trc.Top;
                        int sx = (IsHandleCreated && _lastClientX > 20) ? (_lastClientX - 10) : Math.Max(120, barW - 320);
                        int sy = Math.Max(6, barH / 2);
                        IntPtr dc = GetDC(trayWnd);
                        if (dc != IntPtr.Zero)
                        {
                            try
                            {
                                uint px = GetPixel(dc, sx, sy);
                                if (px != 0xFFFFFFFFu)
                                {
                                    int r = (int)(px & 0xFF);
                                    int g = (int)((px >> 8) & 0xFF);
                                    int b = (int)((px >> 16) & 0xFF);
                                    double lum = 0.299 * r + 0.587 * g + 0.114 * b;
                                    if ((light && lum > 165) || (!light && lum < 85))
                                        return Color.FromArgb(r, g, b);
                                }
                            }
                            finally { ReleaseDC(trayWnd, dc); }
                        }
                    }
                }
            }
            catch { }
            return fallback;
        }

        private void UpdateThemeColors()
        {
            _isLightBar = AssistSettings.IsLightTaskbar();
            _surfaceColor = SampleTaskbarSurfaceColor(_isLightBar);
            _textColor = AssistSettings.ResolveNetTextColor(_isLightBar);
        }

        private int MeasureGdiWidth(IntPtr hdc, string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            GDI_SIZE sz;
            return GetTextExtentPoint32W(hdc, s, s.Length, out sz) ? sz.cx : 0;
        }

        internal static List<CellPair> BuildMetricColumns(HardwareSnapshot snap, bool customMode, bool showCpuPct, bool showCpuTmp, bool showGpuPct, bool showGpuTmp, bool showMemPct, bool showMemGb, bool showDiskPct, bool hasDiscreteGpu)
        {
            return BuildMetricColumns(snap, customMode, showCpuPct, showCpuTmp, showGpuPct, showGpuTmp, showMemPct, showMemGb, showDiskPct, hasDiscreteGpu, false);
        }

        internal static List<CellPair> BuildMetricColumns(HardwareSnapshot snap, bool customMode, bool showCpuPct, bool showCpuTmp, bool showGpuPct, bool showGpuTmp, bool showMemPct, bool showMemGb, bool showDiskPct, bool hasDiscreteGpu, bool diskSustained100)
        {
            List<CellPair> list = new List<CellPair>();
            string cpuPctStr = snap.CpuPercent + " %";
            string memPctStr = snap.MemPercent + " %";
            string memGbStr = snap.MemUsedGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB";
            string diskPctStr = snap.DiskPercent + " %";
            string gpuPctStr = (snap.GpuPercent >= 0 ? snap.GpuPercent : 0) + " %";
            bool hasCpuT = snap.CpuTempC > 0;
            bool hasGpuT = snap.GpuTempC > 0;
            bool cpuTempAlert = (snap.CpuTempC > 85);
            bool gpuTempAlert = (snap.GpuTempC > 85);
            bool diskAlert = (diskSustained100 && snap.DiskPercent >= 100);

            if (customMode)
            {
                List<Tuple<string, string, string, bool>> items = new List<Tuple<string, string, string, bool>>(7);
                if (showCpuPct) items.Add(Tuple.Create("CPU: ", cpuPctStr, "100 %", false));
                if (showCpuTmp) items.Add(Tuple.Create("CPU: ", hasCpuT ? (snap.CpuTempC + " °C") : "-- °C", "100 °C", cpuTempAlert));
                if (showGpuPct) items.Add(Tuple.Create("GPU: ", gpuPctStr, "100 %", false));
                if (showGpuTmp) items.Add(Tuple.Create("GPU: ", hasGpuT ? (snap.GpuTempC + " °C") : "-- °C", "100 °C", gpuTempAlert));
                if (showMemPct) items.Add(Tuple.Create("MEM: ", memPctStr, "100 %", false));
                if (showMemGb)  items.Add(Tuple.Create("RAM: ", memGbStr, "99.9 GB", false));
                if (showDiskPct) items.Add(Tuple.Create("DSK: ", diskPctStr, "100 %", diskAlert));

                for (int i = 0; i < items.Count; i += 2)
                {
                    var top = items[i];
                    if (i + 1 < items.Count)
                    {
                        var bot = items[i + 1];
                        list.Add(new CellPair
                        {
                            LabelTop = top.Item1, ValTop = top.Item2, SampleTop = top.Item3, AlertTop = top.Item4,
                            LabelBot = bot.Item1, ValBot = bot.Item2, SampleBot = bot.Item3, AlertBot = bot.Item4
                        });
                    }
                    else
                    {
                        list.Add(new CellPair
                        {
                            LabelTop = top.Item1, ValTop = top.Item2, SampleTop = top.Item3, AlertTop = top.Item4,
                            LabelBot = "", ValBot = "", SampleBot = "", AlertBot = false
                        });
                    }
                }
                return list;
            }

            if (hasDiscreteGpu && hasCpuT && hasGpuT)
            {
                list.Add(new CellPair { LabelTop = "CPU: ", ValTop = cpuPctStr, SampleTop = "100 %", LabelBot = "CPU: ", ValBot = snap.CpuTempC + " °C", SampleBot = "100 °C", AlertBot = cpuTempAlert });
                list.Add(new CellPair { LabelTop = "GPU: ", ValTop = gpuPctStr, SampleTop = "100 %", LabelBot = "GPU: ", ValBot = snap.GpuTempC + " °C", SampleBot = "100 °C", AlertBot = gpuTempAlert });
                list.Add(new CellPair { LabelTop = "MEM: ", ValTop = memPctStr, SampleTop = "100 %", LabelBot = "RAM: ", ValBot = memGbStr, SampleBot = "99.9 GB" });
            }
            else if (hasDiscreteGpu)
            {
                list.Add(new CellPair { LabelTop = "CPU: ", ValTop = cpuPctStr, SampleTop = "100 %", LabelBot = "MEM: ", ValBot = memPctStr, SampleBot = "100 %" });
                if (hasGpuT)
                    list.Add(new CellPair { LabelTop = "GPU: ", ValTop = gpuPctStr, SampleTop = "100 %", LabelBot = "GPU: ", ValBot = snap.GpuTempC + " °C", SampleBot = "100 °C", AlertBot = gpuTempAlert });
                else if (hasCpuT)
                    list.Add(new CellPair { LabelTop = "GPU: ", ValTop = gpuPctStr, SampleTop = "100 %", LabelBot = "CPU: ", ValBot = snap.CpuTempC + " °C", SampleBot = "100 °C", AlertBot = cpuTempAlert });
                else
                    list.Add(new CellPair { LabelTop = "GPU: ", ValTop = gpuPctStr, SampleTop = "100 %", LabelBot = "RAM: ", ValBot = memGbStr, SampleBot = "99.9 GB" });
            }
            else if (hasCpuT)
            {
                list.Add(new CellPair { LabelTop = "CPU: ", ValTop = cpuPctStr, SampleTop = "100 %", LabelBot = "CPU: ", ValBot = snap.CpuTempC + " °C", SampleBot = "100 °C", AlertBot = cpuTempAlert });
                list.Add(new CellPair { LabelTop = "MEM: ", ValTop = memPctStr, SampleTop = "100 %", LabelBot = "RAM: ", ValBot = memGbStr, SampleBot = "99.9 GB" });
            }
            else
            {
                list.Add(new CellPair { LabelTop = "CPU: ", ValTop = cpuPctStr, SampleTop = "100 %", LabelBot = "MEM: ", ValBot = memPctStr, SampleBot = "100 %" });
            }
            return list;
        }

        private void RebuildColumnsList()
        {
            _cols.Clear();
            string spdSample = AssistSettings.AutoUnit ? "88.88 MB/s" : "88.88 KB/s";
            if (_upVal.Length > spdSample.Length) spdSample = _upVal;
            if (_downVal.Length > spdSample.Length) spdSample = _downVal;

            // Upload & Download are ALWAYS displayed whenever taskbar monitor is active
            _cols.Add(new CellPair
            {
                LabelTop = "↑: ", ValTop = _upVal, SampleTop = spdSample,
                LabelBot = "↓: ", ValBot = _downVal, SampleBot = spdSample
            });

            if (AssistSettings.ShowHwMonitor)
            {
                List<CellPair> hwCols = BuildMetricColumns(
                    _hwSnap,
                    AssistSettings.HwCustomMode,
                    AssistSettings.HwShowCpuUsage,
                    AssistSettings.HwShowCpuTemp,
                    AssistSettings.HwShowGpuUsage,
                    AssistSettings.HwShowGpuTemp,
                    AssistSettings.HwShowMemUsage,
                    AssistSettings.HwShowMemGb,
                    AssistSettings.HwShowDiskUsage,
                    HardwareMonitorEngine.HasDiscreteGpu,
                    _disk100Streak >= 3);
                _cols.AddRange(hwCols);
            }
        }

        private void RebuildColumnsAndSize(bool reposition)
        {
            try
            {
                RebuildColumnsList();

                int barW = 1920, barH = 48;
                IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
                if (trayWnd != IntPtr.Zero)
                {
                    RECT trc;
                    if (GetWindowRect(trayWnd, out trc) && (trc.Bottom - trc.Top) >= 24)
                    {
                        barW = Math.Max(400, trc.Right - trc.Left);
                        barH = trc.Bottom - trc.Top;
                    }
                }

                IntPtr screenDc = GetDC(IntPtr.Zero);
                IntPtr memDc = CreateCompatibleDC(screenDc);
                IntPtr oldFont = SelectObject(memDc, _hFont);
                int totalW = AssistSettings.NetPillTheme ? TaskbarDpi(8) : TaskbarDpi(4);
                int gap = TaskbarDpi(8);
                int textH = 14;
                try
                {
                    GDI_SIZE hSz;
                    if (GetTextExtentPoint32W(memDc, "↑↓°C99%", 7, out hSz))
                        textH = Math.Max(11, hSz.cy);

                    for (int i = 0; i < _cols.Count; i++)
                    {
                        CellPair c = _cols[i];
                        c.LabelW = Math.Max(MeasureGdiWidth(memDc, c.LabelTop), MeasureGdiWidth(memDc, c.LabelBot));
                        c.ValueW = Math.Max(MeasureGdiWidth(memDc, c.SampleTop), MeasureGdiWidth(memDc, c.SampleBot));
                        c.ColW = c.LabelW + c.ValueW;
                        _cols[i] = c;
                        totalW += c.ColW + (i + 1 < _cols.Count ? gap : 0);
                    }
                }
                finally
                {
                    SelectObject(memDc, oldFont);
                    DeleteDC(memDc);
                    ReleaseDC(IntPtr.Zero, screenDc);
                }
                totalW += AssistSettings.NetPillTheme ? TaskbarDpi(8) : TaskbarDpi(4);

                // Match TrafficMonitor exact height: DPI(32) at 9pt (leaves clean ~8px margin top/bottom on Win11 48px bar!)
                double fontRatio = Math.Max(7.0, Math.Min(14.0, _appliedFontSize)) / 9.0;
                int rowH = Math.Max((int)Math.Round(16.0 * (_appliedDpi / 96.0) * fontRatio), textH);
                _measuredRowH = rowH;
                int reqH = Math.Min(Math.Max(24, barH - 4), rowH * 2);
                int reqW = Math.Min(Math.Max(TaskbarDpi(100), barW * 2 / 3), Math.Max(TaskbarDpi(72), totalW));

                bool sizeChanged = (Width != reqW || Height != reqH);
                if (sizeChanged)
                {
                    Size = new Size(reqW, reqH);
                    if (reposition && IsHandleCreated)
                        AttachAndPositionOnTaskbar(true);
                }
            }
            catch { }
        }

        public void ApplyAppearance()
        {
            if (AssistSettings.ShowHwMonitor && _hwSnap.MemPercent == 0)
                _hwSnap = HardwareMonitorEngine.Sample();
            RebuildGdiFont(false);
            UpdateThemeColors();
            RebuildColumnsAndSize(true);
            RenderLayeredWindow();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            LastHwnd = IntPtr.Zero;
            base.OnHandleDestroyed(e);
        }

        public void SetMonitorActive(bool active)
        {
            if (active)
            {
                if (AssistSettings.ShowHwMonitor) _hwSnap = HardwareMonitorEngine.Sample();
                RebuildGdiFont(false);
                UpdateThemeColors();
                RebuildColumnsAndSize(false);
                if (FindWindow("Shell_TrayWnd", null) != IntPtr.Zero)
                {
                    // Ensure Handle is created & SetParent'd inside OnHandleCreated BEFORE Show() & ULW_ALPHA!
                    IntPtr ensure = Handle;
                    AttachAndPositionOnTaskbar(true);
                    Show();
                    RenderLayeredWindow();
                }
                _sw.Restart();
                _timer.Start();
                _posTimer.Start();
                _initAttachTimer.Start();
            }
            else
            {
                _initAttachTimer.Stop();
                _posTimer.Stop();
                _timer.Stop();
                Hide();
            }
        }

        public void RepositionOnTaskbar() { AttachAndPositionOnTaskbar(true); }

        private int ComputeRightTaskbarAnchor(IntPtr trayWnd, RECT trayRc, IntPtr notifyWnd)
        {
            RECT nrc;
            int rightAnchor = (notifyWnd != IntPtr.Zero && GetWindowRect(notifyWnd, out nrc) && nrc.Left > trayRc.Left + 80)
                ? (nrc.Left + 2)
                : (trayRc.Right - TaskbarDpi(200));

            IntPtr tmWnd = FindWindowEx(trayWnd, IntPtr.Zero, null, "TrafficMonitorTaskbarWindow");
            if (tmWnd != IntPtr.Zero && tmWnd != Handle && IsWindowVisible(tmWnd))
            {
                RECT tmRc;
                if (GetWindowRect(tmWnd, out tmRc) && tmRc.Right > trayRc.Left + 200 && Math.Abs(tmRc.Right - rightAnchor) < TaskbarDpi(120))
                    rightAnchor = tmRc.Left - TaskbarDpi(8);
            }
            return rightAnchor;
        }

        private void FastTrackTaskbar()
        {
            if (!IsHandleCreated || !AssistSettings.ShowNetMonitor || (_menu != null && _menu.Visible)) return;
            IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
            if (trayWnd == IntPtr.Zero)
            {
                if (Visible) Hide();
                return;
            }
            if (GetAncestor(Handle, GA_PARENT) != trayWnd || !IsWindowVisible(Handle))
            {
                AttachAndPositionOnTaskbar(true);
                return;
            }
            EnsurePopupNoClipSiblingsStyle();
            if (GetWindow(trayWnd, 5 /* GW_CHILD */) != Handle)
            {
                SetWindowPos(Handle, HWND_TOP, 0, 0, 0, 0, 0x0001 | 0x0002 | SWP_NOACTIVATE);
            }
            RECT trayRc;
            if (!GetWindowRect(trayWnd, out trayRc)) return;
            IntPtr notifyWnd = FindWindowEx(trayWnd, IntPtr.Zero, "TrayNotifyWnd", null);
            int anchor = ComputeRightTaskbarAnchor(trayWnd, trayRc, notifyWnd);
            if (anchor != _lastNotifyLeft)
                AttachAndPositionOnTaskbar(false);
        }

        private void AttachAndPositionOnTaskbar(bool force)
        {
            try
            {
                if (!IsHandleCreated) return;
                if (!force && _menu != null && _menu.Visible) return;

                IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
                if (trayWnd == IntPtr.Zero)
                {
                    if (Visible) Hide();
                    return;
                }

                bool alreadyAttached = (GetAncestor(Handle, GA_PARENT) == trayWnd);
                EnsurePopupNoClipSiblingsStyle();
                if (!alreadyAttached)
                {
                    SetParent(Handle, trayWnd);
                    EnsurePopupNoClipSiblingsStyle();
                }

                RECT trayRc;
                if (!GetWindowRect(trayWnd, out trayRc)) return;

                int targetW = Width;
                int targetH = Height;
                int barW = trayRc.Right - trayRc.Left;
                int barH = Math.Max(24, trayRc.Bottom - trayRc.Top);

                // Vertical alignment matching Win11TaskbarDlg.cpp (handles touch-tablet taskbar padding too!)
                int startH = barH;
                IntPtr startWnd = FindWindowEx(trayWnd, IntPtr.Zero, "Start", null);
                if (startWnd != IntPtr.Zero)
                {
                    RECT src;
                    if (GetWindowRect(startWnd, out src) && (src.Bottom - src.Top) >= 24)
                        startH = src.Bottom - src.Top;
                }
                int clientY = Math.Max(0, (startH - targetH) / 2 + (barH - startH));
                int clientX;

                IntPtr notifyWnd = FindWindowEx(trayWnd, IntPtr.Zero, "TrayNotifyWnd", null);
                int rightAnchor = ComputeRightTaskbarAnchor(trayWnd, trayRc, notifyWnd);
                _lastNotifyLeft = rightAnchor;

                if (AssistSettings.NetMonitorLeft && AssistSettings.DetectWin11CenteredTaskbar())
                {
                    // Check if Windows 11 Widgets button is shown
                    bool widgetsShown = false;
                    try
                    {
                        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", false))
                            if (k != null) widgetsShown = Convert.ToInt32(k.GetValue("TaskbarDa", 0)) != 0;
                    }
                    catch { }
                    clientX = widgetsShown ? TaskbarDpi(160) : TaskbarDpi(8);
                }
                else if (AssistSettings.NetMonitorLeft && Environment.OSVersion.Version.Build < 22000)
                {
                    clientX = TaskbarDpi(8);
                }
                else
                {
                    // Exact TrafficMonitor Win11TaskbarDlg.cpp anchor: rightAnchor - width (auto-sits beside TrafficMonitor if running!)
                    clientX = (rightAnchor - trayRc.Left) - targetW;
                }

                if (!force && alreadyAttached && clientX == _lastClientX && clientY == _lastClientY && targetW == _lastW && targetH == _lastH && IsWindowVisible(Handle))
                    return;

                bool sizeChanged = (targetW != _lastW || targetH != _lastH);
                _lastClientX = clientX;
                _lastClientY = clientY;
                _lastW = targetW;
                _lastH = targetH;
                uint flags = SWP_NOACTIVATE | (AssistSettings.ShowNetMonitor ? SWP_SHOWWINDOW : 0u);
                if (force || !alreadyAttached || sizeChanged)
                {
                    SetWindowPos(Handle, HWND_TOP, clientX, clientY, targetW, targetH, flags);
                    RenderLayeredWindow();
                }
                else
                {
                    SetWindowPos(Handle, HWND_TOP, clientX, clientY, targetW, targetH, flags);
                }
            }
            catch { }
        }

        private void UpdateSample()
        {
            try
            {
                ulong sent, recv;
                string adapter;
                SampleCounters(out sent, out recv, out adapter);
                double dt = _sw.Elapsed.TotalSeconds;
                if (dt < 0.2) dt = 1.0;
                _sw.Restart();

                if (AssistSettings.ShowHwMonitor)
                {
                    _hwSnap = HardwareMonitorEngine.Sample();
                    if (_hwSnap.DiskPercent >= 100) _disk100Streak = Math.Min(1000, _disk100Streak + 1);
                    else _disk100Streak = 0;
                }
                else _disk100Streak = 0;

                if (_hasPrev)
                {
                    ulong ds = (sent >= _prevSent) ? (sent - _prevSent) : 0;
                    ulong dr = (recv >= _prevRecv) ? (recv - _prevRecv) : 0;
                    _sessionSent += ds;
                    _sessionRecv += dr;

                    _upVal = SpeedFormatter.FormatSpeed(ds / dt, AssistSettings.AutoUnit);
                    _downVal = SpeedFormatter.FormatSpeed(dr / dt, AssistSettings.AutoUnit);

                    RebuildColumnsAndSize(true);
                    RenderLayeredWindow();

                    string hwTip = "";
                    if (AssistSettings.ShowHwMonitor)
                    {
                        hwTip = string.Format(
                            CultureInfo.InvariantCulture,
                            "\r\nCPU: {0}%{1}  |  GPU: {2}%{3}  |  RAM: {4}% ({5:0.0} GB)  |  Disk: {6}%",
                            _hwSnap.CpuPercent, _hwSnap.CpuTempC > 0 ? (" / " + _hwSnap.CpuTempC + "°C") : "",
                            _hwSnap.GpuPercent >= 0 ? _hwSnap.GpuPercent : 0, _hwSnap.GpuTempC > 0 ? (" / " + _hwSnap.GpuTempC + "°C") : "",
                            _hwSnap.MemPercent, _hwSnap.MemUsedGb, _hwSnap.DiskPercent);
                    }
                    _cachedTipText = string.Format(
                        CultureInfo.InvariantCulture,
                        "iBOGY Assist — Monitor\r\nAdapter: {0}\r\nTotal ↑: {1:N1} MB  |  ↓: {2:N1} MB{3}\r\nMiddle-click: Task Manager  |  Double-click: Settings",
                        adapter, _sessionSent / 1048576.0, _sessionRecv / 1048576.0, hwTip);
                }

                _prevSent = sent;
                _prevRecv = recv;
                _hasPrev = true;
                _activeAdapter = adapter;

                _themeTick++;
                if (_themeTick >= 4)
                {
                    _themeTick = 0;
                    Color oldSurf = _surfaceColor, oldText = _textColor;
                    UpdateThemeColors();
                    if (_surfaceColor != oldSurf || _textColor != oldText)
                        RenderLayeredWindow();
                }
            }
            catch { }
        }

        private static void SampleCounters(out ulong totalSent, out ulong totalRecv, out string adapterName)
        {
            totalSent = 0; totalRecv = 0; adapterName = "Disconnected";
            try
            {
                IntPtr table;
                int rc = GetIfTable2(out table);
                if (rc == 0 && table != IntPtr.Zero)
                {
                    try
                    {
                        uint num = (uint)Marshal.ReadInt32(table);
                        int rowSize = Marshal.SizeOf(typeof(MIB_IF_ROW2));
                        IntPtr rowPtr = new IntPtr(table.ToInt64() + 8);
                        bool hasHw = false;
                        ulong hwSent = 0, hwRecv = 0, hwBest = 0; string hwName = "Network";
                        ulong anySent = 0, anyRecv = 0, anyBest = 0; string anyName = "Network";

                        for (uint i = 0; i < num; i++)
                        {
                            MIB_IF_ROW2 row = (MIB_IF_ROW2)Marshal.PtrToStructure(rowPtr, typeof(MIB_IF_ROW2));
                            rowPtr = new IntPtr(rowPtr.ToInt64() + rowSize);
                            if (row.OperStatus != 1) continue;
                            if ((row.InterfaceAndOperStatusFlags & 0x02) != 0) continue;
                            if (row.Type == 24 || row.Type == 131) continue;

                            bool isHw = (row.InterfaceAndOperStatusFlags & 0x01) != 0;
                            ulong traffic = row.InOctets + row.OutOctets;
                            string name = !string.IsNullOrEmpty(row.Alias) ? row.Alias : row.Description;
                            anySent += row.OutOctets; anyRecv += row.InOctets;
                            if (traffic >= anyBest) { anyBest = traffic; anyName = name; }
                            if (isHw)
                            {
                                hasHw = true; hwSent += row.OutOctets; hwRecv += row.InOctets;
                                if (traffic >= hwBest) { hwBest = traffic; hwName = name; }
                            }
                        }

                        if (hasHw) { totalSent = hwSent; totalRecv = hwRecv; adapterName = hwName; }
                        else { totalSent = anySent; totalRecv = anyRecv; adapterName = anyName; }
                        return;
                    }
                    finally { FreeMibTable(table); }
                }
            }
            catch { }

            try
            {
                ulong bestTraffic = 0;
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    IPv4InterfaceStatistics stats = ni.GetIPv4Statistics();
                    ulong s = (ulong)Math.Max(0, stats.BytesSent);
                    ulong r = (ulong)Math.Max(0, stats.BytesReceived);
                    totalSent += s; totalRecv += r;
                    if ((s + r) >= bestTraffic) { bestTraffic = s + r; adapterName = ni.Name; }
                }
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { SystemEvents.UserPreferenceChanged -= _prefHandler; } catch { }
                try { _initAttachTimer.Stop(); _initAttachTimer.Dispose(); } catch { }
                try { _posTimer.Stop(); _posTimer.Dispose(); } catch { }
                try { _timer.Stop(); _timer.Dispose(); } catch { }
                try { _tip.Dispose(); } catch { }
                try { if (_hFont != IntPtr.Zero) { DeleteObject(_hFont); _hFont = IntPtr.Zero; } } catch { }
            }
            base.Dispose(disposing);
        }
    }

}
