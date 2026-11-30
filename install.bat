@echo off
setlocal
cd /d "%~dp0"
title BoneUp installer
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\install.ps1"
if errorlevel 1 (
  echo Installation failed. Please read the error above.
  pause
  exit /b 1
)
echo Done. BoneUp is running.
pause
