#!/usr/bin/env bash
# 面积 ×25 原型 1080p 指标与实拍采集（需先 pwsh tools/unity.ps1 build）
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
EXE="$ROOT/game/Build/Win64/Shards.exe"
BASE="$ROOT/2026-12-17-隙光-面积25原型/_work/replay"
mkdir -p "$BASE"
run() {
  local mode="$1" enemies="$2" scale="$3" out="$BASE/run-$1-e$2"
  mkdir -p "$out"
  local args=()
  if [ "$scale" = "1" ]; then args+=("-shardsRoomScale" "1"); fi
  "$EXE" -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 \
    -logFile "$out/player.log" -shardsRoomScalePrototype "$out" \
    -shardsRoomScaleEnemies "$enemies" "${args[@]}"
  grep '\[Shards\]\[RoomScale\] report' "$out/player.log"
}
run before 21 1
run after 21 5
run before 60 1
run after 48 5
run after 60 5
