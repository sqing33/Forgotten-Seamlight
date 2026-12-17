#!/usr/bin/env node
// 《遗忘：隙光》完整版 WP-20 听觉资产:全部由本脚本程序化合成(无第三方采样、无付费外部服务)。
// 用法: node tools/audio/generate-journey-audio.mjs
// 输出: game/Assets/Authored/Resources/JourneyAudio/world_{music,ambience}_<world>.wav 与 world_preview.wav
// 另写 _work/audio_features.json 供核对。
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const ROOT = path.resolve(__dirname, '..', '..');
const OUT = path.join(ROOT, 'game', 'Assets', 'Authored', 'Resources', 'JourneyAudio');
const WORK = path.join(ROOT, '_work');
const SR = 22050;
const TAU = Math.PI * 2;

const rng = (seed) => {
  let s = seed >>> 0 || 1;
  return () => {
    s ^= s << 13; s >>>= 0; s ^= s >>> 17; s ^= s << 5; s >>>= 0;
    return s / 4294967296;
  };
};
const note = (semitonesFromA4) => 440 * Math.pow(2, semitonesFromA4 / 12);
const clamp = (x, a, b) => Math.max(a, Math.min(b, x));
const lerp = (a, b, t) => a + (b - a) * t;

// 循环无缝化:把末尾 F 个采样等功率交叉淡入开头,循环长度减 F;首尾在时间上连续,不留残响/爆音。
function makeSeamless(buf, fadeSec) {
  const F = Math.min(buf.length >> 2, Math.round(fadeSec * SR));
  const M = buf.length - F;
  const out = new Float32Array(M);
  for (let i = 0; i < M; i++) out[i] = buf[i];
  for (let i = 0; i < F; i++) {
    const t = i / Math.max(1, F - 1);
    const a = Math.sin(t * Math.PI / 2), b = Math.cos(t * Math.PI / 2);
    out[i] = buf[i] * a + buf[M + i] * b;
  }
  return out;
}

function writeWav(file, samples) {
  const n = samples.length;
  const buf = Buffer.alloc(44 + n * 2);
  buf.write('RIFF', 0); buf.writeUInt32LE(36 + n * 2, 4); buf.write('WAVE', 8);
  buf.write('fmt ', 12); buf.writeUInt32LE(16, 16); buf.writeUInt16LE(1, 20);
  buf.writeUInt16LE(1, 22); buf.writeUInt32LE(SR, 24); buf.writeUInt32LE(SR * 2, 28);
  buf.writeUInt16LE(2, 32); buf.writeUInt16LE(16, 34);
  buf.write('data', 36); buf.writeUInt32LE(n * 2, 40);
  let mean = 0;
  for (let i = 0; i < n; i++) mean += samples[i];
  mean = n > 0 ? mean / n : 0;
  let peak = 0;
  for (let i = 0; i < n; i++) { samples[i] -= mean; peak = Math.max(peak, Math.abs(samples[i])); }
  const gain = peak > 0 ? 0.86 / peak : 0;
  for (let i = 0; i < n; i++) {
    const v = Math.round(clamp(samples[i] * gain, -1, 1) * 32767);
    buf.writeInt16LE(v, 44 + i * 2);
  }
  fs.writeFileSync(file, buf);
  return { peak, gain, frames: n, seconds: n / SR };
}

// 环形缓冲区:所有事件按循环长度取模叠加,首尾天然衔接。
function addLoop(buf, startSec, durSec, gen) {
  const N = buf.length;
  const start = Math.round(startSec * SR);
  const len = Math.max(1, Math.round(durSec * SR));
  for (let i = 0; i < len; i++) buf[(start + i) % N] += gen(i / SR, i / len);
}
function addLoopArr(buf, startSec, arr) {
  const N = buf.length;
  const start = Math.round(startSec * SR);
  for (let i = 0; i < arr.length; i++) buf[(start + i) % N] += arr[i];
}

// ---------- 单音与音色 ----------
function pluck(freq, dur, opts = {}) {
  const { decay = 3.2, bright = 0.55, harmonics = 7, attack = 0.004, detune = 0, bend = 0 } = opts;
  const len = Math.round(dur * SR);
  const out = new Float32Array(len);
  let phase = 0;
  for (let i = 0; i < len; i++) {
    const t = i / SR;
    const f = freq * (1 + detune) * (1 + bend * Math.exp(-t * 18));
    phase += TAU * f / SR;
    let v = 0;
    for (let h = 1; h <= harmonics; h++) {
      const env = Math.exp(-t * decay * (1 + 0.55 * (h - 1)));
      v += Math.sin(phase * h) * env * Math.pow(bright, h - 1) / h;
    }
    const a = clamp(t / attack, 0, 1);
    // 起音瞬态:极短噪声,给拨弦一点击弦感
    const click = t < 0.006 ? (Math.sin(phase * 11.3) * 0.25 * (1 - t / 0.006)) : 0;
    out[i] = (v + click) * a;
  }
  return out;
}

function organNote(freq, dur, attack = 0.35, release = 0.6, amp = 1) {
  const len = Math.round(dur * SR);
  const out = new Float32Array(len);
  const stops = [[1, 1.0], [2, 0.55], [3, 0.32], [4, 0.22], [6, 0.12], [8, 0.08]];
  for (let i = 0; i < len; i++) {
    const t = i / SR;
    let v = 0;
    for (const [mult, amp] of stops) {
      v += Math.sin(TAU * freq * mult * t) * amp;
    }
    let env = 1;
    if (t < attack) env = t / attack;
    if (t > dur - release) env = Math.max(0, (dur - t) / release);
    out[i] = v * env * amp;
  }
  return out;
}

function squareNote(freq, dur, duty = 0.25, decay = 0) {
  const len = Math.round(dur * SR);
  const out = new Float32Array(len);
  const period = SR / freq;
  for (let i = 0; i < len; i++) {
    const t = i / SR;
    const ph = (i % period) / period;
    let v = ph < duty ? 1 : -1;
    // 轻微量化感:4 级台阶
    v = Math.round(v * 2) / 2;
    out[i] = v * (decay > 0 ? Math.exp(-t * decay) : 1);
  }
  return out;
}

function triangleNote(freq, dur) {
  const len = Math.round(dur * SR);
  const out = new Float32Array(len);
  for (let i = 0; i < len; i++) {
    const ph = (i * freq / SR) % 1;
    out[i] = 4 * Math.abs(ph - 0.5) - 1;
  }
  return out;
}

// 连续铺底:频率吸附到循环长度整数周期,首尾无缝。
function snapFreq(freq, seconds) {
  const cycles = Math.max(1, Math.round(freq * seconds));
  return cycles / seconds;
}
function addDrone(buf, freq, amp, lfoRate = 0, lfoDepth = 0, phase0 = 0) {
  const N = buf.length;
  const seconds = N / SR;
  const f = snapFreq(freq, seconds);
  const cycles = Math.round(f * seconds);
  for (let i = 0; i < N; i++) {
    const t = i / SR;
    const lfo = lfoRate > 0 ? 1 - lfoDepth * (0.5 + 0.5 * Math.sin(TAU * lfoRate * t + phase0)) : 1;
    buf[i] += amp * lfo * Math.sin(TAU * cycles * i / N);
  }
}

// 循环噪声床:二阶低通/高通滤波,先预热一遍让首尾进入稳态。
function addFilteredNoise(buf, amp, seed, kind, cutoff, lfoRate = 0, lfoDepth = 0) {
  const N = buf.length;
  const r = rng(seed);
  const alpha = 1 - Math.exp(-TAU * cutoff / SR);
  let lp = 0;
  const warm = Math.min(N, SR * 2);
  for (let i = 0; i < warm; i++) lp += alpha * ((r() * 2 - 1) - lp);
  for (let i = 0; i < N; i++) {
    const x = r() * 2 - 1;
    lp += alpha * (x - lp);
    let v = kind === 'low' ? lp : kind === 'high' ? x - lp : lp;
    const t = i / SR;
    const lfo = lfoRate > 0 ? 1 - lfoDepth * (0.5 + 0.5 * Math.sin(TAU * lfoRate * t)) : 1;
    buf[i] += amp * lfo * v;
  }
}

// 平滑(环形)一阶低通,用于噪声之上的音色整形
function smoothLoop(buf, cutoff) {
  const alpha = 1 - Math.exp(-TAU * cutoff / SR);
  let y = buf[buf.length - 1];
  for (let pass = 0; pass < 2; pass++) {
    for (let i = 0; i < buf.length; i++) {
      y += alpha * (buf[i] - y);
      if (pass === 1) buf[i] = y;
    }
  }
}

// ---------- 六世界音乐 ----------
function musicPastoral() {
  // D 大调五声;96 BPM;8 小节=20 秒;拨弦琶音+暖垫+木鱼
  const bpm = 96, beats = 32, seconds = beats * 60 / bpm;
  const N = Math.round(seconds * SR), buf = new Float32Array(N);
  const beat = 60 / bpm;
  const r = rng(101);
  addDrone(buf, note(-31), 0.055, 0.1, 0.45, 0.3);     // D3 暖垫
  addDrone(buf, note(-24), 0.035, 0.125, 0.5, 1.1);     // A3
  addDrone(buf, note(-19), 0.025, 0.15, 0.55, 2.0);     // D4
  addFilteredNoise(buf, 0.012, 102, 'low', 420, 0.1, 0.5);
  addFilteredNoise(buf, 0.022, 103, 'high', 2600, 0.25, 0.5);
  const prog = [
    [note(-31), note(-24), note(-19)],   // D  (D3 A3 D4)
    [note(-24), note(-17), note(-12)],   // G  (G3 B3 E4? 用 G 大调五声: G3 B3 D4)
    [note(-22), note(-15), note(-10)],   // Bm (B2 F#3 B3)
    [note(-26), note(-19), note(-14)],   // A  (A2 E3 A3)
  ];
  prog[1] = [note(-28), note(-21), note(-16)]; // G2 D3 G3
  prog[2] = [note(-26), note(-19), note(-14)]; // 让和声更接近 D 五声
  prog[3] = [note(-26), note(-19), note(-12)];
  const arp = [note(-7), note(-2), note(2), note(4), note(2), note(-2), note(-5), note(-7)]; // D4 E4 F#4 A4 ...
  arp[6] = note(-4); // B4? 重新校准:使用五声 D E F# A B
  const pent = [note(-7), note(-5), note(-2), note(2), note(4)]; // D4 E4 F#4 A4 B4
  for (let bar = 0; bar < 8; bar++) {
    const t0 = bar * 4 * beat;
    const chord = prog[bar % 4];
    for (const f of chord) addLoopArr(buf, t0, organNote(f, 4 * beat, 0.5, 0.9, 0.14));
    for (let i = 0; i < 8; i++) {
      const f = pent[(i * 2 + bar * 3) % pent.length];
      addLoopArr(buf, t0 + i * beat * 0.5, pluck(f, 0.75, { decay: 4.2, bright: 0.66, harmonics: 8 }).map((v) => v * 1.15));
    }
    // 轻笛旋律
    const mel = [pent[(bar * 2) % 5], pent[(bar * 2 + 2) % 5], pent[(bar * 2 + 4) % 5], pent[(bar * 2 + 1) % 5]];
    for (let i = 0; i < 4; i++) {
      const f = mel[i];
      addLoop(buf, t0 + i * beat, beat * 0.9, (t) => (Math.sin(TAU * f * t) + 0.35 * Math.sin(TAU * f * 2 * t)) * Math.min(1, t / 0.06) * Math.exp(-t * 1.2) * 0.62);
    }
    // 木鱼在 2、4 拍
    for (const b of [1, 3]) {
      addLoop(buf, t0 + b * beat, 0.12, (t) => Math.sin(TAU * 620 * t) * Math.exp(-t * 42) * 0.5);
    }
  }
  // 低音
  for (let bar = 0; bar < 8; bar++) {
    const t0 = bar * 4 * beat;
    const bass = note([-31, -28, -26, -26][bar % 4]);
    addLoopArr(buf, t0, organNote(bass, 4 * beat, 0.05, 0.5, 0.12));
  }
  return buf;
}

function musicInk() {
  // A 羽五声;66 BPM;6 小节(24 拍)=21.82 秒;稀疏古筝拨弦+低吟+偶发钵
  const bpm = 66, beats = 24, seconds = beats * 60 / bpm;
  const N = Math.round(seconds * SR), buf = new Float32Array(N);
  const beat = 60 / bpm;
  addDrone(buf, note(-36), 0.16, 0.08, 0.5, 0.2);       // A2
  addDrone(buf, note(-29), 0.09, 0.11, 0.55, 1.7);      // E3
  addDrone(buf, note(-24), 0.05, 0.15, 0.4, 2.6);       // A3
  addFilteredNoise(buf, 0.008, 201, 'low', 260, 0.09, 0.6);
  const pent = [note(-12), note(-9), note(-7), note(-5), note(-2)]; // A3 C4 D4 E4 G4
  const phrases = [
    [[0, 0], [1.5, 2], [3, 4], [4.5, 11]],
    [[8, 0], [9.5, 1], [12, 3], [14, 12]],
    [[16, 4], [18, 2], [19.5, 0], [21, 13]],
  ];
  for (let bar = 0; bar < 6; bar++) {
    const t0 = bar * 4 * beat;
    const pattern = phrases[bar % 3];
    for (const [b, idx] of pattern) {
      const f = idx >= 10 ? pent[(idx + bar) % pent.length] * 0.5 : pent[idx % pent.length];
      addLoopArr(buf, t0 + b * beat, pluck(f, 2.4, { decay: 1.7, bright: 0.42, harmonics: 8, bend: 0.012 }));
    }
    if (bar % 2 === 0) {
      // 低钵
      addLoop(buf, t0, 3.5, (t) => {
        const v = Math.sin(TAU * 110 * t) + 0.4 * Math.sin(TAU * 220.5 * t) + 0.2 * Math.sin(TAU * 331 * t);
        return v * Math.min(1, t / 0.02) * Math.exp(-t * 1.5) * 0.35;
      });
    }
  }
  return buf;
}

function musicPapercut() {
  // G 大调五声;120 BPM;8 小节=16 秒;明亮木琴连奏+纸片沙锤+手鼓
  const bpm = 120, beats = 32, seconds = beats * 60 / bpm;
  const N = Math.round(seconds * SR), buf = new Float32Array(N);
  const beat = 60 / bpm;
  const r = rng(301);
  const pent = [note(-5), note(-3), note(0), note(2), note(4), note(7)]; // G4 A4 B4 D5 E5 G5
  addDrone(buf, note(-29), 0.03, 0.125, 0.4, 0.4);
  addDrone(buf, note(-24), 0.02, 0.25, 0.45, 1.0);
  for (let bar = 0; bar < 8; bar++) {
    const t0 = bar * 4 * beat;
    const root = [note(-29), note(-25), note(-22), note(-27)][bar % 4]; // G2 C3 D3 E2->D3
    addLoopArr(buf, t0, organNote(root, 4 * beat, 0.03, 0.25, 0.12));
    // 16 分木琴固定音型
    const pattern = [0, 2, 4, 2, 1, 3, 5, 3, 0, 2, 4, 2, 1, 3, 5, 4];
    for (let i = 0; i < 16; i++) {
      const f = pent[pattern[(i + bar * 2) % 16]];
      addLoop(buf, t0 + i * beat * 0.25, 0.28, (t) => {
        const env = Math.exp(-t * 26);
        const marimba = Math.sin(TAU * f * t) + 0.5 * Math.sin(TAU * f * 4 * t) + 0.18 * Math.sin(TAU * f * 6 * t);
        return marimba * env * 0.78;
      });
      // 纸片/沙锤
      addLoop(buf, t0 + i * beat * 0.25, 0.06, (t) => {
        const n = r() * 2 - 1;
        return n * Math.exp(-t * 90) * (i % 4 === 0 ? 0.5 : 0.28);
      });
    }
    // 手鼓 1、3 拍
    for (const b of [0, 2]) {
      addLoop(buf, t0 + b * beat, 0.22, (t) => Math.sin(TAU * 115 * t) * Math.exp(-t * 24) * 0.55);
    }
    // 旋律每 2 小节制
    if (bar % 2 === 0) {
      const mel = [3, 4, 5, 4, 2, 3, 4, 3];
      for (let i = 0; i < 8; i++) {
        if (bar === 4 && i > 5) continue;
        const f = pent[mel[i]] * 2;
        addLoop(buf, t0 + i * beat * 0.5, 0.22, (t) => Math.sin(TAU * f * t) * Math.exp(-t * 18) * 0.25);
      }
    }
  }
  return buf;
}

function musicStainedGlass() {
  // D 多利亚;60 BPM;6 小节 24 拍=24 秒;管风琴长和弦+高音钟琴
  const bpm = 60, bars = 6, seconds = bars * 4;
  const N = Math.round(seconds * SR), buf = new Float32Array(N);
  const beat = 1;
  const chords = [
    [note(-31), note(-28), note(-24), note(-19)],       // Dm: D3 F3 A3 D4
    [note(-33), note(-29), note(-24), note(-17)],       // C:  C3 E3 A3 C4 -> 用 C 多利亚
    [note(-36), note(-31), note(-26), note(-21)],       // G:  G2 D3 G3 B3? 简化为五度叠置
    [note(-31), note(-28), note(-24), note(-19)],
  ];
  chords[1] = [note(-33), note(-29), note(-24), note(-17)];
  chords[2] = [note(-36), note(-31), note(-26), note(-21)];
  for (let bar = 0; bar < bars; bar++) {
    const t0 = bar * 4 * beat;
    const chord = chords[bar % 4];
    for (const f of chord) addLoopArr(buf, t0, organNote(f, 4 * beat, 0.45, 0.8, 0.62));
    // 高音钟琴
    for (let k = 0; k < 4; k++) {
      const f = [note(14), note(19), note(17), note(14)][(k + bar) % 4]; // D5? 实际高八度区间
      addLoop(buf, t0 + k * beat, 1.6, (t) => (Math.sin(TAU * f * t) + 0.3 * Math.sin(TAU * f * 2.01 * t)) * Math.exp(-t * 2.6) * 0.42);
    }
  }
  // 人声式长垫(Ah)
  addDrone(buf, note(-19), 0.05, 0.125, 0.35, 0.2);
  addDrone(buf, note(-12), 0.035, 0.1667, 0.35, 1.2);
  addFilteredNoise(buf, 0.01, 401, 'high', 1800, 0.25, 0.5);
  return buf;
}

function musicPixel() {
  // E 大调;150 BPM;8 小节 32 拍=12.8 秒;方波主旋律+三角波低音+噪声鼓
  const bpm = 150, beats = 32, seconds = beats * 60 / bpm;
  const N = Math.round(seconds * SR), buf = new Float32Array(N);
  const beat = 60 / bpm;
  const r = rng(501);
  const scale = [note(-5), note(-3), note(-1), note(2), note(4), note(7)]; // E4 F#4 G#4 B4 C#5 E5
  const roots = [note(-29), note(-26), note(-22), note(-24)]; // E2? 按八度
  const bassRoots = [note(-29), note(-26), note(-24), note(-31)]; // E2 A2 B2? 用 E A B D? 简化 E A B E
  bassRoots[2] = note(-22); // B2? note(-22)=B2? 实际 note(-24)=C3; 调整下面直接写频率
  const bassFreqs = [82.41, 110.0, 123.47, 82.41]; // E2 A2 B2 E2
  for (let bar = 0; bar < 8; bar++) {
    const t0 = bar * 4 * beat;
    // 低音 8 分音符三角波
    for (let i = 0; i < 8; i++) {
      const f = bassFreqs[bar % 4] * (i % 2 === 0 ? 1 : 1.5);
      addLoopArr(buf, t0 + i * beat * 0.5, triangleNote(f, beat * 0.42).map((v) => v * 0.4));
    }
    // 方波主旋律 16 分音符
    const mel = [0, 2, 4, 2, 1, 3, 5, 3, 0, 2, 4, 5, 3, 2, 1, 0];
    for (let i = 0; i < 16; i++) {
      const f = scale[mel[(i + bar * 3) % 16]] * 2;
      addLoop(buf, t0 + i * beat * 0.25, 0.105, (t) => {
        const ph = ((t * f) % 1);
        const sq = Math.round((ph < 0.25 ? 1 : -1) * 2) / 2;
        return sq * Math.exp(-t * 6) * 0.3;
      });
    }
    // 鼓:底鼓与噪声军鼓/踩镲
    for (let b = 0; b < 4; b++) {
      if (b === 0 || b === 2) {
        addLoop(buf, t0 + b * beat, 0.16, (t) => Math.sin(TAU * (120 - 400 * t) * t) * Math.exp(-t * 26) * 0.55);
      }
      if (b === 1 || b === 3) {
        addLoop(buf, t0 + b * beat, 0.12, (t) => (r() * 2 - 1) * Math.exp(-t * 38) * 0.35);
      }
    }
    for (let i = 0; i < 8; i++) {
      addLoop(buf, t0 + i * beat * 0.5, 0.04, (t) => (r() * 2 - 1) * Math.exp(-t * 110) * 0.12);
    }
  }
  return buf;
}

function musicUkiyo() {
  // E 都节音阶(咪呀子);84 BPM;6 小节 24 拍=17.14 秒;筝拨弦+太鼓+尺八
  const bpm = 84, beats = 24, seconds = beats * 60 / bpm;
  const N = Math.round(seconds * SR), buf = new Float32Array(N);
  const beat = 60 / bpm;
  const scale = [note(-5), note(-4), note(-2), note(-1), note(0), note(7)]; // E4 F4 A4 B4 C5 E5
  addDrone(buf, note(-41), 0.13, 0.1, 0.5, 0.3); // E2
  addFilteredNoise(buf, 0.01, 601, 'low', 300, 0.12, 0.5);
  for (let bar = 0; bar < 6; bar++) {
    const t0 = bar * 4 * beat;
    // 太鼓:强拍 1 与弱拍 2.5/4
    for (const [b, amp] of [[0, 0.95], [1.5, 0.55], [3, 0.75]]) {
      addLoop(buf, t0 + b * beat, 0.35, (t) => {
        const f = 95 * Math.exp(-t * 9) + 52;
        return Math.sin(TAU * f * t) * Math.exp(-t * 13) * amp;
      });
    }
    // 筝固定句
    const seq = [[0, 0], [0.5, 1], [1, 2], [2, 4], [2.5, 3], [3, 2]];
    for (const [b, idx] of seq) {
      const f = scale[(idx + bar) % 5];
      addLoopArr(buf, t0 + b * beat, pluck(f, 1.6, { decay: 2.3, bright: 0.42, harmonics: 8, bend: 0.02 }).map((v) => v * 0.8));
    }
    // 尺八长音(breath + vibrato)
    const fl = scale[(bar * 2 + 2) % 5];
    addLoop(buf, t0 + 1 * beat, 2.5 * beat, (t, k) => {
      const vib = 1 + 0.006 * Math.sin(TAU * 5.2 * t);
      const env = Math.min(1, t / 0.18) * Math.min(1, (2.5 * beat - t) / 0.3);
      const breath = Math.sin(TAU * fl * vib * t) * 0.5 + Math.sin(TAU * fl * 2 * t) * 0.12;
      return breath * env * 0.35;
    });
  }
  return buf;
}

// ---------- 六世界环境声 ----------
function ambPastoral() {
  // 微风 + 鸟鸣
  const seconds = 16, N = Math.round(seconds * SR), buf = new Float32Array(N);
  addFilteredNoise(buf, 0.35, 701, 'low', 320, 0.0625, 0.55);
  addFilteredNoise(buf, 0.06, 702, 'high', 2400, 0.1875, 0.4);
  const r = rng(703);
  for (let k = 0; k < 14; k++) {
    const t0 = r() * seconds;
    const base = 1900 + r() * 1500;
    const chirps = 2 + Math.floor(r() * 3);
    for (let c = 0; c < chirps; c++) {
      addLoop(buf, t0 + c * 0.14, 0.12, (t) => {
        const f = base * (1 + 0.35 * Math.sin(Math.PI * t / 0.12) + 0.05 * Math.sin(TAU * 42 * t));
        return Math.sin(TAU * f * t) * Math.sin(Math.PI * t / 0.12) * 0.22;
      });
    }
  }
  return buf;
}

function ambInk() {
  // 水滴 + 墨池暗流 + 远处磬
  const seconds = 16, N = Math.round(seconds * SR), buf = new Float32Array(N);
  addFilteredNoise(buf, 0.36, 801, 'low', 170, 0.09375, 0.5);
  const r = rng(802);
  for (let k = 0; k < 12; k++) {
    const t0 = r() * seconds;
    const f0 = 480 + r() * 360;
    addLoop(buf, t0, 0.35, (t) => {
      const f = f0 * Math.exp(-t * 8) + 180;
      return Math.sin(TAU * f * t) * Math.exp(-t * 18) * 0.32;
    });
  }
  for (const t0 of [2.5, 9.5]) {
    addLoop(buf, t0, 4.0, (t) => (Math.sin(TAU * 220 * t) + 0.35 * Math.sin(TAU * 441.5 * t) + 0.15 * Math.sin(TAU * 662 * t)) * Math.min(1, t / 0.04) * Math.exp(-t * 1.1) * 0.25);
  }
  return buf;
}

function ambPapercut() {
  // 纸张翻动 + 剪刀开合 + 轻敲桌面
  const seconds = 16, N = Math.round(seconds * SR), buf = new Float32Array(N);
  const r = rng(901);
  // 翻纸:带 8Hz 摆动的带通噪声
  addFilteredNoise(buf, 0.22, 902, 'mid', 1400, 0.5, 0.7);
  addFilteredNoise(buf, 0.1, 903, 'high', 3200, 0.75, 0.8);
  for (let k = 0; k < 20; k++) {
    const t0 = r() * seconds;
    addLoop(buf, t0, 0.05, (t) => (r() * 2 - 1) * Math.exp(-t * 160) * 0.5);
  }
  for (let k = 0; k < 10; k++) {
    const t0 = r() * seconds;
    addLoop(buf, t0, 0.14, (t) => Math.sin(TAU * 420 * t) * Math.exp(-t * 55) * 0.35);
  }
  return buf;
}

function ambStainedGlass() {
  // 教堂空气 + 管风琴泛音共鸣 + 高音闪烁 + 远钟
  const seconds = 16, N = Math.round(seconds * SR), buf = new Float32Array(N);
  addFilteredNoise(buf, 0.09, 1001, 'low', 500, 0.0625, 0.4);
  addDrone(buf, note(-43), 0.12, 0.0625, 0.35, 0.2);
  addDrone(buf, note(-36), 0.08, 0.125, 0.4, 1.0);
  addDrone(buf, note(-19), 0.03, 0.25, 0.5, 0.5);
  for (const [f, ph] of [[note(2), 0.1], [note(7), 1.2], [note(10), 2.4]]) {
    addDrone(buf, f, 0.14, 0.1875, 0.75, ph);
  }
  for (const [t0, f] of [[1.5, note(14)], [6.5, note(19)], [11.5, note(16)]]) {
    addLoop(buf, t0, 3.2, (t) => (Math.sin(TAU * f * t) + 0.4 * Math.sin(TAU * f * 2.756 * t)) * Math.exp(-t * 1.3) * 0.4);
  }
  return buf;
}

function ambPixel() {
  // CRT 嗡鸣 + 8-bit 提示音碎片 + 数字静电
  const seconds = 16, N = Math.round(seconds * SR), buf = new Float32Array(N);
  addDrone(buf, 60, 0.16, 0, 0);
  addDrone(buf, 120, 0.09, 0.0625, 0.3, 0.4);
  addDrone(buf, 180, 0.05, 0.125, 0.3, 1.1);
  addFilteredNoise(buf, 0.06, 1101, 'high', 4200, 0.5, 0.5);
  const r = rng(1102);
  for (let k = 0; k < 16; k++) {
    const t0 = r() * seconds;
    const f = [784, 988, 1175, 1319, 1568][Math.floor(r() * 5)];
    const dur = 0.06 + r() * 0.08;
    addLoop(buf, t0, dur, (t) => {
      const ph = (t * f) % 1;
      return (ph < 0.5 ? 1 : -1) * Math.exp(-t * 22) * 0.22;
    });
  }
  for (let k = 0; k < 22; k++) {
    const t0 = r() * seconds;
    addLoop(buf, t0, 0.03, (t) => (r() * 2 - 1) * Math.exp(-t * 180) * 0.3);
  }
  return buf;
}

function ambUkiyo() {
  // 海浪涌退 + 木鱼/梆子 + 海风
  const seconds = 16, N = Math.round(seconds * SR), buf = new Float32Array(N);
  addFilteredNoise(buf, 0.5, 1201, 'low', 480, 0.1875, 0.78);
  addFilteredNoise(buf, 0.18, 1202, 'mid', 1100, 0.25, 0.95);
  addDrone(buf, note(-12), 0.03, 0.125, 0.6, 0.8); // 海风细线
  const r = rng(1203);
  for (let k = 0; k < 6; k++) {
    const t0 = r() * seconds;
    addLoop(buf, t0, 0.2, (t) => (Math.sin(TAU * 740 * t) + 0.5 * Math.sin(TAU * 1140 * t)) * Math.exp(-t * 46) * 0.45);
  }
  return buf;
}

// ---------- 事件音:世界预告 ----------
function eventWorldPreview() {
  const seconds = 1.25, N = Math.round(seconds * 44100), buf = new Float32Array(N);
  const sr = 44100;
  const step = 0.26;
  const fs = [196.0, 293.66, 392.0, 587.33];
  for (let k = 0; k < fs.length; k++) {
    const f = fs[k];
    const start = Math.round(k * step * sr);
    const len = Math.round((seconds - k * step) * sr);
    for (let i = 0; i < len && start + i < N; i++) {
      const t = i / sr;
      const env = Math.min(1, t / 0.025) * Math.exp(-t * (2.6 + k * 0.4));
      const v = Math.sin(TAU * f * t) + 0.35 * Math.sin(TAU * f * 2 * t) + 0.2 * Math.sin(TAU * f * 3 * t);
      buf[start + i] += v * env * 0.42;
    }
  }
  // 气流铺底
  for (let i = 0; i < N; i++) {
    const t = i / sr;
    buf[i] += Math.sin(TAU * 98 * t) * Math.sin(Math.PI * t / seconds) * 0.12;
  }
  return { buf, sr };
}

// ---------- WAV 写出(支持自定义采样率) ----------
function writeWavAt(file, samples, sr) {
  const n = samples.length;
  const buf = Buffer.alloc(44 + n * 2);
  buf.write('RIFF', 0); buf.writeUInt32LE(36 + n * 2, 4); buf.write('WAVE', 8);
  buf.write('fmt ', 12); buf.writeUInt32LE(16, 16); buf.writeUInt16LE(1, 20);
  buf.writeUInt16LE(1, 22); buf.writeUInt32LE(sr, 24); buf.writeUInt32LE(sr * 2, 28);
  buf.writeUInt16LE(2, 32); buf.writeUInt16LE(16, 34);
  buf.write('data', 36); buf.writeUInt32LE(n * 2, 40);
  let mean = 0;
  for (let i = 0; i < n; i++) mean += samples[i];
  mean = n > 0 ? mean / n : 0;
  let peak = 0;
  for (let i = 0; i < n; i++) { samples[i] -= mean; peak = Math.max(peak, Math.abs(samples[i])); }
  const gain = peak > 0 ? 0.88 / peak : 0;
  for (let i = 0; i < n; i++) {
    const v = Math.round(clamp(samples[i] * gain, -1, 1) * 32767);
    buf.writeInt16LE(v, 44 + i * 2);
  }
  fs.writeFileSync(file, buf);
  return { peak, gain, seconds: n / sr };
}

// ---------- 特征分析(与测试口径一致) ----------
function readWavMono(file) {
  const b = fs.readFileSync(file);
  if (b.toString('ascii', 0, 4) !== 'RIFF' || b.toString('ascii', 8, 12) !== 'WAVE') throw new Error('not wav ' + file);
  let p = 12, fmt = null, data = null;
  while (p + 8 <= b.length) {
    const id = b.toString('ascii', p, p + 4), size = b.readUInt32LE(p + 4);
    if (id === 'fmt ') fmt = { channels: b.readUInt16LE(p + 10), sr: b.readUInt32LE(p + 12), bits: b.readUInt16LE(p + 22) };
    if (id === 'data') data = b.subarray(p + 8, p + 8 + size);
    p += 8 + size + (size & 1);
  }
  const n = Math.floor(data.length / 2 / fmt.channels);
  const out = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    let s = 0;
    for (let c = 0; c < fmt.channels; c++) s += data.readInt16LE((i * fmt.channels + c) * 2);
    out[i] = s / fmt.channels / 32768;
  }
  return { samples: out, sr: fmt.sr, channels: fmt.channels, bits: fmt.bits };
}
function fftMag(re, im) {
  const n = re.length;
  for (let i = 1, j = 0; i < n; i++) {
    let bit = n >> 1;
    for (; j & bit; bit >>= 1) j ^= bit;
    j ^= bit;
    if (i < j) { const tr = re[i]; re[i] = re[j]; re[j] = tr; const ti = im[i]; im[i] = im[j]; im[j] = ti; }
  }
  for (let len = 2; len <= n; len <<= 1) {
    const ang = -TAU / len;
    const wr = Math.cos(ang), wi = Math.sin(ang);
    for (let i = 0; i < n; i += len) {
      let cr = 1, ci = 0;
      for (let k = 0; k < len / 2; k++) {
        const ur = re[i + k], ui = im[i + k];
        const vr = re[i + k + len / 2] * cr - im[i + k + len / 2] * ci;
        const vi = re[i + k + len / 2] * ci + im[i + k + len / 2] * cr;
        re[i + k] = ur + vr; im[i + k] = ui + vi;
        re[i + k + len / 2] = ur - vr; im[i + k + len / 2] = ui - vi;
        const nr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = nr;
      }
    }
  }
}
function analyze(samples, sr) {
  const n = samples.length, seconds = n / sr;
  let sum = 0, peak = 0, zc = 0, prev = 0, stepSum = 0;
  for (let i = 0; i < n; i++) {
    const v = samples[i]; sum += v * v; peak = Math.max(peak, Math.abs(v));
    if (i > 0 && ((v >= 0) !== (prev >= 0))) zc++;
    if (i > 0) stepSum += Math.abs(v - prev);
    prev = v;
  }
  const rms = Math.sqrt(sum / n);
  const zcr = zc / seconds;
  const meanStep = stepSum / Math.max(1, n - 1);
  const seamStep = Math.abs(samples[0] - samples[n - 1]);
  // 频谱
  const F = 1024, frames = 48;
  const mag = new Float64Array(F / 2);
  const win = new Float64Array(F);
  for (let i = 0; i < F; i++) win[i] = 0.5 - 0.5 * Math.cos(TAU * i / (F - 1));
  for (let k = 0; k < frames; k++) {
    const start = Math.floor((n - F) * (k / (frames - 1 || 1)));
    const re = new Float64Array(F), im = new Float64Array(F);
    for (let i = 0; i < F; i++) re[i] = samples[(start + i) % n] * win[i];
    fftMag(re, im);
    for (let b = 1; b < F / 2; b++) mag[b] += Math.hypot(re[b], im[b]);
  }
  let msum = 0, csum = 0, low = 0, high = 0;
  for (let b = 1; b < F / 2; b++) {
    const f = b * sr / F, m = mag[b];
    msum += m; csum += f * m;
    if (f < 300) low += m * m;
    if (f > 1500) high += m * m;
  }
  let e2 = 0;
  for (let b = 1; b < F / 2; b++) e2 += mag[b] * mag[b];
  // 起音密度:256 窗、128 跳
  const W = 256, H = 128;
  const ens = [];
  for (let s = 0; s + W <= n; s += H) {
    let e = 0;
    for (let i = 0; i < W; i++) e += samples[s + i] * samples[s + i];
    ens.push(Math.sqrt(e / W));
  }
  const maxE = Math.max(...ens);
  let onsets = 0;
  for (let i = 1; i < ens.length; i++) {
    if (ens[i] > 1.8 * ens[i - 1] && ens[i] > 0.12 * maxE) onsets++;
  }
  return {
    seconds: +seconds.toFixed(3), rms: +rms.toFixed(4), peak: +peak.toFixed(4),
    zcr: +zcr.toFixed(1), centroid: +(csum / msum).toFixed(1),
    lowRatio: +(low / e2).toFixed(3), highRatio: +(high / e2).toFixed(3), crest: +(peak / rms).toFixed(2),
    onsetRate: +(onsets / seconds).toFixed(2),
    seamStep: +seamStep.toFixed(4), meanStep: +meanStep.toFixed(4),
  };
}

// ---------- 生成 ----------
fs.mkdirSync(OUT, { recursive: true });
fs.mkdirSync(WORK, { recursive: true });
const music = { pastoral: musicPastoral, ink: musicInk, papercut: musicPapercut, stainedglass: musicStainedGlass, pixel: musicPixel, ukiyo: musicUkiyo };
const amb = { pastoral: ambPastoral, ink: ambInk, papercut: ambPapercut, stainedglass: ambStainedGlass, pixel: ambPixel, ukiyo: ambUkiyo };
const report = {};
for (const [name, fn] of Object.entries(music)) {
  const file = path.join(OUT, `world_music_${name}.wav`);
  const info = writeWav(file, makeSeamless(fn(), 0.25));
  const parsed = readWavMono(file);
  report['world_music_' + name] = { ...info, ...analyze(parsed.samples, parsed.sr) };
}
for (const [name, fn] of Object.entries(amb)) {
  const file = path.join(OUT, `world_ambience_${name}.wav`);
  const info = writeWav(file, makeSeamless(fn(), 0.5));
  const parsed = readWavMono(file);
  report['world_ambience_' + name] = { ...info, ...analyze(parsed.samples, parsed.sr) };
}
{
  const { buf, sr } = eventWorldPreview();
  const file = path.join(OUT, 'world_preview.wav');
  const info = writeWavAt(file, buf, sr);
  const parsed = readWavMono(file);
  report.world_preview = { ...info, ...analyze(parsed.samples, parsed.sr) };
}
fs.writeFileSync(path.join(WORK, 'audio_features.json'), JSON.stringify(report, null, 2));
console.log(JSON.stringify(report, null, 1));

// 归一化特征距离(仅打印,阈值在测试里独立给出)
function minDistance(keys) {
  const dims = ['rms', 'zcr', 'centroid', 'lowRatio', 'highRatio', 'onsetRate', 'crest'];
  const vals = keys.map((k) => dims.map((d) => report[k][d]));
  const mins = dims.map((_, j) => Math.min(...vals.map((v) => v[j])));
  const maxs = dims.map((_, j) => Math.max(...vals.map((v) => v[j])));
  const norm = vals.map((v) => v.map((x, j) => (maxs[j] - mins[j] > 1e-9 ? (x - mins[j]) / (maxs[j] - mins[j]) : 0)));
  let min = Infinity, pair = null;
  for (let a = 0; a < keys.length; a++) for (let b = a + 1; b < keys.length; b++) {
    let d = 0;
    for (let j = 0; j < dims.length; j++) d += (norm[a][j] - norm[b][j]) ** 2;
    d = Math.sqrt(d / dims.length);
    if (d < min) { min = d; pair = [keys[a], keys[b]]; }
  }
  return { min: +min.toFixed(3), pair };
}
console.log('MUSIC_MIN_DIST', JSON.stringify(minDistance(Object.keys(report).filter((k) => k.startsWith('world_music_')))));
console.log('AMB_MIN_DIST', JSON.stringify(minDistance(Object.keys(report).filter((k) => k.startsWith('world_ambience_')))));
