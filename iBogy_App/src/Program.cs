using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace iBogy
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        private const int SW_RESTORE = 9;
        private static Mutex _singleMutex;
        private static bool _ownsSingleMutex = false;

        public static void ReleaseSingleInstanceMutex()
        {
            try
            {
                if (_singleMutex != null)
                {
                    if (_ownsSingleMutex)
                    {
                        try { _singleMutex.ReleaseMutex(); } catch { }
                        _ownsSingleMutex = false;
                    }
                    try { _singleMutex.Dispose(); } catch { }
                    _singleMutex = null;
                }
            }
            catch { }
        }

        private static void WaitForPidExit(int pid, int timeoutMs)
        {
            if (pid <= 0) return;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    if (p != null && !p.HasExited) p.WaitForExit(timeoutMs);
                }
            }
            catch { }
        }

        private static void CleanupOldExecutable(string oldPath)
        {
            if (string.IsNullOrWhiteSpace(oldPath)) return;
            try
            {
                string fullOld = Path.GetFullPath(oldPath);
                string fullCur = Path.GetFullPath(Application.ExecutablePath);
                if (string.Equals(fullOld, fullCur, StringComparison.OrdinalIgnoreCase)) return;
                if (!fullOld.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                    !fullOld.EndsWith(".exe.old", StringComparison.OrdinalIgnoreCase)) return;
                if (!File.Exists(fullOld)) return;

                for (int attempt = 0; attempt < 16; attempt++)
                {
                    try
                    {
                        File.Delete(fullOld);
                        return;
                    }
                    catch
                    {
                        Thread.Sleep(250);
                    }
                }
            }
            catch { }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            if (args != null)
            {
                bool runSelfTest = false;
                string outFile = "";
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--self-test", StringComparison.OrdinalIgnoreCase)) runSelfTest = true;
                    else if (string.Equals(args[i], "--self-test-out", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) outFile = args[++i];
                }
                if (runSelfTest)
                {
                    Environment.ExitCode = RunSelfTests(outFile);
                    return;
                }
            }

            bool resumeMobileDrivers = false;
            string updatedFromVersion = "";
            int waitPid = 0;
            string cleanupOldPath = "";
            string applyUpdateTarget = "";

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i] ?? "";
                    if (string.Equals(a, "--resume-mobile-drivers", StringComparison.OrdinalIgnoreCase))
                        resumeMobileDrivers = true;
                    else if (string.Equals(a, "--updated-from", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        updatedFromVersion = args[++i];
                    else if (string.Equals(a, "--wait-pid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        int.TryParse(args[++i], out waitPid);
                    else if (string.Equals(a, "--cleanup-old", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        cleanupOldPath = args[++i];
                    else if (string.Equals(a, "--apply-update", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                        applyUpdateTarget = args[++i];
                }
            }

            if (waitPid > 0) WaitForPidExit(waitPid, 15000);

            // FAT32 USB fallback helper mode: copy verified helper EXE over target EXE, then relaunch & clean up helper
            if (!string.IsNullOrWhiteSpace(applyUpdateTarget))
            {
                try
                {
                    string selfExe = Application.ExecutablePath;
                    string targetFull = Path.GetFullPath(applyUpdateTarget);
                    for (int attempt = 0; attempt < 20; attempt++)
                    {
                        try
                        {
                            File.Copy(selfExe, targetFull, true);
                            break;
                        }
                        catch
                        {
                            Thread.Sleep(300);
                        }
                    }
                    if (!string.IsNullOrWhiteSpace(cleanupOldPath)) CleanupOldExecutable(cleanupOldPath);
                    int helperPid = Process.GetCurrentProcess().Id;
                    string relaunchArgs = string.Format("--wait-pid {0} --cleanup-old \"{1}\"", helperPid, selfExe);
                    if (!string.IsNullOrWhiteSpace(updatedFromVersion))
                        relaunchArgs += string.Format(" --updated-from \"{0}\"", updatedFromVersion);
                    ProcessStartInfo psi = new ProcessStartInfo(targetFull, relaunchArgs);
                    psi.UseShellExecute = true;
                    psi.WorkingDirectory = Path.GetDirectoryName(targetFull);
                    Process.Start(psi);
                }
                catch { }
                return;
            }

            if (!string.IsNullOrWhiteSpace(cleanupOldPath))
            {
                CleanupOldExecutable(cleanupOldPath);
            }

            bool createdNew = false;
            int maxTries = (waitPid > 0 || !string.IsNullOrWhiteSpace(updatedFromVersion)) ? 16 : 1;
            for (int attempt = 0; attempt < maxTries; attempt++)
            {
                bool isNew = false;
                Mutex m = new Mutex(true, @"Local\iBogy_SingleInstance_Mutex", out isNew);
                if (isNew)
                {
                    _singleMutex = m;
                    _ownsSingleMutex = true;
                    createdNew = true;
                    break;
                }
                try { m.Dispose(); } catch { }
                if (attempt + 1 < maxTries) Thread.Sleep(250);
            }

            if (!createdNew)
            {
                BringExistingInstanceToFront();
                return;
            }

            try
            {
                Application.EnableVisualStyles();
                // Use GDI+ text rendering (true) to prevent Windows 11 GDI TextRenderer Arabic RTL mid-word breaks & trailing-character clipping
                Application.SetCompatibleTextRenderingDefault(true);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

                bool isArStartup = MainForm.DetectWindowsArabicDisplayLanguage();

                if (Environment.OSVersion.Version.Major < 10)
                {
                    if (isArStartup)
                        MessageBox.Show("نظام التشغيل غير مدعوم. البرنامج يدعم ويندوز ١٠ وويندوز ١١ فقط.", "تنبيه", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                    else
                        MessageBox.Show("Unsupported OS. iBogy supports Windows 10 and Windows 11 only.", AppConfig.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                string appDir = AppDomain.CurrentDomain.BaseDirectory;
                if (string.IsNullOrWhiteSpace(appDir)) appDir = Environment.CurrentDirectory;

                AppConfig config = AppConfig.Load(appDir);
                SystemProfile profile = DiagnosticsService.DetectBasicOS();
                AppLogger logger = new AppLogger(appDir);

                Application.ThreadException += (s, e) =>
                {
                    logger.Error("Unhandled UI error: " + e.Exception.ToString());
                    if (MainForm.DetectWindowsArabicDisplayLanguage())
                        MessageBox.Show("حدث خطأ غير متوقع:\r\n" + e.Exception.Message + "\r\n\r\nيمكنك إرسال تقرير أخطاء مجهول من زر «رفع التقرير» لمساعدتنا في إصلاحه.", "تنبيه", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                    else
                        MessageBox.Show("Unexpected error: " + e.Exception.Message + "\r\n\r\nYou can click \"Send Error Report\" to share an anonymous crash log so we can fix it.", AppConfig.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                };

                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    Exception ex = e.ExceptionObject as Exception;
                    logger.Error("Unhandled domain error: " + (ex != null ? ex.ToString() : Convert.ToString(e.ExceptionObject)));
                };

                TaskScheduler.UnobservedTaskException += (s, e) =>
                {
                    try { e.SetObserved(); } catch { }
                    if (e.Exception != null)
                        logger.Warn("Background task exception observed: " + e.Exception.GetBaseException().Message);
                };

                Application.Run(new MainForm(appDir, config, profile, logger, resumeMobileDrivers, updatedFromVersion));
            }
            finally
            {
                ReleaseSingleInstanceMutex();
            }
        }

        private static int RunSelfTests(string outFile)
        {
            System.Text.StringBuilder log = new System.Text.StringBuilder();
            int failed = 0;
            Action<string, bool, string> check = (name, ok, detail) =>
            {
                string line = (ok ? "PASS [" : "FAIL [") + name + "]" + (string.IsNullOrEmpty(detail) ? "" : ": " + detail);
                log.AppendLine(line);
                Console.WriteLine(line);
                if (!ok) failed++;
            };

            // 1) Version comparison & anti-downgrade
            check("compare_versions",
                UpdateService.CompareVersions("4.3.3", "4.3.2") > 0
                && UpdateService.CompareVersions("4.3.2", "4.3.0-Beta") > 0
                && UpdateService.CompareVersions("4.2.9", "4.3.0") < 0
                && UpdateService.CompareVersions("v4.3.3", "4.3.3") == 0,
                "4.3.3 > 4.3.2 > 4.3.0-Beta");

            // 2) IsPathSafeToDelete & protected folder guards
            check("path_safety",
                !SystemTasks.IsPathSafeToDelete(@"C:\")
                && !SystemTasks.IsPathSafeToDelete(@"C:\Windows")
                && !SystemTasks.IsPathSafeToDelete(@"C:\Program Files")
                && !SystemTasks.IsPathSafeToDelete(@"C:\Users\X\AppData\Local\Downloaded Installations")
                && !SystemTasks.IsPathSafeToDelete(@"C:\Users\X\AppData\Local\Backup")
                && SystemTasks.IsSafeProtectedFolderName("AGEIA Technologies")
                && SystemTasks.IsSafeProtectedFolderName("MSXML 4.0")
                && SystemTasks.IsSafeProtectedFolderName("Visual Studio Setup")
                && SystemTasks.IsSafeProtectedFolderName("TrafficMonitor")
                && SystemTasks.IsPathSafeToDelete(@"C:\Users\X\AppData\Local\DummyOldUninstalledTool"),
                "protected roots/caches/runtimes blocked, orphan allowed");

            // 2b) FolderContainsActiveBinaries (DLL-only library dir protected when includeLibraries=true)
            string tmpLibDir = Path.Combine(Path.GetTempPath(), "ibogy_st_lib_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(tmpLibDir);
                File.WriteAllBytes(Path.Combine(tmpLibDir, "sample.dll"), new byte[] { 0x4D, 0x5A });
                bool exeOnly = SystemTasks.FolderContainsActiveBinaries(tmpLibDir, false);
                bool withLibs = SystemTasks.FolderContainsActiveBinaries(tmpLibDir, true);
                check("active_binary_guard", !exeOnly && withLibs, "exeOnly=" + exeOnly + " withLibs=" + withLibs);
            }
            finally { try { if (Directory.Exists(tmpLibDir)) Directory.Delete(tmpLibDir, true); } catch { } }

            // 3) IsUninstallEntryHealthy (ClickOnce bare command, MSI flags order, broken missing path)
            bool isMsi1, isMsi2, isMsi3;
            string mc1, mc2, mc3, ex1, ex2, ex3;
            bool h1 = SystemTasks.IsUninstallEntryHealthy("ClickOnceFoo", "", "rundll32.exe dfshim.dll,ShArpMaintain Foo.application", "", out isMsi1, out mc1, out ex1);
            bool h2 = SystemTasks.IsUninstallEntryHealthy("SomeApp", "", "MsiExec.exe /quiet /X{11111111-2222-3333-4444-555555555555}", "", out isMsi2, out mc2, out ex2);
            bool h3 = SystemTasks.IsUninstallEntryHealthy("GoneApp", @"C:\NoSuchDir_999", @"C:\NoSuchDir_999\unins000.exe", "", out isMsi3, out mc3, out ex3);
            check("uninstall_health", h1 && h2 && isMsi2 && !h3, "ClickOnce=" + h1 + " MSI=" + h2 + " Broken=" + (!h3));

            // 4) winget upgrade table parser (EN + sensitive app guard)
            string sampleWg =
                "Name                           Id                           Version   Available Source\r\n" +
                "--------------------------------------------------------------------------------------\r\n" +
                "Internet Download Manager      Tonec.InternetDownloadManager 6.42.1   6.42.2    winget\r\n" +
                "7-Zip 24.08 (x64)              7zip.7zip                    24.08     24.09     winget\r\n";
            var parsed = UpdateAppsDialog.ParseWingetUpgradeTable(sampleWg);
            bool wgOk = parsed.Count == 2 && parsed[0].Id == "Tonec.InternetDownloadManager" && parsed[0].Sensitive && !parsed[1].Sensitive;
            check("winget_parser", wgOk, "rows=" + parsed.Count);

            // 5) SharedPrivacy sanitizer (masks PII, preserves DNS & app versions)
            string sample = @"C:\Users\Mostafa Salem\Desktop\a.log | https://www.dell.com/support/home/en-us/product-support/servicetag/ABC1234/drivers | SSID: SalemPhone WiFi | 01012345678 | 192.168.1.44 | test@example.com | 8.8.8.8 | 12.13.12.3";
            string clean = SharedPrivacy.SanitizeLogText(sample);
            bool pOk = !clean.Contains("Mostafa Salem")
                && !clean.Contains("ABC1234")
                && !clean.Contains("SalemPhone")
                && !clean.Contains("01012345678")
                && !clean.Contains("192.168.1.44")
                && !clean.Contains("test@example.com")
                && clean.Contains("8.8.8.8")
                && clean.Contains("12.13.12.3");
            check("privacy_sanitize", pOk, pOk ? "PII masked, DNS/version intact" : clean);

            // 6) DebloatSelectorDialog.AnalyzeIconPixels (blank/all-zero, solid-black w/ margin, colored, dark monochrome glyph)
            bool ha, np;
            int pxN = 22 * 22;
            byte[] zeroBuf = new byte[pxN * 4];
            bool rejZero = !DebloatSelectorDialog.AnalyzeIconPixels(zeroBuf, pxN, true, out ha, out np);

            byte[] blackMargin = new byte[pxN * 4];
            for (int y = 1; y < 21; y++)
                for (int x = 1; x < 21; x++)
                    blackMargin[(y * 22 + x) * 4 + 3] = 255;
            bool rejBlack = !DebloatSelectorDialog.AnalyzeIconPixels(blackMargin, pxN, true, out ha, out np);

            byte[] blueBuf = new byte[pxN * 4];
            for (int i = 0; i < pxN * 4; i += 4) { blueBuf[i] = 212; blueBuf[i + 1] = 120; blueBuf[i + 2] = 0; blueBuf[i + 3] = 255; }
            bool haBlue, npBlue;
            bool okBlue = DebloatSelectorDialog.AnalyzeIconPixels(blueBuf, pxN, true, out haBlue, out npBlue) && !npBlue;

            byte[] monoDark = new byte[pxN * 4];
            for (int i = 0; i < (pxN * 30 / 100) * 4; i += 4) { monoDark[i] = 10; monoDark[i + 1] = 10; monoDark[i + 2] = 10; monoDark[i + 3] = 255; }
            bool haMono, npMono;
            bool okMono = DebloatSelectorDialog.AnalyzeIconPixels(monoDark, pxN, true, out haMono, out npMono) && npMono;

            check("icon_filter", rejZero && rejBlack && okBlue && okMono,
                "rejZero=" + rejZero + " rejBlack=" + rejBlack + " okBlue=" + okBlue + " okMonoPlate=" + okMono);

            if (!string.IsNullOrWhiteSpace(outFile))
            {
                try { File.WriteAllText(outFile, log.ToString(), new System.Text.UTF8Encoding(false)); } catch { }
            }
            return failed == 0 ? 0 : 1;
        }

        private static void BringExistingInstanceToFront()
        {
            try
            {
                Process cur = Process.GetCurrentProcess();
                foreach (Process p in Process.GetProcessesByName(cur.ProcessName))
                {
                    using (p)
                    {
                        if (p.Id != cur.Id && p.MainWindowHandle != IntPtr.Zero)
                        {
                            ShowWindow(p.MainWindowHandle, SW_RESTORE);
                            SetForegroundWindow(p.MainWindowHandle);
                            break;
                        }
                    }
                }
            }
            catch { }
        }
    }
}
