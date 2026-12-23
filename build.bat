@echo off
chcp 65001 >nul
setlocal EnableDelayedExpansion
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" goto nocsc

rem The SharpCompress version is checked on GitHub releases (0.50.x) and the package is downloaded from NuGet.
rem Even an existing lib\SharpCompress.dll is replaced (so an old version such as 0.23.0 never lingers).
if exist lib\SharpCompress.dll goto have_dll
goto download

:have_dll
echo lib\SharpCompress.dll found, downloading the current version again...

:download
echo Downloading SharpCompress and its dependencies (latest compatible version)...
if not exist lib mkdir lib
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0getsharp.ps1"
if errorlevel 1 goto dlfail
if not exist lib\SharpCompress.dll goto dlfail

:compile
echo Building...
rem A copy still running in the background locks the exe; close it before building.
taskkill /f /im "Dosya Gezgini.exe" >nul 2>&1
rem Embed SharpCompress and all dependency DLLs in the exe (so it runs as a single file).
set "RES="
for %%F in (lib\*.dll) do set "RES=!RES! /resource:%%F,%%~nxF"
set "RES=!RES! /resource:icons\win10.png,icons.win10.png /resource:icons\win11.png,icons.win11.png"
"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /out:"Dosya Gezgini.exe" /win32icon:app.ico /win32manifest:app.manifest /r:lib\SharpCompress.dll /r:lib\Microsoft.Bcl.AsyncInterfaces.dll /r:lib\System.Threading.Tasks.Extensions.dll /r:lib\System.Text.Encoding.CodePages.dll /r:lib\System.Memory.dll /r:lib\System.Buffers.dll /r:lib\System.Runtime.CompilerServices.Unsafe.dll /r:lib\System.Numerics.Vectors.dll /r:System.IO.Compression.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll !RES! src\*.cs
if errorlevel 1 goto fail

rem When run as administrator, precompile with ngen (makes the first start faster still)
net session >nul 2>&1
if errorlevel 1 goto done
if exist "%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\ngen.exe" "%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\ngen.exe" install "%~dp0Dosya Gezgini.exe" /nologo >nul 2>&1

:done
echo.
echo Done: %~dp0Dosya Gezgini.exe
echo On first run it registers itself as the default file manager. To undo: "Dosya Gezgini.exe" --unregister
if "%NOPAUSE%"=="1" exit /b 0
pause
exit /b 0

:nocsc
echo The .NET Framework 4 compiler was not found.
if "%NOPAUSE%"=="1" exit /b 1
pause
exit /b 1
:dlfail
echo Could not download SharpCompress. Check your internet connection, or place SharpCompress.dll into the lib\ folder manually.
if "%NOPAUSE%"=="1" exit /b 1
pause
exit /b 1
:fail
echo Build failed.
if "%NOPAUSE%"=="1" exit /b 1
pause
exit /b 1
