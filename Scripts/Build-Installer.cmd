@echo off
setlocal EnableExtensions
cd /d "%~dp0.."
set "APP_VERSION="
for /f "tokens=3 delims=<>" %%V in ('findstr /C:"<Version>" HotspotManager.csproj') do set "APP_VERSION=%%V"
if not defined APP_VERSION goto :failed
title Hotspot Manager - Create Setup_%APP_VERSION%.exe
echo ============================================================
echo       Hotspot Manager - Build Standalone Setup_%APP_VERSION%.exe
echo ============================================================
echo.

where dotnet >nul 2>nul
if errorlevel 1 (
  echo ERROR: .NET 8 SDK is required on this BUILD computer.
  echo Download it from https://dotnet.microsoft.com/download/dotnet/8.0
  echo The finished standalone app does not require a separate .NET runtime.
  goto :failed
)

echo [1/3] Restoring and publishing standalone application...
call Scripts\Publish-Standalone.cmd
if errorlevel 1 goto :failed
if not exist "publish\win-x64\HotspotManager.exe" (
  echo ERROR: publish\win-x64\HotspotManager.exe was not created.
  goto :failed
)

echo.
echo [2/3] Finding Inno Setup compiler...
set "ISCC="
for /f "delims=" %%I in ('where ISCC.exe 2^>nul') do if not defined ISCC set "ISCC=%%I"
if not defined ISCC if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if not defined ISCC (
  echo ERROR: Inno Setup 6 was not found on this computer.
  echo Install Inno Setup 6 from https://jrsoftware.org/isdl.php, then rerun this file.
  goto :failed
)

if not exist artifacts mkdir artifacts
echo.
echo [3/3] Compiling Setup_%APP_VERSION%.exe...
"%ISCC%" "/DMyAppVersion=%APP_VERSION%" "Installer\HotspotManager.iss"
if errorlevel 1 goto :failed

if exist "artifacts\Setup_%APP_VERSION%.exe" (
  echo.
  echo SUCCESS! Setup_%APP_VERSION%.exe has been created here:
  echo %CD%\artifacts\Setup_%APP_VERSION%.exe
  echo.
  echo Copy that Setup_%APP_VERSION%.exe to the target Windows PC and run it.
  echo Per-device traffic metering requires Npcap via SharpPcap.
  goto :done
)

echo ERROR: Inno Setup finished but artifacts\Setup_%APP_VERSION%.exe was not found.
goto :failed

:failed
echo.
echo BUILD FAILED. Please copy the complete error output for troubleshooting.
exit /b 1

:done
pause
exit /b 0
