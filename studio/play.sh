#!/usr/bin/env bash
# The studio: the dev copy on the desktop with the menu for making videos (F2). Its own saves, no Steam.
# Usage: play.sh [--window]     Videos go to $STUDIO_VIDEOS (default: silksong-studio in your folder for videos).
set -eu
. "$(dirname "$(readlink -f "${BASH_SOURCE[0]}")")/../tools/env.sh"
unset SSSS_BOX # no test harness: it mutes the game
export STUDIO_VIDEOS=${STUDIO_VIDEOS:-$(xdg-user-dir VIDEOS 2>/dev/null || echo "$HOME/Videos")/silksong-studio}
size=(-screen-fullscreen 1 -screen-width 1920 -screen-height 1080)
[ "${1:-}" != --window ] || { size=(-screen-fullscreen 0 -screen-width 1600 -screen-height 900); shift; }
S=$DEV/studio; mkdir -p "$S/home" "$STUDIO_VIDEOS"
# The graphics card compresses the video if it can, otherwise the processor does.
export STUDIO_ENCODER=x264
ffmpeg -v quiet -vaapi_device /dev/dri/renderD128 -f lavfi -i color=s=1920x1080 -frames:v 1 -vf format=nv12,hwupload -c:v h264_vaapi -qp 18 -f null - && STUDIO_ENCODER=vaapi
export SPLITSCREEN_STUDIO=1 HOME=$S/home XDG_CONFIG_HOME=$S/home/.config XDG_DATA_HOME=$S/home/.local/share XDG_CACHE_HOME=$S/home/.cache
export SDL_GAMECONTROLLER_IGNORE_DEVICES=0x28de/0x11ff # Steam's virtual copies of controllers
# Without the network the system doesn't tell the game about controllers that are plugged in later. This way it watches /dev/input itself.
export SDL_JOYSTICK_DISABLE_UDEV=1
unset SteamClientLaunch
cd "$DEV/game"
export DOORSTOP_ENABLED=1 DOORSTOP_TARGET_ASSEMBLY="$DEV/game/BepInEx/core/BepInEx.Preloader.dll"
# The game allows one copy at a time: it locks unity.lock in its folder. The studio gets a lock file of its own there, and its own
# /tmp, processes and network. The desktop's display, sound and controllers stay reachable (their sockets are files, bound in again).
touch "$S/unity.lock"; x=(--bind "$S/unity.lock" "$DEV/game/unity.lock"); [ ! -d /tmp/.X11-unix ] || x+=(--bind /tmp/.X11-unix /tmp/.X11-unix)
LD_PRELOAD="$DEV/game/libdoorstop.so" exec bwrap --dev-bind / / --unshare-pid --proc /proc --unshare-net --tmpfs /tmp --tmpfs /dev/shm "${x[@]}" -- \
  "./$EXE" "${size[@]}" -logFile "$S/player.log" --ss-players 2 --ss-load last "$@"
