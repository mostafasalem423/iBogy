// iBOGY Smart Keyboard Fixer & Taskbar Net Speed Monitor (iBogyKeyFix.exe) — v4.1
// GNU General Public License v3.0 (GPL-3.0)
// Copyright (C) 2026 Mostafa Salem (BOGY)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("iBOGY KeyFix - Smart Keyboard Fixer & Net Speed Monitor")]
[assembly: AssemblyDescription("Lightweight tray utility: Arabic (101) / English keyboard converter (Ctrl + ~) + transparent taskbar Internet speed monitor - by BOGY")]
[assembly: AssemblyConfiguration("Release")]
[assembly: AssemblyCompany("Mostafa Salem (BOGY)")]
[assembly: AssemblyProduct("iBOGY KeyFix")]
[assembly: AssemblyCopyright("Copyright (C) 2026 Mostafa Salem (BOGY) - GPL-3.0")]
[assembly: AssemblyTrademark("iBOGY")]
[assembly: ComVisible(false)]
[assembly: AssemblyVersion("4.1.0.0")]
[assembly: AssemblyFileVersion("4.1.0.0")]
[assembly: AssemblyInformationalVersion("4.1")]

namespace iBogyKeyFix
{
    public static class KeyFixSettings
    {
        public static bool ShowNetMonitor = true;
        public static bool NetMonitorLeft = false;
        public static bool AutoUnit = false; // Default: Fixed as KB/s
        public static bool AutoSwitchLang = true;
        public static bool ArabicUi = false; // Default: English UI (matches iBogy.exe)
        public static int HotkeyIndex = 0;

        public static string IniPath
        {
            get
            {
                try
                {
                    string dir = Path.GetDirectoryName(Application.ExecutablePath);
                    if (!string.IsNullOrEmpty(dir)) return Path.Combine(dir, "iBogyKeyFix.ini");
                }
                catch { }
                return "iBogyKeyFix.ini";
            }
        }

        public static bool DetectWin11CenteredTaskbar()
        {
            try
            {
                if (Environment.OSVersion.Version.Build < 22000) return false;
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", false))
                {
                    if (k == null) return true; // Win11 default is centered
                    object v = k.GetValue("TaskbarAl", 1);
                    return Convert.ToInt32(v) != 0; // 0 = Left-aligned, 1 = Centered
                }
            }
            catch { return false; }
        }

        public static bool IsLightTaskbar()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (k == null) return false;
                    object v = k.GetValue("SystemUsesLightTheme", 0);
                    return Convert.ToInt32(v) == 1;
                }
            }
            catch { return false; }
        }

        public static void Load(out bool isFirstRun)
        {
            isFirstRun = !File.Exists(IniPath);
            if (isFirstRun)
            {
                ShowNetMonitor = true;
                NetMonitorLeft = DetectWin11CenteredTaskbar();
                AutoUnit = false;
                AutoSwitchLang = true;
                ArabicUi = false;
                HotkeyIndex = 0;
                return;
            }

            try
            {
                foreach (string line in File.ReadAllLines(IniPath, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    if (key == "ShowNetMonitor") ShowNetMonitor = (val == "1");
                    else if (key == "NetMonitorLeft") NetMonitorLeft = (val == "1");
                    else if (key == "AutoUnit") AutoUnit = (val == "1");
                    else if (key == "AutoSwitchLang") AutoSwitchLang = (val == "1");
                    else if (key == "Language") ArabicUi = val.Equals("ar", StringComparison.OrdinalIgnoreCase);
                    else if (key == "HotkeyIndex") { int h; if (int.TryParse(val, out h)) HotkeyIndex = h; }
                }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("FirstRunInitialized=1");
                sb.AppendLine("ShowNetMonitor=" + (ShowNetMonitor ? "1" : "0"));
                sb.AppendLine("NetMonitorLeft=" + (NetMonitorLeft ? "1" : "0"));
                sb.AppendLine("AutoUnit=" + (AutoUnit ? "1" : "0"));
                sb.AppendLine("AutoSwitchLang=" + (AutoSwitchLang ? "1" : "0"));
                sb.AppendLine("Language=" + (ArabicUi ? "ar" : "en"));
                sb.AppendLine("HotkeyIndex=" + HotkeyIndex);
                File.WriteAllText(IniPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }
    }

    public static class SpeedFormatter
    {
        // Matches user's exact TrafficMonitor defaults: Byte unit (B), Fixed KB/s, 4-char dynamic precision, space before unit
        public static string FormatSpeed(double bytesPerSec, bool autoUnit)
        {
            if (bytesPerSec < 0 || double.IsNaN(bytesPerSec) || double.IsInfinity(bytesPerSec))
                bytesPerSec = 0;

            double kb = bytesPerSec / 1024.0;
            double val;
            string unit;
            if (!autoUnit || kb < 1024.0)
            {
                val = kb;
                unit = "KB/s";
            }
            else
            {
                val = kb / 1024.0;
                unit = "MB/s";
            }

            string num;
            if (val < 9.995)
                num = val.ToString("0.00", CultureInfo.InvariantCulture);
            else if (val < 99.95)
                num = val.ToString("0.0", CultureInfo.InvariantCulture);
            else
                num = Math.Round(val).ToString("0", CultureInfo.InvariantCulture);

            return num + " " + unit;
        }
    }

    public static class Arabic101Converter
    {
        private static readonly Dictionary<char, string> EnToAr = new Dictionary<char, string>();
        private static readonly Dictionary<char, string> EnShiftHamzaToAr = new Dictionary<char, string>();
        private static readonly Dictionary<char, string> EnShiftSymbolToAr = new Dictionary<char, string>();
        private static readonly Dictionary<char, char> ArToEn = new Dictionary<char, char>();

        static Arabic101Converter()
        {
            EnToAr['`'] = "ذ";
            EnToAr['q'] = "ض"; EnToAr['w'] = "ص"; EnToAr['e'] = "ث"; EnToAr['r'] = "ق";
            EnToAr['t'] = "ف"; EnToAr['y'] = "غ"; EnToAr['u'] = "ع"; EnToAr['i'] = "ه";
            EnToAr['o'] = "خ"; EnToAr['p'] = "ح"; EnToAr['['] = "ج"; EnToAr[']'] = "د";

            EnToAr['a'] = "ش"; EnToAr['s'] = "س"; EnToAr['d'] = "ي"; EnToAr['f'] = "ب";
            EnToAr['g'] = "ل"; EnToAr['h'] = "ا"; EnToAr['j'] = "ت"; EnToAr['k'] = "ن";
            EnToAr['l'] = "م"; EnToAr[';'] = "ك"; EnToAr['\''] = "ط";

            EnToAr['z'] = "ئ"; EnToAr['x'] = "ء"; EnToAr['c'] = "ؤ"; EnToAr['v'] = "ر";
            EnToAr['b'] = "لا"; EnToAr['n'] = "ى"; EnToAr['m'] = "ة";
            EnToAr[','] = "و"; EnToAr['.'] = "ز"; EnToAr['/'] = "ظ";

            EnShiftHamzaToAr['H'] = "أ";
            EnShiftHamzaToAr['Y'] = "إ";
            EnShiftHamzaToAr['N'] = "آ";
            EnShiftHamzaToAr['G'] = "لأ";
            EnShiftHamzaToAr['T'] = "لإ";
            EnShiftHamzaToAr['B'] = "لآ";

            EnShiftSymbolToAr['~'] = "ّ";
            EnShiftSymbolToAr['?'] = "؟";
            EnShiftSymbolToAr['<'] = ",";
            EnShiftSymbolToAr['>'] = ".";
            EnShiftSymbolToAr['{'] = "<";
            EnShiftSymbolToAr['}'] = ">";
            EnShiftSymbolToAr['K'] = "،";
            EnShiftSymbolToAr['P'] = "؛";
            EnShiftSymbolToAr['L'] = "/";
            EnShiftSymbolToAr['D'] = "]";
            EnShiftSymbolToAr['F'] = "[";
            EnShiftSymbolToAr['C'] = "}";
            EnShiftSymbolToAr['V'] = "{";
            EnShiftSymbolToAr['J'] = "ـ";
            EnShiftSymbolToAr['I'] = "÷";
            EnShiftSymbolToAr['O'] = "×";
            EnShiftSymbolToAr['Q'] = "َ";
            EnShiftSymbolToAr['W'] = "ً";
            EnShiftSymbolToAr['E'] = "ُ";
            EnShiftSymbolToAr['R'] = "ٌ";
            EnShiftSymbolToAr['A'] = "ِ";
            EnShiftSymbolToAr['S'] = "ٍ";
            EnShiftSymbolToAr['X'] = "ْ";

            ArToEn['ذ'] = '`';
            ArToEn['ض'] = 'q'; ArToEn['ص'] = 'w'; ArToEn['ث'] = 'e'; ArToEn['ق'] = 'r';
            ArToEn['ف'] = 't'; ArToEn['غ'] = 'y'; ArToEn['ع'] = 'u'; ArToEn['ه'] = 'i';
            ArToEn['خ'] = 'o'; ArToEn['ح'] = 'p'; ArToEn['ج'] = '['; ArToEn['د'] = ']';

            ArToEn['ش'] = 'a'; ArToEn['س'] = 's'; ArToEn['ي'] = 'd'; ArToEn['ب'] = 'f';
            ArToEn['ل'] = 'g'; ArToEn['ا'] = 'h'; ArToEn['ت'] = 'j'; ArToEn['ن'] = 'k';
            ArToEn['م'] = 'l'; ArToEn['ك'] = ';'; ArToEn['ط'] = '\'';

            ArToEn['ئ'] = 'z'; ArToEn['ء'] = 'x'; ArToEn['ؤ'] = 'c'; ArToEn['ر'] = 'v';
            ArToEn['ى'] = 'n'; ArToEn['ة'] = 'm'; ArToEn['و'] = ','; ArToEn['ز'] = '.';
            ArToEn['ظ'] = '/';

            ArToEn['أ'] = 'H'; ArToEn['إ'] = 'Y'; ArToEn['آ'] = 'N';
            ArToEn['؟'] = '?'; ArToEn['،'] = 'K'; ArToEn['؛'] = 'P'; ArToEn['ـ'] = 'J';
            ArToEn['َ'] = 'Q'; ArToEn['ً'] = 'W'; ArToEn['ُ'] = 'E'; ArToEn['ٌ'] = 'R';
            ArToEn['ِ'] = 'A'; ArToEn['ٍ'] = 'S'; ArToEn['ْ'] = 'X'; ArToEn['ّ'] = '~';
            ArToEn['÷'] = 'I'; ArToEn['×'] = 'O';
        }

        public static string ConvertSmart(string input, out bool convertedToArabic)
        {
            convertedToArabic = false;
            if (string.IsNullOrEmpty(input)) return input;

            int arCount = 0, enCount = 0;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if ((c >= '\u0600' && c <= '\u06FF') || (c >= '\uFE70' && c <= '\uFEFF'))
                    arCount++;
                else if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'))
                    enCount++;
            }

            if (arCount == 0 && enCount == 0)
            {
                for (int i = 0; i < input.Length; i++)
                {
                    if (EnToAr.ContainsKey(input[i])) enCount++;
                }
            }

            if (arCount > enCount)
            {
                convertedToArabic = false;
                return ConvertArabicToEnglish(input);
            }
            convertedToArabic = true;
            return ConvertEnglishToArabic(input);
        }

        public static string ConvertEnglishToArabic(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;

            int upper = 0, totalLetters = 0;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c >= 'A' && c <= 'Z') { upper++; totalLetters++; }
                else if (c >= 'a' && c <= 'z') { totalLetters++; }
            }
            bool capsLock = (totalLetters >= 2 && (upper * 100 / totalLetters) >= 60);

            StringBuilder sb = new StringBuilder(input.Length * 2);
            bool atWordStart = true;

            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (char.IsWhiteSpace(c)) { sb.Append(c); atWordStart = true; continue; }

                if (capsLock && c >= 'A' && c <= 'Z')
                {
                    string mapped;
                    if (EnToAr.TryGetValue(char.ToLowerInvariant(c), out mapped)) { sb.Append(mapped); atWordStart = false; continue; }
                }

                string hamza;
                if (!capsLock && EnShiftHamzaToAr.TryGetValue(c, out hamza)) { sb.Append(hamza); atWordStart = false; continue; }

                if (!capsLock && atWordStart && c >= 'A' && c <= 'Z')
                {
                    string mappedLow;
                    if (EnToAr.TryGetValue(char.ToLowerInvariant(c), out mappedLow)) { sb.Append(mappedLow); atWordStart = false; continue; }
                }

                string sym;
                if (!capsLock && EnShiftSymbolToAr.TryGetValue(c, out sym)) { sb.Append(sym); atWordStart = false; continue; }

                string std;
                if (EnToAr.TryGetValue(c, out std)) { sb.Append(std); atWordStart = false; continue; }

                if (c >= 'A' && c <= 'Z')
                {
                    string fb;
                    if (EnToAr.TryGetValue(char.ToLowerInvariant(c), out fb)) { sb.Append(fb); atWordStart = false; continue; }
                }

                sb.Append(c);
                atWordStart = false;
            }
            return sb.ToString();
        }

        public static string ConvertArabicToEnglish(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;
            StringBuilder sb = new StringBuilder(input.Length);

            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c == 'ل' && i + 1 < input.Length)
                {
                    char next = input[i + 1];
                    if (next == 'ا') { sb.Append('b'); i++; continue; }
                    if (next == 'آ') { sb.Append('B'); i++; continue; }
                    if (next == 'أ') { sb.Append('G'); i++; continue; }
                    if (next == 'إ') { sb.Append('T'); i++; continue; }
                }

                char en;
                if (ArToEn.TryGetValue(c, out en)) { sb.Append(en); continue; }
                sb.Append(c);
            }
            return sb.ToString();
        }
    }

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
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

        [DllImport("iphlpapi.dll")]
        private static extern int GetIfTable2(out IntPtr Table);

        [DllImport("iphlpapi.dll")]
        private static extern void FreeMibTable(IntPtr Memory);

        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint LWA_COLORKEY = 0x00000001;
        private const uint GA_PARENT = 1;
        private static readonly IntPtr HWND_TOP = IntPtr.Zero;

        private readonly ContextMenuStrip _menu;
        private readonly ToolTip _tip;
        private readonly System.Windows.Forms.Timer _timer;
        private readonly Action _onOpenSettings;
        private readonly Font _font;
        private readonly Stopwatch _sw;

        private Color _chromaKey;
        private Color _textColor;
        private string _upText = "↑: 0.00 KB/s";
        private string _downText = "↓: 0.00 KB/s";

        private bool _hasPrev = false;
        private ulong _prevSent = 0;
        private ulong _prevRecv = 0;
        private ulong _sessionSent = 0;
        private ulong _sessionRecv = 0;
        private string _activeAdapter = "Network";
        private int _repositionCounter = 0;
        private int _lastClientX = int.MinValue;
        private int _lastClientY = int.MinValue;
        private string _cachedTipText = "";
        private string _lastTipText = "";

        public TaskbarNetSpeedForm(ContextMenuStrip menu, Action onOpenSettings)
        {
            _menu = menu;
            _onOpenSettings = onOpenSettings;
            _font = new Font("Segoe UI", 9.0f, FontStyle.Regular);
            _sw = new Stopwatch();

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(104, 34);
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);

            UpdateThemeColors();
            BackColor = _chromaKey;
            TransparencyKey = _chromaKey;

            MouseUp += (s, e) =>
            {
                if (e.Button == MouseButtons.Right && _menu != null)
                    _menu.Show(Cursor.Position);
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
                cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyLayeredColorKey();
            AttachAndPositionOnTaskbar(true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (SolidBrush bg = new SolidBrush(_chromaKey))
            {
                e.Graphics.FillRectangle(bg, ClientRectangle);
            }
            TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(e.Graphics, _upText, _font, new Rectangle(2, 0, Width - 4, 17), _textColor, _chromaKey, flags);
            TextRenderer.DrawText(e.Graphics, _downText, _font, new Rectangle(2, 17, Width - 4, 17), _textColor, _chromaKey, flags);
        }

        private static uint ToColorRef(Color c)
        {
            return (uint)(c.R | (c.G << 8) | (c.B << 16));
        }

        private void UpdateThemeColors()
        {
            if (KeyFixSettings.IsLightTaskbar())
            {
                _chromaKey = Color.FromArgb(242, 242, 242);
                _textColor = Color.FromArgb(24, 24, 24);
            }
            else
            {
                _chromaKey = Color.FromArgb(30, 30, 30);
                _textColor = Color.FromArgb(245, 245, 245);
            }
        }

        private void ApplyLayeredColorKey()
        {
            try
            {
                if (IsHandleCreated)
                    SetLayeredWindowAttributes(Handle, ToColorRef(_chromaKey), 255, LWA_COLORKEY);
            }
            catch { }
        }

        public void SetMonitorActive(bool active)
        {
            if (active)
            {
                ApplyThemeColor();
                if (!IsHandleCreated) CreateHandle();
                AttachAndPositionOnTaskbar(true);
                Show();
                Invalidate();
                _sw.Restart();
                _timer.Start();
            }
            else
            {
                _timer.Stop();
                Hide();
            }
        }

        public void ApplyThemeColor()
        {
            Color oldChroma = _chromaKey;
            Color oldText = _textColor;
            UpdateThemeColors();
            if (_chromaKey != oldChroma || _textColor != oldText)
            {
                BackColor = _chromaKey;
                TransparencyKey = _chromaKey;
                ApplyLayeredColorKey();
                Invalidate();
            }
        }

        public void RepositionOnTaskbar()
        {
            AttachAndPositionOnTaskbar(true);
        }

        private void AttachAndPositionOnTaskbar(bool force)
        {
            try
            {
                if (!IsHandleCreated) return;
                if (!force && _menu != null && _menu.Visible) return;

                IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
                if (trayWnd == IntPtr.Zero) return;

                bool alreadyAttached = (GetAncestor(Handle, GA_PARENT) == trayWnd);
                if (!alreadyAttached)
                {
                    SetParent(Handle, trayWnd);
                    ApplyLayeredColorKey();
                }

                RECT trayRc;
                if (!GetWindowRect(trayWnd, out trayRc)) return;

                int barW = trayRc.Right - trayRc.Left;
                int barH = Math.Max(28, trayRc.Bottom - trayRc.Top);
                int clientY = Math.Max(0, (barH - Height) / 2);
                int clientX;

                if (KeyFixSettings.NetMonitorLeft)
                {
                    clientX = 12;
                }
                else
                {
                    IntPtr notifyWnd = FindWindowEx(trayWnd, IntPtr.Zero, "TrayNotifyWnd", null);
                    RECT notifyRc;
                    if (notifyWnd != IntPtr.Zero && GetWindowRect(notifyWnd, out notifyRc) && notifyRc.Left > trayRc.Left + 120)
                        clientX = (notifyRc.Left - trayRc.Left) - Width - 6;
                    else
                        clientX = barW - Width - 180;
                }

                if (!force && alreadyAttached && clientX == _lastClientX && clientY == _lastClientY && IsWindowVisible(Handle))
                    return;

                _lastClientX = clientX;
                _lastClientY = clientY;
                uint flags = SWP_NOACTIVATE | (KeyFixSettings.ShowNetMonitor ? SWP_SHOWWINDOW : 0u);
                SetWindowPos(Handle, HWND_TOP, clientX, clientY, Width, Height, flags);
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

                if (_hasPrev)
                {
                    ulong ds = (sent >= _prevSent) ? (sent - _prevSent) : 0;
                    ulong dr = (recv >= _prevRecv) ? (recv - _prevRecv) : 0;
                    _sessionSent += ds;
                    _sessionRecv += dr;

                    string newUp = "↑: " + SpeedFormatter.FormatSpeed(ds / dt, KeyFixSettings.AutoUnit);
                    string newDown = "↓: " + SpeedFormatter.FormatSpeed(dr / dt, KeyFixSettings.AutoUnit);
                    if (newUp != _upText || newDown != _downText)
                    {
                        _upText = newUp;
                        _downText = newDown;
                        Invalidate();
                    }

                    _cachedTipText = string.Format(
                        CultureInfo.InvariantCulture,
                        "iBOGY Net Speed\r\nAdapter: {0}\r\nTotal ↑: {1:N1} MB  |  ↓: {2:N1} MB\r\nDouble-click for settings",
                        adapter,
                        _sessionSent / 1048576.0,
                        _sessionRecv / 1048576.0);
                }

                _prevSent = sent;
                _prevRecv = recv;
                _hasPrev = true;
                _activeAdapter = adapter;

                _repositionCounter++;
                if (_repositionCounter >= 3)
                {
                    _repositionCounter = 0;
                    ApplyThemeColor();
                    AttachAndPositionOnTaskbar(false);
                }
            }
            catch { }
        }

        private static void SampleCounters(out ulong totalSent, out ulong totalRecv, out string adapterName)
        {
            totalSent = 0;
            totalRecv = 0;
            adapterName = "Disconnected";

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
                        ulong hwSent = 0, hwRecv = 0, hwBest = 0;
                        string hwName = "Network";

                        ulong anySent = 0, anyRecv = 0, anyBest = 0;
                        string anyName = "Network";

                        for (uint i = 0; i < num; i++)
                        {
                            MIB_IF_ROW2 row = (MIB_IF_ROW2)Marshal.PtrToStructure(rowPtr, typeof(MIB_IF_ROW2));
                            rowPtr = new IntPtr(rowPtr.ToInt64() + rowSize);

                            if (row.OperStatus != 1) continue; // IfOperStatusUp
                            if ((row.InterfaceAndOperStatusFlags & 0x02) != 0) continue; // FilterInterface
                            if (row.Type == 24 || row.Type == 131) continue; // Loopback / Tunnel

                            bool isHw = (row.InterfaceAndOperStatusFlags & 0x01) != 0;
                            ulong traffic = row.InOctets + row.OutOctets;
                            string name = !string.IsNullOrEmpty(row.Alias) ? row.Alias : row.Description;

                            anySent += row.OutOctets;
                            anyRecv += row.InOctets;
                            if (traffic >= anyBest) { anyBest = traffic; anyName = name; }

                            if (isHw)
                            {
                                hasHw = true;
                                hwSent += row.OutOctets;
                                hwRecv += row.InOctets;
                                if (traffic >= hwBest) { hwBest = traffic; hwName = name; }
                            }
                        }

                        if (hasHw)
                        {
                            totalSent = hwSent;
                            totalRecv = hwRecv;
                            adapterName = hwName;
                        }
                        else
                        {
                            totalSent = anySent;
                            totalRecv = anyRecv;
                            adapterName = anyName;
                        }
                        return;
                    }
                    finally
                    {
                        FreeMibTable(table);
                    }
                }
            }
            catch { }

            // Fallback only if GetIfTable2 fails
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
                    totalSent += s;
                    totalRecv += r;
                    if ((s + r) >= bestTraffic)
                    {
                        bestTraffic = s + r;
                        adapterName = ni.Name;
                    }
                }
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _timer.Stop(); _timer.Dispose(); } catch { }
                try { _tip.Dispose(); } catch { }
                try { _font.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class KeyFixTrayWindow : Form
    {
        private const int WM_HOTKEY = 0x0312;
        private const uint WM_INPUTLANGCHANGEREQUEST = 0x0050;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint MOD_NOREPEAT = 0x4000;
        private const uint VK_OEM_3 = 0xC0;
        private const uint VK_PAUSE = 0x13;
        private const int HOTKEY_ID = 0x4247;
        private const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "iBogyKeyFix";
        private static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);
        internal static readonly uint WM_SHOW_KEYFIX = RegisterWindowMessage("iBogyKeyFix_ShowWindow_v41");

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        internal static extern uint RegisterWindowMessage(string lpString);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")]
        private static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        internal static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern int GetKeyboardLayoutList(int nBuff, [Out] IntPtr[] lpList);
        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public INPUTUNION U; }
        [StructLayout(LayoutKind.Explicit)] private struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const ushort VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3, VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LMENU = 0xA4, VK_RMENU = 0xA5, VK_C = 0x43, VK_V = 0x56;

        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _miHeader, _miOpen, _miToggle, _miAutoLang, _miStartup, _miNetMon, _miNetLeft, _miLang, _miExit;
        private readonly Panel _statusBanner;
        private readonly Label _lblStatus, _lblHotkey, _lblTestTitle, _lblTestHint, _lblNetTitle, _lblUnit, _lblIdleNote;
        private readonly Button _btnLang, _btnHide, _btnExit;
        private readonly ComboBox _cmbHotkey, _cmbUnit;
        private readonly CheckBox _chkEnabled, _chkAutoLang, _chkStartup, _chkNetMon, _chkNetLeft;
        private readonly TextBox _txtTest;
        private readonly TaskbarNetSpeedForm _netForm;

        private bool _allowShow, _exiting = false, _enabled = true, _busy = false, _hotkeyOk = false, _syncingUi = false;
        private uint _activeVk = VK_OEM_3;
        private string _shortcutLabel = "Ctrl + ~ (ذ)";
        private readonly bool _silentStart;

        public KeyFixTrayWindow(bool silentStart, bool isFirstRun)
        {
            _silentStart = silentStart;
            _allowShow = !silentStart;

            if (isFirstRun)
            {
                // Recommended default: auto-start silently on Windows boot; user can disable anytime.
                SetStartupEnabled(true);
                KeyFixSettings.Save();
            }

            Icon appIcon = null;
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            if (appIcon == null) appIcon = SystemIcons.Application;
            Icon = appIcon;

            Text = "iBOGY KeyFix v4.1 — Keyboard Fixer & Net Speed";
            ClientSize = new Size(496, 468);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(18, 20, 26);
            ForeColor = Color.FromArgb(240, 242, 247);
            Font = new Font("Segoe UI", 9.0f);
            ShowInTaskbar = !silentStart;

            Controls.Add(new Panel { Location = new Point(0, 0), Size = new Size(496, 4), BackColor = Color.FromArgb(255, 102, 0) });

            _statusBanner = new Panel { Location = new Point(16, 14), Size = new Size(358, 40), BackColor = Color.FromArgb(24, 92, 54) };
            _lblStatus = new Label
            {
                Location = new Point(6, 0), Size = new Size(346, 40),
                TextAlign = ContentAlignment.MiddleCenter,
                UseCompatibleTextRendering = true,
                Font = new Font("Segoe UI Semibold", 9.8f, FontStyle.Bold),
                ForeColor = Color.White, Text = "Initializing..."
            };
            _statusBanner.Controls.Add(_lblStatus);
            Controls.Add(_statusBanner);

            _btnLang = new Button
            {
                Location = new Point(382, 14), Size = new Size(98, 40),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(0, 128, 128),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Text = "العربية"
            };
            _btnLang.FlatAppearance.BorderSize = 0;
            _btnLang.Click += (s, e) => ToggleLanguage();
            Controls.Add(_btnLang);

            _lblHotkey = new Label { Location = new Point(16, 68), Size = new Size(200, 26), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(190, 196, 210) };
            Controls.Add(_lblHotkey);

            _cmbHotkey = new ComboBox { Location = new Point(226, 67), Size = new Size(254, 28), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Color.FromArgb(30, 34, 44), ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 9.2f) };
            _cmbHotkey.Items.AddRange(new object[] { "Ctrl + ~ (ذ)", "Ctrl + Shift + ~ (ذ)", "Alt + ~ (ذ)", "Pause / Break" });
            _cmbHotkey.SelectedIndex = Math.Max(0, Math.Min(3, KeyFixSettings.HotkeyIndex));
            _cmbHotkey.SelectedIndexChanged += (s, e) =>
            {
                if (_syncingUi) return;
                KeyFixSettings.HotkeyIndex = _cmbHotkey.SelectedIndex;
                KeyFixSettings.Save();
                if (_enabled && IsHandleCreated) RegisterGlobalShortcut(true, false);
            };
            Controls.Add(_cmbHotkey);

            _lblTestTitle = new Label { Location = new Point(16, 105), Size = new Size(464, 20), ForeColor = Color.FromArgb(255, 136, 51), Font = new Font("Segoe UI Semibold", 9.0f, FontStyle.Bold) };
            Controls.Add(_lblTestTitle);

            _txtTest = new TextBox { Location = new Point(16, 128), Size = new Size(464, 34), Font = new Font("Segoe UI", 12.0f, FontStyle.Bold), BackColor = Color.FromArgb(28, 32, 42), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Text = "hgsghl ugd;l" };
            Controls.Add(_txtTest);

            _lblTestHint = new Label { Location = new Point(16, 165), Size = new Size(464, 22), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(160, 168, 184), Font = new Font("Segoe UI", 8.4f) };
            Controls.Add(_lblTestHint);

            _chkEnabled = new CheckBox { Location = new Point(18, 198), Size = new Size(460, 24), Checked = true, ForeColor = Color.FromArgb(230, 234, 242) };
            _chkEnabled.CheckedChanged += (s, e) => { if (!_syncingUi) SetEnabledState(_chkEnabled.Checked); };
            Controls.Add(_chkEnabled);

            _chkAutoLang = new CheckBox { Location = new Point(18, 224), Size = new Size(460, 24), Checked = KeyFixSettings.AutoSwitchLang, ForeColor = Color.FromArgb(230, 234, 242) };
            _chkAutoLang.CheckedChanged += (s, e) => { if (!_syncingUi) { KeyFixSettings.AutoSwitchLang = _chkAutoLang.Checked; KeyFixSettings.Save(); SyncCheckStates(); } };
            Controls.Add(_chkAutoLang);

            _chkStartup = new CheckBox { Location = new Point(18, 250), Size = new Size(460, 24), Checked = IsStartupEnabled(), ForeColor = Color.FromArgb(230, 234, 242) };
            _chkStartup.CheckedChanged += (s, e) => { if (!_syncingUi) { SetStartupEnabled(_chkStartup.Checked); SyncCheckStates(); } };
            Controls.Add(_chkStartup);

            // --- Taskbar Net Speed Monitor Section ---
            Controls.Add(new Panel { Location = new Point(16, 282), Size = new Size(464, 1), BackColor = Color.FromArgb(52, 58, 74) });
            _lblNetTitle = new Label { Location = new Point(16, 290), Size = new Size(464, 20), ForeColor = Color.FromArgb(255, 136, 51), Font = new Font("Segoe UI Semibold", 9.0f, FontStyle.Bold) };
            Controls.Add(_lblNetTitle);

            _chkNetMon = new CheckBox { Location = new Point(18, 314), Size = new Size(460, 24), Checked = KeyFixSettings.ShowNetMonitor, ForeColor = Color.FromArgb(230, 234, 242) };
            _chkNetMon.CheckedChanged += (s, e) => { if (!_syncingUi) { KeyFixSettings.ShowNetMonitor = _chkNetMon.Checked; KeyFixSettings.Save(); if (_netForm != null) _netForm.SetMonitorActive(_chkNetMon.Checked); SyncCheckStates(); } };
            Controls.Add(_chkNetMon);

            _chkNetLeft = new CheckBox { Location = new Point(18, 340), Size = new Size(460, 24), Checked = KeyFixSettings.NetMonitorLeft, ForeColor = Color.FromArgb(230, 234, 242) };
            _chkNetLeft.CheckedChanged += (s, e) => { if (!_syncingUi) { KeyFixSettings.NetMonitorLeft = _chkNetLeft.Checked; KeyFixSettings.Save(); if (_netForm != null) _netForm.RepositionOnTaskbar(); SyncCheckStates(); } };
            Controls.Add(_chkNetLeft);

            _lblUnit = new Label { Location = new Point(18, 370), Size = new Size(190, 24), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(190, 196, 210) };
            Controls.Add(_lblUnit);

            _cmbUnit = new ComboBox { Location = new Point(226, 368), Size = new Size(254, 26), DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Color.FromArgb(30, 34, 44), ForeColor = Color.White };
            _cmbUnit.Items.AddRange(new object[] { "Fixed (KB/s)", "Auto (KB/s - MB/s)" });
            _cmbUnit.SelectedIndex = KeyFixSettings.AutoUnit ? 1 : 0;
            _cmbUnit.SelectedIndexChanged += (s, e) => { if (!_syncingUi) { KeyFixSettings.AutoUnit = (_cmbUnit.SelectedIndex == 1); KeyFixSettings.Save(); } };
            Controls.Add(_cmbUnit);

            _lblIdleNote = new Label { Location = new Point(16, 400), Size = new Size(464, 18), TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.FromArgb(118, 198, 148), Font = new Font("Segoe UI", 8.1f) };
            Controls.Add(_lblIdleNote);

            _btnHide = new Button { Location = new Point(16, 422), Size = new Size(288, 36), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(255, 102, 0), ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 9.2f, FontStyle.Bold), Cursor = Cursors.Hand };
            _btnHide.FlatAppearance.BorderSize = 0;
            _btnHide.Click += (s, e) => HideToTray(true);
            Controls.Add(_btnHide);

            _btnExit = new Button { Location = new Point(316, 422), Size = new Size(164, 36), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(62, 68, 82), ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 9.0f), Cursor = Cursors.Hand };
            _btnExit.FlatAppearance.BorderSize = 0;
            _btnExit.Click += (s, e) => ExitCleanly();
            Controls.Add(_btnExit);

            // --- System Tray Menu ---
            _menu = new ContextMenuStrip();
            _miHeader = new ToolStripMenuItem("iBOGY KeyFix v4.1") { Enabled = false, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            _miOpen = new ToolStripMenuItem("", null, (s, e) => ShowStatusWindow());
            _miToggle = new ToolStripMenuItem("", null, (s, e) => SetEnabledState(!_enabled)) { Checked = true };
            _miAutoLang = new ToolStripMenuItem("", null, (s, e) => { KeyFixSettings.AutoSwitchLang = !KeyFixSettings.AutoSwitchLang; KeyFixSettings.Save(); SyncCheckStates(); }) { Checked = KeyFixSettings.AutoSwitchLang };
            _miNetMon = new ToolStripMenuItem("", null, (s, e) => { KeyFixSettings.ShowNetMonitor = !KeyFixSettings.ShowNetMonitor; KeyFixSettings.Save(); if (_netForm != null) _netForm.SetMonitorActive(KeyFixSettings.ShowNetMonitor); SyncCheckStates(); }) { Checked = KeyFixSettings.ShowNetMonitor };
            _miNetLeft = new ToolStripMenuItem("", null, (s, e) => { KeyFixSettings.NetMonitorLeft = !KeyFixSettings.NetMonitorLeft; KeyFixSettings.Save(); if (_netForm != null) _netForm.RepositionOnTaskbar(); SyncCheckStates(); }) { Checked = KeyFixSettings.NetMonitorLeft };
            _miStartup = new ToolStripMenuItem("", null, (s, e) => { SetStartupEnabled(!IsStartupEnabled()); SyncCheckStates(); }) { Checked = IsStartupEnabled() };
            _miLang = new ToolStripMenuItem("", null, (s, e) => ToggleLanguage());
            _miExit = new ToolStripMenuItem("", null, (s, e) => ExitCleanly());

            _menu.Items.Add(_miHeader);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miOpen);
            _menu.Items.Add(_miToggle);
            _menu.Items.Add(_miAutoLang);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miNetMon);
            _menu.Items.Add(_miNetLeft);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miStartup);
            _menu.Items.Add(_miLang);
            _menu.Items.Add(_miExit);

            _tray = new NotifyIcon { Icon = appIcon, ContextMenuStrip = _menu, Visible = true };
            _tray.DoubleClick += (s, e) => ShowStatusWindow();

            _netForm = new TaskbarNetSpeedForm(_menu, ShowStatusWindow);
            if (KeyFixSettings.ShowNetMonitor) _netForm.SetMonitorActive(true);

            ApplyLanguage();

            FormClosing += (s, e) =>
            {
                if (!_exiting && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    HideToTray(true);
                }
            };
            FormClosed += (s, e) =>
            {
                try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { }
                try { _netForm.Close(); _netForm.Dispose(); } catch { }
                _tray.Visible = false;
                _tray.Dispose();
            };
        }

        private void ToggleLanguage()
        {
            KeyFixSettings.ArabicUi = !KeyFixSettings.ArabicUi;
            KeyFixSettings.Save();
            ApplyLanguage();
        }

        private void ApplyLanguage()
        {
            bool ar = KeyFixSettings.ArabicUi;
            RightToLeft rtl = ar ? RightToLeft.Yes : RightToLeft.No;

            _lblStatus.RightToLeft = rtl;
            _lblHotkey.RightToLeft = rtl;
            _lblTestTitle.RightToLeft = rtl;
            _lblTestHint.RightToLeft = rtl;
            _chkEnabled.RightToLeft = rtl;
            _chkAutoLang.RightToLeft = rtl;
            _chkStartup.RightToLeft = rtl;
            _lblNetTitle.RightToLeft = rtl;
            _chkNetMon.RightToLeft = rtl;
            _chkNetLeft.RightToLeft = rtl;
            _lblUnit.RightToLeft = rtl;
            _menu.RightToLeft = rtl;

            if (ar)
            {
                Text = "iBOGY KeyFix v4.1 — مصحح الكيبورد وسرعة الإنترنت";
                _btnLang.Text = "English";
                _lblHotkey.Text = "اختصار التحويل:";
                _lblTestTitle.Text = "جرّب هنا فوراً (ظلّل النص واضغط الاختصار):";
                _chkEnabled.Text = "تفعيل مصحح الكيبورد";
                _chkAutoLang.Text = "تبديل لغة الكيبورد تلقائياً";
                _chkStartup.Text = "التشغيل تلقائياً مع الويندوز (موصى به)";
                _lblNetTitle.Text = "عداد سرعة الإنترنت في شريط المهام";
                _chkNetMon.Text = "إظهار سرعة الإنترنت في شريط المهام";
                _chkNetLeft.Text = "الوضع على يسار شريط المهام (مناسب لويندوز 11)";
                _lblUnit.Text = "وحدة السرعة:";
                _lblIdleNote.Text = "يعمل في الخلفية بصمت بدون استهلاك موارد  •  ~0% معالج";
                _btnHide.Text = "تصغير جنب الساعة";
                _btnExit.Text = "إغلاق";

                _miHeader.Text = "iBOGY KeyFix v4.1";
                _miOpen.Text = "فتح الإعدادات والتجربة...";
                _miAutoLang.Text = "تبديل لغة الكيبورد تلقائياً";
                _miNetMon.Text = "إظهار سرعة الإنترنت في شريط المهام";
                _miNetLeft.Text = "الوضع على يسار شريط المهام (ويندوز 11)";
                _miStartup.Text = "التشغيل مع الويندوز (موصى به)";
                _miLang.Text = "English (الإنجليزية)";
                _miExit.Text = "إغلاق";
            }
            else
            {
                Text = "iBOGY KeyFix v4.1 — Keyboard Fixer & Net Speed";
                _btnLang.Text = "العربية";
                _lblHotkey.Text = "Shortcut Hotkey:";
                _lblTestTitle.Text = "Live Test (Select text && press hotkey):";
                _chkEnabled.Text = "Enable Keyboard Fixer";
                _chkAutoLang.Text = "Auto-switch keyboard language";
                _chkStartup.Text = "Start with Windows (Recommended)";
                _lblNetTitle.Text = "Taskbar Net Speed Monitor";
                _chkNetMon.Text = "Show Internet speed on taskbar";
                _chkNetLeft.Text = "Place on left side of taskbar (Windows 11)";
                _lblUnit.Text = "Speed Unit:";
                _lblIdleNote.Text = "Runs quietly in the background  •  ~0% CPU idle";
                _btnHide.Text = "Minimize to Tray";
                _btnExit.Text = "Exit";

                _miHeader.Text = "iBOGY KeyFix v4.1";
                _miOpen.Text = "Open Settings & Test...";
                _miAutoLang.Text = "Auto-switch keyboard language";
                _miNetMon.Text = "Show Internet speed on taskbar";
                _miNetLeft.Text = "Place on left side of taskbar (Win 11)";
                _miStartup.Text = "Start with Windows (Recommended)";
                _miLang.Text = "العربية (Arabic)";
                _miExit.Text = "Exit";
            }

            _lblHotkey.TextAlign = ar ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
            _lblUnit.TextAlign = ar ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
            _lblTestTitle.TextAlign = ar ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
            _lblNetTitle.TextAlign = ar ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
            _lblTestHint.TextAlign = ar ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;

            _syncingUi = true;
            try
            {
                int unitIdx = _cmbUnit.SelectedIndex < 0 ? (KeyFixSettings.AutoUnit ? 1 : 0) : _cmbUnit.SelectedIndex;
                _cmbUnit.Items.Clear();
                if (ar) _cmbUnit.Items.AddRange(new object[] { "ثابت (KB/s)", "تلقائي (KB/s - MB/s)" });
                else _cmbUnit.Items.AddRange(new object[] { "Fixed (KB/s)", "Auto (KB/s - MB/s)" });
                _cmbUnit.SelectedIndex = Math.Max(0, Math.Min(1, unitIdx));
            }
            finally { _syncingUi = false; }

            UpdateStatusUi();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!_allowShow && value)
            {
                if (!IsHandleCreated) CreateHandle();
                base.SetVisibleCore(false);
                return;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RegisterGlobalShortcut(_silentStart, true);
        }

        public static void BroadcastShowExisting()
        {
            try { if (WM_SHOW_KEYFIX != 0) PostMessage(HWND_BROADCAST, WM_SHOW_KEYFIX, IntPtr.Zero, IntPtr.Zero); } catch { }
        }

        private void ShowStatusWindow()
        {
            _allowShow = true;
            ShowInTaskbar = true;
            SyncCheckStates();
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate(); BringToFront(); TopMost = true; TopMost = false;
        }

        private void HideToTray(bool showBalloon)
        {
            _allowShow = false;
            ShowInTaskbar = false;
            Hide();
            if (showBalloon)
            {
                _tray.ShowBalloonTip(2500, "iBOGY KeyFix v4.1",
                    KeyFixSettings.ArabicUi ? ("شغّال في الخلفية بدون استهلاك موارد — " + _shortcutLabel) : ("Running quietly in tray (~0% idle CPU) — " + _shortcutLabel),
                    ToolTipIcon.Info);
            }
        }

        private void ExitCleanly()
        {
            _exiting = true;
            try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { }
            try { _netForm.Close(); _netForm.Dispose(); } catch { }
            _tray.Visible = false;
            Application.Exit();
        }

        private void SyncCheckStates()
        {
            _syncingUi = true;
            try
            {
                bool st = IsStartupEnabled();
                _chkEnabled.Checked = _enabled; _miToggle.Checked = _enabled;
                _chkAutoLang.Checked = KeyFixSettings.AutoSwitchLang; _miAutoLang.Checked = KeyFixSettings.AutoSwitchLang;
                _chkNetMon.Checked = KeyFixSettings.ShowNetMonitor; _miNetMon.Checked = KeyFixSettings.ShowNetMonitor;
                _chkNetLeft.Checked = KeyFixSettings.NetMonitorLeft; _miNetLeft.Checked = KeyFixSettings.NetMonitorLeft;
                _chkStartup.Checked = st; _miStartup.Checked = st;
            }
            finally { _syncingUi = false; }
        }

        private void SetEnabledState(bool enable)
        {
            _enabled = enable;
            if (_enabled) RegisterGlobalShortcut(true, false);
            else { try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { } _hotkeyOk = false; UpdateStatusUi(); }
            SyncCheckStates();
        }

        private void RegisterGlobalShortcut(bool silent, bool allowFallback)
        {
            try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { }
            uint[] mods = new uint[] { MOD_CONTROL, MOD_CONTROL | MOD_SHIFT, MOD_ALT, 0 };
            uint[] vks = new uint[] { VK_OEM_3, VK_OEM_3, VK_OEM_3, VK_PAUSE };
            string[] names = new string[] { "Ctrl + ~ (ذ)", "Ctrl + Shift + ~ (ذ)", "Alt + ~ (ذ)", "Pause / Break" };

            int startIdx = (KeyFixSettings.HotkeyIndex >= 0 && KeyFixSettings.HotkeyIndex < mods.Length) ? KeyFixSettings.HotkeyIndex : 0;
            bool ok = RegisterHotKey(Handle, HOTKEY_ID, mods[startIdx] | MOD_NOREPEAT, vks[startIdx]);
            int chosen = startIdx;

            if (!ok && allowFallback)
            {
                for (int i = 0; i < mods.Length; i++)
                {
                    if (i == startIdx) continue;
                    if (RegisterHotKey(Handle, HOTKEY_ID, mods[i] | MOD_NOREPEAT, vks[i])) { ok = true; chosen = i; break; }
                }
            }

            _hotkeyOk = ok;
            if (ok)
            {
                KeyFixSettings.HotkeyIndex = chosen;
                _activeVk = vks[chosen];
                _shortcutLabel = names[chosen];
                _syncingUi = true;
                try { if (_cmbHotkey.SelectedIndex != chosen) _cmbHotkey.SelectedIndex = chosen; } finally { _syncingUi = false; }
            }
            else _shortcutLabel = names[startIdx] + " (In Use!)";

            UpdateStatusUi();
            if (!silent && ok)
            {
                _tray.ShowBalloonTip(3000, "iBOGY KeyFix v4.1",
                    KeyFixSettings.ArabicUi ? ("ظلّل أي نص واضغط " + _shortcutLabel + " — يعمل بصمت (~0% معالج)") : ("Select any text and press " + _shortcutLabel + " (~0% idle CPU)"),
                    ToolTipIcon.Info);
            }
        }

        private void UpdateStatusUi()
        {
            bool ar = KeyFixSettings.ArabicUi;
            if (!_enabled)
            {
                _statusBanner.BackColor = Color.FromArgb(90, 94, 106);
                _lblStatus.Text = ar ? "متوقف مؤقتاً" : "PAUSED";
            }
            else if (_hotkeyOk)
            {
                _statusBanner.BackColor = Color.FromArgb(24, 118, 68);
                _lblStatus.Text = ar ? ("شغّال الآن — \u202A" + _shortcutLabel + "\u202C") : ("ACTIVE — " + _shortcutLabel);
            }
            else
            {
                _statusBanner.BackColor = Color.FromArgb(172, 46, 46);
                _lblStatus.Text = ar ? "الاختصار مستخدم — اختر غيره بالأسفل" : "Hotkey Busy — Pick another below";
            }

            _lblTestHint.Text = ar
                ? ("ظلّل النص فوق واضغط " + _shortcutLabel + " لتحويله — يشتغل في أي برنامج.")
                : ("Select the text above and press " + _shortcutLabel + " — works in any app.");

            _miToggle.Checked = _enabled;
            _miToggle.Text = ar ? (_enabled ? ("مفعّل الآن (" + _shortcutLabel + ")") : "متوقف مؤقتاً") : (_enabled ? ("Enabled (" + _shortcutLabel + ")") : "Paused");
            string tip = "iBOGY KeyFix v4.1 — " + (_enabled && _hotkeyOk ? _shortcutLabel : (ar ? "متوقف" : "Paused"));
            _tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        public static bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunRegKey, false))
                {
                    if (k == null) return false;
                    return !string.IsNullOrWhiteSpace(Convert.ToString(k.GetValue(RunValueName, "") ?? ""));
                }
            }
            catch { return false; }
        }

        public static void SetStartupEnabled(bool enable)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunRegKey, true))
                {
                    if (k == null) return;
                    if (enable) k.SetValue(RunValueName, "\"" + Application.ExecutablePath + "\" --silent", RegistryValueKind.String);
                    else k.DeleteValue(RunValueName, false);
                }
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (WM_SHOW_KEYFIX != 0 && (uint)m.Msg == WM_SHOW_KEYFIX) { ShowStatusWindow(); return; }
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
            {
                if (_enabled && !_busy) BeginInvoke(new Action(ProcessSelectedTextSwap));
                return;
            }
            base.WndProc(ref m);
        }

        private void ProcessSelectedTextSwap()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                IntPtr fgWnd = GetForegroundWindow();
                if (fgWnd == IntPtr.Zero) return;

                // Handle our own Live Test box directly to avoid UI-thread clipboard deadlock
                if (IsHandleCreated && fgWnd == Handle)
                {
                    if (_txtTest != null && _txtTest.SelectionLength > 0)
                    {
                        string sel = _txtTest.SelectedText;
                        if (!string.IsNullOrEmpty(sel))
                        {
                            bool toArLocal;
                            string convLocal = Arabic101Converter.ConvertSmart(sel, out toArLocal);
                            if (!string.Equals(convLocal, sel, StringComparison.Ordinal))
                            {
                                int start = _txtTest.SelectionStart;
                                _txtTest.SelectedText = convLocal;
                                _txtTest.Select(start, convLocal.Length);
                            }
                            if (KeyFixSettings.AutoSwitchLang) SwitchWindowInputLanguage(Handle, toArLocal);
                        }
                    }
                    return;
                }

                int[] watchKeys = new int[] { (int)_activeVk, VK_LCONTROL, VK_RCONTROL, VK_LSHIFT, VK_RSHIFT, VK_LMENU, VK_RMENU };
                for (int w = 0; w < 30; w++)
                {
                    bool anyDown = false;
                    for (int k = 0; k < watchKeys.Length; k++) if ((GetAsyncKeyState(watchKeys[k]) & 0x8000) != 0) { anyDown = true; break; }
                    if (!anyDown) break;
                    Thread.Sleep(15);
                }

                IDataObject backupData = null; string backupText = null; bool hadText = false;
                try
                {
                    if (Clipboard.ContainsText(TextDataFormat.UnicodeText)) { hadText = true; backupText = Clipboard.GetText(TextDataFormat.UnicodeText); }
                    else backupData = Clipboard.GetDataObject();
                }
                catch { }

                uint seqBefore = GetClipboardSequenceNumber();
                SendCtrlKey(VK_C);

                bool copied = false;
                for (int i = 0; i < 30; i++)
                {
                    Thread.Sleep(15);
                    if (GetClipboardSequenceNumber() != seqBefore) { copied = true; break; }
                }
                if (!copied) return;

                string selected = null;
                try { if (Clipboard.ContainsText(TextDataFormat.UnicodeText)) selected = Clipboard.GetText(TextDataFormat.UnicodeText); } catch { }
                if (string.IsNullOrEmpty(selected)) { RestoreClipboard(hadText, backupText, backupData); return; }

                bool toArabic;
                string converted = Arabic101Converter.ConvertSmart(selected, out toArabic);
                if (string.Equals(converted, selected, StringComparison.Ordinal)) { RestoreClipboard(hadText, backupText, backupData); return; }

                bool setOk = false;
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    try { Clipboard.SetText(converted, TextDataFormat.UnicodeText); setOk = true; break; }
                    catch { Thread.Sleep(25); }
                }
                if (setOk) { Thread.Sleep(20); SendCtrlKey(VK_V); Thread.Sleep(220); }

                RestoreClipboard(hadText, backupText, backupData);
                if (KeyFixSettings.AutoSwitchLang && fgWnd != IntPtr.Zero) SwitchWindowInputLanguage(fgWnd, toArabic);
            }
            catch { }
            finally { _busy = false; }
        }

        private static void RestoreClipboard(bool hadText, string backupText, IDataObject backupData)
        {
            try
            {
                if (hadText && backupText != null) Clipboard.SetText(backupText, TextDataFormat.UnicodeText);
                else if (backupData != null) Clipboard.SetDataObject(backupData, true);
                else Clipboard.Clear();
            }
            catch { }
        }

        private static void SendCtrlKey(ushort vkLetter)
        {
            List<INPUT> rel = new List<INPUT>(6);
            ushort[] mods = new ushort[] { VK_LCONTROL, VK_RCONTROL, VK_LSHIFT, VK_RSHIFT, VK_LMENU, VK_RMENU };
            for (int i = 0; i < mods.Length; i++) if ((GetAsyncKeyState(mods[i]) & 0x8000) != 0) rel.Add(MakeKey(mods[i], true));
            if (rel.Count > 0) { INPUT[] ra = rel.ToArray(); SendInput((uint)ra.Length, ra, Marshal.SizeOf(typeof(INPUT))); Thread.Sleep(25); }
            SendSingleKey(VK_LCONTROL, false); Thread.Sleep(20);
            SendSingleKey(vkLetter, false); Thread.Sleep(20);
            SendSingleKey(vkLetter, true); Thread.Sleep(20);
            SendSingleKey(VK_LCONTROL, true);
        }

        private static void SendSingleKey(ushort vk, bool keyUp)
        {
            INPUT[] arr = new INPUT[] { MakeKey(vk, keyUp) };
            SendInput(1, arr, Marshal.SizeOf(typeof(INPUT)));
        }

        private static INPUT MakeKey(ushort vk, bool keyUp)
        {
            INPUT inp = new INPUT();
            inp.type = INPUT_KEYBOARD;
            inp.U.ki.wVk = vk;
            inp.U.ki.wScan = (ushort)MapVirtualKey(vk, 0);
            inp.U.ki.dwFlags = keyUp ? KEYEVENTF_KEYUP : 0;
            return inp;
        }

        private static void SwitchWindowInputLanguage(IntPtr fgWnd, bool wantArabic)
        {
            try
            {
                IntPtr[] hkls = new IntPtr[32];
                int count = GetKeyboardLayoutList(hkls.Length, hkls);
                IntPtr target = IntPtr.Zero;
                for (int i = 0; i < count; i++)
                {
                    int primary = (int)(hkls[i].ToInt64() & 0xFFFF) & 0x3FF;
                    if (wantArabic && primary == 0x01) { target = hkls[i]; break; }
                    if (!wantArabic && primary == 0x09) { target = hkls[i]; break; }
                }
                if (target != IntPtr.Zero) PostMessage(fgWnd, WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, target);
            }
            catch { }
        }
    }

    internal static class KeyFixProgram
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool silent = false, enableAutostart = false, selfTest = false;
            if (args != null)
            {
                foreach (string a in args)
                {
                    if (string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase)) silent = true;
                    else if (string.Equals(a, "--autostart-on", StringComparison.OrdinalIgnoreCase)) enableAutostart = true;
                    else if (string.Equals(a, "--autostart-off", StringComparison.OrdinalIgnoreCase)) { KeyFixTrayWindow.SetStartupEnabled(false); return 0; }
                    else if (string.Equals(a, "--self-test", StringComparison.OrdinalIgnoreCase)) selfTest = true;
                }
            }
            if (selfTest) return RunSelfTests();

            bool isFirstRun;
            KeyFixSettings.Load(out isFirstRun);
            if (enableAutostart) KeyFixTrayWindow.SetStartupEnabled(true);

            bool createdNew;
            using (Mutex mtx = new Mutex(true, @"Local\iBogyKeyFix_SingleInstance_v41", out createdNew))
            {
                if (!createdNew)
                {
                    if (!silent) KeyFixTrayWindow.BroadcastShowExisting();
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new KeyFixTrayWindow(silent, isFirstRun));
                return 0;
            }
        }

        private static int RunSelfTests()
        {
            string[,] cases = new string[,]
            {
                { "hgsghl ugd;l", "السلام عليكم" },
                { "HGSGHL UGD;L", "السلام عليكم" },
                { "Wfhp hgodv",   "صباح الخير" },
                { "hggi H;fv",    "الله أكبر" },
                { "fsgl hggi",    "بسلم الله" },
                { "gh Ygi Ygh hggi", "لا إله إلا الله" },
                { "هلاخلغ",       "ibogy" },
                { "اثممخ صخقمي",  "hello world" },
                { "لهفاعلا",      "github" }
            };
            int failed = 0;
            for (int i = 0; i < cases.GetLength(0); i++)
            {
                bool toAr;
                string actual = Arabic101Converter.ConvertSmart(cases[i, 0], out toAr);
                if (!string.Equals(actual, cases[i, 1], StringComparison.Ordinal)) { Console.WriteLine("FAIL [" + i + "]"); failed++; }
                else Console.WriteLine("PASS [" + i + "]: '" + cases[i, 0] + "' -> '" + actual + "'");
            }
            string[,] speedCases = new string[,]
            {
                { "0",     "false", "0.00 KB/s" },
                { "6010.88", "false", "5.87 KB/s" },
                { "34611.2", "false", "33.8 KB/s" },
                { "1269760", "false", "1240 KB/s" },
                { "2621440", "true",  "2.50 MB/s" }
            };
            for (int i = 0; i < speedCases.GetLength(0); i++)
            {
                double bps = double.Parse(speedCases[i, 0], CultureInfo.InvariantCulture);
                bool auto = bool.Parse(speedCases[i, 1]);
                string expected = speedCases[i, 2];
                string actual = SpeedFormatter.FormatSpeed(bps, auto);
                if (actual != expected) { Console.WriteLine("FAIL [speed" + i + "]: expected '" + expected + "' got '" + actual + "'"); failed++; }
                else Console.WriteLine("PASS [speed" + i + "]: '" + actual + "'");
            }
            return failed == 0 ? 0 : 1;
        }
    }
}
