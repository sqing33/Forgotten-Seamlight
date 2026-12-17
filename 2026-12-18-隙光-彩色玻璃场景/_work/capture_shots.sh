#!/usr/bin/env bash
set -uo pipefail
ROOT="/c/Codes/roguelike-game/.worktrees/feat-auto-20261218-9eddcc6b"
OUT="$ROOT/2026-12-18-隙光-彩色玻璃场景"
EXE="$ROOT/game/Build/Win64/Shards.exe"
UNITY="/c/Program Files/Unity/Hub/Editor/6000.7.0f1/Editor/Unity.exe"
LOGS="$OUT/_work/logs"
mkdir -p "$LOGS" "$OUT/实拍/放大前" "$OUT/实拍/放大后"
IDS=(
  "glass.ots.combat.rose-nave:ots-rose-nave"
  "glass.ots.combat.triforium:ots-triforium"
  "glass.fp.combat.choir:fp-choir"
  "glass.fp.combat.lantern:fp-lantern"
  "glass.td2d.combat.lattice:td2d-lattice"
  "glass.td2d.combat.fountain:td2d-fountain"
)
overview() {
  local label="$1" scale="$2" id="$3"
  local dir="$OUT/实拍/$label"
  mkdir -p "$dir"
  rm -f "$dir/room-$id-seed7.png"
  "$UNITY" -batchmode -projectPath "$(cygpath -w "$ROOT/game")" \
    -logFile "$(cygpath -w "$LOGS/overview-$label-$id.log")" \
    -executeMethod Shards.Editor.Screenshots.ScreenshotBatch.Run \
    -shardsScreenshot "room-$id" -shardsSeed 7 -shardsRoomScale "$scale" \
    -shardsScreenshotDir "$(cygpath -w "$dir")"
  local code=$?
  if [ -f "$dir/room-$id-seed7.png" ]; then echo "OK overview $label $id code=$code"; else echo "MISS overview $label $id code=$code"; fi
}
trial() {
  local label="$1" scale="$2" id="$3" short="$4"
  local dir="$OUT/实拍/$label/$short"
  mkdir -p "$dir"
  rm -f "$dir/01-lightpath.png" "$dir/02-mirror-turned.png" "$dir/03-entry.png" "$dir/04-restored.png"
  "$EXE" -shardsStainedGlass -shardsStainedGlassLayout "$id" -shardsSeed 7 -shardsRoomScale "$scale" \
    -shardsStainedGlassShots "$(cygpath -w "$dir")" -screen-fullscreen 0 -screen-width 1600 -screen-height 900 \
    -logFile "$(cygpath -w "$LOGS/trial-$label-$short.log")"
  local code=$?
  if [ -f "$dir/01-lightpath.png" ]; then echo "OK trial $label $short code=$code"; else echo "MISS trial $label $short code=$code"; fi
}
case "${1:-all}" in
  overview)
    for spec in "${IDS[@]}"; do id="${spec%%:*}"; overview 放大前 1 "$id"; overview 放大后 5 "$id"; done ;;
  trial)
    for spec in "${IDS[@]}"; do
      id="${spec%%:*}"; short="${spec##*:}"
      trial 放大前 1 "$id" "$short"
      trial 放大后 5 "$id" "$short"
    done ;;
  all)
    for spec in "${IDS[@]}"; do id="${spec%%:*}"; overview 放大前 1 "$id"; overview 放大后 5 "$id"; done
    for spec in "${IDS[@]}"; do
      id="${spec%%:*}"; short="${spec##*:}"
      trial 放大前 1 "$id" "$short"
      trial 放大后 5 "$id" "$short"
    done ;;
esac
echo CAPTURE_DONE
