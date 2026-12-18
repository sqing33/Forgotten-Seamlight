
import json

# ---------- 1) main enemies.json: append enemy.boss.mu_zhong (compact single line) ----------
p = 'game/Assets/StreamingAssets/Data/enemies.json'
data = json.loads(open(p, encoding='utf-8').read())
mu = {
  "id": "enemy.boss.mu_zhong",
  "nameKey": "enemy.boss.mu_zhong.name",
  "health": 1450,
  "poise": {"toughness": 120, "staggerDuration": 0.6, "staggerImmunity": 4, "recoveryDelay": 3, "recoveryPerSecond": 30},
  "movement": {"speed": 2.6},
  "attacks": [
    {"id": "bell_swing", "delivery": "melee", "aim": "target", "damage": 18, "range": {"min": 0, "max": 4.2}, "gap": 1.4,
     "timeline": {"windup": 0.7, "active": 0.2, "recovery": 0.7, "shape": {"kind": "sector", "radius": 4.2, "angle": 140},
                  "damageScale": 1, "stagger": 30, "knockback": 2, "parryable": True}},
    {"id": "ring_expand", "delivery": "area", "aim": "self", "damage": 20, "range": {"min": 0, "max": 5.5}, "gap": 1.6,
     "timeline": {"windup": 1.0, "active": 0.15, "recovery": 0.8, "shape": {"kind": "sphere", "radius": 5.5},
                  "damageScale": 1, "stagger": 30, "knockback": 3, "parryable": False}},
    {"id": "ring_return", "delivery": "area", "aim": "self", "damage": 22, "range": {"min": 0, "max": 5}, "gap": 1.6,
     "timeline": {"windup": 0.9, "active": 0.15, "recovery": 0.9, "shape": {"kind": "sphere", "radius": 5},
                  "damageScale": 1, "stagger": 30, "knockback": 3, "parryable": False}},
    {"id": "bell_toll", "delivery": "projectile", "aim": "target", "damage": 9, "range": {"min": 5, "max": 24}, "gap": 1.8,
     "timeline": {"windup": 0.8, "active": 0.5, "recovery": 0.6, "shape": {"kind": "line", "length": 18, "radius": 0.6},
                  "damageScale": 1, "stagger": 8, "knockback": 0, "parryable": True},
     "projectile": {"speed": 12, "lifetime": 3, "count": 3, "spread": 20, "radius": 0.2, "windFactor": 1.5}}
  ],
  "worlds": ["world.pastoral"],
  "viewModes": ["overShoulder"],
  "boss": {"transitionDuration": 2, "phases": [
     {"healthThreshold": 1, "attacks": ["bell_swing", "ring_expand", "bell_toll"]},
     {"healthThreshold": 0.5, "attacks": ["bell_swing", "ring_expand", "ring_return", "bell_toll"],
      "gapScale": 0.8, "windupScale": 0.9, "summon": {"enemy": "enemy.fluff", "count": 3, "interval": 12, "maxAlive": 6}}
  ]}
}
ids = [e['id'] for e in data]
assert mu['id'] not in ids
data.append(mu)
open(p, 'w', encoding='utf-8', newline='').write(json.dumps(data, ensure_ascii=False, separators=(',', ':')))
print('main enemies appended', mu['id'])

# ---------- 2) crossing enemies.json: append enemy.boss.liu_bai before closing bracket ----------
p2 = 'game/Assets/StreamingAssets/Data/crossing/enemies.json'
text = open(p2, encoding='utf-8').read()
data2 = json.loads(text)
liu = {
  "id": "enemy.boss.liu_bai",
  "nameKey": "enemy.boss.liu_bai.name",
  "health": 1550,
  "poise": {"toughness": 130, "staggerDuration": 0.6, "staggerImmunity": 4, "recoveryDelay": 3, "recoveryPerSecond": 30},
  "movement": {"speed": 2.8},
  "attacks": [
    {"id": "blank_cut", "delivery": "melee", "aim": "target", "damage": 12, "range": {"min": 0, "max": 3.5}, "gap": 1.0,
     "timeline": {"windup": 0.6, "active": 0.15, "recovery": 0.6, "shape": {"kind": "sector", "radius": 3.8, "angle": 120},
                  "damageScale": 1, "stagger": 20, "knockback": 1, "parryable": True}},
    {"id": "blank_fan", "delivery": "area", "aim": "target", "damage": 16, "range": {"min": 0, "max": 16}, "gap": 1.6,
     "timeline": {"windup": 1.0, "active": 0.15, "recovery": 0.8, "shape": {"kind": "sector", "radius": 14, "angle": 90},
                  "damageScale": 1, "stagger": 18, "knockback": 1, "parryable": False}},
    {"id": "gap_narrow", "delivery": "area", "aim": "target", "damage": 14, "range": {"min": 0, "max": 18}, "gap": 1.4,
     "timeline": {"windup": 0.8, "active": 0.12, "recovery": 0.8, "shape": {"kind": "line", "length": 18, "radius": 0.75},
                  "damageScale": 1, "stagger": 15, "knockback": 0.5, "parryable": False}},
    {"id": "ink_lance", "delivery": "projectile", "aim": "target", "damage": 8, "range": {"min": 4, "max": 20}, "gap": 1.8,
     "timeline": {"windup": 0.7, "active": 0, "recovery": 0.5, "shape": {"kind": "line", "length": 16, "radius": 0.15},
                  "damageScale": 1, "stagger": 5, "knockback": 0, "parryable": True},
     "projectile": {"speed": 13, "lifetime": 2.5, "count": 3, "spread": 15, "radius": 0.15, "windFactor": 1}}
  ],
  "worlds": ["world.ink"],
  "viewModes": ["firstPerson"],
  "boss": {"transitionDuration": 1.5, "phases": [
     {"healthThreshold": 1, "attacks": ["blank_cut", "blank_fan", "ink_lance"]},
     {"healthThreshold": 0.5, "attacks": ["blank_cut", "blank_fan", "gap_narrow", "ink_lance"],
      "gapScale": 0.8, "windupScale": 0.9}
  ]}
}
assert all(e['id'] != liu['id'] for e in data2)
data2.append(liu)
# Rebuild whole file in the source's loose pretty style: dump with indent=2 is valid JSON.
open(p2, 'w', encoding='utf-8', newline='').write(json.dumps(data2, ensure_ascii=False, indent=2) + '\n')
print('crossing enemies appended', liu['id'])

# ---------- 3) run.json: layer 1 bossCandidates += mu_zhong ----------
p3 = 'game/Assets/StreamingAssets/Data/run.json'
run = json.loads(open(p3, encoding='utf-8').read())
l1 = run['layers'][0]['bossCandidates']
assert len(l1) == 1 and l1[0]['enemy'] == 'enemy.boss.scarecrow'
l1.append({"world": "world.pastoral", "viewMode": "overShoulder", "enemy": "enemy.boss.mu_zhong"})
open(p3, 'w', encoding='utf-8', newline='').write(json.dumps(run, ensure_ascii=False, indent=2) + '\n')
print('run.json layer1 candidates ->', [c['enemy'] for c in l1])
print('layer2 candidates untouched ->', [c['enemy'] for c in run['layers'][1]['bossCandidates']])
print('layer5 untouched ->', run['layers'][4]['bossCandidates'])
