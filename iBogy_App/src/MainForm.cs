using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace iBogy
{
    public class MainForm : Form
    {
        // Brand Orange Palette (Official iBOGY #FF6600)
        private readonly Color cOrange     = Color.FromArgb(255, 102, 0);
        private readonly Color cOrangeDeep = Color.FromArgb(220, 82, 0);
        private readonly Color cGreen      = Color.FromArgb(24, 142, 82);
        private readonly Color cRed        = Color.FromArgb(190, 52, 52);
        private readonly Color cTeal       = Color.FromArgb(18, 128, 140);
        private readonly Color cPurple     = Color.FromArgb(106, 72, 186);

        private bool _darkMode = false;
        private bool _arabicMode = false; // Default English; auto-switches to Arabic if Windows Display Language is Arabic!
        private Image _logoLight, _logoDark, _bgLight, _bgDark;

        // Current Theme Colors
        private Color _cBg, _cHeader, _cCard, _cBorder, _cText, _cMuted, _cLogBg, _cSlateBtn;

        private readonly string _appDir;
        private readonly AppConfig _config;
        private readonly SystemProfile _profile;
        private readonly AppLogger _logger;
        private readonly bool _resumeMobileDrivers;
        private readonly string _updatedFromVersion;
        private readonly ToolTip _tip;
        private bool _running = false;
        private bool _checkingUpdate = false;
        private bool _exitingForSelfUpdate = false;
        private bool _exitDonatePromptShown = false;
        private UpdateCheckResult _latestUpdateInfo;

        private Panel _pnlHeader, _pnlTabs, _pnlTabWin, _pnlTabManual, _pnlTabMobile, _pnlPresets, _pnlOpt;
        private Button _btnTabWin, _btnTabManual, _btnTabMobile;
        private int _activeTab = 0;
        private bool _mobileTechConfirmed = false;
        private bool _skipWinUpdateOnRun = false;
        private bool _wallpaperPromptedThisSession = false;

        // Tab 2 (Mobile Tech Hub) live status controls
        private Panel _pnlSigBanner;
        private Color _sigAccentColor;
        private Label _lblSigTitle, _lblSigDetail, _lblMobDrvSource, _lblFwLiveStatus;
        private Button _btnRefreshSig;
        private SystemTasks.DriverSigStatus _lastSigStatus;

        private PictureBox _picLogo;
        private Label _lblTagline, _lblOs, _lblLiveState, _lblPresetsTitle, _lblDetected, _lblStatus, _lblPercent, _lblFooter, _lblF7Path;
        private Button _btnLang, _btnTheme, _btnUpdate, _btnDonate, _btnStart, _btnExit, _btnBetaInfo;
        private bool _bgDownloadingUpdate = false;
        private int _bgUpdatePct = 0;
        private string _readyUpdateExePath = "";
        private Button _btnPresetFull, _btnPresetApps, _btnPresetLtsc, _btnVirusRescue, _btnOpenLogTop, _btnUploadTop;
        private ProgressBar _progressBar;
        private RichTextBox _logBox;

        // Cached reusable tab fonts (eliminates GDI Font leaks on tab/theme/language clicks)
        private readonly Font _fTabActive   = new Font("Segoe UI Semibold", 9.2f, FontStyle.Bold);
        private readonly Font _fTabInactive = new Font("Segoe UI Semibold", 8.8f, FontStyle.Regular);

        private readonly List<Panel> _cards = new List<Panel>();
        private readonly List<Label> _cardTitles = new List<Label>();
        private readonly List<Label> _mutedLabels = new List<Label>();
        private readonly List<Control> _textControls = new List<Control>();
        private readonly List<Button> _slateButtons = new List<Button>();

        private class LangCardMeta
        {
            public Panel Card;
            public Label Title;
            public Button InfoBtn;
            public string EnTitle, ArTitle, EnHelp, ArHelp;
        }

        private class LangCtrlMeta
        {
            public Control Ctrl;
            public Panel ParentCard;
            public string EnText, ArText, EnTip, ArTip;
            public int Indent;
            public bool IsBetaCheck;
            public bool IsCardOption;
            public bool IsMultiline;
        }

        private readonly List<LangCardMeta> _langCards = new List<LangCardMeta>();
        private readonly List<LangCtrlMeta> _langCtrls = new List<LangCtrlMeta>();

        private RadioButton _rbWUOn, _rbWUOff;
        private RadioButton _rbWifi, _rbLan, _rbBoth;

        private CheckBox _chkEgypt, _chkSysLocale, _chkArabicKb, _chkKeyFix;
        private CheckBox _chkSvcFix, _chkRepair, _chkClean, _chkIPv6, _chkNet, _chkTweaks, _chkClassicStart, _chkOldVolMixer, _chkRenameC;
        private CheckBox _chkDebloat;
        private CheckBox _chkInstall, _chkOnline, _chkWinget, _chkOemDrivers, _chkDevTools, _chkBetaUpload;
        private string _autoLocalDir;
        private int _cachedDrvFileCount = -1;
        private int _cachedLocalPkgCount = -1;
        private string _lastStatusEn = "Ready.";
        private string _lastStatusAr = "البرنامج جاهز للتشغيل.";

        public MainForm(string appDir, AppConfig config, SystemProfile profile, AppLogger logger)
            : this(appDir, config, profile, logger, false, "")
        {
        }

        public MainForm(string appDir, AppConfig config, SystemProfile profile, AppLogger logger, bool resumeMobileDrivers)
            : this(appDir, config, profile, logger, resumeMobileDrivers, "")
        {
        }

        public MainForm(string appDir, AppConfig config, SystemProfile profile, AppLogger logger, bool resumeMobileDrivers, string updatedFromVersion)
        {
            _appDir = appDir;
            _config = config;
            _profile = profile;
            _logger = logger;
            _resumeMobileDrivers = resumeMobileDrivers;
            _updatedFromVersion = updatedFromVersion ?? "";
            _sigAccentColor = cOrange;

            _tip = new ToolTip();
            _tip.AutoPopDelay = 15000;
            _tip.InitialDelay = 180;
            _tip.ReshowDelay = 80;
            _tip.ShowAlways = true;
            _tip.ToolTipIcon = ToolTipIcon.Info;

            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            LoadEmbeddedBrandAssets();
            _darkMode = DetectWindowsDarkMode();
            _arabicMode = DetectWindowsArabicDisplayLanguage();
            BuildUi();
            ApplyTheme(_darkMode);
            ApplyLanguage(_arabicMode);
            if (_resumeMobileDrivers) _mobileTechConfirmed = true;
            SwitchTab(_resumeMobileDrivers ? 2 : 0);
            WireLogger();
            Load += MainForm_Load;
            FormClosing += MainForm_FormClosing;
        }

        private string T(string en, string ar)
        {
            return _arabicMode ? ar : en;
        }

        private void SetBilingualStatus(string en, string ar)
        {
            _lastStatusEn = en ?? "";
            _lastStatusAr = ar ?? "";
            _logger.SetStatus(_arabicMode ? _lastStatusAr : _lastStatusEn);
        }

        private DialogResult ShowMsg(string enBody, string arBody, string enTitle, string arTitle, MessageBoxButtons btns, MessageBoxIcon icon)
        {
            if (_arabicMode)
                return MessageBox.Show(arBody, arTitle, btns, icon, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            return MessageBox.Show(enBody, enTitle, btns, icon);
        }

        private static bool DetectWindowsDarkMode()
        {
            try
            {
                object v = NativeHelpers.GetRegValue(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme");
                if (v != null) return Convert.ToInt32(v) == 0;
                object sys = NativeHelpers.GetRegValue(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme");
                if (sys != null) return Convert.ToInt32(sys) == 0;
            }
            catch { }
            return false;
        }

        public static bool DetectWindowsArabicDisplayLanguage()
        {
            // Default = English (false). Automatically opens in Arabic ONLY when Windows Display Language is Arabic!
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", false))
                {
                    if (rk != null)
                    {
                        string[] langs = rk.GetValue("PreferredUILanguages") as string[];
                        if (langs != null && langs.Length > 0 && !string.IsNullOrWhiteSpace(langs[0]))
                            return langs[0].Trim().StartsWith("ar", StringComparison.OrdinalIgnoreCase);
                    }
                }
            }
            catch { }
            try
            {
                string uiLang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                if (!string.IsNullOrEmpty(uiLang))
                    return uiLang.Equals("ar", StringComparison.OrdinalIgnoreCase);
            }
            catch { }
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (_tip != null) _tip.Dispose(); } catch { }
                try { if (_logoLight != null) _logoLight.Dispose(); } catch { }
                try { if (_logoDark != null) _logoDark.Dispose(); } catch { }
                try { if (_bgLight != null) _bgLight.Dispose(); } catch { }
                try { if (_bgDark != null) _bgDark.Dispose(); } catch { }
                try { if (_fTabActive != null) _fTabActive.Dispose(); } catch { }
                try { if (_fTabInactive != null) _fTabInactive.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        private Image LoadResImage(string resName)
        {
            try
            {
                using (Stream st = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
                {
                    if (st != null)
                    {
                        using (Image tmp = Image.FromStream(st))
                            return new Bitmap(tmp);
                    }
                }
            }
            catch { }
            return null;
        }

        private void LoadEmbeddedBrandAssets()
        {
            _logoLight = LoadResImage("logo_light.png");
            _logoDark  = LoadResImage("logo_dark.png");
            _bgLight   = LoadResImage("bg_light.png");
            _bgDark    = LoadResImage("bg_dark.png");
        }

        private void WireLogger()
        {
            _logger.OnLogLine += (line, level) =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                try { BeginInvoke(new Action(() => AppendLogUi(line, level))); } catch { }
            };
            _logger.OnStatusChanged += (txt) =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (_lblStatus != null && !_lblStatus.IsDisposed)
                        {
                            bool isAr = ContainsArabic(txt);
                            _lblStatus.RightToLeft = isAr ? RightToLeft.Yes : RightToLeft.No;
                            _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
                            _lblStatus.Text = txt;
                        }
                    }));
                }
                catch { }
            };
            _logger.OnProgressChanged += (pct) =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (_progressBar != null && !_progressBar.IsDisposed) _progressBar.Value = Math.Max(0, Math.Min(100, pct));
                        if (_lblPercent != null && !_lblPercent.IsDisposed) _lblPercent.Text = pct + "%";
                    }));
                }
                catch { }
            };
        }

        private static string ToArabicDigits(int n)
        {
            string s = n.ToString();
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= '0' && c <= '9') sb.Append((char)('\u0660' + (c - '0')));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private static bool ContainsArabic(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= '\u0600' && c <= '\u06FF') return true;
            }
            return false;
        }

        private void AppendLogUi(string line, string level)
        {
            if (_logBox == null || _logBox.IsDisposed) return;
            Color col = _darkMode ? Color.FromArgb(205, 212, 224) : Color.FromArgb(42, 47, 58);
            if (level == "OK") col = _darkMode ? Color.FromArgb(80, 225, 135) : Color.FromArgb(16, 128, 68);
            else if (level == "WARN") col = _darkMode ? Color.FromArgb(255, 195, 70) : Color.FromArgb(196, 108, 0);
            else if (level == "ERROR") col = _darkMode ? Color.FromArgb(255, 100, 100) : Color.FromArgb(195, 35, 35);
            else if (level == "STEP") col = cOrange;
            try
            {
                _logBox.SelectionStart = _logBox.TextLength;
                _logBox.SelectionLength = 0;
                _logBox.SelectionColor = col;
                _logBox.AppendText(line + "\r\n");
                _logBox.SelectionColor = _logBox.ForeColor;
                _logBox.ScrollToCaret();
            }
            catch { }
        }

        private async void MainForm_Load(object sender, EventArgs e)
        {
            string thName = _darkMode ? "Dark Mode (Auto)" : "Light Mode (Auto)";
            string langName = _arabicMode ? "Arabic (Auto from Windows Display)" : "English (Default / Windows Display)";
            _logger.Info(string.Format("iBOGY {0} ({1}) ready on {2} (Build {3}) | Theme: {4} | UI: {5}", AppConfig.Version, AppConfig.Brand, _profile.OSTag, _profile.OSBuild, thName, langName));
            if (!string.IsNullOrWhiteSpace(_updatedFromVersion))
                _logger.Ok(string.Format("Successfully self-updated iBOGY from v{0} to v{1}!", _updatedFromVersion, AppConfig.Version));

            await RefreshDetectedCountsAsync(true);

            if (_resumeMobileDrivers)
            {
                _mobileTechConfirmed = true;
                _logger.Step("Auto-Resumed after Driver Signature reboot — clearing one-time scheduled task...");
                await Task.Run(() => SystemTasks.ClearOneTimeMobileResumeTaskAsync(_logger));
                SwitchTab(2);
            }

            // Start GitHub update probe immediately in parallel with local hardware scan (zero startup delay; offline stays 100% usable!)
            Task<UpdateCheckResult> startupUpdateTask = !_resumeMobileDrivers
                ? UpdateService.CheckForUpdateAsync(_config, _logger)
                : null;

            // Don't lock out tabs/language/closing during passive startup diagnostics — only keep START disabled briefly
            _btnStart.Enabled = false;
            try
            {
                SetBilingualStatus("Scanning PC hardware and Windows integrity...", "جاري فحص مواصفات الجهاز وحالة النظام...");
                await DiagnosticsService.CollectAndWriteProfileAsync(_profile, _logger);
                if (!string.IsNullOrEmpty(_profile.DiagSummaryLine))
                    _logger.Info(_profile.DiagSummaryLine);

                if (_lblOs != null && !_lblOs.IsDisposed)
                {
                    _lblOs.Text = _arabicMode
                        ? string.Format("{0}  |  مدير النظام", _profile.IsWin11 ? "ويندوز ١١" : "ويندوز ١٠")
                        : string.Format("{0} (Build {1}) | Admin", _profile.OSTag, _profile.OSBuild);
                }

                if (_profile.IsLTSC)
                {
                    _chkSvcFix.Checked = true;
                    _logger.Warn("Light / Enterprise Windows detected: Fix Stopped Services enabled automatically.");
                }
                if (_profile.IsLowSpec)
                    _logger.Info("Low-spec hardware detected: Apps Only or Fix Lite Windows preset recommended.");

                string nfxState = DiagnosticsService.GetNetFx3State();
                if (nfxState == "Enabled")
                {
                    _logger.Ok(".NET Framework 3.5 (NetFx3) is already enabled.");
                }
                else
                {
                    _logger.Warn(".NET Framework 3.5 (NetFx3) is NOT enabled — will enable automatically right now!");
                }

                // Note: Driver Signature check (bcdedit.exe) is deferred until Tab 2 is opened to keep startup zero-child-process!

                if (!_profile.IsActivated)
                    _logger.Warn("Windows activation status: Not Activated (use 'Windows Activation' button anytime to view genuine license options).");

                SetBilingualStatus("Ready.", "البرنامج جاهز للتشغيل.");
                _logger.Ok("iBOGY ready! Antivirus stays ON safely.");
            }
            finally
            {
                UpdateLiveBadge();
                if (!_running && _btnStart != null && !_btnStart.IsDisposed)
                    _btnStart.Enabled = true;
            }

            // Step 0 on startup: auto-enable .NET Framework 3.5 immediately if missing (0 child processes when already enabled!)
            if (DiagnosticsService.GetNetFx3State() != "Enabled" && !IsDisposed)
            {
                await Task.Delay(900);
                if (!IsDisposed && !_running)
                {
                    SetUiBusy(true);
                    try
                    {
                        SetBilingualStatus("Enabling .NET Framework 3.5 automatically (first-time setup)...", "جاري تفعيل .NET Framework 3.5 تلقائياً الآن...");
                        await Task.Run(() => SystemTasks.ConfirmNetFx3Async(_logger, _appDir));
                        SetBilingualStatus("Ready.", "البرنامج جاهز للتشغيل.");
                    }
                    finally
                    {
                        SetUiBusy(false);
                    }
                }
            }

            // Telegram / Antigravity-style background update check & silent SHA-256 download (never blocks user!)
            if (startupUpdateTask != null)
            {
                try
                {
                    UpdateCheckResult upRes = await startupUpdateTask;
                    if (!IsDisposed && upRes != null && upRes.Success)
                    {
                        _latestUpdateInfo = upRes;
                        UpdateUpdateButtonStyle();
                        if (upRes.IsUpdateAvailable)
                        {
                            StartBackgroundUpdateDownload(upRes);
                        }
                    }
                }
                catch { }
            }

            // If resumed automatically after Disable Driver Signature reboot -> prompt to install Mobile Tech Drivers immediately!
            if (_resumeMobileDrivers)
            {
                bool sigOff = (_lastSigStatus != null && _lastSigStatus.IsDisabledActive);
                DialogResult goDrv = ShowMsg(
                    sigOff
                        ? "Welcome back! Driver Signature Enforcement is now DISABLED and ready.\r\n\r\nStart installing all Mobile Software Drivers now?"
                        : "Welcome back! Driver Signature Enforcement still appears enabled (if Secure Boot is ON, make sure you pressed key 7 on Startup Settings).\r\n\r\nDo you still want to start installing Mobile Software Drivers now?",
                    sigOff
                        ? "أهلاً بعودتك! تم تعطيل التحقق من توقيع التعريفات بنجاح والجهاز جاهز الآن.\r\n\r\nهل نبدأ تثبيت جميع تعريفات صيانة الموبايل الآن؟"
                        : "أهلاً بعودتك! يبدو أن توقيع التعريفات ما زال مفعّلاً (لو الإقلاع الآمن مفعّل تأكد من الضغط على الرقم ٧ في قائمة الإقلاع).\r\n\r\nهل ترغب في المتابعة وتثبيت تعريفات صيانة الموبايل الآن؟",
                    "Auto-Resume Mobile Tech Drivers",
                    "استكمال تثبيت تعريفات صيانة الموبايل",
                    MessageBoxButtons.YesNo,
                    sigOff ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                if (goDrv == DialogResult.Yes)
                {
                    string drvDir = GetDriversDir();
                    await RunManualAsync("Install Android & Mobile Tech Drivers", () => SystemTasks.InstallMobileDriversFolderAsync(drvDir, _config.MobileDriversPackUrl, _config.MobileDriversEftPackUrl, _config.MobileDriversFolderUrl, _logger));
                }
            }
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (_running)
            {
                e.Cancel = true;
                ShowMsg(
                    "A task is currently running. Please wait until it finishes.",
                    "توجد عملية قيد التنفيذ حالياً، برجاء الانتظار حتى تنتهي.",
                    "iBOGY", "تنبيه", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Show optional Support/Donate window for 5 seconds on normal user close (pauses automatically while mouse is inside window!)
            if (!_exitingForSelfUpdate && !_exitDonatePromptShown
                && e.CloseReason != CloseReason.WindowsShutDown && e.CloseReason != CloseReason.TaskManagerClosing)
            {
                _exitDonatePromptShown = true;
                try
                {
                    using (DonateDialog ddlg = new DonateDialog(_config, Icon, _darkMode, _arabicMode, 5))
                        ddlg.ShowDialog(this);
                }
                catch { }
            }
        }

        public void SwitchTab(int tabIndex)
        {
            if (tabIndex < 0 || tabIndex > 2) tabIndex = 0;
            _activeTab = tabIndex;
            if (_pnlTabWin != null) _pnlTabWin.Visible = (tabIndex == 0);
            if (_pnlTabManual != null) _pnlTabManual.Visible = (tabIndex == 1);
            if (_pnlTabMobile != null) _pnlTabMobile.Visible = (tabIndex == 2);
            if (_btnStart != null) _btnStart.Visible = (tabIndex == 0);
            LayoutBottomActionBar();
            UpdateTabButtonsStyle();
        }

        private void LayoutBottomActionBar()
        {
            if (_btnStart == null || _btnExit == null || _lblStatus == null || _lblPercent == null) return;
            bool ar = _arabicMode;
            bool showStart = (_activeTab == 0);
            _btnStart.Location = new Point(ar ? 784 : 16, 578);
            if (showStart)
            {
                _btnExit.Location    = new Point(ar ? 678 : 246, 578);
                _lblStatus.Location  = new Point(ar ? 84  : 354, 584);
                _lblStatus.Size      = new Size(582, 20);
            }
            else
            {
                _btnExit.Location    = new Point(ar ? 908 : 16,  578);
                _lblStatus.Location  = new Point(ar ? 84  : 124, 584);
                _lblStatus.Size      = new Size(812, 20);
            }
            _lblPercent.Location = new Point(ar ? 16 : 940, 584);
            _lblPercent.TextAlign = ar ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight;
        }

        private async Task TryEnterMobileTechTabAsync()
        {
            if (!_mobileTechConfirmed)
            {
                DialogResult ans = ShowMsg(
                    "Mobile Software Technicians Only!\r\n\r\nAre you a mobile phone software repair technician?\r\n\r\nThe tools in this section (unsigned flashing drivers, F7 Driver Signature, USB servicing tweaks, and repair-tool exclusions) are designed strictly for mobile software repair benches and are NOT needed for regular home or office PCs.\r\n\r\nOpen Mobile Software Technicians Hub?",
                    "قسم فنيين صيانة الموبايل فقط!\r\n\r\nهل أنت فني صيانة وسوفت وير موبايل؟\r\n\r\nالأدوات والتعديلات في هذا القسم (تعريفات التفليش، تعطيل توقيع التعريفات، تعديلات منافذ USB، واستثناء برامج السوفت وير) مخصّصة فقط لفنيي صيانة الموبايل ولا تناسب الاستخدام المنزلي أو المكتبي العادي.\r\n\r\nهل تريد الدخول إلى قسم فنيين صيانة الموبايل؟",
                    "Mobile Software Technicians Only",
                    "تنبيه — قسم فنيين صيانة الموبايل فقط",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (ans != DialogResult.Yes) return;
                _mobileTechConfirmed = true;
            }
            SwitchTab(2);
            UpdateFirewallBadge();
            await RefreshDriverSignatureBannerAsync(false);
        }

        private void UpdateTabButtonsStyle()
        {
            if (_btnTabWin == null || _btnTabManual == null || _btnTabMobile == null) return;
            Button[] tabs = new Button[] { _btnTabWin, _btnTabManual, _btnTabMobile };
            for (int i = 0; i < tabs.Length; i++)
            {
                bool active = (i == _activeTab);
                tabs[i].BackColor = active ? cOrange : _cCard;
                tabs[i].ForeColor = active ? Color.White : _cText;
                tabs[i].Font = active ? _fTabActive : _fTabInactive;
                tabs[i].FlatAppearance.BorderSize = active ? 0 : 1;
                tabs[i].FlatAppearance.BorderColor = _cBorder;
            }
        }

        private async Task RefreshDriverSignatureBannerAsync(bool logResult)
        {
            try
            {
                _lastSigStatus = await SystemTasks.CheckDriverSignatureStatusAsync();
                if (logResult && _lastSigStatus != null)
                {
                    SystemTasks.LogSamFwStyleDriverSigStatus(_lastSigStatus, _logger);
                }
            }
            catch { }
            RefreshDriverSignatureBannerText();
        }

        private void RefreshDriverSignatureBannerText()
        {
            if (_lblSigTitle == null || _lblSigDetail == null || _pnlSigBanner == null) return;
            bool ar = _arabicMode;

            _lblSigTitle.RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No;
            _lblSigTitle.TextAlign = ContentAlignment.MiddleLeft;
            _lblSigDetail.RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No;
            _lblSigDetail.TextAlign = ContentAlignment.MiddleLeft;

            if (_lastSigStatus == null)
            {
                _sigAccentColor = cOrange;
                _lblSigTitle.ForeColor = cOrange;
                _lblSigTitle.Text = ar ? "جاري فحص هل الويندوز يسمح بتثبيت تعريفات الموبايل حالياً..." : "Checking if Windows allows installing phone drivers right now...";
                _lblSigDetail.Text = ar ? "اضغط فحص الحالة الآن للتأكد قبل تثبيت التعريفات" : "Click Check Status to see if a restart to the startup menu is needed first";
            }
            else
            {
                string detailEn = string.Format(
                    "Unsigned Phone Drivers: {0}  |  Test Mode Watermark: {1}  |  Secure Boot: {2}",
                    _lastSigStatus.IsDisabledActive ? "Allowed (Ready)" : "Blocked by Windows",
                    _lastSigStatus.TestSigningOn ? "Visible (ON)" : "Hidden (OFF)",
                    _lastSigStatus.SecureBootOn ? "ON" : "OFF");

                string detailAr = string.Format(
                    "تثبيت التعريفات غير الموقّعة: {0}  |  علامة وضع الاختبار: {1}  |  الإقلاع الآمن: {2}",
                    _lastSigStatus.IsDisabledActive ? "مسموح الآن" : "موقوف افتراضياً",
                    _lastSigStatus.TestSigningOn ? "ظاهرة" : "مخفية",
                    _lastSigStatus.SecureBootOn ? "مفعّل" : "مغلق");

                _lblSigDetail.Text = ar ? detailAr : detailEn;

                if (_lastSigStatus.IsCleanlyDisabledNow)
                {
                    _sigAccentColor = cGreen;
                    _lblSigTitle.ForeColor = _darkMode ? Color.FromArgb(72, 224, 134) : cGreen;
                    _lblSigTitle.Text = ar
                        ? "الجهاز جاهز الآن (ووضع الاختبار مغلق) — يمكنك تثبيت جميع تعريفات الموبايل فوراً!"
                        : "Ready! Unsigned phone drivers are allowed right now (Test Mode is OFF).";
                }
                else if (_lastSigStatus.TestSigningOn)
                {
                    _sigAccentColor = cOrange;
                    _lblSigTitle.ForeColor = cOrange;
                    _lblSigTitle.Text = ar
                        ? "تنبيه: وضع الاختبار (Test Mode) مفعّل حالياً! اضغط «تعطيل توقيع التعريفات» لإيقافه مع بقاء التعريفات شغالة."
                        : "Notice: Test Mode is currently ON! Click 'Disable Driver Signature' to turn Test Mode OFF cleanly.";
                }
                else if (_lastSigStatus.IsBcdConfiguredCleanly)
                {
                    _sigAccentColor = cOrange;
                    _lblSigTitle.ForeColor = cOrange;
                    _lblSigTitle.Text = ar
                        ? "تم تطبيق أوامر تعطيل التوقيع وإيقاف وضع الاختبار — أعد تشغيل الجهاز مرة واحدة للتفعيل!"
                        : "Driver Signature commands applied (Test Mode OFF) — restart Windows once to activate!";
                }
                else
                {
                    _sigAccentColor = cRed;
                    _lblSigTitle.ForeColor = _darkMode ? Color.FromArgb(255, 110, 102) : cRed;
                    _lblSigTitle.Text = ar
                        ? "حماية توقيع التعريفات شغالة — لو هتثبت تعريفات صيانة قديمة اضغط تعطيل التوقيع بالأسفل أولاً!"
                        : "Windows driver check is ON — click Disable below first if you need to install older phone drivers!";
                }
            }

            int bw = _pnlSigBanner.Width;
            if (_btnRefreshSig != null)
            {
                _btnRefreshSig.Location = ar ? new Point(12, 13) : new Point(bw - 144, 13);
                _lblSigTitle.Location = ar ? new Point(152, 6) : new Point(16, 6);
                _lblSigTitle.Size = new Size(bw - 168, 22);
                _lblSigDetail.Location = ar ? new Point(152, 30) : new Point(16, 30);
                _lblSigDetail.Size = new Size(bw - 168, 18);
            }
            _pnlSigBanner.Invalidate();
        }

        private async Task AddCustomFolderInteractiveAsync()
        {
            if (_running) return;
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = T(
                    "Select the folder of the trusted program you want Windows Security to allow safely:",
                    "اختر مجلد البرنامج الآمن والموثوق الذي تريد السماح له في حماية الويندوز:");
                fbd.ShowNewFolderButton = false;
                if (fbd.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(fbd.SelectedPath))
                    return;

                string chosen = fbd.SelectedPath;
                Tuple<bool, string> res = null;
                await RunManualAsync("Add Safe Program Folder Exclusion", async () =>
                {
                    res = await SystemTasks.AddCustomSafeFolderExclusionAsync(chosen, _logger);
                });

                if (res != null && res.Item1)
                {
                    ShowMsg(
                        "Folder allowed safely in Windows Security!\r\n\r\n" + chosen + "\r\n\r\nYour antivirus stays ON and will no longer delete or block files inside this program folder.",
                        "تم السماح لمجلد البرنامج بنجاح في حماية الويندوز!\r\n\r\n" + chosen + "\r\n\r\nمضاد الفيروسات سيبقى شغالاً بأمان ولن يحذف ملفات هذا البرنامج بعد الآن.",
                        "Folder Allowed", "تمت الإضافة بنجاح", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else if (res != null && res.Item2 == "UNSAFE")
                {
                    ShowMsg(
                        "Unsafe folder blocked for your protection!\r\n\r\nYou cannot allow an entire drive (like C:\\ or D:\\), the Windows folder, or your whole Downloads/Desktop folder.\r\n\r\nPlease select ONLY the specific folder of that single program.",
                        "تم رفض المسار لحماية جهازك!\r\n\r\nلا يُسمح باستثناء قرص كامل أو مجلد الويندوز أو سطح المكتب بالكامل.\r\n\r\nبرجاء اختيار المجلد الخاص بالبرنامج فقط.",
                        "Unsafe Folder Blocked", "مسار غير آمن", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    ShowMsg(
                        "Could not add the exclusion automatically. Make sure Windows Defender is active, or click 'Manual Exclusion Steps' in the Mobile Technicians tab.",
                        "تعذرت إضافة الاستثناء تلقائياً. تأكد من أن برنامج الحماية يعمل، أو اضغط «خطوات الاستثناء اليدوي» في تبويب فنيي الموبايل.",
                        "Exclusion Warning", "تنبيه", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void UpdateFirewallBadge()
        {
            if (_lblFwLiveStatus == null || _lblFwLiveStatus.IsDisposed) return;
            bool fwOn = SystemTasks.IsWindowsFirewallAllProfilesOn();
            _lblFwLiveStatus.RightToLeft = _arabicMode ? RightToLeft.Yes : RightToLeft.No;
            _lblFwLiveStatus.TextAlign = ContentAlignment.MiddleLeft;
            if (fwOn)
            {
                _lblFwLiveStatus.ForeColor = _darkMode ? Color.FromArgb(72, 224, 134) : cGreen;
                _lblFwLiveStatus.Text = _arabicMode ? "جدار الحماية: مفعّل بالكامل" : "Windows Firewall: ON (All Profiles)";
            }
            else
            {
                _lblFwLiveStatus.ForeColor = _darkMode ? Color.FromArgb(255, 110, 102) : cRed;
                _lblFwLiveStatus.Text = _arabicMode ? "جدار الحماية: متوقف أو غير مكتمل!" : "Windows Firewall: OFF / Partial!";
            }
        }

        private void UpdateLiveBadge()
        {
            UpdateFirewallBadge();
            if (_lblLiveState == null || _lblLiveState.IsDisposed) return;
            bool ar = _arabicMode;
            Task.Run(() =>
            {
                string eng = "";
                try { eng = DiagnosticsService.GetLiveSecuritySummary(); } catch { }
                try
                {
                    if (!IsDisposed && IsHandleCreated && _lblLiveState != null && !_lblLiveState.IsDisposed)
                    {
                        BeginInvoke(new Action(() =>
                        {
                            if (IsDisposed || _lblLiveState == null || _lblLiveState.IsDisposed) return;
                            if (!ar)
                            {
                                _lblLiveState.RightToLeft = RightToLeft.No;
                                _lblLiveState.TextAlign = ContentAlignment.MiddleRight;
                                _lblLiveState.Text = eng;
                            }
                            else
                            {
                                bool wuOn = eng.IndexOf("WinUpdate: ON", StringComparison.OrdinalIgnoreCase) >= 0;
                                bool defOn = eng.IndexOf("Defender: ON", StringComparison.OrdinalIgnoreCase) >= 0;
                                _lblLiveState.RightToLeft = RightToLeft.Yes;
                                _lblLiveState.TextAlign = ContentAlignment.MiddleLeft;
                                _lblLiveState.Text = string.Format("التحديثات: {0}  |  الحماية: {1}", wuOn ? "مفعّل" : "متوقف", defOn ? "مفعّل" : "متوقف");
                            }
                        }));
                    }
                }
                catch { }
            });
        }

        private void UpdateUpdateButtonStyle()
        {
            if (_btnUpdate == null || _btnUpdate.IsDisposed) return;
            bool hasUpd = (_latestUpdateInfo != null && _latestUpdateInfo.IsUpdateAvailable);
            bool ready = !string.IsNullOrEmpty(_readyUpdateExePath) && File.Exists(_readyUpdateExePath);
            _btnUpdate.RightToLeft = _arabicMode ? RightToLeft.Yes : RightToLeft.No;
            if (ready)
            {
                _btnUpdate.BackColor = cGreen;
                _btnUpdate.Text = _arabicMode ? "تشغيل التحديث" : "Restart to Update";
            }
            else if (_bgDownloadingUpdate)
            {
                _btnUpdate.BackColor = cTeal;
                _btnUpdate.Text = _arabicMode ? string.Format("تحديث {0}%", _bgUpdatePct) : string.Format("Updating {0}%", _bgUpdatePct);
            }
            else if (_checkingUpdate)
            {
                _btnUpdate.BackColor = _cSlateBtn;
                _btnUpdate.Text = _arabicMode ? "جاري الفحص..." : "Checking...";
            }
            else if (hasUpd)
            {
                _btnUpdate.BackColor = cGreen;
                _btnUpdate.Text = _arabicMode ? "تحديث جديد!" : "Update Now!";
            }
            else
            {
                _btnUpdate.BackColor = _darkMode ? Color.FromArgb(46, 54, 72) : Color.FromArgb(52, 62, 82);
                _btnUpdate.Text = _arabicMode ? "فحص التحديث" : "Check Update";
            }
        }

        private async void StartBackgroundUpdateDownload(UpdateCheckResult info)
        {
            if (_bgDownloadingUpdate || info == null || !info.IsUpdateAvailable) return;
            if (!string.IsNullOrEmpty(_readyUpdateExePath) && File.Exists(_readyUpdateExePath)) return;

            _bgDownloadingUpdate = true;
            _bgUpdatePct = 0;
            UpdateUpdateButtonStyle();
            _logger.Info(string.Format("New update {0} found — downloading & verifying SHA-256 silently in background...", info.LatestTag));

            try
            {
                Tuple<bool, string> res = await UpdateService.DownloadAndApplySelfUpdateAsync(
                    info,
                    Application.ExecutablePath,
                    (pct, enMsg, arMsg) =>
                    {
                        _bgUpdatePct = Math.Max(0, Math.Min(100, pct));
                        try { if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(UpdateUpdateButtonStyle)); } catch { }
                    },
                    _logger,
                    System.Threading.CancellationToken.None);

                _bgDownloadingUpdate = false;
                if (IsDisposed) return;

                if (res.Item1 && File.Exists(res.Item2))
                {
                    _readyUpdateExePath = res.Item2;
                    UpdateUpdateButtonStyle();
                    _logger.Ok(string.Format("Update {0} downloaded & SHA-256 verified! Click 'Restart to Update' in the top bar anytime to launch the new version and remove the old file.", info.LatestTag));
                    SetBilingualStatus(
                        string.Format("Update {0} ready! Click 'Restart to Update' in the top bar.", info.LatestTag),
                        string.Format("التحديث {0} جاهز! اضغط «تشغيل التحديث» في الأعلى.", info.LatestTag));
                }
                else
                {
                    UpdateUpdateButtonStyle();
                }
            }
            catch
            {
                _bgDownloadingUpdate = false;
                if (!IsDisposed) UpdateUpdateButtonStyle();
            }
        }

        private void LaunchReadyUpdateNow()
        {
            if (string.IsNullOrEmpty(_readyUpdateExePath) || !File.Exists(_readyUpdateExePath)) return;
            string err;
            if (UpdateService.LaunchVerifiedUpdateAndCleanupOld(_readyUpdateExePath, Application.ExecutablePath, AppConfig.Version, out err))
            {
                _exitingForSelfUpdate = true;
                _running = false;
                Application.Exit();
                return;
            }
            ShowMsg(
                "Could not launch update automatically: " + err,
                "تعذّر تشغيل التحديث تلقائياً: " + err,
                "Update Notice", "تنبيه التحديث", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void OpenUpdateDialog(UpdateCheckResult info, bool mandatory = true)
        {
            if (info == null || IsDisposed) return;
            bool launched = false;
            using (UpdateDialog dlg = new UpdateDialog(info, _logger, Icon, _darkMode, _arabicMode, mandatory))
            {
                dlg.ShowDialog(this);
                launched = dlg.SelfUpdateLaunched;
            }
            if (launched || mandatory)
            {
                _exitingForSelfUpdate = true;
                _running = false;
                Application.Exit();
            }
        }

        private async Task CheckForUpdateInteractiveAsync(bool userInitiated)
        {
            if (userInitiated && !string.IsNullOrEmpty(_readyUpdateExePath) && File.Exists(_readyUpdateExePath))
            {
                LaunchReadyUpdateNow();
                return;
            }
            if (_checkingUpdate || _bgDownloadingUpdate) return;
            if (userInitiated && _latestUpdateInfo != null && _latestUpdateInfo.IsUpdateAvailable)
            {
                OpenUpdateDialog(_latestUpdateInfo, false);
                return;
            }

            _checkingUpdate = true;
            UpdateUpdateButtonStyle();
            try
            {
                UpdateCheckResult res = await UpdateService.CheckForUpdateAsync(_config, _logger);
                if (IsDisposed) return;
                if (res.Success)
                    _latestUpdateInfo = res;

                _checkingUpdate = false;
                UpdateUpdateButtonStyle();

                if (res.Success && res.IsUpdateAvailable)
                {
                    if (!_running)
                    {
                        OpenUpdateDialog(res, !userInitiated);
                    }
                }
                else if (userInitiated)
                {
                    if (res.Success)
                    {
                        ShowMsg(
                            string.Format("You are already running the latest version of iBOGY (v{0})!", AppConfig.Version),
                            string.Format("أنت تستخدم بالفعل أحدث إصدار من iBOGY (v{0})!", AppConfig.Version),
                            "Up to Date", "البرنامج محدث لأحدث إصدار", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    else
                    {
                        ShowMsg(
                            "Could not check for updates right now (check your internet connection and try again).\r\n\r\nDetails: " + res.ErrorMessage,
                            "تعذّر فحص التحديثات حالياً (تأكد من الاتصال بالإنترنت وحاول مرة أخرى).\r\n\r\nالتفاصيل: " + res.ErrorMessage,
                            "Update Check", "فحص التحديثات", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
            catch
            {
                _checkingUpdate = false;
                if (!IsDisposed) UpdateUpdateButtonStyle();
            }
        }

        private void SetUiBusy(bool busy)
        {
            _running = busy;
            if (_pnlTabs != null) _pnlTabs.Enabled = !busy;
            if (_pnlPresets != null) _pnlPresets.Enabled = !busy;
            if (_pnlOpt != null) _pnlOpt.Enabled = !busy;
            if (_pnlTabManual != null) _pnlTabManual.Enabled = !busy;
            if (_pnlTabMobile != null) _pnlTabMobile.Enabled = !busy;
            _btnStart.Enabled = !busy;
            _btnExit.Enabled = !busy;
            _btnLang.Enabled = !busy;
            if (_btnUpdate != null) _btnUpdate.Enabled = !busy;
        }

        // =========================================================================
        // THEME ENGINE (Auto-Detects Windows Theme: Light=White+Orange | Dark=Black+Orange)
        // =========================================================================
        private void ApplyTheme(bool dark)
        {
            _darkMode = dark;
            if (dark)
            {
                _cBg       = Color.FromArgb(20, 21, 26);
                _cHeader   = Color.FromArgb(23, 24, 29);
                _cCard     = Color.FromArgb(30, 32, 39);
                _cBorder   = Color.FromArgb(48, 51, 63);
                _cText     = Color.FromArgb(240, 242, 246);
                _cMuted    = Color.FromArgb(156, 163, 180);
                _cLogBg    = Color.FromArgb(13, 14, 18);
                _cSlateBtn = Color.FromArgb(52, 55, 68);
            }
            else
            {
                _cBg       = Color.FromArgb(246, 247, 250);
                _cHeader   = Color.White;
                _cCard     = Color.White;
                _cBorder   = Color.FromArgb(224, 228, 236);
                _cText     = Color.FromArgb(26, 29, 36);
                _cMuted    = Color.FromArgb(95, 103, 120);
                _cLogBg    = Color.FromArgb(252, 252, 254);
                _cSlateBtn = Color.FromArgb(62, 68, 82);
            }

            BackColor = _cBg;
            ForeColor = _cText;
            BackgroundImage = dark ? _bgDark : _bgLight;
            BackgroundImageLayout = ImageLayout.Stretch;

            _pnlHeader.BackColor = _cHeader;
            if (_pnlTabs != null) _pnlTabs.BackColor = Color.Transparent;
            if (_pnlTabWin != null) _pnlTabWin.BackColor = Color.Transparent;
            if (_pnlTabManual != null) _pnlTabManual.BackColor = Color.Transparent;
            if (_pnlTabMobile != null) _pnlTabMobile.BackColor = Color.Transparent;
            _pnlPresets.BackColor = _cCard;
            _pnlOpt.BackColor = Color.Transparent;
            if (_pnlSigBanner != null) { _pnlSigBanner.BackColor = _cCard; _pnlSigBanner.Invalidate(); }

            if (_picLogo != null) _picLogo.Invalidate();
            _lblTagline.ForeColor = _cMuted;
            _lblOs.ForeColor = _cText;
            _lblLiveState.ForeColor = cOrange;
            _lblPresetsTitle.ForeColor = cOrange;
            _lblStatus.ForeColor = _cText;
            _lblPercent.ForeColor = cOrange;
            _lblFooter.ForeColor = _cMuted;
            if (_lblSigDetail != null) _lblSigDetail.ForeColor = _cMuted;

            _btnTheme.BackColor = dark ? Color.FromArgb(52, 55, 68) : Color.FromArgb(30, 32, 40);
            _btnTheme.Text = _arabicMode ? (dark ? "الوضع النهاري" : "الوضع الليلي") : (dark ? "Light Mode" : "Dark Mode");
            UpdateUpdateButtonStyle();

            foreach (Panel c in _cards) { c.BackColor = _cCard; c.Invalidate(); }
            foreach (Label t in _cardTitles) t.ForeColor = cOrange;
            foreach (Label m in _mutedLabels) m.ForeColor = _cMuted;
            foreach (Control tc in _textControls) tc.ForeColor = _cText;
            foreach (Button sb in _slateButtons) sb.BackColor = _cSlateBtn;

            _chkRenameC.ForeColor = dark ? Color.FromArgb(255, 178, 90) : Color.FromArgb(196, 78, 0);
            _chkBetaUpload.ForeColor = dark ? Color.FromArgb(255, 178, 90) : Color.FromArgb(196, 78, 0);

            _logBox.BackColor = _cLogBg;
            _logBox.ForeColor = _cText;

            UpdateTabButtonsStyle();
            RefreshDriverSignatureBannerText();
            UpdateFirewallBadge();

            _pnlHeader.Invalidate();
            _pnlPresets.Invalidate();
            Invalidate();
        }

        // =========================================================================
        // FULL LIVE BILINGUAL ENGINE (100% Pure English LTR <-> 100% Pure Arabic RTL)
        // =========================================================================
        private void ApplyLanguage(bool ar)
        {
            _arabicMode = ar;
            _tip.ToolTipTitle = ar ? "شرح الخيار" : "iBOGY Info";

            Text = ar
                ? string.Format("أداة iBOGY {0} — تظبيط الويندوز وصيانة الموبايل", AppConfig.Version)
                : string.Format("iBOGY Optimizer & Mobile Tech Toolkit ({0}) - {1}", AppConfig.Version, AppConfig.Brand);

            // Header controls (clean top bar — zero tooltip clutter on obvious header buttons!)
            _lblTagline.RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No;
            _lblTagline.TextAlign = ContentAlignment.MiddleCenter;
            _lblTagline.Text = ar
                ? "تظبيط الويندوز والإنقاذ من الفيروسات وتعريفات الموبايل"
                : "Windows Setup, Antivirus Rescue & Phone Drivers";

            _btnLang.RightToLeft = ar ? RightToLeft.No : RightToLeft.Yes;
            _btnLang.Text = ar ? "English" : "العربية";
            _tip.SetToolTip(_btnLang, "");

            _btnTheme.RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No;
            _btnTheme.Text = ar ? (_darkMode ? "الوضع النهاري" : "الوضع الليلي") : (_darkMode ? "Light Mode" : "Dark Mode");
            _tip.SetToolTip(_btnTheme, "");

            UpdateUpdateButtonStyle();
            if (_btnUpdate != null) _tip.SetToolTip(_btnUpdate, "");

            _btnDonate.RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No;
            _btnDonate.Text = ar ? "ادعم البرنامج" : "Donate";
            _tip.SetToolTip(_btnDonate, "");

            _lblOs.RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No;
            _lblOs.TextAlign = ar ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleRight;
            _lblOs.Text = ar
                ? string.Format("{0}  |  مدير النظام", _profile.IsWin11 ? "ويندوز ١١" : "ويندوز ١٠")
                : string.Format("{0} (Build {1}) | Admin", _profile.OSTag, _profile.OSBuild);
            UpdateLiveBadge();

            // 3-Tab Navigation Strip (RTL mirrors tab order right-to-left naturally!)
            if (_btnTabWin != null && _btnTabManual != null && _btnTabMobile != null)
            {
                _btnTabWin.Location    = new Point(ar ? 662 : 0,   0);
                _btnTabManual.Location = new Point(ar ? 330 : 332, 0);
                _btnTabMobile.Location = new Point(ar ? 0   : 664, 0);
            }

            // Presets bar (mirrors cleanly right-to-left in Arabic RTL!)
            _lblPresetsTitle.RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No;
            _lblPresetsTitle.TextAlign = ContentAlignment.MiddleLeft;
            _lblPresetsTitle.Text = ar ? "الأوضاع:" : "Presets:";
            _lblPresetsTitle.Location = ar ? new Point(924, 8) : new Point(10, 8);
            if (_btnPresetFull != null)
            {
                _btnPresetFull.Location  = new Point(ar ? 804 : 68,  4);
                _btnPresetApps.Location  = new Point(ar ? 660 : 188, 4);
                _btnPresetLtsc.Location  = new Point(ar ? 510 : 332, 4);
                _btnVirusRescue.Location = new Point(ar ? 330 : 482, 4);
                _btnOpenLogTop.Location  = new Point(ar ? 174 : 664, 4);
                _btnUploadTop.Location   = new Point(ar ? 12  : 820, 4);
            }

            // Bottom Action Bar (mirrors START NOW / Exit / Status / % cleanly in Arabic RTL!)
            LayoutBottomActionBar();

            // Bilingual WinRE Blue Screen Path Hint on Tab 2 Card 1
            if (_lblF7Path != null)
            {
                _lblF7Path.Text = ar
                    ? "Troubleshoot -> Advanced options -> Startup Settings -> 7\r\nاستكشاف الأخطاء ← خيارات متقدمة ← إعدادات بدء التشغيل ← ٧"
                    : "Troubleshoot -> Advanced options\r\n-> Startup Settings -> Restart -> 7";
                _lblF7Path.RightToLeft = RightToLeft.No;
                _lblF7Path.TextAlign = ContentAlignment.MiddleCenter;
            }

            // Cards (flip accent bar side, title side, and '!' help button side cleanly!)
            foreach (LangCardMeta cm in _langCards)
            {
                cm.Title.RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No;
                cm.Title.TextAlign = ContentAlignment.MiddleLeft; // WinForms mirrors MiddleLeft -> RIGHT in RTL!
                cm.Title.Text = ar ? cm.ArTitle : cm.EnTitle;
                cm.Title.Location = ar ? new Point(28, 5) : new Point(12, 5);
                if (cm.InfoBtn != null)
                {
                    cm.InfoBtn.Location = ar ? new Point(6, 5) : new Point(cm.Card.Width - 24, 5);
                    _tip.SetToolTip(cm.InfoBtn, ar ? cm.ArHelp : cm.EnHelp);
                }
                cm.Card.Invalidate();
            }

            // All registered bilingual controls (radios, checkboxes, buttons, labels)
            foreach (LangCtrlMeta m in _langCtrls)
            {
                m.Ctrl.RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No;
                m.Ctrl.Text = ar ? m.ArText : m.EnText;

                string tipTxt = (ar ? m.ArTip : m.EnTip) ?? "";
                _tip.SetToolTip(m.Ctrl, tipTxt);

                if (m.IsCardOption && m.ParentCard != null)
                {
                    int cw = m.ParentCard.Width;
                    if (m.IsBetaCheck)
                    {
                        m.Ctrl.Location = ar ? new Point(32, m.Ctrl.Top) : new Point(12, m.Ctrl.Top);
                        m.Ctrl.Size = new Size(cw - 44, m.Ctrl.Height);
                    }
                    else
                    {
                        m.Ctrl.Location = ar ? new Point(10, m.Ctrl.Top) : new Point(12 + m.Indent, m.Ctrl.Top);
                        m.Ctrl.Size = new Size(cw - 22 - m.Indent, m.Ctrl.Height);
                    }
                }
                else if (m.Ctrl is Label)
                {
                    ((Label)m.Ctrl).TextAlign = m.IsMultiline ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft;
                }
                m.Ctrl.Invalidate();
            }

            // Beta Privacy '!' icon placement (LEFT in Arabic, RIGHT in English)
            if (_btnBetaInfo != null && _btnBetaInfo.Parent != null)
            {
                _btnBetaInfo.Location = ar ? new Point(8, 116) : new Point(_btnBetaInfo.Parent.Width - 28, 116);
                _tip.SetToolTip(_btnBetaInfo, GetBetaPrivacyText(ar));
            }

            // Detected sources line + Driver Signature banner + Firewall badge
            UpdateDetectedCount();
            RefreshDriverSignatureBannerText();
            UpdateFirewallBadge();

            // Status bar text (always switches cleanly between English & Arabic even mid-check!)
            if (_lblStatus != null)
            {
                _lblStatus.RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No;
                _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
                if (!_running)
                {
                    _lblStatus.Text = ar ? "البرنامج جاهز للتشغيل." : "Ready.";
                }
                else
                {
                    _lblStatus.Text = ar
                        ? (!string.IsNullOrEmpty(_lastStatusAr) ? _lastStatusAr : "جاري التنفيذ...")
                        : (!string.IsNullOrEmpty(_lastStatusEn) ? _lastStatusEn : "Working...");
                }
            }

            // Footer
            _lblFooter.RightToLeft = RightToLeft.No;
            _lblFooter.TextAlign = ContentAlignment.MiddleLeft;
            _lblFooter.Text = string.Format("iBOGY v{0} ({1})  -  Windows Optimizer & Mobile Tech Toolkit   |   Log: {2}", AppConfig.Version, AppConfig.Brand, _logger.LogFile);
        }

        private static string GetBetaPrivacyText(bool ar)
        {
            if (ar)
            {
                return "شرح الخصوصية والأمان لتقارير النسخة التجريبية:\r\n\r\n" +
                       "١) إيه اللي بيتبعت بالظبط؟\r\n" +
                       "   • مجرد تقرير بخطوات البرنامج عشان لو حصلت معاك أي مشكلة نشوف سببها ونصلحها في التحديث الجاي.\r\n\r\n" +
                       "٢) إيه اللي مستحيل يخرج من جهازك نهائياً؟\r\n" +
                       "   • مستحيل يتبعت أي ملف شخصي أو صورة أو كلمة سر.\r\n" +
                       "   • البرنامج بيمسح اسم جهازك واسم المستخدم وبيانات شبكتك تلقائياً قبل الإرسال.\r\n\r\n" +
                       "٣) اختياري تماماً: تقدر تشيل علامة الصح في أي وقت قبل ما تبدأ.";
            }
            return "Beta Report Privacy & Safety:\r\n\r\n" +
                   "1) What is sent?\r\n" +
                   "   - Only a simple report of which steps worked or failed on your PC so we can fix any problems quickly.\r\n\r\n" +
                   "2) What NEVER leaves your PC?\r\n" +
                   "   - None of your personal files, documents, photos, or passwords are ever touched.\r\n" +
                   "   - Your computer name, username, and home network details are automatically erased before sending.\r\n\r\n" +
                   "3) Completely Optional: You can uncheck this box anytime before starting.";
        }

        // =========================================================================
        // BILINGUAL UI FACTORY HELPERS
        // =========================================================================
        private Label NewLabel(Control parent, string text, int x, int y, Font font, Color color, bool autoSize, int w, int h)
        {
            Label l = new Label
            {
                Text = text,
                UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(x, y),
                Font = font,
                ForeColor = color,
                BackColor = Color.Transparent,
                AutoSize = autoSize
            };
            if (!autoSize) l.Size = new Size(w, h);
            parent.Controls.Add(l);
            return l;
        }

        private Label NewBilingualMutedLabel(Control parent, string en, string ar, int x, int y, int w, int h, float fontPt)
        {
            Label l = NewLabel(parent, en, x, y, new Font("Segoe UI", fontPt), _cMuted, false, w, h);
            _mutedLabels.Add(l);
            _langCtrls.Add(new LangCtrlMeta { Ctrl = l, EnText = en, ArText = ar });
            return l;
        }

        private Panel NewBilingualCard(Control parent, string enTitle, string arTitle, int x, int y, int w, int h, string enHelp, string arHelp)
        {
            Panel p = new Panel { Location = new Point(x, y), Size = new Size(w, h) };
            p.Paint += (s, e) =>
            {
                using (Pen pen = new Pen(_cBorder, 1))
                    e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                using (SolidBrush br = new SolidBrush(cOrange))
                    e.Graphics.FillRectangle(br, _arabicMode ? (p.Width - 3) : 0, 0, 3, p.Height);
            };
            parent.Controls.Add(p);
            _cards.Add(p);

            Label tl = NewLabel(p, enTitle, 12, 5, new Font("Segoe UI Semibold", 9.1f), cOrange, false, w - 40, 20);
            _cardTitles.Add(tl);

            Button infoBtn = null;
            if (!string.IsNullOrEmpty(enHelp) || !string.IsNullOrEmpty(arHelp))
            {
                infoBtn = new Button
                {
                    Text = "!",
                    UseMnemonic = false,
                    Location = new Point(w - 24, 5),
                    Size = new Size(18, 18),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = cOrange,
                    ForeColor = Color.White,
                    Font = new Font("Segoe UI Bold", 7.8f, FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    TabStop = false
                };
                infoBtn.FlatAppearance.BorderSize = 0;
                infoBtn.Click += (s, e) => ShowMsg(enHelp, arHelp, enTitle, arTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                p.Controls.Add(infoBtn);
            }

            _langCards.Add(new LangCardMeta
            {
                Card = p, Title = tl, InfoBtn = infoBtn,
                EnTitle = enTitle, ArTitle = arTitle, EnHelp = enHelp, ArHelp = arHelp
            });
            return p;
        }

        private RadioButton NewBilingualRadio(Panel card, string en, string ar, int y, bool chk, string enTip, string arTip)
        {
            RadioButton r = new RadioButton
            {
                Text = en,
                UseMnemonic = false,
                CheckAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoSize = false,
                Location = new Point(12, y),
                Size = new Size(card.Width - 22, 20),
                BackColor = Color.Transparent,
                Checked = chk
            };
            card.Controls.Add(r);
            _textControls.Add(r);
            _langCtrls.Add(new LangCtrlMeta { Ctrl = r, ParentCard = card, EnText = en, ArText = ar, EnTip = enTip, ArTip = arTip, IsCardOption = true });
            return r;
        }

        private CheckBox NewBilingualCheck(Panel card, string en, string ar, int y, int indent, bool chk, string enTip, string arTip, bool isBeta)
        {
            CheckBox c = new CheckBox
            {
                Text = en,
                UseMnemonic = false,
                CheckAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoSize = false,
                Location = new Point(12 + indent, y),
                Size = new Size(card.Width - 22 - indent, 19),
                BackColor = Color.Transparent,
                Checked = chk
            };
            card.Controls.Add(c);
            _textControls.Add(c);
            _langCtrls.Add(new LangCtrlMeta { Ctrl = c, ParentCard = card, EnText = en, ArText = ar, EnTip = enTip, ArTip = arTip, Indent = indent, IsCardOption = true, IsBetaCheck = isBeta });
            return c;
        }

        private Button NewBilingualButton(Control parent, string en, string ar, int x, int y, int w, int h, Color back, float pt, bool isSlate, string enTip, string arTip)
        {
            Button b = new Button
            {
                Text = en,
                UseMnemonic = false,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = back,
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", pt),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            if (!string.IsNullOrEmpty(enTip) || !string.IsNullOrEmpty(arTip))
            {
                if (w >= 85 && parent != _pnlTabs)
                {
                    b.Paint += (s, e) =>
                    {
                        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                        int d = 11;
                        int bx = _arabicMode ? 3 : (b.Width - d - 3);
                        Rectangle cr = new Rectangle(bx, 2, d, d);
                        using (SolidBrush br = new SolidBrush(Color.FromArgb(72, 255, 255, 255)))
                            e.Graphics.FillEllipse(br, cr);
                        using (Font f = new Font("Segoe UI", 6.8f, FontStyle.Bold))
                        using (SolidBrush tb = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
                        using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            e.Graphics.DrawString("!", f, tb, cr, sf);
                    };
                }
            }
            parent.Controls.Add(b);
            if (isSlate) _slateButtons.Add(b);
            _langCtrls.Add(new LangCtrlMeta { Ctrl = b, EnText = en, ArText = ar, EnTip = enTip, ArTip = arTip });
            return b;
        }

        private Button NewRawButton(Control parent, string text, int x, int y, int w, int h, Color back, float pt, bool rtl)
        {
            Button b = new Button
            {
                Text = text,
                UseMnemonic = false,
                RightToLeft = rtl ? RightToLeft.Yes : RightToLeft.No,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = back,
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", pt),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            parent.Controls.Add(b);
            return b;
        }

        private string DetectDefaultInstallDir()
        {
            string[] cands = new string[] { Path.Combine(_appDir, "Installers"), Path.Combine(_appDir, @"After Windows\Installers") };
            foreach (string c in cands) { if (Directory.Exists(c)) return c; }
            return Path.Combine(_appDir, "Installers");
        }

        private string GetDriversDir()
        {
            return Path.Combine(_appDir, "Drivers");
        }

        private Label NewBilingualBodyLabel(Control parent, string en, string ar, int x, int y, int w, int h, float fontPt)
        {
            Label l = NewLabel(parent, en, x, y, new Font("Segoe UI", fontPt), _cText, false, w, h);
            l.TextAlign = ContentAlignment.TopLeft;
            _textControls.Add(l);
            _langCtrls.Add(new LangCtrlMeta { Ctrl = l, EnText = en, ArText = ar, IsMultiline = true });
            return l;
        }

        private async Task RefreshDetectedCountsAsync(bool applyInitialDriverCheck)
        {
            string locDir = DetectDefaultInstallDir();
            string drvDir = GetDriversDir();
            _autoLocalDir = locDir;
            Tuple<int, int> counts = await Task.Run(() =>
            {
                int dCnt = SystemTasks.CountMobileDriverFiles(drvDir);
                int lCnt = 0;
                try
                {
                    if (Directory.Exists(locDir) && Directory.GetFiles(locDir).Length > 0)
                        lCnt = OnlinePackageManager.BuildLocalInstallPlan(locDir).Count;
                }
                catch { }
                return Tuple.Create(dCnt, lCnt);
            });
            _cachedDrvFileCount = counts.Item1;
            _cachedLocalPkgCount = counts.Item2;
            UpdateDetectedCount();
        }

        private void UpdateDetectedCount()
        {
            if (string.IsNullOrEmpty(_autoLocalDir)) _autoLocalDir = DetectDefaultInstallDir();
            int drvCnt = (_cachedDrvFileCount >= 0) ? _cachedDrvFileCount : 0;
            bool hasCloudExtras = !string.IsNullOrWhiteSpace(_config.InstallersDriveFolderUrl) || !string.IsNullOrWhiteSpace(_config.ManifestUrl) || File.Exists(Path.Combine(_appDir, "manifest.json"));
            bool hasOnlineDrv = !string.IsNullOrWhiteSpace(_config.MobileDriversPackUrl) || !string.IsNullOrWhiteSpace(_config.MobileDriversEftPackUrl);
            bool hasLocal = (_cachedLocalPkgCount > 0) || (_cachedLocalPkgCount < 0 && Directory.Exists(_autoLocalDir) && Directory.GetFiles(_autoLocalDir).Length > 0);

            _lblDetected.RightToLeft = _arabicMode ? RightToLeft.Yes : RightToLeft.No;
            _lblDetected.TextAlign = ContentAlignment.MiddleLeft;
            if (_arabicMode)
            {
                string drvText = drvCnt > 0 ? " — تعريفات محلية جاهزة" : (hasOnlineDrv ? " — تعريفات سحابية جاهزة" : "");
                if (hasLocal)
                {
                    _lblDetected.Text = "حزم محلية والمصادر الرسمية جاهزة" + drvText;
                    _lblDetected.ForeColor = cGreen;
                }
                else
                {
                    _lblDetected.Text = (hasCloudExtras ? "المصادر الرسمية والنسخ الاحتياطية جاهزة" : "المصادر الرسمية جاهزة للتثبيت") + drvText;
                    _lblDetected.ForeColor = cOrange;
                }
            }
            else
            {
                string drvText = drvCnt > 0 ? (" | Local Drivers: " + drvCnt) : (hasOnlineDrv ? " | Cloud Drivers Ready" : "");
                if (hasLocal)
                {
                    int cnt = (_cachedLocalPkgCount > 0) ? _cachedLocalPkgCount : 1;
                    _lblDetected.Text = string.Format("Ready: {0} local + Official & Cloud{1}", cnt, drvText);
                    _lblDetected.ForeColor = cGreen;
                }
                else
                {
                    _lblDetected.Text = (hasCloudExtras ? "Online: Official Sources + Cloud Backup" : "Online: Official Sources Ready") + drvText;
                    _lblDetected.ForeColor = cOrange;
                }
            }

            if (_lblMobDrvSource != null)
            {
                _lblMobDrvSource.RightToLeft = _arabicMode ? RightToLeft.Yes : RightToLeft.No;
                _lblMobDrvSource.TextAlign = ContentAlignment.MiddleLeft;
                if (_arabicMode)
                {
                    _lblMobDrvSource.Text = drvCnt > 0
                        ? "حالة التعريفات: مجلد التعريفات المحلي جاهز مع المصادر الرسمية"
                        : (hasOnlineDrv ? "حالة التعريفات: الحزمة السحابية والمصادر الرسمية جاهزة للتنزيل" : "حالة التعريفات: المصادر الرسمية جاهزة للتنزيل");
                }
                else
                {
                    _lblMobDrvSource.Text = drvCnt > 0
                        ? string.Format("Drivers Ready: {0} local file(s) + Official Online Sources", drvCnt)
                        : (hasOnlineDrv ? "Drivers Ready: Official Online + Cloud Drivers Pack" : "Drivers Ready: Official Online Sources");
                }
                _lblMobDrvSource.ForeColor = drvCnt > 0 ? cGreen : cOrange;
            }
        }

        // =========================================================================
        // BUILD UI (1020 x 756 - 3 Dedicated Tabs + Default EN / Auto-AR + Light/Dark)
        // =========================================================================
        private void BuildUi()
        {
            ClientSize = new Size(1020, 756);
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            Font = new Font("Segoe UI", 8.5f);

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            if (wa.Height < 780)
            {
                AutoScroll = true;
                AutoScrollMinSize = new Size(1020, 756);
                int needW = 1020 + SystemInformation.VerticalScrollBarWidth + 2;
                ClientSize = new Size(Math.Min(needW, Math.Max(640, wa.Width - 16)), Math.Max(520, wa.Height - 40));
            }
            else if (wa.Width < 1036)
            {
                AutoScroll = true;
                AutoScrollMinSize = new Size(1020, 756);
                ClientSize = new Size(Math.Max(640, wa.Width - 16), 756);
            }

            // ---- Header (1020 x 60) ----
            _pnlHeader = new Panel { Location = new Point(0, 0), Size = new Size(1020, 60) };
            _pnlHeader.Paint += (s, e) =>
            {
                using (SolidBrush br = new SolidBrush(cOrange))
                    e.Graphics.FillRectangle(br, 0, _pnlHeader.Height - 3, _pnlHeader.Width, 3);
            };
            Controls.Add(_pnlHeader);

            _picLogo = new PictureBox { Location = new Point(16, 7), Size = new Size(120, 46), SizeMode = PictureBoxSizeMode.Normal, BackColor = Color.Transparent };
            _picLogo.Paint += (s, e) =>
            {
                Image img = _darkMode ? _logoDark : _logoLight;
                if (img == null) return;
                e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                float scale = Math.Min((float)_picLogo.Width / img.Width, (float)_picLogo.Height / img.Height);
                float dw = img.Width * scale;
                float dh = img.Height * scale;
                float dx = (_picLogo.Width - dw) * 0.5f;
                float dy = (_picLogo.Height - dh) * 0.5f;
                e.Graphics.DrawImage(img, dx, dy, dw, dh);
            };
            _pnlHeader.Controls.Add(_picLogo);

            _lblTagline = NewLabel(_pnlHeader, "", 138, 10, new Font("Segoe UI Semibold", 8.0f), _cMuted, false, 240, 42);
            _lblTagline.TextAlign = ContentAlignment.MiddleCenter;

            _btnLang   = NewRawButton(_pnlHeader, "العربية",      384, 14, 68, 30, cTeal, 8.5f, true);
            _btnTheme  = NewRawButton(_pnlHeader, "Dark Mode",    458, 14, 84, 30, Color.FromArgb(30, 32, 40), 8.1f, false);
            _btnUpdate = NewRawButton(_pnlHeader, "Check Update", 548, 14, 134, 30, Color.FromArgb(46, 54, 72), 8.0f, false);
            _btnDonate = NewRawButton(_pnlHeader, "Donate",       688, 14, 86, 30, cOrange, 8.4f, false);

            _lblOs = NewLabel(_pnlHeader, "", 780, 9, new Font("Segoe UI Semibold", 8.6f), _cText, false, 224, 20);
            _lblLiveState = NewLabel(_pnlHeader, "", 780, 31, new Font("Segoe UI Semibold", 8.1f), cOrange, false, 224, 20);

            _btnLang.Click   += (s, e) => ApplyLanguage(!_arabicMode);
            _btnTheme.Click  += (s, e) => ApplyTheme(!_darkMode);
            _btnUpdate.Click += async (s, e) => { if (!_running) await CheckForUpdateInteractiveAsync(true); };
            _btnDonate.Click += (s, e) => { using (DonateDialog dlg = new DonateDialog(_config, Icon, _darkMode, _arabicMode)) dlg.ShowDialog(this); };

            // ---- 3-Tab Navigation Strip (y = 63, h = 30 — clean top tabs, zero tooltip clutter) ----
            _pnlTabs = new Panel { Location = new Point(16, 63), Size = new Size(988, 30), BackColor = Color.Transparent };
            Controls.Add(_pnlTabs);

            _btnTabWin    = NewBilingualButton(_pnlTabs, "Windows Setup & Optimizer",   "تظبيط الويندوز والبرامج", 0,   0, 326, 28, cOrange,     9.0f, false, "", "");
            _btnTabManual = NewBilingualButton(_pnlTabs, "Manual Tools & Repair",       "أدوات سريعة وإصلاح",     332, 0, 326, 28, Color.White, 9.0f, false, "", "");
            _btnTabMobile = NewBilingualButton(_pnlTabs, "Mobile Software Technicians", "فنيين صيانة الموبايل",   664, 0, 324, 28, Color.White, 9.0f, false, "", "");

            _btnTabWin.Click    += (s, e) => SwitchTab(0);
            _btnTabManual.Click += (s, e) => SwitchTab(1);
            _btnTabMobile.Click += async (s, e) => await TryEnterMobileTechTabAsync();

            // ---- Tab 1 Container: Windows Setup & Optimizer (y = 96, h = 476) ----
            _pnlTabWin = new Panel { Location = new Point(0, 96), Size = new Size(1020, 476), BackColor = Color.Transparent };
            Controls.Add(_pnlTabWin);

            // ---- Quick Presets Bar inside Tab 1 ----
            _pnlPresets = new Panel { Location = new Point(16, 0), Size = new Size(988, 34) };
            _pnlPresets.Paint += (s, e) => { using (Pen pen = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(pen, 0, 0, _pnlPresets.Width - 1, _pnlPresets.Height - 1); };
            _pnlTabWin.Controls.Add(_pnlPresets);
            _lblPresetsTitle = NewLabel(_pnlPresets, "Presets:", 10, 8, new Font("Segoe UI Semibold", 8.8f), cOrange, false, 54, 18);

            _btnPresetFull  = NewBilingualButton(_pnlPresets, "Full Setup", "الإعداد الكامل", 68, 4, 114, 26, cOrange, 8.2f, false, "", "");
            _btnPresetApps  = NewBilingualButton(_pnlPresets, "Apps Only", "البرامج فقط", 188, 4, 138, 26, cTeal, 8.2f, false, "", "");
            _btnPresetLtsc  = NewBilingualButton(_pnlPresets, "Fix Lite Windows", "إصلاح النسخ المعدلة", 332, 4, 144, 26, cPurple, 8.2f, false,
                "Use this if you installed a light or modified Windows copy where services, Store, or settings policies are broken.",
                "استخدم هذا الوضع لو نسخة الويندوز عندك خفيفة أو معدّلة وفيها خدمات أو متجر مايكروسوفت أو سياسات مقيّدة.");
            _btnVirusRescue = NewBilingualButton(_pnlPresets, "Virus Rescue & Repair", "إنقاذ من الفيروسات", 482, 4, 174, 26, Color.FromArgb(202, 34, 34), 8.2f, false,
                "Rescues a virus-damaged PC without reinstalling Windows:\r\n1) Turns Windows Security & Firewall back ON and scans your PC for viruses.\r\n2) Temporarily clears hidden antivirus exceptions (saving a backup so you can restore your safe games/apps later).\r\n3) Repairs damaged Windows files, forced policies, and essential program support files.",
                "ينقذ جهازك من الفيروسات من غير ما تعمل ويندوز جديد:\r\n١) يشغّل حماية الويندوز وجدار الحماية من جديد ويعمل فحص للفيروسات.\r\n٢) يمسح أي استثناءات مخفية مؤقتاً عشان الفيروس ميستخباش (مع حفظ قائمة ببرامجك وألعابك عشان ترجّعها بضغطة واحدة بعد الفحص).\r\n٣) يصلّح ملفات الويندوز والسياسات وملفات تشغيل البرامج التالفة.");
            _btnOpenLogTop  = NewBilingualButton(_pnlPresets, "Open Log", "فتح التقرير", 664, 4, 148, 26, Color.Gray, 8.2f, true, "", "");
            _btnUploadTop   = NewBilingualButton(_pnlPresets, "Send Error Report", "رفع التقرير", 820, 4, 156, 26, cOrangeDeep, 8.2f, false,
                "Sends a simple report of any error that happened in iBOGY (no personal files, photos, or names are ever sent) so we can fix it.",
                "إرسال تقرير بسيط بأي خطأ ظهر معاك في البرنامج (بدون أي ملفات شخصية أو صور أو أسماء نهائياً) عشان نصلّحه.");

            // ---- Clean 2-Column Workspace inside Tab 1 (y = 38, h = 438 | Left w=486, Right w=486) ----
            _pnlOpt = new Panel { Location = new Point(0, 38), Size = new Size(1020, 438), BackColor = Color.Transparent };
            _pnlTabWin.Controls.Add(_pnlOpt);

            // === LEFT COLUMN (x = 16, w = 486, h = 438) ===
            Panel cardWU = NewBilingualCard(_pnlOpt, "Windows Update", "تحديثات الويندوز", 16, 0, 486, 76, "", "");
            _rbWUOn  = NewBilingualRadio(cardWU, "Enable Updates & Drivers", "تشغيل التحديثات والتعريفات", 26, true,  "", "");
            _rbWUOff = NewBilingualRadio(cardWU, "Stop Automatic Updates",   "إيقاف التحديثات التلقائية",  49, false,
                "Stops Windows from downloading large updates in the background or restarting your PC unexpectedly.",
                "يمنع الويندوز من سحب الإنترنت في التحديثات التلقائية أو عمل إعادة تشغيل مفاجئة.");
            _rbWUOn.CheckedChanged  += (s, e) => { if (_rbWUOn.Checked) _skipWinUpdateOnRun = false; };
            _rbWUOff.CheckedChanged += (s, e) => { if (_rbWUOff.Checked) _skipWinUpdateOnRun = false; };

            Panel cardNet = NewBilingualCard(_pnlOpt, "Internet Connection Type", "نوع توصيل الإنترنت", 16, 82, 486, 94, "", "");
            _rbWifi = NewBilingualRadio(cardNet, "Wi-Fi Only",         "واي فاي فقط",               25, false, "", "");
            _rbLan  = NewBilingualRadio(cardNet, "Cable Only",         "كابل إنترنت فقط",           47, false, "", "");
            _rbBoth = NewBilingualRadio(cardNet, "Both Wi-Fi & Cable", "واي فاي وكابل إنترنت معاً", 69, true,  "", "");

            Panel cardReg = NewBilingualCard(_pnlOpt, "Egypt, Arabic & Clock", "مصر واللغة العربية والساعة", 16, 182, 486, 172,
                "Sets Cairo time (with seconds) and Egypt country while strictly keeping Windows & Store apps (like Snipping Tool) in English!\r\nFixes garbled Arabic letters in older files/programs, optionally adds Arabic (101) keyboard, and offers the Smart Keyboard Fixer (Ctrl + ~).",
                "يضبط توقيت القاهرة (مع إظهار الثواني) ودولة مصر مع إبقاء الويندوز والبرامج (مثل أداة القص) بالإنجليزية بدون قلبها للعربي!\r\nيصلح الحروف العربية الغريبة في البرامج القديمة، ويضيف كيبورد عربي 101 ومصحح الكيبورد الذكي (Ctrl + ذ) اختيارياً.");
            _chkEgypt     = NewBilingualCheck(cardReg, "Egypt Country & Cairo Clock (Keeps Apps in English)", "ضبط دولة مصر وتوقيت القاهرة (مع بقاء البرامج بالإنجليزية)", 25, 0, true, "", "", false);
            _chkSysLocale = NewBilingualCheck(cardReg, "Fix Garbled Arabic in Older Programs (Non-Unicode)",  "إصلاح الحروف العربية الغريبة في البرامج والملفات القديمة", 47, 0, true,
                "Fixes unreadable symbols (?????) when opening older Arabic files, subtitles, or programs without changing Windows Display Language (takes effect after restart).",
                "يحل مشكلة ظهور رموز وعلامات استفهام بدل الكلام العربي في البرامج والترجمة القديمة بدون تغيير لغة عرض الويندوز (يظهر مفعوله بعد إعادة التشغيل).", false);
            _chkArabicKb  = NewBilingualCheck(cardReg, "Add Arabic (Egypt 101) Keyboard Only (Optional)",     "إضافة كيبورد عربي (مصر 101) فقط بدون تغيير اللغة (اختياري)", 69, 0, false,
                "Optional: adds Arabic (101) keyboard cleanly without removing existing languages and without switching Windows/Store apps to Arabic.",
                "اختياري: يضيف كيبورد الكتابة العربي فقط بدون حذف أي لغة حالية وبدون تحويل لغة البرامج للعربي.", false);
            _chkKeyFix    = NewBilingualCheck(cardReg, "iBOGY Assist (Keyboard + Net Speed, Recommended)", "أداة iBOGY Assist (الكيبورد + سرعة النت، موصى به)", 91, 0, true,
                "Recommended: starts iBOGY Assist quietly with Windows. Converts mistyped Arabic/English text (Ctrl + ~) and shows your live Internet speed on the taskbar.",
                "موصى به: يشغّل أداة iBOGY Assist تلقائياً مع الويندوز بهدوء. تصحيح الكلام المعكوس (Ctrl + ذ) وإظهار سرعة الإنترنت في شريط المهام.", false);

            _chkBetaUpload = NewBilingualCheck(cardReg, "Help improve iBOGY (send anonymous error log)", "المساعدة في تحسين iBOGY (إرسال تقرير أخطاء مجهول)", 116, 0, true, GetBetaPrivacyText(false), GetBetaPrivacyText(true), true);
            _btnBetaInfo = new Button
            {
                Text = "!",
                UseMnemonic = false,
                Location = new Point(458, 116),
                Size = new Size(19, 19),
                FlatStyle = FlatStyle.Flat,
                BackColor = cOrange,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.0f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                TabStop = false
            };
            _btnBetaInfo.FlatAppearance.BorderSize = 0;
            _btnBetaInfo.Click += (s, e) => ShowMsg(GetBetaPrivacyText(false), GetBetaPrivacyText(true), "Beta Report Privacy", "خصوصية تقرير النسخة التجريبية", MessageBoxButtons.OK, MessageBoxIcon.Information);
            cardReg.Controls.Add(_btnBetaInfo);

            NewBilingualMutedLabel(cardReg,
                _profile.IsWin11 ? "Win 11: Full Classic Right-Click Menu + Clock Seconds (Applied Live!)" : "Windows 10 detected — Classic Right-Click & Clock Seconds supported",
                _profile.IsWin11 ? "ويندوز ١١: قائمة كليك يمين الكاملة والثواني تتفعل فوراً بدون ريستارت" : "تم التعرف على نسخة ويندوز ١٠ — إعدادات الساعة والأداء جاهزة",
                10, 144, 466, 20, 7.6f);

            Panel cardDebloat = NewBilingualCard(_pnlOpt, "Remove Extra Unused Apps", "حذف التطبيقات الزائدة", 16, 360, 486, 78,
                "Makes your PC lighter by removing unused pre-installed bloatware and OneDrive cleanly (with zero forced Policies banners!).\r\nDoes NOT touch Paint, Calculator, Photos, Snipping Tool, Sound Recorder, or Phone Link!\r\nWant to pick exact apps manually? Use Tab 2 -> Remove Bloatware (Choose Apps).",
                "يخفّف الويندوز بحذف التطبيقات الزائدة و OneDrive بنظافة (بدون إضافة سياسات تسبب رسالة يديره المؤسسة!).\r\nولا يلمس نهائياً: الرسام، الآلة الحاسبة، الصور، أداة القص، مسجل الصوت، أو ربط الهاتف!\r\nولو عايز تختار بنفسك إيه اللي يتمسح، افتح التاب التاني ← حذف البرامج الزائدة (اختيار يدوي).");
            _chkDebloat = NewBilingualCheck(cardDebloat, "Remove Unused Pre-installed Windows Apps (Safe Auto)", "حذف التطبيقات الزائدة من الويندوز (تلقائي آمن)", 26, 0, true, "", "", false);
            NewBilingualMutedLabel(cardDebloat,
                "Keeps Paint, Snipping Tool, Sound Recorder, Calculator & Photos safe  |  Manual picker in Tab 2",
                "يحافظ تماماً على الرسام وأداة القص ومسجل الصوت والحاسبة والصور  |  الاختيار اليدوي في التاب التاني",
                10, 52, 466, 20, 7.5f);

            // === RIGHT COLUMN (x = 518, w = 486, h = 438) ===
            Panel cardTasks = NewBilingualCard(_pnlOpt, "Speed Up, Clean & Repair PC", "تنظيف وتسريع وإصلاح الجهاز", 518, 0, 486, 256,
                "Complete performance & repair checklist:\r\n- Fix Stopped Services also resets forced 'Managed by your organization' policies and restores Microsoft Store on LTSC/Custom Windows.\r\n- Restore Classic Start Menu List switches Win11 Category squares into a clean alphabetical A-Z list (Pinned + All Apps, zero ads).\r\n- Restore Classic Volume Mixer restores Win7/10 taskbar mixer on Win10 and adds native right-click Classic Volume Mixer on Win11.",
                "قائمة التنظيف والتسريع والإصلاح الشاملة:\r\n• إصلاح النسخ المعدّلة يعيد الخدمات ويزيل قيود «يديره المؤسسة» ويثبّت متجر مايكروسوفت لو ناقص.\r\n• ترتيب قائمة ابدأ يحوّل المربعات لقائمة حروف A-Z مرتبة مع البرامج المثبّتة فقط ويشيل الإعلانات.\r\n• مكسر الصوت القديم يرجّع مكسر ويندوز 7/10 على ويندوز 10 ويضيف اختصاراً أصلياً في كليك يمين ويندوز 11.");
            _chkSvcFix       = NewBilingualCheck(cardTasks, "Fix Stopped Windows Services, Policies & Store (Custom Win)", "إصلاح الخدمات والسياسات ومتجر مايكروسوفت (للنسخ المعدلة)", 26, 0, _profile.IsLTSC,
                "Repairs 37 core services, clears forced 'Managed by your organization' policies back to stock defaults, and installs Microsoft Store if missing.",
                "يصلح 37 خدمة أساسية ويزيل قيود «يديره المؤسسة» لوضع الويندوز الأصلي ويثبّت متجر مايكروسوفت لو ناقص.", false);
            _chkRepair       = NewBilingualCheck(cardTasks, "Deep Windows File Repair (Slow: 10-30 min)",                  "إصلاح ملفات الويندوز التالفة (بطيء: ١٠-٣٠ د)",            50, 0, false,
                "Checks Windows system files (DISM + SFC) and fixes corrupted ones. Takes 10 to 30 minutes — leave unchecked if your PC works fine!",
                "يفحص ملفات الويندوز نفسها ويصلّح التالف منها. يستغرق ١٠-٣٠ دقيقة — اتركه غير مفعّل لو جهازك يعمل بشكل طبيعي!", false);
            _chkClean        = NewBilingualCheck(cardTasks, "Clean Junk Temp Files & Refresh Browser Net",                 "تنظيف الملفات المؤقتة وتنشيط تصفح الإنترنت",             74, 0, true,
                "Frees up space by deleting leftover temporary files and refreshes stuck website connections.",
                "يحذف الملفات المؤقتة الزائدة لتوفير مساحة وينشّط اتصال المتصفح بالمواقع.", false);
            _chkIPv6         = NewBilingualCheck(cardTasks, "Turn Off Unused Old Network Settings (Prefer IPv4)",          "إيقاف إعدادات الشبكة القديمة غير المستخدمة (تفضيل IPv4)", 98, 0, true,
                "Applies Microsoft KB929852 (Prefer IPv4 over IPv6) to speed up browsing on IPv4 ISPs while keeping WSL2 healthy.",
                "يفعّل تفضيل IPv4 القياسي من مايكروسوفت لتسريع فتح المواقع وتقليل التأخير.", false);
            _chkNet          = NewBilingualCheck(cardTasks, "Boost Wi-Fi & Cable Browsing Speed",                          "تسريع استجابة الواي فاي وكابل الإنترنت",                 122, 0, true,
                "Stops Windows from weakening your Wi-Fi/LAN adapter to save power and speeds up loading web pages.",
                "يمنع الويندوز من إضعاف إشارة الواي فاي والكابل لتوفير الطاقة ويسرّع فتح الصفحات.", false);
            _chkTweaks       = NewBilingualCheck(cardTasks, "Hide Start Menu Ads & Boost Desktop Speed",                   "إخفاء إعلانات ابدأ وتفعيل أقصى سرعة للمكتبي",            146, 0, true,
                "Hides Start Menu recommendations (keeping File Explorer Recent Files working) and enables Ultimate Performance on Desktop PCs.",
                "يخفي الاقتراحات المزعجة من قائمة ابدأ (مع بقاء الملفات الأخيرة شغالة) ويفعّل Ultimate Performance للديسكتوب.", false);
            _chkClassicStart = NewBilingualCheck(cardTasks, "Restore Classic Start Menu List (A-Z List, No Squares/Ads)",  "إرجاع قائمة ابدأ القديمة (قائمة حروف بلا مربعات وإعلانات)", 170, 0, false,
                "Switches Windows 11 Start Menu from Category squares to a clean alphabetical A-Z List with Pinned apps only and zero Microsoft ads.",
                "يحوّل قائمة ابدأ في ويندوز 11 من المربعات لقائمة برامج بالحروف A-Z مع البرامج المثبّتة فقط ويزيل كل الإعلانات والاقتراحات.", false);
            _chkOldVolMixer  = NewBilingualCheck(cardTasks, "Restore Classic Volume Mixer (Win7/10 Style)",                "إرجاع مكسر الصوت القديم (ستايل ويندوز 7 و 10)",          194, 0, false,
                "Optional (OFF by default): restores classic Win7 taskbar volume slider on Windows 10, and adds native 'Classic Volume Mixer' (SndVol.exe) to Desktop right-click menu on Windows 11.",
                "اختياري (غير مفعّل افتراضياً): يرجّع مكسر الصوت الكلاسيكي في شريط المهام على ويندوز 10، ويضيف اختصار «Classic Volume Mixer» أصلي في كليك يمين سطح المكتب على ويندوز 11.", false);
            _chkRenameC      = NewBilingualCheck(cardTasks, "Rename Main Drive (C:) to \"iBogy\"",                         "تسمية القرص الرئيسي باسم المحل (iBogy)",                 218, 0, false,
                "Optional: changes the name of drive C: in 'This PC' to iBogy (unchecked by default).",
                "اختياري: يغيّر اسم القرص الرئيسي داخل جهاز الكمبيوتر (غير مفعّل افتراضياً).", false);

            Panel cardInst = NewBilingualCard(_pnlOpt, "Essential Programs & Support Files", "البرامج الأساسية وملفات التشغيل", 518, 264, 486, 174,
                "Installs everyday programs (Google Chrome, WinRAR, 7-Zip, VLC Player, IDM, UltraViewer, MySQL ODBC) PLUS all official Microsoft support files (Visual C++ 2005-2022, .NET 5-10 x64/x86, DirectX, VSTO, MSXML 4 & 6, WebView2) online or automatically from a local USB 'Installers' folder.",
                "يثبّت البرامج الأساسية (Chrome و WinRAR و 7-Zip و VLC و IDM و UltraViewer و MySQL) مع جميع حزم مايكروسوفت الرسمية (Visual C++ و .NET و DirectX و MSXML) أونلاين أو تلقائياً من فولدر Installers لو موجود على فلاشة جنب البرنامج.");
            _chkInstall    = NewBilingualCheck(cardInst, "Install Essential Apps & Program Support Files", "تثبيت البرامج الأساسية وملفات تشغيل البرامج",      25, 0,  true, "", "", false);
            _chkWinget     = NewBilingualCheck(cardInst, "Download Official Versions from Makers",         "التحميل المباشر من المواقع الرسمية للشركات",       48, 16, true, "", "", false);
            _chkOnline     = NewBilingualCheck(cardInst, "Install Phone Video Playback Support",           "تثبيت داعم تشغيل فيديوهات الموبايل الحديثة",       71, 16, true,
                "Allows Windows to play high-quality videos recorded on iPhones and modern Android phones.",
                "يجعل الويندوز يشغّل الفيديوهات عالية الجودة المصوّرة بالموبايلات الحديثة والآيفون بدون مشاكل.", false);
            _chkOemDrivers = NewBilingualCheck(cardInst, "Open Official PC Drivers Site (After Chrome)",   "فتح موقع تعريفات الجهاز الرسمي (بعد Chrome)",      94, 16, true,
                "After Google Chrome finishes installing, reads your PC/Laptop Service Tag, Serial Number, or Motherboard Model, copies it to clipboard, and opens your manufacturer's official drivers page in Chrome.",
                "بعد انتهاء تثبيت Google Chrome، يقرأ البرنامج تلقائياً الـ Service Tag أو السيريال أو موديل الماذربورد/اللابتوب وينسخه ويفتح موقع التعريفات الرسمي لشركة جهازك مباشرة داخل Chrome.", false);
            _chkDevTools   = NewBilingualCheck(cardInst, "Developer Tools (.NET SDK 10/11, Git, Python, Java, Node)", "أدوات المبرمجين (Git، بايثون، جافا، نود، .NET 10/11)", 117, 16, false,
                "Optional (~700 MB download): installs programming tools (.NET SDK 10 & 11, Git, GitHub CLI, Python, Java JDK, Node.js LTS & ADB). Leave unchecked for regular home or office PCs!",
                "اختياري: يثبّت أدوات البرمجة والتطوير (.NET SDK 10 و 11 و Git و GitHub CLI وبايثون وجافا ونود و ADB). اتركه غير مفعّل لأجهزة البيت أو المكتب العادية!", false);
            _lblDetected = NewLabel(cardInst, "", 12, 144, new Font("Segoe UI", 7.8f), cOrange, false, 462, 20);
            _chkInstall.CheckedChanged += (s, e) =>
            {
                _chkOnline.Enabled = _chkInstall.Checked;
                _chkWinget.Enabled = _chkInstall.Checked;
                _chkDevTools.Enabled = _chkInstall.Checked;
            };

            // ---- Tab 2 Container: Manual Tools & Repair (y = 96, h = 476) ----
            BuildManualToolsTab();

            // ---- Tab 3 Container: Mobile Software Technicians (y = 96, h = 476) ----
            BuildMobileTechTab();

            // ---- Bottom Action Bar + Progress + Log (y = 576 .. 754) ----
            _btnStart = NewBilingualButton(this, "START NOW", "ابدأ التنفيذ الآن", 16, 578, 220, 32, cOrange, 9.5f, false, "", "");
            _btnExit  = NewBilingualButton(this, "Exit", "خروج", 246, 578, 96, 32, Color.Gray, 9.2f, true, "", "");

            _lblStatus  = NewLabel(this, "", 354, 584, new Font("Segoe UI Semibold", 8.9f), _cText, false, 582, 20);
            _lblPercent = NewLabel(this, "0%", 940, 584, new Font("Segoe UI Semibold", 9.0f), cOrange, false, 64, 20);
            _lblPercent.TextAlign = ContentAlignment.MiddleRight;

            _progressBar = new ProgressBar { Location = new Point(16, 615), Size = new Size(988, 12), Minimum = 0, Maximum = 100, Style = ProgressBarStyle.Continuous };
            Controls.Add(_progressBar);

            _logBox = new RichTextBox { Location = new Point(16, 631), Size = new Size(988, 102), BorderStyle = BorderStyle.FixedSingle, ReadOnly = true, Font = new Font("Consolas", 8.5f), RightToLeft = RightToLeft.No };
            Controls.Add(_logBox);

            _lblFooter = NewLabel(this, "", 16, 736, new Font("Segoe UI", 7.9f), _cMuted, false, 988, 17);
            _lblFooter.AutoEllipsis = true;

            // ---- Wire Presets ----
            _btnPresetFull.Click += (s, e) =>
            {
                _skipWinUpdateOnRun = false;
                _rbWUOn.Checked = true;
                _chkEgypt.Checked = true; _chkSysLocale.Checked = true; _chkArabicKb.Checked = false; _chkKeyFix.Checked = true;
                _chkSvcFix.Checked = _profile.IsLTSC; _chkRepair.Checked = false; _chkClean.Checked = true;
                _chkIPv6.Checked = true; _chkNet.Checked = true; _chkTweaks.Checked = true;
                _chkClassicStart.Checked = false; _chkOldVolMixer.Checked = false; _chkRenameC.Checked = false;
                _chkDebloat.Checked = true;
                _chkInstall.Checked = true; _chkOnline.Checked = true; _chkWinget.Checked = true; _chkOemDrivers.Checked = true; _chkDevTools.Checked = false;
                _logger.SetStatus(T("Full Setup selected - click START NOW.", "تم اختيار وضع الإعداد الكامل — اضغط ابدأ التنفيذ الآن."));
                _logger.Info("Preset selected: Full Setup.");
            };
            _btnPresetApps.Click += (s, e) =>
            {
                _skipWinUpdateOnRun = true;
                _chkEgypt.Checked = false; _chkSysLocale.Checked = false; _chkArabicKb.Checked = false;
                _chkSvcFix.Checked = false; _chkRepair.Checked = false;
                _chkClean.Checked = false; _chkIPv6.Checked = false; _chkNet.Checked = false;
                _chkTweaks.Checked = false; _chkClassicStart.Checked = false; _chkOldVolMixer.Checked = false;
                _chkRenameC.Checked = false; _chkDebloat.Checked = false;
                _chkInstall.Checked = true; _chkOnline.Checked = true; _chkWinget.Checked = true; _chkOemDrivers.Checked = false; _chkDevTools.Checked = false;
                _logger.SetStatus(T("Apps Only selected (Windows Update untouched) - click START NOW.", "تم اختيار وضع البرامج فقط (بدون تغيير تحديثات الويندوز) — اضغط ابدأ التنفيذ الآن."));
                _logger.Info("Preset selected: Apps Only.");
            };
            _btnPresetLtsc.Click += (s, e) =>
            {
                _skipWinUpdateOnRun = false;
                _rbWUOn.Checked = true;
                _chkEgypt.Checked = true; _chkSysLocale.Checked = true; _chkArabicKb.Checked = false; _chkKeyFix.Checked = true;
                _chkSvcFix.Checked = true; _chkRepair.Checked = false; _chkClean.Checked = true;
                _chkIPv6.Checked = true; _chkNet.Checked = true; _chkTweaks.Checked = true;
                _chkClassicStart.Checked = false; _chkOldVolMixer.Checked = false; _chkRenameC.Checked = false;
                _chkDebloat.Checked = false;
                _chkInstall.Checked = true; _chkOnline.Checked = true; _chkWinget.Checked = true; _chkOemDrivers.Checked = true; _chkDevTools.Checked = false;
                _logger.SetStatus(T("Fix Lite Windows selected (Services + Policies + Store) - click START NOW.", "تم اختيار وضع إصلاح النسخ المعدلة (الخدمات + السياسات + المتجر) — اضغط ابدأ التنفيذ الآن."));
                _logger.Info("Preset selected: Fix Lite / Modified Windows.");
            };
            _btnVirusRescue.Click += async (s, e) => await RunVirusRescueWorkflowAsync();
            _btnOpenLogTop.Click += (s, e) => { try { Process.Start("notepad.exe", "\"" + _logger.LogFile + "\""); } catch { } };
            _btnUploadTop.Click += (s, e) =>
            {
                if (_running) return;
                LogUploadService.ShowConsentedReportDialog(this, _config, _profile, _logger, Icon, _darkMode, _arabicMode, "USER_REPORT");
            };

            _btnStart.Click += async (s, e) => await RunSelectedTasksAsync();
            _btnExit.Click  += (s, e) => { if (!_running) Close(); };
        }

        // =========================================================================
        // TAB 2: MANUAL TOOLS & REPAIR (Dedicated Spacious Instant-Action Toolkit)
        // =========================================================================
        private void BuildManualToolsTab()
        {
            _pnlTabManual = new Panel { Location = new Point(0, 96), Size = new Size(1020, 476), BackColor = Color.Transparent, Visible = false };
            Controls.Add(_pnlTabManual);

            // Top sleek banner (y = 0, h = 42)
            Panel pnlBanner = NewBilingualCard(_pnlTabManual, "One-Click Instant Manual Tools", "أدوات فورية تعمل مباشرة بضغطة واحدة", 16, 0, 988, 44, "", "");
            NewBilingualMutedLabel(pnlBanner,
                "Every tool below runs immediately without changing your Tab 1 checklist. Safe with Windows Antivirus ON.",
                "كل أداة بالأسفل تعمل فوراً بضغطة واحدة بدون تغيير اختيارات التبويب الأول — آمنة تماماً مع تشغيل الحماية.",
                12, 23, 960, 17, 7.8f);

            // === COLUMN 1 (x = 16, y = 52, w = 316, h = 424): Security, Network & Quick Utilities ===
            Panel cardUtil = NewBilingualCard(_pnlTabManual, "Security, Network & Utilities", "الأمان والشبكة وأدوات سريعة", 16, 52, 316, 424, "", "");

            Button btnOpenCurrentAv = NewBilingualButton(cardUtil, "Open Current Antivirus", "فتح برنامج الحماية الحالي", 14, 34, 288, 38, cGreen, 8.6f, false,
                "Detects your active antivirus (Windows Defender or third-party) and opens it directly. If a third-party AV is active, explains why built-in Defender + Safe Exclusions is recommended.",
                "يكتشف برنامج الحماية الفعّال على جهازك ويفتحه مباشرة. ولو فيه أنتي فيروس خارجي ينصحك باستخدام حماية الويندوز الأصلية مع استثناء ألعابك وبرامجك بأمان.");
            Button btnManSync  = NewBilingualButton(cardUtil, "Fix Clock Time",    "ضبط الوقت الآن",    14,  84, 288, 34, cOrange,    8.4f, false, "", "");
            Button btnManDns   = NewBilingualButton(cardUtil, "Refresh Internet",  "تنشيط الإنترنت",    14, 130, 288, 34, Color.Gray, 8.4f, true,
                "Fixes websites failing to open in Chrome when Wi-Fi is connected (flushes DNS & resets Winsock).",
                "يحل مشكلة عدم فتح المواقع في المتصفح رغم أن الواي فاي متصل.");
            Button btnManExp   = NewBilingualButton(cardUtil, "Refresh Taskbar",   "تنشيط سطح المكتب",  14, 176, 288, 34, Color.Gray, 8.4f, true,
                "Refreshes your desktop and bottom taskbar immediately if they freeze, without restarting your PC.",
                "ينشّط سطح المكتب وشريط المهام بالأسفل فوراً لو علّقوا بدون إعادة تشغيل الجهاز.");
            Button btnOpenWU   = NewBilingualButton(cardUtil, "Open Win Update",   "فتح التحديثات",     14, 222, 288, 34, cTeal,      8.4f, false, "", "");
            Button btnOpenDev  = NewBilingualButton(cardUtil, "Device Manager",    "إدارة الأجهزة",     14, 268, 288, 34, cTeal,      8.4f, false, "", "");
            Button btnOpenLogs = NewBilingualButton(cardUtil, "Open Logs Folder",  "مجلد التقارير",     14, 314, 288, 34, Color.Gray, 8.4f, true, "", "");

            NewBilingualMutedLabel(cardUtil,
                "Tip: Click (!) on any button for a clear plain-language explanation.",
                "نصيحة: اضغط على علامة (!) على أي زر لعرض شرح مبسّط قبل التشغيل.",
                14, 366, 288, 42, 7.6f);

            // === COLUMN 2 (x = 342, y = 52, w = 336, h = 424): Windows Repair, Policies & Store ===
            Panel cardRep = NewBilingualCard(_pnlTabManual, "Windows Repair, Policies & Store", "إصلاح الويندوز والسياسات والمتجر", 342, 52, 336, 424, "", "");

            Button btnManSvcFix = NewBilingualButton(cardRep, "Fix Services (Custom / LTSC)", "إصلاح الخدمات الموقوفة", 14, 34, 308, 38, cPurple, 8.6f, false,
                "Repairs 37 stopped Windows services, resets forced Windows policies, and restores Microsoft Store if missing.",
                "يعيد تشغيل 37 خدمة موقوفة في النسخ المعدّلة ويزيل قيود السياسات ويثبّت متجر مايكروسوفت لو ناقص.");
            Button btnManResetPol = NewBilingualButton(cardRep, "Reset Windows Policies (Fix Org Lock)", "إزالة قيود «يديره المؤسسة» (Reset Policies)", 14, 84, 308, 38, cOrangeDeep, 8.4f, false,
                "Removes forced Windows policy keys causing 'Some of these settings are managed by your organization' across Notifications, Update, Privacy & Security — returning Windows to clean stock defaults without touching personal files or preferences!",
                "يزيل قيود السياسات الإجبارية التي تُظهر رسالة «تتم إدارة بعض الإعدادات بواسطة مؤسستك» في الإشعارات والتحديثات والحماية، ويرجّع الويندوز لوضعه الأصلي بدون مسح أي ملفات أو تفضيلات!");
            Button btnManStore = NewBilingualButton(cardRep, "Install or Repair Microsoft Store", "تثبيت أو إصلاح متجر مايكروسوفت", 14, 134, 308, 38, Color.FromArgb(0, 120, 212), 8.5f, false,
                "Fixes Microsoft Store when it won't open, or installs it cleanly if your Windows copy doesn't have it.",
                "يصلّح متجر مايكروسوفت لو مش بيفتح معاك، أو يحمّله ويثبّته من جديد لو مش موجود في نسختك.");
            Button btnManSysRep = NewBilingualButton(cardRep, "Deep Windows File Repair (Slow: 10-30 min)", "إصلاح ملفات الويندوز التالفة (بطيء: ١٠-٣٠ د)", 14, 184, 308, 38, Color.FromArgb(190, 108, 0), 8.2f, false,
                "Scans Windows itself (DISM + SFC) and fixes damaged system files. Takes 10 to 30 minutes — run only if Windows has errors!",
                "يفحص ملفات نظام الويندوز ويصلّح التالف منها. قد يستغرق ١٠ إلى ٣٠ دقيقة — شغّله فقط لو الويندوز به مشاكل!");
            Button btnManStartList = NewBilingualButton(cardRep, "Restore Classic Start Menu List", "ترتيب قائمة ابدأ (قائمة حروف بلا إعلانات)", 14, 234, 308, 38, cTeal, 8.4f, false,
                "Switches Windows 11 Start Menu from grouped Category squares into a clean A-Z alphabetical list (Pinned + All Apps) and removes Microsoft ads/suggestions immediately without rebooting.",
                "يحوّل قائمة ابدأ في ويندوز 11 من المربعات لقائمة برامج بالحروف A-Z (المثبّتة + قائمة الكل) ويزيل إعلانات واقتراحات مايكروسوفت فوراً بدون ريستارت.");
            Button btnManUpdateApps = NewBilingualButton(cardRep, "Update Installed Apps (Selective)...", "تحديث البرامج المثبتة (اختيار يدوي)...", 14, 282, 308, 38, Color.FromArgb(44, 128, 72), 8.4f, false,
                "Checks installed winget apps and lets you choose exactly which ones to update — with a crack/activation warning so IDM, Spotify, WinRAR, or patched apps stay untouched unless you check them!",
                "يفحص التحديثات المتاحة للبرامج المثبتة ويخليك تختار بنفسك ما تريد تحديثه فقط، مع تحذير واضح لحماية البرامج المفعّلة بكراك أو باتش!");
            Button btnManStartup = NewBilingualButton(cardRep, "Startup Apps Manager...", "إدارة برامج بداية التشغيل...", 14, 330, 308, 38, Color.FromArgb(72, 82, 108), 8.5f, false,
                "Full transparent control over ALL Windows startup apps (including iBOGY Assist itself) using Windows' safe, reversible StartupApproved toggle.",
                "تحكم كامل في كل برامج بداية التشغيل (بما فيها iBOGY Assist نفسه) بطريقة آمنة وقابلة للإرجاع في أي وقت.");

            NewBilingualMutedLabel(cardRep,
                "All repair actions preserve your personal files, photos, browsers, and Default Apps (like WinRAR).",
                "جميع أدوات الإصلاح تحافظ بالكامل على ملفاتك الشخصية وصورك وبرامجك الافتراضية (مثل WinRAR).",
                14, 376, 308, 40, 7.6f);

            btnManUpdateApps.Click += (s, e) =>
            {
                using (UpdateAppsDialog udlg = new UpdateAppsDialog(_appDir, _logger, Icon, _darkMode, _arabicMode))
                    udlg.ShowDialog(this);
            };
            btnManStartup.Click += (s, e) =>
            {
                using (StartupManagerDialog sdlg = new StartupManagerDialog(_logger, Icon, _darkMode, _arabicMode))
                    sdlg.ShowDialog(this);
            };

            // === COLUMN 3 (x = 688, y = 52, w = 316, h = 424): Apps, Exclusions, Tools & Wallpaper ===
            Panel cardApps = NewBilingualCard(_pnlTabManual, "Apps, Tools & Wallpaper", "البرامج والأدوات والخلفية", 688, 52, 316, 424, "", "");

            Button btnManDebloat = NewBilingualButton(cardApps, "Bloatware & Deep Uninstall...", "الـ Bloatware والحذف العميق...", 14, 34, 288, 36, cRed, 8.3f, false,
                "Opens an interactive list of installed Windows apps so you choose exactly what to remove and what to keep — with an optional Deep Clean mode to permanently prevent Windows from reinstalling removed apps!",
                "يفتح قائمة بجميع تطبيقات الويندوز المثبّتة لتختار بنفسك ما تحذفه وما تتركه، مع خيار «تنظيف عميق (Deep Clean)» لمسح حزمة النظام ومنع الويندوز من إرجاعها نهائياً!");
            Button btnOemDrivers = NewBilingualButton(cardApps, "Official PC Drivers (Service Tag)...", "تعريفات الجهاز الرسمية (تلقائي)...", 14, 78, 288, 36, Color.FromArgb(0, 120, 212), 8.4f, false,
                "Detects your PC/Laptop Brand, Model, Service Tag / Serial Number, and missing Device Manager drivers — then opens the official manufacturer drivers website directly in Chrome with zero bloated apps.",
                "يكتشف نوع وموديل الجهاز والسيريال (Service Tag) وأي تعريفات ناقصة في إدارة الأجهزة — ويفتح صفحة التعريفات الرسمية مباشرة داخل Chrome بدون برامج ثقيلة.");
            Button btnWifiBackup = NewBilingualButton(cardApps, "Wi-Fi Networks Backup & Restore...", "نسخ واسترجاع شبكات الواي فاي...", 14, 122, 288, 36, cTeal, 8.3f, false,
                "Saves your saved Wi-Fi networks before formatting Windows using official Windows WLAN API and restores them in 1 click after fresh setup (never displays passwords on screen).",
                "يحفظ شبكات الواي فاي المحفوظة قبل الفورمات باستخدام واجهة الويندوز الرسمية ويسترجعها بضغطة واحدة بعد الويندوز (بدون عرض كلمات المرور على الشاشة).");
            Button btnUBlockLite = NewBilingualButton(cardApps, "uBlock Origin Lite (Chrome AdBlock)", "مانع الإعلانات uBlock Origin Lite", 14, 166, 288, 36, Color.FromArgb(168, 36, 48), 8.2f, false,
                "Opens the official Chrome Web Store page for uBlock Origin Lite cleanly — zero forced browser policies and zero 'Managed by your organization' banners.",
                "يفتح صفحة إضافة uBlock Origin Lite الرسمية في متجر كروم مباشرة بدون فرض أي سياسات أو رسالة «يديره المؤسسة».");
            Button btnManExcl = NewBilingualButton(cardApps, "Saved Exclusions Archive", "أرشيف الاستثناءات المحفوظة", 14, 210, 288, 36, cOrangeDeep, 8.3f, false,
                "View folders allowed in Windows Defender, or restore your trusted games and programs in 1 click after running a Virus Scan.",
                "عرض المجلدات المسموح لها في الحماية، أو استرجاع برامجك وألعابك الموثوقة بضغطة واحدة بعد انتهاء فحص الفيروسات.");
            Button btnOpenAct = NewBilingualButton(cardApps, "Windows Activation Status", "تفعيل الويندوز الأصلي", 14, 254, 288, 36, Color.FromArgb(30, 158, 82), 8.3f, false,
                "Check if your Windows copy is activated, or open official Windows Activation settings.",
                "معرفة هل نسخة الويندوز مفعّلة أم لا، وفتح إعدادات التفعيل الرسمية للويندوز.");
            Button btnWallpaper = NewBilingualButton(cardApps, "Set iBOGY HD Wallpaper...", "تعيين خلفية iBOGY للشاشة...", 14, 298, 288, 36, cOrange, 8.4f, false,
                "Preview and set the official ultra-crisp iBOGY wallpaper auto-fitted to your exact screen resolution (HD, Full HD, 16:10, 2K, Ultrawide, or 4K), or save all 7 resolutions as PNGs.",
                "معاينة وتعيين خلفية iBOGY الرسمية عالية الجودة مضبوطة تلقائياً على دقة شاشتك (HD / Full HD / 16:10 / 2K / Ultrawide / 4K)، أو حفظ حزمة الـ 7 مقاسات على جهازك.");
            Button btnKeyFix = NewBilingualButton(cardApps, "Launch iBOGY Assist (Tray Tool)", "تشغيل أداة iBOGY Assist", 14, 342, 288, 36, cTeal, 8.3f, false,
                "Installs & activates iBOGY Assist in your System Tray: instant Arabic/English keyboard fixer (Ctrl + ~) + live taskbar Internet speed monitor!",
                "يفعّل أداة iBOGY Assist جنب الساعة: تصحيح الكلام المعكوس (Ctrl + ذ) + عداد سرعة الإنترنت في شريط المهام!");

            NewBilingualMutedLabel(cardApps,
                "Mobile USB Drivers & Fix MTP -> Tab 3.",
                "تعريفات الموبايل و Fix MTP ← التبويب الثالث.",
                14, 386, 288, 30, 7.6f);

            btnOemDrivers.Click += (s, e) =>
            {
                using (OemDriversDialog odlg = new OemDriversDialog(_logger, Icon, _darkMode, _arabicMode))
                    odlg.ShowDialog(this);
            };
            btnWifiBackup.Click += (s, e) =>
            {
                using (WifiBackupDialog wdlg = new WifiBackupDialog(_appDir, _logger, Icon, _darkMode, _arabicMode))
                    wdlg.ShowDialog(this);
            };
            btnUBlockLite.Click += (s, e) =>
            {
                bool usedChrome;
                bool ok = OemDriversHelper.OpenUrlPreferChrome(OemDriversHelper.UBlockLiteStoreUrl, out usedChrome);
                if (ok)
                {
                    _logger.Ok("Opened uBlock Origin Lite Chrome Web Store page (" + (usedChrome ? "Chrome" : "Browser") + ").");
                    SetBilingualStatus("Opened uBlock Origin Lite in Chrome.", "تم فتح صفحة إضافة uBlock Origin Lite في المتصفح.");
                }
            };

            // ---- Wire Tab 2 Manual Actions ----
            btnOpenCurrentAv.Click += (s, e) => OpenCurrentAntivirusInteractive();
            btnManSync.Click  += async (s, e) => await RunManualAsync("Fix System Clock Time", () => SystemTasks.SyncTimeNowAsync(_logger));
            btnManDns.Click   += async (s, e) => await RunManualAsync("Refresh Internet Connection", () => SystemTasks.FlushDnsAndWinsockAsync(_logger));
            btnManExp.Click   += async (s, e) => await RunManualAsync("Refresh Desktop & Taskbar", () => Task.Run(() => RefreshDesktopShellOnce()));
            btnOpenWU.Click   += (s, e) => { try { Process.Start(new ProcessStartInfo("ms-settings:windowsupdate") { UseShellExecute = true }); } catch { } };
            btnOpenDev.Click  += (s, e) => { try { Process.Start(new ProcessStartInfo("devmgmt.msc") { UseShellExecute = true }); } catch { } };
            btnOpenLogs.Click += (s, e) => { try { Process.Start("explorer.exe", "/select,\"" + _logger.LogFile + "\""); } catch { } };

            btnManSvcFix.Click += async (s, e) => await RunManualAsync("Fix Services, Policies & Store", () => SystemTasks.RepairBrokenServicesAsync(_autoLocalDir, _config.InstallersDriveFolderUrl, _profile, _logger, true));
            btnManResetPol.Click += async (s, e) =>
            {
                if (ShowMsg(
                    "Reset forced Windows policies back to clean stock defaults?\r\n\r\n- Clears 'Some of these settings are managed by your organization' banners across Notifications, Update, Privacy & Defender.\r\n- Never deletes your personal files, installed programs, or preferences.",
                    "هل تريد إزالة قيود السياسات الإجبارية وإرجاع إعدادات الويندوز للوضع الأصلي النظيف؟\r\n\r\n• يزيل رسالة «تتم إدارة بعض الإعدادات بواسطة مؤسستك» من الإشعارات والتحديثات والحماية.\r\n• لا يمس ملفاتك الشخصية أو برامجك أو تفضيلاتك نهائياً.",
                    "Reset Windows Policies", "إزالة قيود السياسات الإجبارية", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    await RunManualAsync("Reset Forced Windows Policies", () => SystemTasks.ResetForcedWindowsPoliciesAsync(_logger));
                }
            };
            btnManStore.Click += async (s, e) =>
            {
                if (_running) return;
                bool ok = false;
                await RunManualAsync("Install or Repair Microsoft Store", async () =>
                {
                    ok = await SystemTasks.InstallOrRepairMicrosoftStoreAsync(_autoLocalDir, _config.InstallersDriveFolderUrl, _profile, _logger);
                });
                if (ok)
                {
                    if (ShowMsg(
                        "Microsoft Store was repaired/installed successfully!\r\n\r\nWould you like to open Microsoft Store now?",
                        "تم تثبيت وإصلاح متجر مايكروسوفت بنجاح!\r\n\r\nهل ترغب في فتح المتجر الآن؟",
                        "Microsoft Store Ready", "متجر مايكروسوفت جاهز", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                        try { Process.Start(new ProcessStartInfo("ms-windows-store:") { UseShellExecute = true }); } catch { }
                }
            };
            btnManSysRep.Click += async (s, e) =>
            {
                if (ShowMsg(
                    "Deep Windows File Repair scans your Windows system files and fixes any damaged ones.\r\n\r\nNOTE: This check usually takes 10 to 30 minutes depending on your PC and internet speed.\r\n\r\nStart Deep Windows File Repair now?",
                    "إصلاح ملفات الويندوز يقوم بفحص شامل لنظام الويندوز وإصلاح أي ملفات تالفة فيه.\r\n\r\nتنبيه مهم: هذه الخطوة قد تستغرق من ١٠ إلى ٣٠ دقيقة تقريباً حسب سرعة جهازك والإنترنت.\r\n\r\nهل ترغب في البدء الآن؟",
                    "Deep Windows File Repair (10-30 min)", "إصلاح ملفات الويندوز التالفة",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    await RunManualAsync("Deep Windows File Repair", () => SystemTasks.RunSystemRepairAsync(_logger));
                }
            };
            btnManStartList.Click += async (s, e) => await RunManualAsync("Restore Classic Start Menu List", () => SystemTasks.ApplyClassicStartMenuListAsync(_logger));
            btnManDebloat.Click += (s, e) =>
            {
                if (_running) return;
                using (DebloatSelectorDialog dlg = new DebloatSelectorDialog(Icon, _darkMode, _arabicMode, _logger))
                {
                    dlg.ShowDialog(this);
                }
            };
            btnManExcl.Click += (s, e) =>
            {
                if (_running) return;
                using (ExclusionsDialog dlg = new ExclusionsDialog(_logger, Icon, _darkMode, _arabicMode, true))
                    dlg.ShowDialog(this);
                UpdateLiveBadge();
            };
            btnWallpaper.Click += (s, e) => OpenWallpaperDialog(false);
            btnKeyFix.Click += async (s, e) =>
            {
                if (_running) return;
                bool ok = false;
                await RunManualAsync("iBOGY Assist", async () =>
                {
                    ok = await SystemTasks.InstallOrLaunchAssistAsync(_config, _appDir, true, false, _logger);
                });
                if (ok)
                {
                    ShowMsg(
                        "iBOGY Assist (v" + AppConfig.Version + ") is now active in your System Tray!\r\n\r\n- Select any mistyped Arabic/English text and press Ctrl + ~ (next to 1) to convert it instantly.\r\n- View live Internet speed right on your taskbar (left or right side).\r\n- Right-click the tray icon anytime for Settings, Updates, or Report a Problem.",
                        "تم تشغيل أداة iBOGY Assist (v" + AppConfig.Version + ") جنب الساعة بنجاح!\r\n\r\n• ظلّل أي نص مكتوب بلغة معكوسة واضغط Ctrl + ذ (جنب رقم 1) لتحويله فوراً.\r\n• شاهد سرعة الإنترنت مباشرة في شريط المهام.\r\n• اضغط كليك يمين على الأيقونة جنب الساعة في أي وقت لفتح الإعدادات أو التحديث أو الإبلاغ عن مشكلة.",
                        "iBOGY Assist Active", "iBOGY Assist جاهز", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            btnOpenAct.Click += (s, e) =>
            {
                using (ActivationDialog adlg = new ActivationDialog(_config, _profile.IsActivated, Icon, _darkMode, _arabicMode))
                    adlg.ShowDialog(this);
            };
        }

        private async void OpenCurrentAntivirusInteractive()
        {
            DiagnosticsService.AntivirusProductInfo av = await Task.Run(() => DiagnosticsService.GetCurrentAntivirusInfo());
            if (IsDisposed) return;
            if (av.IsDefender)
            {
                try { Process.Start(new ProcessStartInfo("windowsdefender://threat") { UseShellExecute = true }); } catch { }
                _logger.Ok("Detected active antivirus: Microsoft Defender Antivirus -> opened Windows Security.");
                SetBilingualStatus("Opened Microsoft Defender Antivirus.", "تم فتح حماية الويندوز الأصلية (Windows Defender).");
                return;
            }

            // Third-party antivirus detected -> launch it (or Windows Security Providers) & recommend built-in Windows Defender + Safe Exclusions!
            bool launched = false;
            try
            {
                if (!string.IsNullOrWhiteSpace(av.ExePath))
                {
                    string expanded = Environment.ExpandEnvironmentVariables(av.ExePath.Trim().Trim('"'));
                    if (File.Exists(expanded))
                    {
                        Process.Start(new ProcessStartInfo(expanded) { UseShellExecute = true });
                        launched = true;
                    }
                }
            }
            catch { }
            if (!launched)
            {
                try { Process.Start(new ProcessStartInfo("windowsdefender://providers") { UseShellExecute = true }); } catch { }
            }

            _logger.Info("Detected active third-party antivirus: " + av.Name);
            ShowMsg(
                string.Format("Active antivirus detected: {0}\r\n\r\nRecommendation: Built-in Windows Defender Antivirus is lighter, deeply integrated with Windows, and fully sufficient for most PCs.\r\n\r\nIf you are worried that Windows Defender might remove trusted games or programs, you can safely switch to Windows Defender and exclude only those specific folders using 'Saved Exclusions Archive' inside iBOGY!", av.Name),
                string.Format("تم اكتشاف برنامج حماية خارجي يعمل حالياً: {0}\r\n\r\nنصيحة مهمة: الأصح والأخف للويندوز إنك تشغّل حماية الويندوز الأصلية (Windows Defender)؛ ولو قلقان إنها تمسح ألعابك أو برامجك الموثوقة، نقدر نعمل لها استثناء آمن (Exclude) بضغطة واحدة من «أرشيف الاستثناءات» جوه iBOGY مع بقاء الحماية شغالة!", av.Name),
                "Current Antivirus Detected", "برنامج الحماية الحالي على جهازك",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // =========================================================================
        // TAB 2: MOBILE SOFTWARE TECHNICIANS HUB (Plain Language, Zero Tool Names!)
        // =========================================================================
        private void BuildMobileTechTab()
        {
            _pnlTabMobile = new Panel { Location = new Point(0, 96), Size = new Size(1020, 476), BackColor = Color.Transparent, Visible = false };
            Controls.Add(_pnlTabMobile);

            // Top Live Driver Signature Status Banner (y = 0, h = 54)
            _pnlSigBanner = new Panel { Location = new Point(16, 0), Size = new Size(988, 54) };
            _pnlSigBanner.Paint += (s, e) =>
            {
                using (Pen pen = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(pen, 0, 0, _pnlSigBanner.Width - 1, _pnlSigBanner.Height - 1);
                using (SolidBrush br = new SolidBrush(_sigAccentColor))
                    e.Graphics.FillRectangle(br, _arabicMode ? (_pnlSigBanner.Width - 5) : 0, 0, 5, _pnlSigBanner.Height);
            };
            _pnlTabMobile.Controls.Add(_pnlSigBanner);

            _lblSigTitle  = NewLabel(_pnlSigBanner, "", 16, 6,  new Font("Segoe UI Semibold", 9.6f), cOrange, false, 820, 22);
            _lblSigDetail = NewLabel(_pnlSigBanner, "", 16, 30, new Font("Segoe UI", 8.0f), _cMuted, false, 820, 18);
            _btnRefreshSig = NewBilingualButton(_pnlSigBanner, "Check Status", "فحص الحالة الآن", 844, 13, 132, 28, cTeal, 8.2f, false, "", "");
            _btnRefreshSig.Click += async (s, e) => await RefreshDriverSignatureBannerAsync(true);

            // CARD 1 (x = 16, y = 62, w = 316, h = 414): Driver Signature & Quick Tools
            Panel cardSig = NewBilingualCard(_pnlTabMobile, "Phone Driver Signature & Tools", "توقيع التعريفات وأدوات سريعة", 16, 62, 316, 414,
                "Why is this needed?\r\nSome older phone repair drivers do not have a Microsoft digital stamp, so Windows blocks them by default.\r\n\r\nClicking the orange button restarts your PC once into the blue startup menu (press number 7) so Windows allows them, and iBOGY reopens once automatically afterward.",
                "ليه بنحتاج الخطوة دي؟\r\nبعض تعريفات صيانة الموبايل القديمة مش مختومة من مايكروسوفت، فالويندوز بيمنع تثبيتها افتراضياً.\r\n\r\nلما تضغط الزرار البرتقالي، الجهاز هيدخل شاشة الإقلاع الزرقاء (اضغط فيها رقم ٧) عشان يسمح بالتعريفات، وبعدها البرنامج هيفتح لوحده مرة واحدة لإكمال التثبيت.");

            NewBilingualBodyLabel(cardSig,
                "Windows blocks older unsigned phone drivers by default.\r\n\r\nClick the orange button below to restart into the blue startup menu (press number 7) so Windows allows them — iBOGY will reopen once automatically after Windows starts.",
                "بيمنع الويندوز تثبيت بعض تعريفات صيانة الموبايل القديمة افتراضياً.\r\n\r\nاضغط الزرار البرتقالي بالأسفل للدخول لشاشة الإقلاع الزرقاء (واضغط رقم ٧)، وسيفتح البرنامج تلقائياً مرة واحدة بعد تشغيل الويندوز لإكمال التثبيت.",
                12, 26, 292, 110, 7.9f);

            Button btnTabDisSig = NewBilingualButton(cardSig, "Disable Driver Signature & Auto-Reopen", "تعطيل توقيع التعريفات والفتح التلقائي", 14, 142, 288, 34, cOrangeDeep, 8.2f, false,
                "Prepares Windows, sets iBOGY to reopen once after restart, and takes you to the blue startup screen (press number 7).",
                "يجهّز النظام ويضبط فتح البرنامج تلقائياً لمرة واحدة، ثم يحوّلك لشاشة الإقلاع الزرقاء للضغط على رقم ٧.");
            Button btnTabF7 = NewBilingualButton(cardSig, "Reboot to Blue Startup Menu Only", "الدخول لشاشة الإقلاع الزرقاء فقط", 14, 182, 288, 32, cPurple, 8.2f, false,
                "Restarts straight into the blue Windows startup menu ONLY without changing settings or auto-reopening iBOGY.",
                "إعادة التشغيل للدخول إلى شاشة الإقلاع الزرقاء فقط بدون تعديل أي إعدادات أو فتح تلقائي للبرنامج.");
            Button btnTabOffTest = NewBilingualButton(cardSig, "Restore Default Driver Protection", "إرجاع حماية التعريفات وإخفاء وضع الاختبار", 14, 220, 288, 30, cGreen, 8.1f, false,
                "Turns normal Windows driver protection back ON and hides the 'Test Mode' corner text if visible.",
                "يعيد حماية توقيع التعريفات لوضعها الطبيعي ويخفي الكتابة المائية لوضع الاختبار من أسفل الشاشة.");
            Button btnTabKillAdb = NewBilingualButton(cardSig, "Fix Stuck Phone Port", "فك تعليقة منفذ الموبايل", 14, 256, 140, 30, cRed, 7.9f, false,
                "Closes stuck background phone connection processes when your phone is plugged in but not detected.",
                "يقفل اتصالات الموبايل المعلّقة في الخلفية لما توصل الموبايل بالكابل وميقراش معاك.");
            Button btnTabDevMgr = NewBilingualButton(cardSig, "Device Manager", "إدارة الأجهزة", 162, 256, 140, 30, cTeal, 7.9f, false, "", "");
            Button btnTabSchoolTablet = NewBilingualButton(cardSig, "School Tablet (Remove Knox + Rename iBogy)", "تابلت المدرسة (إزالة قيود + تسمية iBogy)", 14, 292, 288, 32, cOrange, 7.7f, false,
                "Removes the 16 Samsung/Knox/supervision restrictions via ADB and renames the tablet to 'iBogy'. Requires USB Debugging ON.",
                "يزيل 16 حزمة من قيود سامسونج ونوكس والإشراف عبر ADB ويسمي التابلت iBogy. يتطلب تفعيل تصحيح أخطاء USB.");

            NewBilingualMutedLabel(cardSig, "Blue Startup Screen Steps:", "خطوات الشاشة الزرقاء بالترتيب:", 12, 332, 292, 16, 7.5f);
            _lblF7Path = NewLabel(cardSig, "Troubleshoot -> Advanced options\r\n-> Startup Settings -> Restart -> 7", 10, 350, new Font("Segoe UI Semibold", 7.4f), cOrange, false, 296, 46);
            _lblF7Path.RightToLeft = RightToLeft.No;
            _lblF7Path.TextAlign = ContentAlignment.MiddleCenter;

            // CARD 2 (x = 342, y = 62, w = 336, h = 414): Phone USB Drivers & Cable Fix
            Panel cardMobDrv = NewBilingualCard(_pnlTabMobile, "Phone USB Drivers & Cable Fix", "تعريفات الموبايل وإصلاح فصل الكابل", 342, 62, 336, 414,
                "Checks if all major phone USB drivers are installed and working on your PC, and installs or fixes any missing ones.\r\nAlso fixes modified Windows copies where a phone disconnects on the USB cable during software repair.",
                "يفحص هل تعريفات الموبايلات الأساسية مثبّتة وشغالة على جهازك أم ناقصة، ويثبّت الناقص بضغطة واحدة.\r\nكما يصلّح مشكلة نسخ الويندوز المعدّلة التي يفصل فيها الموبايل على الكابل أثناء السوفت وير.");

            NewBilingualBodyLabel(cardMobDrv,
                "Check which phone drivers are missing on your PC and install or repair them in one click:\r\n" +
                "- Apple iPhone & iPad (iTunes support)\r\n" +
                "- Samsung, Huawei, Xiaomi, Oppo & Motorola\r\n" +
                "- MediaTek, Qualcomm, Spreadtrum & Android\r\n\r\n" +
                "Also fixes USB cable drops & MTP file transfer!",
                "افحص تعريفات الموبايل الناقصة على جهازك وثبّتها أو صلّحها بضغطة واحدة:\r\n" +
                "• آيفون وآيباد وخدمات توصيل آبل\r\n" +
                "• سامسونج وهواوي وشاومي وأوبو وموتورولا\r\n" +
                "• ميدياتك وكوالكوم وسبريد وأندرويد\r\n\r\n" +
                "مع إصلاح فصل الكابل ومشكلة نقل الملفات MTP!",
                12, 26, 312, 148, 7.8f);

            _lblMobDrvSource = NewLabel(cardMobDrv, "", 12, 178, new Font("Segoe UI Semibold", 7.8f), cOrange, false, 312, 18);

            Button btnTabCheckDrv = NewBilingualButton(cardMobDrv, "Check Phone Drivers & Fix Missing", "فحص حالة التعريفات وإصلاح الناقص", 14, 202, 308, 36, cGreen, 8.8f, false,
                "Opens a clear list split into Signed vs. Unsigned drivers with checkboxes, Force Install, and Fix MTP.",
                "يفتح قائمة مقسمة لتعريفات موقّعة وغير موقّعة مع تحديد الكل، تثبيت إجباري، وإصلاح MTP.");
            Button btnTabInstallDrv = NewBilingualButton(cardMobDrv, "Install All Phone Drivers", "تثبيت جميع تعريفات الموبايل", 14, 244, 308, 36, cOrange, 8.7f, false,
                "Installs the complete phone repair driver collection automatically.",
                "يثبّت مجموعة تعريفات صيانة الموبايل الكاملة دفعة واحدة.");
            Button btnTabFixUsb = NewBilingualButton(cardMobDrv, "Fix Phone Disconnecting on USB Cable", "إصلاح فصل الموبايل أثناء التوصيل بالكابل", 14, 286, 308, 34, cTeal, 8.3f, false,
                "Fixes modified Windows copies where phones stop responding when switching modes on the same USB cable, and stops Windows from putting USB ports to sleep.",
                "يحل مشكلة النسخ المعدّلة التي يفصل فيها الموبايل على الكابل أثناء تبديل وضعه، ويمنع الويندوز من إيقاف طاقة منافذ التوصيل.");
            Button btnTabFixMtp = NewBilingualButton(cardMobDrv, "Fix MTP", "Fix MTP (إصلاح نقل الملفات)", 14, 326, 308, 34, cPurple, 8.5f, false,
                "Repairs Windows MTP (Portable Device) file transfer so phones open storage normally without affecting flashing ports.",
                "يصلّح مشكلة عدم قراءة ملفات الموبايل (MTP) على الكمبيوتر نهائياً بدون التأثير على بورتات السوفت وير.");
            Button btnTabOpenDrvDir = NewBilingualButton(cardMobDrv, "Open Local Drivers Folder", "فتح مجلد التعريفات المحلي", 14, 366, 308, 32, Color.Gray, 8.1f, true, "", "");

            // CARD 3 (x = 688, y = 62, w = 316, h = 414): Allow Safe Programs & Firewall
            Panel cardMobExcl = NewBilingualCard(_pnlTabMobile, "Allow Safe Programs & Firewall", "السماح للبرامج الآمنة وجدار الحماية", 688, 62, 316, 414,
                "Lets you keep Windows Antivirus ON safely without it deleting your trusted phone repair programs!\r\nAlso saves a permanent backup of any removed exclusions so you can restore your apps/games anytime after a Full Virus Scan.",
                "يجعلك تترك مضاد الفيروسات شغالاً بأمان بدون أن يحذف ملفات برامج الصيانة الموثوقة لديك!\r\nكما يحفظ أرشيفاً دائماً لأي استثناءات حُذفت أثناء الإنقاذ لتسترجع برامجك وألعابك في أي وقت بعد الفحص الكامل.");

            NewBilingualBodyLabel(cardMobExcl,
                "Keep Windows Antivirus ON safely while working!\r\n\r\n" +
                "Click the green button to automatically find phone service programs on your PC and prevent Windows Security from deleting their files.\r\n\r\n" +
                "For any other trusted program folder, click Add Safe Program Folder below.",
                "حافظ على مضاد الفيروسات شغالاً يحمي جهازك بأمان أثناء شغلك!\r\n\r\n" +
                "اضغط الزرار الأخضر ليبحث البرنامج تلقائياً عن برامج الصيانة الموجودة على جهازك ويمنع الحماية من حذف ملفاتها.\r\n\r\n" +
                "ولأي برنامج موثوق في مجلد خاص، أضف مجلده من الزرار البرتقالي.",
                12, 28, 292, 138, 7.8f);

            Button btnTabAutoExcl = NewBilingualButton(cardMobExcl, "Auto-Allow Installed Phone Programs", "السماح لبرامج الصيانة المثبتة تلقائياً", 14, 170, 288, 31, cGreen, 8.2f, false,
                "Finds phone repair program folders installed on your drives and tells Windows Security not to delete them.",
                "يبحث في أقراص جهازك عن مجلدات برامج صيانة الموبايل المثبّتة ويسمح لها بالعمل بأمان في الحماية.");
            Button btnTabCustomExcl = NewBilingualButton(cardMobExcl, "Add Safe Program Folder...", "إضافة مجلد برنامج آمن يدوياً...", 14, 205, 288, 29, cOrange, 8.2f, false,
                "Choose any folder of a program you trust so Windows Security stops blocking or deleting its files.",
                "اختر مجلد أي برنامج تثق به حتى لا يقوم مضاد الفيروسات بحذف ملفاته أو إيقافه.");
            Button btnTabExclMgr = NewBilingualButton(cardMobExcl, "Saved Removed Exclusions Archive", "أرشيف الاستثناءات المحذوفة والاسترجاع", 14, 238, 288, 30, cOrangeDeep, 8.1f, false,
                "View allowed folders or restore your saved apps & games in one click after finishing a Full Virus Scan.",
                "عرض المجلدات المسموح لها أو استرجاع برامجك وألعابك المحفوظة بضغطة واحدة بعد انتهاء الفحص الكامل.");
            Button btnTabOpenGuide = NewBilingualButton(cardMobExcl, "Manual Exclusion Steps (Text)", "خطوات الاستثناء اليدوي (نص مختصر)", 14, 272, 288, 28, cPurple, 7.9f, false, "", "");

            _lblFwLiveStatus = NewLabel(cardMobExcl, "", 14, 306, new Font("Segoe UI Semibold", 8.2f), cGreen, false, 288, 19);
            Button btnTabFwOn = NewBilingualButton(cardMobExcl, "Enable Firewall", "تشغيل جدار الحماية", 14, 329, 140, 30, cGreen, 8.0f, false,
                "Turns Windows Firewall protection ON (recommended for everyday browsing safety).",
                "يشغّل جدار حماية الشبكة في الويندوز (موصى به لحماية جهازك أثناء التصفح).");
            Button btnTabFwOff = NewBilingualButton(cardMobExcl, "Firewall Settings", "إعدادات الجدار", 162, 329, 140, 30, Color.Gray, 8.0f, true,
                "Opens official Windows Firewall & Network Protection settings so you can adjust firewall rules safely yourself.",
                "يفتح إعدادات جدار الحماية الرسمية في الويندوز لتتمكن من إيقافه أو تعديله بأمان بنفسك.");

            NewBilingualMutedLabel(cardMobExcl,
                "Removed exclusions stay saved after Full Scan & restarts — restore anytime!",
                "الاستثناءات المحذوفة تبقى محفوظة بعد الفحص الكامل وإعادة التشغيل للاسترجاع لاحقاً.",
                12, 365, 292, 38, 7.2f);

            // Wire Tab 2 Events
            btnTabDisSig.Click     += async (s, e) => await RunDisableDriverSignatureFlowAsync();
            btnTabF7.Click         += async (s, e) => await RunRebootToF7OnlyAsync();
            btnTabOffTest.Click    += async (s, e) =>
            {
                if (_running) return;
                bool ok = false;
                await RunManualAsync("Restore Default Driver Protection", async () => { ok = await SystemTasks.TurnOffTestModeAsync(_logger); });
                await RefreshDriverSignatureBannerAsync(false);
                if (ok)
                {
                    await SafeRestartHelper.ShowCompletionDialogAsync(
                        this, Icon, _darkMode, _arabicMode,
                        "Default Driver Protection Restored",
                        "تمت استعادة حماية التعريفات وإخفاء وضع الاختبار",
                        "Normal Windows driver protection is back ON and the Test Mode watermark has been turned OFF!\r\nThis will take effect the next time you restart Windows.",
                        "تمت استعادة حماية التعريفات للوضع الطبيعي وإخفاء علامة وضع الاختبار بنجاح!\r\nسيظهر التعديل تلقائياً في المرة القادمة التي تعيد فيها تشغيل الجهاز.",
                        true, _logger);
                }
            };
            btnTabKillAdb.Click    += async (s, e) => await RunManualAsync("Fix Stuck Phone Connection", () => SystemTasks.KillAdbAndFastbootAsync(_logger));
            btnTabDevMgr.Click     += (s, e) => { try { Process.Start(new ProcessStartInfo("devmgmt.msc") { UseShellExecute = true }); } catch { } };
            btnTabSchoolTablet.Click += async (s, e) =>
            {
                if (_running) return;
                DialogResult ask = ShowMsg(
                    "Connect the Samsung School Tablet via USB and make sure:\r\n" +
                    "1. USB Debugging is enabled in Developer Options.\r\n" +
                    "2. You tapped 'Allow' on the tablet authorization prompt.\r\n\r\n" +
                    "This will remove the 16 Samsung/Knox/supervision packages for user 0 and rename the tablet to 'iBogy'.\r\n\r\nProceed now?",
                    "وصّل تابلت المدرسة بكابل USB وتأكد من:\r\n" +
                    "١. تفعيل خيار تصحيح أخطاء USB من خيارات المطور.\r\n" +
                    "٢. الضغط على «سماح» في الرسالة التي تظهر على شاشة التابلت.\r\n\r\n" +
                    "سيتم إزالة 16 حزمة من قيود سامسونج ونوكس والإشراف وتسمية التابلت باسم iBogy.\r\n\r\nهل تريد البدء الآن؟",
                    "School Tablet Setup", "إعداد تابلت المدرسة",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (ask != DialogResult.Yes) return;

                Tuple<bool, string, string> res = null;
                await RunManualAsync("School Tablet Setup", async () =>
                {
                    res = await SystemTasks.RunSchoolTabletSetupAsync(_logger);
                });
                if (res != null)
                {
                    ShowMsg(
                        res.Item2, res.Item3,
                        res.Item1 ? "School Tablet Complete" : "School Tablet — Action Needed",
                        res.Item1 ? "تم إعداد تابلت المدرسة" : "تابلت المدرسة — يرجى المراجعة",
                        MessageBoxButtons.OK,
                        res.Item1 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
            };
            btnTabCheckDrv.Click   += async (s, e) =>
            {
                if (_running) return;
                using (MobileDriversHealthDialog hdlg = new MobileDriversHealthDialog(GetDriversDir(), _config, _logger, Icon, _darkMode, _arabicMode))
                    hdlg.ShowDialog(this);
                UpdateLiveBadge();
                await RefreshDriverSignatureBannerAsync(false);
            };
            btnTabInstallDrv.Click += async (s, e) => await RunInstallMobileDriversFlowAsync();
            btnTabFixUsb.Click     += async (s, e) =>
            {
                if (_running) return;
                int fixes = 0;
                await RunManualAsync("Fix Phone USB Cable Reconnect Services", async () =>
                {
                    fixes = await SystemTasks.RepairMobileUsbReEnumerationServicesAsync(_logger);
                });
                ShowMsg(
                    string.Format("Phone USB cable connection repair finished ({0} fix(es) applied)!\r\n\r\n" +
                        "All Windows USB plug-and-play services and iPhone/Android connection services have been verified, and USB port sleep has been turned off.\r\n\r\n" +
                        "If you are using a modified Windows copy, restart your PC once when convenient so all repaired services load cleanly.", fixes),
                    string.Format("تم إصلاح خدمات توصيل كابل الموبايل بنجاح (تم تطبيق {0} إصلاح)!\r\n\r\n" +
                        "تم فحص وتشغيل جميع خدمات التعرف التلقائي على الموبايل والآيفون وإلغاء فصل الطاقة التلقائي عن منافذ التوصيل.\r\n\r\n" +
                        "إذا كانت نسخة الويندوز لديك معدّلة، يُفضّل إعادة تشغيل الجهاز مرة واحدة في الوقت المناسب لك لتثبيت الإصلاح.", fixes),
                    "USB Cable Fix Complete", "تم إصلاح توصيل الكابل", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            btnTabFixMtp.Click     += async (s, e) =>
            {
                if (_running) return;
                int fixes = 0;
                await RunManualAsync("Fix MTP", async () =>
                {
                    fixes = await SystemTasks.RepairMtpConnectionAsync(_logger);
                });
                ShowMsg(
                    string.Format("Fix MTP finished ({0} repair(s) applied)!\r\n\r\n" +
                        "Windows Portable Device (MTP) filters, USB services, and official MTP driver registration have been restored cleanly without touching phone flashing ports.\r\n\r\n" +
                        "If a phone is currently connected, unplug and replug the USB cable once.", fixes),
                    string.Format("تم تشغيل Fix MTP بنجاح (تم تطبيق {0} إصلاح)!\r\n\r\n" +
                        "تمت استعادة تعريفات وخدمات نقل الملفات (MTP) وإزالة أي تعارض بدون التأثير على بورتات السوفت وير.\r\n\r\n" +
                        "لو الموبايل متوصل بالكابل حالياً، افصل الكابل ووصّله تاني.", fixes),
                    "Fix MTP Complete", "تم إصلاح نقل الملفات (MTP)", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            btnTabOpenDrvDir.Click += (s, e) =>
            {
                string d = GetDriversDir();
                try { Directory.CreateDirectory(d); Process.Start("explorer.exe", "\"" + d + "\""); } catch { }
            };
            btnTabAutoExcl.Click   += async (s, e) =>
            {
                if (_running) return;
                SystemTasks.MobileToolsExcludeResult res = null;
                await RunManualAsync("Auto-Allow Installed Phone Programs", async () =>
                {
                    res = await SystemTasks.ExcludeKnownMobileToolsAsync(_logger);
                });
                if (res != null)
                {
                    if (res.AddedPaths.Count == 0 && res.AlreadyExcludedPaths.Count == 0)
                    {
                        ShowMsg(
                            "No installed phone service program folders were found in standard locations.\r\n\r\nIf your program is saved in a custom folder (for example on Desktop or another drive), click 'Add Safe Program Folder...' to select it directly.",
                            "لم يتم العثور على مجلدات برامج صيانة في الأماكن المعتادة.\r\n\r\nلو البرنامج محفوظ في مجلد خاص على جهازك، اضغط على «إضافة مجلد برنامج آمن يدوياً» واختر مجلده مباشرة.",
                            "Scan Complete", "نتيجة الفحص", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    else
                    {
                        StringBuilder enList = new StringBuilder();
                        enList.AppendLine(string.Format("Done! Newly Allowed: {0} | Already Allowed: {1}", res.AddedPaths.Count, res.AlreadyExcludedPaths.Count));
                        enList.AppendLine();
                        foreach (string p in res.AddedPaths) enList.AppendLine("  + " + p);
                        foreach (string p in res.AlreadyExcludedPaths) enList.AppendLine("  = " + p);
                        enList.AppendLine();
                        enList.AppendLine("Your antivirus stays ON safely! For any other program folder, click 'Add Safe Program Folder...'.");

                        StringBuilder arList = new StringBuilder();
                        arList.AppendLine(string.Format("تم بنجاح! مضاف جديد: {0}  |  مسموح له مسبقاً: {1}", res.AddedPaths.Count, res.AlreadyExcludedPaths.Count));
                        arList.AppendLine();
                        foreach (string p in res.AddedPaths) arList.AppendLine("  • " + p);
                        foreach (string p in res.AlreadyExcludedPaths) arList.AppendLine("  • " + p);
                        arList.AppendLine();
                        arList.AppendLine("مضاد الفيروسات ما زال شغالاً بأمان! ولأي مجلد برنامج آخر اضغط «إضافة مجلد برنامج آمن يدوياً».");

                        ShowMsg(enList.ToString(), arList.ToString(), "Programs Allowed Safely", "تم السماح للبرامج بأمان", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            };
            btnTabCustomExcl.Click += async (s, e) => await AddCustomFolderInteractiveAsync();
            btnTabExclMgr.Click    += (s, e) =>
            {
                if (_running) return;
                using (ExclusionsDialog dlg = new ExclusionsDialog(_logger, Icon, _darkMode, _arabicMode, true))
                    dlg.ShowDialog(this);
                UpdateLiveBadge();
            };
            btnTabOpenGuide.Click  += (s, e) => ShowMobileManualExclusionTextDialog();
            btnTabFwOn.Click       += async (s, e) =>
            {
                if (_running) return;
                bool ok = false;
                await RunManualAsync("Enable Windows Firewall", async () =>
                {
                    ok = await SystemTasks.SetWindowsFirewallStateAsync(true, _logger);
                });
                UpdateFirewallBadge();
                if (ok)
                {
                    ShowMsg(
                        "Windows Firewall is now ON and protecting your network!",
                        "تم تشغيل جدار حماية الويندوز بنجاح!",
                        "Windows Firewall ON", "تم تشغيل جدار الحماية", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            btnTabFwOff.Click      += async (s, e) =>
            {
                if (_running) return;
                await RunManualAsync("Open Windows Firewall Settings", async () =>
                {
                    await SystemTasks.SetWindowsFirewallStateAsync(false, _logger);
                });
                UpdateFirewallBadge();
            };
        }

        // =========================================================================
        // COMPACT WRITTEN-ONLY MANUAL EXCLUSION INSTRUCTIONS (Mobile Technicians Only)
        // =========================================================================
        private void ShowMobileManualExclusionTextDialog()
        {
            bool ar = _arabicMode;
            using (Form dlg = new Form())
            {
                dlg.Text = ar ? "خطوات الاستثناء اليدوي لفنيين الصيانة" : "Manual Exclusion Steps (Mobile Technicians)";
                dlg.ClientSize = new Size(540, 368);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.BackColor = _cBg;
                dlg.ForeColor = _cText;
                dlg.Font = new Font("Segoe UI", 8.4f);
                if (Icon != null) dlg.Icon = Icon;

                Panel hdr = new Panel { Location = new Point(0, 0), Size = new Size(540, 50), BackColor = _cHeader };
                hdr.Paint += (s, e) => { using (SolidBrush br = new SolidBrush(cOrange)) e.Graphics.FillRectangle(br, 0, hdr.Height - 3, hdr.Width, 3); };
                dlg.Controls.Add(hdr);

                hdr.Controls.Add(new Label
                {
                    Text = ar ? "طريقة إضافة مجلد برنامج صيانة يدوياً في حماية الويندوز" : "How to Allow a Phone Service Folder Manually",
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Location = new Point(14, 6),
                    Size = new Size(512, 21),
                    Font = new Font("Segoe UI Semibold", 9.8f),
                    ForeColor = cOrange
                });
                hdr.Controls.Add(new Label
                {
                    Text = ar ? "لفنيين الصيانة فقط — يعمل على ويندوز ١١ وويندوز ١٠ مع بقاء الحماية شغالة"
                              : "For mobile technicians — works on Windows 11 & Windows 10 with Antivirus ON",
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Location = new Point(14, 28),
                    Size = new Size(512, 16),
                    Font = new Font("Segoe UI", 7.8f),
                    ForeColor = _cMuted
                });

                Panel card = new Panel { Location = new Point(14, 58), Size = new Size(512, 254), BackColor = _cCard };
                card.Paint += (s, e) =>
                {
                    using (Pen p = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                    using (SolidBrush br = new SolidBrush(cOrange)) e.Graphics.FillRectangle(br, ar ? (card.Width - 3) : 0, 0, 3, card.Height);
                };
                dlg.Controls.Add(card);

                string stepsText = ar
                    ? "١) افتح «أمن الويندوز» (أو اضغط الزرار بالأسفل) ثم ادخل على «الحماية من الفيروسات والتهديدات».\r\n" +
                      "   (في ويندوز ١٠: الإعدادات ← التحديث والأمان ← أمن الويندوز ← الحماية من الفيروسات).\r\n\r\n" +
                      "٢) أسفل «إعدادات الحماية من الفيروسات والتهديدات» اضغط على «إدارة الإعدادات».\r\n\r\n" +
                      "٣) انزل لأسفل الصفحة حتى قسم «الاستثناءات» واضغط «إضافة أو إزالة الاستثناءات» ثم «نعم».\r\n\r\n" +
                      "٤) اضغط «إضافة استثناء» بالأعلى ثم اختر «مجلد» من القائمة.\r\n\r\n" +
                      "٥) حدد مجلد برنامج الصيانة الموثوق فقط ثم اضغط «تحديد المجلد».\r\n\r\n" +
                      "تنبيه أمان: لا تستثنِ أبداً قرصاً كاملاً أو مجلد التنزيلات أو سطح المكتب بالكامل."
                    : "1) Open Windows Security (or click the button below), then click 'Virus & threat protection'.\r\n" +
                      "   (Windows 10: Settings -> Update & Security -> Windows Security -> Virus & threat protection).\r\n\r\n" +
                      "2) Under 'Virus & threat protection settings', click 'Manage settings'.\r\n\r\n" +
                      "3) Scroll down to 'Exclusions', click 'Add or remove exclusions', and approve Yes.\r\n\r\n" +
                      "4) Click '+ Add an exclusion' at the top and choose 'Folder'.\r\n\r\n" +
                      "5) Select ONLY your trusted phone repair program folder and click 'Select Folder'.\r\n\r\n" +
                      "Safety note: Never exclude an entire drive (C:\\ or D:\\), Desktop, or Downloads.";

                card.Controls.Add(new Label
                {
                    Text = stepsText,
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.TopLeft,
                    Location = new Point(ar ? 10 : 14, 10),
                    Size = new Size(488, 234),
                    Font = new Font("Segoe UI", 8.2f),
                    ForeColor = _cText
                });

                Button bSec = NewRawButton(dlg, ar ? "فتح إعدادات حماية الويندوز" : "Open Windows Security", ar ? 136 : 14, 322, 390, 32, cTeal, 8.6f, ar);
                Button bCls = NewRawButton(dlg, ar ? "إغلاق" : "Close", ar ? 14 : 414, 322, 112, 32, cOrange, 8.8f, ar);
                bSec.Click += (s, e) =>
                {
                    try { Process.Start(new ProcessStartInfo("windowsdefender://threatsettings") { UseShellExecute = true }); }
                    catch
                    {
                        try { Process.Start(new ProcessStartInfo("windowsdefender://threat") { UseShellExecute = true }); }
                        catch { try { Process.Start(new ProcessStartInfo("ms-settings:windowsdefender") { UseShellExecute = true }); } catch { } }
                    }
                };
                bCls.Click += (s, e) => dlg.Close();
                dlg.CancelButton = bCls;
                dlg.ShowDialog(this);
            }
        }

        // =========================================================================
        // MOBILE TECH SMART FLOWS (SamFw Live Check + Safe Restart + Auto-Resume)
        // =========================================================================
        private async Task RunRebootToF7OnlyAsync()
        {
            if (_running) return;
            bool restarted = await SafeRestartHelper.RequestSafeRestartAsync(
                this, Icon, _darkMode, _arabicMode,
                true,
                "Restarting directly into the blue Windows startup menu ONLY: Troubleshoot -> Advanced options -> Startup Settings -> Restart -> Press number 7. No settings will be modified and iBOGY will not auto-reopen.",
                "إعادة التشغيل للدخول مباشرة إلى شاشة الريكفري الزرقاء فقط: استكشاف الأخطاء (Troubleshoot) ← خيارات متقدمة ← إعدادات بدء التشغيل ← إعادة التشغيل ← اضغط رقم ٧. لن يتم تعديل أي إعدادات.",
                null,
                _logger);
            if (restarted) _exitingForSelfUpdate = true;
        }

        private async Task RunDisableDriverSignatureFlowAsync()
        {
            if (_running) return;
            await RefreshDriverSignatureBannerAsync(true);

            // Live smart check: ONLY skip if integrity checks are ALREADY disabled AND Test Mode is OFF!
            // If Test Mode is ON, always run our 3 commands to turn TESTSIGNING OFF while keeping drivers allowed.
            if (_lastSigStatus != null && _lastSigStatus.IsCleanlyDisabledNow)
            {
                ShowMsg(
                    "Windows ALREADY allows installing all phone drivers right now (and Test Mode is OFF)!\r\n\r\nYou do NOT need to restart — click 'Install All Phone Drivers' right now.",
                    "الويندوز يسمح بالفعل بتثبيت جميع تعريفات الموبايل حالياً (ووضع الاختبار مغلق)!\r\n\r\nلا تحتاج لإعادة تشغيل الجهاز — يمكنك الضغط مباشرة على تثبيت جميع تعريفات الموبايل الآن.",
                    "Already Ready (No Restart Needed)", "الجهاز جاهز بالفعل", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            // Step 1: Apply the exact 3 bcdedit commands (nointegritychecks ON + loadoptions DISABLE_INTEGRITY_CHECKS + TESTSIGNING OFF)
            await RunManualAsync("Disable Driver Signature (Test Mode OFF)", async () =>
            {
                await SystemTasks.DisableDriverSignatureEnforcementAsync(_logger);
            });
            await RefreshDriverSignatureBannerAsync(false);

            // Step 2: ALWAYS reboot into Windows Recovery / Blue Startup Settings menu (shutdown /r /o)
            // and guide the technician to press 7 so unsigned drivers work reliably across all Windows 10/11 builds!
            string enReason =
                "Applied all 3 BCD commands (Test Mode OFF + nointegritychecks ON + loadoptions DISABLE_INTEGRITY_CHECKS).\r\n\r\n" +
                "Next: Restarting directly to the Blue Recovery Menu -> choose:\r\n" +
                "Troubleshoot -> Advanced options -> Startup Settings -> Restart -> Press 7 (or F7).\r\n" +
                "iBOGY will reopen automatically once after Windows starts.";
            string arReason =
                "تم تنفيذ الأوامر الثلاثة بنجاح (إيقاف وضع الاختبار Test Mode OFF + تعطيل فحص التوقيع nointegritychecks + loadoptions).\r\n\r\n" +
                "الخطوة التالية: سيتم إدخالك مباشرة لشاشة الريكفري الزرقاء — اختر بالترتيب:\r\n" +
                "Troubleshoot ← Advanced options ← Startup Settings ← Restart ← ثم اضغط رقم ٧.\r\n" +
                "سيفتح البرنامج تلقائياً مرة واحدة فور تشغيل الويندوز.";

            bool restarted = await SafeRestartHelper.RequestSafeRestartAsync(
                this, Icon, _darkMode, _arabicMode,
                true,
                enReason,
                arReason,
                () => SystemTasks.RegisterOneTimeMobileResumeTaskAsync(Application.ExecutablePath, _logger),
                _logger);
            if (restarted) _exitingForSelfUpdate = true;
        }

        private async Task RunInstallMobileDriversFlowAsync()
        {
            if (_running) return;
            await RefreshDriverSignatureBannerAsync(false);

            // SamFw-style live check: if ALREADY disabled, skip the reboot dialog and install straight away!
            if (_lastSigStatus == null || !_lastSigStatus.IsDisabledActive)
            {
                DialogResult prep = ShowMobileDriverPrepDialog(false);
                if (prep == DialogResult.Retry)
                {
                    await RunDisableDriverSignatureFlowAsync();
                    return;
                }
                if (prep != DialogResult.Yes) return;
            }
            else
            {
                _logger.Ok("Live check: Windows already allows unsigned phone drivers — starting driver install directly!");
            }

            string drvDir = GetDriversDir();
            bool uploadBeta = (_chkBetaUpload != null && _chkBetaUpload.Checked);
            await RunManualAsync("Install Android & Mobile Tech Drivers", async () =>
            {
                await SystemTasks.InstallMobileDriversFolderAsync(drvDir, _config.MobileDriversPackUrl, _config.MobileDriversEftPackUrl, _config.MobileDriversFolderUrl, _logger);
                if (uploadBeta)
                    await LogUploadService.UploadBetaLogAsync(_config, _profile, _logger);
            });
            await RefreshDriverSignatureBannerAsync(false);
        }

        // =========================================================================
        // FIRST-STEP DEFENDER HEALTH WARNING & USER CHOICE DIALOG (EN / AR)
        // =========================================================================
        private DialogResult ShowDefenderStartupChoiceDialog()
        {
            bool ar = _arabicMode;
            using (Form dlg = new Form())
            {
                dlg.Text = ar ? "تنبيه مهم حول حماية الجهاز" : "Important Security Warning - Windows Defender";
                dlg.ClientSize = new Size(572, 344);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.BackColor = _cBg;
                dlg.ForeColor = _cText;
                dlg.Font = new Font("Segoe UI", 9.2f);
                if (Icon != null) dlg.Icon = Icon;

                Panel hdr = new Panel { Location = new Point(0, 0), Size = new Size(572, 56), BackColor = _cHeader };
                hdr.Paint += (s, e) => { using (SolidBrush br = new SolidBrush(cRed)) e.Graphics.FillRectangle(br, 0, hdr.Height - 3, hdr.Width, 3); };
                dlg.Controls.Add(hdr);
                hdr.Controls.Add(new Label
                {
                    Text = ar ? "تنبيه: برنامج الحماية الأساسي للويندوز متوقف أو تالف حالياً!"
                              : "Warning: Windows Defender Antivirus is currently OFF or damaged!",
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Location = new Point(16, 7),
                    Size = new Size(538, 24),
                    Font = new Font("Segoe UI Semibold", 11.0f),
                    ForeColor = Color.FromArgb(230, 68, 60)
                });
                hdr.Controls.Add(new Label
                {
                    Text = ar ? "برجاء اختيار الطريقة المناسبة لك قبل بدء تنفيذ أي خطوة على الجهاز"
                              : "Please choose how you would like to proceed before starting setup",
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Location = new Point(16, 32),
                    Size = new Size(538, 18),
                    Font = new Font("Segoe UI", 8.5f),
                    ForeColor = _cMuted
                });

                Panel box = new Panel { Location = new Point(16, 66), Size = new Size(540, 174), BackColor = _cCard };
                box.Paint += (s, e) =>
                {
                    using (Pen p = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, box.Width - 1, box.Height - 1);
                    using (SolidBrush br = new SolidBrush(cRed)) e.Graphics.FillRectangle(br, ar ? (box.Width - 4) : 0, 0, 4, box.Height);
                };
                dlg.Controls.Add(box);

                string body = ar
                    ? "اكتشف البرنامج في الفحص الأولي أن مضاد الفيروسات الأساسي في الويندوز متوقف أو غير سليم.\r\n\r\n" +
                      "١) الخيار الآمن والموصى به:\r\n" +
                      "   نصلّح ونشغّل برنامج الحماية أولاً، ونمسح أي استثناءات خبيثة، ونعمل فحص سريع للجهاز للتأكد من سلامته، وبعدها نكمّل باقي الخطوات بأمان تام.\r\n\r\n" +
                      "٢) المتابعة والحماية متوقفة (اختيار غير آمن):\r\n" +
                      "   استكمال باقي الخطوات كما هي مع ترك جهازك بدون حماية على مسؤوليتك الشخصية."
                    : "The initial health check detected that Windows Defender is currently stopped, disabled, or damaged.\r\n\r\n" +
                      "1) Recommended Safe Option:\r\n" +
                      "   Repair & enable Windows Defender first, remove all suspicious exclusions, run a Quick Scan to verify system safety, then continue all selected steps.\r\n\r\n" +
                      "2) Continue with Antivirus OFF (Unsafe Option):\r\n" +
                      "   Proceed with setup while leaving Windows Defender turned off at your own risk.";

                box.Controls.Add(new Label
                {
                    Text = body,
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.TopLeft,
                    Location = new Point(ar ? 12 : 16, 10),
                    Size = new Size(512, 156),
                    Font = new Font("Segoe UI", 8.9f),
                    ForeColor = _cText
                });

                Button bRepair = NewRawButton(dlg, ar ? "إصلاح الحماية وعمل فحص سريع ثم المتابعة (موصى به)" : "Repair Defender + Quick Scan & Continue (Recommended)", 16, 252, 540, 36, cGreen, 9.1f, ar);
                Button bUnsafe = NewRawButton(dlg, ar ? "المتابعة والحماية متوقفة (اختيار غير آمن)" : "Continue with Defender OFF (Unsafe)", ar ? 142 : 16, 296, 414, 34, cRed, 8.9f, ar);
                Button bCancel = NewRawButton(dlg, ar ? "إلغاء" : "Cancel", ar ? 16 : 440, 296, 116, 34, _cSlateBtn, 9.0f, ar);

                bRepair.Click += (s, e) => { dlg.DialogResult = DialogResult.Yes; dlg.Close(); };
                bUnsafe.Click += (s, e) => { dlg.DialogResult = DialogResult.No; dlg.Close(); };
                bCancel.Click += (s, e) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };

                return dlg.ShowDialog(this);
            }
        }

        // =========================================================================
        // MOBILE DRIVERS CONFIRMATION & DRIVER SIGNATURE GUIDE DIALOG (EN / AR)
        // =========================================================================
        private DialogResult ShowMobileDriverPrepDialog(bool signatureOnly)
        {
            bool ar = _arabicMode;
            bool secBoot = SystemTasks.IsSecureBootEnabled();
            using (Form dlg = new Form())
            {
                dlg.Text = ar ? "إعداد وتعطيل توقيع تعريفات صيانة الموبايل" : "Mobile Tech Driver Signature Setup";
                dlg.ClientSize = new Size(592, 466);
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.BackColor = _cBg;
                dlg.ForeColor = _cText;
                dlg.Font = new Font("Segoe UI", 9.0f);
                if (Icon != null) dlg.Icon = Icon;

                Panel hdr = new Panel { Location = new Point(0, 0), Size = new Size(592, 56), BackColor = _cHeader };
                hdr.Paint += (s, e) => { using (SolidBrush br = new SolidBrush(cOrange)) e.Graphics.FillRectangle(br, 0, hdr.Height - 3, hdr.Width, 3); };
                dlg.Controls.Add(hdr);
                hdr.Controls.Add(new Label
                {
                    Text = ar ? (signatureOnly ? "تعطيل التحقق من توقيع التعريفات" : "تأكيد تثبيت تعريفات صيانة الموبايل")
                              : (signatureOnly ? "Disable Driver Signature Enforcement" : "Confirm Mobile Tech Drivers Installation"),
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Location = new Point(16, 6),
                    Size = new Size(558, 24),
                    Font = new Font("Segoe UI Semibold", 11.2f),
                    ForeColor = cOrange
                });
                hdr.Controls.Add(new Label
                {
                    Text = ar
                        ? "يفضّل الدخول لشاشة الإقلاع الزرقاء (اضغط رقم ٧) أولاً لضمان قبول كل التعريفات القديمة"
                        : "Tip: Restart to the blue startup screen (press key 7) first so Windows accepts all older phone drivers",
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Location = new Point(16, 31),
                    Size = new Size(558, 18),
                    Font = new Font("Segoe UI Semibold", 8.3f),
                    ForeColor = secBoot ? Color.FromArgb(225, 68, 58) : cGreen
                });

                Panel box = new Panel { Location = new Point(16, 66), Size = new Size(560, 336), BackColor = _cCard };
                box.Paint += (s, e) =>
                {
                    using (Pen p = new Pen(_cBorder, 1)) e.Graphics.DrawRectangle(p, 0, 0, box.Width - 1, box.Height - 1);
                    using (SolidBrush br = new SolidBrush(cOrange)) e.Graphics.FillRectangle(br, ar ? (box.Width - 4) : 0, 0, 4, box.Height);
                };
                dlg.Controls.Add(box);

                string part1 = ar
                    ? "١) ماذا سيفعل البرنامج الآن إذا ضغطت البدء المباشر؟\r\n" +
                      "   • تثبيت جميع تعريفات الموبايل الرسمية الموقّعة (آيفون وسامسونج وهواوي وموتورولا وأندرويد وكوالكوم الحديث).\r\n" +
                      (signatureOnly ? "" :
                      "   • تثبيت تعريفات هواوي ثم إزالة برنامج هواوي تلقائياً مع الاحتفاظ بالتعريفات فقط.\r\n" +
                      "   • محاولة تثبيت تعريفات الصيانة القديمة (بعضها قد يحتاج الشاشة الزرقاء أولاً).")
                    : "1) What happens if you start installing right now?\r\n" +
                      "   - Installs all official signed phone drivers (iPhone/iTunes, Samsung, Huawei, Motorola, Android & modern Qualcomm).\r\n" +
                      (signatureOnly ? "" :
                      "   - Installs Huawei USB drivers, then removes the extra Huawei desktop app automatically.\r\n" +
                      "   - Attempts older phone drivers (some older drivers require the blue startup screen first).");

                box.Controls.Add(new Label
                {
                    Text = part1,
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.TopLeft,
                    Location = new Point(ar ? 12 : 16, 12),
                    Size = new Size(532, 136),
                    Font = new Font("Segoe UI", 8.8f),
                    ForeColor = _cText
                });

                int cmdY = 152;
                box.Controls.Add(new Label
                {
                    Text = ar
                        ? "٢) لتثبيت كل التعريفات القديمة والحديثة معاً بدون أي رفض من الويندوز:\r\n" +
                          "   • اضغط الزرار البنفسجي بالأسفل للدخول لشاشة الإقلاع الزرقاء.\r\n" +
                          "   • اتبع الخطوات التالية على الشاشة واضغط رقم ٧ في لوحة المفاتيح:"
                        : "2) To make sure Windows accepts EVERY old & new phone driver:\r\n" +
                          "   - Click the purple button below to restart into the blue startup screen.\r\n" +
                          "   - Follow the steps below and press number 7 on your keyboard:",
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.TopLeft,
                    Location = new Point(ar ? 12 : 16, cmdY),
                    Size = new Size(532, 74),
                    Font = new Font("Segoe UI", 8.8f),
                    ForeColor = _cText
                });

                box.Controls.Add(new Label
                {
                    Text = "Troubleshoot -> Advanced options -> Startup Settings -> Restart -> 7",
                    UseMnemonic = false,
                    RightToLeft = RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Location = new Point(14, cmdY + 84),
                    Size = new Size(528, 28),
                    Font = new Font("Consolas", 8.6f, FontStyle.Bold),
                    ForeColor = _darkMode ? Color.FromArgb(196, 164, 255) : cPurple,
                    BackColor = _cLogBg
                });

                box.Controls.Add(new Label
                {
                    Text = ar ? "بعد فتح الويندوز سيفتح البرنامج تلقائياً مرة واحدة لتثبيت كل التعريفات."
                              : "Once Windows starts back up, iBOGY will reopen automatically ONCE to install all drivers.",
                    UseMnemonic = false,
                    RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Location = new Point(ar ? 12 : 16, cmdY + 124),
                    Size = new Size(532, 24),
                    Font = new Font("Segoe UI Semibold", 8.5f),
                    ForeColor = _cMuted
                });

                Button bGo = NewRawButton(dlg, ar ? "ابدأ التثبيت المباشر الآن" : "Install Now Directly", ar ? 360 : 16, 414, 216, 36, cOrange, 9.0f, ar);
                Button bF7 = NewRawButton(dlg, ar ? "ادخل الشاشة الزرقاء (رقم ٧) أولاً" : "Restart to Blue Screen (Key 7)", ar ? 136 : 240, 414, 216, 36, cPurple, 8.7f, ar);
                Button bNo = NewRawButton(dlg, ar ? "إلغاء" : "Cancel", ar ? 16 : 466, 414, 110, 36, _cSlateBtn, 9.0f, ar);
                bGo.Click += (s, e) => { dlg.DialogResult = DialogResult.Yes; dlg.Close(); };
                bF7.Click += (s, e) => { dlg.DialogResult = DialogResult.Retry; dlg.Close(); };
                bNo.Click += (s, e) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };

                return dlg.ShowDialog(this);
            }
        }

        private async Task RunManualAsync(string title, Func<Task> work)
        {
            if (_running) return;
            SetUiBusy(true);
            try
            {
                _logger.SetProgressRange(0, 100);
                _logger.SetProgress(10);
                _logger.SetStatus(T("Running: " + title + " ...", "جاري تنفيذ المهمة..."));
                _logger.Step(">>> Manual Action: " + title);
                await Task.Run(work);
                _logger.SetProgress(100);
                _logger.SetStatus(T("Completed: " + title, "تم تنفيذ المهمة بنجاح!"));
            }
            catch (Exception ex) { _logger.Error("Error: " + ex.Message); }
            finally { UpdateLiveBadge(); SetUiBusy(false); }
        }

        private void RefreshDesktopShellOnce()
        {
            foreach (Process p in Process.GetProcessesByName("explorer")) { using (p) { try { p.Kill(); } catch { } } }
            System.Threading.Thread.Sleep(1000);
            if (Process.GetProcessesByName("explorer").Length == 0)
            {
                using (Process ep = Process.Start("explorer.exe")) { }
            }
            _logger.Ok("Windows Explorer restarted successfully.");
        }

        private async Task RunSelectedTasksAsync()
        {
            if (_running) return;

            SetupOptions opt = new SetupOptions();
            opt.WUMode = _skipWinUpdateOnRun ? "Keep" : (_rbWUOn.Checked ? "Enable" : "Disable");
            opt.DefMode = "Keep"; // Antivirus stays safely ON automatically (never disabled by Tab 1)
            opt.ConnMode = _rbWifi.Checked ? 1 : (_rbLan.Checked ? 2 : 3);
            opt.ConnText = _rbWifi.Checked ? "Wi-Fi only" : (_rbLan.Checked ? "LAN only" : "Wi-Fi + LAN");
            opt.EgyptSetup = _chkEgypt.Checked;
            opt.SetNonUnicode = _chkSysLocale.Checked;
            opt.AddArabicKeyboard = _chkArabicKb.Checked;
            opt.InstallKeyFix = (_chkKeyFix != null && _chkKeyFix.Checked);
            opt.RepairServices = _chkSvcFix.Checked;
            opt.SystemTweaks = _chkTweaks.Checked;
            opt.ClassicStartLayout = _chkClassicStart.Checked;
            opt.ClassicVolumeMixer = _chkOldVolMixer.Checked;
            opt.RenameCDrive = _chkRenameC.Checked;
            opt.Debloat = _chkDebloat.Checked;
            opt.InstallMobileDrivers = false; // Mobile drivers managed exclusively in Tab 3 (Mobile Technicians)
            opt.Repair = _chkRepair.Checked;
            opt.Clean = _chkClean.Checked;
            opt.IPv6 = _chkIPv6.Checked;
            opt.Net = _chkNet.Checked;
            opt.Install = _chkInstall.Checked;
            opt.Local = _chkInstall.Checked && Directory.Exists(_autoLocalDir) && Directory.GetFiles(_autoLocalDir).Length > 0;
            opt.OnlineManifest = _chkInstall.Checked && _chkOnline.Checked;
            opt.Winget = _chkInstall.Checked && _chkWinget.Checked;
            opt.OpenOemDrivers = (_chkOemDrivers != null && _chkOemDrivers.Checked);
            opt.InstallDevTools = _chkInstall.Checked && _chkDevTools.Checked;
            opt.UploadBetaLog = _chkBetaUpload.Checked;
            opt.InstallDir = _autoLocalDir;
            opt.DriversDir = GetDriversDir();
            opt.ManifestUrl = _config.ManifestUrl;

            // ---- STEP 0 (VERY FIRST CHECK): Check if Windows Defender is stopped / broken & ask user! ----
            bool runDefenderRepairAndScanFirst = false;
            {
                SetUiBusy(true);
                SystemTasks.DefenderHealthStatus defHealth;
                try
                {
                    _logger.SetStatus(T("Checking Windows Defender health...", "جاري فحص حالة برنامج الحماية الأساسي للويندوز..."));
                    defHealth = await SystemTasks.CheckWindowsDefenderHealthAsync();
                }
                finally
                {
                    SetUiBusy(false);
                }

                if (!defHealth.IsHealthy)
                {
                    _logger.Warn("Pre-start Defender check: NOT active (" + defHealth.Detail + "). Prompting user...");
                    DialogResult defChoice = ShowDefenderStartupChoiceDialog();
                    if (defChoice == DialogResult.Cancel)
                    {
                        _logger.SetStatus(T("Cancelled.", "تم إلغاء التنفيذ."));
                        return;
                    }
                    if (defChoice == DialogResult.Yes)
                    {
                        runDefenderRepairAndScanFirst = true;
                        opt.DefMode = "Enable";
                        _logger.Info("User chose SAFE path: Repair Windows Defender + Quick Scan FIRST, then continue setup.");
                    }
                    else
                    {
                        opt.DefMode = "Keep";
                        _logger.Warn("User chose UNSAFE path: Continue with Windows Defender disabled.");
                    }
                }
                else
                {
                    if (!string.IsNullOrEmpty(defHealth.ThirdPartyAvName))
                        _logger.Ok("Pre-start Antivirus check: Active third-party antivirus detected (" + defHealth.ThirdPartyAvName + ").");
                    else
                        _logger.Ok("Pre-start Defender check: Healthy and Real-Time Protection is ON.");
                }
            }

            string enSummary, arSummary;
            {
                StringBuilder sEn = new StringBuilder();
                sEn.AppendLine("Review your selected options before starting:");
                sEn.AppendLine();
                if (runDefenderRepairAndScanFirst) sEn.AppendLine("First Step        : Repair Windows Defender + Quick Scan");
                sEn.AppendLine("Windows OS        : " + _profile.OSTag + " (Build " + _profile.OSBuild + ")");
                sEn.AppendLine("Fix Custom Win    : " + (opt.RepairServices ? "Yes (Services + Policies + Store)" : "No"));
                sEn.AppendLine("Egypt & Clock     : " + (opt.EgyptSetup ? "Yes (Apps stay English)" : "No"));
                sEn.AppendLine("Legacy Arabic Fix : " + (opt.SetNonUnicode ? "Yes (Non-Unicode ar-EG)" : "No"));
                sEn.AppendLine("Arabic Keyboard   : " + (opt.AddArabicKeyboard ? "Yes (Arabic 101)" : "No"));
                sEn.AppendLine("Keyboard Fixer    : " + (opt.InstallKeyFix ? "Yes (Ctrl + ~ Tray)" : "No"));
                sEn.AppendLine("Start Menu List   : " + (opt.ClassicStartLayout ? "Yes (A-Z List, No Ads)" : "No"));
                sEn.AppendLine("Old Volume Mixer  : " + (opt.ClassicVolumeMixer ? "Yes (Win7/10 Style)" : "No"));
                sEn.AppendLine("Remove Debloat    : " + (opt.Debloat ? "Yes" : "No"));
                sEn.AppendLine("Windows Update    : " + (opt.WUMode == "Keep" ? "Unchanged (Apps Only)" : opt.WUMode));
                sEn.AppendLine("Network Mode      : " + opt.ConnText);
                sEn.AppendLine("Install Programs  : " + (opt.Install ? "Yes" : "No"));
                sEn.AppendLine("Official Drivers  : " + (opt.OpenOemDrivers ? "Yes (Open in Chrome)" : "No"));
                sEn.AppendLine("Developer Tools   : " + (opt.InstallDevTools ? "Yes" : "No"));
                sEn.AppendLine("Upload Beta Log   : " + (opt.UploadBetaLog ? "Yes (Anonymous)" : "No (Local only)"));
                sEn.AppendLine();
                sEn.AppendLine("Start execution now?");
                enSummary = sEn.ToString();

                string wuAr  = opt.WUMode == "Keep" ? "بدون تغيير (البرامج فقط)" : (opt.WUMode == "Enable" ? "تشغيل التحديثات" : "إيقاف التحديثات التلقائية");
                string netAr = opt.ConnMode == 1 ? "واي فاي فقط" : (opt.ConnMode == 2 ? "كابل إنترنت فقط" : "واي فاي وكابل معاً");
                StringBuilder sAr = new StringBuilder();
                sAr.AppendLine("مراجعة اختياراتك قبل بدء التنفيذ:");
                sAr.AppendLine();
                if (runDefenderRepairAndScanFirst) sAr.AppendLine("الخطوة الأولى: إصلاح برنامج الحماية وعمل فحص سريع للجهاز");
                sAr.AppendLine("إصلاح النسخ المعدلة: " + (opt.RepairServices ? "نعم (الخدمات + السياسات + المتجر)" : "لا"));
                sAr.AppendLine("مصر وتوقيت القاهرة: " + (opt.EgyptSetup ? "نعم (مع بقاء البرامج إنجليزي)" : "لا"));
                sAr.AppendLine("إصلاح العربي للبرامج القديمة: " + (opt.SetNonUnicode ? "نعم" : "لا"));
                sAr.AppendLine("إضافة كيبورد عربي 101: " + (opt.AddArabicKeyboard ? "نعم" : "لا"));
                sAr.AppendLine("مصحح الكيبورد الذكي: " + (opt.InstallKeyFix ? "نعم (Ctrl + ذ)" : "لا"));
                sAr.AppendLine("قائمة ابدأ القديمة (حروف A-Z): " + (opt.ClassicStartLayout ? "نعم" : "لا"));
                sAr.AppendLine("مكسر الصوت القديم: " + (opt.ClassicVolumeMixer ? "نعم" : "لا"));
                sAr.AppendLine("حذف البرامج الزائدة: " + (opt.Debloat ? "نعم" : "لا"));
                sAr.AppendLine("تحديثات الويندوز: " + wuAr);
                sAr.AppendLine("نوع الشبكة: " + netAr);
                sAr.AppendLine("تثبيت البرامج وحزم التشغيل: " + (opt.Install ? "نعم" : "لا"));
                sAr.AppendLine("فتح موقع تعريفات الجهاز الرسمي: " + (opt.OpenOemDrivers ? "نعم (في Chrome)" : "لا"));
                sAr.AppendLine("أدوات المبرمجين والتطوير: " + (opt.InstallDevTools ? "نعم" : "لا"));
                sAr.AppendLine("إرسال التقرير التجريبي: " + (opt.UploadBetaLog ? "نعم بموافقتك" : "لا محلي فقط"));
                sAr.AppendLine();
                sAr.AppendLine("هل نبدأ التنفيذ الآن؟");
                arSummary = sAr.ToString();
            }

            if (ShowMsg(enSummary, arSummary, "Confirm Start - iBOGY", "تأكيد بدء التشغيل", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            bool needPolicy = (opt.WUMode != "Keep" || opt.DefMode != "Keep");
            bool needRestore = (opt.RepairServices || opt.Debloat || opt.Repair || opt.IPv6 || opt.Net || needPolicy || runDefenderRepairAndScanFirst);
            bool abortedByHeavyVirus = false;
            int firstStepExclTotal = 0;

            bool needRegionOrArabic = (opt.EgyptSetup || opt.SetNonUnicode || opt.AddArabicKeyboard);
            List<Tuple<string, double, bool, Func<Task>>> tasks = new List<Tuple<string, double, bool, Func<Task>>>
            {
                Tuple.Create<string, double, bool, Func<Task>>("Repair Windows Antivirus & Quick Scan", 14, runDefenderRepairAndScanFirst, async () =>
                {
                    SystemTasks.VirusScanReport sr = await Task.Run(() => SystemTasks.ForceRestoreUpdateDefenderAndQuickScanAsync(_logger));
                    firstStepExclTotal = sr.ExclusionsSnapshot.Count;
                    bool heavy = sr.SevereMalwareFound
                        || sr.ThreatsDetected >= 5
                        || sr.IfeoHijacksCleaned >= 2
                        || (sr.ThreatsDetected >= 2 && sr.IfeoHijacksCleaned >= 1);
                    if (heavy)
                    {
                        DialogResult rH = ShowMsg(
                            string.Format("CRITICAL WARNING: Heavy malware infection detected on this PC!\r\n(Threats detected: {0} | Hijacks removed: {1})\r\n\r\nBest recommendation: back up important files and clean-install Windows, OR continue trying to repair the system.\r\n\r\nContinue with remaining setup steps now?", sr.ThreatsDetected, sr.IfeoHijacksCleaned),
                            string.Format("تحذير خطير: الجهاز مصاب بفيروسات بدرجة كبيرة جداً!\r\n(عدد التهديدات: {0}  |  مفاتيح تخريب محذوفة: {1})\r\n\r\nالأفضل والأضمن عمل نسخة ويندوز جديدة نظيفة بعد نقل ملفاتك المهمة، أو يمكنك الاستمرار في محاولة التنظيف والإصلاح.\r\n\r\nهل تريد الاستمرار في باقي خطوات الإصلاح الآن؟", sr.ThreatsDetected, sr.IfeoHijacksCleaned),
                            "Heavy Malware Alert", "تحذير إصابة فيروسات شديدة", MessageBoxButtons.YesNo, MessageBoxIcon.Error);
                        if (rH != DialogResult.Yes) abortedByHeavyVirus = true;
                    }
                }),
                Tuple.Create<string, double, bool, Func<Task>>("Creating system restore point", 3, needRestore, () => Task.Run(() => SystemTasks.CreateRestorePointAsync(_logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Repairing stopped Windows services, policies & Store", 8, opt.RepairServices, () => Task.Run(() => SystemTasks.RepairBrokenServicesAsync(opt.InstallDir, _config.InstallersDriveFolderUrl, _profile, _logger, true))),
                Tuple.Create<string, double, bool, Func<Task>>("Windows 11 right-click menu & clock seconds", 3, _profile.IsWin11 && (opt.SystemTweaks || opt.EgyptSetup), () => SystemTasks.ApplyWin11MandatoryTweaksAsync(_profile, _logger)),
                Tuple.Create<string, double, bool, Func<Task>>("Egypt Region, Cairo Clock & Legacy Arabic Support", 8, needRegionOrArabic, () => Task.Run(() => SystemTasks.ApplyEgyptRegionLanguageClockAsync(opt.EgyptSetup, opt.SetNonUnicode, opt.AddArabicKeyboard, _logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Activating iBOGY Assist", 2, opt.InstallKeyFix, () => Task.Run(() => SystemTasks.InstallOrLaunchAssistAsync(_config, _appDir, true, true, _logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Hiding Start Menu ads & boosting desktop speed", 3, opt.SystemTweaks, () => Task.Run(() => SystemTasks.ApplyDesktopPowerAndStartTweaksAsync(_profile, _logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Restoring Classic Start Menu A-Z List", 3, opt.ClassicStartLayout, () => Task.Run(() => SystemTasks.ApplyClassicStartMenuListAsync(_logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Restoring Classic Volume Mixer (Win7/10 Style)", 2, opt.ClassicVolumeMixer, () => Task.Run(() => SystemTasks.ApplyClassicVolumeMixerAsync(_profile, _logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Renaming Main Drive (C:) to iBogy", 2, opt.RenameCDrive, () => Task.Run(() => SystemTasks.RenameSystemDriveAsync(_logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Removing extra unused Windows apps", 8, opt.Debloat, () => Task.Run(() => SystemTasks.RemoveDebloatAppsAsync(_logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Deep Windows system file repair", 20, opt.Repair, () => Task.Run(() => SystemTasks.RunSystemRepairAsync(_logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Cleaning junk temporary files & refreshing browser net", 6, opt.Clean, () => Task.Run(() => SystemTasks.RunCacheCleanupAsync(_logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Turning off unused old network settings", 4, opt.IPv6, () => Task.Run(() => SystemTasks.DisableIPv6Async(_logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Boosting Wi-Fi & Cable internet speed", 7, opt.Net, () => Task.Run(() => SystemTasks.RunNetworkTuningAsync(opt.ConnMode, opt.ConnText, _logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Ensuring .NET Framework 3.5 support", 4, opt.Install && DiagnosticsService.GetNetFx3State() != "Enabled", () => Task.Run(() => SystemTasks.ConfirmNetFx3Async(_logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Updating Installers folder with latest official versions", 8, opt.Winget, () => Task.Run(() => InstallersCache.RefreshInstallersAsync(opt.InstallDir, opt.InstallDevTools, _logger, null))),
                Tuple.Create<string, double, bool, Func<Task>>("Installing local programs", 12, opt.Local || opt.Winget, () => Task.Run(() => SystemTasks.RunLocalInstallsAsync(opt.InstallDir, opt.InstallDevTools, _logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Installing phone video playback support & extras", 10, opt.OnlineManifest, () => Task.Run(() => SystemTasks.RunOnlineManifestInstallsAsync(opt.ManifestUrl, _config.InstallersDriveFolderUrl, _appDir, opt.InstallDir, _logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Installing essential apps & program support files", 14, opt.Winget, () => Task.Run(() => SystemTasks.RunWingetSdkInstallsAsync(opt.InstallDir, _config.InstallersDriveFolderUrl, _profile, opt.InstallDevTools, _logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Applying Windows Update settings", 4, needPolicy, () => Task.Run(() => SystemTasks.ApplyUpdateAndDefenderPolicyAsync(opt, _logger))),
                Tuple.Create<string, double, bool, Func<Task>>("Opening official PC drivers website in Google Chrome", 2, opt.OpenOemDrivers, () => OemDriversHelper.OpenOfficialDriversAfterChromeAsync(_logger))
            };

            List<Tuple<string, double, bool, Func<Task>>> active = tasks.FindAll(t => t.Item3);
            if (active.Count == 0) { _logger.Warn("No tasks selected."); return; }

            double totalWeight = 0;
            foreach (Tuple<string, double, bool, Func<Task>> t in active) totalWeight += t.Item2;

            _logger.ClearResults();
            SystemTasks.ResetSessionInstallFlags();
            SetUiBusy(true);
            int cOk = 0, cWarn = 0, cFail = 0, cSkip = 0;
            try
            {
                double doneWeight = 0;
                for (int i = 0; i < active.Count; i++)
                {
                    if (abortedByHeavyVirus)
                    {
                        _logger.Warn("Setup stopped by user choice after heavy malware alert.");
                        break;
                    }
                    Tuple<string, double, bool, Func<Task>> t = active[i];
                    _logger.SetProgressRange((doneWeight / totalWeight) * 100.0, (t.Item2 / totalWeight) * 100.0);
                    _logger.SetStatus(string.Format("[{0}/{1}] {2} ...", i + 1, active.Count, t.Item1));
                    _logger.Step(string.Format("[{0}/{1}] {2}", i + 1, active.Count, t.Item1));
                    try { await t.Item4(); }
                    catch (Exception ex) { _logger.Error("Error in '" + t.Item1 + "': " + ex.Message); _logger.AddResult(t.Item1, "FAIL", ex.Message); }
                    doneWeight += t.Item2;
                    _logger.SetProgress((int)Math.Round((doneWeight / totalWeight) * 100.0));
                }

                if (!abortedByHeavyVirus && _profile.IsWin11 && (opt.SystemTweaks || opt.EgyptSetup))
                {
                    await Task.Run(() => RefreshDesktopShellOnce());
                }

                _logger.Step("================ SUMMARY ================");
                List<string> skippedInstalledNames = new List<string>();
                HashSet<string> skippedInstalledKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (TaskResult r in _logger.GetResultsSnapshot())
                {
                    if (r.Status == "SKIP" && !string.IsNullOrEmpty(r.Detail) && r.Detail.StartsWith("Already installed", StringComparison.OrdinalIgnoreCase))
                    {
                        string cleanName = r.Task ?? "";
                        if (cleanName.StartsWith("Install ", StringComparison.OrdinalIgnoreCase)) cleanName = cleanName.Substring(8);
                        if (cleanName.StartsWith("Cloud ", StringComparison.OrdinalIgnoreCase)) cleanName = cleanName.Substring(6);
                        cleanName = System.Text.RegularExpressions.Regex.Replace(cleanName, @"\s*\((?:Official|GitHub Official|Offline|Latest|x64)\)", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                        cleanName = System.Text.RegularExpressions.Regex.Replace(cleanName, @"\s+\d+\.\d+(?:\.\d+)*$", "").Trim();
                        if (cleanName.Length > 0 && skippedInstalledKeys.Add(cleanName))
                            skippedInstalledNames.Add(cleanName);
                        continue;
                    }
                    string lvl = r.Status == "OK" ? "OK" : (r.Status == "WARN" ? "WARN" : (r.Status == "FAIL" ? "ERROR" : "INFO"));
                    if (r.Status == "OK") cOk++; else if (r.Status == "WARN") cWarn++; else if (r.Status == "FAIL") cFail++; else cSkip++;
                    _logger.Log(string.Format("{0,-4} {1}{2}", r.Status, r.Task, string.IsNullOrEmpty(r.Detail) ? "" : (" - " + r.Detail)), lvl);
                }
                if (skippedInstalledNames.Count > 0)
                {
                    cSkip += skippedInstalledNames.Count;
                    _logger.Log(string.Format("SKIP Already installed ({0}): {1}", skippedInstalledNames.Count, string.Join(", ", skippedInstalledNames.ToArray())), "INFO");
                }
                _logger.Step(string.Format("Totals -> OK: {0} | WARN: {1} | FAIL: {2} | SKIP: {3}", cOk, cWarn, cFail, cSkip));
                _logger.Info("Full diagnostics log: " + _logger.LogFile);

                if (opt.UploadBetaLog)
                    await LogUploadService.UploadBetaLogAsync(_config, _profile, _logger);

                _logger.SetProgress(100);
                _logger.SetStatus(T("All selected tasks completed successfully!", "انتهت جميع المهام المختارة بنجاح!"));
            }
            finally
            {
                UpdateLiveBadge();
                SetUiBusy(false);
            }

            if (!abortedByHeavyVirus && firstStepExclTotal > 0)
            {
                if (ShowMsg(
                    string.Format("{0} Windows Defender exclusion(s) were processed during the scan.\r\n\r\nAll removed items stay PERMANENTLY SAVED inside 'Saved & Exclusions -> Saved Removed Archive' so you can leave them removed while running a Full Scan and restore trusted apps anytime later.\r\n\r\nOpen the Saved Exclusions Archive now?", firstStepExclTotal),
                    string.Format("تم التعامل مع {0} استثناء في برنامج الحماية أثناء الفحص.\r\n\r\nكل ما تم حذفه محفوظ بشكل دائم في خانة «أرشيف الاستثناءات» حتى تتمكن من تركها محذوفة وعمل فحص كامل للجهاز أولاً ثم استرجاع الموثوق منها في أي وقت لاحقاً.\r\n\r\nهل ترغب في فتح أرشيف الاستثناءات المحذوفة الآن؟", firstStepExclTotal),
                    "Saved Exclusions Archive", "أرشيف الاستثناءات المحذوفة", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                {
                    using (ExclusionsDialog edlg = new ExclusionsDialog(_logger, Icon, _darkMode, _arabicMode, true))
                        edlg.ShowDialog(this);
                    UpdateLiveBadge();
                }
            }

            if (!abortedByHeavyVirus)
            {
                if (opt.Install)
                {
                    List<string> cleanTargets = null;
                    bool hasLocalInstFolder = false;
                    long cleanBytes = await Task.Run(() => SystemTasks.FindCleanableInstallerFiles(_appDir, opt.InstallDir, opt.DriversDir, out cleanTargets, out hasLocalInstFolder));
                    if (cleanBytes >= 512L * 1024L && cleanTargets.Count > 0)
                    {
                        string szText = NativeHelpers.FormatSize(cleanBytes);
                        string enClean = hasLocalInstFolder
                            ? string.Format("Do you want to delete the downloaded setup caches and local Installers folder on C: to free up {0} of disk space?\r\n\r\n(USB flash drives, external drives, and installed programs are never touched.)", szText)
                            : string.Format("Do you want to delete the temporary setup files downloaded during installation to free up {0} of disk space?\r\n\r\n(All installed programs stay intact.)", szText);
                        string arClean = hasLocalInstFolder
                            ? string.Format("هل تريد حذف ملفات التثبيت المؤقتة وفولدر Installers الموجود على القرص C: لتوفير مساحة {0}؟\r\n\r\n(البرامج المثبّتة والفلاشات والأقراص الأخرى لا تُمس نهائياً.)", szText)
                            : string.Format("هل تريد حذف ملفات التحميل المؤقتة التي تم تنزيلها أثناء التثبيت لتوفير مساحة {0}؟\r\n\r\n(كل البرامج المثبّتة ستظل موجودة كما هي.)", szText);

                        MessageBoxOptions mbOpts = _arabicMode ? (MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) : (MessageBoxOptions)0;
                        DialogResult cleanAns = MessageBox.Show(
                            this,
                            _arabicMode ? arClean : enClean,
                            _arabicMode ? "توفير مساحة بعد التثبيت — iBOGY" : "Free Disk Space After Setup — iBOGY",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question,
                            MessageBoxDefaultButton.Button2,
                            mbOpts);
                        if (cleanAns == DialogResult.Yes)
                        {
                            long freed = await Task.Run(() => SystemTasks.DeleteCleanableInstallerFiles(cleanTargets, _logger));
                            _logger.Ok("Post-install cleanup freed " + NativeHelpers.FormatSize(freed));
                            await RefreshDetectedCountsAsync(false);
                        }
                    }
                }
                PromptWallpaperOnceIfDesired();
                bool restartHelpful = (opt.Clean || opt.IPv6 || opt.SetNonUnicode || opt.RepairServices || opt.Repair || runDefenderRepairAndScanFirst);
                string enDone = string.Format("All selected tasks completed successfully!\r\n\r\nOK: {0}  |  WARN: {1}  |  FAIL: {2}  |  SKIP: {3}", cOk, cWarn, cFail, cSkip);
                string arDone = string.Format("تم الانتهاء من جميع المهام المختارة بنجاح!\r\n\r\nالناجح: {0}   |   تحذيرات: {1}   |   أخطاء: {2}   |   تم تخطيه: {3}", cOk, cWarn, cFail, cSkip);
                await SafeRestartHelper.ShowCompletionDialogAsync(
                    this, Icon, _darkMode, _arabicMode,
                    "Setup Completed - iBOGY", "اكتمل التنفيذ بنجاح",
                    enDone, arDone, restartHelpful, _logger);
            }
        }

        // =========================================================================
        // DEDICATED VIRUS RESCUE & WINDOWS DLL REPAIR WORKFLOW (EN / AR)
        // =========================================================================
        private async Task RunVirusRescueWorkflowAsync()
        {
            if (_running) return;

            string enIntro =
                "Virus Rescue & Windows Repair (without reinstalling Windows):\r\n\r\n" +
                "1) Turns Windows Update, Antivirus & Firewall back ON and removes all antivirus folder exceptions so viruses have nowhere to hide (permanently saving your apps/games list so you can restore them later).\r\n" +
                "2) Updates virus definitions and runs a Quick Virus Scan (warns you right away if your PC is heavily infected).\r\n" +
                "3) Cleans junk temporary files and checks/repairs damaged Windows system files.\r\n" +
                "4) Reinstalls all official Microsoft & program support files so your apps and games open normally again.\r\n\r\n" +
                "Start Virus Rescue mode now?";

            string arIntro =
                "إنقاذ وإصلاح الويندوز من الفيروسات (بدون عمل ويندوز جديد):\r\n\r\n" +
                "١) يعيد تشغيل التحديثات ومضاد الفيروسات وجدار الحماية، ويمسح أي استثناءات مخفية حتى لا يختبئ أي فيروس (مع حفظ قائمة ببرامجك وألعابك لاسترجاعها في أي وقت بعد الفحص الكامل).\r\n" +
                "٢) يحدّث قاعدة الفيروسات ويعمل فحصاً سريعاً للجهاز، وينبّهك فوراً لو الإصابة كبيرة.\r\n" +
                "٣) ينظّف الملفات المؤقتة ويفحص ويصلّح ملفات نظام الويندوز التالفة.\r\n" +
                "٤) يعيد تثبيت وإصلاح جميع ملفات تشغيل البرامج والألعاب الأساسية حتى تفتح برامجك بشكل طبيعي.\r\n\r\n" +
                "هل نبدأ وضع إنقاذ الفيروسات الآن؟";

            if (ShowMsg(enIntro, arIntro, "Virus Rescue & Repair - iBOGY", "إنقاذ الويندوز من الفيروسات", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            _skipWinUpdateOnRun = false;
            _rbWUOn.Checked = true;

            _logger.ClearResults();
            SystemTasks.ResetSessionInstallFlags();
            SetUiBusy(true);
            bool abortedByUser = false;
            int exclTotalSnapshot = 0, exclDangerRemoved = 0, exclAppsRemoved = 0, exclNotRemoved = 0;
            try
            {
                _logger.Step("================ VIRUS RESCUE & REPAIR STARTED ================");

                _logger.SetProgressRange(0, 30);
                _logger.Step("[1/4] Force-enabling Windows Update, repairing Defender, clearing ALL exclusions & running Quick Scan");
                SystemTasks.VirusScanReport scanRep = await Task.Run(() => SystemTasks.ForceRestoreUpdateDefenderAndQuickScanAsync(_logger, true));
                exclTotalSnapshot = scanRep.ExclusionsSnapshot.Count;
                exclDangerRemoved = scanRep.SuspiciousExclusionsCleaned;
                exclAppsRemoved = scanRep.UserExclusionsRemoved;
                exclNotRemoved = scanRep.ExclusionsNotRemoved;
                UpdateLiveBadge();

                if (scanRep.DefenderBinariesMissing)
                {
                    DialogResult rMiss = ShowMsg(
                        "Important Notice: Windows Defender engine binaries are completely stripped from this custom Windows ISO.\r\n\r\nWithout an antivirus engine, stubborn malware cannot be auto-removed. We recommend backing up your files and clean-installing stock Windows, or continuing now to repair system files & runtime DLLs only.\r\n\r\nContinue with system & DLL repair now?",
                        "تنبيه مهم: ملفات محرك الحماية ممسوحة نهائياً من نسخة الويندوز المعدلة هذه.\r\n\r\nبدون برنامج حماية لن يتمكن النظام من حذف الفيروسات العنيدة تلقائياً.\r\nننصح بنقل ملفاتك المهمة وتثبيت نسخة ويندوز أصلية نظيفة، أو يمكنك المتابعة الآن لإصلاح ملفات النظام وحزم التشغيل فقط.\r\n\r\nهل ترغب في المتابعة لإصلاح ملفات النظام وحزم التشغيل الآن؟",
                        "Defender Binaries Missing", "ملفات الحماية غير موجودة", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (rMiss != DialogResult.Yes)
                    {
                        abortedByUser = true;
                        _logger.Warn("Virus Rescue aborted by user choice.");
                        return;
                    }
                }

                // Only trigger heavy-infection alert on REAL malware threats or IFEO system hijacks (never on removed user exclusions when threats == 0!)
                bool heavyInfection = scanRep.SevereMalwareFound
                    || scanRep.ThreatsDetected >= 5
                    || scanRep.IfeoHijacksCleaned >= 2
                    || (scanRep.ThreatsDetected >= 2 && scanRep.IfeoHijacksCleaned >= 1);

                if (heavyInfection)
                {
                    string enHeavy = string.Format(
                        "CRITICAL WARNING: Heavy malware infection detected!\r\n(Threats: {0} | Hijacks removed: {1} | Exclusions removed: {2})\r\n\r\nYou have two options:\r\n1) Safest option: back up important files and clean-install Windows.\r\n2) Continue repair: takes longer to clean and repair system files & runtime DLLs.\r\n\r\nContinue repair now?",
                        scanRep.ThreatsDetected, scanRep.IfeoHijacksCleaned, scanRep.SuspiciousExclusionsCleaned);
                    string arHeavy = string.Format(
                        "تحذير خطير: الجهاز مصاب بفيروسات بدرجة كبيرة جداً!\r\n(عدد التهديدات: {0}  |  مفاتيح تخريب محذوفة: {1}  |  استثناءات محذوفة: {2})\r\n\r\nأمامك اختياران الآن:\r\n١) الأفضل والأضمن تماماً: عمل نسخة ويندوز جديدة نظيفة بعد نقل ملفاتك المهمة.\r\n٢) الاستمرار في الإصلاح: سيستغرق وقتاً أطول لإكمال التنظيف وإصلاح ملفات النظام والمكتبات.\r\n\r\nهل تريد الاستمرار في محاولة الإصلاح الآن؟",
                        scanRep.ThreatsDetected, scanRep.IfeoHijacksCleaned, scanRep.SuspiciousExclusionsCleaned);

                    _logger.Warn("Heavy malware infection alert shown to user.");
                    DialogResult rHeavy = ShowMsg(enHeavy, arHeavy, "Heavy Malware Alert!", "إنذار: إصابة فيروسات شديدة!", MessageBoxButtons.YesNo, MessageBoxIcon.Error);
                    if (rHeavy != DialogResult.Yes)
                    {
                        abortedByUser = true;
                        _logger.Warn("User chose to stop repair for a clean Windows install.");
                        return;
                    }
                    _logger.Info("User chose to continue system and runtime repair.");
                }

                _logger.SetProgressRange(30, 10);
                _logger.Step("[2/4] Repairing stopped Windows services & cleaning junk temporary files");
                await Task.Run(() => SystemTasks.RepairBrokenServicesAsync(_autoLocalDir, _config.InstallersDriveFolderUrl, _profile, _logger, true));
                await Task.Run(() => SystemTasks.RunCacheCleanupAsync(_logger));

                _logger.SetProgressRange(40, 30);
                _logger.Step("[3/4] Checking & repairing damaged Windows system files");
                await Task.Run(() => SystemTasks.RunSmartSystemRepairAsync(_logger));

                _logger.SetProgressRange(70, 30);
                _logger.Step("[4/4] Reinstalling & repairing essential program support files");
                await Task.Run(() => SystemTasks.RepairAndReinstallCoreSdksAndRuntimesAsync(_autoLocalDir, _profile, _logger));

                _logger.Step("================ VIRUS RESCUE SUMMARY ================");
                int cOk = 0, cWarn = 0, cFail = 0, cSkip = 0;
                foreach (TaskResult r in _logger.GetResultsSnapshot())
                {
                    string lvl = r.Status == "OK" ? "OK" : (r.Status == "WARN" ? "WARN" : (r.Status == "FAIL" ? "ERROR" : "INFO"));
                    if (r.Status == "OK") cOk++; else if (r.Status == "WARN") cWarn++; else if (r.Status == "FAIL") cFail++; else cSkip++;
                    _logger.Log(string.Format("{0,-4} {1}{2}", r.Status, r.Task, string.IsNullOrEmpty(r.Detail) ? "" : (" - " + r.Detail)), lvl);
                }
                _logger.Step(string.Format("Totals -> OK: {0} | WARN: {1} | FAIL: {2} | SKIP: {3}", cOk, cWarn, cFail, cSkip));
                _logger.Ok("Virus Rescue finished! Please run a Full Scan and keep Windows Defender enabled.");

                if (_chkBetaUpload.Checked)
                    await LogUploadService.UploadBetaLogAsync(_config, _profile, _logger);

                _logger.SetProgress(100);
                _logger.SetStatus(T("Virus Rescue & DLL Repair completed successfully!", "تم إنقاذ الويندوز وإصلاح ملفات النظام وحزم التشغيل بنجاح!"));
            }
            finally
            {
                UpdateLiveBadge();
                SetUiBusy(false);
            }

            if (abortedByUser) return;

            if (exclTotalSnapshot > 0)
            {
                if (ShowMsg(
                    string.Format("All Windows Defender exclusions were removed during Virus Rescue for a clean zero-blind-spot scan:\r\n" +
                        "- Dangerous exclusions removed: {0}\r\n" +
                        "- App / Game / Tool exclusions removed (permanently saved): {1}\r\n" +
                        "{2}\r\n" +
                        "GOOD NEWS: Everything removed is PERMANENTLY SAVED in 'Saved & Exclusions -> Saved Removed Archive' (even if you close iBOGY or restart Windows!).\r\n\r\n" +
                        "Tip: You can click 'No' right now to keep them removed while you run a Full Scan in Windows Security, then come back anytime later to restore your trusted apps/games in 1 click!\r\n\r\n" +
                        "Open the Saved Removed Exclusions Archive now?",
                        exclDangerRemoved, exclAppsRemoved, exclNotRemoved > 0 ? ("- Could not remove (locked): " + exclNotRemoved + "\r\n") : ""),
                    string.Format("تم حذف جميع استثناءات برنامج الحماية أثناء وضع الإنقاذ لضمان فحص الجهاز بالكامل بدون ثغرات:\r\n" +
                        "• استثناءات ضارة تم حذفها: {0}\r\n" +
                        "• استثناءات برامج وألعاب تم حذفها (محفوظة بشكل دائم): {1}\r\n" +
                        "{2}\r\n" +
                        "كل ما تم حذفه محفوظ بشكل دائم داخل خانة «أرشيف الاستثناءات المحذوفة» حتى لو أغلقت البرنامج أو أعدت تشغيل الجهاز!\r\n\r\n" +
                        "نصيحة: يمكنك الضغط على لا الآن لتركها محذوفة أثناء عمل الفحص الكامل من إعدادات الحماية، وبعد انتهاء الفحص افتح «أرشيف الاستثناءات» في أي وقت لاسترجاع برامجك وألعابك الموثوقة بضغطة واحدة!\r\n\r\n" +
                        "هل تريد فتح أرشيف الاستثناءات المحذوفة الآن؟",
                        exclDangerRemoved, exclAppsRemoved, exclNotRemoved > 0 ? ("• لم يمكن حذفها: " + exclNotRemoved + "\r\n") : ""),
                    "Saved Removed Exclusions Archive", "أرشيف الاستثناءات المحذوفة المحفوظة", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                {
                    using (ExclusionsDialog edlg = new ExclusionsDialog(_logger, Icon, _darkMode, _arabicMode, true))
                        edlg.ShowDialog(this);
                }
            }

            string enAdvice =
                "System cleanup, file repair, and runtime DLL restoration completed!\r\n\r\n" +
                "Important advice so malware does not return:\r\n" +
                "1) Run a Full Scan of all drives now in Windows Security.\r\n" +
                "2) Never disable Windows Defender again.\r\n" +
                "3) Restart your PC to finalize all repairs.\r\n\r\n" +
                "Open Windows Security now to start a Full Scan?";

            string arAdvice =
                "الحمد لله! تم تنظيف النظام وإصلاح ملفات الويندوز وحزم التشغيل بنجاح.\r\n\r\n" +
                "نصيحة مهمة جداً حتى لا يعود الفيروس مرة أخرى:\r\n" +
                "١) قم بعمل فحص كامل للجهاز كله الآن من إعدادات الحماية حتى يتم حذف أي ملف مخفي في باقي الأقراص.\r\n" +
                "٢) لا تقم بإيقاف برنامج الحماية الأساسي لأي سبب مرة أخرى.\r\n" +
                "٣) قم بإعادة تشغيل الجهاز لتثبيت جميع الإصلاحات.\r\n\r\n" +
                "هل ترغب في فتح صفحة الحماية الآن لبدء الفحص الكامل فوراً؟";

            if (ShowMsg(enAdvice, arAdvice, "Important: Run a Full Scan", "نصيحة مهمة: قم بعمل فحص كامل", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            {
                try { Process.Start(new ProcessStartInfo("windowsdefender://threat") { UseShellExecute = true }); }
                catch { try { Process.Start(new ProcessStartInfo("ms-settings:windowsdefender") { UseShellExecute = true }); } catch { } }
            }

            PromptWallpaperOnceIfDesired();

            await SafeRestartHelper.ShowCompletionDialogAsync(
                this, Icon, _darkMode, _arabicMode,
                "Virus Rescue & Repair Completed",
                "اكتمل إنقاذ وإصلاح الويندوز بنجاح",
                "System cleanup, file repair, and runtime DLL restoration are complete!\r\nPlease keep Windows Defender ON and run a Full Scan from Windows Security.",
                "تم تنظيف النظام وإصلاح ملفات الويندوز وحزم التشغيل بنجاح!\r\nحافظ على تشغيل برنامج الحماية وقم بعمل فحص كامل من إعدادات الحماية.",
                true, _logger);
        }

        private void OpenWallpaperDialog(bool isPostRunPrompt)
        {
            if (_running) return;
            using (WallpaperDialog wd = new WallpaperDialog(_logger, Icon, _darkMode, _arabicMode, isPostRunPrompt))
            {
                wd.ShowDialog(this);
                if (wd.WallpaperApplied) _wallpaperPromptedThisSession = true;
            }
        }

        private void PromptWallpaperOnceIfDesired()
        {
            if (_wallpaperPromptedThisSession) return;
            _wallpaperPromptedThisSession = true;
            OpenWallpaperDialog(true);
        }
    }
}
