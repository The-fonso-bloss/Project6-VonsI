@echo off
rem VonsI launcher: 1920x1080 unless the 720p launcher set another mode first.
title VonsI
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0launcher-banner.ps1" 2>nul

set "ROOT=%~dp0.."
if not defined VICTORY_GAME_DIR set "VICTORY_GAME_DIR=%ROOT%\game"
if not defined VICTORY_DATA_DIR set "VICTORY_DATA_DIR=%ROOT%\data"
if not defined VICTORY_CACHE_DIR set "VICTORY_CACHE_DIR=%ROOT%\cache"
if not exist "%VICTORY_DATA_DIR%" mkdir "%VICTORY_DATA_DIR%"
if not exist "%VICTORY_CACHE_DIR%" mkdir "%VICTORY_CACHE_DIR%"

if not defined VICTORY_DISPLAY_MODE set "VICTORY_DISPLAY_MODE=1920x1080"
if not defined VICTORY_WINDOW_MAX set "VICTORY_WINDOW_MAX=1920x1080"
if not defined VICTORY_PROMPTS set "VICTORY_PROMPTS=keys"
if not defined VICTORY_LOG set "VICTORY_LOG=warn"

set "GAME=%VICTORY_GAME_DIR%\game_scarlett_master.exe"
if not exist "%GAME%" (
  echo.
  echo  No Project 6 files found.
  echo  Put your own copy in:  %VICTORY_GAME_DIR%
  echo  That folder must contain game_scarlett_master.exe
  echo  or set VICTORY_GAME_DIR to the folder that does.
  echo.
  pause
  exit /b 2
)

set "EXE=%ROOT%\engine\target\release\victory.exe"
if not exist "%EXE%" (
  echo.
  echo  The engine is not built yet.
  echo  Run build.cmd once ^(it needs Rust and the Visual Studio C++ tools^),
  echo  then start this launcher again.
  echo.
  pause
  exit /b 2
)

"%EXE%" run "%GAME%" --console series-s --execute
if errorlevel 1 pause
