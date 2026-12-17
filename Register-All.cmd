@echo off
setlocal
where pwsh.exe >nul 2>nul
if errorlevel 1 (
  echo PowerShell 7 required.
  pause
  exit /b 1
)
echo Register LocalRDP for Codex, DeepSeek Harness and Claude Code for this user.
pwsh.exe -NoProfile -File "%~dp0Register.ps1" -All
if errorlevel 1 echo Registration stopped. Check the message above.
pause
