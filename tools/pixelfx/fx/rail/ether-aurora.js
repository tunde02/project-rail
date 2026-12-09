// project-rail 희귀 풍경 "에테르 오로라 커튼". 게임이 밤하늘에 이 시트 2~3장을 위상·좌우를 달리해 띄운다.
// 수직 빛살이 늘어진 커튼 여러 겹: 아랫단(밑단)은 에메랄드·시안 심지로 밝게 타고, 위로 갈수록 자수정 보라·남보라로
// 천천히 흩어진다. 접힌 자리에 빛이 겹쳐 가장 밝고, 빛살 다발이 커튼을 따라 흘러간다.
// 배경(별·하늘)은 칠하지 않고, 캔버스 네 변 모두에서 빛과 색이 0으로 잦아들어 사각 테두리가 보이지 않는다.
// 커튼을 따라 걸으며 빛살을 열마다 쌓고, 번진 빛을 계단 색으로 나누는 방식은 pixelfx weather/aurora.js를 따랐고,
// 그 띠 빛(흰 심지 → 짙은 색 계단, 위에 얹는 빛)은 Sprite Fusion의 holy light
// (https://www.spritefusion.com/pixel-art-vfx/holy-light), MIT License, Copyright (c) 2026 Hugo Duprez 를 따랐다.
import { fit, clamp, smooth, mix, TAU } from "../../core/index.js";
import { clip, rows, box, field, sample } from "../weather/_lib.js";

export const meta = {
  name: "Ether aurora curtain",
  desc: "Layered curtains of vertical rays: an emerald-cyan hem burning bright, rays rising into amethyst and indigo, folds that glow, light drifting along. Fades out on all four sides.",
  tags: ["weather", "aurora", "sky", "night", "ether", "loop"],
  size: [320, 112],
  origin: [160, 96],
  duration: 4,
  loop: true,
  fps: 12,
  bg: "sky",
  options: {
    palette: ["#06201e", "#0b3e3a", "#13685c", "#1c9a80", "#38cca6", "#8cf0d4", "#e0fff6"],
    upper: ["#100a2a", "#22164e", "#3a2282", "#5a36b0", "#8460d8", "#b89af0", "#ece2ff"],
    seed: 4,
  },
};

const D = 4, W = 320, H = 112, X0 = -160, Y0 = -96, BAY = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5].map((v) => (v + 0.5) / 16);
const I = new Float32Array(W * H), HV = new Float32Array(W * H), BL = new Float32Array(W * H), TMP = new Float32Array(W * H);

// 밑단(v = 0)에서 빛살 위(v = 1)까지의 빛: 밝은 밑단, 버티는 몸통, 위로 옅어지는 빛살(1/200 간격 표)
const PROF = Float32Array.from({ length: 201 }, (_, i) => {
  const v = i / 200;
  return v < 0.04 ? 2.4 : v < 0.24 ? 1.15 - v : (1 - v) ** 1.6 * 0.88;
});

// 번짐: 반지름 r 상자 흐림(가로, 세로)
function blur(src, dst, r) {
  const n = 2 * r + 1;
  for (let y = 0; y < H; y++) {
    let acc = 0;
    const o = y * W;
    for (let x = -r; x < W + r; x++) {
      if (x + r < W) acc += src[o + Math.min(W - 1, x + r)];
      if (x - r - 1 >= 0) acc -= src[o + x - r - 1];
      if (x >= 0 && x < W) TMP[o + x] = acc / n;
    }
  }
  for (let x = 0; x < W; x++) {
    let acc = 0;
    for (let y = -r; y < H + r; y++) {
      if (y + r < H) acc += TMP[Math.min(H - 1, y + r) * W + x];
      if (y - r - 1 >= 0) acc -= TMP[(y - r - 1) * W + x];
      if (y >= 0 && y < H) dst[y * W + x] = acc / n;
    }
  }
}
// 한 루프에 c바퀴(정수)라 이음매가 없다
const cyc = (t, c, ph = 0) => (TAU * c * t) / D + ph;

// 네 변 감쇠: 좌우 끝 56 px, 위 끝 26 px, 아래 끝(레일 쪽 여백) 12 px 안에서 0이 된다
const edge = (x, y) => smooth(X0, X0 + 56, x) * (1 - smooth(-X0 - 56, -X0, x)) * smooth(Y0, Y0 + 26, y) * (1 - smooth(4, 16, y));

// 커튼(뒤에서 앞으로): 걸린 높이, 기울기, 출렁임, 접힘, 빛살 높이, 세기, 범위, 색 치우침(hue > 0이면 보랏빛 쪽)
const CURTAINS = [
  { y: -50, slope: -0.05, amp: 5, lam: 190, fold: 9, flam: 140, height: 34, k: 0.55, s0: -150, s1: 150, rip: 1, c: [1, 1, 2], hue: 0.45 },
  { y: -26, slope: 0.09, amp: 7, lam: 230, fold: 12, flam: 160, height: 58, k: 1.35, s0: -140, s1: 135, rip: 1.6, c: [1, 1, 2], hue: 0 },
  { y: -12, slope: -0.04, amp: 3, lam: 130, fold: 7, flam: 100, height: 16, k: 0.38, s0: -130, s1: 140, rip: 1, c: [2, 1, 3], hue: 0.05 },
];

export function draw(p, t, o) {
  const q = clip(p, meta), B = box(meta), S = o.seed, G = fit(o.palette, 7), U = fit(o.upper, 7);
  I.fill(0);
  HV.fill(0);
  const F = field(S * 5 + 1, 256, 128, [8, 16, 32]), breath = 0.9 + 0.1 * Math.sin(cyc(t, 1, -1.2));
  const rays = [];
  CURTAINS.forEach((c, n) => curtain(c, n, t, F, breath, rays));
  blur(I, BL, 4);
  // 색: 높이로 색조(밑단 에메랄드 → 빛살 위 보라), 세기로 계단. 옅은 빛은 빛으로만 둬서 뒤 하늘이 비친다.
  const GM = G.map((g, i) => mix(g, U[i], 0.5));
  rows(p, meta, B.y0, B.y1 - 1, (y, R) => {
    const yi = Math.floor(y) - Y0, base = yi * W, by = (Math.floor(y) & 3) << 2;
    for (let xi = 0; xi < W; xi++) {
      const e = edge(X0 + xi + 0.5, y);
      if (e <= 0) continue;
      const i = base + xi, raw = I[i] * e, bl = BL[i] * e;
      let k = bl > 0.015 ? Math.min(0.3, bl * 0.5) : 0;
      if (raw >= 0.03) {
        const ee = (raw * 1.5) / (1 + raw * 1.5), v = HV[i] / I[i], th = ee > 0.45 ? BAY[by | (xi & 3)] * 0.06 : 0;
        let lv = ee > 0.86 + th ? 6 : ee > 0.72 + th ? 5 : ee > 0.56 + th ? 4 : ee > 0.4 + th ? 3 : ee > 0.24 ? 2 : 1;
        if (v > 0.3) lv = Math.min(lv, 5);
        const c = v < 0.22 ? G[lv] : v < 0.4 ? GM[lv] : U[lv];
        if (lv >= 3) {
          R.c[xi] = c;
          R.a[xi] = clamp((ee - 0.3) * 2.2) * Math.min(1, e * 1.4);
          R.b[xi] = lv < 5 ? 1 : 0;
        }
        R.l[xi] = v < 0.3 ? G[4] : v < 0.45 ? GM[4] : U[4];
        k += ee * (lv >= 3 ? 0.22 : 0.5);
      } else R.l[xi] = G[4];
      R.k[xi] = Math.min(0.4, k);
    }
  });
  // 가장 밝은 빛살은 가는 실 빛으로: 밑단 시안에서 위로 보랏빛으로 옅어진다
  for (const r of rays) {
    const n = Math.round(r.h);
    for (let j = 1; j < n; j++) {
      const u = j / n, yy = r.hem - j, e = edge(r.x, yy);
      if (e <= 0.02) continue;
      q.blend(r.x, yy, u < 0.25 ? G[5] : u < 0.45 ? mix(G[5], U[5], 0.5) : U[5], r.k * e * (1 - u) ** 1.3);
    }
    const e = edge(r.x, r.hem);
    if (e > 0.05) q.blend(r.x, r.hem, G[6], 0.6 * e);
  }
}

// 커튼 하나: 그 위를 걸으며 빛살의 빛을 열마다 쌓는다. 시선 방향으로 접혀 겹치는 자리는 빛이 쌓여 가장 밝다.
function curtain(c, n, t, F, breath, rays) {
  // 빛살 결은 한 루프에 잡음 한 장(256)만큼 흐른다: 이음매 없이 커튼을 따라 약 13 px/s
  const fast = (256 * t) / D;
  let p1 = 0, p2 = 0, lastX = -999;
  for (let s = c.s0; s < c.s1; s += 0.5) {
    const x = s + c.fold * Math.sin((TAU * s) / c.flam + cyc(t, c.c[0], n * 2)) + 3 * Math.sin((TAU * s) / 64 + cyc(t, c.c[2], n));
    if (x < X0 - 2 || x >= X0 + W + 1) continue;
    const hem = c.y + c.slope * s + c.amp * Math.sin((TAU * s) / c.lam + cyc(t, c.c[1], n * 1.7)) + c.rip * Math.sin((TAU * s) / 23 - cyc(t, 2, n));
    const env = smooth(c.s0, c.s0 + 50, s) * (1 - smooth(c.s1 - 60, c.s1, s));
    // 빛살: 커튼을 따라 흘러가는 가는 결과 높이, 커튼을 따라 지나가는 밝은 맥박
    const r1 = clamp((sample(F, s * 5 - fast + n * 40, 10 + n * 30) - 0.38) * 3.2), r2 = clamp((sample(F, s * 4.3 + fast + n * 90, 50 + n * 13) - 0.35) * 3);
    const patch = sample(F, s * 0.7 + n * 17, 80 + n * 9), pulse = 0.75 + 0.25 * Math.sin(cyc(t, 1, -(TAU * s) / 150 + n));
    const k = c.k * env * breath * pulse * (0.2 + 0.8 * r1) * (0.3 + 1.4 * Math.max(0, patch - 0.3));
    if (k < 0.01) continue;
    const h = c.height * (0.45 + 0.75 * r2) * (0.75 + 0.5 * patch), xi = Math.floor(x - X0), fr = x - X0 - xi;
    if (p1 > 0.75 && p1 >= p2 && p1 >= r1 && Math.abs(x - lastX) > 2 && k > 0.25) (rays.push({ x, hem: hem - 1, h: h * 0.9, k: Math.min(0.8, k * 0.85) }), (lastX = x));
    p2 = p1;
    p1 = r1;
    if (xi < -1 || xi >= W) continue;
    const top = Math.max(0, Math.floor(hem - h - Y0)), bot = Math.min(H - 1, Math.floor(hem - Y0) + 3), inv = 1 / h, k0 = k * 0.5 * (1 - fr), k1 = k * 0.5 * fr;
    let v = (hem - Y0 - 0.5 - top) * inv;
    for (let yi = top; yi <= bot; yi++, v -= inv) {
      // 밑단 위는 빛살, 아래는 3 px 안에 사라지는 빛 치맛자락
      const pr = v >= 0 ? PROF[Math.min(200, (v * 200) | 0)] : Math.max(0, 0.45 + v * h * 0.16), o = yi * W + xi, hv = v + c.hue < 0 ? 0 : v + c.hue > 1 ? 1 : v + c.hue;
      if (pr <= 0) continue;
      if (xi >= 0) (I[o] += k0 * pr), (HV[o] += k0 * pr * hv);
      if (xi + 1 < W) (I[o + 1] += k1 * pr), (HV[o + 1] += k1 * pr * hv);
    }
  }
}
