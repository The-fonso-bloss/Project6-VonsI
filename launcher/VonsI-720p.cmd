@echo off
rem 1280x720: sets the mode, then VonsI.cmd keeps it.
set "VICTORY_DISPLAY_MODE=1280x720"
set "VICTORY_WINDOW_MAX=1280x720"
call "%~dp0VonsI.cmd" %*
