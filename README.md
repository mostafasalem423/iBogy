<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="iBogy_App/assets/logo_dark_hd.png" />
  <source media="(prefers-color-scheme: light)" srcset="iBogy_App/assets/logo_light_hd.png" />
  <img src="iBogy_App/assets/logo_dark_hd.png" alt="iBOGY Logo" width="280" />
</picture>

# iBOGY Optimizer & Mobile Tech Toolkit (`4.3.3`)

**Portable Windows 10 / 11 Optimizer, Safe Windows Debloater, Virus Rescue & DLL Repair Utility, and Mobile Software Drivers Toolkit — by `Mostafa Salem (BOGY)`**

**[Official Website (EN)](https://mostafasalem423.github.io/iBogy/)** • **[الموقع بالعربية (AR)](https://mostafasalem423.github.io/iBogy/ar/)** • **[Direct Download (`iBogy.exe`)](https://github.com/mostafasalem423/iBogy/releases/latest/download/iBogy.exe)** • **[All Releases & SHA-256](https://github.com/mostafasalem423/iBogy/releases/latest)**

![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%7C%20Windows%2011-0078D6?style=flat-square)
![Framework](https://img.shields.io/badge/.NET%20Framework-4.x%20(Built--in)-512BD4?style=flat-square)
![Languages](https://img.shields.io/badge/UI-English%20%26%20Arabic%20(RTL)-FF6600?style=flat-square)
![License](https://img.shields.io/badge/License-GPL--3.0-248E52?style=flat-square)

</div>

---

## Overview

**iBOGY (`iBogy.exe`)** is a lightweight (~1,350 KB), standalone, portable C# WinForms desktop utility for **Windows 10** (including **LTSC / IoT Enterprise LTSC** and lite/modded builds) and **Windows 11**. It runs directly with zero installation and relies only on the `.NET Framework 4.x` already built into Windows.

Available on **GitHub (`iBogy GitHub`: `mostafasalem423/iBogy`)** with its companion tray app (**`iBOGY Assist`** — `iBogyAssist.exe`), **iBOGY** (also searched as **`iBogy`**) helps everyday users, PC repair techs, and mobile servicing workshops fix Windows without formatting, rescue virus-damaged PCs, repair missing DLLs, and install mobile phone software drivers.

Designed for both everyday Windows post-install setup and mobile phone servicing workstations, iBOGY combines system optimization, an interactive safe debloater with Deep Clean, Windows policy/virus recovery, hybrid offline/online app and runtime setup, and a dedicated technician-gated live mobile USB driver health checker inside a clean **3-tab**, bilingual (**English LTR / Arabic RTL**), dual-theme (**Light / Dark**) interface.

> **Emergency / Safe Mode Fallback (`iBogy_Emergency_Repair.bat`):** If you encounter a severely damaged PC where Windows' built-in `.NET Framework 4.x` itself is broken or you are booting into **offline Safe Mode (no Wi-Fi)**, download [`iBogy_Emergency_Repair.bat`](https://github.com/mostafasalem423/iBogy/releases/latest/download/iBogy_Emergency_Repair.bat) (source in [`iBogy_App/iBogy_Emergency_Repair.bat`](iBogy_App/iBogy_Emergency_Repair.bat)) and run it first — it automatically detects Safe Mode and Online/Offline status, unlocks malware policies, repairs `.NET` & core Windows files locally (`SFC` / offline `DISM` + local `Installers\` fallback), and hands off to `iBogy.exe`.

> **Licensing & Cost:** `iBOGY 4.3.3` is free and open-source under the **GNU General Public License v3.0 (`GPL-3.0`)** — `Copyright (C) 2026 Mostafa Salem (BOGY)`, with no ads or paid locks. Optional donation options (**Ko-fi** worldwide: `ko-fi.com/bogystation` & **InstaPay** in Egypt: `mostafasalem423@instapay`) are provided inside the app and website for anyone who wishes to support ongoing updates. All supported apps, runtimes, and drivers are installed from their official upstream sources or designated local/cloud installers.

---

## Screenshots (`v4.3.3` — Clean 3-Tab Interface)

### English UI (Dark Mode)
| Windows Setup & Optimizer (Tab 1) | Manual Tools & Repair (Tab 2) | Mobile Software Technicians (Tab 3) |
| :---: | :---: | :---: |
| ![iBOGY Tab 1 English](iBogy_App/assets/screenshots/tab1_windows_en.png) | ![iBOGY Tab 2 Manual English](iBogy_App/assets/screenshots/tab2_manual_en.png) | ![iBOGY Tab 3 Mobile English](iBogy_App/assets/screenshots/tab2_mobile_en.png) |

### Full Arabic RTL UI (الواجهة العربية الكاملة)
| تظبيط الويندوز والبرامج (التبويب الأول) | أدوات سريعة وإصلاح (التبويب الثاني) | فنيين صيانة الموبايل (التبويب الثالث) |
| :---: | :---: | :---: |
| ![iBOGY Tab 1 Arabic](iBogy_App/assets/screenshots/tab1_windows_ar.png) | ![iBOGY Tab 2 Manual Arabic](iBogy_App/assets/screenshots/tab2_manual_ar.png) | ![iBOGY Tab 3 Mobile Arabic](iBogy_App/assets/screenshots/tab2_mobile_ar.png) |

---

## Key Features

### 1. Windows Setup & Optimizer (Tab 1)
* **Quick Presets:** `Full Setup`, `Apps Only`, `Fix Lite Windows`, and dedicated `Virus Rescue & Repair`.
* **System & Services Control:**
  * Creates a Windows System Restore Point (`iBogy_Optimizer_by_BOGY`) before making system changes.
  * **Clean Security & Update Controls:** 3-way control for **Windows Update**, automatic **Enable & Repair Windows Defender / Firewall**, and direct shortcuts to official Windows Security UI (`windowsdefender://threatsettings` & `windowsdefender://network`) whenever you choose to pause protection manually (respects Windows Tamper Protection and uses zero Base64 / zero hidden scripts).
  * **Fix Stopped Windows Services (LTSC / Modded Builds):** Clears restrictive ISO policies (`DisableMSI`, `DisableCMD`, `DisableRegistryTools`, `DisableTaskMgr`, `RemoveWindowsStore`), inspects and repairs **37 core Windows services**, ensures Windows Test Mode is turned OFF (`bcdedit /set TESTSIGNING OFF`), and automatically bootstraps `winget` (`VCLibs` + `Microsoft.UI.Xaml` + `aka.ms/getwinget`) if missing.
  * **Windows 11 & Desktop Tweaks:** Enables the classic full right-click menu (with automatic clean `explorer.exe` refresh so it applies immediately) and taskbar clock seconds on Windows 11, hides Start Menu recommendations/ads while keeping your custom **Start Menu layout**, **Default Apps / file associations**, **File Explorer Recent Files**, and **Widgets** intact, refreshes shell icons cleanly, and activates the **Ultimate Performance** power plan on **Desktop PCs only** (automatically skipped on laptops/battery devices).
  * **Egypt Region, Arabic (101) Keyboard & Cairo Clock:** Configures `(UTC+02:00) Cairo`, NTP sync (`time.windows.com`), `en-US` + `ar-EG (Arabic 101)` keyboards, Arabic strict spelling rules, optional `ar-EG` non-Unicode system locale, Welcome Screen / New User copy, and official Arabic/English Language Features on Demand via `DISM`.
* **Safe Debloat (Strict Protection Allowlist):**
  * Uninstalls **OneDrive**, disables Windows Backup policies, and removes pre-installed bloatware/ad apps (`Bing*`, `Solitaire`, `Clipchamp`, `Copilot`, `Teams`, `McAfee`, `CandyCrush`, etc.).
  * **Protected apps (never touched):** Paint, Calculator, Photos, Snipping Tool (`ScreenSketch`/`SnippingTool`), Sound Recorder, Camera, Notepad, Windows Terminal, Phone Link, Widgets (`WebExperience`), Microsoft Store, `winget`, Windows Security (`SecHealthUI`), and media codecs (`HEVC`, `VP9`, `AV1`, `WebP`, `Raw`, `MPEG2`).
* **Network & Cache Maintenance:**
  * Cleans `%TEMP%`, `Windows\Temp`, and `SoftwareDistribution\Download` (preserving `Windows\Prefetch` so app launch speed stays unaffected) with freed-space reporting, followed by `ipconfig /flushdns` and `netsh winsock reset`.
  * Disables legacy IPv6 tunneling (`Teredo`, `6to4`, `ISATAP`), unbinds IPv6 on adapters, and sets `DisabledComponents = 0x20` (Microsoft KB929852 recommendation: **Prefer IPv4 over IPv6** while keeping WSL2 and Windows internals healthy).
  * Tunes physical **Wi-Fi / LAN** adapters (selectable: Wi-Fi only, LAN only, or Both): TCP Auto-Tuning (`normal`), RSS (`enabled`), disables Nagle (`TcpAckFrequency`, `TCPNoDelay`, `TcpDelAckTicks`), disables adapter power-saving/EEE/Selective Suspend (language-independent registry values), sets Wi-Fi Roaming to `Lowest`, and configures **Google DNS (`8.8.8.8` / `8.8.4.4`) across ALL network adapters & saved Wi-Fi profiles (current & future)** (automatically skipped on Active Directory domain-joined PCs).
* **Hybrid Offline / Online Apps & Runtimes:**
  * **Offline-First Local Folder (`Installers\`):** When an `Installers\` folder exists beside `iBogy.exe`, iBOGY dynamically scans it, selects the newest version of each package, and skips already-installed versions, while seamlessly completing any remaining missing apps online on a per-app basis.
  * **Automatic Local `rarreg.key` Copy for WinRAR:** When installing or verifying **WinRAR** (locally or via `winget`), if the user has placed their own local `rarreg.key` file inside `Installers\` or beside `iBogy.exe`, iBOGY automatically copies it into the WinRAR installation directory (`Program Files\WinRAR` / `Program Files (x86)\WinRAR` or via `App Paths\WinRAR.exe`). No license key is ever bundled with `iBogy.exe` or downloaded online.
  * **Official Online (`winget` + Vendor Sources + Cloud Backup Fallback):** Verifies and installs `.NET Framework 3.5` (on run — never blocking app startup), **Visual C++ 2005–2022 (`x86` & `x64`, auto-updated directly from [`abbodi1406/vcredist`](https://github.com/abbodi1406/vcredist) GitHub Releases with `winget` & Cloud fallback)**, **.NET Desktop Runtimes 5–10 (`x64`) + 8/9/10 (`x86`)**, **Microsoft VSTO Runtime**, genuine **DirectX June 2010 Runtime** (official `dxwebsetup.exe` / offline redist), **Edge WebView2**, OS-aware **HEVC Video Extension** (`2.5.48` on Win11 26200+ / `2.4.43` on Win10 & older Win11), and official desktop apps (`Chrome`, `7-Zip`, `VLC`, `UltraViewer`, `WinRAR`, `IDM`, `PhysX` + Legacy, `Access DB`, `MSXML 4.0 & 6.0`, and `MySQL Connector/ODBC 5.1 + Latest`) without forcing unnecessary reinstalls on healthy machines. Automatically falls back to Cloud Drive backups and direct vendor links if `winget` is unavailable.
  * **Optional Developer Tools Checkbox (OFF by default):** Separates larger developer SDKs (**Python Latest**, **Eclipse Adoptium Temurin Java JDK Latest**, **Node.js LTS**, **.NET SDK 10 & 11**, **Git**, **GitHub CLI**, **Android Platform Tools**) so everyday home/office setups stay fast and light on bandwidth.
  * **Official PC Drivers Finder (`OemDriversDialog` — Post-Chrome & Tab 2):** Detects your PC/Laptop Brand, Model/Motherboard, Service Tag / Serial Number, CPU/GPU, and missing Device Manager (`!`) drivers, copies the Service Tag / Model to clipboard, and opens the official manufacturer drivers page (`Dell`, `HP`, `Lenovo`, `Gigabyte`, `MSI`, `ASUS`, `Acer`, `ASRock`, `Surface`, `Samsung`, `Huawei`, `Honor`, `Intel DSA`, `AMD`, `NVIDIA`) directly in **Google Chrome** right after Chrome installs.
  * **Defender-Safe Wi-Fi Networks Backup & Restore (`WifiBackupDialog`):** Exports and restores saved Wi-Fi networks across formats using pure Win32 **`wlanapi.dll`** (`WlanGetProfile` / `WlanSetProfile`) — zero `netsh.exe`/`cmd.exe`/`powershell.exe`, zero `key=clear`, and never displays passwords on screen.
  * **Clean `uBlock Origin Lite` Shortcut:** Opens the official Chrome Web Store listing with zero forced browser policies and zero *"Managed by your organization"* banners.
  * **Official `iBOGY` HD Desktop Wallpaper (`WallpaperDialog`):** Previews and sets the matte charcoal-black `iBOGY` wallpaper auto-fitted pixel-perfect to your screen (or exports all 7 resolutions: `HD`, `Full HD`, `16:10`, `2K QHD`, `2.5K`, `Ultrawide`, `4K UHD`).
  * **Recommended `iBOGY Assist` (`iBogyAssist.exe`, ~200 KB):** Lightweight `asInvoker` tray companion using official `RegisterHotKey` (`Ctrl + ~ / Ctrl + ذ`, zero keyboard hooks) with **multi-process auto-language switching** (supporting **WinUI 3 / `msedgewebview2` / WhatsApp**, **UWP `CoreWindow`**, and **Windows 11 Notepad**), **full High-DPI 4K scaling (`100%–300%`)**, English-default UI + instant EN/AR toggle, **`Check Update`** (with anti-downgrade version guard), and a **consented anonymous `Report a Problem` dialog** (with exact report preview). Features a **100%-clickable `ULW_ALPHA` ClearType taskbar monitor** (`Segoe UI 9pt`, 64-bit `GetIfTable2` net speed, auto-coexists side-by-side with `TrafficMonitor`) with **6 Taskbar Themes** (`Transparent`, `Dark Capsule`, `Light Capsule`, `iBOGY Orange Capsule`, `Frosted Glass`, `Cyber Teal Capsule`), **8 Text Color modes** (`Auto Smart Contrast`, `White`, `Black`, `iBOGY Orange`, `Sky Cyan`, `Mint Green`, `Warm Gold`, `Custom...`), vivid **`#FF6600` smart alerts** (`>85°C` CPU/GPU & sustained `100%` Disk), **Middle-Click `Task Manager`**, and **Auto vs. Custom 7-item hardware monitor** (`CPU %`, `CPU °C`, `RAM %`, `RAM GB`, `Disk %`, `GPU %`, `GPU °C` — zero `WinRing0.sys` kernel driver and zero antivirus exclusions).
* **Tab 2 — Dedicated Manual Tools & Repair Hub:** Spacious 3-column instant-action tab featuring **Smart Current Antivirus Detector** (auto-detects & opens Windows Defender or third-party AV with a built-in Defender + Safe Exclusions recommendation), **2-Tab `Bloatware & Deep Uninstall` (`DebloatSelectorDialog`)** displaying **real Start Menu app names and full-color app icons** (Tab 1: Appx bloatware with **zero ghost `OneDrive` or staged packages** and optional **Deep Clean**; Tab 2: Desktop EXE programs, broken uninstall entries & orphan leftover folders with mandatory **preview-before-delete confirmation**), **Official PC Drivers Finder**, **Wi-Fi Networks Backup & Restore**, **`uBlock Origin Lite` (Chrome)**, **Official `iBOGY` HD Wallpaper**, **Reset Windows Policies** (clears *"Some of these settings are managed by your organization"* back to stock defaults on personal PCs), **Restore Classic Start Menu A–Z List** (removes Win11 Category squares & ads), **Safe Selective App Updater (`UpdateAppsDialog`)** (checks `winget upgrade` with a clear crack/activation warning so IDM/Spotify/WinRAR stay unchecked by default), **Full Startup Apps Manager (`StartupManagerDialog`)** (reversible `StartupApproved` toggle for all startup apps including `iBOGY Assist` itself), **Fix Services (Custom/LTSC)**, **5-Step Microsoft Store Install/Repair**, **Deep System File Repair (`DISM + SFC`)**, **Saved Exclusions Archive**, **Launch `iBOGY Assist`**, **Fix Clock Time**, **Refresh Internet** (re-applies All-Networks Google DNS), **Refresh Taskbar**, **Device Manager**, **Open Logs Folder**, and **Windows Activation** status checker. Also includes a safe **Post-Install Disk Space Cleanup** prompt (defaulting to Keep) showing exact MB/GB freed if you remove downloaded setup caches.

---

### 3. Mobile Software Technicians Hub (Tab 3 — Protected by Technician Confirmation Gate)
Dedicated workspace built for mobile phone software repair technicians:
* **Live Merged Mobile Drivers Catalog & Interactive Setup Launcher (`MobileDriversHealthDialog`):**
  * Performs a fast, language-independent system audit via Windows `DriverDatabase\DriverPackages` + `DriverStore\FileRepository` (<40ms — catching both modern DCH and legacy INFs like Google `android_winusb.inf` & Rockchip `rockusb.inf` with zero false positives on Wi-Fi/NVMe/Bluetooth), `%SystemRoot%\System32\drivers\*.sys`, Windows Services, installed programs registry, `adb.exe`, and Microsoft Store iTunes conflict detection across **15 consolidated essential mobile drivers** (`12 Signed / 3 Unsigned`, zero redundant `v1..v6` clutter):
    * **MediaTek (`2`):** VCOM / BROM / Preloader & META (`mtk_core`), Legacy Nokia Preloader Serial Port (`mtk_nokia`).
    * **Qualcomm (`2`):** HS-USB QDLoader 9008 EDL (`qualcomm_edl`), HS-USB Diagnostics / DIAG 9091 (`qualcomm_diag`).
    * **SPD / Unisoc (`2`):** Modern Devices U2S Diag / VCOM (`spd_modern`), Legacy & Nokia SPD SCI Serial (`spd_legacy`).
    * **Huawei** (USB COM 1.0 & HiSuite), **Samsung** (Smart Switch), **Apple iPhone** (auto-updated official `iTunes 64-bit` — checks Apple CDN & caches latest version), **LibUSB-Win32**, **UsbDk**, **AllWinner**, **Google Android USB & ADB / Fastboot**, **Motorola**, and **Windows USB Services**.
  * Clicking any driver opens its real **interactive Setup wizard** directly (downloading & caching the unified merged pack once into `Drivers\` so every subsequent launch is instant), while **Install / Repair Missing Families** smartly runs one primary setup per missing family.
* **USB Mode-Switch & Hot-Plug Cable Fix (For Lite / Modded Windows):**
  * Fixes modified Windows builds where phones freeze or disconnect while switching USB modes on the same cable (e.g., Preloader → BROM → DA, EDL 9008, DFU → Exploit).
  * Re-enables and starts **16 critical USB/PnP/Apple services** (`PlugPlay`, `DeviceInstall`, `DsmSvc`, `DeviceAssociationService`, `ShellHWDetection`, `BrokerInfrastructure`, `SystemEventsBroker`, `WudfPf`, `WUDFRd`, `WudfSvc`, `WinUSB`, `USBSTOR`, `UsbDk`, `libusb0`, `Apple Mobile Device Service`, `Bonjour Service`), restores `DriverSearching\SearchOrderConfig=1`, clears `DeviceInstall\Restrictions`, disables **USB Selective Suspend** (AC/DC) and D3 idle power-saving across `Enum\USB`, and triggers a live `pnputil /scan-devices` rescan.
* **Live Driver Signature Enforcement Check & F7 Startup Workflow:**
  * Live status banner inspects kernel `DISABLE_INTEGRITY_CHECKS`, `bcdedit` (`nointegritychecks`, `loadoptions`, `testsigning`), `UEFI Secure Boot`, and `Memory Integrity (HVCI)`, warning clearly if Windows Test Mode is currently active.
  * **`Disable Driver Signature & Auto-Reopen`:** Applies the clean 3-command driver signing sequence (`bcdedit /set nointegritychecks ON` + `bcdedit /set loadoptions DISABLE_INTEGRITY_CHECKS` + `bcdedit /set TESTSIGNING OFF`, allowing unsigned mobile drivers without the Test Mode watermark), registers a self-deleting one-time logon task (`--resume-mobile-drivers`), verifies WinRE (`reagentc`), and reboots straight into Windows Recovery / Advanced Startup (`shutdown /r /o`) with step-by-step `F7` (`Press 7`) instructions.
  * Includes **deep `Fix MTP`** (cleans WPD/USB class filters, clears removable-storage blocks, removes conflicting non-MTP override bindings & stuck nodes without touching flashing ports, and re-registers stock `wpdmtp.inf` + `wpdcomp.inf`), **`Signed` vs `Unsigned` drivers sections** with checkboxes, **`Select All` / `Signed Only` / `Unsigned Only`**, and silent **`Force Install Selected`**, plus **`Reboot to Blue Startup Menu Only`**, **`Restore Default Driver Protection`**, **`Fix Stuck Phone Port`**, and **`Device Manager`**.
* **Safe Antivirus Exclusions & Windows Firewall Controls (Keep Antivirus ON):**
  * **`Auto-Allow Installed Phone Programs`:** Scans fixed drives and common folders for installed mobile servicing tools and excludes only their specific folders so Windows Antivirus stays active protecting the rest of the PC.
  * **`Add Safe Program Folder...`:** Allows excluding a single trusted program folder while blocking unsafe broad paths (whole drives like `C:\`/`D:\`, `Windows`, `Program Files`, `Desktop`, `Downloads`, `Temp`, `Startup`).
  * **`Saved Removed Exclusions Archive`:** Permanently stores removed exclusions in `C:\ProgramData\iBogy\defender_exclusions_backup.json` so technicians can restore trusted tools in one click after running a Full Scan.
  * **`Manual Exclusion Steps (Text)`:** Opens a compact, text-only 5-step guide for Windows 10 & Windows 11 with a shortcut to Windows Security settings.
  * **Live Windows Firewall Controls:** Displays real-time Firewall status with one-click `Enable Firewall` repair and direct `Firewall Settings` shortcut to official Windows Security UI.

---

### 4. Virus Rescue & Windows DLL Repair Workflow
Designed to recover virus-damaged systems without reinstalling Windows when feasible:
1. Removes malware **IFEO Debugger hijacks** on 13 critical executables (`MsMpEng.exe`, `MpCmdRun.exe`, `taskmgr.exe`, `regedit.exe`, `cmd.exe`, `powershell.exe`, `sfc.exe`, `dism.exe`, etc.) and clears locked Task Manager / Regedit / CMD policies.
2. Restores **Windows Update**, **Windows Firewall** (all profiles), and **Windows Defender** kernel drivers/services (`WdFilter`, `WdBoot`, `WdNisDrv`, `WinDefend`, `SecurityHealthService`, `wscsvc`, `BFE`, `mpssvc`, `Microsoft.SecHealthUI`).
3. Clears Defender exclusions temporarily for a zero-blind-spot scan while classifying **Dangerous** vs. **User App/Game** exclusions and archiving everything permanently in `C:\ProgramData\iBogy\defender_exclusions_backup.json` for safe one-click restoration afterward.
4. Updates Defender definitions (`MpCmdRun -SignatureUpdate`), runs a Quick Scan (`MpCmdRun -Scan -ScanType 1`), and warns immediately if heavy infection or file-infector malware is detected.
5. Repairs stopped services, clears temporary caches, runs smart `SFC /scannow` (invoking `DISM /RestoreHealth` only if corruption is detected), and **force-reinstalls core runtime DLLs** (`Visual C++ 2005–2022`, `.NET Desktop 5–10`, `DirectX`, `WebView2`, plus any already-installed Developer SDKs) to replace virus-corrupted runtime DLLs.

---

### 5. Built-In Auto-Update, Safety & Privacy
* **Silent Background Self-Update (`Restart to Update`):** Silently checks GitHub Releases on startup, downloads and verifies the new EXE's PE header and **SHA-256** checksum in the background without blocking you, then turns the top header button bright green (**`Restart to Update`** / **`تشغيل التحديث`**) so you restart only when ready (automatically launching the new version and deleting the old EXE).
* **Startup `.NET Framework 3.5` Auto-Enable:** Checks `.NET Framework 3.5` immediately after `iBogy.exe` opens and enables it automatically (offline `sxs` CAB first, then online `DISM`) instead of waiting until you run a preset.
* **Zero Accidental Restarts:** Completion dialogs default to **"OK — Close Without Restarting (Safe)"**. Any restart initiated by the user passes through a 2-stage safeguard (Red Warning defaulting to Cancel + a live 15-second cancellable countdown).
* **Third-Party Antivirus Aware:** Pre-start antivirus checks query Windows Security Center (`SecurityCenter2`) so PCs protected by Kaspersky, ESET, Bitdefender, or other active antivirus suites are recognized as protected without false alarms.
* **Local Timestamped Logs:** Saved to `Logs\iBogy_YYYYMMDD_HHmmss.log` using invariant Gregorian timestamps (automatically falls back to `%TEMP%\iBogy_Logs` when run from read-only media).
* **Optional Privacy-Sanitized Beta Error Reporting:** When enabled (or clicked via `Send Error Report`), a built-in sanitizer masks all Windows user profile directories (`\Users\[USER]`), username (`[USER]`), computer hostname (`[PC]`), and private LAN IP addresses (`[IP]`) before uploading only the diagnostic log (no personal files ever leave the PC).

---

## Official Tools & Upstream References Used
iBOGY relies on standard, official Windows utilities and upstream vendor repositories:
* **Microsoft Built-in Windows Utilities:** `DISM.exe`, `SFC.exe`, `pnputil.exe`, `bcdedit.exe`, `powercfg.exe`, `netsh.exe`, `ipconfig.exe`, `tzutil.exe`, `w32tm.exe`, `sc.exe`, `schtasks.exe`, `msiexec.exe`, `wsreset.exe`, `reagentc.exe`, `shutdown.exe`, `MpCmdRun.exe`, PowerShell modules (`International`, `Defender`, `NetAdapter`, `NetTCPIP`, `NetSecurity`, `Appx`, `ComputerRestore`), WMI/CIM, and `.NET Framework 4.x`.
* **Official Upstream Sources:** Microsoft `winget` (`aka.ms/getwinget`, `Microsoft.VCLibs`, `Microsoft.UI.Xaml`, `download.microsoft.com`, `aka.ms/vs/17/release/vstor_redist.exe`), Google Android Repository (`dl.google.com`), Apple iTunes Official 64-bit Installer (`apple.com/itunes/download/win64`), GitHub Releases (`mcuee/libusb-win32`, `cli/cli`, `git-for-windows/git`), Eclipse Adoptium, Python.org, OpenJS, Tonec IDM, Oracle MySQL, and **Google DNS (`8.8.8.8` / `8.8.4.4`)**.

---

## Requirements & Honest Limitations
* **OS & Privileges:** Requires **Windows 10 or Windows 11** and **Administrator privileges** (requested via `app.manifest`).
* **Internet Connection:** Required for `winget`, `.NET 3.5` download (if disabled), Language Features on Demand, Defender signature updates, `wsreset -i`, online drivers/HEVC, and optional Beta log uploads. Local packages placed in `Installers\` or `Drivers\` work offline.
* **Windows SmartScreen / Antivirus Prompt:** Because `iBogy.exe` is an independent executable without a commercial code-signing certificate and runs administrative Windows commands (`bcdedit`, `pnputil`, `PowerShell`, `MpCmdRun`), Windows SmartScreen or some antivirus engines may show an *"Unknown Publisher"* warning. You can verify the SHA-256 checksum on each GitHub Release or compile the binary directly from this repository.
* **UEFI Secure Boot & Memory Integrity (HVCI):** While Secure Boot is enabled, Windows blocks permanent `bcdedit /set nointegritychecks on`; installing unsigned legacy mobile drivers requires booting via Advanced Startup (`F7`), and Memory Integrity (HVCI) may need to be disabled manually in Windows Security → Core Isolation on some systems.
* **Heavily Stripped Custom ISOs:** If Defender engine binaries (`MpCmdRun.exe`) were physically removed from a custom ISO, Defender scanning cannot execute. Older Windows 10 LTSC builds without `wsreset -i` require placing a `Microsoft.WindowsStore*.appxbundle` package inside `Installers\`.
* **Pending-Restart Effects:** Certain settings (`netsh winsock reset`, `IPv6 DisabledComponents`, `ar-EG` non-Unicode locale, and `bcdedit` changes) take effect on your next manual restart.

---

## Build From Source (No Visual Studio Required)

`iBogy.exe` compiles in ~2 seconds using the `.NET Framework 4.x` C# compiler (`csc.exe`) built into Windows 10 and Windows 11:

```bat
cd iBogy_App
Build_iBogy.bat
```

The standalone binaries (`iBogy.exe` and `iBogyAssist.exe`) are built directly to `..\iBogy.exe` and `..\iBogyAssist.exe`.

---

## نبذة سريعة بالعربية (iBOGY / iBogy — تصليح ويندوز بدون فورمات، إنقاذ من الفيروسات وتعريفات صيانة الموبايل)

**`iBOGY` (`iBogy` — `4.3.3`)** هي أداة محمولة مجانية (~1,350 كيلوبايت، بدون تثبيت) مفتوحة المصدر على **`GitHub` (`iBogy GitHub`)** بواجهة منظمة من **3 تبويبات** لتجهيز وتصليح **ويندوز 10 وويندوز 11 بدون فورمات**، مع **تفعيل تلقائي لـ `.NET Framework 3.5` فور فتح البرنامج**، و**تحديث صامت في الخلفية (`تشغيل التحديث`)**، و**نافذة `Bloatware & Deep Uninstall` بتبويبين** (تبويب `Appx` بدون شبح `OneDrive` + تبويب البرامج العادية وبقايا المجلدات مع مراجعة قبل الحذف)، وتفعيل فوري لقائمة كليك يمين الكلاسيكية (ريستارت نظيف لـ `Explorer`)، وتحويل DNS إلى **Google DNS (`8.8.8.8` / `8.8.4.4`) على جميع الشبكات الحالية والمستقبلية**، و**فتح موقع تعريفات الجهاز الرسمية تلقائياً بعد `Chrome`** (`Service Tag / Serial`)، و**نسخ واسترجاع شبكات الواي فاي بأمان** عبر `wlanapi.dll` (بدون `netsh` وبدون عرض كلمات المرور)، واختصار **`uBlock Origin Lite`** النظيف، و**خلفية `iBOGY` عالية الجودة (7 مقاسات HD–4K)**، وتثبيت **كل البرامج الأساسية أونلاين** (`Chrome`، `WinRAR`، `7-Zip`، `VLC`، `IDM`، `UltraViewer`، `MSXML 4 & 6`، `MySQL Connector/ODBC 5.1 + Latest`، `DirectX` الأصلي، `.NET 5–10 x64/x86`، `VSTO`، `Visual C++ AIO` مباشرة من `abbodi1406/vcredist`، وكوديك `HEVC` الذكي) مع اكتشاف تلقائي لمجلد الفلاشة `Installers\` وخيار توفير المساحة بعد التثبيت (مع حماية الفلاشات والأقراص الأخرى)، وأدوات المطورين (`.NET SDK 10/11`، `Git`، `GitHub CLI`، `Python`، `Java`، `Node.js`، `ADB`)، وأداة **`iBOGY Assist` (`iBogyAssist.exe` — ~205 كيلوبايت: تصحيح الكلام المعكوس `Ctrl + ذ` مع إصلاح تحويل اللغة في `WinUI 3 / WebView2 / WhatsApp` و`Notepad` + دعم كامل لشاشات `4K` وتكبير `100%–300%` + عداد سرعة الإنترنت `ULW_ALPHA` قابل للضغط بنسبة 100% مع **Middle-Click لفتح `Task Manager`** + **6 سمات لشريط المهام** و**8 ألوان خط** + تنبيهات `#FF6600` فوق `85°C` وهارد `100%` + وضع تلقائي ويدوي بـ 7 عناصر لمراقبة `CPU / RAM / Disk / GPU` بدون تعريفات نواة أو استثناءات أنتي فيروس + إبلاغ فني مجهول بموافقة المستخدم ومنع الرجوع لإصدار أقدم)**، و**تحديث البرامج المثبتة اختيارياً** (مع تحذير حماية البرامج المفعّلة)، و**إدارة برامج بداية التشغيل**، وإصلاح جذري لزر **`Fix MTP` (حل مشكلة MTP)**، ووضع **إنقاذ الويندوز من الفيروسات وإصلاح ملفات `DLL`**، وفحص دقيق ومختصر لتعريفات صيانة الموبايل الأساسية (**`15` تعريفاً أساسياً: `12 Signed + 3 Unsigned`** مع تحديث تلقائي لـ `Apple iTunes` الرسمي **`12.13.12.3`**) وزر **تابلت المدرسة (`School Tablet`)**.

* **بصمات التحقق الرسمية (`SHA-256` — `v4.3.3`):**
  * `iBogy.exe` (`1,387,008` bytes): `895376552cb19b3438aae0c9548bcbfdc827e1c3ffb1acf20ed3fdd1ce982d48`
  * `iBogyAssist.exe` (`210,432` bytes): `57893181ea8769dea89a846e334e87ac3413cf40b57836c0189db6863f199cde`

* **التحميل الجاهز:** حمّل آخر إصدار من ملف `iBogy.exe` مباشرة من قسم **Releases** في هذه الصفحة وتأكد من بصمة `SHA-256`.
* **الإبلاغ عن الأخطاء:** في حالة وجود مشكلة تقنية، افتح تقريراً جديداً في قسم **Issues** مع إرفاق السطور المتعلقة بالمشكلة من ملف التقرير داخل مجلد `Logs\`.

---

## Code signing policy

Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

* **Committers and reviewers:** Mostafa Salem (`@mostafasalem423`)
* **Approvers:** Mostafa Salem (`@mostafasalem423`)
* **Privacy statement:** This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.
* Full policy & build provenance: [`SECURITY.md`](SECURITY.md)

---

## License & Developer

* `Copyright (C) 2026 Mostafa Salem (BOGY)` — Released under the [GNU General Public License v3.0 (`GPL-3.0`)](LICENSE). Any modified or redistributed version must also remain free and open-source under GPL-3.0.
* **Developer:** `by BOGY` (`iBOGY — Windows Optimizer & Mobile Tech Toolkit`).
