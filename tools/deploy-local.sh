#!/usr/bin/env bash
# Copies ONLY the files Space Engineers needs into the game's local Mods folder, so that
#   * the mod shows up in the in-game mod menu as a local mod, and
#   * publishing it from the game doesn't upload editor/build leftovers (.idea, .vs, bin, obj, .sln, .csproj ...).
#
# Usage: tools/deploy-local.sh [-n]            (-n = dry run, show what would change)
# Env:   SE_MODS_DIR  override the game's Mods folder
#        MOD_NAME     folder name inside Mods (default: CargoTeleporter)
set -euo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
mods="${SE_MODS_DIR:-$HOME/.steam/steam/steamapps/compatdata/244850/pfx/drive_c/users/steamuser/AppData/Roaming/SpaceEngineers/Mods}"
name="${MOD_NAME:-CargoTeleporter}"
dest="$mods/$name"

if [ ! -d "$mods" ]; then
  echo "Mods folder not found: $mods" >&2
  echo "Set SE_MODS_DIR to your Space Engineers 'Mods' folder." >&2
  exit 1
fi

dry=()
[ "${1:-}" = "-n" ] && dry=(--dry-run)

mkdir -p "$dest"
rsync -a --delete --prune-empty-dirs "${dry[@]}" --itemize-changes \
  --exclude='.idea/' --exclude='.vs/' --exclude='bin/' --exclude='obj/' \
  --exclude='*.sln' --exclude='*.csproj' --exclude='*.user' --exclude='*.DotSettings*' \
  "$repo/Data" "$repo/metadata.mod" "$repo/modinfo.sbmi" "$repo/thumb.jpg" "$dest/"

echo "Deployed to: $dest"
