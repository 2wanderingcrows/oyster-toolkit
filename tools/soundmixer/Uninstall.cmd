@echo off
title Sound Mixer - Uninstall
rem "Bypass" applies only to this one run of PowerShell; it doesn't change any Windows settings.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Uninstall.ps1"
echo.
pause
