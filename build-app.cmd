@echo off
setlocal
cd /d "%~dp0"
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo .NET Framework C# compiler not found.
  exit /b 1
)
if not exist build mkdir build
"%CSC%" /nologo /target:winexe /main:SpeedEditorKeys.MixWindow /codepage:65001 /optimize+ /nowarn:649 /win32icon:src\app.ico /out:build\ResolveMix.exe src\Core.cs src\Client.cs src\MixWindow.cs /r:System.Windows.Forms.dll /r:System.Drawing.dll
if errorlevel 1 exit /b 1
"%CSC%" /nologo /target:exe /main:SpeedEditorKeys.MixClient /codepage:65001 /optimize+ /nowarn:649 /out:build\ResolveMixClient.exe src\Core.cs src\Client.cs
if errorlevel 1 exit /b 1
build\ResolveMixClient.exe --selftest
if errorlevel 1 exit /b 1
if not exist build\ResolveMix.ini copy "package\Final V1.0 ENG\ResolveMix.ini" build\ResolveMix.ini >nul
echo Build completed. Application: build\ResolveMix.exe
exit /b 0

