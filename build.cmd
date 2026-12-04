@echo off
rem Builds the engine once. Needs Rust (https://rustup.rs) and the Visual Studio
rem "Desktop development with C++" tools, which provide the MSVC linker.
setlocal EnableExtensions
where cargo >nul 2>nul
if errorlevel 1 (
  echo.
  echo  Rust was not found. Install it from https://rustup.rs and run this again.
  echo.
  pause
  exit /b 1
)
cd /d "%~dp0engine"
cargo build --locked --release -p victory
if errorlevel 1 (
  echo.
  echo  Build failed. Read the errors above.
  echo.
  pause
  exit /b 1
)
echo.
echo  Built engine\target\release\victory.exe
echo  Now start launcher\VonsI.cmd
echo.
pause
