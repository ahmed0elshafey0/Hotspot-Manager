@echo off
setlocal
echo ============================================================
echo Hotspot Manager - Npcap diagnostics
echo ============================================================
echo Windows: %WINDIR%
echo.
echo [1] Service: npcap
sc query npcap
echo.
echo [2] Service: npf (Npcap WinPcap-compatible mode may use this)
sc query npf
echo.
echo [3] DLL files
if exist "%WINDIR%\System32\Npcap\wpcap.dll" (echo FOUND: %WINDIR%\System32\Npcap\wpcap.dll) else (echo MISSING: %WINDIR%\System32\Npcap\wpcap.dll)
if exist "%WINDIR%\System32\Npcap\Packet.dll" (echo FOUND: %WINDIR%\System32\Npcap\Packet.dll) else (echo MISSING: %WINDIR%\System32\Npcap\Packet.dll)
if exist "%WINDIR%\System32\wpcap.dll" (echo FOUND: %WINDIR%\System32\wpcap.dll) else (echo MISSING: %WINDIR%\System32\wpcap.dll)
if exist "%WINDIR%\System32\Packet.dll" (echo FOUND: %WINDIR%\System32\Packet.dll) else (echo MISSING: %WINDIR%\System32\Packet.dll)
echo.
echo [4] Npcap service registry key
reg query "HKLM\SYSTEM\CurrentControlSet\Services\npcap" /v ImagePath 2>nul
reg query "HKLM\SYSTEM\CurrentControlSet\Services\npf" /v ImagePath 2>nul
echo.
echo Copy all output above back to ChatGPT if the app still says Npcap is unavailable.
echo Do not disable Defender or add security exclusions.
pause
