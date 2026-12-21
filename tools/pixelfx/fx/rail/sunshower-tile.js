// project-rail 조율 기상 "여우비"의 하늘 타일. rain-tile.js처럼 게임이 레일 위 하늘 전체에 가로·세로로 깔아 그리므로
// 모든 빗줄기·빛가루의 x, y를 타일 크기로 감싸 그리고, 하나하나는 한 루프에 정수 번 되풀이한다.
// 해가 비치는 가벼운 비: 가랑비보다 옅고 따뜻한 가는 사선 빗줄기, 햇빛을 받아 머리만 반짝이는 짧은 빗방울,
// 그 사이를 천천히 떠내려오며 깜빡이는 금빛 프리즘 빛가루(가끔 장밋빛·물빛 테가 한 칸 비친다).
// 줄기를 깊이별로 나누고 두 톤으로 칠하는 방식은 Sprite Fusion의 rain(https://www.spritefusion.com/pixel-art-vfx/rain),
// MIT License, Copyright (c) 2026 Hugo Duprez 를 따랐다.
import { fit, rand, wrap, hex, TAU } from "../../core/index.js";

export const meta = {
  name: "Sunshower tile",
  desc: "A light, sunlit shower that tiles seamlessly on both axes: faint warm streaks, short drops with glinting heads and slow golden prism motes.",
  tags: ["weather", "rain", "sunshower", "sparkle", "tile", "loop"],
  size: [256, 160],
  origin: [0, 0],
  duration: 2,
  loop: true,
  fps: 30,
  bg: "sky",
  options: {
    palette: ["#5a4a3a", "#7a6448", "#9c8256", "#c0a468", "#dcc282", "#f0dca0", "#fff4c4"],
    prism: ["#e8a0a0", "#a8d8d0"],
    density: 1,
    seed: 11,
  },
};

const W = 256, H = 160, D = 2, SLANT = -0.18;
// 깊이별: 칸 수, 한 루프에 떨어지는 횟수, 속도(px/s), 줄 길이(프레임당 이동 v/30 <= len으로 끊김 방지), 색, 세기
const LAYERS = [
  { n: 26, m: [1, 2], v: 64, len: 4, col: [3, 4, 5], k: 0.48 },
  { n: 16, m: [1, 2], v: 108, len: 7, col: [4, 5, 5], k: 0.55 },
  { n: 10, m: [1, 2], v: 150, len: 7, col: [4, 5, 6], k: 0.85, sun: true },
];

const put = (p, x, y, c, a) => a >= 0.98 ? p.px(wrap(Math.floor(x), W), wrap(Math.floor(y), H), c) : a > 0.02 && p.blend(wrap(Math.floor(x), W), wrap(Math.floor(y), H), c, a);
function glint(p, x, y, r, c, k) {
  for (const dx of [-W, 0, W])
    for (const dy of [-H, 0, H]) {
      const X = x + dx, Y = y + dy;
      if (X > -r && X < W + r && Y > -r && Y < H + r) glow(p, X, Y, r, c, k);
    }
}
function glow(p, x, y, r, c, k) {
  for (let py = Math.max(0, Math.floor(y - r)); py <= Math.min(H - 1, Math.ceil(y + r)); py++)
    for (let px = Math.max(0, Math.floor(x - r)); px <= Math.min(W - 1, Math.ceil(x + r)); px++) {
      const dx = (px + 0.5 - x) / r, dy = (py + 0.5 - y) / r, d = dx * dx + dy * dy;
      if (d < 1) p.light(px, py, c, (1 - Math.sqrt(d)) ** 2 * k);
    }
}

export function draw(p, t, o) {
  t = Math.round(t * 3e4) / 3e4;
  const C = fit(o.palette, 7), S = o.seed, PR = (o.prism ?? []).map(hex);
  LAYERS.forEach((L, li) => {
    const sd = S * 19 + li, n = Math.round(L.n * o.density), [c0, c1, c2] = L.col.map((i) => C[i]);
    for (let i = 0; i < n; i++) {
      const m = L.m[0] + Math.floor(rand(sd, i, 1) * (L.m[1] - L.m[0] + 1)), s = (t / D) * m + rand(sd, i, 2), k = Math.floor(s), u = s - k, j = wrap(k, m);
      const x0 = wrap(((i + 0.8 * rand(sd, i, j, 3)) / n + j * 0.618 + rand(sd, i, 7)) * W, W), y0 = rand(sd, i, j, 4) * H;
      const dist = (L.v * D) / m, y = y0 + dist * u, x = x0 + (y - y0) * SLANT;
      const a = Math.min(1, u * 6, (1 - u) * 4) * L.k;
      if (a <= 0) continue;
      for (let d = L.len; d >= 0; d--) {
        const v = d / L.len, head = d === 0;
        const c = head ? c2 : v > 0.5 ? c0 : c1, kk = head ? 1 : v > 0.5 ? 0.3 + 0.5 * (1 - v) / 0.5 : 0.75;
        put(p, x - d * SLANT, y - d, c, a * kk);
      }
      // 햇빛 빗방울: 머리 위 한 칸이 크림빛으로 반짝이고 작은 빛이 따라간다
      if (L.sun) {
        put(p, x - SLANT, y - 1, C[5], a);
        glint(p, x + 0.5, y, 4, C[5], 0.3 * a);
      }
    }
  });
  motes(p, t, S, C, PR);
}

// 금빛 프리즘 빛가루: 천천히 떠내려오며(한 루프에 한 번) 정수 번 깜빡이고, 밝을 때 십자 빛살과 테 색이 비친다
function motes(p, t, S, C, PR) {
  const n = 22;
  for (let i = 0; i < n; i++) {
    const s = wrap(t / D + rand(S, i, 41), 1), x0 = ((i + 0.8 * rand(S, i, 42)) / n) * W, y0 = rand(S, i, 43) * H;
    const y = y0 + s * 30, x = x0 - s * 6 + 2 * Math.sin(TAU * (s + rand(S, i, 44)));
    const c = 1 + Math.floor(rand(S, i, 45) * 2), tw = Math.sin(TAU * (c * (t / D) + rand(S, i, 46)));
    const a = Math.min(1, s * 6, (1 - s) * 6);
    if (a <= 0.02) continue;
    if (tw < 0.2) {
      put(p, x, y, C[3], a * 0.6);
      continue;
    }
    const k = (tw - 0.2) / 0.8;
    put(p, x, y, k > 0.6 ? C[6] : C[5], a);
    if (k > 0.45) {
      put(p, x - 1, y, C[4], a * k * 0.7);
      put(p, x + 1, y, C[4], a * k * 0.7);
      put(p, x, y - 1, C[4], a * k * 0.7);
      put(p, x, y + 1, C[4], a * k * 0.7);
      // 프리즘 테: 오른쪽 아래 한 칸에 장밋빛 또는 물빛
      if (PR.length && k > 0.8) put(p, x + 1, y + 1, PR[i % PR.length], a * 0.55);
    }
    glint(p, x + 0.5, y + 0.5, 5, C[5], 0.28 * a * k);
  }
}
