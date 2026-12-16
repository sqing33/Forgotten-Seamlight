import json, os, shutil

root = r"C:/Codes/roguelike-game/.worktrees/feat-auto-20261217-a1b4736f"
dst = os.path.join(root, "2026-12-17-隙光-遗物扩充", "_work", "verify")
if os.path.isdir(dst):
    shutil.rmtree(dst)


def ignore(dirpath, names):
    return [n for n in names if n in ("bin", "obj", ".vs")]


shutil.copytree(os.path.join(root, "tools", "core-dotnet"), os.path.join(dst, "tools", "core-dotnet"), ignore=ignore)
shutil.copytree(os.path.join(root, "game", "Packages", "com.shards.core"), os.path.join(dst, "game", "Packages", "com.shards.core"), ignore=ignore)
shutil.copytree(os.path.join(root, "game", "Assets", "StreamingAssets", "Data"), os.path.join(dst, "game", "Assets", "StreamingAssets", "Data"), ignore=ignore)

pending = {
    "relic.last_stand.name": "背水",
    "relic.last_stand.desc": "生命不高于生命上限的 <num>{healthThreshold:0%}</num> 时,造成的直接伤害提高 <num>{damageBonus:0%}</num>。状态的持续伤害不受影响。",
    "relic.frost_shield.name": "霜盾",
    "relic.frost_shield.desc": "受到的伤害降低 <num>{damageReduction:0%}</num>。",
}
path = os.path.join(dst, "game", "Assets", "StreamingAssets", "Data", "localization", "zh-Hans.json")
with open(path, encoding="utf-8") as f:
    texts = json.load(f)
added = [k for k in pending if k not in texts]
texts.update(pending)
with open(path, "w", encoding="utf-8") as f:
    json.dump(texts, f, ensure_ascii=False, indent=2)
    f.write("\n")
print("verify copy ready:", dst)
print("keys added:", added)
