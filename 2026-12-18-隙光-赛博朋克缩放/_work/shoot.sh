#!/usr/bin/env bash
set -uo pipefail
ROOT="/c/Codes/roguelike-game/.worktrees/feat-auto-20261218-5fee4527"
SCENE="$ROOT/2026-12-18-隙光-赛博朋克缩放"
UNITY="/c/Program Files/Unity/Hub/Editor/6000.7.0f1/Editor/Unity.exe"
LOGDIR="$SCENE/_work/shot-logs"
mkdir -p "$LOGDIR" "$SCENE/实拍/放大前" "$SCENE/实拍/放大后"

wait_load() {
  for i in $(seq 1 20); do
    local out c f
    out=$(powershell -NoProfile -File "$SCENE/_work/check-load.ps1" | tr -d '\r')
    c=${out%% *}
    f=${out#* }
    if [ "$c" -le 2 ] && awk "BEGIN{exit !($f>=2.5)}"; then return 0; fi
    echo "wait load: unity=$c free=${f}G"
    sleep 15
  done
  echo "LOAD_TOO_HIGH skip"
  return 1
}

shot() {
  local id="$1" out="$2" mode="${3:-after}"
  wait_load || return 1
  local tag
  tag=$(basename "$out")
  [ "$mode" = before ] && tag="${tag}-scale1"
  local log="$LOGDIR/${tag}-${id//./_}.log"
  rm -f "$out/$id-seed7.png"
  local args=(-batchmode -projectPath "$(cygpath -w "$ROOT/game")" -logFile "$(cygpath -w "$log")" -executeMethod Shards.Editor.Screenshots.ScreenshotBatch.Run -shardsScreenshot "$id" -shardsSeed 7 -shardsScreenshotDir "$(cygpath -w "$out")")
  if [ "$mode" = before ]; then args+=(-shardsRoomScale 1); fi
  "$UNITY" "${args[@]}" >/dev/null 2>&1
  local code=$?
  if [ -f "$out/$id-seed7.png" ]; then
    echo "OK code=$code $tag $id $(grep -o 'distinctColors=[0-9]*' "$log" | tail -1)"
  else
    echo "MISS code=$code $tag $id log=$log"
    grep -E 'Exception|error|失败|Error' "$log" | grep -v 'Shader error|Licensing' | tail -5
    return 1
  fi
}
