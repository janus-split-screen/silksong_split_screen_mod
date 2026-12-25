#!/usr/bin/env bash
# Runs the Janus handler in janus/ in a real Janus session on an invisible screen: no sound, network, real controllers or real saves.
# The controllers are virtual ones made like Janus makes them (/dev/uinput). The desktop can see them too, so the tests only move
# their sticks a little, less than any dead zone; buttons come from the harness inside the game.
# The Steam libraries are read-only, but for the runtimes, which lock their own files at every start.
# Usage: PLAYERS=Ann,Bo [OPTIONS="key=value;..."] [STACKED=1] [SPARES=2] [PLAIN=1] janus-session.sh     PLAIN=1: without the harness.
# The player OWNER is the Steam account's own profile. SPARES: controllers for players who may join later.
# Lines in $DEV/janus-command: "stick PLAYER X" (-1 to 1), "stop". Snippets: IN_JANUS=1 snippet.sh.
set -eu
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); . "$HERE/env.sh"
export JANUS=${JANUS:-$HOME/.local/opt/janus} PLAYERS=${PLAYERS:-Ann,Bo} PYTHONDONTWRITEBYTECODE=1 HERE DEV
STEAM=$(readlink -f "$HOME/.local/share/Steam"); 
RUN=$(mktemp -d /tmp/ssss-run.XXXXXX); chmod 700 "$RUN"; export COMMAND=$DEV/janus-command; rm -f "$COMMAND"
trap 'for p in ${PADS:-} ${PID:-}; do kill "$p" 2>/dev/null || true; done; rm -rf -- "$RUN"' EXIT; trap 'exit 143' TERM INT
H=$DEV/janus-home; mkdir -p "$H/.local/share" "$H/.config/janus/games"; ln -sfn "$STEAM" "$H/.local/share/Steam"
# The runtime wants Steam's client library, but there is no running Steam to be found (no pipe, no pid).
mkdir -p "$H/.steam"; ln -sfn "$STEAM" "$H/.steam/steam"; ln -sfn "$STEAM" "$H/.steam/root"; ln -sfn "$STEAM/linux64" "$H/.steam/sdk64"; ln -sfn "$STEAM/linux32" "$H/.steam/sdk32"
G=$H/.config/janus/games/hk-silksong-split-screen; rm -rf -- "$G"; cp -r "$HERE/../janus/hk-silksong-split-screen" "$G"
# No network in here: the handler falls back to what it has downloaded before, which is the build in the dev copy.
M=$H/.local/share/janus/mods/1030300/split-screen; rm -rf -- "$M"; mkdir -p "$M"
cp "$DEV/game/BepInEx/plugins/SplitScreen.dll" "$M/"; echo dev > "$M/current.txt"
cp "$DEV/BepInEx_linux_x64_5.4.23.6.zip" "$M/BepInEx-5.4.23.6.zip"
if [ -z "${PLAIN:-}" ]; then # the harness goes into the copy of the loader's archive
  T=$(mktemp -d "$DEV/pack.XXXXXX"); mkdir -p "$T/BepInEx/plugins"; cp "$DEV/game/BepInEx/plugins/SplitScreenHarness.dll" "$T/BepInEx/plugins/"
  (cd "$T" && zip -qr "$M/BepInEx-5.4.23.6.zip" BepInEx); rm -rf -- "$T"
  export SSSS_REAL=1 SSSS_BOX=$DEV/janus-box; rm -rf -- "$SSSS_BOX"; mkdir -p "$SSSS_BOX"
else unset SSSS_BOX; fi
python3 "$HERE/janus_pads.py" "$RUN/pads" "$(($(tr -dc , <<< "$PLAYERS" | wc -c) + 1 + ${SPARES:-0}))" & PADS=$!
for _ in $(seq 50); do [ -s "$RUN/pads" ] && break; sleep 0.1; done
export NODES=$(cat "$RUN/pads")
export HOME=$H XDG_RUNTIME_DIR=$RUN XDG_CONFIG_HOME=$H/.config XDG_DATA_HOME=$H/.local/share XDG_CACHE_HOME=$H/.cache RUN
unset DISPLAY WAYLAND_DISPLAY DBUS_SESSION_BUS_ADDRESS XAUTHORITY SESSION_MANAGER SteamClientLaunch
export PULSE_SERVER=unix:/nonexistent ALSA_CONFIG_PATH=$DEV/silent-asound.conf PRESSURE_VESSEL_FILESYSTEMS_RW=$DEV
hide=(--tmpfs /dev/input --perms 1777 --tmpfs /tmp --perms 1777 --dir /tmp/.X11-unix --bind "$RUN" "$RUN")
for n in $NODES; do hide+=(--dev-bind "${n#*=}" "${n#*=}"); done
for d in /dev/uinput /dev/hidraw*; do [ -e "$d" ] && hide+=(--dev-bind /dev/null "$d"); done
hide+=(--ro-bind "$STEAM" "$STEAM"); for r in "$STEAM"/steamapps/common/SteamLinuxRuntime*; do [ -d "$r" ] && hide+=(--bind "$r" "$r"); done
ulimit -c 0
bwrap --dev-bind / / --proc /proc --unshare-pid --unshare-net "${hide[@]}" --die-with-parent -- \
  dbus-run-session --config-file="$HERE/dbus-empty.conf" -- kwin_wayland --virtual --xwayland --no-lockscreen --no-global-shortcuts \
  --width 1920 --height 1080 --socket ssss-janus --exit-with-session "python3 $HERE/janus_session.py" &
PID=$!
wait "$PID"