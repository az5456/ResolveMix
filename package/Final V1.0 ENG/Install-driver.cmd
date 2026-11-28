@echo off
setlocal
cd /d "%~dp0"
echo ResolveMix - Install driver
echo Run this file as administrator.
echo Close Resolve and ResolveMix first.
echo.
certutil.exe -addstore Root ".\Driver\ResolveMix-Test.cer"
if errorlevel 1 goto failed
certutil.exe -addstore TrustedPublisher ".\Driver\ResolveMix-Test.cer"
if errorlevel 1 goto failed
pnputil.exe /add-driver ".\Driver\ResolveMix.inf" /install
if errorlevel 1 goto failed
echo.
echo Package installed. Restart Windows if requested.
echo Windows Test Mode must be enabled to use this driver.
pause
exit /b 0
:failed
echo.
echo Operation failed. Read the error message above.
pause
exit /b 1
