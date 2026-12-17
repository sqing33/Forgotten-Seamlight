
import json, math, os, sys

ROOT = r"C:\Codes\roguelike-game\.worktrees\feat-auto-20261217-0d6e75ef"
OUT = os.path.join(ROOT, "game", "Assets", "StreamingAssets", "Data", "rooms")
WORK = os.path.join(ROOT, "2026-12-17-隙光-折纸世界", "_work")
os.makedirs(WORK, exist_ok=True)

TOL = 0.02
RULES = dict(minArena=12.0, maxArena=80.0, minWall=3.0, clearance=0.6, clearHeight=2.0,
             enemyMinFromPlayer=6.0, doorCorner=2.5, doorSpacing=5.0, maxExits=3,
             maxRampSlope=30.0, minRampWidth=2.0, maxJumpStep=1.0, minCover3D=3, minCoverHeight=1.0,
             minPlatforms3D=1, minPlatformHeight=0.5, minEnemySpawnsCombat=8, minExitsCombat=3,
             rampFootProbe=0.3, doorStandOff=1.8, adjGap=0.15)

def to_local(center, yaw, p):
    dx, dy = p[0]-center[0], p[1]-center[1]
    c, s = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    return (dx*c + dy*s, -dx*s + dy*c)

def dist_footprint(center, size, yaw, p):
    lx, ly = to_local(center, yaw, p)
    dx = max(abs(lx)-size[0]/2, 0.0); dz = max(abs(ly)-size[1]/2, 0.0)
    return math.hypot(dx, dz)

def contains(center, size, yaw, p, tol=0.0):
    lx, ly = to_local(center, yaw, p)
    return abs(lx) <= size[0]/2 + tol and abs(ly) <= size[1]/2 + tol

def box_top(b): return b.get("base", 0.0) + (b["height"] if "height" in b else b["rise"])

def ramp_height(r, p, tol=0.0):
    lx, ly = to_local(r["center"], r.get("yaw", 0), p)
    if abs(lx) > r["size"][0]/2 + tol or abs(ly) > r["size"][1]/2 + tol: return None
    along = min(1.0, max(0.0, ly / r["size"][1] + 0.5))
    return r.get("base", 0.0) + r["rise"] * along

def support(layout, p, tol=0.0, skip_ramp=None):
    best = 0.0
    for pl in layout.get("platforms", []):
        if contains(pl["center"], pl["size"], pl.get("yaw", 0), p, tol):
            best = max(best, box_top(pl))
    for r in layout.get("ramps", []):
        if r is skip_ramp: continue
        h = ramp_height(r, p, tol)
        if h is not None: best = max(best, h)
    return best

def ramp_dir(r):
    yaw = math.radians(r.get("yaw", 0))
    return (math.sin(yaw), math.cos(yaw))

def ramp_end(r, sign, probe=0.0):
    d = ramp_dir(r)
    half = r["size"][1]/2 + probe
    return (r["center"][0] + d[0]*half*sign, r["center"][1] + d[1]*half*sign)

def ramp_slope(r):
    return math.degrees(math.atan2(r["rise"], r["size"][1]))

def validate(layout, name):
    issues = []
    E = lambda f, m: issues.append(f + ": " + m)
    half = (layout["arena"]["size"][0]/2, layout["arena"]["size"][1]/2)
    wh = layout["arena"]["wallHeight"]
    # arena
    if layout["arena"]["size"][0] < RULES["minArena"] or layout["arena"]["size"][1] < RULES["minArena"] or layout["arena"]["size"][0] > RULES["maxArena"] or layout["arena"]["size"][1] > RULES["maxArena"]:
        E("arena.size", "out of range")
    if wh < RULES["minWall"]: E("arena.wallHeight", "too low")
    # boxes
    for listname in ("walls", "cover", "platforms"):
        for i, b in enumerate(layout.get(listname, [])):
            if b["size"][0] <= 0 or b["size"][1] <= 0: E(f"{listname}[{i}].size", "<=0")
            if b["height"] <= 0: E(f"{listname}[{i}].height", "<=0")
            if b.get("base", 0) < 0: E(f"{listname}[{i}].base", "<0")
            if box_top(b) > wh + TOL: E(f"{listname}[{i}].height", f"top {box_top(b)} > wall {wh}")
            for sx in (-1, 1):
                for sz in (-1, 1):
                    lx, ly = sx*b["size"][0]/2, sz*b["size"][1]/2
                    c, s = math.cos(math.radians(b.get("yaw", 0))), math.sin(math.radians(b.get("yaw", 0)))
                    wx, wy = b["center"][0] + lx*c - ly*s, b["center"][1] + lx*s + ly*c
                    if abs(wx) > half[0] + TOL or abs(wy) > half[1] + TOL:
                        E(f"{listname}[{i}].center", f"corner out ({wx:.2f},{wy:.2f})"); break
    # ramps
    for i, r in enumerate(layout.get("ramps", [])):
        if r["size"][0] <= 0 or r["size"][1] <= 0: E(f"ramps[{i}].size", "<=0"); continue
        if r["rise"] <= 0: E(f"ramps[{i}].rise", "<=0"); continue
        if r.get("base", 0) < 0: E(f"ramps[{i}].base", "<0")
        if r["size"][0] < RULES["minRampWidth"]: E(f"ramps[{i}].size", f"width {r['size'][0]} < {RULES['minRampWidth']}")
        if ramp_slope(r) > RULES["maxRampSlope"]: E(f"ramps[{i}].rise", f"slope {ramp_slope(r):.1f}")
        for sx in (-1, 1):
            for sz in (-1, 1):
                lx, ly = sx*r["size"][0]/2, sz*r["size"][1]/2
                c, s = math.cos(math.radians(r.get("yaw", 0))), math.sin(math.radians(r.get("yaw", 0)))
                wx, wy = r["center"][0] + lx*c - ly*s, r["center"][1] + lx*s + ly*c
                if abs(wx) > half[0] + TOL or abs(wy) > half[1] + TOL:
                    E(f"ramps[{i}].center", f"corner out ({wx:.2f},{wy:.2f})"); break
        foot = ramp_end(r, -1, RULES["rampFootProbe"])
        sup = support(layout, foot, 0.0, skip_ramp=r)
        if abs(sup - r.get("base", 0)) > TOL:
            E(f"ramps[{i}].base", f"low end {foot} support {sup} != base {r.get('base',0)}")
    # view mode promise (3D)
    covers = [c for c in layout.get("cover", []) if c["height"] >= RULES["minCoverHeight"]]
    if len(covers) < RULES["minCover3D"]: E("cover", f"only {len(covers)} covers >= {RULES['minCoverHeight']}")
    def plat_reachable(idx, reach):
        p = layout["platforms"][idx]
        if p.get("base", 0) <= TOL and box_top(p) <= RULES["maxJumpStep"] + TOL: return True
        for r in layout.get("ramps", []):
            if abs(box_top(r) - box_top(p)) > TOL: continue
            head = ramp_end(r, 1, 0.0)
            if dist_footprint(p["center"], p["size"], p.get("yaw", 0), head) > RULES["adjGap"]: continue
            if r.get("base", 0) <= TOL: return True
            foot = ramp_end(r, -1, RULES["rampFootProbe"])
            for j, q in enumerate(layout["platforms"]):
                if reach[j] and abs(box_top(q) - r.get("base", 0)) <= TOL and contains(q["center"], q["size"], q.get("yaw", 0), foot, TOL):
                    return True
        for j, q in enumerate(layout["platforms"]):
            if j == idx or not reach[j]: continue
            if box_top(p) - box_top(q) <= RULES["maxJumpStep"] + TOL:
                # adjacency: edge points of q near p footprint
                ok = False
                for k in range(8):
                    t = (k+0.5)/8 - 0.5
                    c, s = math.cos(math.radians(q.get("yaw", 0))), math.sin(math.radians(q.get("yaw", 0)))
                    for lx, ly in ((t*q["size"][0], q["size"][1]/2), (t*q["size"][0], -q["size"][1]/2), (q["size"][0]/2, t*q["size"][1]), (-q["size"][0]/2, t*q["size"][1])):
                        wx, wy = q["center"][0] + lx*c - ly*s, q["center"][1] + lx*s + ly*c
                        if dist_footprint(p["center"], p["size"], p.get("yaw", 0), (wx, wy)) <= RULES["adjGap"]: ok = True
                if ok: return True
        return False
    reach = [False]*len(layout.get("platforms", []))
    changed = True
    while changed:
        changed = False
        for i in range(len(reach)):
            if not reach[i] and plat_reachable(i, reach): reach[i] = True; changed = True
    usable = 0
    for i, pl in enumerate(layout.get("platforms", [])):
        if not reach[i]: E(f"platforms[{i}]", "unreachable")
        elif box_top(pl) >= RULES["minPlatformHeight"]: usable += 1
    if usable < RULES["minPlatforms3D"]: E("platforms", "no usable platform")

    def clear_of_geometry(field, pos, clr, what):
        flat = (pos[0], pos[2]); bottom = pos[1] + TOL; top = pos[1] + RULES["clearHeight"]
        def blocks(b):
            return bottom < box_top(b) and top > b.get("base", 0) and dist_footprint(b["center"], b["size"], b.get("yaw", 0), flat) <= clr
        for listname in ("walls", "cover", "platforms"):
            for i, b in enumerate(layout.get(listname, [])):
                if blocks(b):
                    E(field, f"{what} blocked by {listname}[{i}]"); return
    def standing(field, pos, clr, rampsAllowed=False):
        flat = (pos[0], pos[2])
        if abs(flat[0]) > half[0] - clr + TOL or abs(flat[1]) > half[1] - clr + TOL:
            E(field, f"out/too close to wall at {flat}"); return
        if not rampsAllowed:
            for i, r in enumerate(layout.get("ramps", [])):
                if dist_footprint(r["center"], r["size"], r.get("yaw", 0), flat) < clr:
                    E(field, f"on/next to ramp ramps[{i}]"); return
        sup = support(layout, flat, 0.0)
        if abs(pos[1] - sup) > TOL:
            E(field, f"y={pos[1]} support={sup} at {flat}"); return
        clear_of_geometry(field, pos, clr, "pos")
    standing("playerSpawn.position", layout["playerSpawn"]["position"], RULES["clearance"])
    # enemy spawns
    spawns = layout.get("enemySpawns", [])
    if len(spawns) < RULES["minEnemySpawnsCombat"]: E("enemySpawns", f"only {len(spawns)} < {RULES['minEnemySpawnsCombat']}")
    ps = (layout["playerSpawn"]["position"][0], layout["playerSpawn"]["position"][2])
    for i, sp in enumerate(spawns):
        tags = sp.get("tags", [])
        g = "ground" in tags; e = "elevated" in tags
        if g == e: E(f"enemySpawns[{i}].tags", "need exactly one of ground/elevated")
        elif g and sp["position"][1] > TOL: E(f"enemySpawns[{i}].tags", "ground but y>0")
        elif e and sp["position"][1] <= TOL: E(f"enemySpawns[{i}].tags", "elevated but y<=0")
        standing(f"enemySpawns[{i}].position", sp["position"], RULES["clearance"])
        d = math.hypot(sp["position"][0]-ps[0], sp["position"][2]-ps[1])
        if d < RULES["enemyMinFromPlayer"]: E(f"enemySpawns[{i}].position", f"dist to player {d:.2f} < {RULES['enemyMinFromPlayer']}")
    # doors
    doors = layout.get("doors", [])
    entries = sum(1 for d in doors if d["role"] == "entry"); exits = sum(1 for d in doors if d["role"] == "exit")
    if entries != 1: E("doors", f"entries {entries} != 1")
    if exits < RULES["minExitsCombat"] or exits > RULES["maxExits"]: E("doors", f"exits {exits}")
    for i, d in enumerate(doors):
        pos = d["position"]
        on_x = abs(abs(pos[0]) - half[0]) <= TOL and abs(pos[1]) <= half[1] - TOL
        on_z = abs(abs(pos[1]) - half[1]) <= TOL and abs(pos[0]) <= half[0] - TOL
        if not (on_x or on_z): E(f"doors[{i}].position", f"not on boundary {pos}"); continue
        if on_x: inward = (-1 if pos[0] > 0 else 1, 0)
        else: inward = (0, -1 if pos[1] > 0 else 1)
        along = abs(pos[1]) if on_x else abs(pos[0])
        halfside = half[1] if on_x else half[0]
        if along > halfside - RULES["doorCorner"]: E(f"doors[{i}].position", "too close to corner")
        for j in range(i):
            if math.hypot(pos[0]-doors[j]["position"][0], pos[1]-doors[j]["position"][1]) < RULES["doorSpacing"]:
                E(f"doors[{i}].position", f"too close to doors[{j}]")
        stand = (pos[0] + inward[0]*RULES["doorStandOff"], pos[1] + inward[1]*RULES["doorStandOff"])
        sup = support(layout, stand, TOL)
        if sup > TOL: E(f"doors[{i}].position", f"stand point support {sup} > 0")
        else: clear_of_geometry(f"doors[{i}].position", (stand[0], 0.0, stand[1]), RULES["clearance"], "door stand")
    # reward
    standing("rewardSpot", layout["rewardSpot"], RULES["clearance"])
    # props
    for i, p in enumerate(layout.get("props", {}).get("windFlags", [])): standing(f"props.windFlags[{i}]", p, 0.0, True)
    for i, p in enumerate(layout.get("props", {}).get("grassPatches", [])): standing(f"props.grassPatches[{i}].position", p["position"], 0.0, True)
    return issues

def box(x, z, sx, sz, h, base=0.0, yaw=0.0):
    b = {"center": [x, z], "size": [sx, sz], "height": h}
    if base: b["base"] = base
    if yaw: b["yaw"] = yaw
    return b

def ramp(x, z, w, length, rise, yaw, base=0.0):
    r = {"center": [x, z], "size": [w, length], "rise": rise, "yaw": yaw}
    if base: r["base"] = base
    return r

def spawn(x, y, z, tag):
    return {"position": [x, y, z], "tags": [tag]}

# ---------------- A: 纸鹤林 crane-forest ----------------
crane = {
  "id": "origami.ots.combat.crane-forest",
  "description": "纸鹤林。中央纸台以东西双坡登临，四周纸树成林；南北各一道折屏隔出林间小径，西北与东北的矮纸台各有一道东/西侧小坡，纸鹤栖在台顶；入口两侧先立两道折面掩体。",
  "world": "world.origami", "viewMode": "overTheShoulder", "function": "combat",
  "arena": {"size": [40, 30], "wallHeight": 6},
  "walls": [box(-8, 12, 8, 1.2, 3), box(8, 12, 8, 1.2, 3), box(-11, -11, 6, 1, 3)],
  "cover": [box(-2.4, -5.2, 1.6, 1.8, 2.0), box(2.4, -5.2, 1.6, 1.8, 2.0),
            box(-6.5, -8.5, 2, 1.8, 2.0), box(6.5, -8.5, 2, 1.8, 2.0),
            box(-13, -5, 2, 2, 2.4), box(13, -5, 2, 2, 2.4), box(-13, 2, 2, 2, 2.4), box(13, 2, 2, 2, 2.4),
            box(0, 9, 2.5, 2.5, 3), box(-6, 10, 2, 2, 1.6), box(6, 10, 2, 2, 1.6), box(-16, 12, 2.2, 2.2, 1.3), box(16, 12, 2.2, 2.2, 1.3)],
  "platforms": [box(0, 1, 12, 8, 1.2), box(-13, 8, 5, 5, 1.0), box(13, 8, 5, 5, 1.0)],
  "ramps": [ramp(-7.2, 1, 3, 2.4, 1.2, 90), ramp(7.2, 1, 3, 2.4, 1.2, -90), ramp(-9.3, 8, 2.2, 2.4, 1.0, -90), ramp(9.3, 8, 2.2, 2.4, 1.0, 90)],
  "playerSpawn": {"position": [0, 0, -11], "yaw": 0},
  "enemySpawns": [spawn(0, 1.2, 1, "elevated"), spawn(-3, 1.2, 3, "elevated"), spawn(3, 1.2, -1, "elevated"),
                  spawn(-13, 1.0, 8, "elevated"), spawn(13, 1.0, 8, "elevated"),
                  spawn(-15, 0, -11, "ground"), spawn(15, 0, -11, "ground"), spawn(-17, 0, 3, "ground"), spawn(17, 0, 3, "ground"),
                  spawn(0, 0, 11, "ground"), spawn(-11, 0, 0, "ground"), spawn(11, 0, 0, "ground"),
                  spawn(-10, 0, -2, "ground"), spawn(10, 0, -2, "ground")],
  "doors": [{"role": "entry", "position": [0, -15]}, {"role": "exit", "position": [20, 0]}, {"role": "exit", "position": [-20, 0]}, {"role": "exit", "position": [0, 15]}],
  "props": {}, "rewardSpot": [0, 0, -7],
}

# ---------------- B: 折纸山谷 folded-valley ----------------
valley = {
  "id": "origami.ots.combat.folded-valley",
  "description": "折纸山谷。南北两侧的折面山体夹出谷口，谷心一座纸台由南坡登临，东西各一块矮台由北侧小坡登临；南面谷道由两道山脚收窄，山脊之间是唯一的大道；谷口前后各立两道折面掩体。",
  "world": "world.origami", "viewMode": "overTheShoulder", "function": "combat",
  "arena": {"size": [36, 36], "wallHeight": 7},
  "walls": [box(-11, 11, 12, 8, 6), box(11, 11, 12, 8, 6), box(-13, -8, 6, 6, 4), box(13, -8, 6, 6, 4)],
  "cover": [box(-4, -7.2, 1.8, 1.8, 2.0), box(4, -7.2, 1.8, 1.8, 2.0), box(-6, -10.5, 2, 1.8, 2.0), box(6, -10.5, 2, 1.8, 2.0), box(-8, -2, 2, 2, 2.2), box(8, -2, 2, 2, 2.2), box(-8, 4, 2, 2, 1.6), box(8, 4, 2, 2, 1.6), box(0, -7.5, 3, 1.5, 1.2)],
  "platforms": [box(0, 2, 8, 6, 1.5), box(-13, 0, 5, 5, 1.0), box(13, 0, 5, 5, 1.0)],
  "ramps": [ramp(0, -3, 4, 4, 1.5, 0), ramp(-13, 3.7, 2.2, 2.4, 1.0, 180), ramp(13, 3.7, 2.2, 2.4, 1.0, 180)],
  "playerSpawn": {"position": [0, 0, -14], "yaw": 0},
  "enemySpawns": [spawn(0, 1.5, 2, "elevated"), spawn(-2.5, 1.5, 4, "elevated"), spawn(2.5, 1.5, 0, "elevated"),
                  spawn(-13, 1.0, 0, "elevated"), spawn(13, 1.0, 0, "elevated"),
                  spawn(-12, 0, -14, "ground"), spawn(12, 0, -14, "ground"), spawn(-17, 0, -3, "ground"), spawn(17, 0, -3, "ground"),
                  spawn(0, 0, 7.0, "ground"), spawn(-3, 0, 12, "ground"), spawn(3, 0, 12, "ground"),
                  spawn(-3, 0, 8, "ground"), spawn(3, 0, 8, "ground"), spawn(-9, 0, -9, "ground"), spawn(9, 0, -9, "ground")],
  "doors": [{"role": "entry", "position": [0, -18]}, {"role": "exit", "position": [18, 0]}, {"role": "exit", "position": [-18, 0]}, {"role": "exit", "position": [0, 18]}],
  "props": {}, "rewardSpot": [0, 0, -11],
}

# ---------------- C: 纸桥庭院 bridge-court ----------------
bridge = {
  "id": "origami.ots.combat.bridge-court",
  "description": "纸桥庭院。东西两座高台由中间纸台与两道纸桥相连，西台、中台、东台各有一条南坡落地；南北两侧立着折屏与纸灯柱，桥面本身也是可站的猎场；入口两侧与南院各立两道折面掩体。",
  "world": "world.origami", "viewMode": "overTheShoulder", "function": "combat",
  "arena": {"size": [44, 28], "wallHeight": 6},
  "walls": [box(-20, -10, 3, 6, 3), box(20, -10, 3, 6, 3)],
  "cover": [box(-2.4, -6.6, 1.8, 1.6, 2.2), box(2.4, -6.6, 1.8, 1.6, 2.2), box(-6.5, -8.5, 2, 2, 2.2), box(6.5, -8.5, 2, 2, 2.2), box(-8.5, -4, 2, 2, 1.8), box(8.5, -4, 2, 2, 1.8), box(-17, 9, 2, 2, 1.6), box(17, 9, 2, 2, 1.6), box(0, 10, 2.5, 2.5, 1.2)],
  "platforms": [box(-15, 0, 8, 10, 1.4), box(0, 0, 8, 10, 1.2), box(15, 0, 8, 10, 1.4),
                box(-7.5, 0, 7, 2.4, 1.4), box(7.5, 0, 7, 2.4, 1.4)],
  "ramps": [ramp(-15, 6.5, 3, 3, 1.4, 180), ramp(0, 6.5, 4, 3, 1.2, 180), ramp(15, 6.5, 3, 3, 1.4, 180)],
  "playerSpawn": {"position": [0, 0, -11], "yaw": 0},
  "enemySpawns": [spawn(-15, 1.4, 0, "elevated"), spawn(-15, 1.4, -3, "elevated"), spawn(15, 1.4, 0, "elevated"), spawn(15, 1.4, 3, "elevated"),
                  spawn(0, 1.2, -3, "elevated"), spawn(0, 1.2, 3, "elevated"), spawn(-7.5, 1.4, 0, "elevated"), spawn(7.5, 1.4, 0, "elevated"),
                  spawn(-12, 0, -11, "ground"), spawn(12, 0, -11, "ground"), spawn(-20, 0, 6, "ground"), spawn(20, 0, 6, "ground"),
                  spawn(-6, 0, 10, "ground"), spawn(6, 0, 10, "ground"), spawn(-6, 0, -5, "ground"), spawn(6, 0, -5, "ground")],
  "doors": [{"role": "entry", "position": [0, -14]}, {"role": "exit", "position": [22, 0]}, {"role": "exit", "position": [-22, 0]}, {"role": "exit", "position": [0, 14]}],
  "props": {}, "rewardSpot": [0, 0, -9],
}

layouts = [crane, valley, bridge]
allok = True
report = []
for L in layouts:
    issues = validate(L, L["id"])
    report.append((L["id"], L["arena"]["size"], len(issues), issues))
    print(f"== {L['id']} arena={L['arena']['size']} cover={len(L['cover'])} plat={len(L['platforms'])} ramps={len(L['ramps'])} walls={len(L['walls'])} spawns={len(L['enemySpawns'])}")
    for msg in issues:
        allok = False
        print("   ISSUE:", msg)
# write files if clean
if allok:
    for L in layouts:
        p = os.path.join(OUT, L["id"] + ".json")
        with open(p, "w", encoding="utf-8", newline="\n") as f:
            json.dump(L, f, ensure_ascii=False, indent=2)
            f.write("\n")
        print("wrote", p)
else:
    print("NOT WRITTEN: fix issues first")
with open(os.path.join(WORK, "layout-precheck.txt"), "w", encoding="utf-8") as f:
    for id_, arena, n, issues in report:
        f.write(f"{id_} arena={arena} issues={n}\n")
        for m in issues: f.write("  " + m + "\n")
