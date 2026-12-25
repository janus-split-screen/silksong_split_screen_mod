# Shared by the other scripts.
# Paths of your own computer go into local.env beside this file (not in the repository).
[ ! -f "$(dirname "${BASH_SOURCE[0]}")/local.env" ] || . "$(dirname "${BASH_SOURCE[0]}")/local.env"
DEV=${SS_DEV:-$HOME/.local/share/ss_dev}
export SSSS_BOX=${SSSS_BOX:-$DEV/box}
EXE="Hollow Knight Silksong"
export DOTNET_ROOT=${DOTNET_ROOT:-$HOME/.dotnet} DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
# No Steam in the dev copy: it must not touch the real profile, achievements or cloud saves.
unset SteamAppId SteamGameId SteamAppUser
