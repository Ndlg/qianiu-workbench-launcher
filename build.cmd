@echo off
setlocal

set "ROOT=%~dp0"
set "SRC=%ROOT%src\BatchBackgroundLauncher.cs"
set "OUT=%ROOT%dist"
set "EXE=%OUT%\QianNiuWorkbenchLauncher.exe"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo csc.exe not found.
  exit /b 1
)

if not exist "%OUT%" mkdir "%OUT%"

"%CSC%" /nologo /target:winexe /codepage:65001 /optimize+ /out:"%EXE%" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll /reference:System.Management.dll "%SRC%"
if errorlevel 1 exit /b %errorlevel%

copy /Y "%ROOT%README.txt" "%OUT%\README.txt" >nul

echo Build complete: "%EXE%"
