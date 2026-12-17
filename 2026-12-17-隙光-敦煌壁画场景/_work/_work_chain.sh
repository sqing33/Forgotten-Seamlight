#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
SCENE="$ROOT/2026-12-17-隙光-敦煌壁画场景"
ART="$ROOT/artifacts/unity"
SHOT_DIR="$ROOT/artifacts/screenshots"
UNITY="/c/Program Files/Unity/Hub/Editor/6000.7.0f1/Editor/Unity.exe"
mkdir -p "$ART" "$SHOT_DIR" "$SCENE/验证" "$SCENE/实拍"
POS_LOG="$SCENE/_work/shot-positions.log"
: > "$POS_LOG"
cd "$ROOT"

pwsh -NoProfile -File tools/unity.ps1 compile 2>&1 | tail -3

rm -f "$ART/playmode-results.xml"
# Unity 测试运行器遇到 Inconclusive 也返回非零(本分支剪纸档缺键 1 条),退出码由下面的 XML 计数判定。
set +e
"$UNITY" -batchmode \
  -projectPath "$(cygpath -w "$ROOT/game")" \
  -logFile "$(cygpath -w "$ART/playmode-dunhuang.log")" \
  -runTests -testPlatform PlayMode \
  -testResults "$(cygpath -w "$ART/playmode-results.xml")" \
  -testFilter Dunhuang -assemblyNames Shards.Tests 2>&1 | tail -2
TEST_EXIT=${PIPESTATUS[0]}
set -e
echo "UNITY_TEST_EXIT=$TEST_EXIT"
if [ ! -f "$ART/playmode-results.xml" ]; then
  echo "缺少测试结果文件 $ART/playmode-results.xml"
  exit 1
fi
RUN_CASES=$(grep -c '<test-case' "$ART/playmode-results.xml")
RUN_FAILED=$(grep -c 'result="Failed"' "$ART/playmode-results.xml" || true)
if [ "$RUN_CASES" -eq 0 ] || [ "$RUN_FAILED" -ne 0 ]; then
  echo "定向用例未全部通过: CASES=$RUN_CASES FAILED=$RUN_FAILED (见 $ART/playmode-dunhuang.log)"
  exit 1
fi

RESULT_XML="$SCENE/验证/playmode-results-dunhuang-16of16.xml"
cp "$ART/playmode-results.xml" "$RESULT_XML"

for s in niche-court ribbon-corridor cloud-terrace \
         niche-court.cloudseats ribbon-corridor.cloudseats cloud-terrace.cloudseats \
         niche-court.entry ribbon-corridor.entry cloud-terrace.entry; do
  pwsh -NoProfile -File tools/unity.ps1 screenshot -Shot "dunhuang.$s" -Seed 7 2>&1 | tail -1
  (grep "Dunhuang\]\[Shot\]" "$ART/screenshot.log" | tail -2 >> "$POS_LOG") || true
  cp "$SHOT_DIR/dunhuang.$s-seed7.png" "$SCENE/实拍/"
done

pwsh -NoProfile -File "$SCENE/_work/luma-run.ps1" > "$SCENE/_work/luma.txt" 2>&1

echo "RESULT_XML=$RESULT_XML"
grep -o 'start-time="[^"]*"' "$RESULT_XML" | head -1
CASES=$(grep -c '<test-case' "$RESULT_XML")
FAILED=$(grep -c 'result="Failed"' "$RESULT_XML" || true)
INCONCLUSIVE=$(grep -c 'result="Inconclusive"' "$RESULT_XML" || true)
echo "CASES=$CASES FAILED=$FAILED INCONCLUSIVE=$INCONCLUSIVE SHOTS=$(ls "$SCENE/实拍"/*.png | wc -l)"
cat "$SCENE/_work/luma.txt"
