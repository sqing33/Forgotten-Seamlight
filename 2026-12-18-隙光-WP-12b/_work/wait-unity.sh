#!/bin/bash
for i in $(seq 1 100); do
  if ! powershell -NoProfile -Command "Get-Process -Id 41388 -ErrorAction SilentlyContinue | Out-Null; if ($?) { }" >/dev/null 2>&1; then :; fi
  if powershell -NoProfile -Command "if (Get-Process -Id 41388 -ErrorAction SilentlyContinue) { exit 1 } else { exit 0 }" >/dev/null 2>&1; then echo "unity free after $i checks"; exit 0; fi
  sleep 5
done
echo "still busy after loop"; exit 1
