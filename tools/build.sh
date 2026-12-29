#!/usr/bin/env bash
# Builds the mod and the harness and puts them into the dev copy. CONFIG=Debug: with the debug menu (F1).
set -eu
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd); . "$HERE/env.sh"
for p in "$@"; do
  "$DOTNET_ROOT/dotnet" build "$HERE/../$p" -c "${CONFIG:-Release}" -o "$HERE/../$p/bin" -v q --nologo -clp:NoSummary
  mkdir -p "$DEV/game/BepInEx/plugins"
  [ -n "${NO_COPY:-}" ] || cp "$HERE/../$p"/bin/SplitScreen*.dll "$DEV/game/BepInEx/plugins/" # NO_COPY: the test game is running
done
