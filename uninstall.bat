@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\uninstall.ps1"
if errorlevel 1 (
  echo Uninstall failed. Please read the error above.
  pause
  exit /b 1
)
pause
