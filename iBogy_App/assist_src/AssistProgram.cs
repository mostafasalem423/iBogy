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
    internal sealed class AssistTrayWindow : Form
    {
        private const int WM_HOTKEY = 0x0312;
        private const int WM_DPICHANGED = 0x02E0;
        private const uint WM_INPUTLANGCHANGEREQUEST = 0x0050;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint MOD_NOREPEAT = 0x4000;
        private const uint VK_OEM_3 = 0xC0;
        private const uint VK_PAUSE = 0x13;
        private const int HOTKEY_ID = 0x4247;
        private const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "iBogyAssist";
        private const string LegacyRunValueName = "iBogyKeyFix";
        private static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);
        internal static readonly uint WM_SHOW_ASSIST = RegisterWindowMessage("iBogyAssist_ShowWindow_v41");
        internal static readonly uint WM_TASKBARCREATED = RegisterWindowMessage("TaskbarCreated");

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        internal static extern uint RegisterWindowMessage(string lpString);
        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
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
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct GUITHREADINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hwndActive;
            public IntPtr hwndFocus;
            public IntPtr hwndCapture;
            public IntPtr hwndMenuOwner;
            public IntPtr hwndMoveSize;
            public IntPtr hwndCaret;
            public RECT rcCaret;
        }
        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll")]
        internal static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern int GetKeyboardLayoutList(int nBuff, [Out] IntPtr[] lpList);
        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, uint msg, uint action, IntPtr changeFilterStruct);

        [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public INPUTUNION U; }
        [StructLayout(LayoutKind.Explicit)] private struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const ushort VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3, VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LMENU = 0xA4, VK_RMENU = 0xA5, VK_C = 0x43, VK_V = 0x56;

        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _miHeader, _miOpen, _miToggle, _miAutoLang, _miStartup, _miNetMon, _miHwMon, _miHwItemsMenu, _miHwAuto, _miHwCustom, _miHwCpuPct, _miHwCpuTmp, _miHwMemPct, _miHwMemGb, _miHwDiskPct, _miHwGpuPct, _miHwGpuTmp, _miNetLeft, _miThemeMenu, _miColorMenu, _miTaskMgr, _miUpdate, _miReport, _miLang, _miExit;
        private readonly ToolStripMenuItem[] _miThemes;
        private readonly ToolStripMenuItem[] _miColors;
        private readonly Panel _topAccent, _statusPill, _cardKb, _cardNet, _pnlHwItems, _cardSup, _pnlColorSwatch;
        private readonly Label _lblBrand, _lblStatus, _lblCardKbTitle, _lblHotkey, _lblTestHint, _lblCardNetTitle, _lblTheme, _lblUnit, _lblColor, _lblFontSize, _lblCardSupTitle, _lblIdleNote;
        private readonly Button _btnUpdate, _btnLang, _btnTry, _btnReport, _btnHide, _btnExit;
        private readonly ComboBox _cmbHotkey, _cmbHwMode, _cmbTheme, _cmbUnit, _cmbColor, _cmbFontSize;
        private readonly CheckBox _chkEnabled, _chkAutoLang, _chkStartup, _chkNetMon, _chkHwMon, _chkHwCpuPct, _chkHwCpuTmp, _chkHwMemPct, _chkHwMemGb, _chkHwDiskPct, _chkHwGpuPct, _chkHwGpuTmp, _chkNetLeft;
        private readonly TextBox _txtTest;
        private TaskbarNetSpeedForm _netForm;
        private readonly System.Windows.Forms.Timer _netWatchdogTimer;

        private double _scale = 1.0;
        private bool _allowShow, _exiting = false, _enabled = true, _busy = false, _hotkeyOk = false, _syncingUi = false, _checkingUpdate = false;
        private uint _activeVk = VK_OEM_3;
        private string _shortcutLabel = "Ctrl + ~ (ذ)";
        private string _notifiedUpdateKey = "";
        private AssistDiagnostics.AssistUpdateInfo _pendingUpdate = null;
        private readonly System.Windows.Forms.Timer _updateStartupTimer;
        private readonly System.Windows.Forms.Timer _updatePeriodicTimer;
        private readonly bool _silentStart;

        private int S(int v) { return DpiHelper.Scale(v, _scale); }
        private float Fp(float pt) { return DpiHelper.FontPt(pt); }

        private void ApplyScaledBounds()
        {
            const int baseW = 520;
            const int baseH = 736;
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            if (IsHandleCreated) wa = Screen.FromHandle(Handle).WorkingArea;

            int wantW = S(baseW);
            int wantH = S(baseH);
            if (wantH > wa.Height - S(54))
            {
                AutoScroll = true;
                AutoScrollMinSize = new Size(wantW, wantH);
                ClientSize = new Size(wantW + SystemInformation.VerticalScrollBarWidth + S(4), Math.Max(S(360), wa.Height - S(54)));
            }
            else
            {
                AutoScroll = false;
                AutoScrollMinSize = Size.Empty;
                ClientSize = new Size(wantW, wantH);
            }

            _topAccent.SetBounds(0, 0, Math.Max(wantW, ClientSize.Width), S(4));
            _lblBrand.SetBounds(S(20), S(14), S(180), S(26));
            _statusPill.SetBounds(S(20), S(42), S(282), S(24));
            _lblStatus.SetBounds(S(8), 0, S(266), S(24));
            _btnUpdate.SetBounds(S(320), S(20), S(84), S(34));
            _btnLang.SetBounds(S(412), S(20), S(88), S(34));

            _cardKb.SetBounds(S(20), S(78), S(480), S(166));
            _lblCardKbTitle.SetBounds(S(16), S(12), S(448), S(22));
            _lblHotkey.SetBounds(S(16), S(40), S(176), S(26));
            _cmbHotkey.SetBounds(S(200), S(39), S(264), S(26));
            _txtTest.SetBounds(S(16), S(74), S(370), S(30));
            _btnTry.SetBounds(S(394), S(73), S(70), S(30));
            _lblTestHint.SetBounds(S(16), S(108), S(448), S(18));
            _chkEnabled.SetBounds(S(16), S(130), S(218), S(24));
            _chkAutoLang.SetBounds(S(240), S(130), S(224), S(24));

            _cardNet.SetBounds(S(20), S(256), S(480), S(308));
            _lblCardNetTitle.SetBounds(S(16), S(12), S(448), S(22));
            _chkNetMon.SetBounds(S(16), S(38), S(448), S(24));
            _chkHwMon.SetBounds(S(16), S(65), S(268), S(24));
            _cmbHwMode.SetBounds(S(292), S(64), S(172), S(26));
            _pnlHwItems.SetBounds(S(16), S(96), S(448), S(64));
            _chkHwCpuPct.SetBounds(S(10), S(6), S(104), S(24));
            _chkHwCpuTmp.SetBounds(S(118), S(6), S(106), S(24));
            _chkHwMemPct.SetBounds(S(228), S(6), S(106), S(24));
            _chkHwMemGb.SetBounds(S(338), S(6), S(102), S(24));
            _chkHwDiskPct.SetBounds(S(10), S(34), S(104), S(24));
            _chkHwGpuPct.SetBounds(S(118), S(34), S(106), S(24));
            _chkHwGpuTmp.SetBounds(S(228), S(34), S(106), S(24));
            _chkNetLeft.SetBounds(S(16), S(168), S(448), S(24));
            _lblTheme.SetBounds(S(16), S(198), S(176), S(24));
            _cmbTheme.SetBounds(S(200), S(196), S(264), S(26));
            _lblUnit.SetBounds(S(16), S(232), S(176), S(24));
            _cmbUnit.SetBounds(S(200), S(230), S(264), S(26));
            _lblColor.SetBounds(S(16), S(266), S(74), S(24));
            _cmbColor.SetBounds(S(92), S(264), S(184), S(26));
            _pnlColorSwatch.SetBounds(S(282), S(265), S(24), S(24));
            _lblFontSize.SetBounds(S(314), S(266), S(76), S(24));
            _cmbFontSize.SetBounds(S(394), S(264), S(70), S(26));

            _cardSup.SetBounds(S(20), S(576), S(480), S(90));
            _lblCardSupTitle.SetBounds(S(16), S(8), S(448), S(20));
            if (AssistSettings.ArabicUi)
            {
                _btnReport.SetBounds(S(16), S(36), S(134), S(34));
                _chkStartup.SetBounds(S(158), S(34), S(306), S(24));
                _lblIdleNote.SetBounds(S(158), S(60), S(306), S(18));
            }
            else
            {
                _chkStartup.SetBounds(S(16), S(34), S(306), S(24));
                _lblIdleNote.SetBounds(S(16), S(60), S(306), S(18));
                _btnReport.SetBounds(S(330), S(36), S(134), S(34));
            }

            _btnHide.SetBounds(S(20), S(680), S(320), S(40));
            _btnExit.SetBounds(S(352), S(680), S(148), S(40));
        }

        public AssistTrayWindow(bool silentStart, bool isFirstRun)
        {
            _silentStart = silentStart;
            _allowShow = !silentStart;
            _scale = DpiHelper.GetScaleForHwnd(IntPtr.Zero);
            AssistDiagnostics.RecordEvent("Started v" + AssistSettings.Version + " (silent=" + silentStart + ", scale=" + _scale.ToString("0.00", CultureInfo.InvariantCulture) + ")");

            if (isFirstRun)
            {
                SetStartupEnabled(true);
                AssistSettings.Save();
            }
            else if (IsStartupEnabled())
            {
                CleanupLegacyStartupValue();
            }

            Icon appIcon = null;
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            if (appIcon == null) appIcon = SystemIcons.Application;
            Icon = appIcon;

            AutoScaleMode = AutoScaleMode.None;
            Text = "iBOGY Assist v" + AssistSettings.Version;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = AssistTheme.Bg;
            ForeColor = AssistTheme.Text;
            Font = new Font("Segoe UI", Fp(9.0f));
            ShowInTaskbar = true;

            // Top Orange Accent Bar
            _topAccent = new Panel { BackColor = AssistTheme.Orange };
            Controls.Add(_topAccent);

            // --- Header ---
            _lblBrand = new Label
            {
                UseMnemonic = false,
                Font = new Font("Segoe UI Semibold", Fp(13.0f), FontStyle.Bold),
                ForeColor = AssistTheme.Text, Text = "iBOGY Assist"
            };
            Controls.Add(_lblBrand);

            _statusPill = new Panel { BackColor = AssistTheme.Green };
            _lblStatus = new Label
            {
                UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft,
                UseCompatibleTextRendering = true,
                Font = new Font("Segoe UI Semibold", Fp(8.6f), FontStyle.Bold),
                ForeColor = Color.White, Text = "Initializing..."
            };
            _statusPill.Controls.Add(_lblStatus);
            Controls.Add(_statusPill);

            _btnUpdate = MakeBtn("", 320, 20, 84, 34, AssistTheme.SlateBtn);
            _btnUpdate.Font = new Font("Segoe UI Semibold", Fp(8.8f));
            _btnUpdate.Click += async (s, e) => await CheckForUpdatesAsync(false);

            _btnLang = MakeBtn("العربية", 412, 20, 88, 34, AssistTheme.Teal);
            _btnLang.Font = new Font("Segoe UI Semibold", Fp(9.2f), FontStyle.Bold);
            _btnLang.Click += (s, e) => ToggleLanguage();

            // --- Card 1: Smart Keyboard Fixer ---
            _cardKb = MakeCard(20, 78, 480, 166);
            _lblCardKbTitle = new Label
            {
                UseMnemonic = false,
                Font = new Font("Segoe UI Semibold", Fp(9.6f), FontStyle.Bold),
                ForeColor = AssistTheme.OrangeSoft
            };
            _cardKb.Controls.Add(_lblCardKbTitle);

            _lblHotkey = new Label { UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, ForeColor = AssistTheme.Muted, Font = new Font("Segoe UI", Fp(9.0f)) };
            _cardKb.Controls.Add(_lblHotkey);

            _cmbHotkey = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI Semibold", Fp(9.0f))
            };
            DpiHelper.StyleDarkComboBox(_cmbHotkey, _scale);
            _cmbHotkey.Items.AddRange(new object[] { "Ctrl + ~ (ذ)", "Ctrl + Shift + ~ (ذ)", "Alt + ~ (ذ)", "Pause / Break" });
            _cmbHotkey.SelectedIndexChanged += (s, e) =>
            {
                if (_syncingUi) return;
                AssistSettings.HotkeyIndex = _cmbHotkey.SelectedIndex;
                AssistSettings.Save();
                if (_enabled && IsHandleCreated) RegisterGlobalShortcut(true, false);
            };
            _cardKb.Controls.Add(_cmbHotkey);
            _syncingUi = true;
            try { _cmbHotkey.SelectedIndex = Math.Max(0, Math.Min(3, AssistSettings.HotkeyIndex)); } finally { _syncingUi = false; }

            _txtTest = new TextBox
            {
                Font = new Font("Segoe UI", Fp(11.0f), FontStyle.Bold),
                BackColor = AssistTheme.Input, ForeColor = AssistTheme.Text,
                BorderStyle = BorderStyle.FixedSingle, Text = "hgsghl ugd;l"
            };
            _cardKb.Controls.Add(_txtTest);

            _btnTry = new Button
            {
                UseMnemonic = false,
                FlatStyle = FlatStyle.Flat, BackColor = AssistTheme.Teal,
                ForeColor = Color.White, Font = new Font("Segoe UI Semibold", Fp(9.0f), FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnTry.FlatAppearance.BorderSize = 0;
            _btnTry.Click += (s, e) => ConvertTestBoxDirectly();
            _cardKb.Controls.Add(_btnTry);

            _lblTestHint = new Label
            {
                UseMnemonic = false,
                ForeColor = AssistTheme.Muted, Font = new Font("Segoe UI", Fp(8.2f))
            };
            _cardKb.Controls.Add(_lblTestHint);

            _chkEnabled = new CheckBox { UseMnemonic = false, Checked = true, ForeColor = AssistTheme.Text, Font = new Font("Segoe UI", Fp(9.0f)) };
            _chkEnabled.CheckedChanged += (s, e) => { if (!_syncingUi) SetEnabledState(_chkEnabled.Checked); };
            _cardKb.Controls.Add(_chkEnabled);

            _chkAutoLang = new CheckBox { UseMnemonic = false, Checked = AssistSettings.AutoSwitchLang, ForeColor = AssistTheme.Text, Font = new Font("Segoe UI", Fp(9.0f)) };
            _chkAutoLang.CheckedChanged += (s, e) => { if (!_syncingUi) { AssistSettings.AutoSwitchLang = _chkAutoLang.Checked; AssistSettings.Save(); SyncCheckStates(); } };
            _cardKb.Controls.Add(_chkAutoLang);

            // --- Card 2: Taskbar System & Net Monitor ---
            _cardNet = MakeCard(20, 256, 480, 276);
            _lblCardNetTitle = new Label
            {
                UseMnemonic = false,
                Font = new Font("Segoe UI Semibold", Fp(9.6f), FontStyle.Bold),
                ForeColor = AssistTheme.OrangeSoft
            };
            _cardNet.Controls.Add(_lblCardNetTitle);

            _chkNetMon = new CheckBox { UseMnemonic = false, Checked = AssistSettings.ShowNetMonitor, ForeColor = AssistTheme.Text, Font = new Font("Segoe UI", Fp(9.0f)) };
            _chkNetMon.CheckedChanged += (s, e) => { if (!_syncingUi) { AssistSettings.ShowNetMonitor = _chkNetMon.Checked; AssistSettings.Save(); if (_netForm != null) _netForm.SetMonitorActive(_chkNetMon.Checked); SyncCheckStates(); } };
            _cardNet.Controls.Add(_chkNetMon);

            _chkHwMon = new CheckBox { UseMnemonic = false, Checked = AssistSettings.ShowHwMonitor, ForeColor = AssistTheme.Text, Font = new Font("Segoe UI", Fp(9.0f)) };
            _chkHwMon.CheckedChanged += (s, e) => { if (!_syncingUi) { AssistSettings.ShowHwMonitor = _chkHwMon.Checked; AssistSettings.Save(); if (_netForm != null) _netForm.ApplyAppearance(); SyncCheckStates(); } };
            _cardNet.Controls.Add(_chkHwMon);

            _cmbHwMode = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", Fp(8.6f))
            };
            DpiHelper.StyleDarkComboBox(_cmbHwMode, _scale);
            _cmbHwMode.Items.AddRange(new object[] { "Auto (Default)", "Custom (Manual)" });
            _cmbHwMode.SelectedIndexChanged += (s, e) =>
            {
                if (_syncingUi) return;
                SetHwCustomMode(_cmbHwMode.SelectedIndex == 1);
            };
            _cardNet.Controls.Add(_cmbHwMode);
            _syncingUi = true;
            try { _cmbHwMode.SelectedIndex = AssistSettings.HwCustomMode ? 1 : 0; } finally { _syncingUi = false; }

            _pnlHwItems = new Panel { BackColor = AssistTheme.Input };
            _pnlHwItems.Paint += (s, e) => { using (Pen pen = new Pen(AssistTheme.CardBorder)) e.Graphics.DrawRectangle(pen, 0, 0, _pnlHwItems.Width - 1, _pnlHwItems.Height - 1); };
            _cardNet.Controls.Add(_pnlHwItems);

            _chkHwCpuPct = MakeHwItemCheck("cpu_pct");
            _chkHwCpuTmp = MakeHwItemCheck("cpu_tmp");
            _chkHwMemPct = MakeHwItemCheck("mem_pct");
            _chkHwMemGb  = MakeHwItemCheck("mem_gb");
            _chkHwDiskPct = MakeHwItemCheck("disk_pct");
            _chkHwGpuPct = MakeHwItemCheck("gpu_pct");
            _chkHwGpuTmp = MakeHwItemCheck("gpu_tmp");

            _chkNetLeft = new CheckBox { UseMnemonic = false, Checked = AssistSettings.NetMonitorLeft, ForeColor = AssistTheme.Text, Font = new Font("Segoe UI", Fp(9.0f)) };
            _chkNetLeft.CheckedChanged += (s, e) => { if (!_syncingUi) { AssistSettings.NetMonitorLeft = _chkNetLeft.Checked; AssistSettings.Save(); if (_netForm != null) _netForm.RepositionOnTaskbar(); SyncCheckStates(); } };
            _cardNet.Controls.Add(_chkNetLeft);

            _lblTheme = new Label { UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, ForeColor = AssistTheme.Muted, Font = new Font("Segoe UI", Fp(9.0f)) };
            _cardNet.Controls.Add(_lblTheme);

            _cmbTheme = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", Fp(9.0f))
            };
            DpiHelper.StyleDarkComboBox(_cmbTheme, _scale);
            _cmbTheme.Items.AddRange(new object[] { "Transparent (Native)", "Dark Capsule", "Light Capsule", "iBOGY Orange Capsule", "Frosted Glass", "Cyber Teal Capsule" });
            _cmbTheme.SelectedIndexChanged += (s, e) =>
            {
                if (_syncingUi) return;
                AssistSettings.NetThemeMode = AssistSettings.IndexToThemeMode(_cmbTheme.SelectedIndex);
                AssistSettings.Save();
                RefreshNetAppearanceUi();
                SyncCheckStates();
            };
            _cardNet.Controls.Add(_cmbTheme);
            _syncingUi = true;
            try { _cmbTheme.SelectedIndex = AssistSettings.ThemeModeToIndex(AssistSettings.NetThemeMode); } finally { _syncingUi = false; }

            _lblUnit = new Label { UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, ForeColor = AssistTheme.Muted, Font = new Font("Segoe UI", Fp(9.0f)) };
            _cardNet.Controls.Add(_lblUnit);

            _cmbUnit = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", Fp(9.0f))
            };
            DpiHelper.StyleDarkComboBox(_cmbUnit, _scale);
            _cmbUnit.Items.AddRange(new object[] { "Fixed (KB/s)", "Auto (KB/s - MB/s)" });
            _cmbUnit.SelectedIndexChanged += (s, e) => { if (!_syncingUi) { AssistSettings.AutoUnit = (_cmbUnit.SelectedIndex == 1); AssistSettings.Save(); if (_netForm != null) _netForm.ApplyAppearance(); } };
            _cardNet.Controls.Add(_cmbUnit);
            _syncingUi = true;
            try { _cmbUnit.SelectedIndex = AssistSettings.AutoUnit ? 1 : 0; } finally { _syncingUi = false; }

            _lblColor = new Label { UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, ForeColor = AssistTheme.Muted, Font = new Font("Segoe UI", Fp(9.0f)) };
            _cardNet.Controls.Add(_lblColor);

            _cmbColor = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", Fp(9.0f))
            };
            DpiHelper.StyleDarkComboBox(_cmbColor, _scale);
            _cmbColor.Items.AddRange(new object[] { "Auto (Smart Contrast)", "White", "Black", "iBOGY Orange", "Sky Cyan", "Mint Green", "Warm Gold", "Custom..." });
            _cmbColor.SelectedIndexChanged += (s, e) =>
            {
                if (_syncingUi) return;
                int idx = _cmbColor.SelectedIndex;
                if (idx == 7)
                {
                    if (!PickCustomNetColor())
                    {
                        _syncingUi = true;
                        try { _cmbColor.SelectedIndex = AssistSettings.ColorModeToIndex(AssistSettings.NetColorMode); } finally { _syncingUi = false; }
                        return;
                    }
                }
                else
                {
                    AssistSettings.NetColorMode = AssistSettings.IndexToColorMode(idx);
                    AssistSettings.Save();
                }
                RefreshNetAppearanceUi();
                SyncCheckStates();
            };
            _cardNet.Controls.Add(_cmbColor);
            _syncingUi = true;
            try { _cmbColor.SelectedIndex = AssistSettings.ColorModeToIndex(AssistSettings.NetColorMode); } finally { _syncingUi = false; }

            _pnlColorSwatch = new Panel
            {
                BackColor = AssistSettings.ResolveNetTextColor(AssistSettings.IsLightTaskbar()),
                Cursor = Cursors.Hand
            };
            _pnlColorSwatch.Paint += (s, e) => { using (Pen pen = new Pen(AssistTheme.CardBorder)) e.Graphics.DrawRectangle(pen, 0, 0, _pnlColorSwatch.Width - 1, _pnlColorSwatch.Height - 1); };
            _pnlColorSwatch.Click += (s, e) =>
            {
                if (PickCustomNetColor())
                {
                    _syncingUi = true;
                    try { _cmbColor.SelectedIndex = 7; } finally { _syncingUi = false; }
                    RefreshNetAppearanceUi();
                    SyncCheckStates();
                }
            };
            _cardNet.Controls.Add(_pnlColorSwatch);

            _lblFontSize = new Label { UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, ForeColor = AssistTheme.Muted, Font = new Font("Segoe UI", Fp(9.0f)) };
            _cardNet.Controls.Add(_lblFontSize);

            _cmbFontSize = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", Fp(9.0f))
            };
            DpiHelper.StyleDarkComboBox(_cmbFontSize, _scale);
            _cmbFontSize.Items.AddRange(new object[] { "7", "8", "9", "10", "11", "12", "13", "14" });
            int fsIdx = Math.Max(0, Math.Min(7, (int)Math.Round(AssistSettings.NetFontSize) - 7));
            _cmbFontSize.SelectedIndexChanged += (s, e) =>
            {
                if (_syncingUi) return;
                float val;
                if (float.TryParse(Convert.ToString(_cmbFontSize.SelectedItem), NumberStyles.Float, CultureInfo.InvariantCulture, out val))
                {
                    AssistSettings.NetFontSize = Math.Max(7.0f, Math.Min(14.0f, val));
                    AssistSettings.Save();
                    RefreshNetAppearanceUi();
                }
            };
            _cardNet.Controls.Add(_cmbFontSize);
            _syncingUi = true;
            try { _cmbFontSize.SelectedIndex = fsIdx; } finally { _syncingUi = false; }

            // --- Card 3: Startup & Support ---
            _cardSup = MakeCard(20, 466, 480, 82);
            _lblCardSupTitle = new Label
            {
                Font = new Font("Segoe UI Semibold", Fp(9.4f), FontStyle.Bold),
                ForeColor = AssistTheme.OrangeSoft,
                UseMnemonic = false
            };
            _cardSup.Controls.Add(_lblCardSupTitle);

            _chkStartup = new CheckBox { UseMnemonic = false, Checked = IsStartupEnabled(), ForeColor = AssistTheme.Text, Font = new Font("Segoe UI", Fp(9.0f)) };
            _chkStartup.CheckedChanged += (s, e) => { if (!_syncingUi) { SetStartupEnabled(_chkStartup.Checked); SyncCheckStates(); } };
            _cardSup.Controls.Add(_chkStartup);

            _btnReport = new Button
            {
                UseMnemonic = false,
                FlatStyle = FlatStyle.Flat, BackColor = AssistTheme.SlateBtn,
                ForeColor = AssistTheme.Text, Font = new Font("Segoe UI Semibold", Fp(8.6f)),
                Cursor = Cursors.Hand
            };
            _btnReport.FlatAppearance.BorderSize = 1;
            _btnReport.FlatAppearance.BorderColor = AssistTheme.CardBorder;
            _btnReport.Click += (s, e) => OpenReportDialog("USER_REPORT", "");
            _cardSup.Controls.Add(_btnReport);

            _lblIdleNote = new Label
            {
                ForeColor = AssistTheme.Mint, Font = new Font("Segoe UI", Fp(8.1f)),
                UseMnemonic = false
            };
            _cardSup.Controls.Add(_lblIdleNote);

            // --- Bottom Action Buttons ---
            _btnHide = MakeBtn("", 20, 562, 320, 40, AssistTheme.Orange);
            _btnHide.Font = new Font("Segoe UI Semibold", Fp(9.8f), FontStyle.Bold);
            _btnHide.Click += (s, e) => HideToTray(true);

            _btnExit = MakeBtn("", 352, 562, 148, 40, AssistTheme.Slate);
            _btnExit.Font = new Font("Segoe UI Semibold", Fp(9.4f));
            _btnExit.Click += (s, e) => ExitCleanly();

            // Apply DPI-scaled coordinates to 100% of controls
            ApplyScaledBounds();

            // --- System Tray Menu ---
            _menu = new ContextMenuStrip();
            _miHeader = new ToolStripMenuItem("iBOGY Assist v" + AssistSettings.Version) { Enabled = false, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            _miOpen = new ToolStripMenuItem("", null, (s, e) => ShowStatusWindow());
            _miToggle = new ToolStripMenuItem("", null, (s, e) => SetEnabledState(!_enabled)) { Checked = true };
            _miAutoLang = new ToolStripMenuItem("", null, (s, e) => { AssistSettings.AutoSwitchLang = !AssistSettings.AutoSwitchLang; AssistSettings.Save(); SyncCheckStates(); }) { Checked = AssistSettings.AutoSwitchLang };
            _miNetMon = new ToolStripMenuItem("", null, (s, e) => { AssistSettings.ShowNetMonitor = !AssistSettings.ShowNetMonitor; AssistSettings.Save(); if (_netForm != null) _netForm.SetMonitorActive(AssistSettings.ShowNetMonitor); SyncCheckStates(); }) { Checked = AssistSettings.ShowNetMonitor };
            _miHwMon = new ToolStripMenuItem("", null, (s, e) => { AssistSettings.ShowHwMonitor = !AssistSettings.ShowHwMonitor; AssistSettings.Save(); if (_netForm != null) _netForm.ApplyAppearance(); SyncCheckStates(); }) { Checked = AssistSettings.ShowHwMonitor };
            _miHwItemsMenu = new ToolStripMenuItem("");
            _miHwAuto = new ToolStripMenuItem("", null, (s, e) => SetHwCustomMode(false));
            _miHwCustom = new ToolStripMenuItem("", null, (s, e) => SetHwCustomMode(true));
            _miHwCpuPct = new ToolStripMenuItem("", null, (s, e) => ToggleHwMetric("cpu_pct", !GetDisplayedMetricFlag("cpu_pct")));
            _miHwCpuTmp = new ToolStripMenuItem("", null, (s, e) => ToggleHwMetric("cpu_tmp", !GetDisplayedMetricFlag("cpu_tmp")));
            _miHwMemPct = new ToolStripMenuItem("", null, (s, e) => ToggleHwMetric("mem_pct", !GetDisplayedMetricFlag("mem_pct")));
            _miHwMemGb  = new ToolStripMenuItem("", null, (s, e) => ToggleHwMetric("mem_gb", !GetDisplayedMetricFlag("mem_gb")));
            _miHwDiskPct = new ToolStripMenuItem("", null, (s, e) => ToggleHwMetric("disk_pct", !GetDisplayedMetricFlag("disk_pct")));
            _miHwGpuPct = new ToolStripMenuItem("", null, (s, e) => ToggleHwMetric("gpu_pct", !GetDisplayedMetricFlag("gpu_pct")));
            _miHwGpuTmp = new ToolStripMenuItem("", null, (s, e) => ToggleHwMetric("gpu_tmp", !GetDisplayedMetricFlag("gpu_tmp")));
            _miHwItemsMenu.DropDownItems.Add(_miHwAuto);
            _miHwItemsMenu.DropDownItems.Add(_miHwCustom);
            _miHwItemsMenu.DropDownItems.Add(new ToolStripSeparator());
            _miHwItemsMenu.DropDownItems.Add(_miHwCpuPct);
            _miHwItemsMenu.DropDownItems.Add(_miHwCpuTmp);
            _miHwItemsMenu.DropDownItems.Add(_miHwMemPct);
            _miHwItemsMenu.DropDownItems.Add(_miHwMemGb);
            _miHwItemsMenu.DropDownItems.Add(_miHwDiskPct);
            _miHwItemsMenu.DropDownItems.Add(_miHwGpuPct);
            _miHwItemsMenu.DropDownItems.Add(_miHwGpuTmp);
            _miNetLeft = new ToolStripMenuItem("", null, (s, e) => { AssistSettings.NetMonitorLeft = !AssistSettings.NetMonitorLeft; AssistSettings.Save(); if (_netForm != null) _netForm.RepositionOnTaskbar(); SyncCheckStates(); }) { Checked = AssistSettings.NetMonitorLeft };
            _miThemeMenu = new ToolStripMenuItem("");
            _miThemes = new ToolStripMenuItem[6];
            for (int ti = 0; ti < 6; ti++)
            {
                int captured = ti;
                _miThemes[ti] = new ToolStripMenuItem("", null, (s, e) =>
                {
                    AssistSettings.NetThemeMode = AssistSettings.IndexToThemeMode(captured);
                    AssistSettings.Save();
                    RefreshNetAppearanceUi();
                    SyncCheckStates();
                });
                _miThemeMenu.DropDownItems.Add(_miThemes[ti]);
            }

            _miColorMenu = new ToolStripMenuItem("");
            _miColors = new ToolStripMenuItem[8];
            for (int ci = 0; ci < 8; ci++)
            {
                int captured = ci;
                _miColors[ci] = new ToolStripMenuItem("", null, (s, e) =>
                {
                    if (captured == 7)
                    {
                        if (!PickCustomNetColor()) return;
                    }
                    else
                    {
                        AssistSettings.NetColorMode = AssistSettings.IndexToColorMode(captured);
                        AssistSettings.Save();
                    }
                    RefreshNetAppearanceUi();
                    SyncCheckStates();
                });
                _miColorMenu.DropDownItems.Add(_miColors[ci]);
            }

            _miTaskMgr = new ToolStripMenuItem("", null, (s, e) => { try { Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true }); } catch { } });
            _miStartup = new ToolStripMenuItem("", null, (s, e) => { SetStartupEnabled(!IsStartupEnabled()); SyncCheckStates(); }) { Checked = IsStartupEnabled() };
            _miUpdate = new ToolStripMenuItem("", null, async (s, e) => await CheckForUpdatesAsync(false));
            _miReport = new ToolStripMenuItem("", null, (s, e) => OpenReportDialog("USER_REPORT", ""));
            _miLang = new ToolStripMenuItem("", null, (s, e) => ToggleLanguage());
            _miExit = new ToolStripMenuItem("", null, (s, e) => ExitCleanly());

            _menu.Items.Add(_miHeader);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miOpen);
            _menu.Items.Add(_miToggle);
            _menu.Items.Add(_miAutoLang);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miNetMon);
            _menu.Items.Add(_miHwMon);
            _menu.Items.Add(_miHwItemsMenu);
            _menu.Items.Add(_miNetLeft);
            _menu.Items.Add(_miThemeMenu);
            _menu.Items.Add(_miColorMenu);
            _menu.Items.Add(_miTaskMgr);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miStartup);
            _menu.Items.Add(_miUpdate);
            _menu.Items.Add(_miReport);
            _menu.Items.Add(_miLang);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miExit);

            _tray = new NotifyIcon { Icon = appIcon, ContextMenuStrip = _menu, Visible = true };
            _tray.DoubleClick += (s, e) => ShowStatusWindow();
            _tray.BalloonTipClicked += async (s, e) =>
            {
                if (_pendingUpdate != null && _pendingUpdate.UpdateAvailable)
                    await CheckForUpdatesAsync(false);
            };

            _netForm = new TaskbarNetSpeedForm(_menu, ShowStatusWindow);
            if (AssistSettings.ShowNetMonitor) _netForm.SetMonitorActive(true);

            // Watchdog timer ensures net speed widget recovers after explorer.exe restarts even if TaskbarCreated broadcast is delayed/blocked
            _netWatchdogTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            _netWatchdogTimer.Tick += (s, e) => EnsureNetFormAlive();
            _netWatchdogTimer.Start();

            // Auto-check updates 12s after startup + every 4 hours quietly in the background
            _updateStartupTimer = new System.Windows.Forms.Timer { Interval = 12000 };
            _updateStartupTimer.Tick += async (s, e) =>
            {
                _updateStartupTimer.Stop();
                await CheckForUpdatesAsync(true);
            };
            _updateStartupTimer.Start();

            _updatePeriodicTimer = new System.Windows.Forms.Timer { Interval = 4 * 60 * 60 * 1000 };
            _updatePeriodicTimer.Tick += async (s, e) => await CheckForUpdatesAsync(true);
            _updatePeriodicTimer.Start();

            ApplyLanguage();
            SyncCheckStates();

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
                try { _netWatchdogTimer.Stop(); _netWatchdogTimer.Dispose(); } catch { }
                try { _updateStartupTimer.Stop(); _updateStartupTimer.Dispose(); } catch { }
                try { _updatePeriodicTimer.Stop(); _updatePeriodicTimer.Dispose(); } catch { }
                try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { }
                try { if (_netForm != null) { _netForm.Close(); _netForm.Dispose(); } } catch { }
                _tray.Visible = false;
                _tray.Dispose();
            };
        }

        private CheckBox MakeHwItemCheck(string metricKey)
        {
            CheckBox chk = new CheckBox
            {
                UseMnemonic = false,
                ForeColor = AssistTheme.Text,
                Font = new Font("Segoe UI", Fp(8.2f)),
                BackColor = Color.Transparent
            };
            chk.CheckedChanged += (s, e) =>
            {
                if (_syncingUi) return;
                ToggleHwMetric(metricKey, chk.Checked);
            };
            _pnlHwItems.Controls.Add(chk);
            return chk;
        }

        private static bool GetDisplayedMetricFlag(string key)
        {
            if (AssistSettings.HwCustomMode)
            {
                if (key == "cpu_pct") return AssistSettings.HwShowCpuUsage;
                if (key == "cpu_tmp") return AssistSettings.HwShowCpuTemp;
                if (key == "mem_pct") return AssistSettings.HwShowMemUsage;
                if (key == "mem_gb") return AssistSettings.HwShowMemGb;
                if (key == "disk_pct") return AssistSettings.HwShowDiskUsage;
                if (key == "gpu_pct") return AssistSettings.HwShowGpuUsage;
                if (key == "gpu_tmp") return AssistSettings.HwShowGpuTemp;
                return false;
            }
            bool hasDgpu = HardwareMonitorEngine.HasDiscreteGpu;
            if (key == "cpu_pct" || key == "cpu_tmp" || key == "mem_pct" || key == "mem_gb") return true;
            if (key == "gpu_pct" || key == "gpu_tmp") return hasDgpu;
            return false;
        }

        private void SetHwCustomMode(bool custom)
        {
            if (custom && !AssistSettings.HwCustomMode)
                AssistSettings.ResetHwItemsToAutoDefaults();
            AssistSettings.HwCustomMode = custom;
            if (custom && !AssistSettings.ShowHwMonitor)
                AssistSettings.ShowHwMonitor = true;
            AssistSettings.Save();
            if (_netForm != null) _netForm.ApplyAppearance();
            SyncCheckStates();
        }

        private void ToggleHwMetric(string key, bool val)
        {
            if (!AssistSettings.ShowHwMonitor)
                AssistSettings.ShowHwMonitor = true;
            if (!AssistSettings.HwCustomMode)
            {
                AssistSettings.ResetHwItemsToAutoDefaults();
                AssistSettings.HwCustomMode = true;
            }
            if (key == "cpu_pct") AssistSettings.HwShowCpuUsage = val;
            else if (key == "cpu_tmp") AssistSettings.HwShowCpuTemp = val;
            else if (key == "mem_pct") AssistSettings.HwShowMemUsage = val;
            else if (key == "mem_gb") AssistSettings.HwShowMemGb = val;
            else if (key == "disk_pct") AssistSettings.HwShowDiskUsage = val;
            else if (key == "gpu_pct") AssistSettings.HwShowGpuUsage = val;
            else if (key == "gpu_tmp") AssistSettings.HwShowGpuTemp = val;
            AssistSettings.Save();
            if (_netForm != null) _netForm.ApplyAppearance();
            SyncCheckStates();
        }

        private Panel MakeCard(int x, int y, int w, int h)
        {
            Panel p = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = AssistTheme.Card };
            p.Paint += (s, e) => { using (Pen pen = new Pen(AssistTheme.CardBorder)) e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1); };
            Controls.Add(p);
            return p;
        }

        private Button MakeBtn(string text, int x, int y, int w, int h, Color bg)
        {
            Button b = new Button
            {
                Text = text, UseMnemonic = false, Location = new Point(x, y), Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.EnabledChanged += (s, e) => b.Invalidate();
            b.Paint += (s, e) =>
            {
                if (b.Enabled) return;
                Color fill = Color.FromArgb(40, 44, 54);
                Color bdr = Color.FromArgb(62, 68, 82);
                Color txt = Color.FromArgb(154, 162, 178);
                using (SolidBrush br = new SolidBrush(fill)) e.Graphics.FillRectangle(br, b.ClientRectangle);
                using (Pen pen = new Pen(bdr, 1)) e.Graphics.DrawRectangle(pen, 0, 0, b.Width - 1, b.Height - 1);
                TextFormatFlags fl = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
                if (AssistSettings.ArabicUi) fl |= TextFormatFlags.RightToLeft;
                TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, txt, fl);
            };
            Controls.Add(b);
            return b;
        }

        private void ConvertTestBoxDirectly()
        {
            string input = _txtTest.SelectionLength > 0 ? _txtTest.SelectedText : _txtTest.Text;
            if (string.IsNullOrEmpty(input)) return;
            bool toAr;
            string converted = Arabic101Converter.ConvertSmart(input, out toAr);
            if (_txtTest.SelectionLength > 0)
            {
                int start = _txtTest.SelectionStart;
                _txtTest.SelectedText = converted;
                _txtTest.Select(start, converted.Length);
            }
            else
            {
                _txtTest.Text = converted;
                _txtTest.SelectAll();
            }
            if (AssistSettings.AutoSwitchLang && IsHandleCreated)
                SwitchWindowInputLanguage(Handle, toAr, _txtTest.Handle);
            _txtTest.Focus();
        }

        private void OpenReportDialog(string eventType, string crashDetails)
        {
            using (AssistReportDialog dlg = new AssistReportDialog(eventType, crashDetails, AssistSettings.ArabicUi))
                dlg.ShowDialog(Visible ? (IWin32Window)this : null);
        }

        private void RefreshUpdateButtonUi()
        {
            bool ar = AssistSettings.ArabicUi;
            if (_pendingUpdate != null && _pendingUpdate.UpdateAvailable)
            {
                _btnUpdate.BackColor = AssistTheme.Orange;
                _btnUpdate.Text = ar ? "تحديث!" : "Update!";
                _miUpdate.Text = ar ? ("يتوفر تحديث جديد (" + _pendingUpdate.LatestTag + ")...") : ("Update Available (" + _pendingUpdate.LatestTag + ")...");
            }
            else
            {
                _btnUpdate.BackColor = AssistTheme.SlateBtn;
                _btnUpdate.Text = ar ? "تحديث" : "Update";
                _miUpdate.Text = ar ? "التحقق من التحديثات..." : "Check for Updates...";
            }
        }

        private async Task CheckForUpdatesAsync(bool silent)
        {
            if (_checkingUpdate) return;
            _checkingUpdate = true;
            bool ar = AssistSettings.ArabicUi;
            if (!silent) _btnUpdate.Enabled = false;
            try
            {
                AssistDiagnostics.AssistUpdateInfo info = await AssistDiagnostics.CheckUpdateStatusAsync();
                if (IsDisposed || Disposing) return;
                if (!info.Success)
                {
                    if (!silent)
                        MessageBox.Show(ar ? "تعذّر التحقق من التحديثات الآن. تأكد من الإنترنت." : "Could not check for updates right now. Please check your internet connection.", "iBOGY Assist", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                if (info.UpdateAvailable)
                {
                    _pendingUpdate = info;
                    RefreshUpdateButtonUi();
                    string key = info.LatestTag + "|" + info.RemoteSha256;

                    if (silent)
                    {
                        if (!string.Equals(_notifiedUpdateKey, key, StringComparison.OrdinalIgnoreCase))
                        {
                            _notifiedUpdateKey = key;
                            _tray.ShowBalloonTip(6000, "iBOGY Assist",
                                ar ? ("يتوفر تحديث جديد (" + info.LatestTag + ") — اضغط هنا للتثبيت الآن.") : ("New update available (" + info.LatestTag + ") — click here to install now."),
                                ToolTipIcon.Info);
                        }
                        return;
                    }

                    DialogResult dr = MessageBox.Show(
                        ar
                            ? ("يتوفر إصدار جديد من iBOGY Assist (" + info.LatestTag + ").\r\nهل تريد تحميله وتثبيته الآن تلقائياً؟")
                            : ("A new iBOGY Assist update is available (" + info.LatestTag + ").\r\nDownload and install it automatically now?"),
                        "iBOGY Assist Update", MessageBoxButtons.YesNo, MessageBoxIcon.Information);

                    if (dr == DialogResult.Yes)
                    {
                        string curExe = Application.ExecutablePath;
                        string dir = Path.GetDirectoryName(curExe) ?? Environment.CurrentDirectory;
                        try { string probe = Path.Combine(dir, ".ibogy_utest"); File.WriteAllText(probe, "1"); File.Delete(probe); }
                        catch { dir = Path.GetTempPath(); }
                        string tempUpdateExe = Path.Combine(dir, "iBogyAssist_update.exe");
                        bool ok = await AssistDiagnostics.DownloadVerifiedUpdateAsync(info.DownloadUrl, info.RemoteSha256, tempUpdateExe);
                        if (IsDisposed || Disposing) return;
                        if (!ok)
                        {
                            DialogResult openWeb = MessageBox.Show(
                                ar ? "تعذّر التحميل التلقائي. هل تريد فتح صفحة التحديث على GitHub؟" : "Automatic download failed. Open the GitHub Releases page instead?",
                                "iBOGY Assist", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                            if (openWeb == DialogResult.Yes)
                                Process.Start(new ProcessStartInfo(info.ReleasePageUrl) { UseShellExecute = true });
                            return;
                        }

                        int myPid = Process.GetCurrentProcess().Id;
                        string args = "--apply-update \"" + curExe + "\" --wait-pid " + myPid + (Visible ? "" : " --silent");
                        _exiting = true;
                        try { UnregisterHotKey(Handle, HOTKEY_ID); } catch { }
                        try { _netForm.Close(); _netForm.Dispose(); } catch { }
                        _tray.Visible = false;
                        AssistProgram.ReleaseSingleInstanceMutex();
                        Process.Start(new ProcessStartInfo(tempUpdateExe, args) { UseShellExecute = true });
                        Application.Exit();
                    }
                }
                else
                {
                    _pendingUpdate = null;
                    RefreshUpdateButtonUi();
                    if (!silent)
                    {
                        MessageBox.Show(
                            ar ? ("أنت تستخدم أحدث إصدار بالفعل (v" + AssistSettings.Version + ").") : ("You are already on the latest version (v" + AssistSettings.Version + ")."),
                            "iBOGY Assist", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            }
            catch
            {
                if (!silent)
                    MessageBox.Show(ar ? "تعذّر الاتصال بـ GitHub. تأكد من الإنترنت." : "Could not reach GitHub. Please check your internet connection.", "iBOGY Assist", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                _checkingUpdate = false;
                if (!silent && !IsDisposed) _btnUpdate.Enabled = true;
            }
        }

        private bool PickCustomNetColor()
        {
            using (ColorDialog cd = new ColorDialog())
            {
                cd.FullOpen = true;
                cd.Color = AssistSettings.ResolveNetTextColor(AssistSettings.IsLightTaskbar());
                if (cd.ShowDialog(this) == DialogResult.OK)
                {
                    AssistSettings.NetCustomColor = Color.FromArgb(255, cd.Color.R, cd.Color.G, cd.Color.B);
                    AssistSettings.NetColorMode = "custom";
                    AssistSettings.Save();
                    return true;
                }
            }
            return false;
        }

        private void RefreshNetAppearanceUi()
        {
            try { _pnlColorSwatch.BackColor = AssistSettings.ResolveNetTextColor(AssistSettings.IsLightTaskbar()); } catch { }
            if (_netForm != null) _netForm.ApplyAppearance();
        }

        private void ToggleLanguage()
        {
            AssistSettings.ArabicUi = !AssistSettings.ArabicUi;
            AssistSettings.Save();
            ApplyLanguage();
            SyncCheckStates();
        }

        private void ApplyLanguage()
        {
            bool ar = AssistSettings.ArabicUi;
            RightToLeft rtl = ar ? RightToLeft.Yes : RightToLeft.No;
            ContentAlignment align = ar ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;

            _lblStatus.RightToLeft = rtl;
            _lblCardKbTitle.RightToLeft = rtl;
            _lblHotkey.RightToLeft = rtl;
            _lblTestHint.RightToLeft = rtl;
            _chkEnabled.RightToLeft = rtl;
            _chkAutoLang.RightToLeft = rtl;
            _lblCardNetTitle.RightToLeft = rtl;
            _chkNetMon.RightToLeft = rtl;
            _chkHwMon.RightToLeft = rtl;
            _chkHwCpuPct.RightToLeft = rtl;
            _chkHwCpuTmp.RightToLeft = rtl;
            _chkHwMemPct.RightToLeft = rtl;
            _chkHwMemGb.RightToLeft = rtl;
            _chkHwDiskPct.RightToLeft = rtl;
            _chkHwGpuPct.RightToLeft = rtl;
            _chkHwGpuTmp.RightToLeft = rtl;
            _chkNetLeft.RightToLeft = rtl;
            _lblTheme.RightToLeft = rtl;
            _lblUnit.RightToLeft = rtl;
            _lblColor.RightToLeft = rtl;
            _lblFontSize.RightToLeft = rtl;
            _lblCardSupTitle.RightToLeft = rtl;
            _chkStartup.RightToLeft = rtl;
            _lblIdleNote.RightToLeft = rtl;
            _menu.RightToLeft = rtl;

            _lblCardKbTitle.TextAlign = align;
            _lblHotkey.TextAlign = align;
            _lblTestHint.TextAlign = align;
            _lblCardNetTitle.TextAlign = align;
            _lblTheme.TextAlign = align;
            _lblUnit.TextAlign = align;
            _lblColor.TextAlign = align;
            _lblFontSize.TextAlign = align;
            _lblCardSupTitle.TextAlign = align;
            _lblIdleNote.TextAlign = align;

            if (ar)
            {
                _lblBrand.Text = "iBOGY Assist";
                Text = "iBOGY Assist v" + AssistSettings.Version + " — مساعد الكيبورد وسرعة الإنترنت";
                _btnUpdate.Text = "تحديث";
                _btnLang.Text = "English";
                _lblCardKbTitle.Text = "مصحح الكيبورد الذكي";
                _lblHotkey.Text = "اختصار التحويل:";
                _btnTry.Text = "جرّب";
                _chkEnabled.Text = "تفعيل مصحح الكيبورد";
                _chkAutoLang.Text = "تبديل لغة الكيبورد تلقائياً";
                _lblCardNetTitle.Text = "مراقب السرعة والجهاز في شريط المهام";
                _chkNetMon.Text = "إظهار سرعة الإنترنت في شريط المهام";
                _chkHwMon.Text = "إظهار استهلاك وحرارة الجهاز";
                _chkHwCpuPct.Text = "معالج %";
                _chkHwCpuTmp.Text = "حرارة CPU";
                _chkHwMemPct.Text = "رام %";
                _chkHwMemGb.Text = "رام GB";
                _chkHwDiskPct.Text = "هارد %";
                _chkHwGpuPct.Text = "كارت %";
                _chkHwGpuTmp.Text = "حرارة GPU";
                _chkNetLeft.Text = "الوضع على يسار شريط المهام (مناسب لويندوز 11)";
                _lblTheme.Text = "السمة:";
                _lblUnit.Text = "وحدة السرعة:";
                _lblColor.Text = "اللون:";
                _lblFontSize.Text = "الحجم:";
                _lblCardSupTitle.Text = "التشغيل والدعم";
                _chkStartup.Text = "التشغيل تلقائياً مع الويندوز (موصى به)";
                _btnReport.Text = "إبلاغ عن مشكلة";
                _lblIdleNote.Text = "يعمل بهدوء في الخلفية بدون استهلاك موارد";
                _btnHide.Text = "تصغير جنب الساعة";
                _btnExit.Text = "إغلاق";

                _miHeader.Text = "iBOGY Assist v" + AssistSettings.Version;
                _miOpen.Text = "فتح الإعدادات والتجربة...";
                _miAutoLang.Text = "تبديل لغة الكيبورد تلقائياً";
                _miNetMon.Text = "إظهار سرعة الإنترنت في شريط المهام";
                _miHwMon.Text = "إظهار مراقب الجهاز";
                _miHwItemsMenu.Text = "تخصيص عناصر المراقبة";
                _miHwAuto.Text = "تلقائي (الافتراضي)";
                _miHwCustom.Text = "يدوي (اختيار مخصص)";
                _miHwCpuPct.Text = "المعالج (CPU %)";
                _miHwCpuTmp.Text = "حرارة المعالج (CPU °C)";
                _miHwMemPct.Text = "الرام (MEM %)";
                _miHwMemGb.Text = "الرام المستخدمة (GB)";
                _miHwDiskPct.Text = "استهلاك الهارد (Disk %)";
                _miHwGpuPct.Text = "كارت الشاشة (GPU %)";
                _miHwGpuTmp.Text = "حرارة الكارت (GPU °C)";
                _miNetLeft.Text = "الوضع على يسار شريط المهام (ويندوز 11)";
                _miThemeMenu.Text = "سمة مراقب الشريط";
                _miThemes[0].Text = "شفاف (مدمج مع الشريط)";
                _miThemes[1].Text = "كبسولة داكنة";
                _miThemes[2].Text = "كبسولة فاتحة";
                _miThemes[3].Text = "كبسولة iBOGY البرتقالية";
                _miThemes[4].Text = "زجاجي شفاف هادئ";
                _miThemes[5].Text = "كبسولة تيل عصرية";
                _miColorMenu.Text = "لون الخط";
                _miColors[0].Text = "تلقائي (تباين ذكي)";
                _miColors[1].Text = "أبيض";
                _miColors[2].Text = "أسود";
                _miColors[3].Text = "برتقالي iBOGY";
                _miColors[4].Text = "سماوي";
                _miColors[5].Text = "أخضر نعناعي";
                _miColors[6].Text = "ذهبي";
                _miColors[7].Text = "لون مخصص...";
                _miTaskMgr.Text = "فتح مدير المهام (Task Manager)";
                _miStartup.Text = "التشغيل مع الويندوز (موصى به)";
                _miUpdate.Text = "التحقق من التحديثات...";
                _miReport.Text = "إبلاغ عن مشكلة...";
                _miLang.Text = "English (الإنجليزية)";
                _miExit.Text = "إغلاق";
            }
            else
            {
                Text = "iBOGY Assist v" + AssistSettings.Version + " — Keyboard Fixer & System Monitor";
                _btnUpdate.Text = "Update";
                _btnLang.Text = "العربية";
                _lblCardKbTitle.Text = "Smart Keyboard Fixer";
                _lblHotkey.Text = "Shortcut:";
                _btnTry.Text = "Try";
                _chkEnabled.Text = "Enable Keyboard Fixer";
                _chkAutoLang.Text = "Auto-switch language";
                _lblCardNetTitle.Text = "Taskbar System & Net Monitor";
                _chkNetMon.Text = "Show Internet speed on taskbar";
                _chkHwMon.Text = "Show hardware monitor";
                _chkHwCpuPct.Text = "CPU %";
                _chkHwCpuTmp.Text = "CPU °C";
                _chkHwMemPct.Text = "RAM %";
                _chkHwMemGb.Text = "RAM GB";
                _chkHwDiskPct.Text = "Disk %";
                _chkHwGpuPct.Text = "GPU %";
                _chkHwGpuTmp.Text = "GPU °C";
                _chkNetLeft.Text = "Place on left side of taskbar (Windows 11)";
                _lblTheme.Text = "Theme:";
                _lblUnit.Text = "Speed Unit:";
                _lblColor.Text = "Color:";
                _lblFontSize.Text = "Font Size:";
                _lblCardSupTitle.Text = "Startup & Support";
                _chkStartup.Text = "Start automatically with Windows (Recommended)";
                _btnReport.Text = "Report a Problem";
                _lblIdleNote.Text = "Lightweight & silent in the background";
                _btnHide.Text = "Minimize to Tray";
                _btnExit.Text = "Exit";

                _miHeader.Text = "iBOGY Assist v" + AssistSettings.Version;
                _miOpen.Text = "Open Settings && Test...";
                _miAutoLang.Text = "Auto-switch keyboard language";
                _miNetMon.Text = "Show Internet speed on taskbar";
                _miHwMon.Text = "Show hardware monitor";
                _miHwItemsMenu.Text = "Customize monitor items";
                _miHwAuto.Text = "Auto (Default)";
                _miHwCustom.Text = "Custom (Manual)";
                _miHwCpuPct.Text = "CPU Usage (%)";
                _miHwCpuTmp.Text = "CPU Temp (°C)";
                _miHwMemPct.Text = "RAM Usage (%)";
                _miHwMemGb.Text = "RAM Used (GB)";
                _miHwDiskPct.Text = "Disk Usage (%)";
                _miHwGpuPct.Text = "GPU Usage (%)";
                _miHwGpuTmp.Text = "GPU Temp (°C)";
                _miNetLeft.Text = "Place on left side of taskbar (Win 11)";
                _miThemeMenu.Text = "Taskbar Theme";
                _miThemes[0].Text = "Transparent (Native)";
                _miThemes[1].Text = "Dark Capsule";
                _miThemes[2].Text = "Light Capsule";
                _miThemes[3].Text = "iBOGY Orange Capsule";
                _miThemes[4].Text = "Frosted Glass";
                _miThemes[5].Text = "Cyber Teal Capsule";
                _miColorMenu.Text = "Text Color";
                _miColors[0].Text = "Auto (Smart Contrast)";
                _miColors[1].Text = "White";
                _miColors[2].Text = "Black";
                _miColors[3].Text = "iBOGY Orange";
                _miColors[4].Text = "Sky Cyan";
                _miColors[5].Text = "Mint Green";
                _miColors[6].Text = "Warm Gold";
                _miColors[7].Text = "Custom...";
                _miTaskMgr.Text = "Open Task Manager";
                _miStartup.Text = "Start with Windows (Recommended)";
                _miUpdate.Text = "Check for Updates...";
                _miReport.Text = "Report a Problem...";
                _miLang.Text = "العربية (Arabic)";
                _miExit.Text = "Exit";
            }

            _syncingUi = true;
            try
            {
                int hwModeIdx = AssistSettings.HwCustomMode ? 1 : 0;
                _cmbHwMode.Items.Clear();
                if (ar) _cmbHwMode.Items.AddRange(new object[] { "تلقائي (الافتراضي)", "يدوي (مخصص)" });
                else _cmbHwMode.Items.AddRange(new object[] { "Auto (Default)", "Custom (Manual)" });
                _cmbHwMode.SelectedIndex = hwModeIdx;

                int themeIdx = AssistSettings.ThemeModeToIndex(AssistSettings.NetThemeMode);
                _cmbTheme.Items.Clear();
                if (ar) _cmbTheme.Items.AddRange(new object[] { "شفاف (مدمج مع الشريط)", "كبسولة داكنة", "كبسولة فاتحة", "كبسولة iBOGY البرتقالية", "زجاجي شفاف هادئ", "كبسولة تيل عصرية" });
                else _cmbTheme.Items.AddRange(new object[] { "Transparent (Native)", "Dark Capsule", "Light Capsule", "iBOGY Orange Capsule", "Frosted Glass", "Cyber Teal Capsule" });
                _cmbTheme.SelectedIndex = Math.Max(0, Math.Min(5, themeIdx));

                int unitIdx = _cmbUnit.SelectedIndex < 0 ? (AssistSettings.AutoUnit ? 1 : 0) : _cmbUnit.SelectedIndex;
                _cmbUnit.Items.Clear();
                if (ar) _cmbUnit.Items.AddRange(new object[] { "ثابت (KB/s)", "تلقائي (KB/s - MB/s)" });
                else _cmbUnit.Items.AddRange(new object[] { "Fixed (KB/s)", "Auto (KB/s - MB/s)" });
                _cmbUnit.SelectedIndex = Math.Max(0, Math.Min(1, unitIdx));

                int colIdx = AssistSettings.ColorModeToIndex(AssistSettings.NetColorMode);
                _cmbColor.Items.Clear();
                if (ar) _cmbColor.Items.AddRange(new object[] { "تلقائي (تباين ذكي)", "أبيض", "أسود", "برتقالي iBOGY", "سماوي", "أخضر نعناعي", "ذهبي", "لون مخصص..." });
                else _cmbColor.Items.AddRange(new object[] { "Auto (Smart Contrast)", "White", "Black", "iBOGY Orange", "Sky Cyan", "Mint Green", "Warm Gold", "Custom..." });
                _cmbColor.SelectedIndex = Math.Max(0, Math.Min(7, colIdx));
                _pnlColorSwatch.BackColor = AssistSettings.ResolveNetTextColor(AssistSettings.IsLightTaskbar());
            }
            finally { _syncingUi = false; }

            ApplyScaledBounds();
            if (ar)
            {
                _lblCardKbTitle.TextAlign = ContentAlignment.MiddleRight;
                _lblCardNetTitle.TextAlign = ContentAlignment.MiddleRight;
                _lblCardSupTitle.TextAlign = ContentAlignment.MiddleRight;
                _lblHotkey.TextAlign = ContentAlignment.MiddleRight;
                _lblTheme.TextAlign = ContentAlignment.MiddleRight;
                _lblUnit.TextAlign = ContentAlignment.MiddleRight;
            }
            UpdateStatusUi();
            RefreshUpdateButtonUi();
            if (Visible) EnsureComboBoxesVisible();
        }

        private void EnsureComboBoxesVisible()
        {
            ComboBox[] cmbs = new ComboBox[] { _cmbHotkey, _cmbHwMode, _cmbTheme, _cmbUnit, _cmbColor, _cmbFontSize };
            for (int i = 0; i < cmbs.Length; i++)
            {
                if (cmbs[i] == null) continue;
                cmbs[i].Visible = true;
                if (IsHandleCreated && Visible) ShowWindow(cmbs[i].Handle, 5);
                cmbs[i].Invalidate();
                cmbs[i].Update();
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            EnsureComboBoxesVisible();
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
            try
            {
                if (WM_SHOW_ASSIST != 0) ChangeWindowMessageFilterEx(Handle, WM_SHOW_ASSIST, 1, IntPtr.Zero);
                if (WM_TASKBARCREATED != 0) ChangeWindowMessageFilterEx(Handle, WM_TASKBARCREATED, 1, IntPtr.Zero);
            }
            catch { }
            RegisterGlobalShortcut(_silentStart, true);
        }

        public static void BroadcastShowExisting()
        {
            try { if (WM_SHOW_ASSIST != 0) PostMessage(HWND_BROADCAST, WM_SHOW_ASSIST, IntPtr.Zero, IntPtr.Zero); } catch { }
        }

        internal void ShowStatusWindow()
        {
            _allowShow = true;
            SyncCheckStates();
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            EnsureComboBoxesVisible();
            Activate(); BringToFront(); TopMost = true; TopMost = false;
        }

        private void HideToTray(bool showBalloon)
        {
            _allowShow = false;
            Hide();
            if (showBalloon)
            {
                _tray.ShowBalloonTip(2500, "iBOGY Assist v" + AssistSettings.Version,
                    AssistSettings.ArabicUi ? ("يعمل في الخلفية — " + _shortcutLabel) : ("Running quietly in tray — " + _shortcutLabel),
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
                _chkAutoLang.Checked = AssistSettings.AutoSwitchLang; _miAutoLang.Checked = AssistSettings.AutoSwitchLang;
                _chkNetMon.Checked = AssistSettings.ShowNetMonitor; _miNetMon.Checked = AssistSettings.ShowNetMonitor;
                _chkHwMon.Checked = AssistSettings.ShowHwMonitor; _miHwMon.Checked = AssistSettings.ShowHwMonitor;
                _cmbHwMode.SelectedIndex = AssistSettings.HwCustomMode ? 1 : 0;
                _miHwAuto.Checked = !AssistSettings.HwCustomMode;
                _miHwCustom.Checked = AssistSettings.HwCustomMode;

                bool cPct = GetDisplayedMetricFlag("cpu_pct");
                bool cTmp = GetDisplayedMetricFlag("cpu_tmp");
                bool mPct = GetDisplayedMetricFlag("mem_pct");
                bool mGb  = GetDisplayedMetricFlag("mem_gb");
                bool dPct = GetDisplayedMetricFlag("disk_pct");
                bool gPct = GetDisplayedMetricFlag("gpu_pct");
                bool gTmp = GetDisplayedMetricFlag("gpu_tmp");
                _chkHwCpuPct.Checked = cPct; _miHwCpuPct.Checked = cPct;
                _chkHwCpuTmp.Checked = cTmp; _miHwCpuTmp.Checked = cTmp;
                _chkHwMemPct.Checked = mPct; _miHwMemPct.Checked = mPct;
                _chkHwMemGb.Checked  = mGb;  _miHwMemGb.Checked  = mGb;
                _chkHwDiskPct.Checked = dPct; _miHwDiskPct.Checked = dPct;
                _chkHwGpuPct.Checked = gPct; _miHwGpuPct.Checked = gPct;
                _chkHwGpuTmp.Checked = gTmp; _miHwGpuTmp.Checked = gTmp;

                _chkNetLeft.Checked = AssistSettings.NetMonitorLeft; _miNetLeft.Checked = AssistSettings.NetMonitorLeft;
                int tIdx = AssistSettings.ThemeModeToIndex(AssistSettings.NetThemeMode);
                if (_cmbTheme.SelectedIndex != tIdx) _cmbTheme.SelectedIndex = tIdx;
                for (int ti = 0; ti < _miThemes.Length; ti++) _miThemes[ti].Checked = (ti == tIdx);
                int cIdx = AssistSettings.ColorModeToIndex(AssistSettings.NetColorMode);
                if (_cmbColor.SelectedIndex != cIdx) _cmbColor.SelectedIndex = cIdx;
                for (int ci = 0; ci < _miColors.Length; ci++) _miColors[ci].Checked = (ci == cIdx);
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

            int startIdx = (AssistSettings.HotkeyIndex >= 0 && AssistSettings.HotkeyIndex < mods.Length) ? AssistSettings.HotkeyIndex : 0;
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
                AssistSettings.HotkeyIndex = chosen;
                _activeVk = vks[chosen];
                _shortcutLabel = names[chosen];
                _syncingUi = true;
                try { if (_cmbHotkey.SelectedIndex != chosen) _cmbHotkey.SelectedIndex = chosen; } finally { _syncingUi = false; }
                AssistDiagnostics.RecordEvent("Hotkey registered: " + _shortcutLabel);
            }
            else
            {
                _shortcutLabel = names[startIdx] + " (In Use!)";
                AssistDiagnostics.RecordEvent("Hotkey busy: " + names[startIdx]);
            }

            UpdateStatusUi();
            RefreshUpdateButtonUi();
            if (!silent && ok)
            {
                _tray.ShowBalloonTip(3000, "iBOGY Assist v" + AssistSettings.Version,
                    AssistSettings.ArabicUi ? ("ظلّل أي نص واضغط " + _shortcutLabel) : ("Select any text and press " + _shortcutLabel),
                    ToolTipIcon.Info);
            }
        }

        private void UpdateStatusUi()
        {
            bool ar = AssistSettings.ArabicUi;
            if (!_enabled)
            {
                _statusPill.BackColor = AssistTheme.GrayPill;
                _lblStatus.Text = ar ? "● متوقف مؤقتاً" : "● Paused";
            }
            else if (_hotkeyOk)
            {
                _statusPill.BackColor = AssistTheme.Green;
                _lblStatus.Text = ar ? ("● شغّال الآن — \u200E" + _shortcutLabel) : ("● Active — " + _shortcutLabel);
            }
            else
            {
                _statusPill.BackColor = AssistTheme.Red;
                _lblStatus.Text = ar ? "● الاختصار مستخدم — اختر غيره" : "● Hotkey Busy — Pick another";
            }

            _lblTestHint.Text = ar
                ? ("ظلّل النص فوق واضغط " + _shortcutLabel + " أو زر «جرّب».")
                : ("Select text above and press " + _shortcutLabel + " or click Try.");

            _miToggle.Checked = _enabled;
            _miToggle.Text = ar ? (_enabled ? ("مفعّل الآن (" + _shortcutLabel + ")") : "متوقف مؤقتاً") : (_enabled ? ("Enabled (" + _shortcutLabel + ")") : "Paused");
            string tip = "iBOGY Assist v" + AssistSettings.Version + " — " + (_enabled && _hotkeyOk ? _shortcutLabel : (ar ? "متوقف" : "Paused"));
            _tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        public static void CleanupLegacyStartupValue()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunRegKey, true))
                    if (k != null) k.DeleteValue(LegacyRunValueName, false);
            }
            catch { }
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
                    if (enable)
                    {
                        k.SetValue(RunValueName, "\"" + Application.ExecutablePath + "\" --silent", RegistryValueKind.String);
                        k.DeleteValue(LegacyRunValueName, false);
                    }
                    else
                    {
                        k.DeleteValue(RunValueName, false);
                    }
                }
            }
            catch { }
        }

        private void RecreateNetForm()
        {
            if (IsDisposed || Disposing) return;
            try
            {
                if (_netForm != null)
                {
                    try { _netForm.Close(); } catch { }
                    try { _netForm.Dispose(); } catch { }
                }
            }
            catch { }
            _netForm = null;

            _netForm = new TaskbarNetSpeedForm(_menu, ShowStatusWindow);
            if (AssistSettings.ShowNetMonitor)
            {
                _netForm.SetMonitorActive(true);
                _netForm.ApplyAppearance();
            }
            try { if (_tray != null) _tray.Visible = true; } catch { }
        }

        private void EnsureNetFormAlive()
        {
            if (IsDisposed || Disposing || !AssistSettings.ShowNetMonitor) return;
            IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
            if (trayWnd == IntPtr.Zero) return;

            bool broken = (_netForm == null || _netForm.IsDisposed || !_netForm.IsHandleCreated || _netForm.LastHwnd == IntPtr.Zero || !IsWindow(_netForm.LastHwnd));
            if (broken)
            {
                RecreateNetForm();
                return;
            }
            if (GetAncestor(_netForm.LastHwnd, 1) != trayWnd)
            {
                try { _netForm.RepositionOnTaskbar(); } catch { }
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (WM_TASKBARCREATED != 0 && (uint)m.Msg == WM_TASKBARCREATED)
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(new Action(RecreateNetForm));
                return;
            }
            if (WM_SHOW_ASSIST != 0 && (uint)m.Msg == WM_SHOW_ASSIST)
            {
                if (IsHandleCreated) BeginInvoke(new Action(ShowStatusWindow));
                return;
            }
            if (m.Msg == WM_DPICHANGED)
            {
                int newDpi = m.WParam.ToInt32() & 0xFFFF;
                if (newDpi >= 72 && newDpi <= 480)
                {
                    _scale = newDpi / 96.0;
                    int ih = Math.Max(18, S(20));
                    _cmbHotkey.ItemHeight = ih;
                    _cmbHwMode.ItemHeight = ih;
                    _cmbTheme.ItemHeight = ih;
                    _cmbUnit.ItemHeight = ih;
                    _cmbColor.ItemHeight = ih;
                    _cmbFontSize.ItemHeight = ih;
                    ApplyScaledBounds();
                    EnsureComboBoxesVisible();
                }
                return;
            }
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
            {
                if (_enabled && !_busy) BeginInvoke(new Action(async () => await ProcessSelectedTextSwapAsync()));
                return;
            }
            base.WndProc(ref m);
        }

        private async Task ProcessSelectedTextSwapAsync()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                IntPtr fgWnd = GetForegroundWindow();
                if (fgWnd == IntPtr.Zero) return;

                IntPtr initialFocusWnd = IntPtr.Zero;
                IntPtr initialActiveWnd = IntPtr.Zero;
                try
                {
                    GUITHREADINFO gtiPre = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
                    if (GetGUIThreadInfo(0, ref gtiPre))
                    {
                        initialFocusWnd = gtiPre.hwndFocus;
                        initialActiveWnd = gtiPre.hwndActive;
                    }
                }
                catch { }

                if (IsHandleCreated && fgWnd == Handle)
                {
                    if (_txtTest != null && !string.IsNullOrEmpty(_txtTest.Text))
                    {
                        bool hasSel = _txtTest.SelectionLength > 0;
                        string sel = hasSel ? _txtTest.SelectedText : _txtTest.Text;
                        if (!string.IsNullOrEmpty(sel))
                        {
                            bool toArLocal;
                            string convLocal = Arabic101Converter.ConvertSmart(sel, out toArLocal);
                            if (!string.Equals(convLocal, sel, StringComparison.Ordinal))
                            {
                                if (hasSel)
                                {
                                    int start = _txtTest.SelectionStart;
                                    _txtTest.SelectedText = convLocal;
                                    _txtTest.Select(start, convLocal.Length);
                                }
                                else
                                {
                                    _txtTest.Text = convLocal;
                                    _txtTest.SelectAll();
                                }
                            }
                            if (AssistSettings.AutoSwitchLang) SwitchWindowInputLanguage(Handle, toArLocal, _txtTest.Handle);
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
                    await Task.Delay(15);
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
                    await Task.Delay(15);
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
                    bool retry = false;
                    try { Clipboard.SetText(converted, TextDataFormat.UnicodeText); setOk = true; break; }
                    catch { retry = true; }
                    if (retry) await Task.Delay(25);
                }
                if (setOk) { await Task.Delay(20); SendCtrlKey(VK_V); await Task.Delay(220); }

                RestoreClipboard(hadText, backupText, backupData);
                if (AssistSettings.AutoSwitchLang && fgWnd != IntPtr.Zero)
                    SwitchWindowInputLanguage(fgWnd, toArabic, initialFocusWnd != IntPtr.Zero ? initialFocusWnd : initialActiveWnd);
            }
            catch (Exception ex) { AssistDiagnostics.RecordEvent("Swap error: " + ex.Message); }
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

        private static void AddUniqueHwnd(List<IntPtr> list, IntPtr h)
        {
            if (h != IntPtr.Zero && !list.Contains(h)) list.Add(h);
        }

        internal static void SwitchWindowInputLanguage(IntPtr fgWnd, bool wantArabic)
        {
            SwitchWindowInputLanguage(fgWnd, wantArabic, IntPtr.Zero);
        }

        internal static void SwitchWindowInputLanguage(IntPtr fgWnd, bool wantArabic, IntPtr focusHint)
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
                if (target == IntPtr.Zero) return;

                // Switch current process WinForms input language directly when acting on our own window
                try
                {
                    uint myPid = (uint)Process.GetCurrentProcess().Id;
                    uint chkPid = 0;
                    if (fgWnd != IntPtr.Zero) GetWindowThreadProcessId(fgWnd, out chkPid);
                    if (chkPid == myPid)
                    {
                        string wantIso = wantArabic ? "ar" : "en";
                        foreach (InputLanguage il in InputLanguage.InstalledInputLanguages)
                        {
                            if (string.Equals(il.Culture.TwoLetterISOLanguageName, wantIso, StringComparison.OrdinalIgnoreCase))
                            {
                                InputLanguage.CurrentInputLanguage = il;
                                break;
                            }
                        }
                    }
                }
                catch { }

                List<IntPtr> targets = new List<IntPtr>(12);
                uint fgPid = 0;
                uint fgTid = fgWnd != IntPtr.Zero ? GetWindowThreadProcessId(fgWnd, out fgPid) : 0;

                // 1. Focus hint captured before Ctrl+C / Ctrl+V
                if (focusHint != IntPtr.Zero)
                {
                    AddUniqueHwnd(targets, focusHint);
                    AddUniqueHwnd(targets, GetAncestor(focusHint, 2)); // GA_ROOT
                }

                // 2. Live GUI thread focus & active windows (global)
                try
                {
                    GUITHREADINFO gtiNow = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
                    if (GetGUIThreadInfo(0, ref gtiNow))
                    {
                        AddUniqueHwnd(targets, gtiNow.hwndFocus);
                        AddUniqueHwnd(targets, gtiNow.hwndActive);
                        if (gtiNow.hwndFocus != IntPtr.Zero) AddUniqueHwnd(targets, GetAncestor(gtiNow.hwndFocus, 2));
                    }
                }
                catch { }

                // 3. Foreground window & its focused child control
                if (fgWnd != IntPtr.Zero)
                {
                    AddUniqueHwnd(targets, fgWnd);
                    try
                    {
                        GUITHREADINFO gtiFg = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
                        if (fgTid != 0 && GetGUIThreadInfo(fgTid, ref gtiFg))
                        {
                            AddUniqueHwnd(targets, gtiFg.hwndFocus);
                            AddUniqueHwnd(targets, gtiFg.hwndActive);
                        }
                    }
                    catch { }

                    // 4. Child windows belonging to different threads (UWP CoreWindow, Win11 Notepad RichEditD2DPT)
                    try
                    {
                        EnumChildWindows(fgWnd, (ch, lp) =>
                        {
                            uint cPid = 0;
                            uint cTid = GetWindowThreadProcessId(ch, out cPid);
                            StringBuilder cls = new StringBuilder(64);
                            GetClassName(ch, cls, cls.Capacity);
                            string cn = cls.ToString();
                            if ((fgTid != 0 && cTid != fgTid) ||
                                cn.IndexOf("CoreWindow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                cn.IndexOf("RichEdit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                cn.IndexOf("Chrome_", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                AddUniqueHwnd(targets, ch);
                            }
                            return true;
                        }, IntPtr.Zero);
                    }
                    catch { }

                    // 5. Out-of-process composition-bridged WebView2 / CoreWindow (e.g. WinUI 3 WhatsApp.Root -> msedgewebview2!)
                    try
                    {
                        RECT fgRc;
                        if (GetWindowRect(fgWnd, out fgRc))
                        {
                            int fgW = fgRc.Right - fgRc.Left;
                            int fgH = fgRc.Bottom - fgRc.Top;
                            long fgArea = (long)Math.Max(1, fgW) * Math.Max(1, fgH);
                            if (fgW >= 200 && fgH >= 150)
                            {
                                EnumWindows((top, lp) =>
                                {
                                    if (top == fgWnd || !IsWindowVisible(top)) return true;
                                    StringBuilder cls = new StringBuilder(64);
                                    GetClassName(top, cls, cls.Capacity);
                                    string cn = cls.ToString();
                                    if (!cn.StartsWith("Chrome_WidgetWin_", StringComparison.OrdinalIgnoreCase) &&
                                        cn.IndexOf("CoreWindow", StringComparison.OrdinalIgnoreCase) < 0)
                                        return true;

                                    RECT rc;
                                    if (!GetWindowRect(top, out rc)) return true;
                                    int w = rc.Right - rc.Left;
                                    int h = rc.Bottom - rc.Top;
                                    if (w < 120 || h < 100) return true;
                                    int cx = rc.Left + w / 2;
                                    int cy = rc.Top + h / 2;
                                    long area = (long)w * h;
                                    if (cx >= fgRc.Left && cx <= fgRc.Right && cy >= fgRc.Top && cy <= fgRc.Bottom && area * 10 >= fgArea)
                                    {
                                        AddUniqueHwnd(targets, top);
                                        uint tPid = 0;
                                        uint tTid = GetWindowThreadProcessId(top, out tPid);
                                        try
                                        {
                                            GUITHREADINFO gtiT = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
                                            if (tTid != 0 && GetGUIThreadInfo(tTid, ref gtiT))
                                                AddUniqueHwnd(targets, gtiT.hwndFocus);
                                        }
                                        catch { }
                                    }
                                    return true;
                                }, IntPtr.Zero);
                            }
                        }
                    }
                    catch { }
                }

                for (int i = 0; i < targets.Count; i++)
                    PostMessage(targets[i], WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, target);
            }
            catch { }
        }
    }

    internal static class AssistProgram
    {
        private static Mutex _singleMutex;
        private static bool _ownsMutex = false;

        public static void ReleaseSingleInstanceMutex()
        {
            try
            {
                if (_singleMutex != null)
                {
                    if (_ownsMutex) { try { _singleMutex.ReleaseMutex(); } catch { } _ownsMutex = false; }
                    try { _singleMutex.Dispose(); } catch { }
                    _singleMutex = null;
                }
            }
            catch { }
        }

        private static void WaitForPidExit(int pid)
        {
            if (pid <= 0) return;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                    if (!p.HasExited) p.WaitForExit(8000);
            }
            catch { }
        }

        private static void CleanupTempExe(string tempPath)
        {
            if (string.IsNullOrWhiteSpace(tempPath)) return;
            try
            {
                string fullOld = Path.GetFullPath(tempPath.Trim().Trim('"'));
                string fullCur = Path.GetFullPath(Application.ExecutablePath);
                if (string.Equals(fullOld, fullCur, StringComparison.OrdinalIgnoreCase)) return;
                string fn = Path.GetFileName(fullOld) ?? "";
                if (!fn.StartsWith("iBogyAssist", StringComparison.OrdinalIgnoreCase) || (!fn.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !fn.EndsWith(".exe.old", StringComparison.OrdinalIgnoreCase))) return;
                for (int i = 0; i < 12; i++)
                {
                    if (!File.Exists(fullOld)) break;
                    try { File.Delete(fullOld); break; } catch { Thread.Sleep(250); }
                }
            }
            catch { }
        }

        internal static string GetCanonicalAssistDir()
        {
            string sysRoot = Path.GetPathRoot(Environment.SystemDirectory);
            if (string.IsNullOrWhiteSpace(sysRoot)) sysRoot = "C:\\";
            string primary = Path.Combine(sysRoot, @"iBogy\iBogyAssist");
            try
            {
                EnsureUsersModifyDir(Path.Combine(sysRoot, "iBogy"));
                EnsureUsersModifyDir(primary);
                string probe = Path.Combine(primary, ".ibogy_wtest_" + Process.GetCurrentProcess().Id);
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return primary;
            }
            catch
            {
                string fb = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"iBogy\iBogyAssist");
                try { Directory.CreateDirectory(fb); } catch { }
                return fb;
            }
        }

        internal static string GetCanonicalAssistExePath()
        {
            return Path.Combine(GetCanonicalAssistDir(), "iBogyAssist.exe");
        }

        private static void EnsureUsersModifyDir(string dir)
        {
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            try
            {
                SecurityIdentifier usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
                DirectorySecurity ds = Directory.GetAccessControl(dir);
                FileSystemAccessRule rule = new FileSystemAccessRule(
                    usersSid,
                    FileSystemRights.Modify,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow);
                ds.AddAccessRule(rule);
                Directory.SetAccessControl(dir, ds);
            }
            catch { }
        }

        private static bool TryRelocateToCanonical(string[] args, bool enableAutostart)
        {
            try
            {
                string curExe = Path.GetFullPath(Application.ExecutablePath);
                string canonDir = GetCanonicalAssistDir();
                string canonExe = Path.GetFullPath(Path.Combine(canonDir, "iBogyAssist.exe"));
                if (string.Equals(curExe, canonExe, StringComparison.OrdinalIgnoreCase)) return false;

                string curDir = Path.GetDirectoryName(curExe) ?? "";
                string canonIni = Path.Combine(canonDir, "iBogyAssist.ini");
                if (!File.Exists(canonIni))
                {
                    string srcIni = Path.Combine(curDir, "iBogyAssist.ini");
                    if (!File.Exists(srcIni)) srcIni = Path.Combine(curDir, "iBogyKeyFix.ini");
                    if (File.Exists(srcIni))
                    {
                        try { File.Copy(srcIni, canonIni, false); } catch { }
                    }
                }

                bool needCopy = !File.Exists(canonExe);
                if (!needCopy)
                {
                    string myVer = "";
                    string caVer = "";
                    try { myVer = FileVersionInfo.GetVersionInfo(curExe).FileVersion ?? ""; } catch { }
                    try { caVer = FileVersionInfo.GetVersionInfo(canonExe).FileVersion ?? ""; } catch { }
                    if (AssistDiagnostics.IsVersionNewer(myVer, caVer))
                        needCopy = true;
                    else if (!AssistDiagnostics.IsVersionNewer(caVer, myVer))
                    {
                        string mySha = AssistDiagnostics.ComputeFileSha256(curExe);
                        string caSha = AssistDiagnostics.ComputeFileSha256(canonExe);
                        if (!string.IsNullOrEmpty(mySha) && !string.Equals(mySha, caSha, StringComparison.OrdinalIgnoreCase))
                        {
                            if (File.GetLastWriteTimeUtc(curExe) >= File.GetLastWriteTimeUtc(canonExe))
                                needCopy = true;
                        }
                    }
                }

                // Ask any existing instance to exit gracefully via named EventWaitHandle (zero OpenProcess(PROCESS_VM_READ) or Kill!)
                string oldTrashPath = "";
                if (needCopy)
                {
                    try
                    {
                        using (EventWaitHandle exitEvt = EventWaitHandle.OpenExisting(@"Local\iBogyAssist_Exit_v41"))
                        {
                            exitEvt.Set();
                        }
                        Thread.Sleep(600);
                    }
                    catch { }

                    bool copied = false;
                    for (int attempt = 0; attempt < 6; attempt++)
                    {
                        try
                        {
                            File.Copy(curExe, canonExe, true);
                            copied = true;
                            break;
                        }
                        catch { Thread.Sleep(250); }
                    }
                    // Legacy pre-v4.2.6 transition fallback: NTFS allows renaming a running EXE!
                    if (!copied && File.Exists(canonExe))
                    {
                        try
                        {
                            oldTrashPath = canonExe + ".old";
                            if (File.Exists(oldTrashPath)) { try { File.Delete(oldTrashPath); } catch { } }
                            File.Move(canonExe, oldTrashPath);
                            File.Copy(curExe, canonExe, true);
                            copied = true;
                        }
                        catch { oldTrashPath = ""; }
                    }
                    if (!copied && !File.Exists(canonExe)) return false;
                }

                if (enableAutostart || AssistTrayWindow.IsStartupEnabled())
                {
                    try
                    {
                        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                        {
                            if (k != null)
                            {
                                k.SetValue("iBogyAssist", "\"" + canonExe + "\" --silent", RegistryValueKind.String);
                                k.DeleteValue("iBogyKeyFix", false);
                            }
                        }
                    }
                    catch { }
                }

                StringBuilder fwd = new StringBuilder();
                if (args != null)
                {
                    foreach (string a in args)
                    {
                        if (string.IsNullOrWhiteSpace(a)) continue;
                        if (a.IndexOf(' ') >= 0 && !a.StartsWith("\"")) fwd.Append("\"" + a + "\" ");
                        else fwd.Append(a + " ");
                    }
                }
                if (!string.IsNullOrEmpty(oldTrashPath))
                    fwd.Append("--cleanup-temp \"" + oldTrashPath + "\" ");
                fwd.Append("--no-relocate");
                Process.Start(new ProcessStartInfo(canonExe, fwd.ToString().Trim()) { UseShellExecute = true });
                return true;
            }
            catch { return false; }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            bool silent = false, enableAutostart = false, selfTest = false, noRelocate = false;
            string applyTarget = "", cleanupTemp = "";
            int waitPid = 0;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i] ?? "";
                    if (string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase)) silent = true;
                    else if (string.Equals(a, "--autostart-on", StringComparison.OrdinalIgnoreCase)) enableAutostart = true;
                    else if (string.Equals(a, "--autostart-off", StringComparison.OrdinalIgnoreCase)) { AssistTrayWindow.SetStartupEnabled(false); return 0; }
                    else if (string.Equals(a, "--self-test", StringComparison.OrdinalIgnoreCase)) selfTest = true;
                    else if (string.Equals(a, "--no-relocate", StringComparison.OrdinalIgnoreCase)) noRelocate = true;
                    else if (string.Equals(a, "--apply-update", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) applyTarget = args[++i];
                    else if (string.Equals(a, "--cleanup-temp", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) cleanupTemp = args[++i];
                    else if (string.Equals(a, "--wait-pid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) { int wp; if (int.TryParse(args[++i], out wp)) waitPid = wp; }
                }
            }
            if (selfTest) return RunSelfTests();

            // Pure-C# self-updater helper mode (replaces target EXE & relaunches cleanly without batch scripts)
            if (!string.IsNullOrWhiteSpace(applyTarget))
            {
                WaitForPidExit(waitPid);
                string srcExe = Application.ExecutablePath;
                bool copied = false;
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    try
                    {
                        File.Copy(srcExe, applyTarget, true);
                        copied = true;
                        break;
                    }
                    catch { Thread.Sleep(250); }
                }
                if (copied)
                {
                    int helperPid = Process.GetCurrentProcess().Id;
                    string nextArgs = "--wait-pid " + helperPid + " --cleanup-temp \"" + srcExe + "\"" + (silent ? " --silent" : "");
                    try { Process.Start(new ProcessStartInfo(applyTarget, nextArgs) { UseShellExecute = true }); } catch { }
                    return 0;
                }
                return 1;
            }

            if (!string.IsNullOrWhiteSpace(cleanupTemp))
            {
                WaitForPidExit(waitPid);
                CleanupTempExe(cleanupTemp);
            }
            try
            {
                string staleOld = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath) ?? "", "iBogyAssist.exe.old");
                if (File.Exists(staleOld)) CleanupTempExe(staleOld);
            }
            catch { }

            // Always relocate to fixed canonical path (C:\iBogy\iBogyAssist\iBogyAssist.exe) so USB/Desktop runs share settings & startup!
            if (!noRelocate && TryRelocateToCanonical(args, enableAutostart))
                return 0;

            bool isFirstRun;
            AssistSettings.Load(out isFirstRun);
            if (enableAutostart) AssistTrayWindow.SetStartupEnabled(true);

            bool createdNew = false;
            int tries = (noRelocate || !string.IsNullOrWhiteSpace(cleanupTemp)) ? 16 : 2;
            for (int t = 0; t < tries; t++)
            {
                bool isNew = false;
                Mutex m = new Mutex(true, @"Local\iBogyAssist_SingleInstance_v41", out isNew);
                if (isNew) { _singleMutex = m; _ownsMutex = true; createdNew = true; break; }
                try { m.Dispose(); } catch { }
                if (t + 1 < tries) Thread.Sleep(250);
            }

            EventWaitHandle wakeEvt = null;
            EventWaitHandle exitEvt = null;
            try
            {
                wakeEvt = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\iBogyAssist_WakeEvent_v41");
                exitEvt = new EventWaitHandle(false, EventResetMode.ManualReset, @"Local\iBogyAssist_Exit_v41");
            }
            catch { }

            if (!createdNew)
            {
                if (!silent)
                {
                    try { if (wakeEvt != null) wakeEvt.Set(); } catch { }
                    AssistTrayWindow.BroadcastShowExisting();
                }
                try { if (wakeEvt != null) wakeEvt.Dispose(); } catch { }
                try { if (exitEvt != null) exitEvt.Dispose(); } catch { }
                return 0;
            }

            try { if (exitEvt != null) exitEvt.Reset(); } catch { }

            RegisteredWaitHandle rwh = null;
            RegisteredWaitHandle rwhExit = null;
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

                Application.ThreadException += (s, e) =>
                {
                    string err = e.Exception != null ? e.Exception.ToString() : "Unknown UI error";
                    AssistDiagnostics.RecordEvent("UI Crash: " + (e.Exception != null ? e.Exception.Message : "Unknown"));
                    try
                    {
                        using (AssistReportDialog dlg = new AssistReportDialog("CRASH", err, AssistSettings.ArabicUi))
                            dlg.ShowDialog();
                    }
                    catch { }
                };

                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    Exception ex = e.ExceptionObject as Exception;
                    string err = ex != null ? ex.ToString() : Convert.ToString(e.ExceptionObject);
                    AssistDiagnostics.RecordEvent("Domain Crash: " + (ex != null ? ex.Message : "Unknown"));
                    try
                    {
                        using (AssistReportDialog dlg = new AssistReportDialog("CRASH", err, AssistSettings.ArabicUi))
                            dlg.ShowDialog();
                    }
                    catch { }
                };

                AssistTrayWindow mainWin = new AssistTrayWindow(silent, isFirstRun);
                if (wakeEvt != null)
                {
                    rwh = ThreadPool.RegisterWaitForSingleObject(wakeEvt, (st, timedOut) =>
                    {
                        try
                        {
                            if (!timedOut && mainWin != null && !mainWin.IsDisposed && mainWin.IsHandleCreated)
                                mainWin.BeginInvoke(new Action(mainWin.ShowStatusWindow));
                        }
                        catch { }
                    }, null, -1, false);
                }
                if (exitEvt != null)
                {
                    rwhExit = ThreadPool.RegisterWaitForSingleObject(exitEvt, (st, timedOut) =>
                    {
                        try
                        {
                            if (!timedOut && mainWin != null && !mainWin.IsDisposed && mainWin.IsHandleCreated)
                                mainWin.BeginInvoke(new Action(() =>
                                {
                                    ReleaseSingleInstanceMutex();
                                    Application.Exit();
                                }));
                        }
                        catch { }
                    }, null, -1, true);
                }
                Application.Run(mainWin);
                return 0;
            }
            finally
            {
                try { if (rwh != null) rwh.Unregister(null); } catch { }
                try { if (rwhExit != null) rwhExit.Unregister(null); } catch { }
                try { if (wakeEvt != null) wakeEvt.Dispose(); } catch { }
                try { if (exitEvt != null) exitEvt.Dispose(); } catch { }
                ReleaseSingleInstanceMutex();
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
                { "0",       "false", "0.00 KB/s" },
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
            // Hardware custom metric column pairing tests (even, odd, disk %)
            HardwareSnapshot snap = new HardwareSnapshot { CpuPercent = 18, CpuTempC = 52, MemPercent = 64, MemUsedGb = 10.2, DiskPercent = 47, GpuPercent = 12, GpuTempC = 44 };
            var colsEven = TaskbarNetSpeedForm.BuildMetricColumns(snap, true, true, true, false, false, true, false, true, false);
            if (colsEven.Count != 2 || colsEven[0].ValTop != "18 %" || colsEven[0].ValBot != "52 °C" || colsEven[1].ValTop != "64 %" || colsEven[1].LabelBot != "DSK: " || colsEven[1].ValBot != "47 %")
            { Console.WriteLine("FAIL [hw_even]"); failed++; }
            else Console.WriteLine("PASS [hw_even]: 2 cols (CPU/Temp + MEM/DSK 47%)");

            var colsOdd = TaskbarNetSpeedForm.BuildMetricColumns(snap, true, false, true, false, false, false, false, false, false);
            if (colsOdd.Count != 1 || colsOdd[0].LabelTop != "CPU: " || colsOdd[0].ValTop != "52 °C" || !string.IsNullOrEmpty(colsOdd[0].LabelBot))
            { Console.WriteLine("FAIL [hw_odd]"); failed++; }
            else Console.WriteLine("PASS [hw_odd]: 1 centered item (CPU 52 °C)");

            var colsAuto = TaskbarNetSpeedForm.BuildMetricColumns(snap, false, false, false, false, false, false, false, false, false);
            if (colsAuto.Count != 2)
            { Console.WriteLine("FAIL [hw_auto_igpu]"); failed++; }
            else Console.WriteLine("PASS [hw_auto_igpu]: 2 cols (CPU + MEM/RAM)");

            // Brand-orange alert tests (>85 C CPU/GPU & sustained Disk 100%)
            HardwareSnapshot hot = new HardwareSnapshot { CpuPercent = 92, CpuTempC = 86, MemPercent = 70, MemUsedGb = 11.1, DiskPercent = 100, GpuPercent = 98, GpuTempC = 91 };
            var colsNoAlert = TaskbarNetSpeedForm.BuildMetricColumns(
                new HardwareSnapshot { CpuTempC = 85, GpuTempC = 85, DiskPercent = 100 },
                true, false, true, false, true, false, false, true, true, false);
            if (colsNoAlert[0].AlertBot || colsNoAlert[1].AlertTop || colsNoAlert[1].AlertBot)
            { Console.WriteLine("FAIL [alert_threshold]"); failed++; }
            else Console.WriteLine("PASS [alert_threshold]: 85 C and transient 100% disk stay normal");

            var colsAlert = TaskbarNetSpeedForm.BuildMetricColumns(hot, true, false, true, false, true, false, false, true, true, true);
            if (!colsAlert[0].AlertTop || !colsAlert[0].AlertBot || !colsAlert[1].AlertTop)
            { Console.WriteLine("FAIL [alert_active]"); failed++; }
            else Console.WriteLine("PASS [alert_active]: >85 C CPU/GPU and sustained 100% disk highlight #FF6600");

            // Anti-downgrade version check test
            if (AssistDiagnostics.IsVersionNewer("v4.1.6", "4.2.1") || !AssistDiagnostics.IsVersionNewer("v4.2.1", "4.1.6") || AssistDiagnostics.IsVersionNewer("v4.2.1", "4.2.1"))
            { Console.WriteLine("FAIL [anti_downgrade]"); failed++; }
            else Console.WriteLine("PASS [anti_downgrade]: v4.1.6 is NOT newer than 4.2.1");

            // 6 Themes & 8 Color modes round-trip + contrast check
            bool tcOk = true;
            for (int ti = 0; ti < 6; ti++)
                if (AssistSettings.ThemeModeToIndex(AssistSettings.IndexToThemeMode(ti)) != ti) tcOk = false;
            for (int ci = 0; ci < 8; ci++)
                if (AssistSettings.ColorModeToIndex(AssistSettings.IndexToColorMode(ci)) != ci) tcOk = false;
            AssistSettings.NetColorMode = "auto";
            AssistSettings.NetThemeMode = "light_pill";
            if (AssistSettings.ResolveNetTextColor(false).R > 60) tcOk = false;
            AssistSettings.NetThemeMode = "dark_pill";
            if (AssistSettings.ResolveNetTextColor(true).R < 200) tcOk = false;
            AssistSettings.NetColorMode = "cyan";
            if (AssistSettings.ResolveNetTextColor(false) != Color.FromArgb(56, 189, 248)) tcOk = false;
            AssistSettings.NetColorMode = "green";
            if (AssistSettings.ResolveNetTextColor(false) != Color.FromArgb(74, 222, 128)) tcOk = false;
            AssistSettings.NetColorMode = "gold";
            if (AssistSettings.ResolveNetTextColor(false) != Color.FromArgb(250, 204, 21)) tcOk = false;
            if (!tcOk) { Console.WriteLine("FAIL [themes_colors]"); failed++; }
            else Console.WriteLine("PASS [themes_colors]: 6 themes & 8 colors verified with smart contrast");

            // Canonical install path & TaskbarCreated broadcast registration check
            string cPath = GetCanonicalAssistExePath();
            bool canonOk = !string.IsNullOrWhiteSpace(cPath)
                && Path.IsPathRooted(cPath)
                && cPath.EndsWith(@"iBogy\iBogyAssist\iBogyAssist.exe", StringComparison.OrdinalIgnoreCase)
                && AssistTrayWindow.WM_TASKBARCREATED != 0;
            if (!canonOk) { Console.WriteLine("FAIL [canonical_taskbar]: path=" + cPath + " msg=" + AssistTrayWindow.WM_TASKBARCREATED); failed++; }
            else Console.WriteLine("PASS [canonical_taskbar]: '" + cPath + "' + TaskbarCreated=0x" + AssistTrayWindow.WM_TASKBARCREATED.ToString("X"));

            // Shared privacy sanitizer & fail-closed SHA-256 self-tests
            string privSample = @"C:\Users\Mostafa Salem\Desktop\x.log | /servicetag/ABC1234/drivers | SSID: SalemPhone WiFi | 01012345678 | 192.168.1.44 | 8.8.8.8 | 12.13.12.3";
            string privOut = SharedPrivacy.SanitizeLogText(privSample);
            bool privOk = !privOut.Contains("Mostafa Salem")
                && !privOut.Contains("ABC1234")
                && !privOut.Contains("SalemPhone")
                && !privOut.Contains("01012345678")
                && !privOut.Contains("192.168.1.44")
                && privOut.Contains("8.8.8.8")
                && privOut.Contains("12.13.12.3");
            if (!privOk) { Console.WriteLine("FAIL [privacy_sanitize]: " + privOut); failed++; }
            else Console.WriteLine("PASS [privacy_sanitize]: PII masked, DNS/version preserved");

            bool failClosedOk = !AssistDiagnostics.DownloadVerifiedUpdateAsync("https://127.0.0.1:1/nope.exe", "", Path.Combine(Path.GetTempPath(), "ibogy_fc_test.exe")).GetAwaiter().GetResult();
            if (!failClosedOk) { Console.WriteLine("FAIL [update_fail_closed]"); failed++; }
            else Console.WriteLine("PASS [update_fail_closed]: empty SHA-256 rejected");

            return failed == 0 ? 0 : 1;
        }
    }
}
