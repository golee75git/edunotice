@echo off
chcp 65001 >nul
cd /d "%~dp0"
where node >nul 2>&1
if errorlevel 1 (
  echo Node.js가 필요합니다.
  pause
  exit /b 1
)
node uninstall.mjs
echo.
pause
