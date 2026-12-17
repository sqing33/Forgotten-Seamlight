
# -*- coding: utf-8 -*-
import uuid, io, os
ROOT = r"C:\Codes\roguelike-game\.worktrees\feat-auto-20261217-0d6e75ef\game\Assets"
cs_meta = "fileFormatVersion: 2\nguid: {0}"
json_meta = ("fileFormatVersion: 2\nguid: {0}\nDefaultImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n")
files = [
    (r"Shards\Game\Rooms\OrigamiWorld.cs", "cs"),
    (r"Shards\Game\Rooms\OrigamiScenery.cs", "cs"),
    (r"Shards\Game\Boot\OrigamiPlaytest.cs", "cs"),
    (r"StreamingAssets\Data\rooms\origami.ots.combat.crane-forest.json", "json"),
    (r"StreamingAssets\Data\rooms\origami.ots.combat.folded-valley.json", "json"),
    (r"StreamingAssets\Data\rooms\origami.ots.combat.bridge-court.json", "json"),
]
for rel, kind in files:
    path = os.path.join(ROOT, rel)
    meta = path + ".meta"
    if os.path.exists(meta):
        print("exists", meta); continue
    guid = uuid.uuid4().hex
    text = (cs_meta if kind == "cs" else json_meta).format(guid)
    with io.open(meta, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print("wrote", meta)
