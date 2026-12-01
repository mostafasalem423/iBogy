<div align="center">

<img src="iBogy_App/assets/logo_dark.png" alt="iBOGY Logo" width="240" />

# iBOGY Optimizer & Mobile Tech Toolkit (`2.1-Beta`)

**Portable Windows 10 / 11 Post-Install Optimizer, Virus Rescue Utility & Mobile Software Technician Toolkit — `by BOGY`**

![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%7C%20Windows%2011-0078D6?style=flat-square)
![Framework](https://img.shields.io/badge/.NET%20Framework-4.x%20(Built--in)-512BD4?style=flat-square)
![Languages](https://img.shields.io/badge/UI-English%20%26%20Arabic%20(RTL)-FF6600?style=flat-square)
![License](https://img.shields.io/badge/License-MIT%20(Free%20Forever%20Beta)-248E52?style=flat-square)

</div>

---

## Overview

**iBOGY (`iBogy.exe`)** is a lightweight (~876 KB), standalone, portable C# WinForms desktop utility designed for **Windows 10** (including **LTSC / IoT Enterprise LTSC** and stripped/lite builds) and **Windows 11**. It requires zero installation and zero external runtimes to launch.

Built for both everyday PC setup and mobile phone repair technicians, iBOGY combines Windows optimization, safe debloating, Windows system/virus recovery, hybrid offline/online runtime installation, and a dedicated live mobile USB driver health checker into a single bilingual (**English LTR / Arabic RTL**) and dual-theme (**Light / Dark**) interface.

> **Free Forever (Beta Edition):** This `iBOGY Beta` edition will remain 100% free forever, with zero ads and zero paid locks. All supported apps and runtimes are installed from their official or designated sources.

---

## Key Features

### 1. Windows Setup & Optimizer (Tab 1)
* **Quick Presets:** `Full Setup`, `Apps Only`, `Fix Lite Windows`, and dedicated `Virus Rescue & Repair`.
* **System & Services Control:**
  * Creates a Windows System Restore Point (`iBogy_Optimizer_by_BOGY`) before applying system changes.
  * 3-way control (`Keep Current` / `Enable` / `Disable`) for **Windows Update** and **Windows Defender** (strictly respects Windows Tamper Protection — never bypasses it).
  * **Fix Stopped Windows Services (LTSC / Modded Builds):** Clears common broken ISO policies (`DisableMSI`, `DisableCMD`, `DisableRegistryTools`, `DisableTaskMgr`, `RemoveWindowsStore`), checks and repairs **37 core Windows services**, and automatically bootstraps `winget` (`VCLibs` + `Microsoft.UI.Xaml` + `aka.ms/getwinget`) if missing.
  * **Windows 11 & Desktop Tweaks:** Enables the classic full right-click menu and taskbar clock seconds on Windows 11, hides Start Menu recommendations/ads while preserving **File Explorer Recent Files** and **Widgets**, and activates the **Ultimate Performance** power plan on **Desktop PCs only** (automatically skipped on laptops/battery devices).
  * **Egypt Region, Arabic (101) Keyboard & Cairo Clock:** Configures `(UTC+02:00) Cairo`, NTP time sync (`time.windows.com`), `en-US` + `ar-EG (Arabic 101)` keyboards, Arabic strict spelling rules, optional `ar-EG` non-Unicode system locale, Welcome Screen / New User copy, and official Arabic/English Language Features on Demand via `DISM`.
* **Safe Debloat (Strict Protection Allowlist):**
  * Uninstalls **OneDrive** and disables Windows Backup policies, and removes pre-installed bloatware/ad apps (`Bing*`, `Solitaire`, `Clipchamp`, `Copilot`, `Teams`, `McAfee`, `CandyCrush`, etc.).
  * **Explicitly protects essential apps:** Paint, Calculator, Photos, Snipping Tool (`ScreenSketch`/`SnippingTool`), Sound Recorder, Camera, Notepad, Windows Terminal, Phone Link, Widgets (`WebExperience`), Microsoft Store, `winget`, Windows Security (`SecHealthUI`), and media codecs (`HEVC`, `VP9`, `AV1`, `WebP`, `Raw`, `MPEG2`).
* **Network & Cache Maintenance:**
  * Cleans `%TEMP%`, `Windows\Temp`, `Windows\Prefetch`, and `SoftwareDistribution\Download` with freed-space reporting, plus `ipconfig /flushdns` and `netsh winsock reset`.
  * Disables legacy IPv6 tunneling (`Teredo`, `6to4`, `ISATAP`) and unbinds IPv6 on adapters (preserving loopback `::1`).
  * Tunes physical **Wi-Fi / LAN** adapters (selectable: Wi-Fi only, LAN only, or Both): TCP Auto-Tuning (`normal`), RSS (`enabled`), disables Nagle (`TcpAckFrequency`, `TCPNoDelay`, `TcpDelAckTicks`), disables adapter power-saving/EEE/Selective Suspend, sets Wi-Fi Roaming to `Lowest`, and configures Cloudflare DNS (`1.1.1.1` / `1.0.0.1`).
* **Hybrid Offline / Online Apps & Runtimes:**
  * **Offline-first:** Automatically scans an optional local `Installers\` folder next to `iBogy.exe`, selects the newest version of each package, skips already-installed versions, and copies a local `rarreg.key` to WinRAR only if the user supplies one locally.
  * **Official Online (`winget` + Vendor Links):** Installs/verifies `.NET Framework 3.5`, **Visual C++ 2005–2022 (`x86` & `x64`)**, **.NET Desktop Runtimes 5 / 6 / 7 / 8**, **DirectX End-User Runtime**, **Edge WebView2**, and (when no local `Installers\` folder exists) official desktop apps (`Chrome`, `7-Zip`, `VLC`, `UltraViewer`, `WinRAR`, `PhysX`, `Access DB`, `MSXML`).
  * **Optional Developer Tools Checkbox (OFF by default):** Separates heavier developer SDKs (**Python Latest**, **Eclipse Adoptium Temurin Java JDK Latest**, **Node.js LTS**, **.NET SDK 10**, **Android Platform Tools**) so everyday home/office users save bandwidth and time.
* **19 One-Click Quick Tools:** Instant toggles for Windows Update & Defender, Egypt/Clock setup, NTP Time Sync, Internet Reset, Explorer/Taskbar Refresh, Windows Update UI, Device Manager, Fix Services, Remove Bloat, Deep System File Repair (`DISM + SFC`), **5-Step Microsoft Store Install/Repair** (re-register + cache reset + `wsreset -i`), Saved Exclusions Archive, `winget upgrade --all`, Open Logs Folder, and Windows Activation status checker.

---

### 2. Virus Rescue & Windows DLL Repair Workflow
Designed to recover virus-damaged PCs without formatting when possible:
1. Cleans malware **IFEO Debugger hijacks** on 13 critical executables (`MsMpEng.exe`, `MpCmdRun.exe`, `taskmgr.exe`, `regedit.exe`, `cmd.exe`, `powershell.exe`, `sfc.exe`, `dism.exe`, etc.) and restores locked system policies.
2. Restores **Windows Update**, **Windows Firewall** (all profiles), and **Windows Defender** kernel drivers/services (`WdFilter`, `WdBoot`, `WdNisDrv`, `WinDefend`, `SecurityHealthService`, `wscsvc`, `BFE`, `mpssvc`, `Microsoft.SecHealthUI`).
3. Sweeps Defender exclusions for a zero-blind-spot scan while **permanently archiving every removed exclusion** in `C:\ProgramData\iBogy\defender_exclusions_backup.json` — classifying dangerous exclusions vs. user apps/games so trusted folders can be restored in one click after a Full Scan.
4. Updates Defender definitions (`MpCmdRun -SignatureUpdate`), runs a Quick Scan (`MpCmdRun -Scan -ScanType 1`), and warns immediately if heavy infection or file-infector malware is detected.
5. Repairs stopped services, clears temporary caches, runs smart `SFC /scannow` (triggering `DISM /RestoreHealth` only if corruption is detected), and **force-reinstalls core runtime DLLs** (`Visual C++ 2005–2022`, `.NET Desktop 5–8`, `DirectX`, `WebView2`, plus any already-installed Developer SDKs) to replace virus-corrupted DLLs.

---

### 3. Mobile Software Technicians Hub (Tab 2)
* **Live Driver Signature Enforcement Check & F7 Workflow:** Inspects live kernel `DISABLE_INTEGRITY_CHECKS`, `bcdedit` (`nointegritychecks`, `testsigning`), `UEFI Secure Boot`, and `HVCI`. Prepares driver signing without forcing a desktop Test Mode watermark, registers a one-time post-reboot auto-resume task (`--resume-mobile-drivers`), and transitions safely to Windows Advanced Startup (`F7`). Includes a standalone `Reboot to Blue Startup Menu Only` option and `Restore Default Driver Protection`.
* **Live 13-Point Mobile Drivers Health Check & Auto-Fix:** Audits installed third-party drivers (`pnputil`), `.sys` files, Windows services, and conflicting Microsoft Store iTunes across:
  `MediaTek` · `Qualcomm` · `Samsung` · `libusb-win32` · `UsbDk` · `Apple iTunes Mobile Device Support` · `ADB and Fastboot` · `Huawei COM 1.0` · `SPD / Unisoc` · `Motorola` · `Rockchip` · `AllWinner` · `Windows USB Services`
  — featuring dual live Download & Install progress bars, interactive wizards for Apple iTunes (after removing conflicting Store iTunes) & Samsung Smart Switch, and automatic Huawei HiSuite app cleanup while keeping Huawei USB drivers.
* **USB Mode-Switch & Hot-Plug Cable Fix:** Repairs 16 USB/PnP/Apple services (`PlugPlay`, `DeviceInstall`, `DsmSvc`, `WudfSvc`, `UsbDk`, `libusb0`, `Apple Mobile Device Service`, `Bonjour Service`, etc.), removes `DeviceInstall` restrictions, disables USB Selective Suspend / D3 idle sleep, and triggers `pnputil /scan-devices`.
* **Safe Antivirus Exclusions & Firewall Controls:** Automatically detects installed phone servicing suites to allow them while keeping Windows Antivirus ON, adds custom safe folders (blocking dangerous paths like whole drives or `Windows`/`Desktop`/`Downloads`), provides compact written manual exclusion steps, and toggles Windows Firewall cleanly.

---

### 4. Safety, Zero Accidental Restarts & Privacy
* **Never Restarts Automatically:** Every completion dialog defaults to **"OK — Close Without Restarting (Safe)"**. Any user-initiated restart requires a 2-stage confirmation (Red Warning defaulting to Cancel + a live 15-second cancellable countdown).
* **Local Timestamped Logs:** Saved to `Logs\iBogy_YYYYMMDD_HHmmss.log` (falls back to `%TEMP%\iBogy_Logs` on read-only media).
* **Optional Privacy-Sanitized Beta Error Reporting:** If enabled by the user (or triggered manually via `Send Error Report`), a built-in sanitizer automatically masks your Windows username (`[USER]`), PC hostname (`[PC]`), and local private IP addresses (`[IP]`) before sending only the diagnostic log (capped at 240 KB; zero personal files ever leave your PC).

---

## Official Tools & Upstream References Used
iBOGY orchestrates standard, official Windows utilities and upstream vendor sources:
* **Microsoft Built-in Windows Utilities:** `DISM.exe`, `SFC.exe`, `pnputil.exe`, `bcdedit.exe`, `powercfg.exe`, `netsh.exe`, `ipconfig.exe`, `tzutil.exe`, `w32tm.exe`, `sc.exe`, `schtasks.exe`, `msiexec.exe`, `wsreset.exe`, `reagentc.exe`, `shutdown.exe`, `MpCmdRun.exe`, PowerShell modules (`International`, `Defender`, `NetAdapter`, `NetTCPIP`, `NetSecurity`, `Appx`, `ComputerRestore`), WMI/CIM, and `.NET Framework 4.x`.
* **Official Upstream Sources:** Microsoft `winget` (`aka.ms/getwinget`, `Microsoft.VCLibs`, `Microsoft.UI.Xaml`, `download.microsoft.com`), Google Android Repository (`dl.google.com`), Apple iTunes Official 64-bit Installer (`apple.com/itunes/download/win64`), GitHub Releases (`mcuee/libusb-win32`), Eclipse Adoptium, Python.org, OpenJS, and Cloudflare DNS (`1.1.1.1` / `1.0.0.1`).

---

## Requirements & Honest Limitations
* **OS & Privileges:** Requires **Windows 10 or Windows 11** and **Administrator privileges** (requested automatically via `app.manifest`).
* **Internet Access:** Required for `winget`, `.NET 3.5` download (if disabled), Language Features on Demand, Defender signature updates, `wsreset -i`, online drivers/HEVC, and optional Beta log uploads. Local offline installers placed in `Installers\` or `Drivers\` work without internet.
* **Windows SmartScreen / Antivirus Prompt:** Because `iBogy.exe` is an independent unsigned executable that invokes administrative system tools (`bcdedit`, `pnputil`, `PowerShell`, `MpCmdRun`), Windows SmartScreen or third-party antivirus suites may display an *"Unknown Publisher"* warning. You can verify the SHA-256 hash published on each GitHub Release or compile directly from source yourself.
* **UEFI Secure Boot & Memory Integrity (HVCI):** While Secure Boot is enabled, Windows blocks permanent `bcdedit /set nointegritychecks on`; installing unsigned legacy phone drivers requires entering Advanced Startup (`F7`), and Memory Integrity (HVCI) may need to be turned off manually in Windows Security -> Core Isolation on some PCs.
* **Heavily Stripped Custom ISOs:** If Defender engine binaries (`MpCmdRun.exe`) were physically deleted from a custom ISO, Defender scanning cannot run. On older Windows 10 LTSC builds without `wsreset -i`, restoring Microsoft Store requires placing `Microsoft.WindowsStore*.appxbundle` inside `Installers\`.
* **Optional Pending-Restart Changes:** Certain OS changes (`netsh winsock reset`, `IPv6 DisabledComponents`, `ar-EG` non-Unicode locale, and `bcdedit` flags) take effect on your next manual restart.

---

## Build From Source (No Visual Studio Needed)

`iBogy.exe` compiles cleanly in ~2 seconds using the `.NET Framework 4.x` C# compiler (`csc.exe`) already built into Windows 10 and Windows 11:

```bat
cd iBogy_App
Build_iBogy.bat
```

Output is created at `..\iBogy.exe`.

---

## نبذة سريعة بالعربية

**`iBOGY` (`2.1-Beta`)** هي أداة محمولة مجانية بالكامل (حجم ~876 كيلوبايت، بدون تثبيت) لتظبيط وتحسين **ويندوز 10 وويندوز 11**، وإنقاذ الأجهزة المصابة بالفيروسات وإصلاح ملفات الـ DLL وحزم التشغيل، بالإضافة لقسم مخصص **لفنيي صيانة الموبايل** (فحص وإصلاح 13 تعريف موبايل حي، إصلاح فصل كابل USB في النسخ المعدّلة، إدارة توقيع التعريفات وشاشة الإقلاع `F7`، واستثناء برامج الصيانة بأمان مع بقاء مضاد الفيروسات وجدار الحماية شغالين).

* **التحميل الجاهز:** حمّل آخر إصدار من ملف `iBogy.exe` مباشرة من قسم **Releases** في هذه الصفحة.
* **الإبلاغ عن الأخطاء:** إذا واجهت مشكلة تقنية، افتح تقريراً جديداً في قسم **Issues** مع إرفاق السطور المتعلقة بالمشكلة من ملف الـ Log داخل مجلد `Logs\`.

---

## Support & License

* Released under the [MIT License](LICENSE).
* **Developer:** `by BOGY` (`iBOGY — For Mobile Services`).
