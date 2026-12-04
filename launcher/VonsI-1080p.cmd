@echo off
rem 1920x1080: sets the mode, then VonsI.cmd keeps it.
set "VICTORY_DISPLAY_MODE=1920x1080"
set "VICTORY_WINDOW_MAX=1920x1080"
call "%~dp0VonsI.cmd" %*
