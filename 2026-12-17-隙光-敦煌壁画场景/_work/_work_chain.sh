#!/usr/bin/env bash
set -e
ROOT="C:/Codes/roguelike-game/.worktrees/feat-auto-20261217-4b82b956"
cd "$ROOT"
pwsh -NoProfile -File tools/unity.ps1 compile 2>&1 | tail -3
"/c/Program Files/Unity/Hub/Editor/6000.7.0f1/Editor/Unity.exe" -batchmode -projectPath "C:\\Codes\\roguelike-game\\.worktrees\\feat-auto-20261217-4b82b956\\game" -logFile "C:\\Codes\\roguelike-game\\.worktrees\\feat-auto-20261217-4b82b956\\artifacts\\unity\\playmode23.log" -runTests -testPlatform PlayMode -testResults "C:\\Codes\\roguelike-game\\.worktrees\\feat-auto-20261217-4b82b956\\artifacts\\unity\\playmode-results.xml" -testFilter Dunhuang -assemblyNames Shards.Tests 2>&1 | tail -2
for s in niche-court ribbon-corridor cloud-terrace niche-court.cloudseats ribbon-corridor.cloudseats cloud-terrace.cloudseats; do
  pwsh -NoProfile -File tools/unity.ps1 screenshot -Shot "dunhuang.$s" -Seed 7 2>&1 | tail -1
done
cp "$ROOT/artifacts/unity/playmode-results.xml" "$ROOT/2026-12-17-隙光-敦煌壁画场景/验证/playmode-results-dunhuang-13of13.xml"
cp "$ROOT/artifacts/screenshots/dunhuang.niche-court-seed7.png" "$ROOT/artifacts/screenshots/dunhuang.ribbon-corridor-seed7.png" "$ROOT/artifacts/screenshots/dunhuang.cloud-terrace-seed7.png" "$ROOT/artifacts/screenshots/dunhuang.niche-court.cloudseats-seed7.png" "$ROOT/artifacts/screenshots/dunhuang.ribbon-corridor.cloudseats-seed7.png" "$ROOT/artifacts/screenshots/dunhuang.cloud-terrace.cloudseats-seed7.png" "$ROOT/2026-12-17-隙光-敦煌壁画场景/实拍/"
pwsh -NoProfile -File "$ROOT/2026-12-17-隙光-敦煌壁画场景/_work/luma-run.ps1" > "$ROOT/2026-12-17-隙光-敦煌壁画场景/_work/luma.txt" 2>&1
grep -o 'start-time="[^"]*"' "$ROOT/2026-12-17-隙光-敦煌壁画场景/验证/playmode-results-dunhuang-13of13.xml" | head -1
echo "CASES=$(grep -c '<test-case' "$ROOT/2026-12-17-隙光-敦煌壁画场景/验证/playmode-results-dunhuang-13of13.xml") FAILED=$(grep -c 'result=\"Failed\"' "$ROOT/2026-12-17-隙光-敦煌壁画场景/验证/playmode-results-dunhuang-13of13.xml")"
cat "$ROOT/2026-12-17-隙光-敦煌壁画场景/_work/luma.txt"
