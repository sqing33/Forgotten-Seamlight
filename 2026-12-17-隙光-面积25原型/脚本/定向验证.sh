#!/usr/bin/env bash
# 面积 ×25 原型定向 PlayMode 用例（五个受影响用例 + 缩放原型用例）
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"
pwsh -NoProfile -File tools/unity.ps1 playmode -Graphics \
  -TestFilter 'RoomBuilderTests|RoomTemplateCatalogTests|RoomSceneryTests|TopDown2DViewTests|OverShoulderViewTests|RoomScalePrototypeTests' \
  -TimeoutSeconds 1500
