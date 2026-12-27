@echo off
setlocal
cd /d "%~dp0.."
echo === Hotspot Manager - Version 1.0.10 Release Build ===
where dotnet >nul 2>nul
if errorlevel 1 (
  echo ERROR: .NET 8 SDK was not found. Install the .NET 8 SDK and reopen CMD.
  exit /b 1
)
dotnet --version
if errorlevel 1 exit /b 1
dotnet restore HotspotManager.csproj
if errorlevel 1 exit /b 1
dotnet clean HotspotManager.csproj
if errorlevel 1 exit /b 1
dotnet build HotspotManager.csproj -c Release
if errorlevel 1 exit /b 1
echo.
echo Build completed. Output: bin\Release\net8.0-windows10.0.26100.0\HotspotManager.exe
echo Per-device traffic metering requires the official Npcap runtime.
exit /b 0
