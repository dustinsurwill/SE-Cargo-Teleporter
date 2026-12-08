#!/usr/bin/env bash
# Copies ONLY the files Space Engineers needs into the game's local Mods folder, so that
#   * the mod shows up in the in-game mod menu as a local mod, and
#   * publishing it from the game doesn't upload editor/build leftovers (.idea, .vs, bin, obj, .sln, .csproj ...).
#
# Usage: tools/deploy-local.sh [-n]            (-n = dry run, show what would change)
# Env:   SE_MODS_DIR  override the game's Mods folder (default: auto-detected, see detect_mods_dir)
#        MOD_NAME     folder name inside Mods (default: CargoTeleporter)
set -euo pipefail

repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
# Where the game keeps its data depends on how it is launched: natively on Linux (e.g. through Pulsar)
# it uses ~/.config/SpaceEngineers, under Proton it uses a Windows-style AppData folder in the Steam prefix.
# Use the one whose game log is newest, i.e. the one the game was last started with.
detect_mods_dir() {
  local candidates=(
    "$HOME/.config/SpaceEngineers"
    "$HOME/.steam/steam/steamapps/compatdata/244850/pfx/drive_c/users/steamuser/AppData/Roaming/SpaceEngineers"
    "$HOME/.local/share/Steam/steamapps/compatdata/244850/pfx/drive_c/users/steamuser/AppData/Roaming/SpaceEngineers"
  )
  local best="" best_time=0 dir newest t
  for dir in "${candidates[@]}"; do
    [ -d "$dir/Mods" ] || continue
    newest=$(ls -t "$dir"/SpaceEngineers_*.log 2>/dev/null | head -1 || true)
    t=0
    [ -n "$newest" ] && t=$(stat -c %Y "$newest")
    if [ -z "$best" ] || [ "$t" -gt "$best_time" ]; then best="$dir/Mods"; best_time=$t; fi
  done
  echo "$best"
}

mods="${SE_MODS_DIR:-$(detect_mods_dir)}"
name="${MOD_NAME:-CargoTeleporter}"
dest="$mods/$name"

if [ -z "$mods" ] || [ ! -d "$mods" ]; then
  echo "Could not find the Space Engineers Mods folder (tried: ${mods:-none found})." >&2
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
