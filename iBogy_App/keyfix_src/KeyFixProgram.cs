// iBOGY Smart Keyboard Fixer (iBogyKeyFix.exe) — v4.0.1
// GNU General Public License v3.0 (GPL-3.0)
// Copyright (C) 2026 Mostafa Salem (BOGY)

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("iBOGY KeyFix - Smart Arabic/English Keyboard Text Converter")]
[assembly: AssemblyDescription("Lightweight tray utility to convert mistyped Arabic (101) / English (US) selected text via Ctrl + ~ (Ctrl + ذ) - by BOGY")]
[assembly: AssemblyConfiguration("Release")]
[assembly: AssemblyCompany("Mostafa Salem (BOGY)")]
[assembly: AssemblyProduct("iBOGY KeyFix")]
[assembly: AssemblyCopyright("Copyright (C) 2026 Mostafa Salem (BOGY) - GPL-3.0")]
[assembly: AssemblyTrademark("iBOGY")]
[assembly: ComVisible(false)]
[assembly: AssemblyVersion("4.0.1.0")]
[assembly: AssemblyFileVersion("4.0.1.0")]
[assembly: AssemblyInformationalVersion("4.0.1")]

namespace iBogyKeyFix
{
    public static class Arabic101Converter
    {
        private static readonly Dictionary<char, string> EnToAr = new Dictionary<char, string>();
        private static readonly Dictionary<char, string> EnShiftHamzaToAr = new Dictionary<char, string>();
        private static readonly Dictionary<char, string> EnShiftSymbolToAr = new Dictionary<char, string>();
        private static readonly Dictionary<char, char> ArToEn = new Dictionary<char, char>();

        static Arabic101Converter()
        {
            // Standard unshifted US QWERTY -> Arabic (101)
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

            // Shifted Hamza / Alef ligature keys on Arabic (101) — valid at any position in a word
            EnShiftHamzaToAr['H'] = "أ";
            EnShiftHamzaToAr['Y'] = "إ";
            EnShiftHamzaToAr['N'] = "آ";
            EnShiftHamzaToAr['G'] = "لأ";
            EnShiftHamzaToAr['T'] = "لإ";
            EnShiftHamzaToAr['B'] = "لآ";

            // Shifted punctuation & mid-word diacritics on Arabic (101)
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

            // Reverse single-char Arabic (101) -> US QWERTY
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

            // Shifted Arabic -> US QWERTY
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

            // Also detect pure punctuation mistypes like ";" / "'" / "," / "[" / "]" when no letters exist
            if (arCount == 0 && enCount == 0)
            {
                for (int i = 0; i < input.Length; i++)
                {
                    if (EnToAr.ContainsKey(input[i])) { enCount++; }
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

            // Detect accidental CAPS LOCK (>60% of Latin letters are uppercase when length >= 2 letters)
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
                if (char.IsWhiteSpace(c))
                {
                    sb.Append(c);
                    atWordStart = true;
                    continue;
                }

                if (capsLock && c >= 'A' && c <= 'Z')
                {
                    char low = char.ToLowerInvariant(c);
                    string mapped;
                    if (EnToAr.TryGetValue(low, out mapped))
                    {
                        sb.Append(mapped);
                        atWordStart = false;
                        continue;
                    }
                }

                // Intentional Shift+Hamza keys (أ إ آ لأ لإ لآ) work anywhere in the word
                string hamza;
                if (!capsLock && EnShiftHamzaToAr.TryGetValue(c, out hamza))
                {
                    sb.Append(hamza);
                    atWordStart = false;
                    continue;
                }

                // Habitual capital first letter in sentence (e.g. "Wfhp hgodv" -> "صباح الخير")
                if (!capsLock && atWordStart && c >= 'A' && c <= 'Z')
                {
                    char low = char.ToLowerInvariant(c);
                    string mappedLow;
                    if (EnToAr.TryGetValue(low, out mappedLow))
                    {
                        sb.Append(mappedLow);
                        atWordStart = false;
                        continue;
                    }
                }

                string sym;
                if (!capsLock && EnShiftSymbolToAr.TryGetValue(c, out sym))
                {
                    sb.Append(sym);
                    atWordStart = false;
                    continue;
                }

                string std;
                if (EnToAr.TryGetValue(c, out std))
                {
                    sb.Append(std);
                    atWordStart = false;
                    continue;
                }

                // Fallback for remaining uppercase letters mid-word
                if (c >= 'A' && c <= 'Z')
                {
                    string fb;
                    if (EnToAr.TryGetValue(char.ToLowerInvariant(c), out fb))
                    {
                        sb.Append(fb);
                        atWordStart = false;
                        continue;
                    }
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
                // Check 2-character Arabic (101) single-keystroke digraphs first: لا -> b, لآ -> B, لأ -> G, لإ -> T
                if (c == 'ل' && i + 1 < input.Length)
                {
                    char next = input[i + 1];
                    if (next == 'ا') { sb.Append('b'); i++; continue; }
                    if (next == 'آ') { sb.Append('B'); i++; continue; }
                    if (next == 'أ') { sb.Append('G'); i++; continue; }
                    if (next == 'إ') { sb.Append('T'); i++; continue; }
                }

                char en;
                if (ArToEn.TryGetValue(c, out en))
                {
                    sb.Append(en);
                    continue;
                }

                sb.Append(c);
            }
            return sb.ToString();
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
        private const uint VK_OEM_3 = 0xC0;   // ` / ~ / ذ key
        private const uint VK_PAUSE = 0x13;   // Pause / Break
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

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public INPUTUNION U;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx, dy;
            public uint mouseData, dwFlags, time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const ushort VK_LCONTROL = 0xA2;
        private const ushort VK_RCONTROL = 0xA3;
        private const ushort VK_LSHIFT = 0xA0;
        private const ushort VK_RSHIFT = 0xA1;
        private const ushort VK_LMENU = 0xA4;
        private const ushort VK_RMENU = 0xA5;
        private const ushort VK_C = 0x43;
        private const ushort VK_V = 0x56;

        private readonly NotifyIcon _tray;
        private readonly ToolStripMenuItem _miToggle;
        private readonly ToolStripMenuItem _miAutoLang;
        private readonly ToolStripMenuItem _miStartup;
        private readonly Panel _statusBanner;
        private readonly Label _lblStatus;
        private readonly ComboBox _cmbHotkey;
        private readonly CheckBox _chkEnabled;
        private readonly CheckBox _chkAutoLang;
        private readonly CheckBox _chkStartup;
        private readonly TextBox _txtTest;

        private bool _allowShow;
        private bool _exiting = false;
        private bool _enabled = true;
        private bool _autoSwitchLang = true;
        private bool _busy = false;
        private bool _hotkeyOk = false;
        private bool _syncingUi = false;
        private int _hotkeyIndex = 0;
        private uint _activeVk = VK_OEM_3;
        private string _shortcutLabel = "Ctrl + ذ (~)";
        private readonly bool _arUi;
        private readonly bool _silentStart;

        public KeyFixTrayWindow(bool silentStart)
        {
            _silentStart = silentStart;
            _allowShow = !silentStart;
            _arUi = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ar", StringComparison.OrdinalIgnoreCase);

            Icon appIcon = null;
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            if (appIcon == null) appIcon = SystemIcons.Application;
            Icon = appIcon;

            // --- Sleek Dark-Mode Status & Live Test Window ---
            Text = "iBOGY KeyFix v4.0.1 — Smart Keyboard Fixer";
            ClientSize = new Size(480, 358);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(18, 20, 26);
            ForeColor = Color.FromArgb(240, 242, 247);
            Font = new Font("Segoe UI", 9.2f);
            ShowInTaskbar = !silentStart;

            Panel topAccent = new Panel { Location = new Point(0, 0), Size = new Size(480, 4), BackColor = Color.FromArgb(255, 102, 0) };
            Controls.Add(topAccent);

            _statusBanner = new Panel { Location = new Point(16, 16), Size = new Size(448, 46), BackColor = Color.FromArgb(24, 92, 54) };
            _lblStatus = new Label
            {
                Location = new Point(10, 0),
                Size = new Size(428, 46),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI Semibold", 10.2f, FontStyle.Bold),
                ForeColor = Color.White,
                Text = "Initializing hotkey..."
            };
            _statusBanner.Controls.Add(_lblStatus);
            Controls.Add(_statusBanner);

            Label lblShortcut = new Label
            {
                Location = new Point(16, 74),
                Size = new Size(210, 26),
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(190, 196, 210),
                Text = "الاختصار / Hotkey:"
            };
            Controls.Add(lblShortcut);

            _cmbHotkey = new ComboBox
            {
                Location = new Point(226, 73),
                Size = new Size(238, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(30, 34, 44),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9.5f)
            };
            _cmbHotkey.Items.AddRange(new object[]
            {
                "Ctrl + ذ (~)",
                "Ctrl + Shift + ذ (~)",
                "Alt + ذ (~)",
                "Pause / Break"
            });
            _cmbHotkey.SelectedIndex = 0;
            _cmbHotkey.SelectedIndexChanged += (s, e) =>
            {
                if (_syncingUi) return;
                _hotkeyIndex = _cmbHotkey.SelectedIndex;
                if (_enabled && IsHandleCreated)
                    RegisterGlobalShortcut(true, false);
            };
            Controls.Add(_cmbHotkey);

            Label lblTestTitle = new Label
            {
                Location = new Point(16, 112),
                Size = new Size(448, 22),
                ForeColor = Color.FromArgb(255, 136, 51),
                Font = new Font("Segoe UI Semibold", 9.2f, FontStyle.Bold),
                Text = "جرّب هنا فوراً / Live Test Here (Select & press hotkey):"
            };
            Controls.Add(lblTestTitle);

            _txtTest = new TextBox
            {
                Location = new Point(16, 136),
                Size = new Size(448, 34),
                Font = new Font("Segoe UI", 12.0f, FontStyle.Bold),
                BackColor = Color.FromArgb(28, 32, 42),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Text = "hgsghl ugd;l"
            };
            Controls.Add(_txtTest);

            Label lblHint = new Label
            {
                Location = new Point(16, 174),
                Size = new Size(448, 34),
                RightToLeft = RightToLeft.Yes,
                TextAlign = ContentAlignment.TopLeft,
                ForeColor = Color.FromArgb(160, 168, 184),
                Font = new Font("Segoe UI", 8.6f),
                Text = "ظلّل النص فوق واضغط Ctrl + ذ لتحويله فوراً — يشتغل في أي برنامج (واتساب، متصفح، وورد، نوت باد، إلخ)."
            };
            Controls.Add(lblHint);

            _chkEnabled = new CheckBox
            {
                Location = new Point(18, 214),
                Size = new Size(444, 24),
                Checked = true,
                ForeColor = Color.FromArgb(230, 234, 242),
                Text = "مفعّل الآن  |  Enabled"
            };
            _chkEnabled.CheckedChanged += (s, e) =>
            {
                if (_syncingUi) return;
                SetEnabledState(_chkEnabled.Checked);
            };
            Controls.Add(_chkEnabled);

            _chkAutoLang = new CheckBox
            {
                Location = new Point(18, 240),
                Size = new Size(444, 24),
                Checked = true,
                ForeColor = Color.FromArgb(230, 234, 242),
                Text = "تبديل لغة الكيبورد تلقائياً  |  Auto-switch keyboard language"
            };
            _chkAutoLang.CheckedChanged += (s, e) =>
            {
                if (_syncingUi) return;
                _autoSwitchLang = _chkAutoLang.Checked;
                _miAutoLang.Checked = _autoSwitchLang;
            };
            Controls.Add(_chkAutoLang);

            _chkStartup = new CheckBox
            {
                Location = new Point(18, 266),
                Size = new Size(444, 24),
                Checked = IsStartupEnabled(),
                ForeColor = Color.FromArgb(230, 234, 242),
                Text = "التشغيل تلقائياً مع الويندوز  |  Start with Windows"
            };
            _chkStartup.CheckedChanged += (s, e) =>
            {
                if (_syncingUi) return;
                SetStartupEnabled(_chkStartup.Checked);
                SyncCheckStates();
            };
            Controls.Add(_chkStartup);

            Button btnHide = new Button
            {
                Location = new Point(16, 304),
                Size = new Size(276, 38),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(255, 102, 0),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9.4f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Text = "تصغير جنب الساعة  |  Hide to Tray"
            };
            btnHide.FlatAppearance.BorderSize = 0;
            btnHide.Click += (s, e) => HideToTray(true);
            Controls.Add(btnHide);

            Button btnExit = new Button
            {
                Location = new Point(304, 304),
                Size = new Size(160, 38),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(62, 68, 82),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9.2f),
                Cursor = Cursors.Hand,
                Text = "إغلاق نهائي  |  Exit"
            };
            btnExit.FlatAppearance.BorderSize = 0;
            btnExit.Click += (s, e) => ExitCleanly();
            Controls.Add(btnExit);

            // --- System Tray Menu ---
            ContextMenuStrip menu = new ContextMenuStrip();
            if (_arUi) menu.RightToLeft = RightToLeft.Yes;

            ToolStripMenuItem header = new ToolStripMenuItem(_arUi
                ? "iBOGY KeyFix v4.0.1 — مصحح الكيبورد الذكي"
                : "iBOGY KeyFix v4.0.1 — Smart Keyboard Fixer")
            {
                Enabled = false,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };
            menu.Items.Add(header);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miOpen = new ToolStripMenuItem(
                _arUi ? "فتح نافذة الحالة والتجربة..." : "Open Status & Test Window...",
                null,
                (s, e) => ShowStatusWindow());

            _miToggle = new ToolStripMenuItem("", null, (s, e) => SetEnabledState(!_enabled)) { Checked = true };
            _miAutoLang = new ToolStripMenuItem(
                _arUi ? "تبديل لغة الكيبورد تلقائياً بعد التصحيح" : "Auto-switch keyboard language after fix",
                null,
                (s, e) =>
                {
                    _autoSwitchLang = !_autoSwitchLang;
                    SyncCheckStates();
                })
            { Checked = true };

            _miStartup = new ToolStripMenuItem(
                _arUi ? "التشغيل تلقائياً مع بداية الويندوز" : "Start automatically with Windows",
                null,
                (s, e) =>
                {
                    SetStartupEnabled(!IsStartupEnabled());
                    SyncCheckStates();
                })
            { Checked = IsStartupEnabled() };

            ToolStripMenuItem miExit = new ToolStripMenuItem(
                _arUi ? "إغلاق الأداة (Exit)" : "Exit iBOGY KeyFix",
                null,
                (s, e) => ExitCleanly());

            menu.Items.Add(miOpen);
            menu.Items.Add(_miToggle);
            menu.Items.Add(_miAutoLang);
            menu.Items.Add(_miStartup);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miExit);

            _tray = new NotifyIcon
            {
                Icon = appIcon,
                ContextMenuStrip = menu,
                Visible = true
            };
            _tray.DoubleClick += (s, e) => ShowStatusWindow();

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
                _tray.Visible = false;
                _tray.Dispose();
            };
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
            // CRITICAL FIX: Register hotkey directly in OnHandleCreated so it ALWAYS works even in --silent tray mode!
            RegisterGlobalShortcut(_silentStart, true);
        }

        public static void BroadcastShowExisting()
        {
            try
            {
                if (WM_SHOW_KEYFIX != 0)
                    PostMessage(HWND_BROADCAST, WM_SHOW_KEYFIX, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }

        private void ShowStatusWindow()
        {
            _allowShow = true;
            ShowInTaskbar = true;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
            TopMost = true;
            TopMost = false;
        }

        private void HideToTray(bool showBalloon)
        {
            _allowShow = false;
            ShowInTaskbar = false;
            Hide();
            if (showBalloon)
            {
                _tray.ShowBalloonTip(
                    2500,
                    "iBOGY KeyFix v4.0.1",
                    _arUi
                        ? ("شغّال في الخلفية جنب الساعة — الاختصار: " + _shortcutLabel)
                        : ("Running in System Tray — Hotkey: " + _shortcutLabel),
                    ToolTipIcon.Info);
            }
        }

        private void ExitCleanly()
        {
            _exiting = true;
            try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { }
            _tray.Visible = false;
            Application.Exit();
        }

        private void SyncCheckStates()
        {
            _syncingUi = true;
            try
            {
                bool st = IsStartupEnabled();
                _chkEnabled.Checked = _enabled;
                _miToggle.Checked = _enabled;
                _chkAutoLang.Checked = _autoSwitchLang;
                _miAutoLang.Checked = _autoSwitchLang;
                _chkStartup.Checked = st;
                _miStartup.Checked = st;
            }
            finally { _syncingUi = false; }
        }

        private void SetEnabledState(bool enable)
        {
            _enabled = enable;
            if (_enabled)
            {
                RegisterGlobalShortcut(true, false);
            }
            else
            {
                try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { }
                _hotkeyOk = false;
                UpdateStatusUi();
            }
            SyncCheckStates();
        }

        private void RegisterGlobalShortcut(bool silent, bool allowFallback)
        {
            try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { }

            uint[] mods = new uint[] { MOD_CONTROL, MOD_CONTROL | MOD_SHIFT, MOD_ALT, 0 };
            uint[] vks = new uint[] { VK_OEM_3, VK_OEM_3, VK_OEM_3, VK_PAUSE };
            string[] names = new string[] { "Ctrl + ذ (~)", "Ctrl + Shift + ذ (~)", "Alt + ذ (~)", "Pause / Break" };

            int startIdx = (_hotkeyIndex >= 0 && _hotkeyIndex < mods.Length) ? _hotkeyIndex : 0;
            bool ok = RegisterHotKey(Handle, HOTKEY_ID, mods[startIdx] | MOD_NOREPEAT, vks[startIdx]);
            int chosen = startIdx;

            if (!ok && allowFallback)
            {
                for (int i = 0; i < mods.Length; i++)
                {
                    if (i == startIdx) continue;
                    if (RegisterHotKey(Handle, HOTKEY_ID, mods[i] | MOD_NOREPEAT, vks[i]))
                    {
                        ok = true;
                        chosen = i;
                        break;
                    }
                }
            }

            _hotkeyOk = ok;
            if (ok)
            {
                _hotkeyIndex = chosen;
                _activeVk = vks[chosen];
                _shortcutLabel = names[chosen];
                _syncingUi = true;
                try { if (_cmbHotkey.SelectedIndex != chosen) _cmbHotkey.SelectedIndex = chosen; } finally { _syncingUi = false; }
            }
            else
            {
                _shortcutLabel = names[startIdx] + " (In Use!)";
            }

            UpdateStatusUi();

            if (!silent && ok)
            {
                _tray.ShowBalloonTip(
                    3500,
                    _arUi ? "مصحح الكيبورد iBOGY KeyFix جاهز!" : "iBOGY KeyFix is Active!",
                    _arUi
                        ? ("ظلّل أي كلام كتبته بلغتين معكوسين واضغط " + _shortcutLabel + " لتحويله فوراً.")
                        : ("Select any mistyped Arabic/English text and press " + _shortcutLabel + " to convert it instantly."),
                    ToolTipIcon.Info);
            }
        }

        private void UpdateStatusUi()
        {
            if (!_enabled)
            {
                _statusBanner.BackColor = Color.FromArgb(90, 94, 106);
                _lblStatus.Text = "متوقف مؤقتاً  |  PAUSED";
            }
            else if (_hotkeyOk)
            {
                _statusBanner.BackColor = Color.FromArgb(24, 118, 68);
                _lblStatus.Text = "شغّال الآن  |  ACTIVE — " + _shortcutLabel;
            }
            else
            {
                _statusBanner.BackColor = Color.FromArgb(172, 46, 46);
                _lblStatus.Text = "الاختصار مشغول — اختر غيره بالأسفل  |  Hotkey Busy";
            }

            _miToggle.Checked = _enabled;
            _miToggle.Text = _arUi
                ? (_enabled ? ("مفعّل الآن (" + _shortcutLabel + ")") : "متوقف مؤقتاً (اضغط للتفعيل)")
                : (_enabled ? ("Enabled (" + _shortcutLabel + ")") : "Paused (Click to Enable)");

            string tip = _arUi
                ? ("iBOGY KeyFix — " + (_enabled && _hotkeyOk ? ("شغّال: " + _shortcutLabel) : "متوقف"))
                : ("iBOGY KeyFix — " + (_enabled && _hotkeyOk ? ("Active: " + _shortcutLabel) : "Paused"));
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            _tray.Text = tip;
        }

        public static bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunRegKey, false))
                {
                    if (k == null) return false;
                    string v = Convert.ToString(k.GetValue(RunValueName, "") ?? "");
                    return !string.IsNullOrWhiteSpace(v);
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
                    if (enable)
                    {
                        string exe = Application.ExecutablePath;
                        k.SetValue(RunValueName, "\"" + exe + "\" --silent", RegistryValueKind.String);
                    }
                    else
                    {
                        k.DeleteValue(RunValueName, false);
                    }
                }
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (WM_SHOW_KEYFIX != 0 && (uint)m.Msg == WM_SHOW_KEYFIX)
            {
                ShowStatusWindow();
                return;
            }
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
            {
                if (_enabled && !_busy)
                {
                    BeginInvoke(new Action(ProcessSelectedTextSwap));
                }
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

                // Wait up to 450ms for physical trigger + modifier keys to be released
                int[] watchKeys = new int[] { (int)_activeVk, VK_LCONTROL, VK_RCONTROL, VK_LSHIFT, VK_RSHIFT, VK_LMENU, VK_RMENU };
                for (int w = 0; w < 30; w++)
                {
                    bool anyDown = false;
                    for (int k = 0; k < watchKeys.Length; k++)
                    {
                        if ((GetAsyncKeyState(watchKeys[k]) & 0x8000) != 0) { anyDown = true; break; }
                    }
                    if (!anyDown) break;
                    Thread.Sleep(15);
                }

                IDataObject backupData = null;
                string backupText = null;
                bool hadText = false;
                try
                {
                    if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                    {
                        hadText = true;
                        backupText = Clipboard.GetText(TextDataFormat.UnicodeText);
                    }
                    else
                    {
                        backupData = Clipboard.GetDataObject();
                    }
                }
                catch { }

                uint seqBefore = GetClipboardSequenceNumber();
                SendCtrlKey(VK_C);

                bool copied = false;
                for (int i = 0; i < 30; i++)
                {
                    Thread.Sleep(15);
                    if (GetClipboardSequenceNumber() != seqBefore)
                    {
                        copied = true;
                        break;
                    }
                }

                if (!copied)
                {
                    return;
                }

                string selected = null;
                try
                {
                    if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                        selected = Clipboard.GetText(TextDataFormat.UnicodeText);
                }
                catch { }

                if (string.IsNullOrEmpty(selected))
                {
                    RestoreClipboard(hadText, backupText, backupData);
                    return;
                }

                bool toArabic;
                string converted = Arabic101Converter.ConvertSmart(selected, out toArabic);
                if (string.Equals(converted, selected, StringComparison.Ordinal))
                {
                    RestoreClipboard(hadText, backupText, backupData);
                    return;
                }

                bool setOk = false;
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    try
                    {
                        Clipboard.SetText(converted, TextDataFormat.UnicodeText);
                        setOk = true;
                        break;
                    }
                    catch { Thread.Sleep(25); }
                }

                if (setOk)
                {
                    Thread.Sleep(20);
                    SendCtrlKey(VK_V);
                    Thread.Sleep(220);
                }

                RestoreClipboard(hadText, backupText, backupData);

                if (_autoSwitchLang && fgWnd != IntPtr.Zero)
                {
                    SwitchWindowInputLanguage(fgWnd, toArabic);
                }
            }
            catch { }
            finally
            {
                _busy = false;
            }
        }

        private static void RestoreClipboard(bool hadText, string backupText, IDataObject backupData)
        {
            try
            {
                if (hadText && backupText != null)
                {
                    Clipboard.SetText(backupText, TextDataFormat.UnicodeText);
                }
                else if (backupData != null)
                {
                    Clipboard.SetDataObject(backupData, true);
                }
                else
                {
                    Clipboard.Clear();
                }
            }
            catch { }
        }

        private static void SendCtrlKey(ushort vkLetter)
        {
            // First release any lingering modifier keys cleanly so apps never see Ctrl+Shift+C / Ctrl+Alt+V
            List<INPUT> rel = new List<INPUT>(6);
            ushort[] mods = new ushort[] { VK_LCONTROL, VK_RCONTROL, VK_LSHIFT, VK_RSHIFT, VK_LMENU, VK_RMENU };
            for (int i = 0; i < mods.Length; i++)
            {
                if ((GetAsyncKeyState(mods[i]) & 0x8000) != 0)
                    rel.Add(MakeKey(mods[i], true));
            }
            if (rel.Count > 0)
            {
                INPUT[] relArr = rel.ToArray();
                SendInput((uint)relArr.Length, relArr, Marshal.SizeOf(typeof(INPUT)));
                Thread.Sleep(25);
            }

            // Staged timing for universal compatibility (Chrome, Edge, WhatsApp, Telegram, Word, Notepad, VS Code)
            SendSingleKey(VK_LCONTROL, false);
            Thread.Sleep(20);
            SendSingleKey(vkLetter, false);
            Thread.Sleep(20);
            SendSingleKey(vkLetter, true);
            Thread.Sleep(20);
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
            inp.U.ki.time = 0;
            inp.U.ki.dwExtraInfo = IntPtr.Zero;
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
                    int langId = (int)(hkls[i].ToInt64() & 0xFFFF);
                    int primaryLang = langId & 0x3FF; // 0x01 = Arabic, 0x09 = English
                    if (wantArabic && primaryLang == 0x01) { target = hkls[i]; break; }
                    if (!wantArabic && primaryLang == 0x09) { target = hkls[i]; break; }
                }
                if (target != IntPtr.Zero)
                {
                    PostMessage(fgWnd, WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, target);
                }
            }
            catch { }
        }
    }

    internal static class KeyFixProgram
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool silent = false;
            bool enableAutostart = false;
            bool selfTest = false;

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

            if (selfTest)
            {
                return RunSelfTests();
            }

            if (enableAutostart)
            {
                KeyFixTrayWindow.SetStartupEnabled(true);
            }

            bool createdNew;
            using (Mutex mtx = new Mutex(true, @"Local\iBogyKeyFix_SingleInstance_v41", out createdNew))
            {
                if (!createdNew)
                {
                    if (!silent)
                    {
                        KeyFixTrayWindow.BroadcastShowExisting();
                    }
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new KeyFixTrayWindow(silent));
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
                string expected = cases[i, 1];
                if (!string.Equals(actual, expected, StringComparison.Ordinal))
                {
                    Console.WriteLine("FAIL [" + i + "]: '" + cases[i, 0] + "' -> got '" + actual + "', expected '" + expected + "'");
                    failed++;
                }
                else
                {
                    Console.WriteLine("PASS [" + i + "]: '" + cases[i, 0] + "' -> '" + actual + "'");
                }
            }
            return failed == 0 ? 0 : 1;
        }
    }
}
