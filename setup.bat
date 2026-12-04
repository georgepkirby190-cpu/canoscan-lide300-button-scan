@echo off
rem CanoScan LiDE 300 - one-press scanning setup
rem Double-click for a menu, or run with parameters, e.g.:
rem   setup.bat -Install -Quiet
rem   setup.bat -Install -ToolDir "D:\Apps\CanonScan" -ScanDir "D:\Scans" -Dpi 1200
rem   setup.bat -Uninstall

setlocal EnableExtensions
title CanoScan LiDE 300 setup
cd /d "%~dp0"

rem ---- ask for Administrator once, then re-run this file elevated ----------
if defined CANOSCAN_ELEVATED goto run
fltmc >nul 2>&1
if not errorlevel 1 goto run

set "CANOSCAN_ELEVATED=1"
echo.
echo   Administrator rights are required.
echo   Windows will ask for permission in a moment...
echo.
powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process -FilePath '%~f0' -ArgumentList '%*' -Verb RunAs"
exit /b

rem ---- do the work --------------------------------------------------------
:run
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup.ps1" %*
set "RC=%ERRORLEVEL%"
if "%~1"=="" pause
if not "%RC%"=="0" pause
exit /b %RC%
