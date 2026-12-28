@echo off
setlocal
cd /d "%~dp0.."
echo ============================================================
echo Hotspot Manager - Version 1.0.23 Standalone Publish
echo ============================================================
where dotnet >nul 2>nul
if errorlevel 1 (
  echo ERROR: .NET 8 SDK is required on the BUILD computer only.
  echo The published app is configured to run without a separate .NET installation.
  exit /b 1
)

dotnet restore HotspotManager.csproj
if errorlevel 1 exit /b 1

if exist "publish\win-x64" rmdir /s /q "publish\win-x64"
dotnet publish HotspotManager.csproj -c Release -r win-x64 --self-contained true -o "publish\win-x64" ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:IncludeAllContentForSelfExtract=true ^
  -p:DebugType=None ^
  -p:DebugSymbols=false
if errorlevel 1 exit /b 1

echo.
if "%GITHUB_ACTIONS%"=="true" (
  pwsh -NoProfile -File Scripts\Prepare-Filters.ps1
  if errorlevel 1 exit /b 1
  pwsh -NoProfile -Command "$p = Start-Process -FilePath 'publish\win-x64\HotspotManager.exe' -ArgumentList '--classifier-self-test' -WorkingDirectory $env:TEMP -Wait -PassThru; if ($p.ExitCode -ne 0) { throw 'Published classifier self-test failed' }; Write-Host 'Published single-file classifier passed'"
  if errorlevel 1 exit /b 1
  dotnet run --project Tests/TrafficChecks.csproj -c Release -- --native publish\win-x64
  if errorlevel 1 exit /b 1
)
echo Standalone publish completed: publish\win-x64\HotspotManager.exe
echo The published app includes the .NET runtime.
echo Per-device traffic metering requires Npcap via SharpPcap.
exit /b 0
