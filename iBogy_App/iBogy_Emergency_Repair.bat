@echo off
setlocal EnableExtensions
set "SCRIPT_DIR=%~dp0"
setlocal EnableDelayedExpansion
title iBOGY Emergency Pre-Flight Repair (Safe Mode / Offline / Online)

echo ============================================================================
echo   iBOGY Emergency Repair - Zero-.NET / Safe Mode / Offline ^& Online Rescue
echo   Developed by Mostafa Salem (BOGY) - https://mostafasalem423.github.io/iBogy/
echo ============================================================================
echo.

:: 1) Verify Administrator privileges
net session >nul 2>&1
if errorlevel 1 (
    echo [ERROR] Please right-click this file and choose "Run as administrator".
    echo.
    pause
    exit /b 1
)

:: 2) Detect Safe Mode & Internet status
set "IN_SAFEMODE=0"
if defined SAFEBOOT_OPTION (
    set "IN_SAFEMODE=1"
    echo [INFO] Boot Mode : SAFE MODE (%SAFEBOOT_OPTION%)
) else (
    echo [INFO] Boot Mode : Normal Windows
)

set "IS_ONLINE=0"
ping -n 1 -w 1500 1.1.1.1 >nul 2>&1
if not errorlevel 1 set "IS_ONLINE=1"
if "%IS_ONLINE%"=="0" (
    ping -n 1 -w 1500 8.8.8.8 >nul 2>&1
    if not errorlevel 1 set "IS_ONLINE=1"
)

if "%IS_ONLINE%"=="1" (
    echo [INFO] Network   : ONLINE ^(Internet available - full online + local repair^)
) else (
    echo [INFO] Network   : OFFLINE ^(No Internet / Safe Mode - 100%% local repair^)
)
echo.

:: 3) Phase 1 - Always Offline: Remove malware locks & IFEO debugger hijacks
echo [1/5] Clearing malware policy locks ^& IFEO hijacks (offline)...
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Policies\System" /v DisableTaskMgr /f >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Policies\System" /v DisableRegistryTools /f >nul 2>&1
reg delete "HKCU\Software\Policies\Microsoft\Windows\System" /v DisableCMD /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows Defender" /v DisableAntiSpyware /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows Defender" /v DisableAntiVirus /f >nul 2>&1
reg delete "HKLM\SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection" /v DisableRealtimeMonitoring /f >nul 2>&1

for %%E in (MsMpEng.exe MpCmdRun.exe taskmgr.exe regedit.exe cmd.exe powershell.exe sfc.exe dism.exe msiexec.exe) do (
    reg delete "HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\%%E" /v Debugger /f >nul 2>&1
)
echo       [OK] Policies and IFEO locks checked/cleared.

:: 4) Phase 2 - Always Offline: Restore essential service startup types & turn off Test Mode
echo [2/5] Restoring core Windows repair/security services ^& disabling Test Mode...
sc config TrustedInstaller start= demand >nul 2>&1
sc config wuauserv start= demand >nul 2>&1
sc config BITS start= delayed-auto >nul 2>&1
sc config CryptSvc start= auto >nul 2>&1
sc config BFE start= auto >nul 2>&1
sc config mpssvc start= auto >nul 2>&1
sc config WinDefend start= auto >nul 2>&1
sc config PlugPlay start= auto >nul 2>&1
sc config DeviceInstall start= demand >nul 2>&1
bcdedit /set TESTSIGNING OFF >nul 2>&1

if "%IN_SAFEMODE%"=="0" (
    net start TrustedInstaller >nul 2>&1
    net start CryptSvc >nul 2>&1
    net start BFE >nul 2>&1
    net start mpssvc >nul 2>&1
)
echo       [OK] Core services configured and Test Mode set OFF.

:: 5) Phase 3 - Repair .NET Framework 4.x (Local Windows Feature + Local Installers folder)
echo [3/5] Checking ^& repairing .NET Framework 4.x (needed by iBogy.exe)...
dism /Online /Enable-Feature /FeatureName:NetFx4-AdvSrvs /All /NoRestart >nul 2>&1

:: Check if a local offline .NET 4.8 installer exists inside Installers\ next to this script or parent folder
set "LOCAL_NETFX="
for %%F in ("%SCRIPT_DIR%Installers\*ndp48*.exe" "%SCRIPT_DIR%Installers\*dotnet48*.exe" "%SCRIPT_DIR%*ndp48*.exe" "%SCRIPT_DIR%..\Installers\*ndp48*.exe" "%SCRIPT_DIR%..\Installers\*dotnet48*.exe") do (
    if exist "%%~fF" set "LOCAL_NETFX=%%~fF"
)

if exist "%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\mscorlib.dll" (
    echo       [OK] .NET Framework 4.x core library detected.
    if exist "%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\ngen.exe" (
        echo       Refreshing .NET native image queue...
        "%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\ngen.exe" update /queue >nul 2>&1
    )
) else (
    echo       [WARN] .NET Framework 4.x core files appear missing or damaged!
    if defined LOCAL_NETFX (
        echo       Found local offline installer: !LOCAL_NETFX!
        echo       Launching local .NET 4.8 repair installer...
        "!LOCAL_NETFX!" /repair /passive /norestart
    ) else if "%IS_ONLINE%"=="1" (
        echo       You are ONLINE: Microsoft official .NET 4.8 installer can be downloaded from:
        echo       https://go.microsoft.com/fwlink/?linkid=2088631
    ) else (
        echo       You are OFFLINE: proceeding with local DISM/SFC repair to restore .NET from WinSxS.
    )
)

:: 6) Phase 4 - Hybrid DISM System Image Repair (Online vs Offline/Safe Mode)
echo [4/5] Repairing Windows component store ^(DISM^)...
set "LOCAL_SRC="
if not defined LOCAL_SRC if exist "%SCRIPT_DIR%..\sources\install.wim" set "LOCAL_SRC=WIM:%SCRIPT_DIR%..\sources\install.wim:1"
if not defined LOCAL_SRC if exist "%SCRIPT_DIR%..\sources\install.esd" set "LOCAL_SRC=ESD:%SCRIPT_DIR%..\sources\install.esd:1"
if not defined LOCAL_SRC if exist "%SCRIPT_DIR%sources\install.wim" set "LOCAL_SRC=WIM:%SCRIPT_DIR%sources\install.wim:1"
if not defined LOCAL_SRC if exist "%SCRIPT_DIR%sources\install.esd" set "LOCAL_SRC=ESD:%SCRIPT_DIR%sources\install.esd:1"
if not defined LOCAL_SRC if exist "%SCRIPT_DIR%..\sources\sxs" set "LOCAL_SRC=%SCRIPT_DIR%..\sources\sxs"
if not defined LOCAL_SRC if exist "%SCRIPT_DIR%sources\sxs" set "LOCAL_SRC=%SCRIPT_DIR%sources\sxs"

if "%IN_SAFEMODE%"=="1" (
    echo       [SAFE MODE] Running offline WinSxS health check ^(no internet needed^)...
    dism /Online /Cleanup-Image /CheckHealth
    if defined LOCAL_SRC (
        echo       Using local Windows repair source: !LOCAL_SRC!
        dism /Online /Cleanup-Image /RestoreHealth /Source:"!LOCAL_SRC!" /LimitAccess
    ) else (
        dism /Online /Cleanup-Image /RestoreHealth /LimitAccess
    )
) else if "%IS_ONLINE%"=="1" (
    echo       [ONLINE] Running DISM /RestoreHealth using Windows Update + local store...
    dism /Online /Cleanup-Image /RestoreHealth
) else (
    echo       [OFFLINE] Running DISM /RestoreHealth /LimitAccess using local store only...
    if defined LOCAL_SRC (
        echo       Using local Windows repair source: !LOCAL_SRC!
        dism /Online /Cleanup-Image /RestoreHealth /Source:"!LOCAL_SRC!" /LimitAccess
    ) else (
        dism /Online /Cleanup-Image /RestoreHealth /LimitAccess
    )
)

:: 7) Phase 5 - Offline SFC System & .NET Binary Verification
echo.
echo [5/5] Running SFC /scannow (100%% offline local file verification)...
sfc /scannow

echo.
echo ============================================================================
echo   Emergency Repair Complete!
echo   - If you were in Safe Mode, reboot into Normal Windows when ready.
echo   - You can now launch iBogy.exe for full Virus Rescue, Debloat ^& Drivers.
echo ============================================================================
echo.

set "IBOGY_EXE="
if exist "%SCRIPT_DIR%iBogy.exe" set "IBOGY_EXE=%SCRIPT_DIR%iBogy.exe"
if not defined IBOGY_EXE if exist "%SCRIPT_DIR%..\iBogy.exe" set "IBOGY_EXE=%SCRIPT_DIR%..\iBogy.exe"

if defined IBOGY_EXE (
    set "RUN_IBOGY="
    set /p "RUN_IBOGY=Launch iBogy.exe now? [Y/N]: "
    if /I "!RUN_IBOGY!"=="Y" (
        start "" "!IBOGY_EXE!"
    )
) else (
    echo [INFO] Place iBogy.exe next to this script or download from:
    echo        https://mostafasalem423.github.io/iBogy/
    pause
)
endlocal
exit /b 0
