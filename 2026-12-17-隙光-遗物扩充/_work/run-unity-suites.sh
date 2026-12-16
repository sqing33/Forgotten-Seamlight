#!/usr/bin/env bash
# 等别的 Unity 实例结束后再跑(许可证是单席位);遇到许可证失败(退出码 5)就等一会儿重试。
wt="C:/Codes/roguelike-game/.worktrees/feat-auto-20261217-a1b4736f"
work="C:/Codes/roguelike-game/.worktrees/feat-auto-20261217-a1b4736f/2026-12-17-隙光-遗物扩充/_work"
run_one() {
  local name="$1"; shift
  local log="$work/unity-$name.log"
  : > "$log"
  local attempt=1
  while [ "$attempt" -le 12 ]; do
    if pwsh -NoProfile -File "$work/list-unity.ps1" | grep -q "Unity.exe"; then
      echo "[retry] $name 第 $attempt 次:有别的 Unity 实例在跑,等 60 秒" >> "$log"
      sleep 60
      attempt=$((attempt + 1))
      continue
    fi
    echo "[retry] $name 第 $attempt 次:开始运行" >> "$log"
    pwsh -NoProfile -File "$wt/tools/unity.ps1" "$@" >> "$log" 2>&1
    local code=$?
    echo "EXIT=$code" >> "$log"
    if [ "$code" != "5" ]; then
      return 0
    fi
    echo "[retry] $name 第 $attempt 次:许可证不可用,等 90 秒后重试" >> "$log"
    sleep 90
    attempt=$((attempt + 1))
  done
  echo "[retry] $name:重试 12 次后仍未拿到许可证" >> "$log"
  return 1
}

run_one editmode-all editmode
run_one playmode-all playmode
echo "ALL DONE" >> "$work/unity-retry-run.log"
