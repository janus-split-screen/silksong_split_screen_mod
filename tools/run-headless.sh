#!/usr/bin/env bash
# Runs the dev copy with the test harness in a virtual, invisible KWin session. It has its own
# runtime directory, home, saves, D-Bus and no sound or network, and it sees no input devices at all:
# neither real controllers nor virtual ones that belong to other projects.
set -eu
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); . "$HERE/env.sh"
RUN=$(mktemp -d /tmp/ssss-run.XXXXXX); chmod 700 "$RUN"
rm -rf -- "$SSSS_BOX"; mkdir -p "$SSSS_BOX" "$DEV/snippets"
trap '[ -n "${PID:-}" ] && kill "$PID" 2>/dev/null; rm -rf -- "$RUN"' EXIT; trap 'exit 143' TERM INT
export HOME=$DEV/home XDG_RUNTIME_DIR=$RUN XDG_CONFIG_HOME=$DEV/home/.config XDG_DATA_HOME=$DEV/home/.local/share XDG_CACHE_HOME=$DEV/home/.cache
mkdir -p "$XDG_CONFIG_HOME" "$XDG_DATA_HOME" "$XDG_CACHE_HOME"
unset DISPLAY WAYLAND_DISPLAY DBUS_SESSION_BUS_ADDRESS XAUTHORITY SESSION_MANAGER SteamClientLaunch
export PULSE_SERVER=unix:/nonexistent ALSA_CONFIG_PATH=$DEV/silent-asound.conf
printf 'pcm.!default { type null }\nctl.!default { type null }\n' > "$ALSA_CONFIG_PATH"
cat > "$RUN/game.sh" <<EOF
#!/usr/bin/env bash
cd "$DEV/game" || exit 1
export DOORSTOP_ENABLED=1 DOORSTOP_TARGET_ASSEMBLY="$DEV/game/BepInEx/core/BepInEx.Preloader.dll" LD_PRELOAD="$DEV/game/libdoorstop.so"
"./$EXE" -screen-fullscreen 0 -screen-width ${W:-1280} -screen-height ${H:-720} -logFile "$DEV/player.log" ${GAME_ARGS:-}; echo "game ended with \$?"
EOF
chmod +x "$RUN/game.sh"
# A /tmp of its own, so X display numbers and lock files can't collide with the desktop's.
hide=(--tmpfs /dev/input --tmpfs /run/udev --perms 1777 --tmpfs /tmp --perms 1777 --dir /tmp/.X11-unix --bind "$RUN" "$RUN")
for d in /dev/uinput /dev/hidraw*; do [ -e "$d" ] && hide+=(--dev-bind /dev/null "$d"); done
ulimit -c 0
# Its own PID namespace, so that stopping bwrap stops everything that was started in it, and nothing else.
# No network either, so that the running Steam, with the real profile and achievements, isn't there for it.
bwrap --dev-bind / / --proc /proc --unshare-pid --unshare-net --tmpfs /dev/shm "${hide[@]}" --die-with-parent -- \
  dbus-run-session --config-file="$HERE/dbus-empty.conf" -- kwin_wayland --virtual --xwayland --no-lockscreen --no-global-shortcuts \
  --width 1920 --height 1080 --socket ssss-test --exit-with-session "$RUN/game.sh" &
PID=$!
wait "$PID"
