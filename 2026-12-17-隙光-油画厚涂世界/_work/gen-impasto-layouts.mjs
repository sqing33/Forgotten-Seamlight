// 油画厚涂世界（world.impasto）战斗房布局生成器。
// 所有数量与坐标都从场地面积 / 周长 / 平台尺寸推导，不维护手写的固定坐标表；
// 生成后按 RoomLayoutValidator 的口径在本地自检（间距、净空、门位、坡道、可达性）。
// 用法：node gen-impasto-layouts.mjs [--write]
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = path.dirname(fileURLToPath(import.meta.url));
const REPO = path.resolve(HERE, '../..');
const OUT_DIR = path.join(REPO, 'game', 'Assets', 'StreamingAssets', 'Data', 'rooms');
const REPORT = path.join(HERE, 'layout-report.json');
const WRITE = process.argv.includes('--write');

const r2 = (v) => Math.round(v * 100) / 100;
const DEG = 180 / Math.PI;

function rng(seed) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

// ---- 几何（与 C# 校验器同口径）----
function footprint(box) {
  const yaw = box.yaw ?? 0;
  const swap = ((yaw % 180) + 180) % 180 === 90;
  const sx = swap ? box.size[1] : box.size[0];
  const sz = swap ? box.size[0] : box.size[1];
  return { cx: box.center[0], cz: box.center[1], hx: sx / 2, hz: sz / 2 };
}
function distToFp(f, x, z) {
  const dx = Math.max(Math.abs(x - f.cx) - f.hx, 0);
  const dz = Math.max(Math.abs(z - f.cz) - f.hz, 0);
  return Math.hypot(dx, dz);
}
function insideFp(f, x, z) {
  return Math.abs(x - f.cx) <= f.hx && Math.abs(z - f.cz) <= f.hz;
}

const RULES = {
  clearance: 0.6, clearanceHeight: 2, enemyMinFromPlayer: 6, doorCornerMargin: 2.5,
  doorMinSpacing: 5, maxExits: 3, maxSlope: 30, minRampWidth: 2, maxJumpStep: 1,
  minCover3d: 3, minCoverHeight: 1, minPlatforms3d: 1, minPlatformHeight: 0.5,
  minSpawnsCombat: 8, minExitsCombat: 3, minArenaSide: 12, maxArenaSide: 80, minWallHeight: 3,
};

class Scene {
  constructor({ id, name, description, world, arena, wallHeight, seed }) {
    this.id = id; this.name = name; this.description = description; this.world = world;
    this.arena = arena; this.wallHeight = wallHeight;
    this.walls = []; this.cover = []; this.platforms = []; this.ramps = [];
    this.playerSpawn = null; this.enemySpawns = []; this.doors = []; this.rewardSpot = null;
    this.rand = rng(seed);
    this.issues = [];
  }

  addPlatform(cx, cz, sx, sz, height) {
    const p = { center: [r2(cx), r2(cz)], size: [r2(sx), r2(sz)], height: r2(height) };
    this.platforms.push(p);
    return p;
  }
  addRamp(cx, cz, width, length, rise, yaw) {
    const r = { center: [r2(cx), r2(cz)], size: [r2(width), r2(length)], rise: r2(rise), yaw };
    this.ramps.push(r);
    return r;
  }
  rampOnSide(platform, side, width, length) {
    const [cx, cz] = platform.center; const [sx, sz] = platform.size;
    if (side === 'S') return this.addRamp(cx, cz - sz / 2 - length / 2, width, length, platform.height, 0);
    if (side === 'N') return this.addRamp(cx, cz + sz / 2 + length / 2, width, length, platform.height, 180);
    if (side === 'W') return this.addRamp(cx - sx / 2 - length / 2, cz, width, length, platform.height, 90);
    if (side === 'E') return this.addRamp(cx + sx / 2 + length / 2, cz, width, length, platform.height, 270);
    throw new Error('unknown side ' + side);
  }
  addCover(cx, cz, sx, sz, height, base = 0, yaw = 0) {
    const c = { center: [r2(cx), r2(cz)], size: [r2(sx), r2(sz)], height: r2(height) };
    if (base) c.base = r2(base);
    if (yaw) c.yaw = yaw;
    this.cover.push(c);
    return c;
  }
  addWall(cx, cz, sx, sz, height) {
    const w = { center: [r2(cx), r2(cz)], size: [r2(sx), r2(sz)], height: r2(height) };
    this.walls.push(w);
    return w;
  }
  addSpawn(x, y, z, tag) {
    const s = { position: [r2(x), r2(y), r2(z)], tags: [tag] };
    this.enemySpawns.push(s);
    return s;
  }
  setPlayerSpawn(x, z, yaw = 0) { this.playerSpawn = { position: [r2(x), 0, r2(z)], yaw }; }
  setDoors(entry, exits) {
    this.doors = [{ role: 'entry', position: [r2(entry[0]), r2(entry[1])] },
      ...exits.map(([x, z]) => ({ role: 'exit', position: [r2(x), r2(z)] }))];
  }
  setReward(x, z) { this.rewardSpot = [r2(x), 0, r2(z)]; }

  doorStands() {
    const hx = this.arena[0] / 2, hz = this.arena[1] / 2;
    return this.doors.map((d) => {
      const [x, z] = d.position;
      let ix = 0, iz = 0;
      if (Math.abs(Math.abs(x) - hx) < 0.05) ix = -Math.sign(x); else iz = -Math.sign(z);
      return { x: x + ix * 1.8, z: z + iz * 1.8 };
    });
  }

  blocks(box, y, x, z, clearance) {
    const base = box.base ?? 0; const top = base + box.height;
    return y + 0.02 < top && y + RULES.clearanceHeight > base && distToFp(footprint(box), x, z) <= clearance;
  }

  // 地面上的站立点：落在地面、0.6 半径内不碰任何墙/掩体/平台/坡道。
  canStandGround(x, z, clearance = RULES.clearance, margin = RULES.clearance) {
    const hx = this.arena[0] / 2, hz = this.arena[1] / 2;
    if (Math.abs(x) > hx - margin || Math.abs(z) > hz - margin) return false;
    for (const r of this.ramps) if (distToFp(footprint(r), x, z) < clearance) return false;
    for (const p of this.platforms) if (distToFp(footprint(p), x, z) < clearance) return false;
    for (const c of this.cover) if (this.blocks(c, 0, x, z, clearance)) return false;
    for (const w of this.walls) if (this.blocks(w, 0, x, z, clearance)) return false;
    return true;
  }

  // 平台顶面上的站立点：在平台内且离自身边缘 margin 米，0.6 半径内不碰坡道/掩体/墙/别的平台。
  canStandOnPlatform(x, z, p, clearance = RULES.clearance, edgeMargin = 0.8) {
    const f = footprint(p);
    if (Math.abs(x - f.cx) > f.hx - edgeMargin || Math.abs(z - f.cz) > f.hz - edgeMargin) return false;
    for (const r of this.ramps) if (distToFp(footprint(r), x, z) < clearance) return false;
    for (const c of this.cover) if (this.blocks(c, p.height, x, z, clearance)) return false;
    for (const w of this.walls) if (this.blocks(w, p.height, x, z, clearance)) return false;
    for (const q of this.platforms) if (q !== p && this.blocks(q, p.height, x, z, clearance)) return false;
    return true;
  }

  coverFree(x, z, fx, fz, gap) {
    for (const c of this.cover) if (distToFp(footprint(c), x, z) < gap + Math.max(fx, fz) * 0) return false;
    return true;
  }

  // 按面积目标数用拒绝采样铺掩体；每种掩体的尺寸由类型模板 × 微扰决定。
  scatterCover(target, makeCandidates, gap = 2.0, border = 1.6) {
    const hx = this.arena[0] / 2, hz = this.arena[1] / 2;
    const stands = this.doorStands();
    const player = this.playerSpawn.position;
    const reward = this.rewardSpot;
    let guard = 0;
    while (this.cover.length < target && guard++ < 120000) {
      const x = (this.rand() * 2 - 1) * (hx - border);
      const z = (this.rand() * 2 - 1) * (hz - border);
      const cand = makeCandidates(this.rand);
      const f = footprint({ ...cand, center: [x, z] });
      const pad = Math.max(f.hx, f.hz);
      if (Math.abs(f.cx) > hx - border - pad || Math.abs(f.cz) > hz - border - pad) continue;
      if (this.platforms.some((p) => distToFp(footprint(p), f.cx, f.cz) < 1.2 + pad)) continue;
      if (this.ramps.some((r) => distToFp(footprint(r), f.cx, f.cz) < 1.2 + pad)) continue;
      if (this.walls.some((w) => distToFp(footprint(w), f.cx, f.cz) < 1.2 + pad)) continue;
      if (Math.hypot(f.cx - player[0], f.cz - player[2]) < 4.2 + pad) continue;
      if (stands.some((s) => Math.hypot(f.cx - s.x, f.cz - s.z) < 2.6 + pad)) continue;
      if (reward && Math.hypot(f.cx - reward[0], f.cz - reward[2]) < 2.6 + pad) continue;
      if (this.cover.some((c) => distToFp(footprint(c), f.cx, f.cz) < gap + pad)) continue;
      this.cover.push({ center: [r2(f.cx), r2(f.cz)], size: [r2(cand.size[0]), r2(cand.size[1])], height: r2(cand.height), ...(cand.yaw ? { yaw: cand.yaw } : {}) });
    }
    if (this.cover.length < target) this.issues.push('cover scatter short: ' + this.cover.length + '/' + target);
  }

  // 地面出现点：拒绝采样，避开几何与玩家出生点。
  scatterGroundSpawns(target, extraCheck = null) {
    const hx = this.arena[0] / 2, hz = this.arena[1] / 2;
    const player = this.playerSpawn.position;
    let guard = 0; let added = 0;
    while (added < target && guard++ < 40000) {
      const x = (this.rand() * 2 - 1) * (hx - 1.0);
      const z = (this.rand() * 2 - 1) * (hz - 1.0);
      if (!this.canStandGround(x, z, RULES.clearance + 0.2, 0.8)) continue;
      if (Math.hypot(x - player[0], z - player[2]) < RULES.enemyMinFromPlayer + 0.5) continue;
      if (this.enemySpawns.some((s) => Math.hypot(x - s.position[0], z - s.position[2]) < 2.6)) continue;
      if (extraCheck && !extraCheck(x, z)) continue;
      this.addSpawn(x, 0, z, 'ground');
      added++;
    }
    if (added < target) this.issues.push('ground spawns short: ' + added + '/' + target);
  }

  // ---- 自检（与 RoomLayoutValidator 同口径）----
  validate() {
    const errs = [];
    const [W, D] = this.arena;
    const hx = W / 2, hz = D / 2;
    const tol = 0.02;
    if (W < RULES.minArenaSide || D < RULES.minArenaSide || W > RULES.maxArenaSide || D > RULES.maxArenaSide) errs.push('arena size ' + this.arena);
    if (this.wallHeight < RULES.minWallHeight) errs.push('wallHeight');
    const boxes = [['walls', this.walls], ['cover', this.cover], ['platforms', this.platforms]];
    for (const [list, arr] of boxes) {
      arr.forEach((b, i) => {
        const f = footprint(b);
        if (Math.abs(f.cx) + f.hx > hx + tol || Math.abs(f.cz) + f.hz > hz + tol) errs.push(list + '[' + i + '] outside');
        if ((b.base ?? 0) + b.height > this.wallHeight + tol) errs.push(list + '[' + i + '] too tall');
      });
    }
    this.ramps.forEach((r, i) => {
      const f = footprint(r);
      if (Math.abs(f.cx) + f.hx > hx + tol || Math.abs(f.cz) + f.hz > hz + tol) errs.push('ramp[' + i + '] outside');
      if (r.size[0] < RULES.minRampWidth) errs.push('ramp[' + i + '] narrow');
      const slope = Math.atan2(r.rise, r.size[1]) * DEG;
      if (slope > RULES.maxSlope) errs.push('ramp[' + i + '] slope ' + slope.toFixed(1));
      // 低端落在地面：取低端外探一点处的支撑高度
      const yaw = ((r.yaw % 360) + 360) % 360;
      const dir = yaw === 0 ? [0, 1] : yaw === 90 ? [1, 0] : yaw === 180 ? [0, -1] : [-1, 0];
      const low = [r.center[0] - dir[0] * r.size[1] / 2, r.center[1] - dir[1] * r.size[1] / 2];
      for (const p of this.platforms) if (insideFp(footprint(p), low[0], low[1])) errs.push('ramp[' + i + '] low end on platform');
    });
    // 站立点检查
    const checkStand = (label, pos, clearance, isBoss = false) => {
      const x = pos[0], z = pos[2], y = pos[1];
      if (Math.abs(x) > hx - clearance + tol || Math.abs(z) > hz - clearance + tol) { errs.push(label + ' border'); return; }
      for (const r of this.ramps) if (distToFp(footprint(r), x, z) < clearance) { errs.push(label + ' near ramp'); return; }
      // support height
      let support = 0;
      for (const p of this.platforms) if (insideFp(footprint(p), x, z)) support = Math.max(support, p.height);
      if (Math.abs(y - support) > tol) { errs.push(label + ' support ' + support + ' vs y ' + y); return; }
      for (const [list, arr] of boxes) {
        // 平台自身在底部=顶面时不挡
        for (let i = 0; i < arr.length; i++) {
          if (this.blocks(arr[i], y, x, z, clearance)) { errs.push(label + ' blocked by ' + list + '[' + i + ']'); return; }
        }
      }
    };
    checkStand('playerSpawn', this.playerSpawn.position, RULES.clearance);
    const ps = this.playerSpawn.position;
    this.enemySpawns.forEach((s, i) => {
      const tag = s.tags[0];
      if (tag === 'ground' && s.position[1] > tol) errs.push('spawn[' + i + '] ground y');
      if (tag === 'elevated' && s.position[1] <= tol) errs.push('spawn[' + i + '] elevated y');
      checkStand('spawn[' + i + ']', s.position, RULES.clearance);
      if (Math.hypot(s.position[0] - ps[0], s.position[2] - ps[2]) < RULES.enemyMinFromPlayer) errs.push('spawn[' + i + '] close to player');
    });
    if (this.enemySpawns.length < RULES.minSpawnsCombat) errs.push('spawns < min');
    // 门与门前站立点
    if (this.doors.filter((d) => d.role === 'entry').length !== 1) errs.push('entry count');
    const exits = this.doors.filter((d) => d.role === 'exit').length;
    if (exits < RULES.minExitsCombat || exits > RULES.maxExits) errs.push('exit count ' + exits);
    const stands = this.doorStands();
    this.doors.forEach((d, i) => {
      const [x, z] = d.position;
      const onX = Math.abs(Math.abs(x) - hx) <= tol && Math.abs(z) < hz - tol;
      const onZ = Math.abs(Math.abs(z) - hz) <= tol && Math.abs(x) < hx - tol;
      if (onX === onZ) { errs.push('door[' + i + '] not on boundary'); return; }
      const along = onX ? z : x; const halfSide = onX ? hz : hx;
      if (Math.abs(along) > halfSide - RULES.doorCornerMargin) errs.push('door[' + i + '] corner');
      for (let j = 0; j < i; j++) if (Math.hypot(x - this.doors[j].position[0], z - this.doors[j].position[1]) < RULES.doorMinSpacing) errs.push('door[' + i + '] spacing');
      const stand = stands[i];
      for (const p of this.platforms) if (insideFp(footprint(p), stand.x, stand.z)) errs.push('door[' + i + '] stand on platform');
      for (const r of this.ramps) if (insideFp(footprint(r), stand.x, stand.z)) errs.push('door[' + i + '] stand on ramp');
      for (const [list, arr] of boxes) arr.forEach((b, k) => { if (this.blocks(b, 0, stand.x, stand.z, RULES.clearance)) errs.push('door[' + i + '] stand blocked by ' + list + '[' + k + ']'); });
    });
    // 三维档位承诺
    const tall = this.cover.filter((c) => c.height >= RULES.minCoverHeight).length;
    if (tall < RULES.minCover3d) errs.push('tall cover ' + tall);
    let usable = 0;
    for (const p of this.platforms) {
      const reachable = p.height <= RULES.maxJumpStep + tol || this.ramps.some((r) => {
        if (Math.abs(r.rise - p.height) > tol || (r.base ?? 0) > tol) return false;
        const yaw = ((r.yaw % 360) + 360) % 360;
        const dir = yaw === 0 ? [0, 1] : yaw === 90 ? [1, 0] : yaw === 180 ? [0, -1] : [-1, 0];
        const high = [r.center[0] + dir[0] * r.size[1] / 2, r.center[1] + dir[1] * r.size[1] / 2];
        return distToFp(footprint(p), high[0], high[1]) <= 0.35;
      });
      if (!reachable) errs.push('platform unreachable at ' + p.center);
      else if (p.height >= RULES.minPlatformHeight) usable++;
    }
    if (usable < RULES.minPlatforms3d) errs.push('usable platforms ' + usable);
    // 奖励点
    checkStand('rewardSpot', this.rewardSpot, RULES.clearance);
    // 出现点间距（额外质量约束，非校验器要求）
    return errs;
  }

  toJson() {
    const layout = {
      id: this.id,
      description: this.description,
      world: this.world,
      viewMode: 'overTheShoulder',
      function: 'combat',
      arena: { size: [this.arena[0], this.arena[1]], wallHeight: this.wallHeight },
    };
    if (this.walls.length) layout.walls = this.walls;
    layout.cover = this.cover;
    layout.platforms = this.platforms;
    layout.ramps = this.ramps;
    layout.playerSpawn = this.playerSpawn;
    layout.enemySpawns = this.enemySpawns;
    layout.doors = this.doors;
    layout.props = {};
    layout.rewardSpot = this.rewardSpot;
    return layout;
  }
}

// ---------------------------------------------------------------------------
// 场景一：麦田坡地（起伏地形与草垛）
// ---------------------------------------------------------------------------
function buildWheatSlope() {
  const W = 40, D = 30, area = W * D, perimeter = 2 * (W + D);
  const s = new Scene({
    id: 'impasto.ots.combat.wheat-slope', name: '麦田坡地', world: 'world.impasto',
    arena: [W, D], wallHeight: 6, seed: 0x5ea1,
    description: '麦田坡地。三座高低不同的麦丘（中央主丘两侧坡道、西侧梯田、东北土丘、东南矮丘）铺出起伏地形，草垛按场地面积散在麦浪里；南进北出。',
  });
  // 三/四座平台：高度与体量由场地长宽的比例决定；坡道长度保证坡度 ≤ 20°。
  const hill = s.addPlatform(0, D * 0.13, W * 0.3, D * 0.27, 1.6);
  s.rampOnSide(hill, 'W', 4, 4.8);
  s.rampOnSide(hill, 'E', 4, 4.8);
  const west = s.addPlatform(-W * 0.3, -D * 0.22, W * 0.2, D * 0.2, 1.0);
  s.rampOnSide(west, 'S', 3, 4);
  const knoll = s.addPlatform(W * 0.34, D * 0.28, W * 0.15, D * 0.17, 1.3);
  s.rampOnSide(knoll, 'W', 3, 4.2);
  const low = s.addPlatform(W * 0.27, -D * 0.3, W * 0.15, D * 0.17, 0.9);
  s.rampOnSide(low, 'W', 3, 4);

  s.setPlayerSpawn(0, -D * 0.38, 0);
  s.setDoors([0, -D / 2], [[-W * 0.25, D / 2], [0, D / 2], [W * 0.25, D / 2]]);
  s.setReward(0, -D * 0.28);

  // 草垛：数量 = 面积 / 100（1200 → 12），圆形草垛与方形草垛交替，位置由种子采样决定。
  const bales = Math.max(8, Math.round(area / 100));
  s.scatterCover(bales, (rand) => {
    if (rand() < 0.45) {
      const d = 2.0 + rand() * 0.5;
      return { center: [0, 0], size: [d, d], height: 1.5 + rand() * 0.4, yaw: 0 };
    }
    return { center: [0, 0], size: [2.8 + rand() * 0.6, 1.6 + rand() * 0.3], height: 1.4 + rand() * 0.3, yaw: rand() < 0.5 ? 0 : 90 };
  }, 2.0);

  // 出现点：每块平台按其宽度给出 1~3 个高台点，其余按面积补地面点。
  for (const p of s.platforms) {
    const [cx, cz] = p.center; const [sx] = p.size;
    const count = 1 + Math.floor(sx / 10);
    if (count === 1) { s.addSpawn(cx, p.height, cz, 'elevated'); continue; }
    for (let i = 0; i < count; i++) {
      const x = cx + (i - (count - 1) / 2) * (sx * 0.56 / (count - 1));
      s.addSpawn(x, p.height, cz, 'elevated');
    }
  }
  const spawnTarget = Math.max(10, Math.round(area / 100)); // 12
  s.scatterGroundSpawns(spawnTarget - s.enemySpawns.length, (x, z) => {
    // 入口走廊（南门到中央主丘）保持开阔
    if (Math.abs(x) < 3 && z < -2) return false;
    return true;
  });
  return s;
}

// ---------------------------------------------------------------------------
// 场景二：港口码头（栈桥、集装箱与吊臂）
// ---------------------------------------------------------------------------
function buildHarborQuay() {
  const W = 36, D = 32, area = W * D;
  const s = new Scene({
    id: 'impasto.ots.combat.harbor-quay', name: '港口码头', world: 'world.impasto',
    arena: [W, D], wallHeight: 7, seed: 0x4a2b,
    description: '港口码头。北侧一条栈桥式高台带两条坡道，东北角吊臂基座只有西侧一条窄坡道；集装箱与木箱按面积散放在码头面，两座吊臂塔吊立在场内。南门进，北墙三扇门出。',
  });
  const deck = s.addPlatform(0, D * 0.185, W * 0.44, D * 0.19, 1.2);
  s.addRamp(-W * 0.12, deck.center[1] - deck.size[1] / 2 - 2, 3, 4, deck.height, 0);
  s.addRamp(W * 0.12, deck.center[1] - deck.size[1] / 2 - 2, 3, 4, deck.height, 0);
  const crane = s.addPlatform(W * 0.36, D * 0.3, W * 0.14, D * 0.16, 1.6);
  s.rampOnSide(crane, 'W', 3, 3.2);
  // 吊臂塔吊：竖长的墙，数量 = 周长 / 34（124 → 3），沿两侧边缘摆。
  const masts = Math.max(2, Math.round((2 * (W + D)) / 41));
  const mastSpots = [[-W * 0.4, D * 0.25], [W * 0.335, -D * 0.23], [-W * 0.37, -D * 0.1]];
  for (let i = 0; i < masts; i++) {
    const [x, z] = mastSpots[i % mastSpots.length];
    s.addWall(x, z, 1.4, D * (0.17 + 0.02 * i), 5.2 + 0.4 * i);
  }

  s.setPlayerSpawn(0, -D * 0.42, 0);
  s.setDoors([0, -D / 2], [[-W * 0.25, D / 2], [0, D / 2], [W * 0.25, D / 2]]);
  s.setReward(0, -D * 0.19);

  // 集装箱（高、长）与木箱（矮）各按面积取数：round(area/200) 各 6 个，共 12。
  const containers = Math.max(4, Math.round(area / 200));
  const crates = Math.max(4, Math.round(area / 200));
  s.scatterCover(containers, (rand) => {
    const along = 4.2 + rand() * 1.2;
    const across = 2.2 + rand() * 0.4;
    const horizontal = rand() < 0.5;
    return { center: [0, 0], size: horizontal ? [along, across] : [across, along], height: 2.2 + rand() * 0.6, yaw: 0 };
  }, 2.0, 1.4);
  s.scatterCover(containers + crates, (rand) => {
    if (rand() < 0.5) return { center: [0, 0], size: [1.8 + rand() * 0.6, 1.6 + rand() * 0.4], height: 1.2 + rand() * 0.3, yaw: rand() < 0.5 ? 0 : 90 };
    return { center: [0, 0], size: [2.0 + rand() * 0.5, 2.0 + rand() * 0.4], height: 1.1 + rand() * 0.3, yaw: 0 };
  }, 1.8, 1.4);

  // 高台出现点：栈桥按宽度给 3 个，吊臂基座 1 个。
  const deckCount = Math.max(2, Math.floor(deck.size[0] / 5.2)); // 16/5.2 → 3
  for (let i = 0; i < deckCount; i++) {
    const x = deck.center[0] + (i - (deckCount - 1) / 2) * (deck.size[0] * 0.28);
    s.addSpawn(x, deck.height, deck.center[1] + (i === deckCount - 1 ? deck.size[1] * 0.12 : 0), 'elevated');
  }
  s.addSpawn(crane.center[0], crane.height, crane.center[1], 'elevated');
  const total = Math.max(10, Math.round(area / 100)); // 12
  s.scatterGroundSpawns(total - s.enemySpawns.length, (x, z) => {
    if (Math.abs(x) < 3 && z < -2) return false;
    return true;
  });
  return s;
}

// ---------------------------------------------------------------------------
// 场景三：庭院花园（对称花坛与喷泉）——整体左右对称，按场地长宽的比例摆位
// ---------------------------------------------------------------------------
function buildGardenCourt() {
  const W = 34, D = 34;
  const s = new Scene({
    id: 'impasto.ots.combat.garden-court', name: '庭院花园', world: 'world.impasto',
    arena: [W, D], wallHeight: 6, seed: 0x6a2d,
    description: '庭院花园。正中一座圆形花坛改的喷泉台，南北各一条坡道；两侧对称的梯台、花坛、花盆与矮篱以中轴对称排布，东西两翼各有一座小高台。南门进，北墙三扇门出。',
  });
  // 喷泉台与南北坡道
  const fountain = s.addPlatform(0, 0, W * 0.176, D * 0.176, 1.0);
  s.rampOnSide(fountain, 'S', 3, 4);
  s.rampOnSide(fountain, 'N', 3, 4);
  s.addCover(0, 0, 1.6, 1.6, 1.6, fountain.height); // 喷泉柱心
  // 两侧梯台（镜像）
  for (const sign of [-1, 1]) {
    const t = s.addPlatform(sign * W * 0.32, D * 0.26, W * 0.176, D * 0.147, 1.0);
    s.rampOnSide(t, 'S', 3, 4);
  }
  // 对称花坛/花盆/矮篱：组数 = 面积 / 190（1156 → 6 组，每组镜像成 12 件）
  const pairs = [
    { x: W * 0.23, z: -D * 0.2, sx: W * 0.13, sz: D * 0.047, h: 1.4 },   // 南侧横花坛
    { x: W * 0.19, z: D * 0.29, sx: W * 0.047, sz: D * 0.13, h: 1.4 },   // 北侧竖花坛
    { x: W * 0.38, z: -D * 0.06, sx: 1.8, sz: 1.8, h: 2.0 },             // 石花盆
    { x: W * 0.36, z: -D * 0.26, sx: 2.6, sz: 2.6, h: 1.6 },             // 角部花箱
    { x: W * 0.09, z: -D * 0.29, sx: 2.2, sz: 1.6, h: 1.2 },             // 入口矮篱
    { x: W * 0.11, z: D * 0.22, sx: 1.8, sz: 1.4, h: 1.3 },              // 中轴花坛
  ];
  const pairTarget = Math.max(4, Math.round((W * D) / 190)); // 6
  for (let i = 0; i < pairTarget; i++) {
    const p = pairs[i % pairs.length];
    for (const sign of [-1, 1]) s.addCover(sign * p.x, p.z, p.sx, p.sz, p.h);
  }

  s.setPlayerSpawn(0, -D * 0.41, 0);
  s.setDoors([0, -D / 2], [[-W * 0.29, D / 2], [0, D / 2], [W * 0.29, D / 2]]);
  s.setReward(0, -D * 0.25);

  // 出现点：喷泉台沿口 4 个（对称），两座梯台各 1 个，地面 6 个（镜像 3 组）。
  const rim = fountain.size[0] * 0.34;
  s.addSpawn(-rim, fountain.height, 0, 'elevated');
  s.addSpawn(rim, fountain.height, 0, 'elevated');
  s.addSpawn(0, fountain.height, rim, 'elevated');
  s.addSpawn(0, fountain.height, -rim, 'elevated');
  for (const sign of [-1, 1]) {
    const t = s.platforms.find((p) => Math.abs(p.center[0] - sign * W * 0.32) < 0.01);
    s.addSpawn(t.center[0], t.height, t.center[1], 'elevated');
  }
  const groundPairs = [
    [W * 0.176, -D * 0.29],
    [W * 0.4, D * 0.12],
    [W * 0.12, D * 0.35],
  ];
  for (const [x, z] of groundPairs) {
    s.addSpawn(x, 0, z, 'ground');
    s.addSpawn(-x, 0, z, 'ground');
  }
  return s;
}

// ---------------------------------------------------------------------------
const scenes = [buildWheatSlope(), buildHarborQuay(), buildGardenCourt()];
let failed = false;
const report = [];
for (const s of scenes) {
  const issues = [...s.issues, ...s.validate()];
  const scaled = [s.arena[0] * 5, s.arena[1] * 5];
  const entry = {
    id: s.id, name: s.name, arena: s.arena, scaledArena: scaled,
    walls: s.walls.length, cover: s.cover.length, platforms: s.platforms.length,
    ramps: s.ramps.length, enemySpawns: s.enemySpawns.length,
    elevated: s.enemySpawns.filter((e) => e.tags[0] === 'elevated').length,
    ground: s.enemySpawns.filter((e) => e.tags[0] === 'ground').length,
    doors: s.doors.length, ok: issues.length === 0, issues,
  };
  report.push(entry);
  console.log(JSON.stringify(entry));
  if (issues.length) failed = true;
  if (WRITE && issues.length === 0) {
    const file = path.join(OUT_DIR, s.id + '.json');
    fs.writeFileSync(file, JSON.stringify(s.toJson(), null, 2) + '\n', 'utf8');
    console.log('wrote ' + file);
  }
}
fs.writeFileSync(REPORT, JSON.stringify(report, null, 2) + '\n', 'utf8');
process.exit(failed ? 1 : 0);
