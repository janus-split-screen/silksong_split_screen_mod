#!/usr/bin/env bash
# Plays the dev copy on the normal desktop, without the test harness. It has its own home and saves, separate from the
# real game and from the tests. SDL_* hides Steam's virtual copies of controllers, so one controller doesn't count as two.
set -eu
. "$(dirname "${BASH_SOURCE[0]}")/env.sh"
unset SSSS_BOX
export XDG_CONFIG_HOME=$DEV/play SDL_GAMECONTROLLER_IGNORE_DEVICES=0x28de/0x11ff
mkdir -p "$XDG_CONFIG_HOME"
cd "$DEV/game"
export DOORSTOP_ENABLED=1 DOORSTOP_TARGET_ASSEMBLY="$DEV/game/BepInEx/core/BepInEx.Preloader.dll"
LD_PRELOAD="$DEV/game/libdoorstop.so" exec "./$EXE" "$@"
