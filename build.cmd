@echo off
rem Builds HeadphoneToggle.exe with the compiler that is part of Windows. Nothing to install.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (echo The .NET Framework 4 compiler was not found. & exit /b 1)
set LIBS=/r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll
"%CSC%" /nologo /target:winexe /optimize+ /warn:4 /warnaserror+ /win32icon:src\app.ico %LIBS% /out:HeadphoneToggle.exe src\*.cs || exit /b 1
echo Built %CD%\HeadphoneToggle.exe
if /i "%~1"=="install" start "" "%CD%\HeadphoneToggle.exe"
