@echo off
setlocal
where pwsh >nul 2>nul
if errorlevel 1 (
  echo PowerShell 7 is required.
  exit /b 1
)
pwsh -NoProfile -File "%~dp0Build-Release.ps1" %*
exit /b %errorlevel%
