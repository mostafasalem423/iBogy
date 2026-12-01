@echo off
setlocal enabledelayedexpansion
title iBOGY - Auto Commit ^& Push to GitHub
cd /d "%~dp0"

echo ========================================================
echo     iBOGY - Sync Local Changes to GitHub (by BOGY)
echo ========================================================
echo.

where git >nul 2>&1
if %errorlevel% neq 0 (
    echo [ERROR] Git is not installed or not in PATH!
    pause
    exit /b 1
)

if not exist ".git" (
    echo [ERROR] This folder is not initialized as a Git repository yet!
    pause
    exit /b 1
)

git status -s
echo.

for /f "delims=" %%S in ('git status --porcelain') do set "HAS_CHANGES=1"
if not defined HAS_CHANGES (
    echo [INFO] Working tree is already clean - nothing new to commit.
    git push origin main
    echo.
    pause
    exit /b 0
)

set "MSG=%~1"
if "%MSG%"=="" (
    for /f "tokens=1-3 delims=/ " %%a in ('date /t') do set "D=%%a-%%b-%%c"
    for /f "tokens=1-2 delims=: " %%a in ('time /t') do set "T=%%a:%%b"
    set /p "MSG=Enter commit message (or press Enter for auto timestamp): "
    if "!MSG!"=="" set "MSG=Update iBogy (!D! !T!)"
)

echo.
echo [1/3] Staging tracked/allowed source files (.gitignore protected)...
git add -A
if %errorlevel% neq 0 (
    echo [FAIL] git add failed.
    pause
    exit /b 1
)

echo [2/3] Committing: "!MSG!"
git commit -m "!MSG!"
if %errorlevel% neq 0 (
    echo [WARN] Nothing committed or commit cancelled.
    pause
    exit /b 1
)

echo [3/3] Pushing to GitHub (origin main)...
git push -u origin main
if %errorlevel% neq 0 (
    echo [FAIL] git push failed. Check internet connection or run: gh auth login
    pause
    exit /b 1
)

echo.
echo [OK] All changes safely pushed to GitHub!
pause
endlocal
