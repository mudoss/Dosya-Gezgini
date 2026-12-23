@echo off
cd /d "%~dp0"
if exist "Dosya Gezgini.exe" "Dosya Gezgini.exe" --unregister
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v "Dosya Gezgini" /f >nul 2>&1
taskkill /im "Dosya Gezgini.exe" /f >nul 2>&1
echo Windows Explorer is the default again and the auto-start entry has been removed.
pause
