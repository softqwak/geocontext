@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0start-portable.ps1" %*
set "code=%errorlevel%"
if not "%code%"=="0" (
  echo.
  echo Startup failed. See the messages above and the logs folder.
  pause
)
exit /b %code%
