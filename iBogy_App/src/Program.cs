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

        [STAThread]
        private static void Main(string[] args)
        {
            bool createdNew = true;
            using (Mutex singleMutex = new Mutex(true, @"Local\iBogy_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    BringExistingInstanceToFront();
                    return;
                }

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

                bool resumeMobileDrivers = false;
                if (args != null)
                {
                    for (int i = 0; i < args.Length; i++)
                    {
                        if (string.Equals(args[i], "--resume-mobile-drivers", StringComparison.OrdinalIgnoreCase))
                            resumeMobileDrivers = true;
                    }
                }

                string appDir = AppDomain.CurrentDomain.BaseDirectory;
                if (string.IsNullOrWhiteSpace(appDir)) appDir = Environment.CurrentDirectory;

                AppConfig config = AppConfig.Load(appDir);
                SystemProfile profile = DiagnosticsService.DetectBasicOS();
                AppLogger logger = new AppLogger(appDir);

                Application.ThreadException += (s, e) =>
                {
                    logger.Error("Unhandled UI error: " + e.Exception.Message);
                    if (MainForm.DetectWindowsArabicDisplayLanguage())
                        MessageBox.Show("حدث خطأ غير متوقع:\r\n" + e.Exception.Message, "تنبيه", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
                    else
                        MessageBox.Show("Unexpected error: " + e.Exception.Message, AppConfig.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                };

                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    Exception ex = e.ExceptionObject as Exception;
                    logger.Error("Unhandled domain error: " + (ex != null ? ex.Message : Convert.ToString(e.ExceptionObject)));
                };

                TaskScheduler.UnobservedTaskException += (s, e) =>
                {
                    try { e.SetObserved(); } catch { }
                    if (e.Exception != null)
                        logger.Warn("Background task exception observed: " + e.Exception.GetBaseException().Message);
                };

                Application.Run(new MainForm(appDir, config, profile, logger, resumeMobileDrivers, ""));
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
