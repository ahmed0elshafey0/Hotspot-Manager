@echo off
setlocal
cd /d "%~dp0HotspotManager"
call Scripts\Build-Installer.cmd
exit /b %errorlevel%
