#!/usr/bin/env bash
SCENE="/c/Codes/roguelike-game/.worktrees/feat-auto-20261217-0d6e75ef/2026-12-17-隙光-折纸世界"
source "$SCENE/_work/take_shots.sh"
for n in crane-forest folded-valley bridge-court; do
  shot "room-origami.ots.combat.$n" "$SCENE/实拍/放大前" "-shardsRoomScale 1"
  shot "room-origami.ots.combat.$n" "$SCENE/实拍/放大后"
  shot "origami.$n" "$SCENE/实拍/放大后"
  shot "origami.$n.mid" "$SCENE/实拍/放大后"
  shot "origami.$n" "$SCENE/实拍/放大前" "-shardsRoomScale 1"
done
echo ALL_DONE
