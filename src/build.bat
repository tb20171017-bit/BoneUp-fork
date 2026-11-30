@echo off
rem Dev build: compiles src\ the same way install.bat does. Usage: build.bat [output.exe]
setlocal
cd /d "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
set "OUT=%~1"
if "%OUT%"=="" set "OUT=%~dp0BoneUp.exe"
"%FW%\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /out:"%OUT%" /win32icon:..\assets\app.ico ^
  /r:"%FW%\WPF\PresentationFramework.dll" /r:"%FW%\WPF\PresentationCore.dll" /r:"%FW%\WPF\WindowsBase.dll" ^
  /r:"%FW%\System.Xaml.dll" /r:"%FW%\WPF\System.Speech.dll" /r:"%FW%\System.Web.Extensions.dll" ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  BoneUp.cs CatWidget.cs
exit /b %errorlevel%
