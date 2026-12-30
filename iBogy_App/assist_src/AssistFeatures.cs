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
    public static class SpeedFormatter
    {
        // Exact 4-character dynamic precision matching TrafficMonitor format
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
                if ((c >= '\u0600' && c <= '\u06FF') || (c >= '\uFE70' && c <= '\uFEFF')) arCount++;
                else if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) enCount++;
            }

            if (arCount == 0 && enCount == 0)
            {
                for (int i = 0; i < input.Length; i++)
                    if (EnToAr.ContainsKey(input[i])) enCount++;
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

    internal sealed class HardwareSnapshot
    {
        public int CpuPercent;
        public int MemPercent;
        public double MemUsedGb;
        public int DiskPercent;
        public int GpuPercent = -1;
        public int CpuTempC = -1;
        public int GpuTempC = -1;
    }

    internal static class HardwareMonitorEngine
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME { public uint dwLowDateTime; public uint dwHighDateTime; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLPMLogDataOutput
        {
            public int size;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 512)]
            public int[] sensors;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NVMLUtilization { public uint gpu; public uint memory; }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr AdlAllocDelegate(int size);

        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "ADL2_Main_Control_Create")]
        private static extern int ADL2_Main_Control_Create(AdlAllocDelegate cb, int enumConnectedAdapters, out IntPtr context);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "ADL2_New_QueryPMLogData_Get")]
        private static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int adapterIndex, ref ADLPMLogDataOutput output);
        [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "ADL2_OverdriveN_Temperature_Get")]
        private static extern int ADL2_OverdriveN_Temperature_Get(IntPtr context, int adapterIndex, int tempType, out int tempMilliC);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlInit_v2")]
        private static extern int nvmlInit_v2();
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
        private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetTemperature")]
        private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint temp);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetUtilizationRates")]
        private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NVMLUtilization util);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2PmLogDelegate(IntPtr context, int adapterIndex, ref ADLPMLogDataOutput output);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2TempDelegate(IntPtr context, int adapterIndex, int tempType, out int tempMilliC);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlGetTempDelegate(IntPtr device, int sensorType, out uint temp);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlGetUtilDelegate(IntPtr device, out NVMLUtilization util);

        // Keep callback pinned so GC never collects it while atiadlxx.dll holds a reference
        private static readonly AdlAllocDelegate _adlAllocCb = sz => Marshal.AllocHGlobal(sz);
        private static bool _vendorInitDone = false;
        private static readonly object _initLock = new object();

        private static IntPtr _adlCtx = IntPtr.Zero;
        private static Adl2PmLogDelegate _adlPmLog;
        private static Adl2TempDelegate _adlTemp;
        private static int _adlAdapterIdx = 0;

        private static IntPtr _nvmlDev = IntPtr.Zero;
        private static NvmlGetTempDelegate _nvmlTemp;
        private static NvmlGetUtilDelegate _nvmlUtil;

        private static ulong _prevIdle, _prevKernel, _prevUser;
        private static bool _hasCpuPrev = false;

        private static volatile int _bgGpuPct = -1;
        private static volatile int _bgCpuTempC = -1;
        private static volatile int _bgDiskPct = 0;
        private static volatile bool _bgLoopRunning = false;
        private static volatile bool _diskLoopRunning = false;
        private static readonly object _bgLock = new object();
        private static readonly object _diskLock = new object();
        private static int _discreteGpuState = -1;

        public static bool HasDiscreteGpu
        {
            get
            {
                EnsureVendorApisInitialized();
                if (_nvmlDev != IntPtr.Zero) return true;
                if (_discreteGpuState >= 0) return _discreteGpuState == 1;
                bool found = false;
                try
                {
                    ManagementScope scope = new ManagementScope(@"root\cimv2");
                    scope.Options.Timeout = TimeSpan.FromSeconds(3);
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT Name, AdapterRAM FROM Win32_VideoController")))
                    {
                        s.Options.Timeout = TimeSpan.FromSeconds(3);
                        foreach (ManagementObject mo in s.Get())
                        {
                            using (mo)
                            {
                                string name = Convert.ToString(mo["Name"] ?? "").Trim();
                                if (string.IsNullOrEmpty(name)) continue;
                                if (Regex.IsMatch(name, @"(^AMD Radeon\(TM\) Graphics$|UHD Graphics|HD Graphics|Iris\(R\)\s+Xe|Microsoft Basic)", RegexOptions.IgnoreCase))
                                    continue;
                                if (Regex.IsMatch(name, @"(NVIDIA|GeForce|\bRTX\b|\bGTX\b|Quadro|Intel\(R\)\s+Arc\s+[AB]\d|Radeon\s+RX\b|Radeon\s+Pro\b|Radeon\s+VII|FirePro)", RegexOptions.IgnoreCase))
                                {
                                    found = true;
                                    break;
                                }
                            }
                        }
                    }
                }
                catch { }
                _discreteGpuState = found ? 1 : 0;
                return found;
            }
        }

        private static ulong ToU64(FILETIME ft) { return ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime; }

        private static void EnsureVendorApisInitialized()
        {
            if (_vendorInitDone) return;
            lock (_initLock)
            {
                if (_vendorInitDone) return;
                _vendorInitDone = true;

                // AMD ADL2 (direct DllImport — zero LoadLibrary/GetProcAddress)
                try
                {
                    IntPtr ctx;
                    if (ADL2_Main_Control_Create(_adlAllocCb, 1, out ctx) == 0 && ctx != IntPtr.Zero)
                    {
                        _adlCtx = ctx;
                        _adlPmLog = ADL2_New_QueryPMLogData_Get;
                        _adlTemp = ADL2_OverdriveN_Temperature_Get;
                        for (int idx = 0; idx < 6; idx++)
                        {
                            int t = 0;
                            try
                            {
                                if (_adlTemp(_adlCtx, idx, 1, out t) == 0 && t > 10000)
                                { _adlAdapterIdx = idx; break; }
                            }
                            catch { }
                            try
                            {
                                ADLPMLogDataOutput probe = new ADLPMLogDataOutput { sensors = new int[512] };
                                probe.size = Marshal.SizeOf(typeof(ADLPMLogDataOutput));
                                if (_adlPmLog(_adlCtx, idx, ref probe) == 0)
                                { _adlAdapterIdx = idx; break; }
                            }
                            catch { }
                        }
                    }
                }
                catch { }

                // NVIDIA NVML (direct DllImport — zero LoadLibrary/GetProcAddress)
                try
                {
                    IntPtr dev;
                    if (nvmlInit_v2() == 0 && nvmlDeviceGetHandleByIndex_v2(0, out dev) == 0 && dev != IntPtr.Zero)
                    {
                        _nvmlDev = dev;
                        _nvmlTemp = nvmlDeviceGetTemperature;
                        _nvmlUtil = nvmlDeviceGetUtilizationRates;
                    }
                }
                catch { }
            }
        }

        private static void EnsureBackgroundFallbackLoop(bool needGpuPct, bool needCpuTemp)
        {
            if (!needGpuPct && !needCpuTemp) return;
            lock (_bgLock)
            {
                if (_bgLoopRunning) return;
                _bgLoopRunning = true;
            }
            Task.Run(() =>
            {
                try
                {
                    while (AssistSettings.ShowHwMonitor)
                    {
                        if (needGpuPct)
                        {
                            try
                            {
                                PerformanceCounterCategory cat = new PerformanceCounterCategory("GPU Engine");
                                string[] names = cat.GetInstanceNames();
                                double sum = 0;
                                foreach (string inst in names)
                                {
                                    if (inst.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0) continue;
                                    try
                                    {
                                        using (PerformanceCounter pc = new PerformanceCounter("GPU Engine", "Utilization Percentage", inst, true))
                                            sum += pc.NextValue();
                                    }
                                    catch { }
                                }
                                _bgGpuPct = Math.Max(0, Math.Min(100, (int)Math.Round(sum)));
                            }
                            catch { }
                        }

                        if (needCpuTemp)
                        {
                            try
                            {
                                int best = -1;
                                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\cimv2", "SELECT HighPrecisionTemperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation"))
                                {
                                    foreach (ManagementObject mo in s.Get())
                                    {
                                        double raw = Convert.ToDouble(mo["HighPrecisionTemperature"] ?? 0);
                                        if (raw <= 2000) continue;
                                        double c = (raw / 10.0) - 273.15;
                                        if (c >= 26.0 && c <= 115.0 && Math.Abs(c - 16.85) > 0.5)
                                        {
                                            int ic = (int)Math.Round(c);
                                            if (ic > best) best = ic;
                                        }
                                    }
                                }
                                if (best > 0) _bgCpuTempC = best;
                            }
                            catch { }
                        }

                        Thread.Sleep(2000);
                    }
                }
                finally
                {
                    lock (_bgLock) { _bgLoopRunning = false; }
                }
            });
        }

        private static void EnsureDiskMonitorLoop()
        {
            if (!AssistSettings.ShowNetMonitor || !AssistSettings.ShowHwMonitor) return;
            lock (_diskLock)
            {
                if (_diskLoopRunning) return;
                _diskLoopRunning = true;
            }
            Task.Run(() =>
            {
                PerformanceCounter diskPc = null;
                bool useWmiFallback = false;
                try
                {
                    try
                    {
                        diskPc = new PerformanceCounter("PhysicalDisk", "% Idle Time", "_Total", true);
                        diskPc.NextValue(); // prime baseline
                    }
                    catch
                    {
                        useWmiFallback = true;
                        try { if (diskPc != null) { diskPc.Dispose(); diskPc = null; } } catch { }
                    }

                    while (AssistSettings.ShowNetMonitor && AssistSettings.ShowHwMonitor)
                    {
                        if (!useWmiFallback && diskPc != null)
                        {
                            try
                            {
                                float idle = diskPc.NextValue();
                                _bgDiskPct = Math.Max(0, Math.Min(100, (int)Math.Round(100.0 - idle)));
                            }
                            catch
                            {
                                useWmiFallback = true;
                                try { diskPc.Dispose(); diskPc = null; } catch { }
                            }
                            Thread.Sleep(1000);
                        }
                        else
                        {
                            try
                            {
                                using (ManagementObjectSearcher s = new ManagementObjectSearcher(
                                    @"root\cimv2",
                                    "SELECT PercentIdleTime FROM Win32_PerfFormattedData_PerfDisk_PhysicalDisk WHERE Name='_Total'"))
                                {
                                    foreach (ManagementObject mo in s.Get())
                                    {
                                        using (mo)
                                        {
                                            double idle = Convert.ToDouble(mo["PercentIdleTime"] ?? 100);
                                            _bgDiskPct = Math.Max(0, Math.Min(100, (int)Math.Round(100.0 - idle)));
                                            break;
                                        }
                                    }
                                }
                            }
                            catch { }
                            Thread.Sleep(2000);
                        }
                    }
                }
                finally
                {
                    try { if (diskPc != null) diskPc.Dispose(); } catch { }
                    lock (_diskLock) { _diskLoopRunning = false; }
                }
            });
        }

        public static HardwareSnapshot Sample()
        {
            HardwareSnapshot snap = new HardwareSnapshot();
            EnsureVendorApisInitialized();
            if (AssistSettings.ShowNetMonitor && AssistSettings.ShowHwMonitor)
                EnsureDiskMonitorLoop();
            snap.DiskPercent = _bgDiskPct;

            // 1. CPU % via GetSystemTimes
            try
            {
                FILETIME idle, kernel, user;
                if (GetSystemTimes(out idle, out kernel, out user))
                {
                    ulong i = ToU64(idle), k = ToU64(kernel), u = ToU64(user);
                    if (_hasCpuPrev)
                    {
                        ulong di = i >= _prevIdle ? i - _prevIdle : 0;
                        ulong dk = k >= _prevKernel ? k - _prevKernel : 0;
                        ulong du = u >= _prevUser ? u - _prevUser : 0;
                        ulong total = dk + du;
                        if (total > 0)
                        {
                            double busy = (double)(total - Math.Min(total, di)) * 100.0 / total;
                            snap.CpuPercent = Math.Max(0, Math.Min(100, (int)Math.Round(busy)));
                        }
                    }
                    _prevIdle = i; _prevKernel = k; _prevUser = u; _hasCpuPrev = true;
                }
            }
            catch { }

            // 2. RAM % & Used GB via GlobalMemoryStatusEx
            try
            {
                MEMORYSTATUSEX ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                if (GlobalMemoryStatusEx(ref ms))
                {
                    snap.MemPercent = (int)ms.dwMemoryLoad;
                    double used = (ms.ullTotalPhys >= ms.ullAvailPhys ? (ms.ullTotalPhys - ms.ullAvailPhys) : 0) / 1073741824.0;
                    snap.MemUsedGb = used;
                }
            }
            catch { }

            // 3. AMD ADL2 (CPU temp, GPU temp, GPU usage on AMD Ryzen/Radeon)
            if (_adlCtx != IntPtr.Zero)
            {
                try
                {
                    if (_adlPmLog != null)
                    {
                        ADLPMLogDataOutput pm = new ADLPMLogDataOutput { sensors = new int[512] };
                        pm.size = Marshal.SizeOf(typeof(ADLPMLogDataOutput));
                        if (_adlPmLog(_adlCtx, _adlAdapterIdx, ref pm) == 0 && pm.sensors != null)
                        {
                            // sensor[32] = CPU Temp, sensor[28] = GPU Edge Temp, sensor[17] = GPU GFX Activity %
                            if (pm.sensors[32 * 2] != 0)
                            {
                                int ct = pm.sensors[32 * 2 + 1];
                                if (ct >= 15 && ct <= 120) snap.CpuTempC = ct;
                            }
                            if (pm.sensors[28 * 2] != 0)
                            {
                                int gt = pm.sensors[28 * 2 + 1];
                                if (gt >= 15 && gt <= 120) snap.GpuTempC = gt;
                            }
                            if (pm.sensors[17 * 2] != 0)
                            {
                                int gu = pm.sensors[17 * 2 + 1];
                                if (gu >= 0 && gu <= 100) snap.GpuPercent = gu;
                            }
                        }
                    }
                    if (snap.GpuTempC < 0 && _adlTemp != null)
                    {
                        int t = 0;
                        if (_adlTemp(_adlCtx, _adlAdapterIdx, 1, out t) == 0)
                        {
                            int tc = t / 1000;
                            if (tc >= 15 && tc <= 120) snap.GpuTempC = tc;
                        }
                    }
                }
                catch { }
            }

            // 4. NVIDIA NVML (discrete GPU temp & usage)
            if (_nvmlDev != IntPtr.Zero)
            {
                try
                {
                    if (snap.GpuTempC < 0 && _nvmlTemp != null)
                    {
                        uint nt = 0;
                        if (_nvmlTemp(_nvmlDev, 0, out nt) == 0 && nt >= 15 && nt <= 120)
                            snap.GpuTempC = (int)nt;
                    }
                    if (snap.GpuPercent < 0 && _nvmlUtil != null)
                    {
                        NVMLUtilization nu;
                        if (_nvmlUtil(_nvmlDev, out nu) == 0 && nu.gpu <= 100)
                            snap.GpuPercent = (int)nu.gpu;
                    }
                }
                catch { }
            }

            // 5. Universal WDDM GPU Engine % & ACPI ThermalZone fallbacks (background thread)
            bool needBgGpu = snap.GpuPercent < 0;
            bool needBgCpuT = snap.CpuTempC < 0;
            if (needBgGpu || needBgCpuT)
            {
                EnsureBackgroundFallbackLoop(needBgGpu, needBgCpuT);
                if (needBgGpu && _bgGpuPct >= 0) snap.GpuPercent = _bgGpuPct;
                if (needBgCpuT && _bgCpuTempC > 0) snap.CpuTempC = _bgCpuTempC;
            }
            return snap;
        }
    }

}
