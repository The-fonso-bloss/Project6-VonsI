@echo off
rem Removes this installation: the folder and its desktop shortcut, nothing else.
setlocal EnableExtensions
set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
set "PS=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
set "PING=%SystemRoot%\System32\ping.exe"

rem /y removes everything without asking.
if /i "%~1"=="/y" goto :remove

echo.
echo    VonsI - uninstall
echo.
echo    This removes:
echo      %ROOT%
echo      the VonsI shortcut on your desktop
echo.
echo    Your own Project 6 game folder is not touched.
echo    Saved settings in "data" (bindings, remembered game folder)
echo    are deleted with the rest of the folder.
echo.
choice /c YN /n /m "  Uninstall now? [Y = yes, N = no] "
if errorlevel 2 goto :keep

:remove
"%PS%" -NoProfile -ExecutionPolicy Bypass -Command "$s = Join-Path ([Environment]::GetFolderPath('Desktop')) 'VonsI.lnk'; if (Test-Path $s) { Remove-Item $s -Force -ErrorAction SilentlyContinue }"

rem A running script cannot delete its own folder, so a detached copy does it.
set "DEL=%TEMP%\vonsi-uninstall.cmd"
> "%DEL%" echo @echo off
>>"%DEL%" echo cd /d "%%SystemRoot%%"
>>"%DEL%" echo "%PING%" -n 3 127.0.0.1 ^>nul
>>"%DEL%" echo rmdir /s /q "%ROOT%"
>>"%DEL%" echo del "%%~f0"
start "" /min cmd /c ""%DEL%"" >nul 2>nul

echo.
echo    Removed. The folder disappears in a second.
echo.
exit /b 0

:keep
echo.
echo    Nothing was removed.
echo.
"%PING%" -n 3 127.0.0.1 >nul
exit /b 0
