
# -*- coding: utf-8 -*-
import json, io, os, sys
ROOT = r"C:\Codes\roguelike-game\.worktrees\feat-auto-20261217-0d6e75ef\game\Assets\StreamingAssets\Data"

def load(name):
    with io.open(os.path.join(ROOT, name), "r", encoding="utf-8") as f:
        return json.load(f)

def dump(name, data):
    p = os.path.join(ROOT, name)
    with io.open(p, "r", encoding="utf-8") as f:
        raw = f.read()
    nl = raw.endswith("\n")
    text = json.dumps(data, ensure_ascii=False, separators=(",", ":"))
    if nl: text += "\n"
    with io.open(p, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print("updated", name, len(text))

TEMPLATES = [
    ("room.origami.combat.a", "room.origami.combat.a.name", "origami.ots.combat.crane-forest"),
    ("room.origami.combat.b", "room.origami.combat.b.name", "origami.ots.combat.folded-valley"),
    ("room.origami.combat.c", "room.origami.combat.c.name", "origami.ots.combat.bridge-court"),
]

# 1. zh-Hans.json
zh = load("localization/zh-Hans.json")
add = {
    "world.origami.name": "折纸",
    "world.origami.rule.name": "纸轻",
    "world.origami.rule.desc": "纸折的身体更轻：重力更低、跳得更高。离开房间还原。",
    "room.origami.combat.a.name": "纸鹤林",
    "room.origami.combat.b.name": "折纸山谷",
    "room.origami.combat.c.name": "纸桥庭院",
}
for k, v in add.items():
    if k in zh: print("zh already has", k)
    zh[k] = v
dump("localization/zh-Hans.json", zh)

# 2. worlds.json
worlds = load("worlds.json")
if not any(w.get("id") == "world.origami" for w in worlds):
    worlds.append({"id": "world.origami", "nameKey": "world.origami.name", "ruleNameKey": "world.origami.rule.name",
                   "ruleDescKey": "world.origami.rule.desc", "viewModes": ["overShoulder"]})
dump("worlds.json", worlds)

# 3. room_templates.json
rts = load("room_templates.json")
for rid, name_key, _ in TEMPLATES:
    if not any(t.get("id") == rid for t in rts):
        rts.append({"id": rid, "nameKey": name_key, "world": "world.origami", "viewMode": "overShoulder",
                    "functions": ["combat", "elite", "hard"]})
dump("room_templates.json", rts)

# 4. rooms/index.json
idx = load("rooms/index.json")
for _, _, tid in TEMPLATES:
    if tid not in idx["templates"]:
        idx["templates"].append(tid)
dump("rooms/index.json", idx)

# 5. run.json
run = load("run.json")
cats = run["layers"][0]["roomCategories"]
if not any(c.get("world") == "world.origami" for c in cats):
    cats.append({"world": "world.origami", "viewMode": "overShoulder"})
dump("run.json", run)

print("cats now", len(cats), "templates now", len(rts), "index now", len(idx["templates"]), "worlds now", len(worlds))
