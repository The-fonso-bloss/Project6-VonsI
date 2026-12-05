@echo off
rem A card with 3 GB of its own: keep 1 GB for render targets instead of the
rem 3 GB kept on bigger cards, cap the host copies of textures at 800 MB,
rem spend 85 % of the card's budget on them, and open a 1280x720 window.
rem VonsI.cmd only fills in what is missing, so what is set here wins.
set "VICTORY_CARD_ROOM_FOR_TARGETS_MB=1024"
set "VICTORY_TEXTURE_BUDGET_MB=800"
set "VICTORY_TEXTURE_ROOM_PERCENT=85"
set "VICTORY_DISPLAY_MODE=1280x720"
set "VICTORY_WINDOW_MAX=1280x720"
call "%~dp0VonsI.cmd" %*
