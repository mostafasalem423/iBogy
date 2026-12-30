@echo off
setlocal enabledelayedexpansion
title Build iBogy.exe - by BOGY
cd /d "%~dp0"

set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [ERROR] .NET Framework 4.x csc.exe not found!
    pause
    exit /b 1
)

set "OUT=%~dp0..\iBogy.exe"
echo ========================================================
echo   Compiling standalone iBogy.exe (Light/Dark Orange UI)
echo ========================================================

"%CSC%" /nologo /utf8output /codepage:65001 /target:winexe /platform:anycpu /optimize+ ^
    /out:"%OUT%" ^
    /win32icon:"%~dp0assets\iBogy.ico" ^
    /win32manifest:"%~dp0src\app.manifest" ^
    /resource:"%~dp0assets\logo_light_hd.png",logo_light.png ^
    /resource:"%~dp0assets\logo_dark_hd.png",logo_dark.png ^
    /resource:"%~dp0assets\bg_light.png",bg_light.png ^
    /resource:"%~dp0assets\bg_dark.png",bg_dark.png ^
    /resource:"%~dp0assets\qr_kofi.png",qr_kofi.png ^
    /resource:"%~dp0assets\qr_instapay.png",qr_instapay.png ^
    /resource:"%~dp0assets\wallpaper_logo_hd.png",wallpaper_logo_hd.png ^
    /resource:"%~dp0assets\wallpaper_contact_hd.png",wallpaper_contact_hd.png ^
    /r:System.dll ^
    /r:System.Core.dll ^
    /r:System.Drawing.dll ^
    /r:System.Windows.Forms.dll ^
    /r:System.Net.Http.dll ^
    /r:System.Management.dll ^
    /r:System.ServiceProcess.dll ^
    /r:System.Web.Extensions.dll ^
    /r:System.Xml.dll ^
    /r:System.IO.Compression.FileSystem.dll ^
    "%~dp0src\AssemblyInfo.cs" ^
    "%~dp0src\SharedPrivacy.cs" ^
    "%~dp0src\UiHelpers.cs" ^
    "%~dp0src\AppConfig.cs" ^
    "%~dp0src\Logger.cs" ^
    "%~dp0src\ProcessRunner.cs" ^
    "%~dp0src\DiagnosticsService.cs" ^
    "%~dp0src\LogUploadService.cs" ^
    "%~dp0src\UpdateService.cs" ^
    "%~dp0src\OnlinePackageManager.cs" ^
    "%~dp0src\InstallersCache.cs" ^
    "%~dp0src\SystemTasks.cs" ^
    "%~dp0src\SystemTasks.Debloat.cs" ^
    "%~dp0src\SystemTasks.Network.cs" ^
    "%~dp0src\SystemTasks.AppsAndSecurity.cs" ^
    "%~dp0src\SystemTasks.Mobile.cs" ^
    "%~dp0src\DonateDialog.cs" ^
    "%~dp0src\DebloatSelectorDialog.cs" ^
    "%~dp0src\WallpaperDialog.cs" ^
    "%~dp0src\ExclusionsDialog.cs" ^
    "%~dp0src\ActivationDialog.cs" ^
    "%~dp0src\UpdateAppsDialog.cs" ^
    "%~dp0src\StartupManagerDialog.cs" ^
    "%~dp0src\SafeRestartDialog.cs" ^
    "%~dp0src\UpdateDialog.cs" ^
    "%~dp0src\MobileDriversHealthDialog.cs" ^
    "%~dp0src\OemDriversDialog.cs" ^
    "%~dp0src\WifiBackupDialog.cs" ^
    "%~dp0src\MainForm.cs" ^
    "%~dp0src\Program.cs"

if %errorlevel% neq 0 (
    echo.
    echo [FAIL] Build failed with error code %errorlevel%.
    exit /b %errorlevel%
)

echo.
for %%I in ("%OUT%") do echo [OK] Built: %%~fI (%%~zI bytes)

set "ASTOUT=%~dp0..\iBogyAssist.exe"
echo.
echo ========================================================
echo   Compiling standalone iBogyAssist.exe (iBOGY Assist)
echo ========================================================
"%CSC%" /nologo /utf8output /codepage:65001 /target:winexe /platform:anycpu /optimize+ ^
    /out:"%ASTOUT%" ^
    /win32icon:"%~dp0assets\iBogy.ico" ^
    /win32manifest:"%~dp0assist_src\assist.manifest" ^
    /r:System.dll ^
    /r:System.Core.dll ^
    /r:System.Drawing.dll ^
    /r:System.Windows.Forms.dll ^
    /r:System.Management.dll ^
    /r:System.Net.Http.dll ^
    /r:System.Web.Extensions.dll ^
    "%~dp0src\SharedPrivacy.cs" ^
    "%~dp0assist_src\AssistCore.cs" ^
    "%~dp0assist_src\AssistFeatures.cs" ^
    "%~dp0assist_src\AssistTaskbarMonitor.cs" ^
    "%~dp0assist_src\AssistProgram.cs"

if %errorlevel% neq 0 (
    echo.
    echo [FAIL] iBogyAssist.exe build failed with error code %errorlevel%.
    exit /b %errorlevel%
)
for %%I in ("%ASTOUT%") do echo [OK] Built: %%~fI (%%~zI bytes)
endlocal
