#!/usr/bin/env bash
# 木刻版画世界定向 PlayMode 用例(木刻自身 + 受影响的模板/布局/缩放用例)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
cd "$ROOT"
pwsh -NoProfile -File tools/unity.ps1 playmode -Graphics \
  -TestFilter 'WoodcutWorldTests|RoomTemplateCatalogTests|RoomBuilderTests|PlanLayoutTests|CrossingLayoutTests|RoomScalePrototypeTests' \
  -TimeoutSeconds 1800
