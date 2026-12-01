using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace iBogy
{
    public class TaskResult
    {
        public string Task { get; set; }
        public string Status { get; set; } // OK | WARN | FAIL | SKIP
        public string Detail { get; set; }
    }

    public class AppLogger
    {
        private readonly object _lock = new object();
        public string LogDir { get; private set; }
        public string LogFile { get; private set; }
        public List<TaskResult> Results { get; private set; }

        public event Action<string, string> OnLogLine;      // line, level
        public event Action<string> OnStatusChanged;
        public event Action<int> OnProgressChanged;
        public event Action<int, string> OnDownloadProgressChanged; // pct (0..100, -1=indeterminate), label

        private double _progBase = 0.0;
        private double _progSpan = 100.0;
        private string _statusText = "Ready.";

        public AppLogger(string baseDir)
        {
            Results = new List<TaskResult>();
            try
            {
                LogDir = Path.Combine(baseDir, "Logs");
                Directory.CreateDirectory(LogDir);
                string probe = Path.Combine(LogDir, ".write_test");
                File.WriteAllText(probe, "");
                File.Delete(probe);
            }
            catch
            {
                LogDir = Path.Combine(Path.GetTempPath(), "iBogy_Logs");
                try { Directory.CreateDirectory(LogDir); } catch { }
            }
            LogFile = Path.Combine(LogDir, "iBogy_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".log");
        }

        public void WriteRawBlock(string text)
        {
            lock (_lock)
            {
                try { File.AppendAllText(LogFile, text + Environment.NewLine, Encoding.UTF8); } catch { }
            }
        }

        public void Log(string message, string level)
        {
            if (string.IsNullOrEmpty(level)) level = "INFO";
            string line = string.Format(CultureInfo.InvariantCulture, "[{0}] [{1}] {2}", DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture), level, message);
            lock (_lock)
            {
                try { File.AppendAllText(LogFile, line + Environment.NewLine, Encoding.UTF8); } catch { }
            }
            Action<string, string> h = OnLogLine;
            if (h != null) h(line, level);
        }

        public void Info(string m)  { Log(m, "INFO"); }
        public void Ok(string m)    { Log(m, "OK"); }
        public void Warn(string m)  { Log(m, "WARN"); }
        public void Error(string m) { Log(m, "ERROR"); }
        public void Step(string m)  { Log(m, "STEP"); }

        public void AddResult(string task, string status, string detail)
        {
            lock (_lock)
            {
                Results.Add(new TaskResult { Task = task, Status = status, Detail = detail ?? "" });
            }
        }

        public void ClearResults()
        {
            lock (_lock) { Results.Clear(); }
        }

        public List<TaskResult> GetResultsSnapshot()
        {
            lock (_lock) { return new List<TaskResult>(Results); }
        }

        public void SetProgressRange(double basePct, double spanPct)
        {
            _progBase = basePct;
            _progSpan = spanPct;
            SetProgress((int)Math.Round(basePct));
        }

        public void SetSubProgress(double fraction)
        {
            if (fraction < 0.0) fraction = 0.0;
            if (fraction > 1.0) fraction = 1.0;
            SetProgress((int)Math.Round(_progBase + _progSpan * fraction));
        }

        public void SetProgress(int pct)
        {
            if (pct < 0) pct = 0;
            if (pct > 100) pct = 100;
            Action<int> h = OnProgressChanged;
            if (h != null) h(pct);
        }

        public void SetDownloadProgress(int pct, string text)
        {
            if (pct > 100) pct = 100;
            if (pct < -1) pct = -1;
            Action<int, string> h = OnDownloadProgressChanged;
            if (h != null) h(pct, text ?? "");
        }

        public void SetStatus(string text)
        {
            _statusText = text ?? "";
            Action<string> h = OnStatusChanged;
            if (h != null) h(_statusText);
        }

        public string GetStatus()
        {
            return _statusText;
        }

        public string ReadFullLog()
        {
            lock (_lock)
            {
                try
                {
                    if (File.Exists(LogFile))
                        return File.ReadAllText(LogFile, Encoding.UTF8);
                }
                catch { }
                return "";
            }
        }
    }
}
