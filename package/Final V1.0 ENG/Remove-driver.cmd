@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File ".\Remove-driver.ps1"
if errorlevel 1 (
  echo.
  echo Removal failed. Read the error message above.
)
pause
