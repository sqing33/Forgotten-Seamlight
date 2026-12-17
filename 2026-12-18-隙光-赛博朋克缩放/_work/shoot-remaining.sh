#!/usr/bin/env bash
set -uo pipefail
source "$(dirname "$0")/shoot.sh"
AFTER="$SCENE/实拍/放大后"
BEFORE="$SCENE/实拍/放大前"
for id in \
  cyberpunk.room.cyberpunk.ots.combat.data-vault \
  cyberpunk.street.cyberpunk.ots.combat.data-vault \
  cyberpunk.room.cyberpunk.fp.combat.rain-alley \
  cyberpunk.street.cyberpunk.fp.combat.rain-alley \
  cyberpunk.room.cyberpunk.fp.combat.megastore \
  cyberpunk.street.cyberpunk.fp.combat.megastore; do
  shot "$id" "$AFTER" after
done
for id in \
  cyberpunk.room.cyberpunk.ots.combat.data-vault \
  cyberpunk.street.cyberpunk.ots.combat.data-vault \
  cyberpunk.room.cyberpunk.fp.combat.rain-alley \
  cyberpunk.street.cyberpunk.fp.combat.rain-alley \
  cyberpunk.room.cyberpunk.fp.combat.megastore \
  cyberpunk.street.cyberpunk.fp.combat.megastore; do
  shot "$id" "$BEFORE" before
done
echo ALL_DONE
