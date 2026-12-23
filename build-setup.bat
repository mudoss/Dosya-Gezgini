@echo off
chcp 65001 >nul
setlocal EnableDelayedExpansion
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" goto nocsc

rem 1) Build the main application (Dosya Gezgini.exe)
set NOPAUSE=1
call "%~dp0build.bat"
set NOPAUSE=
if errorlevel 1 goto fail
if not exist "Dosya Gezgini.exe" goto fail

rem 2) Build the dark-themed setup program (setup\Setup.cs)
rem    It embeds Dosya Gezgini.exe and the dependency DLLs.
echo.
echo Building the setup program...
set RES=
rem embed every DLL in lib\ (whichever are present)
for %%F in (lib\*.dll) do set "RES=!RES! /resource:%%F,%%~nxF"
if exist "Dosya Gezgini.exe" set RES=!RES! /resource:"Dosya Gezgini.exe","Dosya Gezgini.exe"

"%CSC%" /nologo /target:winexe /optimize+ /platform:x64 /out:"Dosya Gezgini-Setup.exe" /win32icon:app.ico /win32manifest:setup\app.manifest /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll !RES! setup\Setup.cs setup\AssemblyInfo.cs
if errorlevel 1 goto fail
if not exist "Dosya Gezgini-Setup.exe" goto fail

echo.
echo Done: %~dp0Dosya Gezgini-Setup.exe
echo This single file carries both the app and the setup. It extracts Dosya Gezgini.exe and the DLLs into the chosen folder.
pause
exit /b 0

:nocsc
echo The .NET Framework 4 compiler was not found.
pause
exit /b 1
:fail
echo Setup build failed.
pause
exit /b 1
