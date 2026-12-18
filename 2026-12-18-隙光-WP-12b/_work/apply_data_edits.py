
import json

P = 'game/Assets/StreamingAssets/Data/enemies.json'
data = json.loads(open(P, encoding='utf-8').read())
ids = [e['id'] for e in data]

def atk(i, delivery, aim, damage, rng, gap, windup, active, recovery, shape, ds=1, stagger=30, kb=2, parryable=True, proj=None):
    a = {"id": i, "delivery": delivery, "aim": aim, "damage": damage, "range": {"min": rng[0], "max": rng[1]}, "gap": gap,
         "timeline": {"windup": windup, "active": active, "recovery": recovery, "shape": shape, "damageScale": ds,
                      "stagger": stagger, "knockback": kb, "parryable": parryable}}
    if proj is not None:
        a["projectile"] = proj
    return a

def boss(id_, namekey, health, toughness, speed, transition, attacks, phases, worlds, viewmodes):
    return {"id": id_, "nameKey": namekey, "health": health,
            "poise": {"toughness": toughness, "staggerDuration": 0.6, "staggerImmunity": 4, "recoveryDelay": 3, "recoveryPerSecond": 30},
            "movement": {"speed": speed}, "attacks": attacks, "worlds": worlds, "viewModes": viewmodes,
            "boss": {"transitionDuration": transition, "phases": phases}}

new = []

# ---- Layer 3 · 剪纸 H · 折城 ----
new.append(boss("enemy.boss.zhe_cheng", "enemy.boss.zhe_cheng.name", 1650, 130, 2.7, 1.8, [
    atk("fold_wall", "melee", "target", 20, (0, 4.4), 1.4, 0.75, 0.2, 0.7,
        {"kind": "sector", "radius": 4.4, "angle": 140}, stagger=30, kb=2),
    atk("city_fold", "area", "self", 22, (0, 6), 1.6, 1.0, 0.15, 0.8,
        {"kind": "sphere", "radius": 6}, stagger=30, kb=3, parryable=False),
    atk("stack_press", "area", "target", 18, (0, 16), 1.4, 0.9, 0.15, 0.7,
        {"kind": "line", "length": 16, "radius": 1.0}, stagger=20, kb=2, parryable=False),
    atk("paper_rain", "projectile", "target", 8, (5, 22), 1.8, 0.8, 0.5, 0.5,
        {"kind": "line", "length": 16, "radius": 0.6}, stagger=6, kb=0,
        proj={"speed": 12, "lifetime": 3, "count": 4, "spread": 24, "radius": 0.2, "windFactor": 1.4}),
], [
    {"healthThreshold": 1, "attacks": ["fold_wall", "city_fold", "paper_rain"]},
    {"healthThreshold": 0.5, "attacks": ["fold_wall", "city_fold", "stack_press", "paper_rain"], "gapScale": 0.85,
     "windupScale": 0.9, "summon": {"enemy": "enemy.paper_shuttle", "count": 3, "interval": 14, "maxAlive": 6}},
], ["world.papercut"], ["topDown3D"]))

# ---- Layer 3 · 剪纸 H · 剪影 ----
new.append(boss("enemy.boss.jian_ying", "enemy.boss.jian_ying.name", 1600, 125, 3.0, 1.8, [
    atk("shade_cut", "melee", "target", 16, (0, 3.8), 1.0, 0.6, 0.15, 0.6,
        {"kind": "sector", "radius": 3.8, "angle": 120}, stagger=20, kb=1),
    atk("shadow_pierce", "area", "target", 19, (0, 18), 1.4, 0.85, 0.12, 0.7,
        {"kind": "line", "length": 18, "radius": 0.9}, stagger=18, kb=1, parryable=False),
    atk("silhouette_burst", "area", "self", 20, (0, 5.5), 1.6, 0.95, 0.15, 0.8,
        {"kind": "sphere", "radius": 5.5}, stagger=30, kb=3, parryable=False),
    atk("echo_shard", "projectile", "target", 9, (4, 20), 1.7, 0.75, 0.4, 0.5,
        {"kind": "line", "length": 15, "radius": 0.4}, stagger=5, kb=0,
        proj={"speed": 13, "lifetime": 2.5, "count": 3, "spread": 18, "radius": 0.15, "windFactor": 1}),
], [
    {"healthThreshold": 1, "attacks": ["shade_cut", "shadow_pierce", "echo_shard"]},
    {"healthThreshold": 0.5, "attacks": ["shade_cut", "shadow_pierce", "silhouette_burst", "echo_shard"], "gapScale": 0.85,
     "windupScale": 0.9},
], ["world.papercut"], ["topDown3D"]))

# ---- Layer 4 · 剪纸 B · 叠桥 ----
new.append(boss("enemy.boss.die_qiao", "enemy.boss.die_qiao.name", 1850, 145, 2.5, 2.0, [
    atk("bridge_slam", "melee", "target", 22, (0, 4.6), 1.5, 0.8, 0.2, 0.7,
        {"kind": "sector", "radius": 4.6, "angle": 150}, stagger=30, kb=2),
    atk("span_crush", "area", "target", 20, (0, 18), 1.4, 0.9, 0.15, 0.7,
        {"kind": "line", "length": 18, "radius": 1.2}, stagger=24, kb=2, parryable=False),
    atk("tier_drop", "area", "self", 24, (0, 6), 1.7, 1.05, 0.15, 0.8,
        {"kind": "sphere", "radius": 6}, stagger=32, kb=3, parryable=False),
    atk("gap_bolt", "projectile", "target", 9, (4, 24), 1.8, 0.8, 0.4, 0.5,
        {"kind": "line", "length": 16, "radius": 0.5}, stagger=6, kb=0,
        proj={"speed": 11, "lifetime": 3, "count": 3, "spread": 20, "radius": 0.2, "windFactor": 1.3}),
], [
    {"healthThreshold": 1, "attacks": ["bridge_slam", "span_crush", "gap_bolt"]},
    {"healthThreshold": 0.5, "attacks": ["bridge_slam", "span_crush", "tier_drop", "gap_bolt"], "gapScale": 0.85,
     "windupScale": 0.9, "summon": {"enemy": "enemy.paper_shuttle", "count": 4, "interval": 15, "maxAlive": 8}},
], ["world.papercut"], ["sideScroll25D"]))

# ---- Layer 4 · 剪纸 B · 纸鸢 ----
new.append(boss("enemy.boss.zhi_yuan", "enemy.boss.zhi_yuan.name", 1750, 135, 3.1, 1.6, [
    atk("kite_dive", "melee", "target", 17, (0, 4.0), 1.1, 0.65, 0.15, 0.6,
        {"kind": "sector", "radius": 4.0, "angle": 110}, stagger=20, kb=1),
    atk("line_cut", "area", "target", 18, (0, 20), 1.3, 0.85, 0.12, 0.7,
        {"kind": "line", "length": 20, "radius": 0.8}, stagger=15, kb=1, parryable=False),
    atk("wind_knot", "area", "self", 19, (0, 5), 1.6, 0.95, 0.15, 0.8,
        {"kind": "sphere", "radius": 5}, stagger=25, kb=2, parryable=False),
    atk("tail_spark", "projectile", "target", 8, (4, 22), 1.6, 0.7, 0.4, 0.5,
        {"kind": "line", "length": 14, "radius": 0.4}, stagger=5, kb=0,
        proj={"speed": 14, "lifetime": 2.5, "count": 4, "spread": 30, "radius": 0.15, "windFactor": 1.8}),
], [
    {"healthThreshold": 1, "attacks": ["kite_dive", "line_cut", "tail_spark"]},
    {"healthThreshold": 0.5, "attacks": ["kite_dive", "line_cut", "wind_knot", "tail_spark"], "gapScale": 0.8,
     "windupScale": 0.85},
], ["world.papercut"], ["sideScroll25D"]))

# ---- Layer 5 · 像素 P · 断格（裂源终局） ----
new.append(boss("enemy.boss.duan_ge", "enemy.boss.duan_ge.name", 2100, 160, 2.6, 2.2, [
    atk("grid_sweep", "melee", "target", 24, (0, 4.8), 1.5, 0.8, 0.2, 0.7,
        {"kind": "sector", "radius": 4.8, "angle": 150}, stagger=30, kb=2),
    atk("cell_erase", "area", "self", 26, (0, 6.5), 1.8, 1.1, 0.15, 0.8,
        {"kind": "sphere", "radius": 6.5}, stagger=35, kb=3, parryable=False),
    atk("line_break", "area", "target", 22, (0, 20), 1.4, 0.9, 0.15, 0.7,
        {"kind": "line", "length": 20, "radius": 1.2}, stagger=25, kb=2, parryable=False),
    atk("pixel_burst", "projectile", "target", 10, (5, 26), 1.8, 0.85, 0.5, 0.5,
        {"kind": "line", "length": 18, "radius": 0.6}, stagger=8, kb=0,
        proj={"speed": 12, "lifetime": 3, "count": 5, "spread": 30, "radius": 0.2, "windFactor": 1.5}),
], [
    {"healthThreshold": 1, "attacks": ["grid_sweep", "cell_erase", "pixel_burst"]},
    {"healthThreshold": 0.5, "attacks": ["grid_sweep", "cell_erase", "line_break", "pixel_burst"], "gapScale": 0.8,
     "windupScale": 0.85, "summon": {"enemy": "enemy.pixel_gridhopper", "count": 4, "interval": 14, "maxAlive": 8}},
], ["world.pixel"], ["sideScroll2D"]))

# ---- Layer 5 · 像素 P · 缺帧 ----
new.append(boss("enemy.boss.que_zhen", "enemy.boss.que_zhen.name", 2000, 150, 2.8, 2.0, [
    atk("frame_drop", "melee", "target", 22, (0, 4.4), 1.4, 0.75, 0.2, 0.7,
        {"kind": "sector", "radius": 4.4, "angle": 140}, stagger=30, kb=2),
    atk("freeze_frame", "area", "self", 24, (0, 6), 1.7, 1.0, 0.15, 0.8,
        {"kind": "sphere", "radius": 6}, stagger=30, kb=3, parryable=False),
    atk("missing_tick", "area", "target", 20, (0, 18), 1.3, 0.85, 0.12, 0.7,
        {"kind": "line", "length": 18, "radius": 1.0}, stagger=20, kb=2, parryable=False),
    atk("ghost_pixel", "projectile", "target", 9, (4, 22), 1.7, 0.8, 0.4, 0.5,
        {"kind": "line", "length": 15, "radius": 0.5}, stagger=6, kb=0,
        proj={"speed": 13, "lifetime": 3, "count": 4, "spread": 24, "radius": 0.2, "windFactor": 1.2}),
], [
    {"healthThreshold": 1, "attacks": ["frame_drop", "freeze_frame", "ghost_pixel"]},
    {"healthThreshold": 0.5, "attacks": ["frame_drop", "freeze_frame", "missing_tick", "ghost_pixel"], "gapScale": 0.8,
     "windupScale": 0.85},
], ["world.pixel"], ["sideScroll2D"]))

assert not (set(ids) & {b['id'] for b in new})
data.extend(new)
open(P, 'w', encoding='utf-8', newline='').write(json.dumps(data, ensure_ascii=False, separators=(',', ':')))
print('appended:', [b['id'] for b in new])
