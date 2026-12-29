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
