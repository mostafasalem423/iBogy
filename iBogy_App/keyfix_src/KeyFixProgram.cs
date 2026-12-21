// iBOGY Smart Keyboard Fixer (iBogyKeyFix.exe) — v4.0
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
[assembly: AssemblyVersion("4.0.0.0")]
[assembly: AssemblyFileVersion("4.0.0.0")]
[assembly: AssemblyInformationalVersion("4.0")]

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
        private const uint VK_OEM_3 = 0xC0; // ` / ~ / ذ key
        private const int HOTKEY_ID = 0x4247;
        private const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "iBogyKeyFix";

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
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern int GetKeyboardLayoutList(int nBuff, [Out] IntPtr[] lpList);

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
        private const ushort VK_CONTROL = 0x11;
        private const ushort VK_SHIFT = 0x10;
        private const ushort VK_MENU = 0x12;
        private const ushort VK_C = 0x43;
        private const ushort VK_V = 0x56;

        private readonly NotifyIcon _tray;
        private readonly ToolStripMenuItem _miToggle;
        private readonly ToolStripMenuItem _miAutoLang;
        private readonly ToolStripMenuItem _miStartup;
        private bool _enabled = true;
        private bool _autoSwitchLang = true;
        private bool _busy = false;
        private string _shortcutLabel = "Ctrl + ذ (~)";
        private readonly bool _arUi;

        public KeyFixTrayWindow(bool silentStart)
        {
            _arUi = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ar", StringComparison.OrdinalIgnoreCase);

            ShowInTaskbar = false;
            WindowState = FormWindowState.Minimized;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            Opacity = 0;
            Size = new Size(1, 1);

            Icon appIcon = null;
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            if (appIcon == null) appIcon = SystemIcons.Application;

            ContextMenuStrip menu = new ContextMenuStrip();
            if (_arUi) menu.RightToLeft = RightToLeft.Yes;

            ToolStripMenuItem header = new ToolStripMenuItem(_arUi
                ? "iBOGY KeyFix v4.0 — مصحح الكيبورد الذكي"
                : "iBOGY KeyFix v4.0 — Smart Keyboard Fixer")
            {
                Enabled = false,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };
            menu.Items.Add(header);
            menu.Items.Add(new ToolStripSeparator());

            _miToggle = new ToolStripMenuItem("", null, (s, e) => ToggleEnabled()) { Checked = true };
            _miAutoLang = new ToolStripMenuItem(
                _arUi ? "تبديل لغة الكيبورد تلقائياً بعد التصحيح" : "Auto-switch keyboard language after fix",
                null,
                (s, e) => { _autoSwitchLang = !_autoSwitchLang; _miAutoLang.Checked = _autoSwitchLang; })
            { Checked = true };

            _miStartup = new ToolStripMenuItem(
                _arUi ? "التشغيل تلقائياً مع بداية الويندوز" : "Start automatically with Windows",
                null,
                (s, e) => ToggleStartup())
            { Checked = IsStartupEnabled() };

            ToolStripMenuItem miHow = new ToolStripMenuItem(
                _arUi ? "طريقة الاستخدام..." : "How to use...",
                null,
                (s, e) => ShowUsageHelp());

            ToolStripMenuItem miExit = new ToolStripMenuItem(
                _arUi ? "إغلاق الأداة (Exit)" : "Exit iBOGY KeyFix",
                null,
                (s, e) => { _tray.Visible = false; Application.Exit(); });

            menu.Items.Add(_miToggle);
            menu.Items.Add(_miAutoLang);
            menu.Items.Add(_miStartup);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miHow);
            menu.Items.Add(miExit);

            _tray = new NotifyIcon
            {
                Icon = appIcon,
                ContextMenuStrip = menu,
                Visible = true
            };
            _tray.DoubleClick += (s, e) => ShowUsageHelp();

            Load += (s, e) =>
            {
                Hide();
                RegisterGlobalShortcut(silentStart);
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
            base.SetVisibleCore(false);
            if (!IsHandleCreated) CreateHandle();
        }

        private void RegisterGlobalShortcut(bool silentStart)
        {
            bool ok = RegisterHotKey(Handle, HOTKEY_ID, MOD_CONTROL | MOD_NOREPEAT, VK_OEM_3);
            if (ok)
            {
                _shortcutLabel = "Ctrl + ذ (~)";
            }
            else
            {
                ok = RegisterHotKey(Handle, HOTKEY_ID, MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT, VK_OEM_3);
                _shortcutLabel = ok ? "Ctrl + Shift + ذ (~)" : "Unavailable";
            }

            UpdateMenuLabels();

            if (!silentStart && ok)
            {
                _tray.ShowBalloonTip(
                    3500,
                    _arUi ? "مصحح الكيبورد iBOGY KeyFix جاهز!" : "iBOGY KeyFix is Active!",
                    _arUi
                        ? ("حدد أي كلام كتبته بلغتين معكوسين واضغط " + _shortcutLabel + " لتحويله فوراً.")
                        : ("Select any mistyped Arabic/English text and press " + _shortcutLabel + " to convert it instantly."),
                    ToolTipIcon.Info);
            }
        }

        private void UpdateMenuLabels()
        {
            _miToggle.Checked = _enabled;
            _miToggle.Text = _arUi
                ? (_enabled ? ("مفعّل الآن (" + _shortcutLabel + ")") : "متوقف مؤقتاً (اضغط للتفعيل)")
                : (_enabled ? ("Enabled (" + _shortcutLabel + ")") : "Paused (Click to Enable)");

            string tip = _arUi
                ? ("iBOGY KeyFix v4.0 — " + (_enabled ? ("شغّال: " + _shortcutLabel) : "متوقف مؤقتاً"))
                : ("iBOGY KeyFix v4.0 — " + (_enabled ? ("Active: " + _shortcutLabel) : "Paused"));
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            _tray.Text = tip;
        }

        private void ToggleEnabled()
        {
            _enabled = !_enabled;
            if (_enabled)
            {
                RegisterGlobalShortcut(true);
            }
            else
            {
                try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { }
                UpdateMenuLabels();
            }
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

        private void ToggleStartup()
        {
            bool next = !IsStartupEnabled();
            SetStartupEnabled(next);
            _miStartup.Checked = IsStartupEnabled();
        }

        private void ShowUsageHelp()
        {
            string msg = _arUi
                ? ("مصحح الكيبورد الذكي — iBOGY KeyFix v4.0\r\n\r\n" +
                   "١) لو كتبت كلام وإنت ناسي الكيبورد عربي أو إنجليزي، ظلل (حدّد) النص.\r\n" +
                   "٢) اضغط على زرار (" + _shortcutLabel + ") اللي جنب رقم 1.\r\n" +
                   "٣) هيتحول النص فوراً بين العربي (101) والإنجليزي، وهتتبدل لغة الكتابة تلقائياً!\r\n\r\n" +
                   "• مجاني ومفتوح المصدر (GPL-3.0) — تطوير مصطفى سالم (BOGY).")
                : ("iBOGY KeyFix v4.0 — Smart Keyboard Fixer\r\n\r\n" +
                   "1) Select any text you accidentally typed in the wrong keyboard language.\r\n" +
                   "2) Press (" + _shortcutLabel + ") right next to the 1 key.\r\n" +
                   "3) Selected text converts instantly between Arabic (101) and US English, and switches your active typing language!\r\n\r\n" +
                   "• Free & Open Source (GPL-3.0) — by Mostafa Salem (BOGY).");
            MessageBox.Show(msg, "iBOGY KeyFix v4.0", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        protected override void WndProc(ref Message m)
        {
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

                // Wait briefly for ` / ~ key release so target app sees clean Ctrl+C
                for (int w = 0; w < 12; w++)
                {
                    if ((GetAsyncKeyState((int)VK_OEM_3) & 0x8000) == 0) break;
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
                for (int i = 0; i < 22; i++)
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
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    try
                    {
                        Clipboard.SetText(converted, TextDataFormat.UnicodeText);
                        setOk = true;
                        break;
                    }
                    catch { Thread.Sleep(20); }
                }

                if (setOk)
                {
                    Thread.Sleep(15);
                    SendCtrlKey(VK_V);
                    Thread.Sleep(120);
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
            List<INPUT> inputs = new List<INPUT>(6);

            // Release Shift / Alt if held so Ctrl+C / Ctrl+V is never interpreted as Ctrl+Shift+C
            if ((GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0)
                inputs.Add(MakeKey(VK_SHIFT, true));
            if ((GetAsyncKeyState(VK_MENU) & 0x8000) != 0)
                inputs.Add(MakeKey(VK_MENU, true));

            inputs.Add(MakeKey(VK_CONTROL, false));
            inputs.Add(MakeKey(vkLetter, false));
            inputs.Add(MakeKey(vkLetter, true));
            inputs.Add(MakeKey(VK_CONTROL, true));

            INPUT[] arr = inputs.ToArray();
            SendInput((uint)arr.Length, arr, Marshal.SizeOf(typeof(INPUT)));
        }

        private static INPUT MakeKey(ushort vk, bool keyUp)
        {
            INPUT inp = new INPUT();
            inp.type = INPUT_KEYBOARD;
            inp.U.ki.wVk = vk;
            inp.U.ki.wScan = 0;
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
            using (Mutex mtx = new Mutex(true, @"Local\iBogyKeyFix_SingleInstance_v4", out createdNew))
            {
                if (!createdNew)
                {
                    if (!silent)
                    {
                        bool ar = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ar", StringComparison.OrdinalIgnoreCase);
                        MessageBox.Show(
                            ar ? "أداة مصحح الكيبورد (iBOGY KeyFix) شغّالة بالفعل جنب الساعة!\r\nحدد أي نص واضغط Ctrl + ذ (~) لتحويله فوراً."
                               : "iBOGY KeyFix is already running in the System Tray!\r\nSelect any text and press Ctrl + ~ to convert it instantly.",
                            "iBOGY KeyFix v4.0",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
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
