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

rem Every step below also lands in logs\run.txt, so a start that went wrong
rem can be sent as one file instead of typed out from memory.
if not exist "%ROOT%\logs" mkdir "%ROOT%\logs" >nul 2>nul
call :note "started in %ROOT%"

set "BUILD_ONLY="
if /i "%~1"=="--build" set "BUILD_ONLY=1"

powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT%\launcher\launcher-banner.ps1" <nul 2>nul

rem ---- settings saved by the window (VonsI.exe) ---------------
rem  The window writes data\launcher.ini; whatever it set wins over the
rem  defaults below. This only fills in what is missing, so a preset like
rem  play-3gb.cmd, or a variable you set yourself, still wins over both.
if not exist "%ROOT%\data\launcher.ini" goto :no_window_settings
for /f "usebackq tokens=1,* delims==" %%A in ("%ROOT%\data\launcher.ini") do if not defined %%A set "%%A=%%B"
:no_window_settings

rem ---- folders, display mode and defaults --------------------
if not exist "%ROOT%\data" mkdir "%ROOT%\data" >nul 2>nul
if not exist "%ROOT%\cache" mkdir "%ROOT%\cache" >nul 2>nul
if not defined VICTORY_DATA_DIR set "VICTORY_DATA_DIR=%ROOT%\data"
if not defined VICTORY_CACHE_DIR set "VICTORY_CACHE_DIR=%ROOT%\cache"
if not defined VICTORY_DISPLAY_MODE set "VICTORY_DISPLAY_MODE=1920x1080"
if not defined VICTORY_WINDOW_MAX set "VICTORY_WINDOW_MAX=1920x1080"
if not defined VICTORY_PROMPTS set "VICTORY_PROMPTS=keys"
if not defined VICTORY_LOG set "VICTORY_LOG=warn"

rem ---- the light ---------------------------------------------
rem  The title traces rays for the light in shade and finds nothing here,
rem  so the engine puts an estimate of it back: 0.6 of it when nothing is
rem  set, which leaves a shadowed street close to black. The estimate is a
rem  mean of what is on screen, so a room's own walls, unlit, average to
rem  nothing: the estimate alone leaves a room with one bright window almost
rem  black. The pack asks for all of it, lets a share of the key (the sky and
rem  the sun the openings let in) reach the shade, and bounds the air's haze
rem  by 0.4x the light around (the brown veil at sunset). Too bright or too
rem  dim, put one of these in data\launcher.ini and start again:
rem    VICTORY_AMBIENT=1         all of the estimate (0.8 dimmer, 0 off)
rem    VICTORY_AMBIENT_FILL=0.30 the key the shade gets (0.55 brighter)
rem    VICTORY_AMBIENT_AIR=0.4   how thick the haze may be (0.8 hazier)
if not defined VICTORY_AMBIENT set "VICTORY_AMBIENT=1"
if not defined VICTORY_AMBIENT_FILL set "VICTORY_AMBIENT_FILL=0.30"
if not defined VICTORY_AMBIENT_AIR set "VICTORY_AMBIENT_AIR=0.4"

rem The engine is built for Visual Studio, so its binary lives under that
rem target folder; a plain host build would land in target\release.
set "EXE_MSVC=%ROOT%\engine\target\x86_64-pc-windows-msvc\release\victory.exe"
set "EXE_HOST=%ROOT%\engine\target\release\victory.exe"

if defined BUILD_ONLY goto :engine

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
call :note "game folder %VICTORY_GAME_DIR%"
rem ---- 2. the engine -----------------------------------------
rem  A new pack brings a new engine. The stamp below is written next to the
rem  binary the build leaves; a pack whose stamp is different (or missing)
rem  builds again, so an engine fix reaches an install that already has one
rem  without anyone deleting files by hand. Bump it whenever the engine's
rem  source changes in a way that matters to the picture.
:engine
rem  In the label's own block: --build jumps straight here. A word, not a
rem  sentence, so that the stamp reads back exactly.
set "ENGINE_REV=ambient-key-2"
set "STAMP=%ROOT%\engine\target\.engine-rev"
set "HAVE_REV="
if exist "%STAMP%" for /f "usebackq delims=" %%R in ("%STAMP%") do set "HAVE_REV=%%R"
if defined BUILD_ONLY goto :build
if not "%HAVE_REV%"=="%ENGINE_REV%" goto :build
if exist "%EXE_MSVC%" goto :exe_msvc
if exist "%EXE_HOST%" goto :exe_host
goto :build

:exe_msvc
set "EXE=%EXE_MSVC%"
goto :after_build

:exe_host
set "EXE=%EXE_HOST%"
goto :after_build

:build
call :note "the engine is not built, or is older than this version: building it now"
echo.
echo  The engine needs building for this version. Doing that now, once.
call :ensure_rust
if errorlevel 1 exit /b 1

echo.
echo  Building the engine. First time takes a few minutes;
echo  leave this window open and let it finish.
echo.
pushd "%ROOT%\engine"
cargo build --locked --release -p victory --target x86_64-pc-windows-msvc
if not errorlevel 1 goto :built_msvc
echo.
echo  The Visual Studio build did not work. Trying the plain Rust build.
cargo build --locked --release -p victory
if not errorlevel 1 goto :built_host
popd
goto :build_failed

:built_msvc
popd
>"%STAMP%" echo %ENGINE_REV%
set "EXE=%EXE_MSVC%"
goto :after_build

:built_host
popd
>"%STAMP%" echo %ENGINE_REV%
set "EXE=%EXE_HOST%"
goto :after_build

:build_failed
echo.
echo  The build failed. The reason is in the lines above.
echo  If it says dlltool.exe was not found, your Rust is the GNU variant and
echo  the engine has no linker for it: install the "Visual Studio Build Tools"
echo  with the "Desktop development with C++" workload, then run this again.
echo.
pause
exit /b 1

:after_build
call :note "engine %EXE%"
echo.
echo  Engine: %EXE%
if defined BUILD_ONLY exit /b 0

rem ---- 3. start the game -----------------------------------
:launch
call :note "starting %EXE%  -  %VICTORY_DISPLAY_MODE%  -  %VICTORY_CONTROLS%"
echo.
echo  Starting Project 6 ...
"%EXE%" run "%VICTORY_GAME_DIR%\game_scarlett_master.exe" --console series-s --execute
rem A title crash exits with a negative code (0xC0000005 and the like),
rem which `if errorlevel 1` does not catch, so compare the code instead.
set "CODE=%ERRORLEVEL%"
call :note "the engine stopped with code %CODE%"
if "%CODE%"=="0" exit /b 0
echo.
echo  The engine stopped with an error (code %CODE%).
call :crash_report
pause
exit /b 0

rem ---- crash report ---------------------------------------
:crash_report
set "CRASH="
for /d %%D in ("%VICTORY_DATA_DIR%\*") do if exist "%%~fD\crashes.log" set "CRASH=%%~fD\crashes.log"
if not defined CRASH goto :crash_none
if not exist "%ROOT%\logs" mkdir "%ROOT%\logs" >nul 2>nul
copy /y "%CRASH%" "%ROOT%\logs\crashes.log" >nul 2>nul
set "CRASH_COPY=%ROOT%\logs\crashes.log"
if not exist "%CRASH_COPY%" set "CRASH_COPY=%CRASH%"
call :note "crash log %CRASH_COPY%"
echo.
echo  What went wrong was written down here:
echo    %CRASH_COPY%
echo  Send that file together with your graphics card name.
exit /b 0

:crash_none
echo  Nothing was written down: the title ended before it could say why.
echo  The reason is in the lines above.
exit /b 0

rem ---- helpers ---------------------------------------------
rem One line per step, with the time, so the file reads like a story.
rem %~1 keeps a path with spaces in one piece.
:note
>>"%ROOT%\logs\run.txt" echo %DATE% %TIME%  %~1
exit /b 0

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
