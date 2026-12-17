#!/usr/bin/env bash
set -uo pipefail
ROOT="/c/Codes/roguelike-game/.worktrees/feat-auto-20261217-0d6e75ef"
SCENE="$ROOT/2026-12-17-隙光-折纸世界"
UNITY="/c/Program Files/Unity/Hub/Editor/6000.7.0f1/Editor/Unity.exe"
LOGDIR="$SCENE/_work/shot-logs"
mkdir -p "$LOGDIR" "$SCENE/实拍/放大前" "$SCENE/实拍/放大后"
shot() {
  local id="$1" out="$2" extra="${3:-}"
  local tag="${extra// /_}"
  local log="$LOGDIR/${id}-$(basename "$out")${tag}.log"
  rm -f "$out/$id-seed7.png"
  if [ -n "$extra" ]; then
    "$UNITY" -batchmode -projectPath "$(cygpath -w "$ROOT/game")" -logFile "$(cygpath -w "$log")" \
      -executeMethod Shards.Editor.Screenshots.ScreenshotBatch.Run \
      -shardsScreenshot "$id" -shardsSeed 7 -shardsScreenshotDir "$(cygpath -w "$out")" $extra
  else
    "$UNITY" -batchmode -projectPath "$(cygpath -w "$ROOT/game")" -logFile "$(cygpath -w "$log")" \
      -executeMethod Shards.Editor.Screenshots.ScreenshotBatch.Run \
      -shardsScreenshot "$id" -shardsSeed 7 -shardsScreenshotDir "$(cygpath -w "$out")"
  fi
  local code=$?
  if [ -f "$out/$id-seed7.png" ]; then echo "OK code=$code $id -> $out"; else echo "MISS code=$code $id out=$out (log $log)"; grep -E 'Exception|error|失败|Error' "$log" | grep -v 'Shader error|Licensing' | tail -5; fi
}
