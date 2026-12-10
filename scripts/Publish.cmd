@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Build.ps1" -Publish
if errorlevel 1 (echo Build failed. See output above. & pause & exit /b 1)
pause
