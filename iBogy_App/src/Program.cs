using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace iBogy
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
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

            bool resumeMobileDrivers = false;
            string updatedFromVersion = "";
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i];
                    if (string.Equals(a, "--resume-mobile-drivers", StringComparison.OrdinalIgnoreCase))
                    {
                        resumeMobileDrivers = true;
                    }
                    else if (string.Equals(a, "--updated-from", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        updatedFromVersion = args[i + 1];
                        i++;
                    }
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

            Application.Run(new MainForm(appDir, config, profile, logger, resumeMobileDrivers, updatedFromVersion));
        }
    }
}
