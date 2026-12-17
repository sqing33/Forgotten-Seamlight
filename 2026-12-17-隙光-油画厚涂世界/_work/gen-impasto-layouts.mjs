// 油画厚涂世界（world.impasto）战斗房布局生成器。
// 所有数量与坐标都从场地面积 / 周长 / 平台尺寸推导，不维护手写的固定坐标表；
// 掩体先按圈层（出生点前弧、中场环、外环）成簇布置，让放大后玩家周围 30~40 米内也有掩体，
// 剩余的按面积/周长目标数补采样；生成后按 RoomLayoutValidator 的口径在本地自检（间距、净空、门位、坡道、可达性），
// 另加质量约束：掩体互不重叠、不压平台/坡道、不堵出生点/门位/奖励点。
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
function fpGap(a, b) {
  const dx = Math.max(Math.abs(a.cx - b.cx) - a.hx - b.hx, 0);
  const dz = Math.max(Math.abs(a.cz - b.cz) - a.hz - b.hz, 0);
  return Math.hypot(dx, dz);
}

const RULES = {
  clearance: 0.6, clearanceHeight: 2, enemyMinFromPlayer: 6, doorCornerMargin: 2.5,
  doorMinSpacing: 5, maxExits: 3, maxSlope: 30, minRampWidth: 2, maxJumpStep: 1,
  minCover3d: 3, minCoverHeight: 1, minPlatforms3d: 1, minPlatformHeight: 0.5,
  minSpawnsCombat: 8, minExitsCombat: 3, minArenaSide: 12, maxArenaSide: 80, minWallHeight: 3,
};

// 质量约束（生成口径，比 C# 校验器更严一点，保证放大后不挤、不堵）。
const QUALITY = {
  border: 1.5,          // 掩体离围墙的最小净空（基础尺寸，米）
  coverGap: 1.0,        // 相邻掩体之间的最小净空
  geomPad: 0.8,         // 掩体离平台/坡道/塔吊的最小净空
  playerPad: 1.5,       // 掩体离玩家出生点的最小净空
  standPad: 1.0,        // 掩体离门前站立点的最小净空
  rewardPad: 1.2,       // 掩体离奖励点的最小净空
  clusterRadius: 2.8,   // 一簇掩体的散布半径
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
  pushCover(cand) {
    const c = {
      center: [r2(cand.center[0]), r2(cand.center[1])],
      size: [r2(cand.size[0]), r2(cand.size[1])],
      height: r2(cand.height),
    };
    if (cand.base) c.base = r2(cand.base);
    if (cand.yaw) c.yaw = cand.yaw;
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

  // ---- 掩体布置 ----

  // 掩体候选是否合法：边界、平台/坡道/塔吊净空、玩家出生点/门前站立点/奖励点净空、与已有掩体间距。
  coverAllowed(cand, opts = {}) {
    const o = { ...QUALITY, ...opts };
    const f = footprint(cand);
    const hx = this.arena[0] / 2, hz = this.arena[1] / 2;
    if (Math.abs(f.cx) + f.hx > hx - o.border || Math.abs(f.cz) + f.hz > hz - o.border) return false;
    for (const p of this.platforms) if (fpGap(f, footprint(p)) < o.geomPad) return false;
    for (const r of this.ramps) if (fpGap(f, footprint(r)) < o.geomPad) return false;
    for (const w of this.walls) if (fpGap(f, footprint(w)) < o.geomPad) return false;
    const player = this.playerSpawn.position;
    if (distToFp(f, player[0], player[2]) < o.playerPad) return false;
    const reward = this.rewardSpot;
    if (reward && distToFp(f, reward[0], reward[2]) < o.rewardPad) return false;
    for (const s of this.doorStands()) if (distToFp(f, s.x, s.z) < o.standPad) return false;
    for (const c of this.cover) if (fpGap(f, footprint(c)) < o.coverGap) return false;
    return true;
  }

  // 掩体目标数：同时受面积与周长约束（×5 后面积 ×25、周长 ×5，数量随房间变大而增加）。
  coverTarget(gapArea = 48, gapPerimeter = 7) {
    const [W, D] = this.arena;
    return Math.max(10, Math.round((W * D) / gapArea), Math.ceil((2 * (W + D)) / gapPerimeter));
  }

  groundSitesUsable(sites) {
    const hx = this.arena[0] / 2, hz = this.arena[1] / 2;
    const player = this.playerSpawn.position;
    const reward = this.rewardSpot;
    return sites.filter((site) => {
      if (Math.abs(site.x) > hx - 1.2 || Math.abs(site.z) > hz - 1.2) return false;
      if (Math.hypot(site.x - player[0], site.z - player[2]) < 3.0) return false;
      if (reward && Math.hypot(site.x - reward[0], site.z - reward[2]) < 1.4) return false;
      for (const p of this.platforms) if (insideFp(footprint(p), site.x, site.z)) return false;
      for (const r of this.ramps) if (insideFp(footprint(r), site.x, site.z)) return false;
      for (const w of this.walls) if (insideFp(footprint(w), site.x, site.z)) return false;
      return true;
    });
  }

  // 出生点前方扇形：以玩家出生点为圆心、min(W,D)*radiusFactor 为半径，朝北（+z）展开 5 个簇位。
  spawnArcSites(radiusFactor = 0.21) {
    const [W, D] = this.arena;
    const player = this.playerSpawn.position;
    const radius = Math.min(W, D) * radiusFactor;
    return [-95, -48, 0, 48, 95].map((deg) => {
      const a = (deg * Math.PI) / 180;
      return { x: player[0] + Math.sin(a) * radius, z: player[2] + Math.cos(a) * radius };
    });
  }

  // 椭圆环上的簇位：按椭圆参数角均分，offsetDeg 让环位错开坐标轴与门位。
  ringSites(rxFactor, rzFactor, count, offsetDeg = 22) {
    const [W, D] = this.arena;
    const out = [];
    for (let i = 0; i < count; i++) {
      const a = ((offsetDeg + (i * 360) / count) * Math.PI) / 180;
      out.push({ x: Math.cos(a) * W * rxFactor, z: Math.sin(a) * D * rzFactor });
    }
    return out;
  }

  // 在簇位附近撒 count 件掩体：每次在簇半径内随机取点 + 用掩体模板生成尺寸。
  placeCluster(site, makeCandidates, count, opts = {}, limit = Infinity) {
    const o = { ...QUALITY, ...opts };
    let placed = 0;
    for (let attempt = 0; attempt < 90 && placed < count && this.cover.length < limit; attempt++) {
      const r = o.clusterRadius * (0.3 + 0.7 * this.rand());
      const a = this.rand() * Math.PI * 2;
      const cand = makeCandidates(this.rand);
      cand.center = [site.x + Math.cos(a) * r, site.z + Math.sin(a) * r];
      if (!this.coverAllowed(cand, o)) continue;
      this.pushCover(cand);
      placed++;
    }
    return placed;
  }

  placeCoverClusters(sites, makeCandidates, perCluster, opts = {}, limit = Infinity) {
    const usable = this.groundSitesUsable(sites);
    let placed = 0;
    for (const site of usable) {
      if (this.cover.length >= limit) break;
      placed += this.placeCluster(site, makeCandidates, perCluster, opts, limit);
    }
    return placed;
  }

  // 按目标数补采样：簇已铺满就地返回；不够时全场地拒绝采样补足。
  scatterCover(target, makeCandidates, opts = {}) {
    const o = { ...QUALITY, ...opts };
    const hx = this.arena[0] / 2, hz = this.arena[1] / 2;
    const usable = this.cover.filter((c) => !c.base);
    let guard = 0;
    while (usable.length < target && guard++ < 120000) {
      const cand = makeCandidates(this.rand);
      cand.center = [
        (this.rand() * 2 - 1) * (hx - o.border),
        (this.rand() * 2 - 1) * (hz - o.border),
      ];
      if (!this.coverAllowed(cand, o)) continue;
      this.pushCover(cand);
      usable.push(cand);
    }
    if (usable.length < target) this.issues.push('cover short: ' + usable.length + '/' + target);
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

    // 质量约束：掩体不互相重叠、不压平台/坡道、不堵出生点/奖励点/门前站立点（平台上的构件除外）。
    for (let i = 0; i < this.cover.length; i++) {
      const c = this.cover[i];
      if (c.base) continue;
      const f = footprint(c);
      if (distToFp(f, ps[0], ps[2]) < 1.2) errs.push('cover[' + i + '] too close to player');
      if (this.rewardSpot && distToFp(f, this.rewardSpot[0], this.rewardSpot[2]) < 0.8) errs.push('cover[' + i + '] blocks reward');
      for (const p of this.platforms) if (fpGap(f, footprint(p)) < 0.5) errs.push('cover[' + i + '] overlaps platform');
      for (const r of this.ramps) if (fpGap(f, footprint(r)) < 0.5) errs.push('cover[' + i + '] overlaps ramp');
      for (let k = 0; k < stands.length; k++) if (distToFp(f, stands[k].x, stands[k].z) < 0.9) errs.push('cover[' + i + '] blocks door[' + k + ']');
      for (let j = 0; j < i; j++) {
        if (fpGap(f, footprint(this.cover[j])) < 0.6) errs.push('cover[' + i + '] overlaps cover[' + j + ']');
      }
    }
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

// 圈层掩体布置：出生点前弧（5 簇）→ 中场环（按周长/24 取簇数）→ 外环（按周长/48 取簇数），
// 每簇 2 件；铺到目标数为止，不足由 scatterCover 补采样。
function layoutCoverClusters(s, makeCandidates, opts = {}) {
  const [W, D] = s.arena;
  const perimeter = 2 * (W + D);
  const target = s.coverTarget();
  const midCount = Math.max(4, Math.round(perimeter / 24));
  const outerCount = Math.max(2, Math.round(perimeter / 48));
  const spawnSites = s.spawnArcSites(0.21);
  const midSites = s.ringSites(0.26, 0.26, midCount, 22);
  const outerSites = s.ringSites(0.4, 0.39, outerCount, 90);
  const placed = s.placeCoverClusters(spawnSites, makeCandidates, 2, opts, target)
    + s.placeCoverClusters(midSites, makeCandidates, 2, opts, target)
    + s.placeCoverClusters(outerSites, makeCandidates, 2, opts, target);
  s.scatterCover(target, makeCandidates, opts);
  return { target, placed };
}

// ---------------------------------------------------------------------------
// 场景一：麦田坡地（起伏地形与草垛）
// ---------------------------------------------------------------------------
function buildWheatSlope() {
  const W = 40, D = 30, area = W * D, perimeter = 2 * (W + D);
  const s = new Scene({
    id: 'impasto.ots.combat.wheat-slope', name: '麦田坡地', world: 'world.impasto',
    arena: [W, D], wallHeight: 6, seed: 0x5ea1,
    description: '麦田坡地。四座高低不同的麦丘（中央主丘西东两条坡道、西侧梯田、东北土丘、东南矮丘）铺出起伏地形；草垛按场地面积与周长定目标数，先在出生点前方、中场与外圈成簇摆放，再补采样散在麦浪里；南进北出。',
  });
  // 平台：高度与体量由场地长宽的比例决定；坡道长度保证坡度 ≤ 20°。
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

  // 草垛：圆形草垛与方形草垛交替，每簇 2 件，目标数 = max(10, round(area/48), ceil(perimeter/7))。
  const makeBale = (rand) => {
    if (rand() < 0.45) {
      const d = 2.0 + rand() * 0.5;
      return { center: [0, 0], size: [d, d], height: 1.5 + rand() * 0.4, yaw: 0 };
    }
    return { center: [0, 0], size: [2.8 + rand() * 0.6, 1.6 + rand() * 0.3], height: 1.4 + rand() * 0.3, yaw: rand() < 0.5 ? 0 : 90 };
  };
  layoutCoverClusters(s, makeBale);

  // 出现点：每块平台按其宽度给出 1~2 个高台点，其余按面积补地面点。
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
  s.meta = { area, perimeter, spawnTarget };
  return s;
}

// ---------------------------------------------------------------------------
// 场景二：港口码头（栈桥、集装箱与吊臂）
// ---------------------------------------------------------------------------
function buildHarborQuay() {
  const W = 36, D = 32, area = W * D, perimeter = 2 * (W + D);
  const s = new Scene({
    id: 'impasto.ots.combat.harbor-quay', name: '港口码头', world: 'world.impasto',
    arena: [W, D], wallHeight: 7, seed: 0x4a2b,
    description: '港口码头。北侧一条栈桥式高台带两条坡道，东北角吊臂基座只有西侧一条窄坡道；集装箱与木箱按面积与周长定目标数，在出生点前方、中场与外圈成簇散放，两座吊臂塔吊立在场内。南门进，北墙三扇门出。',
  });
  const deck = s.addPlatform(0, D * 0.185, W * 0.44, D * 0.19, 1.2);
  s.addRamp(-W * 0.12, deck.center[1] - deck.size[1] / 2 - 2, 3, 4, deck.height, 0);
  s.addRamp(W * 0.12, deck.center[1] - deck.size[1] / 2 - 2, 3, 4, deck.height, 0);
  const crane = s.addPlatform(W * 0.36, D * 0.3, W * 0.14, D * 0.16, 1.6);
  s.rampOnSide(crane, 'W', 3, 3.2);
  // 吊臂塔吊：竖长的墙，数量 = 周长 / 41（136 → 3），沿两侧边缘摆。
  const masts = Math.max(2, Math.round((2 * (W + D)) / 41));
  const mastSpots = [[-W * 0.4, D * 0.25], [W * 0.335, -D * 0.23], [-W * 0.37, -D * 0.1]];
  for (let i = 0; i < masts; i++) {
    const [x, z] = mastSpots[i % mastSpots.length];
    s.addWall(x, z, 1.4, D * (0.17 + 0.02 * i), 5.2 + 0.4 * i);
  }

  s.setPlayerSpawn(0, -D * 0.42, 0);
  s.setDoors([0, -D / 2], [[-W * 0.25, D / 2], [0, D / 2], [W * 0.25, D / 2]]);
  s.setReward(0, -D * 0.19);

  // 集装箱（高、长）约 1/3、木箱约 2/3，成簇摆放，目标数 = max(10, round(area/48), ceil(perimeter/7))。
  const makeCargo = (rand) => {
    const roll = rand();
    if (roll < 0.34) {
      const along = 4.2 + rand() * 0.9;
      const across = 2.1 + rand() * 0.4;
      const horizontal = rand() < 0.5;
      return { center: [0, 0], size: horizontal ? [along, across] : [across, along], height: 2.1 + rand() * 0.5, yaw: 0 };
    }
    if (roll < 0.67) {
      return { center: [0, 0], size: [1.6 + rand() * 0.5, 1.5 + rand() * 0.4], height: 1.2 + rand() * 0.3, yaw: rand() < 0.5 ? 0 : 90 };
    }
    return { center: [0, 0], size: [1.9 + rand() * 0.4, 1.9 + rand() * 0.3], height: 1.1 + rand() * 0.3, yaw: 0 };
  };
  layoutCoverClusters(s, makeCargo, { border: 1.4, clusterRadius: 3.2 });

  // 高台出现点：栈桥按宽度给 3 个，吊臂基座 1 个。
  const deckCount = Math.max(2, Math.floor(deck.size[0] / 5.2)); // 15.84/5.2 → 3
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
  s.meta = { area, perimeter, spawnTarget: total };
  return s;
}

// ---------------------------------------------------------------------------
// 场景三：庭院花园（对称花坛与喷泉）——整体左右对称，按场地长宽的比例摆位
// ---------------------------------------------------------------------------
function buildGardenCourt() {
  const W = 34, D = 34, area = W * D, perimeter = 2 * (W + D);
  const s = new Scene({
    id: 'impasto.ots.combat.garden-court', name: '庭院花园', world: 'world.impasto',
    arena: [W, D], wallHeight: 6, seed: 0x6a2d,
    description: '庭院花园。正中一座圆形花坛改的喷泉台，南北各一条坡道；两侧对称的梯台与 12 组镜像花坛/花盆/矮篱（含出生点正前方一对、中场、两翼、北侧与南北角）以中轴对称排布，东西两翼各有一座小高台。南门进，北墙三扇门出。',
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

  s.setPlayerSpawn(0, -D * 0.41, 0);
  s.setDoors([0, -D / 2], [[-W * 0.29, D / 2], [0, D / 2], [W * 0.29, D / 2]]);
  s.setReward(0, -D * 0.25);

  // 12 组镜像花坛/花盆/矮篱（24 件）＋ 喷泉柱 = 25 件，满足覆盖目标 max(10, round(area/48), ceil(perimeter/7)) = 24。
  const pairs = [
    { x: W * 0.225, z: -D * 0.2, sx: W * 0.13, sz: D * 0.047, h: 1.4 },   // 1 南侧横花坛
    { x: W * 0.178, z: D * 0.29, sx: W * 0.047, sz: D * 0.13, h: 1.4 },    // 2 北侧竖花坛
    { x: W * 0.38, z: -D * 0.06, sx: 1.8, sz: 1.8, h: 2.0 },                 // 3 石花盆
    { x: W * 0.36, z: -D * 0.26, sx: 2.6, sz: 2.6, h: 1.6 },                 // 4 角部花箱
    { x: W * 0.09, z: -D * 0.29, sx: 2.2, sz: 1.6, h: 1.2 },                 // 5 入口矮篱
    { x: W * 0.097, z: D * 0.22, sx: 1.6, sz: 1.4, h: 1.3 },                 // 6 中轴花坛
    { x: W * 0.1, z: -D * 0.21, sx: 1.8, sz: 1.2, h: 1.3 },                  // 7 出生点正前方矮篱（约 7.7m 基础 / ×5 后 38m）
    { x: W * 0.2, z: -D * 0.04, sx: 1.6, sz: 1.6, h: 1.4 },                  // 8 中场内圈花坛
    { x: W * 0.42, z: D * 0.12, sx: 1.5, sz: 1.5, h: 1.5 },                  // 9 两翼花盆
    { x: W * 0.29, z: D * 0.385, sx: 1.8, sz: 1.6, h: 1.4 },                 // 10 北侧花坛
    { x: W * 0.31, z: -D * 0.36, sx: 1.8, sz: 1.8, h: 1.5 },                 // 11 南角花箱
    { x: W * 0.16, z: -D * 0.39, sx: 1.6, sz: 1.2, h: 1.3 },                 // 12 近出生点花坛
  ];
  const pairTarget = Math.max(4, Math.round(area / 96)); // 12 组（每组 2 件）
  for (let i = 0; i < Math.min(pairTarget, pairs.length); i++) {
    const p = pairs[i];
    for (const sign of [-1, 1]) {
      const cand = { center: [sign * p.x, p.z], size: [p.sx, p.sz], height: p.h, yaw: 0 };
      if (!s.coverAllowed(cand)) {
        s.issues.push('garden pair ' + (i + 1) + ' sign ' + sign + ' not allowed at ' + r2(sign * p.x) + ',' + r2(p.z));
        continue;
      }
      s.pushCover(cand);
    }
  }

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
    [W * 0.17, D * 0.04],
    [W * 0.24, D * 0.08],
  ];
  for (const [x, z] of groundPairs) {
    s.addSpawn(x, 0, z, 'ground');
    s.addSpawn(-x, 0, z, 'ground');
  }
  s.meta = { area, perimeter, spawnTarget: 12 };
  return s;
}

// ---------------------------------------------------------------------------
const scenes = [buildWheatSlope(), buildHarborQuay(), buildGardenCourt()];
let failed = false;
const report = [];
for (const s of scenes) {
  const issues = [...s.issues, ...s.validate()];
  const scaled = [s.arena[0] * 5, s.arena[1] * 5];
  const player = s.playerSpawn.position;
  const near8 = s.cover.filter((c) => Math.hypot(c.center[0] - player[0], c.center[1] - player[2]) <= 8).length;
  const entry = {
    id: s.id, name: s.name, arena: s.arena, scaledArena: scaled,
    walls: s.walls.length, cover: s.cover.length, coverTarget: s.coverTarget(),
    platforms: s.platforms.length, ramps: s.ramps.length,
    enemySpawns: s.enemySpawns.length,
    elevated: s.enemySpawns.filter((e) => e.tags[0] === 'elevated').length,
    ground: s.enemySpawns.filter((e) => e.tags[0] === 'ground').length,
    doors: s.doors.length, coverWithin8mBase: near8,
    ok: issues.length === 0, issues,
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
