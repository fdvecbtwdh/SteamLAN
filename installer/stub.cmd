@echo off
rem ==========================================================================
rem  SteamLAN for Defilade - self extracting installer stub (ASCII only).
rem  This .cmd has a zip archive appended after the last line: renaming it to
rem  .zip lets 7-Zip / WinRAR open it (central directory offsets already
rem  include the stub length, so the archive is readable in place).
rem  Double click: unpack the zip to %TEMP% and start install.ps1 (GUI).
rem  With arguments: forward them to install.ps1, e.g.
rem    SteamLAN-Defilade-lazy.cmd -Silent -GameDir "D:\...\Defilade" -Nick Tester
rem ==========================================================================
setlocal EnableExtensions
set "SL_SELF=%~f0"
set "SL_TMP=%TEMP%\SteamLAN_%RANDOM%_%RANDOM%"
mkdir "%SL_TMP%" 2>nul
echo [SteamLAN] unpacking payload ...
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -Command "Add-Type -AssemblyName System.IO.Compression.FileSystem; try { [IO.Compression.ZipFile]::ExtractToDirectory($env:SL_SELF, $env:SL_TMP); exit 0 } catch { Write-Host ('unpack failed: ' + $_.Exception.Message); exit 1 }"
if errorlevel 1 goto unpackfail
if "%~1"=="" goto gui
powershell.exe -NoLogo -NoProfile -STA -ExecutionPolicy Bypass -File "%SL_TMP%\install.ps1" -PayloadDir "%SL_TMP%" -Cleanup %*
set "SL_RC=%ERRORLEVEL%"
rd /s /q "%SL_TMP%" >nul 2>nul
if not "%SL_RC%"=="0" pause
exit /b %SL_RC%
:gui
start "" powershell.exe -NoLogo -NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File "%SL_TMP%\install.ps1" -PayloadDir "%SL_TMP%" -Cleanup
exit /b 0
:unpackfail
echo [SteamLAN] failed to unpack payload.
pause
exit /b 1
