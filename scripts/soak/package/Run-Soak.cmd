@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Run-Soak.ps1" %*
exit /b %ERRORLEVEL%
