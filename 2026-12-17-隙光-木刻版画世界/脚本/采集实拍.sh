#!/usr/bin/env bash
# 木刻版画三张战斗房独立包实拍:放大后(×5,默认)与放大前(×1,-shardsRoomScale 1)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
EXE="$ROOT/game/Build/Win64/Shards.exe"
DELIVER="$ROOT/2026-12-17-隙光-木刻版画世界"
LOGS="$DELIVER/_work/shot-logs"
mkdir -p "$LOGS" "$DELIVER/实拍/放大后" "$DELIVER/实拍/放大前"
for id in woodcut.ots.combat.clearing woodcut.ots.combat.creek woodcut.ots.combat.barn; do
  "$EXE" -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 \
    -logFile "$LOGS/$id-放大后.log" \
    -shardsWoodcut "$id" -shardsWoodcutShot "$DELIVER/实拍/放大后"
  "$EXE" -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 \
    -logFile "$LOGS/$id-放大前.log" \
    -shardsRoomScale 1 -shardsWoodcut "$id" -shardsWoodcutShot "$DELIVER/实拍/放大前"
done
