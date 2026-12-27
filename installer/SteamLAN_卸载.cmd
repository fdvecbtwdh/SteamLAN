@echo off
rem SteamLAN for Defilade - uninstall (restore original steam_api64.dll, remove added files)
powershell.exe -NoLogo -NoProfile -STA -ExecutionPolicy Bypass -File "%~dp0SteamLAN_uninstall.ps1" -Gui
if errorlevel 1 pause
