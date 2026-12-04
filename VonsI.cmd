@echo off
rem ============================================================
rem  VonsI - one file that does everything.
rem  Double-click it: it asks for your game folder once, builds
rem  the engine the first time (installing Rust if it has to),
rem  then starts Project 6.
rem ============================================================
title VonsI
setlocal EnableExtensions
set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
cd /d "%ROOT%"
if errorlevel 1 (
  echo  Cannot open: %ROOT%
  pause
  exit /b 1
)

powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT%\launcher\launcher-banner.ps1" <nul 2>nul

rem ---- folders, display mode and defaults --------------------
if not exist "%ROOT%\data" mkdir "%ROOT%\data" >nul 2>nul
if not exist "%ROOT%\cache" mkdir "%ROOT%\cache" >nul 2>nul
if not defined VICTORY_DATA_DIR set "VICTORY_DATA_DIR=%ROOT%\data"
if not defined VICTORY_CACHE_DIR set "VICTORY_CACHE_DIR=%ROOT%\cache"
if not defined VICTORY_DISPLAY_MODE set "VICTORY_DISPLAY_MODE=1920x1080"
if not defined VICTORY_WINDOW_MAX set "VICTORY_WINDOW_MAX=1920x1080"
if not defined VICTORY_PROMPTS set "VICTORY_PROMPTS=keys"
if not defined VICTORY_LOG set "VICTORY_LOG=warn"

rem ---- 1. where is the game? --------------------------------
if not defined VICTORY_GAME_DIR goto :try_saved
if exist "%VICTORY_GAME_DIR%\game_scarlett_master.exe" goto :game_ready

:try_saved
set "SAVED="
if not exist "%ROOT%\data\game-dir.txt" goto :try_here
for /f "usebackq delims=" %%L in ("%ROOT%\data\game-dir.txt") do set "SAVED=%%L"
if not defined SAVED goto :try_here
if not exist "%SAVED%\game_scarlett_master.exe" goto :try_here
set "VICTORY_GAME_DIR=%SAVED%"
goto :game_ready

:try_here
if not exist "%ROOT%\game\game_scarlett_master.exe" goto :ask_game
set "VICTORY_GAME_DIR=%ROOT%\game"
goto :game_ready

:ask_game
set /a TRIES+=1
if %TRIES% GTR 3 goto :ask_give_up
echo.
echo  I need your own Project 6 folder, once.
echo  It is the folder that contains game_scarlett_master.exe
echo.
echo  Tip: you can drag the folder into this window instead of typing.
echo.
set "GAMEDIR="
set /p "GAMEDIR=  Folder: "
if defined GAMEDIR goto :check_folder
echo  Nothing was typed.
goto :ask_game

:check_folder
set "GAMEDIR=%GAMEDIR:"=%"
if "%GAMEDIR:~-1%"=="\" set "GAMEDIR=%GAMEDIR:~0,-1%"
if exist "%GAMEDIR%\game_scarlett_master.exe" goto :save_game
echo.
echo  game_scarlett_master.exe is not in that folder.
goto :ask_game

:save_game
set "VICTORY_GAME_DIR=%GAMEDIR%"
>"%ROOT%\data\game-dir.txt" echo %GAMEDIR%
echo  Saved. I will not ask again.
goto :game_ready

:ask_give_up
echo.
echo  I could not find the game, so there is nothing to start.
echo  Either put your own copy in the "game" folder next to this file
echo  (so that game\game_scarlett_master.exe exists), or set the
echo  VICTORY_GAME_DIR variable to the folder that holds the game exe.
echo  Then run this file again.
echo.
pause
exit /b 2

:game_ready
rem ---- 2. build the engine once -----------------------------
set "EXE=%ROOT%\engine\target\release\victory.exe"
if exist "%EXE%" goto :launch

echo.
echo  The engine is not built yet. Doing that now, once.
call :ensure_rust
if errorlevel 1 exit /b 1

echo.
echo  Building the engine. First time takes a few minutes;
echo  leave this window open and let it finish.
echo.
pushd "%ROOT%\engine"
cargo build --locked --release -p victory
if errorlevel 1 goto :build_failed
popd
echo.
echo  Build finished.
goto :launch

:build_failed
popd
echo.
echo  The build failed. The reason is in the lines above.
echo  If it mentions the linker or link.exe, install the
echo  "Visual Studio Build Tools" with the "Desktop development with C++"
echo  workload, then run this file again.
echo.
pause
exit /b 1

rem ---- 3. start the game -----------------------------------
:launch
echo.
echo  Starting Project 6 ...
"%EXE%" run "%VICTORY_GAME_DIR%\game_scarlett_master.exe" --console series-s --execute
if errorlevel 1 (
  echo.
  echo  The engine stopped with an error. Read the lines above.
  pause
)
exit /b 0

rem ---- helpers ---------------------------------------------
:ensure_rust
where cargo >nul 2>nul
if not errorlevel 1 exit /b 0
if exist "%USERPROFILE%\.cargo\bin\cargo.exe" goto :rust_in_profile
echo.
echo  Rust has to be installed once to build the engine.
echo  It is free, installs for your user only, no admin password.
echo.
choice /c YN /n /m "  Install Rust now? [Y = yes, N = no] "
if errorlevel 2 goto :no_rust
call :install_rust
if not exist "%USERPROFILE%\.cargo\bin\cargo.exe" goto :no_rust
:rust_in_profile
set "PATH=%PATH%;%USERPROFILE%\.cargo\bin"
exit /b 0

:no_rust
echo.
echo  Without Rust the engine cannot be built. Install it from
echo  https://rustup.rs and run this file again.
echo.
pause
exit /b 1

:install_rust
echo.
echo  Downloading the Rust installer ...
powershell -NoProfile -ExecutionPolicy Bypass -Command "try { Invoke-WebRequest -UseBasicParsing 'https://static.rust-lang.org/rustup/dist/x86_64-pc-windows-msvc/rustup-init.exe' -OutFile $env:TEMP\rustup-init.exe } catch { exit 1 }"
if errorlevel 1 goto :install_failed
echo.
echo  Installing Rust. This downloads a few hundred MB and takes a while.
"%TEMP%\rustup-init.exe" -y --profile minimal --default-toolchain stable
if errorlevel 1 goto :install_failed
exit /b 0

:install_failed
echo.
echo  The Rust install did not finish. You can install it by hand from
echo  https://rustup.rs and then run this file again.
exit /b 1
